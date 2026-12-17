using System.Collections.Generic;
using UnityEngine;

public class PayloadTrainController : MonoBehaviour
{
    public enum PushState
    {
        Idle,       // 정지 (범위 내 플레이어 없음)
        MovingToA,  // PlayerA에 의해 A 거점으로 이동 중
        MovingToB,  // PlayerB에 의해 B 거점으로 이동 중
        Contested,  // 경합 상태 (양 팀 플레이어가 모두 있어 정지)
        ReachedA,   // A 거점 종착지에 도달
        ReachedB    // B 거점 종착지에 도달
    }

    [Header("Path")]
    [SerializeField] private TrainPath path;

    [Header("Push Mode Settings")]
    [SerializeField] private Transform goalPointA;
    [SerializeField] private int goalIndexA = 0;

    [SerializeField] private Transform goalPointB;
    [SerializeField] private int goalIndexB = -1;

    [SerializeField] private bool startAtCenter = true;
    [SerializeField] private Transform startPoint;
    [SerializeField] private int startIndex = -1;
    [SerializeField] private bool stopAtDestination = true;

    [Header("Player Tags")]
    [SerializeField] private string playerATag = "PlayerA";
    [SerializeField] private string playerBTag = "PlayerB";
    [SerializeField] private string playerTag = "Player";

    [Header("Train Models")]
    [SerializeField] private Transform locomotiveA;
    [SerializeField] private Transform locomotiveB;
    [SerializeField] private Transform locomotive;
    [SerializeField] private Transform[] cargoCars;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 3f;
    [SerializeField] private float carSpacing = 20f;

    [Header("Player Detection - Dual Zones")]
    [Tooltip("감지 기준이 될 열차 앞쪽 Transform (비어있으면 LocomotiveA 사용)")]
    [SerializeField] private Transform forwardReference;

    [Header("Left Detection Zone (왼쪽 범위)")]
    [Tooltip("열차 앞쪽 기준 왼쪽 감지 범위의 로컬 위치 오프셋")]
    [SerializeField] private Vector3 leftZoneOffset = new Vector3(-2.5f, 1.5f, 5f);
    [Tooltip("왼쪽 감지 범위의 크기 (가로 X, 높이 Y, 길이 Z)")]
    [SerializeField] private Vector3 leftZoneSize = new Vector3(3f, 3f, 6f);

    [Header("Right Detection Zone (오른쪽 범위)")]
    [Tooltip("열차 앞쪽 기준 오른쪽 감지 범위의 로컬 위치 오프셋")]
    [SerializeField] private Vector3 rightZoneOffset = new Vector3(2.5f, 1.5f, 5f);
    [Tooltip("오른쪽 감지 범위의 크기 (가로 X, 높이 Y, 길이 Z)")]
    [SerializeField] private Vector3 rightZoneSize = new Vector3(3f, 3f, 6f);

    [Header("Passenger Riding")]
    [SerializeField] private LayerMask trainLayer = ~0;
    [SerializeField] private float groundCheckDistance = 0.5f;

    [Header("Steering")]
    [SerializeField] private float rotationSpeed = 45f;

    [Header("Model Rotation Offsets")]
    [SerializeField] private Vector3 modelRotationOffsetA;
    [SerializeField] private Vector3 modelRotationOffsetB;
    [SerializeField] private Vector3 modelRotationOffset; // 기존 호환용

    private float progress;
    private bool isMoving;
    private PushState currentState = PushState.Idle;

    private float distanceA;
    private float distanceB;
    private float stopDistA;
    private float stopDistB;

    private Quaternion modelOffsetRotA;
    private Quaternion modelOffsetRotB;

    public float Progress => progress;
    public bool IsMoving => isMoving;
    public PushState State => currentState;
    public float GoalDistanceA => distanceA;
    public float GoalDistanceB => distanceB;
    public float StopDistanceA => stopDistA;
    public float StopDistanceB => stopDistB;

    public Transform LocomotiveA => locomotiveA != null ? locomotiveA : locomotive;
    public Transform LocomotiveB => locomotiveB;
    public Transform DetectionTransform => forwardReference != null ? forwardReference : LocomotiveA;

    private struct PassengerInfo
    {
        public Transform player;
        public Transform car;
        public Vector3 prevCarPos;
        public Quaternion prevCarRot;
        public CharacterController cc;
        public Rigidbody rb;
    }

    private void Awake()
    {
        ResolveLocomotives();
    }

    private void OnValidate()
    {
        ResolveLocomotives();
    }

    private void ResolveLocomotives()
    {
        if (locomotiveA == null && locomotive != null)
        {
            locomotiveA = locomotive;
        }
        else if (locomotive == null && locomotiveA != null)
        {
            locomotive = locomotiveA;
        }
    }

    private void Start()
    {
        ResolveLocomotives();

        Transform head = LocomotiveA;
        if (path == null || head == null)
        {
            enabled = false;
            return;
        }

        path.BuildPath();
        InitializeGoalDistances();
        CalculateStopDistances();

        // 머리별 회전 오프셋 설정
        Vector3 rotA = modelRotationOffsetA != Vector3.zero ? modelRotationOffsetA : modelRotationOffset;
        Vector3 rotB = modelRotationOffsetB != Vector3.zero ? modelRotationOffsetB : modelRotationOffset;
        modelOffsetRotA = Quaternion.Euler(rotA);
        modelOffsetRotB = Quaternion.Euler(rotB);

        // 부모 계층 정리
        if (locomotiveA != null && locomotiveA.parent != transform)
            locomotiveA.SetParent(transform, true);

        if (locomotiveB != null && locomotiveB.parent != transform)
            locomotiveB.SetParent(transform, true);

        if (cargoCars != null)
        {
            foreach (Transform car in cargoCars)
            {
                if (car != null && car.parent != transform)
                    car.SetParent(transform, true);
            }
        }

        // 초기 시작 위치 (오버워치 밀기 모드: 기본 중앙 시작)
        if (startAtCenter)
        {
            progress = (stopDistA + stopDistB) * 0.5f;
        }
        else if (startPoint != null)
        {
            progress = path.GetDistanceAtPoint(startPoint);
        }
        else if (startIndex >= 0)
        {
            progress = path.GetDistanceAtPointIndex(startIndex);
        }
        else
        {
            progress = (stopDistA + stopDistB) * 0.5f;
        }

        ClampProgressToStops();

        UpdateTrainFormation(true);
        isMoving = false;
        currentState = PushState.Idle;
    }

    // 종착지 거리 계산
    private void InitializeGoalDistances()
    {
        // A지역 종착지
        int finalIndexA = goalIndexA;
        if (goalPointA != null)
        {
            int found = path.GetPointIndex(goalPointA);
            if (found >= 0) finalIndexA = found;
        }
        distanceA = path.GetDistanceAtPointIndex(finalIndexA);

        // B지역 종착지 (-1이면 마지막 포인트)
        int finalIndexB = goalIndexB;
        if (goalPointB != null)
        {
            int found = path.GetPointIndex(goalPointB);
            if (found >= 0) finalIndexB = found;
        }
        else if (finalIndexB < 0)
        {
            finalIndexB = path.PointCount > 0 ? path.PointCount - 1 : 0;
        }
        distanceB = path.GetDistanceAtPointIndex(finalIndexB);
    }

    // 기차 머리가 종착지에 정확히 닿았을 때의 progress 정지 거리 계산
    private void CalculateStopDistances()
    {
        bool isForwardTowardB = (distanceB >= distanceA);
        int cargoCount = cargoCars != null ? cargoCars.Length : 0;
        bool hasTwoHeads = (locomotiveA != null && locomotiveB != null);
        float halfSpan = hasTwoHeads ? (cargoCount + 1) * carSpacing * 0.5f : 0f;

        if (isForwardTowardB)
        {
            // A 거점이 작은 거리 쪽, B 거점이 큰 거리 쪽
            stopDistA = distanceA + halfSpan;
            stopDistB = distanceB - halfSpan;

            if (stopDistA > stopDistB)
            {
                float mid = (distanceA + distanceB) * 0.5f;
                stopDistA = mid;
                stopDistB = mid;
            }
        }
        else
        {
            // A 거점이 큰 거리 쪽, B 거점이 작은 거리 쪽
            stopDistA = distanceA - halfSpan;
            stopDistB = distanceB + halfSpan;

            if (stopDistA < stopDistB)
            {
                float mid = (distanceA + distanceB) * 0.5f;
                stopDistA = mid;
                stopDistB = mid;
            }
        }

        // 스플라인 길이 내로 안전하게 클램프
        stopDistA = Mathf.Clamp(stopDistA, 0f, path.TotalLength);
        stopDistB = Mathf.Clamp(stopDistB, 0f, path.TotalLength);
    }

    private void ClampProgressToStops()
    {
        float minStop = Mathf.Min(stopDistA, stopDistB);
        float maxStop = Mathf.Max(stopDistA, stopDistB);
        progress = Mathf.Clamp(progress, minStop, maxStop);
    }

    public bool Online { get; set; }
    public Transform LocalPassenger { get; set; }
    readonly List<PassengerInfo> riders=new List<PassengerInfo>(6);
    private float onlinePosition;
    private bool received;
    public void ReceivePosition(float fraction, PushState motion)
    {
        if(!Online)return;
        onlinePosition=Mathf.Clamp01(fraction);
        currentState=motion;
        isMoving=motion==PushState.MovingToA || motion==PushState.MovingToB;
        received=true;
    }

    private void Update()
    {
        Transform head = LocomotiveA;
        if (path == null || head == null)
            return;

        // 탑승자 이동 전 차량 위치 기록
        List<PassengerInfo> passengers = CollectRidingPassengers();

        // 밀기 모드 로직 갱신
        if(!Online)UpdatePushMovement();
        else if(received)
        {
            float target=Mathf.Lerp(stopDistA,stopDistB,onlinePosition);
            progress=Mathf.Abs(progress-target)>1 ? target :
                Mathf.MoveTowards(progress,target,moveSpeed*Time.deltaTime*1.1f);
        }

        // 기차 머리들 및 화물칸 위치/회전 갱신
        // Online car rotations follow the same path tangent as server collision.
        UpdateTrainFormation(Online);

        // 탑승자 위치 동기화
        if (isMoving && passengers.Count > 0)
        {
            SyncPassengers(passengers);
        }
    }

    // 플레이어 감지 및 열차 이동 로직
    private void UpdatePushMovement()
    {
        // 이미 목적지에 도달한 경우 정지 유지 (다시 돌아서 반대로 가지 않음)
        if (stopAtDestination && (currentState == PushState.ReachedA || currentState == PushState.ReachedB))
        {
            isMoving = false;
            return;
        }

        // PlayerA / Player A, PlayerB / Player B 태그 모두 지원
        bool hasPlayerA = HasPlayerGroupInRange(playerATag, playerATag == "PlayerA" ? "Player A" : "PlayerA");
        bool hasPlayerB = HasPlayerGroupInRange(playerBTag, playerBTag == "PlayerB" ? "Player B" : "PlayerB");

        // playerATag/BTag로 아무도 없을 때 기존 playerTag 오브젝트 검사
        if (!hasPlayerA && !hasPlayerB && !string.IsNullOrEmpty(playerTag) && playerTag != playerATag && playerTag != playerBTag)
        {
            if (HasPlayerInRange(playerTag))
            {
                hasPlayerA = true;
            }
        }

        if (hasPlayerA && hasPlayerB)
        {
            // 양 팀 모두 범위 내에 있음: 경합 (정지)
            isMoving = false;
            currentState = PushState.Contested;
        }
        else if (hasPlayerA)
        {
            // Player A는 상대팀 진영인 B 종착지로 열차를 밈
            if (Mathf.Abs(progress - stopDistB) <= 0.02f)
            {
                progress = stopDistB;
                isMoving = false;
                currentState = PushState.ReachedB;
            }
            else
            {
                progress = Mathf.MoveTowards(progress, stopDistB, moveSpeed * Time.deltaTime);
                isMoving = true;
                currentState = PushState.MovingToB;

                if (Mathf.Abs(progress - stopDistB) <= 0.001f)
                {
                    progress = stopDistB;
                    isMoving = false;
                    currentState = PushState.ReachedB;
                }
            }
        }
        else if (hasPlayerB)
        {
            // Player B는 상대팀 진영인 A 종착지로 열차를 밈
            if (Mathf.Abs(progress - stopDistA) <= 0.02f)
            {
                progress = stopDistA;
                isMoving = false;
                currentState = PushState.ReachedA;
            }
            else
            {
                progress = Mathf.MoveTowards(progress, stopDistA, moveSpeed * Time.deltaTime);
                isMoving = true;
                currentState = PushState.MovingToA;

                if (Mathf.Abs(progress - stopDistA) <= 0.001f)
                {
                    progress = stopDistA;
                    isMoving = false;
                    currentState = PushState.ReachedA;
                }
            }
        }
        else
        {
            // 범위 내에 플레이어가 없음: 정지
            isMoving = false;
            currentState = PushState.Idle;
        }

        ClampProgressToStops();
    }

    // 양쪽 머리와 화물칸들의 위치 및 회전 갱신
    private void UpdateTrainFormation(bool instant)
    {
        if (path == null) return;

        bool isForwardTowardB = (distanceB >= distanceA);

        // 머리가 2개 모두 지정된 경우
        if (locomotiveA != null && locomotiveB != null)
        {
            int cargoCount = cargoCars != null ? cargoCars.Length : 0;
            float totalSpan = (cargoCount + 1) * carSpacing;

            float distA;
            float distB;

            if (isForwardTowardB)
            {
                // A 거점이 작은 거리 쪽, B 거점이 큰 거리 쪽
                distA = progress - totalSpan * 0.5f;
                distB = progress + totalSpan * 0.5f;

                // locomotiveA: A 거점 방향 바라봄 (-tangent)
                UpdateVehicle(locomotiveA, distA, -path.GetDirection(distA), modelOffsetRotA, instant);

                // 화물칸 배치 (A에서 B 방향으로 정렬)
                if (cargoCars != null)
                {
                    for (int i = 0; i < cargoCars.Length; i++)
                    {
                        if (cargoCars[i] == null) continue;
                        float carDist = distA + carSpacing * (i + 1);
                        UpdateVehicle(cargoCars[i], carDist, path.GetDirection(carDist), modelOffsetRotA, instant);
                    }
                }

                // locomotiveB: B 거점 방향 바라봄 (+tangent)
                UpdateVehicle(locomotiveB, distB, path.GetDirection(distB), modelOffsetRotB, instant);
            }
            else
            {
                // A 거점이 큰 거리 쪽, B 거점이 작은 거리 쪽
                distA = progress + totalSpan * 0.5f;
                distB = progress - totalSpan * 0.5f;

                // locomotiveA: A 거점 방향 바라봄 (+tangent)
                UpdateVehicle(locomotiveA, distA, path.GetDirection(distA), modelOffsetRotA, instant);

                // 화물칸 배치
                if (cargoCars != null)
                {
                    for (int i = 0; i < cargoCars.Length; i++)
                    {
                        if (cargoCars[i] == null) continue;
                        float carDist = distB + carSpacing * (i + 1);
                        UpdateVehicle(cargoCars[i], carDist, path.GetDirection(carDist), modelOffsetRotA, instant);
                    }
                }

                // locomotiveB: B 거점 방향 바라봄 (-tangent)
                UpdateVehicle(locomotiveB, distB, -path.GetDirection(distB), modelOffsetRotB, instant);
            }
        }
        else
        {
            // 단일 머리 모드 fallback
            Transform mainHead = LocomotiveA;
            if (mainLocomotiveIsValid(mainHead))
            {
                Vector3 headDir = path.GetDirection(progress);
                UpdateVehicle(mainHead, progress, headDir, modelOffsetRotA, instant);
            }

            if (cargoCars != null)
            {
                for (int i = 0; i < cargoCars.Length; i++)
                {
                    if (cargoCars[i] == null) continue;
                    float carDist = Mathf.Clamp(progress - carSpacing * (i + 1), 0f, path.TotalLength);
                    Vector3 carDir = path.GetDirection(carDist);
                    UpdateVehicle(cargoCars[i], carDist, carDir, modelOffsetRotA, instant);
                }
            }
        }
    }

    private bool mainLocomotiveIsValid(Transform t) => t != null;

    private void UpdateVehicle(Transform vehicle, float distance, Vector3 forwardDir, Quaternion offsetRot, bool instant)
    {
        if (vehicle == null || path == null) return;

        float clampedDist = Mathf.Clamp(distance, 0f, path.TotalLength);
        Vector3 position = path.GetPosition(clampedDist);

        if (forwardDir.sqrMagnitude > 0.000001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(forwardDir.normalized, Vector3.up) * offsetRot;
            if (instant)
            {
                vehicle.rotation = targetRotation;
            }
            else
            {
                vehicle.rotation = Quaternion.RotateTowards(vehicle.rotation, targetRotation, rotationSpeed * Time.deltaTime);
            }
        }

        vehicle.position = position;
    }

    // 특정 태그의 플레이어가 좌/우 감지 범위 안에 있는지 확인
    private bool HasPlayerInRange(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return false;

        try
        {
            GameObject[] players = GameObject.FindGameObjectsWithTag(tag);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && IsPositionInRange(players[i].transform.position))
                {
                    return true;
                }
            }
        }
        catch (UnityException)
        {
            // 태그가 프로젝트에 정의되지 않았을 때 발생하는 예외 방지
        }
        return false;
    }

    private bool HasPlayerGroupInRange(string primaryTag, string fallbackTag)
    {
        if (HasPlayerInRange(primaryTag)) return true;
        if (!string.IsNullOrEmpty(fallbackTag) && fallbackTag != primaryTag)
        {
            return HasPlayerInRange(fallbackTag);
        }
        return false;
    }

    // 왼쪽 또는 오른쪽 범위 내에 위치하는지 검사
    public bool IsPositionInRange(Vector3 worldPos)
    {
        return IsPositionInLeftZone(worldPos) || IsPositionInRightZone(worldPos);
    }

    public bool IsPositionInLeftZone(Vector3 worldPos)
    {
        Transform center = DetectionTransform;
        if (center == null) return false;

        Vector3 localPos = center.InverseTransformPoint(worldPos);
        return IsPointInBox(localPos, leftZoneOffset, leftZoneSize);
    }

    public bool IsPositionInRightZone(Vector3 worldPos)
    {
        Transform center = DetectionTransform;
        if (center == null) return false;

        Vector3 localPos = center.InverseTransformPoint(worldPos);
        return IsPointInBox(localPos, rightZoneOffset, rightZoneSize);
    }

    private bool IsPointInBox(Vector3 localPoint, Vector3 boxOffset, Vector3 boxSize)
    {
        Vector3 delta = localPoint - boxOffset;
        Vector3 halfSize = boxSize * 0.5f;

        return Mathf.Abs(delta.x) <= halfSize.x &&
               Mathf.Abs(delta.y) <= halfSize.y &&
               Mathf.Abs(delta.z) <= halfSize.z;
    }

    // 탑승자 수집
    private List<PassengerInfo> CollectRidingPassengers()
    {
        var list=riders;
        list.Clear();
        if(Online)
        {
            // Remote actors already include the platform delta in their snapshots.
            if(!isMoving || !LocalPassenger)return list;
            var car=GetRiddenCar(LocalPassenger);
            if(car)list.Add(new PassengerInfo
            {
                player=LocalPassenger, car=car, prevCarPos=car.position, prevCarRot=car.rotation,
                cc=LocalPassenger.GetComponent<CharacterController>(), rb=LocalPassenger.GetComponent<Rigidbody>()
            });
            return list;
        }

        CollectPassengersForTag(playerATag, list);
        CollectPassengersForTag(playerBTag, list);
        if (!string.IsNullOrEmpty(playerTag) && playerTag != playerATag && playerTag != playerBTag)
        {
            CollectPassengersForTag(playerTag, list);
        }

        return list;
    }

    private void CollectPassengersForTag(string tag, List<PassengerInfo> list)
    {
        if (string.IsNullOrEmpty(tag)) return;

        GameObject[] players = GameObject.FindGameObjectsWithTag(tag);
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == null) continue;

            Transform t = players[i].transform;
            Transform riddenCar = GetRiddenCar(t);
            if (riddenCar != null)
            {
                list.Add(new PassengerInfo
                {
                    player = t,
                    car = riddenCar,
                    prevCarPos = riddenCar.position,
                    prevCarRot = riddenCar.rotation,
                    cc = players[i].GetComponent<CharacterController>(),
                    rb = players[i].GetComponent<Rigidbody>()
                });
            }
        }
    }

    // 해당 오브젝트가 탑승한 차량(머리 또는 화물칸) 반환
    private Transform GetRiddenCar(Transform target)
    {
        if (target == null) return null;

        Vector3 rayOrigin = target.position + Vector3.up * 0.2f;
        float rayLength = groundCheckDistance + 0.2f;

        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, rayLength, trainLayer.value==0 ? Physics.DefaultRaycastLayers : trainLayer.value, QueryTriggerInteraction.Ignore))
        {
            if (locomotiveA != null && (hit.transform == locomotiveA || hit.transform.IsChildOf(locomotiveA)))
                return locomotiveA;

            if (locomotiveB != null && (hit.transform == locomotiveB || hit.transform.IsChildOf(locomotiveB)))
                return locomotiveB;

            if (locomotive != null && (hit.transform == locomotive || hit.transform.IsChildOf(locomotive)))
                return locomotive;

            if (cargoCars != null)
            {
                foreach (Transform car in cargoCars)
                {
                    if (car != null && (hit.transform == car || hit.transform.IsChildOf(car)))
                        return car;
                }
            }
        }
        return null;
    }

    // 탑승자 위치/회전 동기화
    private void SyncPassengers(List<PassengerInfo> passengers)
    {
        for (int i = 0; i < passengers.Count; i++)
        {
            PassengerInfo info = passengers[i];
            if (info.player == null || info.car == null) continue;

            Quaternion deltaRot = info.car.rotation * Quaternion.Inverse(info.prevCarRot);
            Vector3 offsetFromCar = info.player.position - info.prevCarPos;
            Vector3 targetPlayerPos = info.car.position + (deltaRot * offsetFromCar);
            Vector3 moveDelta = targetPlayerPos - info.player.position;

            if (info.cc != null && info.cc.enabled)
            {
                info.cc.Move(moveDelta);
            }
            else if (info.rb != null && !info.rb.isKinematic)
            {
                info.rb.position += moveDelta;
            }
            else
            {
                info.player.position += moveDelta;
            }

            float yawDelta = deltaRot.eulerAngles.y;
            info.player.Rotate(0f, yawDelta, 0f, Space.World);
        }
    }

    public void SetMoving(bool moving)
    {
        isMoving = moving;
    }

    // 목적지 도달 상태 리셋 (다시 테스트하거나 게임 재시작 시 사용)
    public void ResetDestinationState()
    {
        currentState = PushState.Idle;
        isMoving = false;
    }

    private void OnDrawGizmosSelected()
    {
        Transform center = DetectionTransform;
        if (center != null)
        {
            Matrix4x4 oldMatrix = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(center.position, center.rotation, Vector3.one);

            // 왼쪽 감지 범위 (청록색 WireCube)
            Gizmos.color = new Color(0f, 0.9f, 1f, 0.85f);
            Gizmos.DrawWireCube(leftZoneOffset, leftZoneSize);

            // 오른쪽 감지 범위 (주황색 WireCube)
            Gizmos.color = new Color(1f, 0.55f, 0f, 0.85f);
            Gizmos.DrawWireCube(rightZoneOffset, rightZoneSize);

            // 열차 앞쪽 방향 표시선 (파란색)
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(Vector3.zero, Vector3.forward * 4f);

            Gizmos.matrix = oldMatrix;
        }

        // A/B 머리 방향 및 종착지 시각화
        if (locomotiveA != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(locomotiveA.position, locomotiveA.forward * 3f);
        }

        if (locomotiveB != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawRay(locomotiveB.position, locomotiveB.forward * 3f);
        }

        if (path != null)
        {
            // A 종착지
            int idxA = goalIndexA;
            if (goalPointA != null)
            {
                int f = path.GetPointIndex(goalPointA);
                if (f >= 0) idxA = f;
            }
            Vector3 posA = path.GetPosition(path.GetDistanceAtPointIndex(idxA));
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(posA, 1.5f);

            // B 종착지
            int idxB = goalIndexB;
            if (goalPointB != null)
            {
                int f = path.GetPointIndex(goalPointB);
                if (f >= 0) idxB = f;
            }
            else if (idxB < 0)
            {
                idxB = path.PointCount > 0 ? path.PointCount - 1 : 0;
            }
            Vector3 posB = path.GetPosition(path.GetDistanceAtPointIndex(idxB));
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(posB, 1.5f);
        }
    }
}
