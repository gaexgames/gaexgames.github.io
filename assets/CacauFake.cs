using UnityEngine;

/// <summary>
/// Cacau Fake v0.3.0: inimigo lento que causa hit-kill ao tocar no jogador.
/// Não existe mais captura, micro-ondas ou sequência de escape.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(CRManager))]
public sealed class CacauFake : MonoBehaviour
{
    [Header("ALVO")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private Transform playerTarget;

    [Header("MOVIMENTO")]
    [SerializeField, Min(0f)] private float approachSpeed = 1.05f;
    [SerializeField, Min(0f)] private float separationRadius = 1.15f;
    [SerializeField, Min(0f)] private float separationStrength = 1.25f;
    [SerializeField, Min(0.05f)] private float grabDistance = 0.62f;

    [Header("IMPACTO")]
    [SerializeField, Min(1f)] private float hitKillDamage = 999999f;
    [SerializeField] private GameObject hitEffectPrefab;
    [SerializeField] private bool useDefaultEffects = true;
    [SerializeField, Min(0.1f)] private float hitEffectLifetime = 0.65f;
    [SerializeField, Min(0f)] private float hitShakeStrength = 0.95f;
    [SerializeField, Min(0f)] private float hitShakeDuration = 0.38f;
    [SerializeField] private Transform cameraShakeTarget;

    private Rigidbody2D body;
    private CRManager ownCR;
    private EnemyBasicMovement basicMovement;
    private CRManager playerCR;
    private bool hitTriggered;
    private float nextPlayerResolveAt;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        ownCR = GetComponent<CRManager>();
        basicMovement = GetComponent<EnemyBasicMovement>();
        if (basicMovement != null && basicMovement.enabled)
            basicMovement.enabled = false;

        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Discrete;

        ResolvePlayerReferences();
        if (cameraShakeTarget == null && Camera.main != null)
            cameraShakeTarget = Camera.main.transform;
        CrocauScreenShake.Prepare(cameraShakeTarget);

        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool != null && hitEffectPrefab != null)
            pool.Prewarm(hitEffectPrefab, 8);
    }

    private void OnEnable()
    {
        hitTriggered = false;
        nextPlayerResolveAt = 0f;
        if (body != null)
        {
            body.simulated = true;
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
        EnemySpawnSystem spawner = EnemySpawnSystem.Instance;
        if (spawner != null && ownCR != null)
            spawner.RegisterIndependentEnemy(ownCR);
    }

    private void FixedUpdate()
    {
        if (body == null || hitTriggered || (ownCR != null && ownCR.IsDead))
            return;

        if (playerCR == null || playerCR.IsDead || !playerCR.gameObject.activeInHierarchy)
        {
            if (Time.time >= nextPlayerResolveAt)
            {
                nextPlayerResolveAt = Time.time + 0.5f;
                ResolvePlayerReferences();
            }
        }

        Transform target = playerTarget != null ? playerTarget : playerRoot;
        if (target == null || !target.gameObject.activeInHierarchy ||
            (playerCR != null && playerCR.IsDead))
        {
            body.velocity = Vector2.zero;
            return;
        }

        Rigidbody2D playerBody = playerCR != null ? playerCR.GetComponent<Rigidbody2D>() : null;
        Vector2 playerPosition = playerBody != null ? playerBody.position : (Vector2)target.position;
        Vector2 toPlayer = playerPosition - body.position;
        float distanceSquared = toPlayer.sqrMagnitude;

        if (distanceSquared <= grabDistance * grabDistance)
        {
            HitPlayer();
            return;
        }

        if (distanceSquared <= 0.0001f)
        {
            body.velocity = Vector2.zero;
            return;
        }

        Vector2 direction = toPlayer.normalized;
        EnemySpawnSystem spawner = EnemySpawnSystem.Instance;
        if (spawner != null && separationRadius > 0f)
        {
            Vector2 separation = spawner.CalculateSeparationVector(transform, body.position, separationRadius);
            direction = (direction + separation * separationStrength).normalized;
        }

        body.MovePosition(body.position + direction * (approachSpeed * Time.fixedDeltaTime));
    }

    private void ResolvePlayerReferences()
    {
        if (playerCR == null || playerCR.IsDead)
            playerCR = CRManager.PlayerInstance;

        if (playerCR != null)
        {
            playerRoot = playerCR.transform;
            if (playerTarget == null)
                playerTarget = playerRoot;
            return;
        }

        if (playerRoot == null)
        {
            GameObject taggedPlayer = GameObject.FindGameObjectWithTag("Player");
            if (taggedPlayer != null)
                playerRoot = taggedPlayer.transform;
        }

        if (playerTarget == null)
            playerTarget = playerRoot;

        if (playerRoot != null)
        {
            playerCR = playerRoot.GetComponent<CRManager>();
            if (playerCR == null) playerCR = playerRoot.GetComponentInChildren<CRManager>(true);
            if (playerCR == null) playerCR = playerRoot.GetComponentInParent<CRManager>();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (hitTriggered || other == null)
            return;
        CRManager touchedCR = other.GetComponentInParent<CRManager>();
        if (touchedCR != null && touchedCR.Type == CRManager.EntityType.Player && !touchedCR.IsDead)
        {
            playerCR = touchedCR;
            playerRoot = touchedCR.transform;
            HitPlayer();
        }
    }

    private void HitPlayer()
    {
        if (hitTriggered || playerCR == null || playerCR.IsDead)
            return;

        hitTriggered = true;
        Vector3 impactPosition = playerCR.transform.position;
        if (useDefaultEffects || hitEffectPrefab != null)
        {
            CrocauEffectFactory.Spawn(
                hitEffectPrefab,
                CrocauEffectFactory.EffectKind.Shockwave,
                impactPosition,
                Vector3.one * 1.65f,
                new Color(1f, 0.2f, 0.08f, 0.95f),
                hitEffectLifetime);
        }

        CrocauScreenShake.Shake(cameraShakeTarget, hitShakeStrength, hitShakeDuration);
        playerCR.TakeDamage(hitKillDamage);

        if (ownCR != null && !ownCR.IsDead)
            ownCR.Kill();
        else
        {
            ObjectPoolManager pool = ObjectPoolManager.Instance;
            if (pool != null) pool.Despawn(gameObject);
            else gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
        EnemySpawnSystem spawner = EnemySpawnSystem.Instance;
        if (spawner != null && ownCR != null)
            spawner.UnregisterIndependentEnemy(ownCR);
    }

    private void OnValidate()
    {
        approachSpeed = Mathf.Max(0f, approachSpeed);
        separationRadius = Mathf.Max(0f, separationRadius);
        separationStrength = Mathf.Max(0f, separationStrength);
        grabDistance = Mathf.Max(0.05f, grabDistance);
        hitKillDamage = Mathf.Max(1f, hitKillDamage);
        hitEffectLifetime = Mathf.Max(0.1f, hitEffectLifetime);
        hitShakeStrength = Mathf.Max(0f, hitShakeStrength);
        hitShakeDuration = Mathf.Max(0f, hitShakeDuration);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.12f, 0.08f, 0.85f);
        Gizmos.DrawWireSphere(transform.position, grabDistance);
    }
}
