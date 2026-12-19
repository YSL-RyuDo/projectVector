using UnityEngine;

public class PipeMove : MonoBehaviour
{
    // 난이도 배율. PipeSpawner가 올림
    public static float SpeedMultiplier = 1f;

    [SerializeField] private float speed = 3f;

    private void Update()
    {
        transform.position += Vector3.left * speed * SpeedMultiplier * Time.deltaTime;

        if (transform.position.x < -12f)
        {
            Destroy(gameObject);
        }
    }
}