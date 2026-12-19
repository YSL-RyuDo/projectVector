using UnityEngine;

public class PipeSpawner : MonoBehaviour
{
    [SerializeField] private GameObject pipePrefab;
    [SerializeField] private GameObject breakablePipePrefab;
    [Range(0f, 1f)][SerializeField] private float breakableChance = 0.3f;
    [SerializeField] private float spawnInterval = 2f;
    [SerializeField] private float spawnX = 10f;
    [SerializeField] private float minY = -1.5f;
    [SerializeField] private float maxY = 1.5f;

    [Header("난이도")]
    [SerializeField] private float speedUpPerSecond = 0.01f;   // 1초마다 배율 증가량
    [SerializeField] private float maxSpeedMultiplier = 2f;

    private float timer;
    private float elapsed;

    private void Awake()
    {
        // static이라 씬 다시 시작할 때 초기화
        PipeMove.SpeedMultiplier = 1f;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        PipeMove.SpeedMultiplier = Mathf.Min(maxSpeedMultiplier, 1f + elapsed * speedUpPerSecond);

        timer += Time.deltaTime;

        // 빨라진 만큼 스폰도 당겨서 파이프 간격 유지
        if (timer >= spawnInterval / PipeMove.SpeedMultiplier)
        {
            float randomY = Random.Range(minY, maxY);

            GameObject prefab =
                breakablePipePrefab != null && Random.value < breakableChance
                ? breakablePipePrefab
                : pipePrefab;

            Instantiate(
                prefab,
                new Vector3(spawnX, randomY, 0f),
                Quaternion.identity
            );

            timer = 0f;
        }
    }
}