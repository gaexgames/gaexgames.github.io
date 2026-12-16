using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Gerencia a vida (CR), derretimento visual, barra de vida e morte de Player/Enemy.
/// Preparado para reutilização pelo ObjectPoolManager.
/// Mantém separados os modificadores da Barra da Essência e dos poderes.
/// </summary>
[DisallowMultipleComponent]
public class CRManager : MonoBehaviour
{
    public enum EntityType { Player, Enemy }

    [Header("Entity / CR")]
    [SerializeField] private EntityType entityType = EntityType.Player;
    [Min(0.01f)] [SerializeField] private float maximumCR = 100f;
    [Min(0f)] [SerializeField] private float minimumCR = 0f;
    [SerializeField] private bool startAtMaximumCR = true;
    [Min(0f)] [SerializeField] private float startingCR = 100f;
    [SerializeField] public GameObject Player_GameObject;
    [Tooltip("Coloque aqui o pai do player que contém visual, scripts, etc.")]

    [Header("Visual / Melting")]
    [SerializeField] private Transform visualRoot;
    [Range(0.1f, 1f)] [SerializeField] private float minimumVisualScale = 0.72f;
    [Min(0.1f)] [SerializeField] private float scaleSmoothness = 9f;
    [SerializeField] private bool enableMeltParticles = true;
    [Tooltip("Partículas de derretimento em cada inimigo custam CPU e partículas. Deixe desligado para hordas; o Player ainda pode usar as próprias partículas.")]
    [SerializeField] private bool allowEnemyMeltParticles;
    [SerializeField] private ParticleSystem meltParticlesPrefab;
    [SerializeField] private bool useDefaultMeltParticles = true;
    [Range(0f, 1f)] [SerializeField] private float meltStartsAtCRRatio = 0.8f;
    [Min(0f)] [SerializeField] private float maximumMeltEmission = 16f;

    [Header("Damage Flash")]
    [SerializeField] private SpriteRenderer[] flashRenderers;
    [Min(0.01f)] [SerializeField] private float flashDuration = 0.09f;
    [SerializeField] private Color flashColor = Color.white;
    [Tooltip("Material com shader Crocau/WhiteFlash; atribua-o aqui para evitar remoção do shader no build.")]
    [SerializeField] private Material whiteFlashMaterialAsset;

    [Header("Death Effects")]
    [SerializeField] private bool enableDeathEffects = true;
    [SerializeField] private GameObject deathEffectPrefab;
    [SerializeField] private bool useDefaultDeathEffect = true;
    [Min(1)] [SerializeField] private int defaultDeathParticleCount = 32;
    [SerializeField] private GameObject puddlePrefab;
    [SerializeField] private bool useDefaultPuddle = true;
    [SerializeField] private bool spawnPuddleForPlayer;
    [SerializeField] private bool spawnPuddleForEnemy = true;
    [Tooltip("Ative somente se realmente quiser poças em todos os inimigos. Desligado por padrão para evitar centenas de objetos extras.")]
    [SerializeField] private bool allowEnemyPuddles;
    [Tooltip("Quando Puddle Lifetime estiver em 0, poças de inimigos usam este tempo de limpeza automática.")]
    [Min(0.1f)] [SerializeField] private float enemyPuddleAutoCleanupTime = 12f;
    [Min(0f)] [SerializeField] private float puddleLifetime = 0f;
    [SerializeField] private Vector2 puddleOffset = new Vector2(0f, -0.3f);
    [SerializeField] private Vector2 puddleScale = new Vector2(1.25f, 0.72f);
    [Min(0.1f)] [SerializeField] private float effectLifetime = 3f;

    [Header("ECONOMIA — SEMENTES DE CACAU")]
    [Tooltip("Prefab com CocoaSeedDrop, Rigidbody2D e Collider2D. Será pré-aquecido pelo ObjectPoolManager.")]
    [SerializeField] private GameObject cocoaSeedPrefab;
    [SerializeField, Range(1, 3)] private int cocoaSeedMinimumDrop = 1;
    [SerializeField, Range(1, 3)] private int cocoaSeedMaximumDrop = 3;

    [Header("MODO PINGO QUENTE — ADRENALINA")]
    [SerializeField, Range(0.05f, 0.9f)] private float pingoHotThreshold = 0.35f;
    [SerializeField, Min(1f)] private float pingoHotMultiplier = 1.35f;
    [SerializeField] private GameObject pingoHotEffectPrefab;
    [SerializeField] private bool useDefaultPingoHotEffect = true;

    [Header("CONTADORES DE DANO") ]
    [SerializeField] private bool showDamageNumbers = true;

    [Header("HIT-STOP")]
    [SerializeField, Min(0.005f)] private float hitStopSeconds = 0.025f;
    [SerializeField, Range(0.01f, 1f)] private float hitStopDamageRatio = 0.2f;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip hitSound;
    [SerializeField] private AudioClip deathSound;
    [Range(0f, 1f)] [SerializeField] private float hitVolume = 0.85f;
    [Range(0f, 1f)] [SerializeField] private float deathVolume = 1f;
    [SerializeField] private bool randomizePitch = true;
    [SerializeField] private Vector2 pitchRange = new Vector2(0.94f, 1.06f);

    [Header("World Health Bar")]
    [SerializeField] private Slider healthSlider;
    [SerializeField] private Transform healthBarTarget;
    [SerializeField] private Vector3 healthBarOffset = new Vector3(0f, 1.05f, 0f);
    [SerializeField] private bool hideHealthBarOnFullHealth = false;
    [SerializeField] private bool hideHealthBarOnDeath = true;
    [SerializeField] private bool smoothHealthBar = true;
    [Min(0.01f)] [SerializeField] private float healthBarSmoothSpeed = 12f;
    [SerializeField] private bool animateHealthBarOnDamage = true;
    [SerializeField] private float healthBarPunchScale = 1.12f;
    [Min(0.01f)] [SerializeField] private float healthBarPunchDuration = 0.12f;

    [Header("Death Behaviour")]
    [SerializeField] private MonoBehaviour[] behavioursToDisableOnDeath;
    [SerializeField] private bool destroyEnemyAfterDeath = true;
    [SerializeField] private bool destroyPlayerAfterDeath;
    [Min(0.1f)] [SerializeField] private float destroyDelay = 2f;
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private bool pauseAfterPlayerDeath;
    [Min(0f)] [SerializeField] private float pauseDelay = 0.8f;

    [Header("Events")]
    [SerializeField] private UnityEvent onCRChanged;
    [SerializeField] private UnityEvent onDamaged;
    [SerializeField] private UnityEvent onDeath;

    private float currentCR;
    private bool isDead;
    private bool hasInitialized;
    private bool hasDiedBefore;
    private bool scaleNeedsUpdate;

    private Vector3 originalVisualScale;
    private Vector3 healthBarOriginalScale = Vector3.one;
    private SpriteRenderer[] renderers;
    private Color[] originalColors;
    private Material[] originalMaterials;
    private float meltScaleFactorApplied = 1f;
    private Collider2D[] cachedColliders;
    private Rigidbody2D cachedBody;

    private float flashRemaining;
    private float punchRemaining;
    private Coroutine pauseRoutine;
    private ParticleSystem runtimeMelt;
    private GameObject runtimeMeltObject;
    private SpriteRenderer runtimeMeltRenderer;
    private PlayerController cachedPlayerController;
    private GunBase[] cachedPlayerGuns;
    private GameObject pingoHotEffectInstance;
    private bool pingoHotActive;
    private Coroutine hitStopRoutine;
    private WaitForSecondsRealtime cachedHitStopWait;
    private bool hitStopPending;
    public static CRManager PlayerInstance { get; private set; }

    // maximumCR sempre é o resultado final. essenceMaximumCR guarda o valor enviado
    // pela BdE; powerMaximumCRMultiplier aplica os poderes sem sobrescrever a BdE.
    private float essenceMaximumCR;
    private float powerMaximumCRMultiplier = 1f;
    private bool powerCRInitialized;
    private float powerDamageTakenMultiplier = 1f;

    private static Sprite puddleSprite;
    private static Material sharedParticleMaterial;
    private static Material whiteFlashMaterial;
    private static GameObject defaultDeathEffectTemplate;
    private static GameObject defaultPuddleTemplate;
    private static int defaultEffectPoolInstanceId;
    private static readonly HashSet<GameObject> prewarmedCustomEffectPrefabs = new HashSet<GameObject>();
    private static readonly List<ParticleSystem> particleBuffer = new List<ParticleSystem>(32);

    public EntityType Type => entityType;
    public float CurrentCR => currentCR;
    public float MaximumCR => maximumCR;
    public float MinimumCR => minimumCR;
    public float CRRatio => Mathf.InverseLerp(minimumCR, maximumCR, currentCR);
    public bool IsDead => isDead;
    public float PowerMaximumCRMultiplier => powerMaximumCRMultiplier;
    public float PowerDamageTakenMultiplier => powerDamageTakenMultiplier;

    /// <summary>
    /// Altera o máximo definido por sistemas como a Barra da Essência,
    /// preservando separadamente o multiplicador dos poderes.
    /// </summary>
    public void SetMaximumCR(float newMaximum, bool preserveHealthPercentage = true)
    {
        if (isDead) return;
        EnsurePowerCRInitialized();

        float oldRange = Mathf.Max(0.01f, maximumCR - minimumCR);
        float healthPercentage = Mathf.Clamp01((currentCR - minimumCR) / oldRange);

        essenceMaximumCR = Mathf.Max(minimumCR + 0.01f, newMaximum);
        maximumCR = Mathf.Max(minimumCR + 0.01f, essenceMaximumCR * powerMaximumCRMultiplier);

        if (preserveHealthPercentage)
            currentCR = Mathf.Lerp(minimumCR, maximumCR, healthPercentage);
        else
            currentCR = Mathf.Clamp(currentCR, minimumCR, maximumCR);

        RefreshMaximumCRDependents();
    }

    /// <summary>Aplica o multiplicador dos poderes sem sobrescrever o máximo da BdE.</summary>
    public void SetPowerMaximumCRMultiplier(float multiplier)
    {
        if (isDead) return;
        EnsurePowerCRInitialized();

        float oldRange = Mathf.Max(0.01f, maximumCR - minimumCR);
        float healthPercentage = Mathf.Clamp01((currentCR - minimumCR) / oldRange);

        powerMaximumCRMultiplier = Mathf.Clamp(multiplier, 0.25f, 3f);
        maximumCR = Mathf.Max(minimumCR + 0.01f, essenceMaximumCR * powerMaximumCRMultiplier);
        currentCR = Mathf.Lerp(minimumCR, maximumCR, healthPercentage);

        RefreshMaximumCRDependents();
    }

    private void EnsurePowerCRInitialized()
    {
        if (powerCRInitialized) return;
        essenceMaximumCR = maximumCR;
        powerMaximumCRMultiplier = 1f;
        powerCRInitialized = true;
    }

    private void RefreshMaximumCRDependents()
    {
        if (healthSlider != null)
            healthSlider.maxValue = maximumCR;

        scaleNeedsUpdate = true;
        UpdateMeltEmission();
        NotifyCRChanged();
    }

    private void Awake()
    {
        minimumCR = Mathf.Max(0f, minimumCR);
        maximumCR = Mathf.Max(minimumCR + 0.01f, maximumCR);
        EnsurePowerCRInitialized();

        if (!visualRoot) visualRoot = transform.Find("Visual");
        if (!visualRoot) visualRoot = transform;
        originalVisualScale = visualRoot.localScale;

        if (flashRenderers == null || flashRenderers.Length == 0)
            flashRenderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);

        renderers = flashRenderers;
        originalColors = new Color[renderers.Length];
        originalMaterials = new Material[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                originalColors[i] = renderers[i].color;
                originalMaterials[i] = renderers[i].sharedMaterial;
            }
        }

        cachedColliders = GetComponentsInChildren<Collider2D>(true);
        cachedBody = GetComponent<Rigidbody2D>();

        // Não cria um AudioSource para cada inimigo quando nenhum som foi configurado.
        if (!audioSource && (hitSound != null || deathSound != null))
            audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        if (healthSlider != null)
            healthBarOriginalScale = healthSlider.transform.localScale;

        PreparePoolTemplates();
        SetupMeltParticles();
        if (entityType == EntityType.Enemy &&
            GetComponent<EnemyBasicMovement>() == null &&
            GetComponentInChildren<EnemyBasicMovement>(true) == null &&
            GetComponent<CrocauSquashAnimator>() == null)
            gameObject.AddComponent<CrocauSquashAnimator>();
        if (entityType == EntityType.Player)
        {
            PlayerInstance = this;
            cachedPlayerController = GetComponent<PlayerController>();
            if (cachedPlayerController == null) cachedPlayerController = GetComponentInChildren<PlayerController>(true);
            cachedPlayerGuns = GetComponentsInChildren<GunBase>(true);
            cachedHitStopWait = new WaitForSecondsRealtime(hitStopSeconds);
        }
        hasInitialized = true;
    }

    private void OnEnable()
    {
        if (entityType == EntityType.Player) PlayerInstance = this;
        if (hasInitialized)
        {
            SetupMeltParticles();
            ResetForReuse();
            if (entityType == EntityType.Player) UpdatePingoHotMode();
        }
        if (entityType == EntityType.Enemy)
        {
            EnemySpawnSystem manager = EnemySpawnSystem.Instance;
            if (manager != null) manager.RegisterIndependentEnemy(this);
        }
    }

    private void Start()
    {
        // Start executa depois dos Awake da cena; assim respeita um manager configurado manualmente.
        if (entityType == EntityType.Player && showDamageNumbers)
            CrocauDamageNumberManager.EnsureInitialized();

        if (entityType == EntityType.Enemy)
        {
            EnemySpawnSystem manager = EnemySpawnSystem.Instance;
            if (manager != null) manager.RegisterIndependentEnemy(this);
        }
    }

    private void ResetForReuse()
    {
        if (hasDiedBefore && behavioursToDisableOnDeath != null)
        {
            for (int i = 0; i < behavioursToDisableOnDeath.Length; i++)
            {
                MonoBehaviour behaviour = behavioursToDisableOnDeath[i];
                if (behaviour != null && behaviour != this)
                    behaviour.enabled = true;
            }
        }

        currentCR = startAtMaximumCR
            ? maximumCR
            : Mathf.Clamp(startingCR, minimumCR, maximumCR);

        isDead = false;
        hasDiedBefore = false;
        flashRemaining = 0f;
        punchRemaining = 0f;
        scaleNeedsUpdate = true;
        meltScaleFactorApplied = 1f;
        visualRoot.localScale = originalVisualScale;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            renderers[i].enabled = true;
            renderers[i].color = originalColors[i];
            if (originalMaterials != null && i < originalMaterials.Length)
                renderers[i].sharedMaterial = originalMaterials[i];
        }

        for (int i = 0; i < cachedColliders.Length; i++)
        {
            if (cachedColliders[i] != null)
                cachedColliders[i].enabled = true;
        }

        if (cachedBody != null)
        {
            cachedBody.simulated = true;
            cachedBody.velocity = Vector2.zero;
            cachedBody.angularVelocity = 0f;
        }

        if (runtimeMelt != null)
        {
            runtimeMelt.Clear(true);
            runtimeMelt.Play(true);
        }

        if (healthSlider != null)
        {
            healthSlider.minValue = minimumCR;
            healthSlider.maxValue = maximumCR;
            healthSlider.value = currentCR;
            healthSlider.transform.localScale = healthBarOriginalScale;
            RefreshHealthBarVisibility();
        }

        if (entityType == EntityType.Player && gameOverPanel != null)
            gameOverPanel.SetActive(false);

        UpdateMeltEmission();
    }

    private void Update()
    {
        if (isDead) return;

        if (entityType == EntityType.Player) UpdatePingoHotMode();
        if (scaleNeedsUpdate)
            UpdateMelting();

        if (healthSlider != null && smoothHealthBar)
            UpdateHealthBar();

        if (flashRemaining > 0f)
        {
            flashRemaining -= Time.deltaTime;
            if (flashRemaining <= 0f)
                RestoreRendererColors();
        }

        if (punchRemaining > 0f && healthSlider != null)
        {
            punchRemaining -= Time.unscaledDeltaTime;
            float t = 1f - Mathf.Clamp01(punchRemaining / healthBarPunchDuration);
            float pulse = Mathf.Sin(t * Mathf.PI);
            healthSlider.transform.localScale = healthBarOriginalScale * Mathf.Lerp(1f, healthBarPunchScale, pulse);
            if (punchRemaining <= 0f)
                healthSlider.transform.localScale = healthBarOriginalScale;
        }
    }

    private void LateUpdate()
    {
        if (healthSlider == null) return;
        Transform target = healthBarTarget != null ? healthBarTarget : transform;
        healthSlider.transform.position = target.position + healthBarOffset;
    }

    public void TakeDamage(float amount)
    {
        TakeDamage(amount, false);
    }

    /// <summary>Recebe dano e permite destacar acertos críticos nos contadores flutuantes.</summary>
    public void TakeDamage(float amount, bool critical)
    {
        if (isDead || amount <= 0f) return;

        float finalDamage = amount * powerDamageTakenMultiplier;
        float previousCR = currentCR;
        currentCR = Mathf.Clamp(currentCR - finalDamage, minimumCR, maximumCR);
        float appliedDamage = Mathf.Max(0f, previousCR - currentCR);
        if (appliedDamage <= 0f) return;

        if (entityType == EntityType.Player && appliedDamage >= maximumCR * hitStopDamageRatio)
            RequestHitStop();
        if (showDamageNumbers)
            CrocauDamageNumberManager.ShowDamage(transform.position, appliedDamage, critical, entityType == EntityType.Player);
        PlaySound(hitSound, hitVolume);
        Flash();
        onDamaged?.Invoke();
        NotifyCRChanged();

        if (currentCR <= minimumCR)
            Die();
    }

    /// <summary>Multiplicador recebido pelos poderes. 0.8 significa 20% menos dano recebido.</summary>
    public void SetPowerDamageTakenMultiplier(float multiplier)
    {
        powerDamageTakenMultiplier = Mathf.Clamp(multiplier, 0.2f, 3f);
    }

    private void UpdatePingoHotMode()
    {
        bool shouldBeActive = !isDead && CRRatio < pingoHotThreshold;
        if (shouldBeActive == pingoHotActive) return;
        pingoHotActive = shouldBeActive;

        if (cachedPlayerController != null)
            cachedPlayerController.SetAdrenalineMoveSpeedMultiplier(shouldBeActive ? pingoHotMultiplier : 1f);
        if (cachedPlayerGuns != null)
        {
            for (int i = 0; i < cachedPlayerGuns.Length; i++)
                if (cachedPlayerGuns[i] != null)
                    cachedPlayerGuns[i].SetAdrenalineFireRateMultiplier(shouldBeActive ? pingoHotMultiplier : 1f);
        }

        if (shouldBeActive && (pingoHotEffectPrefab != null || useDefaultPingoHotEffect))
        {
            pingoHotEffectInstance = CrocauEffectFactory.Spawn(pingoHotEffectPrefab,
                CrocauEffectFactory.EffectKind.HeatAura, transform.position,
                new Vector3(1.25f, 1.25f, 1f), new Color(1f, 0.82f, 0.1f, 0.4f), 0f, transform);
        }
        else if (!shouldBeActive && pingoHotEffectInstance != null)
        {
            CrocauEffectFactory.Return(pingoHotEffectInstance);
            pingoHotEffectInstance = null;
        }
    }

    /// <summary>Solicita hit-stop global curto. Chamadas durante o freeze são agrupadas.</summary>
    public static void TriggerPlayerHitStop()
    {
        if (PlayerInstance != null) PlayerInstance.RequestHitStop();
    }

    private void RequestHitStop()
    {
        if (Time.timeScale <= 0f && hitStopRoutine == null) return;
        hitStopPending = true;
        if (hitStopRoutine == null) hitStopRoutine = StartCoroutine(HitStopLoop());
    }

    private IEnumerator HitStopLoop()
    {
        while (hitStopPending)
        {
            hitStopPending = false;
            float previousScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            cachedHitStopWait.waitTime = hitStopSeconds;
            yield return cachedHitStopWait;
            if (Time.timeScale <= 0f) Time.timeScale = previousScale;
        }
        hitStopRoutine = null;
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f) return;

        float before = currentCR;
        currentCR = Mathf.Clamp(currentCR + amount, minimumCR, maximumCR);
        float healed = Mathf.Max(0f, currentCR - before);
        if (healed > 0f)
        {
            if (showDamageNumbers)
                CrocauDamageNumberManager.ShowHealing(transform.position, healed);
            scaleNeedsUpdate = true;
            UpdateMeltEmission();
            NotifyCRChanged();
        }
    }

    public void SetCR(float value)
    {
        if (isDead) return;

        currentCR = Mathf.Clamp(value, minimumCR, maximumCR);
        scaleNeedsUpdate = true;
        UpdateMeltEmission();
        NotifyCRChanged();

        if (currentCR <= minimumCR)
            Die();
    }

    public void Kill()
    {
        if (isDead) return;
        currentCR = minimumCR;
        NotifyCRChanged();
        Die();
    }

    private void NotifyCRChanged()
    {
        if (healthSlider != null)
        {
            if (!smoothHealthBar)
                healthSlider.value = currentCR;

            if (animateHealthBarOnDamage && currentCR < healthSlider.value && healthSlider.gameObject.activeInHierarchy)
            {
                punchRemaining = healthBarPunchDuration;
                healthSlider.transform.localScale = healthBarOriginalScale;
            }

            RefreshHealthBarVisibility();
        }

        onCRChanged?.Invoke();
    }

    private void UpdateHealthBar()
    {
        healthSlider.value = Mathf.Lerp(
            healthSlider.value,
            currentCR,
            1f - Mathf.Exp(-healthBarSmoothSpeed * Time.deltaTime));

        if (Mathf.Abs(healthSlider.value - currentCR) < 0.02f)
            healthSlider.value = currentCR;
    }

    private void RefreshHealthBarVisibility()
    {
        if (healthSlider == null) return;

        bool visible = !isDead || !hideHealthBarOnDeath;
        if (hideHealthBarOnFullHealth && currentCR >= maximumCR)
            visible = false;

        if (healthSlider.gameObject.activeSelf != visible)
            healthSlider.gameObject.SetActive(visible);
    }

    private void UpdateMelting()
    {
        float targetFactor = Mathf.Lerp(minimumVisualScale, 1f, CRRatio);
        float currentFactor = Mathf.Max(0.001f, meltScaleFactorApplied);
        Vector3 externalScale = visualRoot.localScale / currentFactor;
        float blend = 1f - Mathf.Exp(-scaleSmoothness * Time.deltaTime);
        float nextFactor = Mathf.Lerp(meltScaleFactorApplied, targetFactor, blend);
        visualRoot.localScale = externalScale * nextFactor;
        meltScaleFactorApplied = nextFactor;

        if (Mathf.Abs(meltScaleFactorApplied - targetFactor) < 0.001f)
        {
            visualRoot.localScale = externalScale * targetFactor;
            meltScaleFactorApplied = targetFactor;
            scaleNeedsUpdate = false;
        }
    }

    /// <summary>
    /// Pré-aquece os efeitos configurados e os templates procedurais na inicialização,
    /// evitando que a primeira morte crie objetos ou sprites durante o combate.
    /// </summary>
    private void PreparePoolTemplates()
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;

        int poolId = pool.GetInstanceID();
        if (defaultEffectPoolInstanceId != poolId)
        {
            defaultEffectPoolInstanceId = poolId;
            prewarmedCustomEffectPrefabs.Clear();
        }

        PrewarmCustomOnce(pool, deathEffectPrefab, 32);
        PrewarmCustomOnce(pool, puddlePrefab, 32);
        if (entityType == EntityType.Enemy)
            PrewarmCustomOnce(pool, cocoaSeedPrefab, 48);
        if (meltParticlesPrefab != null)
            PrewarmCustomOnce(pool, meltParticlesPrefab.gameObject, 1);
        if (entityType == EntityType.Player)
            PrewarmCustomOnce(pool, pingoHotEffectPrefab, 1);

        if (enableDeathEffects && deathEffectPrefab == null && useDefaultDeathEffect)
        {
            EnsureDefaultDeathEffectTemplate();
            PrewarmCustomOnce(pool, defaultDeathEffectTemplate, 24);
        }

        bool shouldSpawnPuddle = entityType == EntityType.Enemy
            ? (spawnPuddleForEnemy && allowEnemyPuddles)
            : spawnPuddleForPlayer;
        if (shouldSpawnPuddle && puddlePrefab == null && useDefaultPuddle)
        {
            EnsureDefaultPuddleTemplate();
            PrewarmCustomOnce(pool, defaultPuddleTemplate, 32);
        }
    }

    private static void PrewarmCustomOnce(ObjectPoolManager pool, GameObject prefab, int amount)
    {
        if (pool == null || prefab == null || !prewarmedCustomEffectPrefabs.Add(prefab)) return;
        pool.Prewarm(prefab, amount);
    }

    private void SetupMeltParticles()
    {
        if (!enableMeltParticles || runtimeMeltObject != null) return;
        if (entityType == EntityType.Enemy && !allowEnemyMeltParticles) return;
        if (meltParticlesPrefab == null && !useDefaultMeltParticles) return;

        GameObject source = meltParticlesPrefab != null ? meltParticlesPrefab.gameObject : null;
        runtimeMeltObject = CrocauEffectFactory.Spawn(source, CrocauEffectFactory.EffectKind.HeatAura,
            visualRoot.position, new Vector3(0.62f, 0.62f, 1f),
            new Color(0.32f, 0.12f, 0.035f, 0.45f), 0f, visualRoot);
        if (runtimeMeltObject == null) return;

        runtimeMelt = runtimeMeltObject.GetComponentInChildren<ParticleSystem>(true);
        runtimeMeltRenderer = runtimeMeltObject.GetComponentInChildren<SpriteRenderer>(true);
        if (runtimeMelt != null)
        {
            runtimeMelt.Clear(true);
            runtimeMelt.Play(true);
        }
    }

    private void UpdateMeltEmission()
    {
        if (runtimeMelt == null && runtimeMeltRenderer == null) return;

        float amount = Mathf.InverseLerp(meltStartsAtCRRatio, 0f, CRRatio);
        if (runtimeMelt != null)
        {
            var emission = runtimeMelt.emission;
            emission.rateOverTime = maximumMeltEmission * amount;
            if (amount > 0.01f && !runtimeMelt.isPlaying) runtimeMelt.Play();
            else if (amount <= 0.01f && runtimeMelt.isPlaying)
                runtimeMelt.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        if (runtimeMeltRenderer != null)
        {
            Color color = runtimeMeltRenderer.color;
            color.a = 0.12f + amount * 0.72f;
            runtimeMeltRenderer.color = color;
        }
    }

    private void Flash()
    {
        if (renderers == null || renderers.Length == 0) return;

        if (whiteFlashMaterial == null && whiteFlashMaterialAsset != null)
            whiteFlashMaterial = whiteFlashMaterialAsset;

        if (whiteFlashMaterial == null)
        {
            Shader shader = Shader.Find("Crocau/WhiteFlash");
            if (shader != null)
            {
                whiteFlashMaterial = new Material(shader);
                whiteFlashMaterial.name = "Crocau White Flash (Shared)";
                whiteFlashMaterial.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        flashRemaining = flashDuration;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            if (whiteFlashMaterial != null)
                renderers[i].sharedMaterial = whiteFlashMaterial;
            renderers[i].color = Color.white;
        }
    }

    private void RestoreRendererColors()
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            renderers[i].color = originalColors[i];
            if (originalMaterials != null && i < originalMaterials.Length)
                renderers[i].sharedMaterial = originalMaterials[i];
        }
    }

    private void Die()
    {
        if (isDead) return;

        isDead = true;
        hasDiedBefore = true;

        // Notifica o ScoreManager no instante em que a morte é confirmada.
        // Assim, a eliminação é registrada antes de eventos externos ou do pooling.
        ScoreManager scoreManager = ScoreManager.Instance;
        if (scoreManager != null)
        {
            if (entityType == EntityType.Enemy)
                scoreManager.RegisterEnemyKill(this);
            else if (entityType == EntityType.Player)
                scoreManager.EndRun();
        }

        if (entityType == EntityType.Enemy && PoderesManager.Instance != null)
            PoderesManager.Instance.RegisterEnemyKill(this);

        if (entityType == EntityType.Enemy)
            TriggerPlayerHitStop();

        // A BdE recebe o abate no ponto em que a morte do inimigo é confirmada,
        // antes de o objeto ser devolvido ao pool.
        if (entityType == EntityType.Enemy && BdEController.Instance != null)
            BdEController.Instance.RegisterEnemyKill();

        onDeath?.Invoke();

        if (entityType == EntityType.Enemy)
            SpawnCocoaSeedDrops();

        if (entityType == EntityType.Enemy)
        {
            EnemySpawnSystem spawner = EnemySpawnSystem.Instance;
            if (spawner != null)
                spawner.NotifyEnemyDeath(this);
        }

        if (entityType == EntityType.Player)
        {
            UpdatePingoHotMode();
            if (Player_GameObject != null)
                Player_GameObject.SetActive(false);
        }

        PlaySound(deathSound, deathVolume);

        if (enableDeathEffects)
        {
            SpawnDeathEffect();
            SpawnPuddle();
        }

        if (runtimeMelt != null)
            runtimeMelt.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        if (healthSlider != null && hideHealthBarOnDeath)
            healthSlider.gameObject.SetActive(false);

        if (behavioursToDisableOnDeath != null)
        {
            for (int i = 0; i < behavioursToDisableOnDeath.Length; i++)
            {
                MonoBehaviour behaviour = behavioursToDisableOnDeath[i];
                if (behaviour != null && behaviour != this)
                    behaviour.enabled = false;
            }
        }

        for (int i = 0; i < cachedColliders.Length; i++)
        {
            if (cachedColliders[i] != null)
                cachedColliders[i].enabled = false;
        }

        if (cachedBody != null)
        {
            cachedBody.velocity = Vector2.zero;
            cachedBody.angularVelocity = 0f;
            cachedBody.simulated = false;
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].enabled = false;
        }

        if (entityType == EntityType.Player && gameOverPanel != null)
            gameOverPanel.SetActive(true);

        if (entityType == EntityType.Player && pauseAfterPlayerDeath)
            pauseRoutine = StartCoroutine(PauseAfterDelay());

        bool shouldReturn = entityType == EntityType.Enemy
            ? destroyEnemyAfterDeath
            : destroyPlayerAfterDeath;

        if (shouldReturn)
        {
            ObjectPoolManager pool = ObjectPoolManager.Instance;
            // Inimigo já está invisível, sem collider e sem física: libera o slot do pool rapidamente.
            float returnDelay = entityType == EntityType.Enemy
                ? Mathf.Min(destroyDelay, 0.25f)
                : destroyDelay;

            if (pool == null)
            {
                Debug.LogError("Crocau CRManager: ObjectPoolManager ausente; o objeto morto não será destruído fora do pool.", this);
            }
            else if (!pool.ReturnAfter(gameObject, returnDelay))
            {
                Debug.LogWarning("Crocau CRManager: não foi possível devolver este objeto ao pool.", this);
            }
        }
    }

    private void SpawnCocoaSeedDrops()
    {
        if (cocoaSeedPrefab == null) return;
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;

        int minimum = Mathf.Clamp(cocoaSeedMinimumDrop, 1, 3);
        int maximum = Mathf.Clamp(cocoaSeedMaximumDrop, minimum, 3);
        int amount = Random.Range(minimum, maximum + 1);
        for (int i = 0; i < amount; i++)
        {
            Vector2 offset = Random.insideUnitCircle * 0.22f;
            Vector3 position = transform.position + new Vector3(offset.x, offset.y, 0f);
            pool.Spawn(cocoaSeedPrefab, position, Quaternion.identity);
        }
    }

    private void SpawnDeathEffect()
    {
        Vector3 position = visualRoot != null ? visualRoot.position : transform.position;

        if (deathEffectPrefab != null)
        {
            GameObject effect = SpawnEffectObject(deathEffectPrefab, position, Quaternion.identity, effectLifetime);
            PlayAllParticleSystems(effect);
            return;
        }

        if (!useDefaultDeathEffect) return;

        EnsureDefaultDeathEffectTemplate();
        GameObject defaultEffect = SpawnEffectObject(defaultDeathEffectTemplate, position, Quaternion.identity, effectLifetime);
        if (defaultEffect != null)
        {
            ParticleSystem particles = defaultEffect.GetComponent<ParticleSystem>();
            if (particles != null)
            {
                particles.Clear(true);
                int particleCount = entityType == EntityType.Enemy
                    ? Mathf.Clamp(defaultDeathParticleCount, 1, 12)
                    : defaultDeathParticleCount;
                particles.Emit(particleCount);
                particles.Play(true);
            }
        }
    }

    private void SpawnPuddle()
    {
        bool shouldSpawn = entityType == EntityType.Enemy
            ? (spawnPuddleForEnemy && allowEnemyPuddles)
            : spawnPuddleForPlayer;
        if (!shouldSpawn) return;

        Vector3 position = transform.position + (Vector3)puddleOffset;
        GameObject prefab = puddlePrefab;

        if (prefab == null && useDefaultPuddle)
        {
            EnsureDefaultPuddleTemplate();
            prefab = defaultPuddleTemplate;
        }

        if (prefab == null) return;

        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;
        GameObject puddle = pool.Spawn(prefab, position, Quaternion.identity);

        if (puddle == null) return;
        puddle.transform.localScale = new Vector3(puddleScale.x, puddleScale.y, 1f);

        float effectiveLifetime = puddleLifetime;
        if (entityType == EntityType.Enemy && effectiveLifetime <= 0f)
            effectiveLifetime = Mathf.Max(0.1f, enemyPuddleAutoCleanupTime);

        if (effectiveLifetime > 0f)
            pool.ReturnAfter(puddle, effectiveLifetime);
    }

    private GameObject SpawnEffectObject(GameObject prefab, Vector3 position, Quaternion rotation, float lifetime)
    {
        if (prefab == null) return null;

        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return null;
        GameObject effect = pool.Spawn(prefab, position, rotation);
        if (effect == null) return null;
        if (lifetime > 0f) pool.ReturnAfter(effect, lifetime);
        return effect;
    }

    private static void PlayAllParticleSystems(GameObject root)
    {
        if (root == null) return;

        particleBuffer.Clear();
        root.GetComponentsInChildren<ParticleSystem>(true, particleBuffer);
        for (int i = 0; i < particleBuffer.Count; i++)
        {
            ParticleSystem particles = particleBuffer[i];
            if (particles == null) continue;
            particles.Clear(true);
            particles.Play(true);
        }
        particleBuffer.Clear();
    }

    private static void EnsureDefaultDeathEffectTemplate()
    {
        if (defaultDeathEffectTemplate != null) return;

        defaultDeathEffectTemplate = new GameObject("Crocau Default Death Effect Template");
        defaultDeathEffectTemplate.SetActive(false);

        ParticleSystem ps = defaultDeathEffectTemplate.AddComponent<ParticleSystem>();
        ConfigureParticles(ps, new Color(0.25f, 0.075f, 0.025f), false);

        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 4.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
        main.gravityModifier = 0.5f;
    }

    private void EnsureDefaultPuddleTemplate()
    {
        if (defaultPuddleTemplate != null) return;

        defaultPuddleTemplate = new GameObject("Crocau Default Puddle Template");
        defaultPuddleTemplate.SetActive(false);

        SpriteRenderer sr = defaultPuddleTemplate.AddComponent<SpriteRenderer>();
        sr.sprite = GetPuddleSprite();
        sr.color = new Color(0.38f, 0.16f, 0.055f);
        if (renderers.Length > 0 && renderers[0] != null)
        {
            sr.sortingLayerID = renderers[0].sortingLayerID;
            sr.sortingOrder = renderers[0].sortingOrder - 1;
        }
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip == null || audioSource == null) return;
        audioSource.pitch = randomizePitch ? Random.Range(pitchRange.x, pitchRange.y) : 1f;
        audioSource.PlayOneShot(clip, volume);
        audioSource.pitch = 1f;
    }

    private static void ConfigureParticles(ParticleSystem ps, Color tint, bool looping)
    {
        var main = ps.main;
        main.loop = looping;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = looping
            ? new ParticleSystem.MinMaxCurve(0.35f, 0.7f)
            : new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        main.startSpeed = looping
            ? new ParticleSystem.MinMaxCurve(0.25f, 0.75f)
            : new ParticleSystem.MinMaxCurve(1.5f, 3.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
        main.startColor = tint;
        main.gravityModifier = looping ? 0.1f : 0.45f;
        main.maxParticles = 100;

        var emission = ps.emission;
        emission.enabled = looping;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = looping ? ParticleSystemShapeType.Box : ParticleSystemShapeType.Circle;
        shape.scale = new Vector3(0.5f, 0.18f, 0.02f);

        ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.sortingOrder = 20;
        Material material = GetSharedParticleMaterial();
        if (material != null)
            renderer.sharedMaterial = material;
    }

    private static Material GetSharedParticleMaterial()
    {
        if (sharedParticleMaterial != null) return sharedParticleMaterial;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader != null)
            sharedParticleMaterial = new Material(shader) { name = "Crocau Shared Particle Material" };
        return sharedParticleMaterial;
    }

    private static Sprite GetPuddleSprite()
    {
        if (puddleSprite != null) return puddleSprite;

        const int width = 96;
        const int height = 48;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.name = "Crocau Runtime Puddle Texture";
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float nx = (x / (float)width) * 2f - 1f;
                float ny = (y / (float)height) * 2f - 1f;
                float angle = Mathf.Atan2(ny, nx);
                float edge = 0.78f + 0.07f * Mathf.Sin(angle * 5f) + 0.04f * Mathf.Sin(angle * 9f);
                float distance = Mathf.Sqrt(nx * nx + ny * ny * 1.35f);
                float alpha = 1f - Mathf.SmoothStep(edge - 0.05f, edge + 0.03f, distance);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply(false, true);
        puddleSprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 48f);
        puddleSprite.name = "Crocau Runtime Puddle";
        return puddleSprite;
    }

    private IEnumerator PauseAfterDelay()
    {
        yield return new WaitForSecondsRealtime(pauseDelay);
        Time.timeScale = 0f;
    }

    public void ResumeAfterGameOver()
    {
        Time.timeScale = 1f;
        if (gameOverPanel != null)
            gameOverPanel.SetActive(false);
    }

    private void OnDisable()
    {
        // Inimigos sem EnemyBasicMovement são registrados diretamente no CRManager.
        // Ao voltar ao pool, removemos da contagem imediatamente (sem esperar a limpeza periódica).
        if (entityType == EntityType.Enemy)
        {
            EnemySpawnSystem manager = EnemySpawnSystem.Instance;
            if (manager != null) manager.UnregisterIndependentEnemy(this);
        }

        flashRemaining = 0f;
        punchRemaining = 0f;

        if (runtimeMeltObject != null)
        {
            CrocauEffectFactory.Return(runtimeMeltObject);
            runtimeMeltObject = null;
            runtimeMelt = null;
            runtimeMeltRenderer = null;
        }
        if (pingoHotEffectInstance != null)
        {
            CrocauEffectFactory.Return(pingoHotEffectInstance);
            pingoHotEffectInstance = null;
        }
        pingoHotActive = false;
        // Não deixa os bônus de adrenalina presos ao jogador enquanto ele está no pool
        // ou temporariamente desativado pelo micro-ondas.
        if (cachedPlayerController != null)
            cachedPlayerController.SetAdrenalineMoveSpeedMultiplier(1f);
        if (cachedPlayerGuns != null)
        {
            for (int i = 0; i < cachedPlayerGuns.Length; i++)
                if (cachedPlayerGuns[i] != null)
                    cachedPlayerGuns[i].SetAdrenalineFireRateMultiplier(1f);
        }
        if (PlayerInstance == this)
            PlayerInstance = null;
        if (hitStopRoutine != null)
        {
            StopCoroutine(hitStopRoutine);
            hitStopRoutine = null;
            hitStopPending = false;
            if (Time.timeScale <= 0f) Time.timeScale = 1f;
        }

        if (pauseRoutine != null)
        {
            StopCoroutine(pauseRoutine);
            pauseRoutine = null;
        }
    }

    private void OnValidate()
    {
        minimumCR = Mathf.Max(0f, minimumCR);
        maximumCR = Mathf.Max(minimumCR + 0.01f, maximumCR);
        startingCR = Mathf.Clamp(startingCR, minimumCR, maximumCR);
        minimumVisualScale = Mathf.Clamp(minimumVisualScale, 0.1f, 1f);
        scaleSmoothness = Mathf.Max(0.1f, scaleSmoothness);
        flashDuration = Mathf.Max(0.01f, flashDuration);
        effectLifetime = Mathf.Max(0.1f, effectLifetime);
        hitStopSeconds = Mathf.Max(0.005f, hitStopSeconds);
        hitStopDamageRatio = Mathf.Clamp(hitStopDamageRatio, 0.01f, 1f);
        healthBarSmoothSpeed = Mathf.Max(0.01f, healthBarSmoothSpeed);
        healthBarPunchDuration = Mathf.Max(0.01f, healthBarPunchDuration);
        destroyDelay = Mathf.Max(0.1f, destroyDelay);
        pauseDelay = Mathf.Max(0f, pauseDelay);
        pitchRange.x = Mathf.Clamp(pitchRange.x, 0.1f, 3f);
        pitchRange.y = Mathf.Clamp(pitchRange.y, pitchRange.x, 3f);
    }
}
