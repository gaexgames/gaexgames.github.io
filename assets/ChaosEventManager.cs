using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Dispara Eventos Relâmpago a cada 45 segundos de partida. Todos os visuais
/// usam prefab opcional ou template procedural reaproveitado pelo ObjectPoolManager.
/// </summary>
[DisallowMultipleComponent]
public sealed class ChaosEventManager : MonoBehaviour
{
    private enum ChaosEvent { None, CocoaRain, RushHour, CacauFakeInvasion, SweetBitterOverload, HordePanic, ComboFrenzy, SweetRelief, CaramelFog }

    private struct FallingBomb
    {
        public GameObject visual;
        public Vector3 start;
        public Vector3 target;
        public float startedAt;
        public float impactAt;
        public bool active;
    }

    [Header("REFERÊNCIAS")]
    [SerializeField] private TimerGame timerGame;
    [SerializeField] private Transform playerRoot;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private CRManager playerCR;
    [SerializeField] private BdEController essence;
    [SerializeField] private EnemySpawnSystem enemySpawner;
    [SerializeField] private ScoreManager scoreManager;
    [SerializeField] private Transform cameraShakeTarget;

    [Header("ALERTA E ÁUDIO")]
    [SerializeField] private GameObject alertRoot;
    [SerializeField] private TMP_Text alertTMP;
    [SerializeField] private Text alertLegacy;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip eventAlertSound;

    [Header("CHUVA DE CACAU — PREFABS OPCIONAIS")]
    [SerializeField] private GameObject warningZonePrefab;
    [SerializeField] private GameObject bombPrefab;
    [SerializeField] private GameObject explosionPrefab;
    [SerializeField] private bool useDefaultEffects = true;
    [SerializeField, Min(0.5f)] private float warningDelay = 1.2f;
    [SerializeField, Min(0.1f)] private float bombInterval = 0.58f;
    [SerializeField, Min(0.5f)] private float rainRadius = 6f;
    [SerializeField, Min(0.5f)] private float explosionRadius = 2.35f;
    [SerializeField, Min(1f)] private float explosionDamage = 75f;

    [Header("INVASÃO DE CACAU FAKES")]
    [SerializeField] private GameObject cacauFakePrefab;
    [SerializeField, Range(3, 4)] private int microwaveWaveCount = 4;
    [SerializeField, Min(1f)] private float microwaveWaveRadius = 8f;

    [Header("EVENTOS EXTRAS")]
    [SerializeField, Range(0f, 1f)] private float sweetReliefHealRatio = 0.22f;
    [SerializeField, Min(0)] private int sweetReliefBonusPoints = 300;
    [SerializeField, Min(1f)] private float hordePanicSpawnMultiplier = 1.9f;
    [SerializeField, Min(1f)] private float hordePanicSpeedMultiplier = 1.35f;

    [Header("FEEDBACK")]
    [SerializeField, Min(0f)] private float eventShake = 0.45f;
    [SerializeField, Min(0f)] private float eventShakeDuration = 0.25f;

    private const int BombCapacity = 32;
    private readonly FallingBomb[] bombs = new FallingBomb[BombCapacity];
    private readonly Collider2D[] overlapBuffer = new Collider2D[128];
    private readonly CRManager[] damagedBuffer = new CRManager[128];
    private int damagedCount;
    private ChaosEvent activeEvent;

    public bool IsEventActive => activeEvent != ChaosEvent.None;
    private readonly int[] eventOrder = new int[8];
    private int nextEventIndex;
    private int previousEvent;
    private float nextEventAt = 45f;
    private float eventEndsAt;
    private float nextBombAt;
    private bool alertVisible;

    private void Awake()
    {
        ResolveReferences();
        ShuffleEventOrder();
        if (alertRoot != null) alertRoot.SetActive(false);
        CrocauEffectFactory.PrewarmDefaults();
        PrewarmConfiguredPrefabs();
    }

    private void Start()
    {
        // Garante que os singletons dos demais sistemas já executaram Awake.
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (playerRoot != null)
        {
            if (playerController == null) playerController = playerRoot.GetComponent<PlayerController>();
            if (playerCR == null) playerCR = playerRoot.GetComponent<CRManager>();
        }
        if (essence == null) essence = BdEController.Instance;
        if (enemySpawner == null) enemySpawner = EnemySpawnSystem.Instance;
        if (scoreManager == null) scoreManager = ScoreManager.Instance;
        if (cameraShakeTarget == null && Camera.main != null) cameraShakeTarget = Camera.main.transform;
        CrocauScreenShake.Prepare(cameraShakeTarget);
    }

    private void PrewarmConfiguredPrefabs()
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;
        if (warningZonePrefab != null) pool.Prewarm(warningZonePrefab, 8);
        if (bombPrefab != null) pool.Prewarm(bombPrefab, 12);
        if (explosionPrefab != null) pool.Prewarm(explosionPrefab, 8);
        if (cacauFakePrefab != null) pool.Prewarm(cacauFakePrefab, microwaveWaveCount);
    }

    private void Update()
    {
        float elapsed = timerGame != null ? timerGame.ElapsedSeconds : Time.timeSinceLevelLoad;
        if (activeEvent == ChaosEvent.None && elapsed >= nextEventAt)
            StartNextEvent(elapsed);

        UpdateBombs();

        if (activeEvent == ChaosEvent.CocoaRain && Time.time >= nextBombAt && Time.time < eventEndsAt)
        {
            ScheduleBomb();
            nextBombAt = Time.time + bombInterval;
        }

        if (activeEvent != ChaosEvent.None && elapsed >= eventEndsAt)
            EndActiveEvent();
    }

    private void StartNextEvent(float elapsed)
    {
        if (nextEventIndex >= eventOrder.Length)
            ShuffleEventOrder();

        activeEvent = (ChaosEvent)eventOrder[nextEventIndex++];
        previousEvent = (int)activeEvent;
        nextEventAt += 45f;
        switch (activeEvent)
        {
            case ChaosEvent.CocoaRain:
                eventEndsAt = elapsed + 12f;
                nextBombAt = Time.time;
                ShowAlert("CHUVA DE CACAU! FUJA DAS MARCAS VERMELHAS!");
                Shake();
                break;
            case ChaosEvent.RushHour:
                eventEndsAt = elapsed + 15f;
                if (enemySpawner != null) enemySpawner.SetSpawnRateMultiplier(3f);
                if (scoreManager != null) scoreManager.SetEventScoreMultiplier(2f);
                if (playerController != null) playerController.SetChaosMoveSpeedMultiplier(1.25f);
                ShowAlert("HORA DO RUSH! SPAWN 3X • PONTOS 2X • VELOCIDADE +25%");
                Shake();
                break;
            case ChaosEvent.CacauFakeInvasion:
                eventEndsAt = elapsed + 4f;
                SpawnCacauFakeWave();
                ShowAlert("INVASÃO DE CACAU FAKES! NÃO DEIXE ENCOSTAR!");
                Shake();
                break;
            case ChaosEvent.SweetBitterOverload:
                eventEndsAt = elapsed + 12f;
                if (essence != null) essence.StartOverload(Random.value >= 0.5f, 12f);
                ShowAlert("SOBRECARGA DE ESSÊNCIA! MODO EXTREMO ATIVADO!");
                Shake();
                break;
            case ChaosEvent.HordePanic:
                eventEndsAt = elapsed + 14f;
                if (enemySpawner != null)
                {
                    enemySpawner.SetSpawnRateMultiplier(hordePanicSpawnMultiplier);
                    enemySpawner.SetEnemySpeedMultiplier(hordePanicSpeedMultiplier);
                }
                ShowAlert("PÂNICO NA HORDA! ELES ESTÃO MAIS RÁPIDOS E AGRESSIVOS!");
                Shake();
                break;
            case ChaosEvent.ComboFrenzy:
                eventEndsAt = elapsed + 14f;
                if (scoreManager != null) scoreManager.SetEventScoreMultiplier(2.5f);
                ShowAlert("FEBRE DE CACAU! CADA ABATE VALE MUITO MAIS!");
                Shake();
                break;
            case ChaosEvent.SweetRelief:
                eventEndsAt = elapsed + 5f;
                if (playerCR != null && !playerCR.IsDead)
                    playerCR.Heal(playerCR.MaximumCR * sweetReliefHealRatio);
                if (scoreManager != null && sweetReliefBonusPoints > 0)
                    scoreManager.AddPoints(sweetReliefBonusPoints);
                ShowAlert("RECOMPENSA DOCE! CURA E PONTOS BÔNUS!");
                Shake();
                break;
            case ChaosEvent.CaramelFog:
                eventEndsAt = elapsed + 12f;
                if (playerController != null) playerController.SetChaosMoveSpeedMultiplier(1.18f);
                if (enemySpawner != null) enemySpawner.SetEnemySpeedMultiplier(1.18f);
                ShowAlert("NÉVOA DE CARAMELO! TODO MUNDO FICOU MAIS RÁPIDO!");
                Shake();
                break;
        }
    }

    private void ShuffleEventOrder()
    {
        for (int i = 0; i < eventOrder.Length; i++)
            eventOrder[i] = i + 1;

        for (int i = eventOrder.Length - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            int value = eventOrder[i];
            eventOrder[i] = eventOrder[swapIndex];
            eventOrder[swapIndex] = value;
        }

        // Evita que o último evento de um ciclo seja repetido logo no início do próximo.
        if (previousEvent != 0 && eventOrder[0] == previousEvent)
        {
            int swapIndex = Random.Range(1, eventOrder.Length);
            int value = eventOrder[0];
            eventOrder[0] = eventOrder[swapIndex];
            eventOrder[swapIndex] = value;
        }
        nextEventIndex = 0;
    }

    private void EndActiveEvent()
    {
        if (activeEvent == ChaosEvent.RushHour || activeEvent == ChaosEvent.ComboFrenzy)
        {
            if (scoreManager != null) scoreManager.SetEventScoreMultiplier(1f);
        }
        if (activeEvent == ChaosEvent.RushHour)
        {
            if (enemySpawner != null) enemySpawner.SetSpawnRateMultiplier(1f);
            if (playerController != null) playerController.SetChaosMoveSpeedMultiplier(1f);
        }
        if (activeEvent == ChaosEvent.HordePanic)
        {
            if (enemySpawner != null)
            {
                enemySpawner.SetSpawnRateMultiplier(1f);
                enemySpawner.SetEnemySpeedMultiplier(1f);
            }
        }
        else if (activeEvent == ChaosEvent.CaramelFog && enemySpawner != null)
        {
            enemySpawner.SetEnemySpeedMultiplier(1f);
        }
        if (activeEvent == ChaosEvent.CaramelFog && playerController != null)
            playerController.SetChaosMoveSpeedMultiplier(1f);
        if (activeEvent == ChaosEvent.SweetBitterOverload && essence != null)
            essence.EndOverload();

        activeEvent = ChaosEvent.None;
        HideAlert();
    }

    private void ShowAlert(string message)
    {
        if (alertRoot != null) alertRoot.SetActive(true);
        if (alertTMP != null) alertTMP.text = message;
        if (alertLegacy != null) alertLegacy.text = message;
        alertVisible = true;
        if (audioSource != null && eventAlertSound != null) audioSource.PlayOneShot(eventAlertSound);
    }

    private void HideAlert()
    {
        if (!alertVisible) return;
        if (alertRoot != null) alertRoot.SetActive(false);
        alertVisible = false;
    }

    private void ScheduleBomb()
    {
        if (playerRoot == null) return;
        int slot = -1;
        for (int i = 0; i < bombs.Length; i++)
        {
            if (!bombs[i].active) { slot = i; break; }
        }
        if (slot < 0) return;

        Vector2 offset = Random.insideUnitCircle * rainRadius;
        Vector3 target = playerRoot.position + new Vector3(offset.x, offset.y, 0f);
        if (useDefaultEffects || warningZonePrefab != null)
        {
            CrocauEffectFactory.Spawn(warningZonePrefab, CrocauEffectFactory.EffectKind.Warning,
                target, new Vector3(explosionRadius * 2f, explosionRadius * 2f, 1f),
                new Color(1f, 0.08f, 0.04f, 0.72f), warningDelay);
        }

        Vector3 start = target + Vector3.up * 5.5f;
        GameObject visual = useDefaultEffects
            ? CrocauEffectFactory.Spawn(bombPrefab, CrocauEffectFactory.EffectKind.Bomb, start,
                Vector3.one * 0.5f, new Color(0.22f, 0.08f, 0.035f, 1f), 0f)
            : SpawnOnlyCustom(bombPrefab, start);

        bombs[slot] = new FallingBomb
        {
            visual = visual,
            start = start,
            target = target,
            startedAt = Time.time,
            impactAt = Time.time + warningDelay,
            active = true
        };
    }

    private GameObject SpawnOnlyCustom(GameObject prefab, Vector3 position)
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        return prefab != null && pool != null ? pool.Spawn(prefab, position, Quaternion.identity) : null;
    }

    private void UpdateBombs()
    {
        for (int i = 0; i < bombs.Length; i++)
        {
            if (!bombs[i].active) continue;
            FallingBomb bomb = bombs[i];
            float t = Mathf.Clamp01((Time.time - bomb.startedAt) / Mathf.Max(0.01f, bomb.impactAt - bomb.startedAt));
            if (bomb.visual != null)
                bomb.visual.transform.position = Vector3.Lerp(bomb.start, bomb.target, t);

            if (Time.time >= bomb.impactAt)
            {
                if (bomb.visual != null) CrocauEffectFactory.Return(bomb.visual);
                ExplodeAt(bomb.target);
                bomb.active = false;
                bomb.visual = null;
                bombs[i] = bomb;
            }
        }
    }

    private void ExplodeAt(Vector3 position)
    {
        if (useDefaultEffects || explosionPrefab != null)
            CrocauEffectFactory.Spawn(explosionPrefab, CrocauEffectFactory.EffectKind.Explosion,
                position, Vector3.one * explosionRadius * 2f, new Color(1f, 0.28f, 0.04f, 0.95f), 0.55f);

        int count = Physics2D.OverlapCircleNonAlloc(position, explosionRadius, overlapBuffer);
        damagedCount = 0;
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = overlapBuffer[i];
            if (hit == null) continue;
            CRManager targetCR = hit.GetComponentInParent<CRManager>();
            if (targetCR == null || targetCR.IsDead || WasDamaged(targetCR)) continue;
            RememberDamaged(targetCR);
            targetCR.TakeDamage(explosionDamage);
        }
        Shake();
    }

    private bool WasDamaged(CRManager target)
    {
        for (int i = 0; i < damagedCount; i++)
            if (damagedBuffer[i] == target) return true;
        return false;
    }

    private void RememberDamaged(CRManager target)
    {
        if (damagedCount < damagedBuffer.Length) damagedBuffer[damagedCount++] = target;
    }

    private void SpawnCacauFakeWave()
    {
        if (playerRoot == null || enemySpawner == null || cacauFakePrefab == null) return;
        int count = Mathf.Clamp(microwaveWaveCount, 3, 4);
        for (int i = 0; i < count; i++)
        {
            float angle = (Mathf.PI * 2f * i) / count;
            Vector3 position = playerRoot.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * microwaveWaveRadius;
            enemySpawner.ForceSpawnEnemy(cacauFakePrefab, position, 0.5f, true);
        }
    }

    private void Shake()
    {
        CrocauScreenShake.Shake(cameraShakeTarget, eventShake, eventShakeDuration);
    }

    private void OnDisable()
    {
        if (enemySpawner != null)
        {
            enemySpawner.SetSpawnRateMultiplier(1f);
            enemySpawner.SetEnemySpeedMultiplier(1f);
        }
        if (scoreManager != null) scoreManager.SetEventScoreMultiplier(1f);
        if (playerController != null) playerController.SetChaosMoveSpeedMultiplier(1f);
        if (activeEvent == ChaosEvent.SweetBitterOverload && essence != null)
            essence.EndOverload();
        for (int i = 0; i < bombs.Length; i++)
        {
            if (bombs[i].visual != null) CrocauEffectFactory.Return(bombs[i].visual);
            bombs[i].active = false;
            bombs[i].visual = null;
        }
        HideAlert();
        activeEvent = ChaosEvent.None;
    }
}
