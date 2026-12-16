using UnityEngine;

/// <summary>
/// Sistema 2D de arma do Crocau.
/// Mantém mira, tiro, dano, recoil, shake e efeitos visuais.
/// Usa RaycastNonAlloc e reutiliza rastros/efeitos para reduzir GC e Instantiate/Destroy.
/// </summary>
[DisallowMultipleComponent]
public class GunBase : MonoBehaviour
{
    public enum AimInputMode
    {
        AutoDetect,
        Mouse,
        MobileJoystick,
        AutoNearestEnemy
    }

    [Header("INPUT")]
    [SerializeField] private AimInputMode inputMode = AimInputMode.AutoNearestEnemy;
    [SerializeField] private Camera aimCamera;
    [SerializeField] private int mouseButton = 0;
    [Tooltip("Arraste aqui o RectTransform do Handle do joystick de mira.")]
    [SerializeField] private RectTransform mobileAimHandle;
    [SerializeField] private AimJoystick aimJoystick;
    [SerializeField, Min(0f)] private float mobileAimDeadZone = 8f;
    [Tooltip("Quando ativado, basta mover o joystick para mirar e atirar no mobile.")]
    [SerializeField] private bool mobileAutoFire = true;

    [Header("AIM / HIERARQUIA")]
    [Tooltip("Pivô que gira para apontar a arma. Se vazio, usa este Transform.")]
    [SerializeField] private Transform rotationRoot;
    [Tooltip("Ponto de onde saem o Raycast e os efeitos de disparo.")]
    [SerializeField] private Transform muzzlePoint;
    [Tooltip("Transform visual do sprite da arma. Recebe o recoil e o flip horizontal.")]
    [SerializeField] private Transform weaponVisual;
    [SerializeField] private bool flipWeaponWhenAimingLeft = true;
    [SerializeField] private float aimAngleOffset;
    [Tooltip("Raiz do jogador. Se vazio, usa transform.root para ignorar os próprios colliders.")]
    [SerializeField] private Transform ownerRoot;

    [Header("ATRIBUTOS DA ARMA")]
    [SerializeField, Min(0f)] private float damage = 10f;
    [Tooltip("Disparos por segundo. Ex.: 5 = cinco tiros por segundo.")]
    [SerializeField, Min(0.01f)] private float shotsPerSecond = 6f;
    [SerializeField, Min(0.1f)] private float range = 12f;
    [SerializeField] private LayerMask hitLayers = Physics2D.DefaultRaycastLayers;
    [Header("MULTISHOT / PERFURAÇÃO / CRÍTICO")]
    [SerializeField, Min(1)] private int projectileCount = 1;
    [SerializeField, Range(0f, 90f)] private float spreadAngle = 18f;
    [SerializeField, Min(0)] private int pierceCount;
    [SerializeField, Range(0f, 1f)] private float critChance = 0.08f;
    [SerializeField, Min(1f)] private float critMultiplier = 2f;
    [SerializeField, Min(0f)] private float physicalRecoilImpulse = 0.7f;
    [Tooltip("Impulso aplicado ao Rigidbody2D de inimigos atingidos.")]
    [SerializeField, Min(0f)] private float knockbackForce = 3.5f;
    [SerializeField] private GameObject criticalEffectPrefab;
    [SerializeField] private bool useDefaultEffects = true;

    [Header("RAYCAST OTIMIZADO")]
    [Tooltip("Quantidade máxima de colisores lidos por disparo. Aumente se muitos colliders puderem ficar no alcance.")]
    [SerializeField, Min(8)] private int raycastBufferSize = 32;

    [Header("RECOIL DO SPRITE")]
    [SerializeField, Min(0f)] private float recoilDistance = 0.12f;
    [SerializeField, Min(0f)] private float recoilRotation = 5f;
    [SerializeField, Min(0.01f)] private float recoilReturnSpeed = 18f;

    [Header("CAMERA SHAKE")]
    [Tooltip("Recomendado: um objeto-pivô separado da câmera que segue o jogador.")]
    [SerializeField] private Transform cameraShakeTarget;
    [SerializeField, Min(0f)] private float shotShake = 0.035f;
    [SerializeField, Min(0f)] private float shotShakeDuration = 0.07f;
    [SerializeField, Min(0f)] private float hitShake = 0.075f;
    [SerializeField, Min(0f)] private float hitShakeDuration = 0.11f;

    [Header("PREFABS OPCIONAIS — DEIXE VAZIO PARA USAR OS EFEITOS PADRÃO")]
    [Tooltip("Prefab do clarão na boca da arma.")]
    [SerializeField] private GameObject muzzleFlashPrefab;
    [Tooltip("Prefab do rastro do tiro. Se usado, precisa ter um LineRenderer.")]
    [SerializeField] private GameObject bulletTrailPrefab;
    [Tooltip("Prefab de faíscas ao atingir cenário/objetos sem CRManager.")]
    [SerializeField] private GameObject impactSparkPrefab;
    [Tooltip("Prefab de impacto quando o tiro acerta um inimigo com CRManager.")]
    [SerializeField] private GameObject enemyHitPrefab;
    [SerializeField, Min(0.05f)] private float customEffectLifetime = 1.5f;

    [Header("EFEITOS PADRÃO")]
    [SerializeField, Min(0.01f)] private float tracerDuration = 0.055f;
    [SerializeField, Min(0f)] private float tracerWidth = 0.055f;
    [SerializeField] private Color tracerColor = new Color(1f, 0.78f, 0.32f, 1f);
    [SerializeField] private Color muzzleColor = new Color(1f, 0.82f, 0.42f, 1f);
    [SerializeField] private Color impactColor = new Color(1f, 0.55f, 0.16f, 1f);
    [SerializeField] private Color enemyHitColor = new Color(0.72f, 0.30f, 0.13f, 1f);

    [Header("SONS")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip shotSound;
    [SerializeField] private AudioClip enemyHitSound;
    [SerializeField] private AudioClip surfaceImpactSound;
    [SerializeField, Range(0f, 1f)] private float shotVolume = 0.8f;
    [SerializeField, Range(0f, 1f)] private float hitVolume = 0.9f;

    [Header("DEBUG")]
    [SerializeField] private bool drawRaycastGizmo = true;

    private float nextShotTime;
    private Vector2 currentAimDirection = Vector2.right;

    // Valores originais da arma. Os estados da BdE aplicam modificadores sobre eles,
    // evitando acumular bônus/penalidades quando o jogador troca de estado.
    private float baseDamage;
    private float baseShotsPerSecond;
    private float baseRange;
    private bool baseAttributesCaptured;

    // Modificadores separados: a Barra da Essência e os poderes não se sobrescrevem.
    private float essenceDamageDelta;
    private float essenceShotsPerSecondDelta;
    private float powerDamageMultiplier = 1f;
    private float powerShotsPerSecondMultiplier = 1f;
    private float adrenalineFireRateMultiplier = 1f;
    private float comboFireRateMultiplier = 1f;
    private int essencePierceBonus;
    private int powerPierceBonus;
    private int powerProjectileBonus;
    private float powerCritChanceBonus;
    private float powerCritDamageMultiplier = 1f;
    private float powerRangeMultiplier = 1f;
    private float powerLifestealOnHitRatio;
    private float powerRecoilMultiplier = 1f;

    private Vector3 visualStartLocalPosition;
    private Quaternion visualStartLocalRotation;
    private Vector3 visualStartLocalScale;
    private Vector3 recoilOffset;
    private float recoilAngleOffset;

    private RaycastHit2D[] raycastBuffer;
    private readonly Collider2D[] aimTargetBuffer = new Collider2D[96];
    private readonly CRManager[] piercedTargetBuffer = new CRManager[64];
    private Rigidbody2D ownerBody;
    private bool raycastBufferWarningShown;

    private void Awake()
    {
        CaptureBaseAttributes();

        if (rotationRoot == null) rotationRoot = transform;
        if (aimCamera == null) aimCamera = Camera.main;
        if (ownerRoot == null) ownerRoot = transform.root;

        if (weaponVisual == null)
        {
            SpriteRenderer sprite = GetComponentInChildren<SpriteRenderer>();
            if (sprite != null) weaponVisual = sprite.transform;
        }

        if (weaponVisual != null)
        {
            visualStartLocalPosition = weaponVisual.localPosition;
            visualStartLocalRotation = weaponVisual.localRotation;
            visualStartLocalScale = weaponVisual.localScale;
        }

        if (muzzlePoint == null) muzzlePoint = rotationRoot;
        if (aimJoystick == null && mobileAimHandle != null)
            aimJoystick = mobileAimHandle.GetComponentInParent<AimJoystick>();
        if (ownerRoot != null)
        {
            ownerBody = ownerRoot.GetComponent<Rigidbody2D>();
            if (ownerBody == null) ownerBody = ownerRoot.GetComponentInParent<Rigidbody2D>();
        }

        if (!audioSource && (shotSound != null || enemyHitSound != null || surfaceImpactSound != null))
            audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        if (cameraShakeTarget == null && Camera.main != null)
            cameraShakeTarget = Camera.main.transform;
        CrocauScreenShake.Prepare(cameraShakeTarget);

        raycastBuffer = new RaycastHit2D[Mathf.Max(8, raycastBufferSize)];
        PrewarmCustomEffects();
    }


    private void PrewarmCustomEffects()
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;
        if (criticalEffectPrefab != null) pool.Prewarm(criticalEffectPrefab, 16);
        if (muzzleFlashPrefab != null) pool.Prewarm(muzzleFlashPrefab, 12);
        if (bulletTrailPrefab != null) pool.Prewarm(bulletTrailPrefab, 32);
        if (impactSparkPrefab != null) pool.Prewarm(impactSparkPrefab, 8);
        if (enemyHitPrefab != null) pool.Prewarm(enemyHitPrefab, 16);
    }

    private void CaptureBaseAttributes()
    {
        if (baseAttributesCaptured) return;
        baseDamage = damage;
        baseShotsPerSecond = shotsPerSecond;
        baseRange = range;
        baseAttributesCaptured = true;
    }

    /// <summary>
    /// Aplica modificadores absolutos da Barra da Essência sobre os valores originais.
    /// shotsPerSecondDelta é medido em disparos por segundo.
    /// </summary>
    public void SetEssenceModifiers(float damageDelta, float shotsPerSecondDelta)
    {
        CaptureBaseAttributes();
        essenceDamageDelta = damageDelta;
        essenceShotsPerSecondDelta = shotsPerSecondDelta;
        RefreshModifiedAttributes();
    }

    /// <summary>
    /// Aplica multiplicadores dos poderes sem sobrescrever os modificadores da BdE.
    /// Multiplicadores 1 = neutro; 1.2 = +20%; 0.8 = -20%.
    /// </summary>
    public void SetPowerMultipliers(float damageMultiplier, float shotsPerSecondMultiplier)
    {
        CaptureBaseAttributes();
        powerDamageMultiplier = Mathf.Clamp(damageMultiplier, 0.1f, 5f);
        powerShotsPerSecondMultiplier = Mathf.Clamp(shotsPerSecondMultiplier, 0.1f, 5f);
        RefreshModifiedAttributes();
    }

    private void RefreshModifiedAttributes()
    {
        damage = Mathf.Max(0f, (baseDamage + essenceDamageDelta) * powerDamageMultiplier);
        shotsPerSecond = Mathf.Max(0.01f, (baseShotsPerSecond + essenceShotsPerSecondDelta) * powerShotsPerSecondMultiplier * adrenalineFireRateMultiplier * comboFireRateMultiplier);
        range = Mathf.Max(0.1f, baseRange * powerRangeMultiplier);
    }

    /// <summary>Adiciona modificadores mecânicos procedurais sem sobrescrever BdE ou poderes de atributos.</summary>
    public void SetPowerMutationModifiers(int extraProjectiles, int extraPierce, float critChanceBonus)
    {
        powerProjectileBonus = Mathf.Clamp(extraProjectiles, 0, 8);
        powerPierceBonus = Mathf.Clamp(extraPierce, 0, 12);
        powerCritChanceBonus = Mathf.Clamp(critChanceBonus, -0.5f, 0.75f);
    }

    public void SetEssencePierceBonus(int amount) => essencePierceBonus = Mathf.Clamp(amount, 0, 8);
    public void SetAdrenalineFireRateMultiplier(float multiplier)
    {
        adrenalineFireRateMultiplier = Mathf.Clamp(multiplier, 0.1f, 3f);
        RefreshModifiedAttributes();
    }
    public void SetComboFireRateMultiplier(float multiplier)
    {
        comboFireRateMultiplier = Mathf.Clamp(multiplier, 0.1f, 3f);
        RefreshModifiedAttributes();
    }
    public void SetPowerRecoilMultiplier(float multiplier)
    {
        powerRecoilMultiplier = Mathf.Clamp(multiplier, 0.25f, 3f);
    }

    public void SetPowerCritDamageMultiplier(float multiplier)
    {
        powerCritDamageMultiplier = Mathf.Clamp(multiplier, 0.5f, 4f);
    }

    public void SetPowerRangeMultiplier(float multiplier)
    {
        CaptureBaseAttributes();
        powerRangeMultiplier = Mathf.Clamp(multiplier, 0.5f, 2.5f);
        RefreshModifiedAttributes();
    }

    public void SetPowerLifestealOnHitRatio(float ratio)
    {
        powerLifestealOnHitRatio = Mathf.Clamp(ratio, 0f, 0.35f);
    }

    public float BaseDamage => baseDamage;
    public float BaseShotsPerSecond => baseShotsPerSecond;

    /// <summary>Alterna entre mira automática e mira manual pelo mouse.</summary>
    public void ToggleAimMode()
    {
        inputMode = inputMode == AimInputMode.AutoNearestEnemy
            ? AimInputMode.Mouse
            : AimInputMode.AutoNearestEnemy;
    }

    /// <summary>Controle para conectar diretamente a um botão da UI.</summary>
    public void SetAutoAimEnabled(bool enabled)
    {
        inputMode = enabled ? AimInputMode.AutoNearestEnemy : AimInputMode.Mouse;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F))
            ToggleAimMode();

        ReadAimInput(out bool hasAim, out bool wantsToShoot);

        if (hasAim)
        {
            // O vetor já é normalizado na leitura do input.
            RotateWeapon(currentAimDirection);
        }

        UpdateRecoil();

        if (wantsToShoot && hasAim && Time.time >= nextShotTime)
            Shoot(currentAimDirection);
    }

    private void ReadAimInput(out bool hasAim, out bool wantsToShoot)
    {
        hasAim = false;
        wantsToShoot = false;

        AimInputMode activeMode = inputMode;
        if (activeMode == AimInputMode.AutoDetect)
            activeMode = AimInputMode.AutoNearestEnemy;

        if (activeMode == AimInputMode.AutoNearestEnemy)
        {
            Vector2 origin = ownerRoot != null ? (Vector2)ownerRoot.position : (Vector2)rotationRoot.position;
            int count = Physics2D.OverlapCircleNonAlloc(origin, range, aimTargetBuffer, hitLayers);
            float nearestDistanceSquared = range * range;
            bool foundTarget = false;

            for (int i = 0; i < count; i++)
            {
                Collider2D candidate = aimTargetBuffer[i];
                if (candidate == null || IsOwnCollider(candidate)) continue;

                CRManager enemy = candidate.GetComponentInParent<CRManager>();
                if (enemy == null || enemy.Type != CRManager.EntityType.Enemy || enemy.IsDead)
                    continue;

                Vector2 delta = (Vector2)enemy.transform.position - origin;
                float distanceSquared = delta.sqrMagnitude;
                if (distanceSquared < nearestDistanceSquared && distanceSquared > 0.0001f)
                {
                    nearestDistanceSquared = distanceSquared;
                    currentAimDirection = delta.normalized;
                    foundTarget = true;
                }
            }

            hasAim = foundTarget;
            wantsToShoot = foundTarget;
            return;
        }

        if (activeMode == AimInputMode.MobileJoystick)
        {
            Vector2 joystickVector = aimJoystick != null ? aimJoystick.Direction : Vector2.zero;
            if (joystickVector.sqrMagnitude < 0.0001f && mobileAimHandle != null)
                joystickVector = mobileAimHandle.anchoredPosition;
            if (joystickVector.sqrMagnitude < mobileAimDeadZone * mobileAimDeadZone)
                return;

            currentAimDirection = joystickVector.normalized;
            hasAim = true;
            // O joystick só dispara enquanto houver direção ativa (dedo pressionando/arrastando).
            wantsToShoot = mobileAutoFire;
            return;
        }

        if (aimCamera == null) return;

        Vector3 mousePosition = Input.mousePosition;
        float cameraDistance = Mathf.Abs(aimCamera.transform.position.z - rotationRoot.position.z);
        Vector3 mouseWorld = aimCamera.ScreenToWorldPoint(
            new Vector3(mousePosition.x, mousePosition.y, cameraDistance));
        Vector2 direction = (Vector2)(mouseWorld - rotationRoot.position);

        if (direction.sqrMagnitude > 0.0001f)
        {
            currentAimDirection = direction.normalized;
            hasAim = true;
        }

        wantsToShoot = Input.GetMouseButton(mouseButton);
    }

    private void RotateWeapon(Vector2 direction)
    {
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + aimAngleOffset;
        rotationRoot.rotation = Quaternion.Euler(0f, 0f, angle);

        if (weaponVisual != null && flipWeaponWhenAimingLeft)
        {
            float ySign = direction.x < 0f ? -1f : 1f;
            weaponVisual.localScale = new Vector3(
                visualStartLocalScale.x,
                Mathf.Abs(visualStartLocalScale.y) * ySign,
                visualStartLocalScale.z);
        }
    }

    private void Shoot(Vector2 direction)
    {
        nextShotTime = Time.time + (1f / Mathf.Max(0.01f, shotsPerSecond));
        Vector2 start = muzzlePoint != null ? (Vector2)muzzlePoint.position : (Vector2)rotationRoot.position;
        SpawnMuzzleFlash(start, direction);
        PlaySound(shotSound, shotVolume);
        ApplyRecoil();
        AddCameraShake(shotShake, shotShakeDuration);

        int count = Mathf.Clamp(projectileCount + powerProjectileBonus, 1, 12);
        float centerOffset = (count - 1) * 0.5f;
        for (int i = 0; i < count; i++)
        {
            float angle = count == 1 ? 0f : (i - centerOffset) * spreadAngle / Mathf.Max(1f, count - 1);
            Vector2 shotDirection = (Vector2)(Quaternion.Euler(0f, 0f, angle) * direction);
            ShootProjectile(start, shotDirection);
        }
    }

    private void ShootProjectile(Vector2 start, Vector2 direction)
    {
        int hitCount = Physics2D.RaycastNonAlloc(start, direction, raycastBuffer, range, hitLayers);
        // Insertion sort: ordena os hits por distância sem alocar arrays/listas.
        for (int i = 1; i < hitCount; i++)
        {
            RaycastHit2D value = raycastBuffer[i];
            int j = i - 1;
            while (j >= 0 && raycastBuffer[j].distance > value.distance)
            {
                raycastBuffer[j + 1] = raycastBuffer[j];
                j--;
            }
            raycastBuffer[j + 1] = value;
        }

        Vector2 end = start + direction * range;
        bool didCritical = false;
        int enemiesPierced = 0;
        int piercedTargetCount = 0;
        int maximumEnemyHits = 1 + pierceCount + essencePierceBonus + powerPierceBonus;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit2D hit = raycastBuffer[i];
            Collider2D collider = hit.collider;
            if (collider == null || IsOwnCollider(collider)) continue;

            end = hit.point;
            CRManager targetCR = collider.GetComponentInParent<CRManager>();
            if (targetCR == null)
            {
                SpawnSurfaceImpact(hit.point, direction);
                PlaySound(surfaceImpactSound, hitVolume);
                break;
            }

            if (targetCR.IsDead || WasTargetAlreadyPierced(targetCR, piercedTargetCount)) continue;
            if (piercedTargetCount < piercedTargetBuffer.Length)
                piercedTargetBuffer[piercedTargetCount++] = targetCR;
            bool critical = Random.value < Mathf.Clamp01(critChance + powerCritChanceBonus);
            float hitDamage = damage * (critical ? critMultiplier * powerCritDamageMultiplier : 1f);
            if (targetCR.Type == CRManager.EntityType.Enemy && knockbackForce > 0f)
            {
                Rigidbody2D enemyBody = collider.attachedRigidbody;
                if (enemyBody == null) enemyBody = targetCR.GetComponent<Rigidbody2D>();
                if (enemyBody == null) enemyBody = targetCR.GetComponentInParent<Rigidbody2D>();
                if (enemyBody != null && enemyBody.bodyType == RigidbodyType2D.Dynamic && enemyBody.simulated)
                    enemyBody.AddForce(direction.normalized * knockbackForce, ForceMode2D.Impulse);
            }

            if (hitDamage > 0f) targetCR.TakeDamage(hitDamage, critical);
            if (targetCR.Type == CRManager.EntityType.Enemy && powerLifestealOnHitRatio > 0f && CRManager.PlayerInstance != null)
                CRManager.PlayerInstance.Heal(hitDamage * powerLifestealOnHitRatio);
            SpawnEnemyHit(hit.point, direction);
            PlaySound(enemyHitSound, hitVolume);
            AddCameraShake(critical ? hitShake * 2f : hitShake, hitShakeDuration);

            if (critical)
            {
                didCritical = true;
                if (useDefaultEffects || criticalEffectPrefab != null)
                    CrocauEffectFactory.Spawn(criticalEffectPrefab, CrocauEffectFactory.EffectKind.Critical,
                        hit.point, Vector3.one * 0.85f, new Color(1f, 0.9f, 0.2f, 1f), 0.42f);
            }

            enemiesPierced++;
            if (enemiesPierced >= maximumEnemyHits) break;
        }

        SpawnBulletTrail(start, end, didCritical);
        if (hitCount >= raycastBuffer.Length && !raycastBufferWarningShown)
        {
            raycastBufferWarningShown = true;
            Debug.LogWarning("GunBase: o buffer do Raycast ficou cheio. Aumente Raycast Buffer Size no Inspector.", this);
        }
    }

    private bool WasTargetAlreadyPierced(CRManager target, int count)
    {
        for (int i = 0; i < count; i++)
            if (piercedTargetBuffer[i] == target) return true;
        return false;
    }

    private bool IsOwnCollider(Collider2D candidate)
    {
        Transform hitTransform = candidate.transform;
        if (hitTransform == transform || hitTransform.IsChildOf(transform))
            return true;

        return ownerRoot != null && (hitTransform == ownerRoot || hitTransform.IsChildOf(ownerRoot));
    }

    private void SpawnMuzzleFlash(Vector2 position, Vector2 direction)
    {
        Quaternion rotation = Quaternion.FromToRotation(Vector3.right, direction);

        if (muzzleFlashPrefab != null)
        {
            SpawnCustomEffect(muzzleFlashPrefab, position, rotation, customEffectLifetime);
            return;
        }

        if (useDefaultEffects)
            CrocauEffectFactory.Spawn(null, CrocauEffectFactory.EffectKind.Shockwave,
                position, new Vector3(0.48f, 0.48f, 1f), muzzleColor, 0.14f);
    }

    private void SpawnBulletTrail(Vector2 start, Vector2 end, bool critical)
    {
        if (bulletTrailPrefab != null)
        {
            ObjectPoolManager pool = ObjectPoolManager.Instance;
            GameObject customTrail = pool != null
                ? pool.Spawn(bulletTrailPrefab, start, Quaternion.identity)
                : null;

            if (customTrail != null)
            {
                LineRenderer customLine = customTrail.GetComponent<LineRenderer>();
                if (customLine == null)
                    customLine = customTrail.GetComponentInChildren<LineRenderer>();

                if (customLine != null)
                {
                    customLine.useWorldSpace = true;
                    customLine.positionCount = 2;
                    customLine.startWidth = tracerWidth * (critical ? 1.9f : 1f);
                    customLine.endWidth = tracerWidth * (critical ? 0.85f : 0.25f);
                    customLine.startColor = critical ? Color.yellow : tracerColor;
                    customLine.SetPosition(0, start);
                    customLine.SetPosition(1, end);
                    if (pool != null) pool.ReturnAfter(customTrail, customEffectLifetime);
                    return;
                }

                if (pool != null) pool.Despawn(customTrail);

                Debug.LogWarning("GunBase: o prefab Bullet Trail precisa ter um LineRenderer. Usando o rastro padrão.", this);
            }
        }

        SpawnDefaultTracer(start, end, critical);
    }

    private void SpawnDefaultTracer(Vector2 start, Vector2 end, bool critical)
    {
        // O LineRenderer procedural também usa o ObjectPoolManager compartilhado.
        float startWidth = tracerWidth * (critical ? 1.9f : 1f);
        float endWidth = tracerWidth * (critical ? 0.85f : 0.25f);
        Color color = critical ? Color.yellow : tracerColor;
        CrocauEffectFactory.SpawnLineTrail(start, end, startWidth, endWidth, color, tracerDuration);
    }

    public void PlaySound(AudioClip clip, float volume)
    {
        if (clip == null || audioSource == null) return;

        audioSource.PlayOneShot(clip, volume);
    }

    private void SpawnSurfaceImpact(Vector2 position, Vector2 direction)
    {
        if (impactSparkPrefab != null)
        {
            SpawnCustomEffect(
                impactSparkPrefab,
                position,
                Quaternion.FromToRotation(Vector3.right, direction),
                customEffectLifetime);
            return;
        }

        if (useDefaultEffects)
            CrocauEffectFactory.Spawn(null, CrocauEffectFactory.EffectKind.Explosion,
                position, new Vector3(0.48f, 0.48f, 1f), impactColor, 0.22f);
    }

    private void SpawnEnemyHit(Vector2 position, Vector2 direction)
    {
        if (enemyHitPrefab != null)
        {
            SpawnCustomEffect(
                enemyHitPrefab,
                position,
                Quaternion.FromToRotation(Vector3.right, direction),
                customEffectLifetime);
            return;
        }

        if (useDefaultEffects)
            CrocauEffectFactory.Spawn(null, CrocauEffectFactory.EffectKind.Critical,
                position, new Vector3(0.38f, 0.38f, 1f), enemyHitColor, 0.19f);
    }

    private void SpawnCustomEffect(GameObject prefab, Vector2 position, Quaternion rotation, float lifetime)
    {
        if (prefab == null) return;

        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;
        GameObject effect = pool.Spawn(prefab, position, rotation);
        if (effect == null) return;

        ParticleSystem particles = effect.GetComponent<ParticleSystem>();
        if (particles != null)
        {
            particles.Clear(true);
            particles.Play(true);
        }

        pool.ReturnAfter(effect, lifetime);
    }

    private void ApplyRecoil()
    {
        if (ownerBody != null && physicalRecoilImpulse > 0f)
            ownerBody.AddForce(-currentAimDirection * physicalRecoilImpulse * powerRecoilMultiplier, ForceMode2D.Impulse);
        if (weaponVisual == null) return;

        recoilOffset += Vector3.left * recoilDistance;
        recoilOffset = Vector3.ClampMagnitude(recoilOffset, recoilDistance * 2.5f);
        recoilAngleOffset = Mathf.Clamp(
            recoilAngleOffset + recoilRotation,
            -recoilRotation * 2.5f,
            recoilRotation * 2.5f);
    }

    private void UpdateRecoil()
    {
        if (weaponVisual == null) return;

        float blend = 1f - Mathf.Exp(-recoilReturnSpeed * Time.deltaTime);
        recoilOffset = Vector3.Lerp(recoilOffset, Vector3.zero, blend);
        recoilAngleOffset = Mathf.Lerp(recoilAngleOffset, 0f, blend);

        weaponVisual.localPosition = visualStartLocalPosition + recoilOffset;
        weaponVisual.localRotation = visualStartLocalRotation * Quaternion.Euler(0f, 0f, recoilAngleOffset);
    }

    private void AddCameraShake(float strength, float duration)
    {
        CrocauScreenShake.Shake(cameraShakeTarget, strength, duration);
    }

    private void OnDisable()
    {
        if (weaponVisual != null)
        {
            weaponVisual.localPosition = visualStartLocalPosition;
            weaponVisual.localRotation = visualStartLocalRotation;
            weaponVisual.localScale = visualStartLocalScale;
        }

        recoilOffset = Vector3.zero;
        recoilAngleOffset = 0f;
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawRaycastGizmo) return;

        Transform origin = muzzlePoint != null
            ? muzzlePoint
            : (rotationRoot != null ? rotationRoot : transform);
        Vector3 direction = rotationRoot != null ? rotationRoot.right : transform.right;
        Gizmos.color = new Color(1f, 0.75f, 0.2f, 0.8f);
        Gizmos.DrawLine(origin.position, origin.position + direction * range);
    }

    private void OnValidate()
    {
        projectileCount = Mathf.Clamp(projectileCount, 1, 12);
        pierceCount = Mathf.Clamp(pierceCount, 0, 12);
        critChance = Mathf.Clamp01(critChance);
        critMultiplier = Mathf.Max(1f, critMultiplier);
        spreadAngle = Mathf.Clamp(spreadAngle, 0f, 90f);
        physicalRecoilImpulse = Mathf.Max(0f, physicalRecoilImpulse);
        knockbackForce = Mathf.Max(0f, knockbackForce);
        shotsPerSecond = Mathf.Max(0.01f, shotsPerSecond);
        range = Mathf.Max(0.1f, range);
        raycastBufferSize = Mathf.Max(8, raycastBufferSize);
        tracerDuration = Mathf.Max(0.01f, tracerDuration);
        customEffectLifetime = Mathf.Max(0.05f, customEffectLifetime);
        recoilReturnSpeed = Mathf.Max(0.01f, recoilReturnSpeed);
    }
}