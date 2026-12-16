using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controla a Barra da Essência do Crocau.
/// 0 = Doce, 50 = Meio-termo, 100 = Amargo.
/// </summary>
[DisallowMultipleComponent]
public sealed class BdEController : MonoBehaviour
{
    public enum EssenceState
    {
        Doce,
        MeioTermo,
        Amargo
    }

    public static BdEController Instance { get; private set; }

    [Header("REFERÊNCIAS")]
    [SerializeField] private Slider essenceSlider;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private CRManager playerHealth;
    [SerializeField] private GunBase playerWeapon;

    [Header("BARRA — ESCALA 0 A 100")]
    [SerializeField, Range(0f, 100f)] private float startingValue = 50f;
    [Tooltip("Valores até este limite ativam o estado Doce.")]
    [SerializeField, Range(0f, 49f)] private float sweetThreshold = 15f;
    [Tooltip("Valores a partir deste limite ativam o estado Amargo.")]
    [SerializeField, Range(51f, 100f)] private float bitterThreshold = 85f;
    [Header("HISTERESE")]
    [SerializeField, Range(0f, 49f)] private float sweetExitThreshold = 22f;
    [SerializeField, Range(51f, 100f)] private float bitterExitThreshold = 78f;

    [Header("MOVIMENTAÇÃO DA BARRA")]
    [Tooltip("Quanto a barra avança em direção ao Amargo por inimigo eliminado.")]
    [SerializeField, Min(0f)] private float bitterPointsPerKill = 1f;
    [Tooltip("Tempo sem eliminar inimigos antes de começar a avançar para o Doce.")]
    [SerializeField, Min(0f)] private float sweetDelayAfterKill = 2f;
    [Tooltip("Quantos pontos por segundo a barra avança para o Doce após o atraso.")]
    [SerializeField, Min(0f)] private float sweetPointsPerSecond = 1f;

    [Header("ATRIBUTOS — DOCE")]
    [SerializeField, Min(0.01f)] private float sweetMaximumHealth = 50f;
    [SerializeField] private float sweetDamageModifier = -5f;
    [SerializeField, Min(0.1f)] private float sweetMoveSpeed = 6f;
    [Tooltip("Modificador de disparos por segundo. -0.5 reduz a taxa de 6 para 5.5 disparos/s.")]
    [SerializeField] private float sweetShotsPerSecondModifier = -0.5f;

    [Header("ATRIBUTOS — MEIO-TERMO")]
    [SerializeField, Min(0.01f)] private float balancedMaximumHealth = 100f;
    [SerializeField] private float balancedDamageModifier = 0f;
    [SerializeField, Min(0.1f)] private float balancedMoveSpeed = 4.5f;
    [SerializeField] private float balancedShotsPerSecondModifier = 0f;

    [Header("ATRIBUTOS — AMARGO")]
    [SerializeField, Min(0.01f)] private float bitterMaximumHealth = 150f;
    [SerializeField] private float bitterDamageModifier = 15f;
    [SerializeField, Min(0.1f)] private float bitterMoveSpeed = 3.7f;
    [SerializeField] private float bitterShotsPerSecondModifier = 1.5f;
    [SerializeField, Min(0f)] private float sweetCRRegenPerSecond = 1.2f;

    [Header("EFEITOS DOS EXTREMOS — PREFABS OPCIONAIS")]
    [SerializeField] private GameObject bitterAuraPrefab;
    [SerializeField] private GameObject sweetCaramelTrailPrefab;
    [SerializeField] private bool useDefaultEffects = true;
    [SerializeField, Min(0.05f)] private float sweetTrailInterval = 0.28f;

    [Header("ONDA DE CALOR — ENTRADA NO AMARGO")]
    [SerializeField, Min(0.5f)] private float bitterHeatRadius = 3.8f;
    [SerializeField, Min(0f)] private float bitterHeatDamage = 8f;
    [SerializeField, Min(0f)] private float bitterHeatImpulse = 9f;
    [SerializeField] private LayerMask bitterHeatLayers = Physics2D.DefaultRaycastLayers;
    private readonly Collider2D[] bitterHeatBuffer = new Collider2D[128];

    [Header("ATUALIZAÇÃO VISUAL")]
    [SerializeField] private bool disableSliderInteraction = true;

    private float essenceValue;
    private float timeSinceLastKill;
    private EssenceState currentState;
    private bool stateInitialized;
    private bool overloadActive;
    private bool overloadBitter;
    private float overloadEndsAt;
    private float nextSweetTrailAt;
    private GameObject bitterAuraInstance;
    private Transform playerVisualRoot;

    public float EssenceValue => essenceValue;
    public float TimeSinceLastKill => timeSinceLastKill;
    public EssenceState CurrentState => currentState;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("BdEController: existe mais de um controlador da Barra da Essência ativo.", this);
            enabled = false;
            return;
        }

        Instance = this;

        if (essenceSlider == null)
            essenceSlider = GetComponent<Slider>();

        ResolveReferences();
        ConfigureSlider();
        playerVisualRoot = playerController != null ? playerController.transform : transform;
        PrewarmEffectPrefabs();
    }

    private void Start()
    {
        ResetBdE();
    }

    private void Update()
    {
        timeSinceLastKill += Time.deltaTime;

        if (overloadActive)
        {
            if (Time.time >= overloadEndsAt) EndOverload();
            else SetEssenceValue(overloadBitter ? 100f : 0f);
        }
        else if (timeSinceLastKill >= sweetDelayAfterKill && sweetPointsPerSecond > 0f)
        {
            SetEssenceValue(essenceValue - sweetPointsPerSecond * Time.deltaTime);
        }

        if (currentState == EssenceState.Doce && playerHealth != null && sweetCRRegenPerSecond > 0f)
            playerHealth.Heal(sweetCRRegenPerSecond * Time.deltaTime);

        if (currentState == EssenceState.Doce && (sweetCaramelTrailPrefab != null || useDefaultEffects))
        {
            if (Time.time >= nextSweetTrailAt && playerVisualRoot != null)
            {
                float trailScale = overloadActive ? 0.62f : 0.42f;
                CrocauEffectFactory.Spawn(sweetCaramelTrailPrefab, CrocauEffectFactory.EffectKind.Caramel,
                    playerVisualRoot.position, new Vector3(trailScale, trailScale, 1f), new Color(0.72f, 0.30f, 0.08f, overloadActive ? 0.95f : 0.78f), 0.75f);
                nextSweetTrailAt = Time.time + sweetTrailInterval * (overloadActive ? 0.45f : 1f);
            }
        }
    }

    /// <summary>Trava temporariamente a essência no extremo doce (false) ou amargo (true).</summary>
    public void StartOverload(bool bitter, float duration)
    {
        overloadActive = true;
        overloadBitter = bitter;
        overloadEndsAt = Time.time + Mathf.Max(0.1f, duration);
        SetEssenceValue(bitter ? 100f : 0f);
        RefreshExtremeAura();
    }

    public void EndOverload()
    {
        overloadActive = false;
        overloadEndsAt = 0f;
        RefreshExtremeAura();
    }

    private void PrewarmEffectPrefabs()
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;
        if (bitterAuraPrefab != null) pool.Prewarm(bitterAuraPrefab, 1);
        if (sweetCaramelTrailPrefab != null) pool.Prewarm(sweetCaramelTrailPrefab, 8);
    }

    private void ResolveReferences()
    {
        if (playerController == null && playerHealth != null)
            playerController = playerHealth.GetComponent<PlayerController>();

        if (playerHealth == null && playerController != null)
            playerHealth = playerController.GetComponent<CRManager>();

        if (playerWeapon == null && playerController != null)
            playerWeapon = playerController.GetComponentInChildren<GunBase>(true);
    }

    private void ConfigureSlider()
    {
        if (essenceSlider == null)
        {
            Debug.LogWarning("BdEController: atribua o Slider horizontal da Barra da Essência no Inspector.", this);
            return;
        }

        essenceSlider.minValue = 0f;
        essenceSlider.maxValue = 100f;
        essenceSlider.wholeNumbers = false;

        if (disableSliderInteraction)
            essenceSlider.interactable = false;
    }

    /// <summary>Chamado pelo CRManager uma única vez quando um inimigo morre.</summary>
    public void RegisterEnemyKill()
    {
        timeSinceLastKill = 0f;
        SetEssenceValue(essenceValue + bitterPointsPerKill);
    }

    /// <summary>Reinicia a barra para o centro no início de uma nova partida.</summary>
    public void ResetBdE()
    {
        timeSinceLastKill = 0f;
        essenceValue = Mathf.Clamp(startingValue, 0f, 100f);

        if (essenceSlider != null)
            essenceSlider.SetValueWithoutNotify(essenceValue);

        ApplyState(DetermineState(essenceValue), true);
    }

    /// <summary>Permite que um sistema externo defina a barra, por exemplo em testes.</summary>
    public void SetEssenceValue(float value)
    {
        float clamped = Mathf.Clamp(value, 0f, 100f);
        if (Mathf.Approximately(clamped, essenceValue))
            return;

        essenceValue = clamped;

        if (essenceSlider != null)
            essenceSlider.SetValueWithoutNotify(essenceValue);

        EssenceState nextState = DetermineState(essenceValue);
        if (!stateInitialized || nextState != currentState)
            ApplyState(nextState, false);
    }

    private EssenceState DetermineState(float value)
    {
        if (!stateInitialized)
        {
            if (value <= sweetThreshold) return EssenceState.Doce;
            if (value >= bitterThreshold) return EssenceState.Amargo;
            return EssenceState.MeioTermo;
        }

        // O estado extremo só é abandonado após cruzar o limite de saída.
        if (currentState == EssenceState.Doce && value <= sweetExitThreshold)
            return EssenceState.Doce;
        if (currentState == EssenceState.Amargo && value >= bitterExitThreshold)
            return EssenceState.Amargo;

        if (value <= sweetThreshold) return EssenceState.Doce;
        if (value >= bitterThreshold) return EssenceState.Amargo;
        return EssenceState.MeioTermo;
    }

    private void ApplyState(EssenceState newState, bool force)
    {
        if (!force && stateInitialized && currentState == newState)
            return;

        bool enteredBitter = newState == EssenceState.Amargo &&
            (!stateInitialized || currentState != EssenceState.Amargo);

        currentState = newState;
        stateInitialized = true;

        if (playerController == null || playerHealth == null || playerWeapon == null)
            ResolveReferences();

        float health;
        float damageModifier;
        float moveSpeed;
        float shotsPerSecondModifier;

        switch (newState)
        {
            case EssenceState.Doce:
                health = sweetMaximumHealth;
                damageModifier = sweetDamageModifier;
                moveSpeed = sweetMoveSpeed;
                shotsPerSecondModifier = sweetShotsPerSecondModifier;
                break;

            case EssenceState.Amargo:
                health = bitterMaximumHealth;
                damageModifier = bitterDamageModifier;
                moveSpeed = bitterMoveSpeed;
                shotsPerSecondModifier = bitterShotsPerSecondModifier;
                break;

            default:
                health = balancedMaximumHealth;
                damageModifier = balancedDamageModifier;
                moveSpeed = balancedMoveSpeed;
                shotsPerSecondModifier = balancedShotsPerSecondModifier;
                break;
        }

        if (playerHealth != null)
            playerHealth.SetMaximumCR(health, true);

        if (playerController != null)
            playerController.SetEssenceMoveSpeed(moveSpeed);

        if (playerWeapon != null)
        {
            playerWeapon.SetEssenceModifiers(damageModifier, shotsPerSecondModifier);
            playerWeapon.SetEssencePierceBonus(newState == EssenceState.Amargo ? 1 : 0);
        }

        RefreshExtremeAura();
        if (enteredBitter)
            TriggerBitterHeatWave();
    }

    private void TriggerBitterHeatWave()
    {
        Vector2 center = playerHealth != null
            ? (Vector2)playerHealth.transform.position
            : (playerVisualRoot != null ? (Vector2)playerVisualRoot.position : (Vector2)transform.position);

        int count = Physics2D.OverlapCircleNonAlloc(center, bitterHeatRadius, bitterHeatBuffer, bitterHeatLayers);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = bitterHeatBuffer[i];
            if (hit == null) continue;

            CRManager enemy = hit.GetComponentInParent<CRManager>();
            if (enemy == null || enemy.Type != CRManager.EntityType.Enemy || enemy.IsDead)
                continue;

            bool duplicate = false;
            for (int j = 0; j < i; j++)
            {
                Collider2D previous = bitterHeatBuffer[j];
                if (previous != null && previous.GetComponentInParent<CRManager>() == enemy)
                {
                    duplicate = true;
                    break;
                }
            }
            if (duplicate) continue;

            if (bitterHeatDamage > 0f)
                enemy.TakeDamage(bitterHeatDamage);

            Rigidbody2D enemyBody = hit.attachedRigidbody;
            if (enemyBody == null) enemyBody = enemy.GetComponent<Rigidbody2D>();
            if (enemyBody != null && enemyBody.simulated && bitterHeatImpulse > 0f)
            {
                Vector2 away = enemyBody.position - center;
                if (away.sqrMagnitude < 0.0001f) away = Vector2.up;
                enemyBody.AddForce(away.normalized * bitterHeatImpulse, ForceMode2D.Impulse);
            }
        }

        if (useDefaultEffects)
            CrocauEffectFactory.Spawn(null, CrocauEffectFactory.EffectKind.Shockwave,
                center, Vector3.one * bitterHeatRadius * 2f,
                new Color(1f, 0.22f, 0.035f, 0.9f), 0.5f);

        CrocauScreenShake.Shake(Camera.main != null ? Camera.main.transform : null, 0.58f, 0.26f);
    }

    private void RefreshExtremeAura()
    {
        if (bitterAuraInstance != null)
        {
            CrocauEffectFactory.Return(bitterAuraInstance);
            bitterAuraInstance = null;
        }

        if (currentState == EssenceState.Amargo && playerVisualRoot != null && (bitterAuraPrefab != null || useDefaultEffects))
        {
            float auraScale = overloadActive ? 2.15f : 1.65f;
            bitterAuraInstance = CrocauEffectFactory.Spawn(bitterAuraPrefab, CrocauEffectFactory.EffectKind.HeatAura,
                playerVisualRoot.position, new Vector3(auraScale, auraScale, 1f),
                new Color(1f, 0.18f, 0.025f, overloadActive ? 0.68f : 0.38f), 0f, playerVisualRoot);
        }
    }

    private void OnDisable()
    {
        overloadActive = false;
        overloadEndsAt = 0f;
        if (bitterAuraInstance != null) CrocauEffectFactory.Return(bitterAuraInstance);
        bitterAuraInstance = null;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnValidate()
    {
        startingValue = Mathf.Clamp(startingValue, 0f, 100f);
        sweetThreshold = Mathf.Clamp(sweetThreshold, 0f, 49f);
        bitterThreshold = Mathf.Clamp(bitterThreshold, 51f, 100f);
        sweetExitThreshold = Mathf.Clamp(sweetExitThreshold, sweetThreshold, 49f);
        bitterExitThreshold = Mathf.Clamp(bitterExitThreshold, 51f, bitterThreshold);
        bitterPointsPerKill = Mathf.Max(0f, bitterPointsPerKill);
        sweetDelayAfterKill = Mathf.Max(0f, sweetDelayAfterKill);
        sweetPointsPerSecond = Mathf.Max(0f, sweetPointsPerSecond);
        sweetMaximumHealth = Mathf.Max(0.01f, sweetMaximumHealth);
        balancedMaximumHealth = Mathf.Max(0.01f, balancedMaximumHealth);
        bitterMaximumHealth = Mathf.Max(0.01f, bitterMaximumHealth);
        sweetMoveSpeed = Mathf.Max(0.1f, sweetMoveSpeed);
        balancedMoveSpeed = Mathf.Max(0.1f, balancedMoveSpeed);
        bitterMoveSpeed = Mathf.Max(0.1f, bitterMoveSpeed);
        bitterHeatRadius = Mathf.Max(0.5f, bitterHeatRadius);
        bitterHeatDamage = Mathf.Max(0f, bitterHeatDamage);
        bitterHeatImpulse = Mathf.Max(0f, bitterHeatImpulse);
    }
}
