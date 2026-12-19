using UnityEngine;

public class CloudScroll : MonoBehaviour
{
    [SerializeField] private float speed = 0.05f;

    private Material mat;
    private Vector2 offset;

    private void Start()
    {
        mat = GetComponent<Renderer>().material;
    }

    private void Update()
    {
        offset.x += speed * Time.deltaTime;
        if (offset.x > 1f) offset.x -= 1f;

        mat.mainTextureOffset = offset;
    }
}