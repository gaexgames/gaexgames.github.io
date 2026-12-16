using UnityEngine;

/// <summary>
/// Controla somente a habilidade de ataque do Cacau Atirador.
/// A arma acompanha o jogador e dispara automaticamente com uma pequena imprecisao.
/// Nao depende do GunBase e nunca aplica dano a outros cacaus.
/// </summary>
[DisallowMultipleComponent]
public sealed class CacauAtirador : MonoBehaviour
{
    [Header("ALVO — JOGADOR")]
    [Tooltip("Arraste aqui o objeto raiz do jogador. Se ficar vazio, o script procura pela tag configurada.")]
    [SerializeField] private Transform playerTarget;
    [SerializeField] private bool findPlayerByTag = true;
    [SerializeField] private string playerTag = "Player";
    [SerializeField, Min(0.1f)] private float targetSearchInterval = 1f;

    [Header("ARMA / HIERARQUIA")]
    [Tooltip("Pivo que gira para apontar a AK. Se vazio, usa este Transform.")]
    [SerializeField] private Transform weaponPivot;
    [Tooltip("Ponto de onde saem os tiros. Se vazio, usa o pivo da arma.")]
    [SerializeField] private Transform muzzlePoint;
    [Tooltip("Sprite visual da arma. Opcional; usado apenas para inverter a arma ao mirar para a esquerda.")]
    [SerializeField] private Transform weaponVisual;
    [SerializeField] private bool flipWeaponWhenAimingLeft = true;
    [SerializeField] private float aimAngleOffset = 0f;
    [SerializeField, Min(1f)] private float aimRotationSpeed = 540f;

    [Header("ATAQUE")]
    [SerializeField, Min(0f)] private float damage = 8f;
    [Tooltip("Disparos por segundo. Exemplo: 2 = dois tiros por segundo.")]
    [SerializeField, Min(0.05f)] private float shotsPerSecond = 2f;
    [SerializeField, Min(0.1f)] private float range = 10f;
    [Tooltip("Erro aleatorio aplicado a cada disparo, em graus. Valores maiores deixam a mira menos precisa.")]
    [SerializeField, Range(0f, 45f)] private float inaccuracyAngle = 9f;

    [Header("RAYCAST / COLISOES")]
    [SerializeField] private LayerMask hitLayers = Physics2D.DefaultRaycastLayers;
    [Tooltip("Tamanho do buffer reutilizado pelo Raycast. Nao e alocado novamente durante os tiros.")]
    [SerializeField, Min(4)] private int raycastBufferSize = 24;
    [Tooltip("Raiz do proprio Cacau Atirador. Colisores nela e nos filhos serao ignorados.")]
    [SerializeField] private Transform enemyRoot;

    [Header("EFEITOS OPCIONAIS")]
    [Tooltip("LineRenderer ja existente na cena/prefab. E reutilizado em todos os disparos.")]
    [SerializeField] private LineRenderer bulletTracer;
    [SerializeField, Min(0.01f)] private float tracerDuration = 0.06f;
    [SerializeField] private ParticleSystem muzzleFlash;
    [SerializeField] private ParticleSystem impactEffect;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip shotSound;
    [SerializeField, Range(0f, 1f)] private float shotVolume = 0.8f;

    private const float DirectionEpsilon = 0.0001f;

    private RaycastHit2D[] raycastBuffer;
    private CRManager playerCR;
    private Transform playerRoot;
    private float nextShotTime;
    private float nextTargetSearchTime;
    private float tracerTimeRemaining;
    private bool targetComponentsCached;
    private bool invalidTagWarningShown;
    private Vector3 weaponVisualStartScale;

    private void Awake()
    {
        if (weaponPivot == null)
            weaponPivot = transform;

        if (muzzlePoint == null)
            muzzlePoint = weaponPivot;

        if (enemyRoot == null)
            enemyRoot = transform;

        if (weaponVisual != null)
            weaponVisualStartScale = weaponVisual.localScale;

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        raycastBuffer = new RaycastHit2D[Mathf.Max(4, raycastBufferSize)];

        if (bulletTracer != null)
        {
            bulletTracer.useWorldSpace = true;
            bulletTracer.positionCount = 2;
            bulletTracer.enabled = false;
        }

        if (playerTarget != null)
            CachePlayerComponents();
    }

    private void Update()
    {
        UpdateTracer();

        if (playerTarget == null)
        {
            TryFindPlayer();
            return;
        }

        if (!targetComponentsCached)
            CachePlayerComponents();

        Vector2 origin = muzzlePoint != null
            ? (Vector2)muzzlePoint.position
            : (Vector2)weaponPivot.position;

        Vector2 toPlayer = (Vector2)playerTarget.position - origin;
        float distanceSquared = toPlayer.sqrMagnitude;

        if (distanceSquared <= DirectionEpsilon)
            return;

        Vector2 aimDirection = toPlayer / Mathf.Sqrt(distanceSquared);
        RotateWeapon(aimDirection);

        if (distanceSquared <= range * range && Time.time >= nextShotTime)
            Shoot(aimDirection, origin);
    }

    private void TryFindPlayer()
    {
        if (!findPlayerByTag || Time.time < nextTargetSearchTime)
            return;

        nextTargetSearchTime = Time.time + Mathf.Max(0.1f, targetSearchInterval);

        GameObject foundPlayer;
        try
        {
            foundPlayer = GameObject.FindGameObjectWithTag(playerTag);
        }
        catch (UnityException)
        {
            if (!invalidTagWarningShown)
            {
                invalidTagWarningShown = true;
                Debug.LogWarning("CacauAtirador: a tag configurada para o jogador nao existe. Defina uma tag valida ou arraste o jogador no Inspector.", this);
            }
            return;
        }

        if (foundPlayer == null)
            return;

        playerTarget = foundPlayer.transform;
        CachePlayerComponents();
    }

    private void CachePlayerComponents()
    {
        targetComponentsCached = true;
        playerCR = null;
        playerRoot = playerTarget;

        if (playerTarget == null)
            return;

        // Primeiro tenta no proprio objeto e nos pais; depois nos filhos.
        playerCR = playerTarget.GetComponent<CRManager>();
        if (playerCR == null)
            playerCR = playerTarget.GetComponentInParent<CRManager>();

        if (playerCR != null)
        {
            playerRoot = playerCR.transform;
        }
        else
        {
            playerCR = playerTarget.GetComponentInChildren<CRManager>();
            playerRoot = playerTarget;
        }

        if (playerCR == null)
            Debug.LogWarning("CacauAtirador: o jogador nao possui CRManager. A mira funciona, mas os tiros nao poderao aplicar dano.", this);
    }

    private void RotateWeapon(Vector2 direction)
    {
        float desiredAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + aimAngleOffset;
        float currentAngle = weaponPivot.eulerAngles.z;
        float newAngle = Mathf.MoveTowardsAngle(
            currentAngle,
            desiredAngle,
            aimRotationSpeed * Time.deltaTime);

        weaponPivot.rotation = Quaternion.Euler(0f, 0f, newAngle);

        if (weaponVisual != null && flipWeaponWhenAimingLeft)
        {
            float ySign = direction.x < 0f ? -1f : 1f;
            weaponVisual.localScale = new Vector3(
                weaponVisualStartScale.x,
                Mathf.Abs(weaponVisualStartScale.y) * ySign,
                weaponVisualStartScale.z);
        }
    }

    private void Shoot(Vector2 aimDirection, Vector2 origin)
    {
        nextShotTime = Time.time + (1f / Mathf.Max(0.05f, shotsPerSecond));

        // A arma mira no jogador, mas cada disparo recebe um pequeno desvio aleatorio.
        float spread = Random.Range(-inaccuracyAngle, inaccuracyAngle);
        Vector2 shotDirection = RotateDirection(aimDirection, spread);

        int hitCount = Physics2D.RaycastNonAlloc(
            origin,
            shotDirection,
            raycastBuffer,
            range,
            hitLayers);

        RaycastHit2D nearestHit = default;
        float nearestDistance = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            Collider2D candidate = raycastBuffer[i].collider;
            if (candidate == null || IsOwnCollider(candidate.transform))
                continue;

            float hitDistance = raycastBuffer[i].distance;
            if (hitDistance < nearestDistance)
            {
                nearestDistance = hitDistance;
                nearestHit = raycastBuffer[i];
            }
        }

        Vector2 end = origin + shotDirection * range;
        bool didHit = nearestHit.collider != null;

        if (didHit)
        {
            end = nearestHit.point;

            // Dano so e aplicado se o primeiro alvo atingido pertencer ao jogador.
            // Outros cacaus e objetos podem bloquear visualmente o tiro, mas nunca recebem dano.
            if (IsPlayerCollider(nearestHit.collider.transform) &&
                playerCR != null &&
                !playerCR.IsDead &&
                damage > 0f)
            {
                playerCR.TakeDamage(damage);
                PlayImpactEffect(nearestHit.point, shotDirection);
            }
        }

        ShowTracer(origin, end);
        PlayShotEffects();
    }

    private Vector2 RotateDirection(Vector2 direction, float angleDegrees)
    {
        float radians = angleDegrees * Mathf.Deg2Rad;
        float sin = Mathf.Sin(radians);
        float cos = Mathf.Cos(radians);

        return new Vector2(
            direction.x * cos - direction.y * sin,
            direction.x * sin + direction.y * cos);
    }

    private bool IsOwnCollider(Transform candidate)
    {
        return candidate == enemyRoot || candidate.IsChildOf(enemyRoot);
    }

    private bool IsPlayerCollider(Transform candidate)
    {
        return playerRoot != null &&
               (candidate == playerRoot || candidate.IsChildOf(playerRoot));
    }

    private void ShowTracer(Vector2 start, Vector2 end)
    {
        if (bulletTracer == null)
            return;

        bulletTracer.SetPosition(0, start);
        bulletTracer.SetPosition(1, end);
        bulletTracer.enabled = true;
        tracerTimeRemaining = tracerDuration;
    }

    private void UpdateTracer()
    {
        if (bulletTracer == null || !bulletTracer.enabled)
            return;

        tracerTimeRemaining -= Time.deltaTime;
        if (tracerTimeRemaining <= 0f)
            bulletTracer.enabled = false;
    }

    private void PlayShotEffects()
    {
        if (muzzleFlash != null)
            muzzleFlash.Play(true);

        if (audioSource != null && shotSound != null)
            audioSource.PlayOneShot(shotSound, shotVolume);
    }

    private void PlayImpactEffect(Vector2 position, Vector2 direction)
    {
        if (impactEffect == null)
            return;

        Transform effectTransform = impactEffect.transform;
        effectTransform.position = position;
        effectTransform.rotation = Quaternion.FromToRotation(Vector3.right, direction);
        impactEffect.Play(true);
    }

    private void OnDisable()
    {
        if (bulletTracer != null)
            bulletTracer.enabled = false;

        tracerTimeRemaining = 0f;
    }

    private void OnValidate()
    {
        shotsPerSecond = Mathf.Max(0.05f, shotsPerSecond);
        range = Mathf.Max(0.1f, range);
        raycastBufferSize = Mathf.Max(4, raycastBufferSize);
        targetSearchInterval = Mathf.Max(0.1f, targetSearchInterval);
        tracerDuration = Mathf.Max(0.01f, tracerDuration);
    }
}
