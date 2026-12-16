using UnityEngine;

/// <summary>
/// Anima inimigos sem EnemyBasicMovement com squash/stretch e respiração procedural.
/// O efeito atua somente no visual, nunca no Rigidbody2D ou nos colliders.
/// </summary>
[DisallowMultipleComponent]
public sealed class CrocauSquashAnimator : MonoBehaviour
{
    [SerializeField] private Transform visualRoot;
    [SerializeField, Range(0f, 0.25f)] private float movementSquash = 0.095f;
    [SerializeField, Range(0f, 0.08f)] private float idleBreath = 0.022f;
    [SerializeField, Min(0.1f)] private float movementFrequency = 3.2f;
    [SerializeField, Min(0.1f)] private float idleFrequency = 1.25f;
    [SerializeField, Min(0.1f)] private float blendSpeed = 8f;

    private Rigidbody2D body;
    private Vector3 baseScale;
    private Quaternion baseRotation;
    private float movementBlend;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        if (visualRoot == null)
        {
            Transform namedVisual = transform.Find("Visual/SquashRoot");
            if (namedVisual == null) namedVisual = transform.Find("SquashRoot");
            if (namedVisual != null)
                visualRoot = namedVisual;
            else
            {
                SpriteRenderer sprite = GetComponentInChildren<SpriteRenderer>(true);
                Transform mainVisual = transform.Find("Visual");
                if (sprite != null && sprite.transform != transform && sprite.transform != mainVisual)
                    visualRoot = sprite.transform;
            }
        }

        if (visualRoot == transform)
            visualRoot = null;
        if (visualRoot != null)
        {
            baseScale = visualRoot.localScale;
            baseRotation = visualRoot.localRotation;
        }
    }

    private void Update()
    {
        if (visualRoot == null) return;

        Vector2 velocity = body != null ? body.velocity : Vector2.zero;
        bool moving = velocity.sqrMagnitude > 0.025f;
        movementBlend = Mathf.MoveTowards(movementBlend, moving ? 1f : 0f, blendSpeed * Time.deltaTime);

        float movementWave = Mathf.Sin(Time.time * movementFrequency * Mathf.PI * 2f);
        float idleWave = Mathf.Sin(Time.time * idleFrequency * Mathf.PI * 2f);
        float stretch = movementWave * movementSquash * movementBlend + idleWave * idleBreath * (1f - movementBlend);
        visualRoot.localScale = new Vector3(
            baseScale.x * (1f - stretch * 0.65f),
            baseScale.y * (1f + stretch),
            baseScale.z);
        float idleTilt = idleWave * 1.1f * (1f - movementBlend);
        visualRoot.localRotation = baseRotation * Quaternion.Euler(0f, 0f, idleTilt);
    }

    private void OnDisable()
    {
        movementBlend = 0f;
        if (visualRoot != null)
        {
            visualRoot.localScale = baseScale;
            visualRoot.localRotation = baseRotation;
        }
    }
}
