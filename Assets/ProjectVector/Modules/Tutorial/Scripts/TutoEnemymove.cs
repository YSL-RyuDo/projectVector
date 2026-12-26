using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class TutoEnemyMove : MonoBehaviour
{
    [SerializeField] private TutorialManager tutorialManager;

    [Header("Move")]
    public bool canMove = false;

    public Transform leftPoint;
    public Transform rightPoint;
    public float speed = 3f;

    [Header("Chase")]
    public bool chaseOnHit = true;      // 맞으면 플레이어 추격
    public float chaseSpeed = 3.5f;
    public float stopDistance = 3f;     // 플레이어와 이 거리까지만 접근
    public Transform player;            // 비워두면 자동으로 찾음

    [Header("HP")]
    public int hp = 100;
    public TMP_Text hpText;

    private Transform target;
    private bool isDead = false;
    private bool isChasing = false;

    private Dictionary<int, float> _slowEffects =
        new Dictionary<int, float>();

    public bool IsDead => isDead;

    void Start()
    {
        target = rightPoint;

        if (hpText != null)
            hpText.text = hp.ToString();
    }

    void Update()
    {
        if (isDead)
            return;

        float currentSpeed = isChasing ? chaseSpeed : speed;
        float baseSpeed = currentSpeed;

        foreach (float slowAmount in _slowEffects.Values)
            currentSpeed = Mathf.Min(currentSpeed, baseSpeed * slowAmount);

        if (isChasing)
        {
            ChasePlayer(currentSpeed);
            return;
        }

        if (!canMove)
            return;

        if (target == null)
            return;

        transform.position = Vector3.MoveTowards(
            transform.position,
            target.position,
            currentSpeed * Time.deltaTime);

        if (Vector3.Distance(transform.position, target.position) < 0.01f)
        {
            target = target == rightPoint ? leftPoint : rightPoint;
        }
    }

    private void ChasePlayer(float currentSpeed)
    {
        if (player == null)
            return;

        Vector3 targetPos = player.position;
        targetPos.y = transform.position.y; // 높이는 유지

        Vector3 toPlayer = targetPos - transform.position;

        if (toPlayer.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(toPlayer);

        if (toPlayer.magnitude <= stopDistance)
            return;

        transform.position = Vector3.MoveTowards(
            transform.position,
            targetPos,
            currentSpeed * Time.deltaTime);
    }

    private void StartChase()
    {
        if (!chaseOnHit || isChasing)
            return;

        if (player == null)
        {
            TESTPlayerHP playerHP = FindFirstObjectByType<TESTPlayerHP>();

            if (playerHP != null)
                player = playerHP.transform;
        }

        if (player != null)
            isChasing = true;
    }

    public void ApplyTrapSlow(int trapId, float slowAmount)
    {
        _slowEffects[trapId] = Mathf.Clamp(slowAmount, 0.05f, 1f);
    }

    public void RemoveTrapSlow(int trapId)
    {
        _slowEffects.Remove(trapId);
    }

    public void Damage(int damage)
    {
        if (isDead)
            return;

        hp -= damage;

        if (hpText != null)
            hpText.text = Mathf.Max(0, hp).ToString();

        if (hp <= 0)
        {
            isDead = true;

            if (tutorialManager != null)
                tutorialManager.OnEnemyKilled();

            Destroy(gameObject);
            return;
        }

        StartChase();
    }
}