using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// IA leve para inimigos do Crocau.
/// Não possui Update/FixedUpdate individual: EnemySpawnSystem chama HordeTick em lotes.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(CRManager))]
public sealed class EnemyBasicMovement : MonoBehaviour
{
    public enum BehaviorProfile { Mixed, Chaser, Flanker, Circler, Charger, Alertor }

    [Header("ALVO")]
    [SerializeField] private Transform target;

    [Header("MOVIMENTO")]
    [Min(0f)] [SerializeField] private float moveSpeed = 3.2f;
    [Min(0f)] [SerializeField] private float stopDistance = 0.72f;
    [Min(0.01f)] [SerializeField] private float movementSmoothing = 12f;

    [Header("COMPORTAMENTO DE HORDA")]
    [SerializeField] private BehaviorProfile behaviorProfile = BehaviorProfile.Mixed;
    [SerializeField, Min(0f)] private float separationRadius = 1.05f;
    [SerializeField, Min(0f)] private float separationStrength = 2.1f;
    [SerializeField, Min(0f)] private float flankStrength = 0.8f;
    [SerializeField, Min(0.1f)] private float chargerSpeedMultiplier = 2.15f;
    [SerializeField, Min(0.1f)] private float chargerCycle = 4.2f;
    [SerializeField, Min(0.05f)] private float chargerDuration = 0.65f;
    [SerializeField, Min(0.1f)] private float alertRadius = 6.5f;
    [SerializeField, Min(0.1f)] private float alertInterval = 4.5f;
    [SerializeField, Min(0.1f)] private float alertDuration = 2.2f;
    [SerializeField, Min(1f)] private float alertSpeedMultiplier = 1.25f;

    [Header("ATAQUE")]
    [Min(0.1f)] [SerializeField] private float attackRange = 0.85f;
    [Min(0.05f)] [SerializeField] private float attackInterval = 1.1f;
    [Min(0f)] [SerializeField] private float damage = 10f;
    [Min(0f)] [SerializeField] private float attackWindup = 0.12f;
    [SerializeField] private bool attackOnlyWhenFacingTarget;
    [SerializeField] private float attackEffectOffset = 0.35f;

    [Header("ANIMAÇÃO SQUISH + IDLE")]
    [SerializeField] private bool enableProceduralSquash = true;
    [SerializeField] private bool animateOnlyWhenOnScreen = true;
    [SerializeField] private Transform squashRoot;
    [Range(0f, 0.3f)] [SerializeField] private float squashAmount = 0.1f;
    [Range(0f, 0.08f)] [SerializeField] private float idleBreathAmount = 0.018f;
    [Min(0.1f)] [SerializeField] private float idleBreathFrequency = 1.15f;
    [Min(0.1f)] [SerializeField] private float bounceFrequency = 3.2f;
    [Min(0.1f)] [SerializeField] private float animationBlendSpeed = 8f;

    [Header("EFEITO DE ATAQUE — OPCIONAL")]
    [SerializeField] private GameObject attackEffectPrefab;
    [Min(0.1f)] [SerializeField] private float effectLifetime = 1.5f;

    [Header("ÁUDIO — OPCIONAL")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip attackSound;
    [SerializeField] private AudioClip hitConfirmSound;
    [Range(0f, 1f)] [SerializeField] private float attackVolume = 0.85f;
    [Range(0f, 1f)] [SerializeField] private float hitConfirmVolume = 0.7f;
    [SerializeField] private Vector2 pitchRange = new Vector2(0.95f, 1.05f);

    private Rigidbody2D body;
    private CRManager ownCR;
    private CRManager overrideTargetCR;
    private Vector2 moveVelocity;
    private Vector3 originalSquashScale;
    private Vector3 squashAppliedMultiplier = Vector3.one;
    private float animationBlend;
    private float nextAttackTime;
    private float attackFinishTime;
    private Vector2 attackDirection;
    private bool isAttacking;
    private BehaviorProfile activeBehavior;
    private float orbitDirection = 1f;
    private float nextChargeAt;
    private float chargeEndsAt;
    private float nextAlertAt;
    private float alertBoostUntil;
    private float alertBoostMultiplier = 1f;
    private static readonly List<ParticleSystem> particleBuffer = new List<ParticleSystem>(32);
    private static readonly HashSet<GameObject> prewarmedAttackEffects = new HashSet<GameObject>();
    private static int prewarmedAttackEffectPoolId;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        ownCR = GetComponent<CRManager>();

        ObjectPoolManager effectPool = ObjectPoolManager.Instance;
        if (effectPool != null)
        {
            int poolId = effectPool.GetInstanceID();
            if (prewarmedAttackEffectPoolId != poolId)
            {
                prewarmedAttackEffectPoolId = poolId;
                prewarmedAttackEffects.Clear();
            }
            if (attackEffectPrefab != null && prewarmedAttackEffects.Add(attackEffectPrefab))
                effectPool.Prewarm(attackEffectPrefab, 12);
        }

        body.bodyType = RigidbodyType2D.Dynamic;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Discrete;

        if (target != null)
        {
            overrideTargetCR = target.GetComponent<CRManager>();
            if (overrideTargetCR == null)
                overrideTargetCR = target.GetComponentInParent<CRManager>();
        }

        if (squashRoot == null)
        {
            Transform visual = transform.Find("Visual");
            if (visual != null)
                squashRoot = visual.Find("SquashRoot");
            if (squashRoot == null)
            {
                SpriteRenderer sprite = GetComponentInChildren<SpriteRenderer>();
                // Se não houver SquashRoot dedicado, usa o próprio transform do sprite.
                // A escala é aplicada multiplicativamente para coexistir com o derretimento do CRManager.
                if (sprite != null && sprite.transform != transform)
                    squashRoot = sprite.transform;
            }
            if (squashRoot == transform)
                squashRoot = null;
        }

        originalSquashScale = squashRoot != null ? squashRoot.localScale : Vector3.one;

        if (audioSource == null && (attackSound != null || hitConfirmSound != null))
            audioSource = GetComponent<AudioSource>();
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }
    }

    private void OnEnable()
    {
        moveVelocity = Vector2.zero;
        animationBlend = 0f;
        isAttacking = false;
        nextAttackTime = Time.time + Random.Range(0.05f, 0.4f);
        orbitDirection = Random.value < 0.5f ? -1f : 1f;
        activeBehavior = behaviorProfile == BehaviorProfile.Mixed
            ? (BehaviorProfile)Random.Range((int)BehaviorProfile.Chaser, (int)BehaviorProfile.Alertor + 1)
            : behaviorProfile;
        nextChargeAt = Time.time + Random.Range(Mathf.Max(0.05f, chargerCycle * 0.25f), Mathf.Max(0.05f, chargerCycle));
        chargeEndsAt = 0f;
        nextAlertAt = Time.time + Random.Range(Mathf.Max(0.05f, alertInterval * 0.25f), Mathf.Max(0.05f, alertInterval));
        alertBoostUntil = 0f;
        alertBoostMultiplier = 1f;

        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.simulated = true;
        }

        EnemySpawnSystem manager = EnemySpawnSystem.Instance;
        if (manager != null)
            manager.RegisterEnemy(this);
    }

    private void OnDisable()
    {
        EnemySpawnSystem manager = EnemySpawnSystem.Instance;
        if (manager != null)
            manager.UnregisterEnemy(this);

        moveVelocity = Vector2.zero;
        isAttacking = false;
        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        ResetSquashScale();
    }

    /// <summary>Chamado em lotes pelo EnemySpawnSystem, nunca por Update individual.</summary>
    public void HordeTick(Transform sharedTarget, CRManager sharedTargetCR, float elapsed, Camera cameraForCulling)
    {
        if (body == null || ownCR == null || ownCR.IsDead)
            return;

        Transform currentTarget = target != null ? target : sharedTarget;
        CRManager currentTargetCR = target != null ? overrideTargetCR : sharedTargetCR;

        if (currentTarget == null || !currentTarget.gameObject.activeInHierarchy ||
            (currentTargetCR != null && currentTargetCR.IsDead))
        {
            isAttacking = false;
            body.velocity = Vector2.zero;
            moveVelocity = Vector2.zero;
            UpdateSquash(elapsed, false);
            return;
        }

        Vector2 delta = (Vector2)currentTarget.position - body.position;
        float distanceSquared = delta.sqrMagnitude;
        float attackRangeSquared = attackRange * attackRange;

        if (isAttacking)
        {
            body.velocity = Vector2.zero;
            moveVelocity = Vector2.zero;

            if (Time.time >= attackFinishTime)
            {
                isAttacking = false;
                TryFinishAttack(currentTarget, currentTargetCR);
            }
        }
        else if (distanceSquared <= attackRangeSquared && Time.time >= nextAttackTime)
        {
            isAttacking = true;
            attackFinishTime = Time.time + attackWindup;
            nextAttackTime = Time.time + attackInterval;
            attackDirection = distanceSquared > 0.0001f ? delta.normalized : Vector2.right;
            body.velocity = Vector2.zero;
            moveVelocity = Vector2.zero;
            PlaySound(attackSound, attackVolume);

            if (attackWindup <= 0f)
            {
                isAttacking = false;
                TryFinishAttack(currentTarget, currentTargetCR);
            }
        }
        else
        {
            EnemySpawnSystem manager = EnemySpawnSystem.Instance;
            Vector2 desiredVelocity = Vector2.zero;
            if (distanceSquared > stopDistance * stopDistance)
            {
                Vector2 direct = delta.normalized;
                Vector2 tangent = new Vector2(-direct.y, direct.x) * orbitDirection;
                Vector2 direction = direct;
                float speedMultiplier = manager != null ? manager.EnemySpeedMultiplier : 1f;

                if (activeBehavior == BehaviorProfile.Flanker && distanceSquared > attackRange * attackRange * 2.2f)
                    direction = (direct + tangent * flankStrength).normalized;
                else if (activeBehavior == BehaviorProfile.Circler && distanceSquared > attackRange * attackRange * 2.5f)
                    direction = (direct * 0.52f + tangent * (0.9f + flankStrength * 0.2f)).normalized;
                else if (activeBehavior == BehaviorProfile.Alertor)
                    direction = (direct + tangent * 0.18f).normalized;
                else if (activeBehavior == BehaviorProfile.Charger)
                {
                    if (Time.time >= nextChargeAt && Time.time >= chargeEndsAt)
                    {
                        chargeEndsAt = Time.time + chargerDuration;
                        nextChargeAt = Time.time + chargerCycle;
                    }
                    if (Time.time < chargeEndsAt)
                        speedMultiplier *= chargerSpeedMultiplier;
                }

                if (activeBehavior == BehaviorProfile.Alertor && manager != null && Time.time >= nextAlertAt)
                {
                    manager.AlertNearbyEnemies(body.position, alertRadius, alertDuration, alertSpeedMultiplier);
                    nextAlertAt = Time.time + alertInterval;
                }

                if (Time.time < alertBoostUntil)
                    speedMultiplier *= alertBoostMultiplier;
                else
                    alertBoostMultiplier = 1f;

                Vector2 separation = manager != null
                    ? manager.CalculateSeparationVector(transform, body.position, separationRadius)
                    : Vector2.zero;
                desiredVelocity = direction * moveSpeed * speedMultiplier + separation * separationStrength;
                desiredVelocity = Vector2.ClampMagnitude(desiredVelocity, moveSpeed * speedMultiplier * 1.65f);
            }
            else if (manager != null && separationStrength > 0f)
            {
                // Mesmo no alcance de ataque, evita que vários inimigos ocupem o mesmo ponto.
                Vector2 separation = manager.CalculateSeparationVector(transform, body.position, separationRadius);
                desiredVelocity = Vector2.ClampMagnitude(separation * separationStrength * 0.45f, moveSpeed * 0.55f);
            }

            float blend = 1f - Mathf.Exp(-movementSmoothing * elapsed);
            moveVelocity = Vector2.Lerp(moveVelocity, desiredVelocity, blend);
            body.velocity = moveVelocity;
        }

        bool animate = enableProceduralSquash;
        if (animate && animateOnlyWhenOnScreen && cameraForCulling != null)
            animate = IsInsideCamera(cameraForCulling, transform.position);
        UpdateSquash(elapsed, animate);
    }

    /// <summary>Recebe um aviso de outro inimigo e acelera temporariamente sua perseguição.</summary>
    public void ApplyHordeAlert(float duration, float speedMultiplier)
    {
        alertBoostUntil = Mathf.Max(alertBoostUntil, Time.time + Mathf.Max(0.1f, duration));
        alertBoostMultiplier = Mathf.Max(alertBoostMultiplier, Mathf.Clamp(speedMultiplier, 1f, 2.5f));
    }

    private void TryFinishAttack(Transform currentTarget, CRManager currentTargetCR)
    {
        if (currentTarget == null || !currentTarget.gameObject.activeInHierarchy)
            return;

        Vector2 delta = (Vector2)currentTarget.position - body.position;
        float finalRange = attackRange + 0.2f;
        if (delta.sqrMagnitude > finalRange * finalRange)
            return;

        if (attackOnlyWhenFacingTarget && Vector2.Dot((Vector2)transform.right, attackDirection) <= 0.25f)
            return;

        if (currentTargetCR == null)
        {
            currentTargetCR = currentTarget.GetComponent<CRManager>();
            if (currentTargetCR == null)
                currentTargetCR = currentTarget.GetComponentInParent<CRManager>();
        }

        if (currentTargetCR == null || currentTargetCR.IsDead)
            return;

        currentTargetCR.TakeDamage(damage);
        PlaySound(hitConfirmSound, hitConfirmVolume);
        SpawnAttackEffect(body.position + attackDirection * attackEffectOffset);
    }

    private void UpdateSquash(float elapsed, bool animate)
    {
        if (squashRoot == null)
            return;

        if (!animate)
        {
            ResetSquashScale();
            animationBlend = 0f;
            return;
        }

        bool moving = moveVelocity.sqrMagnitude > 0.015f;
        animationBlend = Mathf.MoveTowards(animationBlend, moving ? 1f : 0f, animationBlendSpeed * elapsed);
        float movementWave = Mathf.Sin(Time.time * bounceFrequency * Mathf.PI * 2f);
        float idleWave = Mathf.Sin(Time.time * idleBreathFrequency * Mathf.PI * 2f);
        float idleWeight = 1f - animationBlend;
        float stretch = movementWave * squashAmount * animationBlend + idleWave * idleBreathAmount * idleWeight;

        Vector3 current = squashRoot.localScale;
        Vector3 baseScale = new Vector3(
            current.x / Mathf.Max(0.01f, squashAppliedMultiplier.x),
            current.y / Mathf.Max(0.01f, squashAppliedMultiplier.y),
            current.z);
        float xMultiplier = Mathf.Max(0.01f, 1f - stretch * 0.65f);
        float yMultiplier = Mathf.Max(0.01f, 1f + stretch);
        squashRoot.localScale = new Vector3(baseScale.x * xMultiplier, baseScale.y * yMultiplier, baseScale.z);
        squashAppliedMultiplier = new Vector3(xMultiplier, yMultiplier, 1f);
    }

    private void ResetSquashScale()
    {
        if (squashRoot == null) return;
        Vector3 current = squashRoot.localScale;
        squashRoot.localScale = new Vector3(
            current.x / Mathf.Max(0.01f, squashAppliedMultiplier.x),
            current.y / Mathf.Max(0.01f, squashAppliedMultiplier.y),
            current.z);
        squashAppliedMultiplier = Vector3.one;
    }

    private static bool IsInsideCamera(Camera cam, Vector3 worldPosition)
    {
        Vector3 viewport = cam.WorldToViewportPoint(worldPosition);
        return viewport.z > 0f && viewport.x >= -0.08f && viewport.x <= 1.08f &&
               viewport.y >= -0.08f && viewport.y <= 1.08f;
    }

    private void SpawnAttackEffect(Vector3 position)
    {
        if (attackEffectPrefab == null)
            return;

        ObjectPoolManager pool = ObjectPoolManager.Instance;
        GameObject effect = pool != null
            ? pool.Spawn(attackEffectPrefab, position, Quaternion.identity)
            : null;

        if (effect == null)
            return;

        particleBuffer.Clear();
        effect.GetComponentsInChildren(true, particleBuffer);
        for (int i = 0; i < particleBuffer.Count; i++)
        {
            particleBuffer[i].Clear(true);
            particleBuffer[i].Play(true);
        }
        particleBuffer.Clear();
        pool.ReturnAfter(effect, effectLifetime);
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip == null || audioSource == null)
            return;

        audioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
        audioSource.PlayOneShot(clip, volume);
        audioSource.pitch = 1f;
    }

    private void OnValidate()
    {
        attackInterval = Mathf.Max(0.05f, attackInterval);
        movementSmoothing = Mathf.Max(0.01f, movementSmoothing);
        separationRadius = Mathf.Max(0f, separationRadius);
        separationStrength = Mathf.Max(0f, separationStrength);
        chargerCycle = Mathf.Max(0.1f, chargerCycle);
        chargerDuration = Mathf.Max(0.05f, chargerDuration);
        alertInterval = Mathf.Max(0.1f, alertInterval);
        alertDuration = Mathf.Max(0.1f, alertDuration);
        alertRadius = Mathf.Max(0.1f, alertRadius);
        idleBreathFrequency = Mathf.Max(0.1f, idleBreathFrequency);
        pitchRange.x = Mathf.Clamp(pitchRange.x, 0.1f, 3f);
        pitchRange.y = Mathf.Clamp(pitchRange.y, pitchRange.x, 3f);
    }
}
