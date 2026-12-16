using UnityEngine;

/// <summary>
/// Semente de cacau coletável. Use um prefab com Rigidbody2D, Collider2D
/// e este componente. O spawn/despawn é sempre feito pelo ObjectPoolManager.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Collider2D))]
public sealed class CocoaSeedDrop : MonoBehaviour
{
    [Header("IMÃ")]
    [SerializeField, Min(0.1f)] private float magnetRadius = 3.2f;
    [SerializeField, Min(0.05f)] private float collectRadius = 0.28f;
    [SerializeField, Min(0.1f)] private float magnetSpeed = 9f;
    [SerializeField, Min(0.1f)] private float magnetAcceleration = 24f;

    [Header("NASCIMENTO")]
    [SerializeField, Min(0f)] private float initialImpulse = 1.4f;
    [SerializeField, Min(0f)] private float initialDrag = 2.2f;

    [Header("RECOMPENSA")]
    [SerializeField, Min(0)] private int scorePoints = 25;

    private Rigidbody2D body;
    private Collider2D triggerCollider;
    private CRManager playerCR;
    private bool collected;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        triggerCollider = GetComponent<Collider2D>();
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.drag = initialDrag;
        triggerCollider.isTrigger = true;
    }

    private void OnEnable()
    {
        collected = false;
        playerCR = CRManager.PlayerInstance;
        if (body != null)
        {
            body.simulated = true;
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
            Vector2 impulse = Random.insideUnitCircle;
            if (impulse.sqrMagnitude < 0.001f) impulse = Vector2.up;
            body.AddForce(impulse.normalized * initialImpulse, ForceMode2D.Impulse);
        }
    }

    private void FixedUpdate()
    {
        if (collected || body == null) return;

        if (playerCR == null || playerCR.IsDead || !playerCR.gameObject.activeInHierarchy)
            playerCR = CRManager.PlayerInstance;

        if (playerCR == null || playerCR.IsDead || !playerCR.gameObject.activeInHierarchy)
            return;

        Rigidbody2D playerBody = playerCR.GetComponent<Rigidbody2D>();
        Vector2 playerPosition = playerBody != null
            ? playerBody.position
            : (Vector2)playerCR.transform.position;

        Vector2 toPlayer = playerPosition - body.position;
        float distanceSquared = toPlayer.sqrMagnitude;

        if (distanceSquared <= collectRadius * collectRadius)
        {
            CollectSeed();
            return;
        }

        if (distanceSquared <= magnetRadius * magnetRadius && distanceSquared > 0.0001f)
        {
            Vector2 desiredVelocity = toPlayer.normalized * magnetSpeed;
            body.velocity = Vector2.MoveTowards(
                body.velocity,
                desiredVelocity,
                magnetAcceleration * Time.fixedDeltaTime);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (collected || other == null) return;

        CRManager touched = other.GetComponentInParent<CRManager>();
        if (touched != null && touched.Type == CRManager.EntityType.Player && !touched.IsDead)
        {
            playerCR = touched;
            CollectSeed();
        }
    }

    private void CollectSeed()
    {
        if (collected) return;
        collected = true;
        CocoaWallet.Collect(1, scorePoints);

        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool != null)
            pool.Despawn(gameObject);
        else
            gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
        playerCR = null;
    }

    private void OnValidate()
    {
        magnetRadius = Mathf.Max(0.1f, magnetRadius);
        collectRadius = Mathf.Max(0.05f, collectRadius);
        magnetSpeed = Mathf.Max(0.1f, magnetSpeed);
        magnetAcceleration = Mathf.Max(0.1f, magnetAcceleration);
        initialImpulse = Mathf.Max(0f, initialImpulse);
        initialDrag = Mathf.Max(0f, initialDrag);
        scorePoints = Mathf.Max(0, scorePoints);
    }
}
