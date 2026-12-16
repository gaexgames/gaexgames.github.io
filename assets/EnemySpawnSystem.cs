using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Controlador central da horda do Crocau.
/// Limita inimigos vivos, limita a fila de nascimento e distribui a IA
/// dos inimigos que usam EnemyBasicMovement entre os FixedUpdates.
/// Também aceita inimigos com IA própria, como CacauAtirador e CacauFake.
/// </summary>
[DisallowMultipleComponent]
public sealed class EnemySpawnSystem : MonoBehaviour
{
    [Header("PREFABS E ÁREA")]
    [Tooltip("Cada prefab deve possuir um CRManager configurado como Enemy. Inimigos podem ter IA própria ou EnemyBasicMovement.")]
    [SerializeField] private GameObject[] enemyPrefabs;

    [Tooltip("Peso relativo de spawn para o prefab na MESMA posição do array. Não precisa somar 100: 10, 20 e 70 produzem proporções 10:20:70. Zero desativa aquele inimigo; pesos ausentes usam 1.")]
    [SerializeField, Min(0f)] private float[] enemySpawnPercentages;
    [SerializeField] private bool avoidImmediateRepeat = true;

    [SerializeField] private GameObject spawnAreaObject;
    [SerializeField] private float spawnZ;

    [Header("ESCALADA PROGRESSIVA")]
    [SerializeField] private TimerGame timerGame;
    [SerializeField] private GameObject[] specialEnemyPrefabs;
    [Tooltip("Peso inicial dos inimigos listados apenas em Special Enemy Prefabs. Eles entram na rotação com baixa frequência e aumentam de peso com o tempo.")]
    [SerializeField, Min(0f)] private float specialBaseSpawnWeight = 0.35f;
    [SerializeField, Min(0)] private int maxAliveIncreasePer30Seconds = 8;
    [SerializeField, Min(1)] private int absoluteEnemyCap = 160;
    [SerializeField, Min(0f)] private float specialWeightIncreasePer30Seconds = 0.2f;

    [Header("LIMITES DA HORDA")]
    [Min(0)] [SerializeField] private int initialEnemyCount = 10;
    [Min(1)] [SerializeField] private int maxAliveEnemies = 55;
    [Min(0)] [SerializeField] private int maxPendingSpawns = 18;
    [Min(0)] [SerializeField] private int maxSpawnsPerFrame = 2;
    [Min(0.01f)] [SerializeField] private float spawnInterval = 0.16f;

    [Header("NASCIMENTO APÓS MORTE")]
    [Range(0f, 1f)] [SerializeField] private float spawnChanceOnDeath = 0.65f;
    [Min(0)] [SerializeField] private int minimumSpawnsOnDeath = 0;
    [Min(0)] [SerializeField] private int maximumSpawnsOnDeath = 3;

    [Header("IA CENTRALIZADA")]
    [Tooltip("Quantos inimigos com EnemyBasicMovement recalculam a IA em cada FixedUpdate. Inimigos com IA própria continuam usando seus próprios scripts.")]
    [Min(1)] [SerializeField] private int aiUpdatesPerFixedUpdate = 24;
    [SerializeField] private Transform playerTarget;
    [SerializeField] private string playerTag = "Player";
    [Min(0.1f)] [SerializeField] private float playerSearchInterval = 1f;

    [Header("POOL")]
    [Tooltip("Quantidade pré-aquecida por prefab normal. Ajuste conforme o número de variantes e a capacidade global do ObjectPoolManager.")]
    [SerializeField, Range(0, 160)] private int prewarmPerEnemyPrefab = 48;
    [Tooltip("Quantidade pré-aquecida por prefab especial.")]
    [SerializeField, Range(0, 160)] private int prewarmPerSpecialPrefab = 12;
    [SerializeField] private bool ignoreEnemyVsEnemyCollisions = true;
    [SerializeField] private bool ignorePlayerVsEnemyCollisions = true;
    [SerializeField] private bool showDebugInfo;

    [Header("MANUTENÇÃO")]
    [Tooltip("Intervalo para remover da contagem inimigos com IA própria que foram desativados pelo pooling sem notificar a horda.")]
    [SerializeField, Min(0.1f)] private float inactiveEnemyCleanupInterval = 0.5f;

    private static EnemySpawnSystem instance;
    public static EnemySpawnSystem Instance => instance;

    // Inimigos que usam a IA centralizada.
    private readonly List<EnemyBasicMovement> enemies = new List<EnemyBasicMovement>(256);
    private readonly Dictionary<EnemyBasicMovement, int> enemyIndices = new Dictionary<EnemyBasicMovement, int>(256);

    // Inimigos sem EnemyBasicMovement (por exemplo, CacauFake com IA própria).
    // São contados para respeitar maxAliveEnemies, mas não entram no tick da IA centralizada.
    private readonly List<CRManager> independentlyDrivenEnemies = new List<CRManager>(256);

    private ObjectPoolManager pool;
    private CRManager playerCR;
    private Camera mainCamera;
    private int aiCursor;
    private int pendingSpawns;
    private float nextSpawnTime;
    private float nextPlayerSearchTime;
    private float nextInactiveCleanupTime;
    private bool warnedAboutPool;
    private bool warnedAboutPrefabs;
    private bool warnedAboutSpawnPercentages;
    private bool warnedAboutInvalidPlayerTag;
    private int currentMaxAliveEnemies;
    private int escalationLevel;
    private float nextEscalationAt = 30f;
    private float spawnRateMultiplier = 1f;
    private float enemySpeedMultiplier = 1f;
    private float baseSpawnInterval;
    private GameObject lastSpawnedPrefab;
    // Tabela runtime combina a lista normal com os especiais, evitando exigir que o usuário
    // duplique o mesmo prefab nos dois arrays do Inspector.
    private GameObject[] spawnPrefabs;
    private float[] spawnBaseWeights;
    private bool[] spawnPrefabValidCache;
    private bool[] spawnPrefabSpecialCache;

    public int AliveEnemyCount => enemies.Count + independentlyDrivenEnemies.Count;
    public int PendingSpawnCount => pendingSpawns;
    public int MaximumAliveEnemies => currentMaxAliveEnemies > 0 ? currentMaxAliveEnemies : maxAliveEnemies;
    public float EnemySpeedMultiplier => enemySpeedMultiplier;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogError("Crocau: só pode existir um EnemySpawnSystem ativo na cena.", this);
            enabled = false;
            return;
        }

        instance = this;
        currentMaxAliveEnemies = maxAliveEnemies;
        baseSpawnInterval = spawnInterval;
        pool = ObjectPoolManager.Instance;
        mainCamera = Camera.main;
        FindPlayer();
        BuildSpawnTable();
        ValidateEnemyConfiguration();
        if (pool != null && spawnPrefabs != null)
        {
            for (int i = 0; i < spawnPrefabs.Length; i++)
            {
                if (spawnPrefabs[i] == null) continue;
                bool alsoNormal = ContainsPrefab(enemyPrefabs, spawnPrefabs[i]);
                int prewarmCount = alsoNormal ? prewarmPerEnemyPrefab : prewarmPerSpecialPrefab;
                pool.Prewarm(spawnPrefabs[i], prewarmCount);
            }
        }

        // Evita que a física resolva empurrões/contatos entre todos os inimigos.
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        if (ignoreEnemyVsEnemyCollisions && enemyLayer >= 0)
            Physics2D.IgnoreLayerCollision(enemyLayer, enemyLayer, true);

        IgnorePlayerEnemyCollisions();
    }

    private void Start()
    {
        // Os inimigos já presentes se registram individualmente pelo CRManager.Start.
        // Inimigos criados pelo pool são registrados em OnEnable, sem busca global.
        QueueSpawns(Mathf.Min(initialEnemyCount, Mathf.Max(0, currentMaxAliveEnemies - AliveEnemyCount)));
    }

    private void Update()
    {
        float survived = timerGame != null ? timerGame.ElapsedSeconds : Time.timeSinceLevelLoad;
        while (survived >= nextEscalationAt)
        {
            escalationLevel++;
            currentMaxAliveEnemies = Mathf.Min(absoluteEnemyCap, currentMaxAliveEnemies + maxAliveIncreasePer30Seconds);
            nextEscalationAt += 30f;
        }

        if (playerTarget == null || !playerTarget.gameObject.activeInHierarchy)
        {
            if (Time.time >= nextPlayerSearchTime)
            {
                nextPlayerSearchTime = Time.time + playerSearchInterval;
                FindPlayer();
            }
        }

        CleanupInactiveIndependentlyDrivenEnemies();

        if (pendingSpawns <= 0 || Time.time < nextSpawnTime)
            return;

        int amount = Mathf.Min(maxSpawnsPerFrame, pendingSpawns);
        int spawnedThisFrame = 0;

        for (int i = 0; i < amount; i++)
        {
            if (AliveEnemyCount >= currentMaxAliveEnemies)
                break;

            if (!SpawnOneEnemy())
            {
                // Não martela o pool a cada frame se ele estiver sem capacidade.
                nextSpawnTime = Time.time + 0.5f / Mathf.Max(0.1f, spawnRateMultiplier);
                break;
            }

            pendingSpawns--;
            spawnedThisFrame++;
        }

        if (spawnedThisFrame > 0)
            nextSpawnTime = Time.time + baseSpawnInterval / Mathf.Max(0.1f, spawnRateMultiplier);
    }

    private void FixedUpdate()
    {
        int count = enemies.Count;
        if (count == 0)
            return;

        int budget = Mathf.Max(1, aiUpdatesPerFixedUpdate);
        int updates = Mathf.Min(count, budget);
        int roundsPerEnemy = Mathf.Max(1, Mathf.CeilToInt(count / (float)budget));
        float elapsed = Time.fixedDeltaTime * roundsPerEnemy;

        for (int i = 0; i < updates; i++)
        {
            if (enemies.Count == 0)
                break;

            if (aiCursor >= enemies.Count)
                aiCursor = 0;

            EnemyBasicMovement enemy = enemies[aiCursor];
            aiCursor++;

            if (enemy != null && enemy.isActiveAndEnabled)
                enemy.HordeTick(playerTarget, playerCR, elapsed, mainCamera);
        }
    }

    public void RegisterEnemy(EnemyBasicMovement enemy)
    {
        if (enemy == null || enemyIndices.ContainsKey(enemy))
            return;

        enemyIndices.Add(enemy, enemies.Count);
        enemies.Add(enemy);
    }

    public void UnregisterEnemy(EnemyBasicMovement enemy)
    {
        if (enemy == null || !enemyIndices.TryGetValue(enemy, out int index))
            return;

        int lastIndex = enemies.Count - 1;
        EnemyBasicMovement last = enemies[lastIndex];

        enemies[index] = last;
        enemies.RemoveAt(lastIndex);
        enemyIndices.Remove(enemy);

        if (last != null && last != enemy)
            enemyIndices[last] = index;

        if (aiCursor > index)
            aiCursor--;
        if (aiCursor >= enemies.Count)
            aiCursor = 0;
    }

    /// <summary>Chamado pelo CRManager quando um inimigo morre.</summary>
    public void NotifyEnemyDeath(CRManager deadEnemy)
    {
        if (deadEnemy == null || deadEnemy.Type != CRManager.EntityType.Enemy)
            return;

        EnemyBasicMovement movement = FindMovementForCR(deadEnemy);
        if (movement != null)
            UnregisterEnemy(movement);

        independentlyDrivenEnemies.Remove(deadEnemy);

        if (spawnChanceOnDeath <= 0f || (spawnChanceOnDeath < 1f && Random.value > spawnChanceOnDeath))
            return;

        int min = Mathf.Clamp(minimumSpawnsOnDeath, 0, 20);
        int max = Mathf.Clamp(maximumSpawnsOnDeath, min, 20);
        int requested = Random.Range(min, max + 1);
        QueueSpawns(requested);
    }

    private void QueueSpawns(int amount)
    {
        if (amount <= 0)
            return;

        int freeSlots = currentMaxAliveEnemies - AliveEnemyCount - pendingSpawns;
        int queueSpace = maxPendingSpawns - pendingSpawns;
        int accepted = Mathf.Min(amount, Mathf.Max(0, Mathf.Min(freeSlots, queueSpace)));
        pendingSpawns += accepted;
    }

    private bool SpawnOneEnemy()
    {
        GameObject prefab = GetRandomValidPrefab();
        if (prefab == null)
        {
            if (!warnedAboutPrefabs)
            {
                Debug.LogError("Crocau: configure ao menos um prefab válido em Enemy Prefabs, com CRManager do tipo Enemy e porcentagem de spawn maior que zero.", this);
                warnedAboutPrefabs = true;
            }
            pendingSpawns = 0;
            return false;
        }

        Vector3 position = GetRandomSpawnPosition();
        if (pool == null)
            pool = ObjectPoolManager.Instance;

        GameObject spawnedInstance = null;
        if (pool != null)
            spawnedInstance = pool.Spawn(prefab, position, Quaternion.identity);
        else if (!warnedAboutPool)
        {
            Debug.LogError("Crocau: ObjectPoolManager não encontrado. Adicione-o à cena e configure o pré-aquecimento dos inimigos.", this);
            warnedAboutPool = true;
        }

        if (spawnedInstance == null)
            return false;

        CRManager enemyCR = GetEnemyCR(spawnedInstance);
        if (enemyCR == null || enemyCR.Type != CRManager.EntityType.Enemy)
        {
            Debug.LogError("Crocau: o prefab criado precisa possuir um CRManager configurado como Enemy.", prefab);
            DespawnInvalidInstance(spawnedInstance);
            return false;
        }

        EnemyBasicMovement movement = GetEnemyMovement(spawnedInstance);
        if (movement != null && movement.isActiveAndEnabled)
            RegisterEnemy(movement);
        else
            RegisterIndependentlyDrivenEnemy(enemyCR);

        return true;
    }

    /// <summary>
    /// Sorteia pelo peso relativo. Os pesos não são percentuais e não precisam somar 100.
    /// A lista runtime também inclui especiais que estejam apenas em Special Enemy Prefabs.
    /// </summary>
    private GameObject GetRandomValidPrefab()
    {
        if (spawnPrefabs == null || spawnPrefabs.Length == 0)
            return null;

        float totalWeight = 0f;
        int candidateCount = 0;
        for (int i = 0; i < spawnPrefabs.Length; i++)
        {
            GameObject prefab = spawnPrefabs[i];
            if (!IsCachedValidEnemyPrefab(i)) continue;
            float weight = GetSpawnWeight(i);
            if (weight <= 0f) continue;
            if (avoidImmediateRepeat && spawnPrefabs.Length > 1 && prefab == lastSpawnedPrefab) continue;
            totalWeight += weight;
            candidateCount++;
        }

        // O mesmo filtro precisa valer no cálculo do total e na seleção final.
        // Se nenhum outro tipo existir, libera o último para não travar o spawn.
        bool excludedLastPrefab = avoidImmediateRepeat && spawnPrefabs.Length > 1 && candidateCount > 0;
        if (candidateCount == 0)
        {
            excludedLastPrefab = false;
            for (int i = 0; i < spawnPrefabs.Length; i++)
            {
                if (!IsCachedValidEnemyPrefab(i)) continue;
                float weight = GetSpawnWeight(i);
                if (weight <= 0f) continue;
                totalWeight += weight;
                candidateCount++;
            }
        }

        if (totalWeight <= 0f || candidateCount == 0)
        {
            if (!warnedAboutSpawnPercentages)
            {
                Debug.LogError("Crocau: não há inimigos válidos com peso maior que zero. Confira Enemy Prefabs, Special Enemy Prefabs, CRManager = Enemy e os pesos no Inspector.", this);
                warnedAboutSpawnPercentages = true;
            }
            return null;
        }

        float roll = Random.value * totalWeight;
        GameObject lastValidPrefab = null;
        for (int i = 0; i < spawnPrefabs.Length; i++)
        {
            GameObject prefab = spawnPrefabs[i];
            if (!IsCachedValidEnemyPrefab(i)) continue;
            float weight = GetSpawnWeight(i);
            if (weight <= 0f) continue;
            if (excludedLastPrefab && prefab == lastSpawnedPrefab) continue;

            lastValidPrefab = prefab;
            if (roll < weight)
            {
                lastSpawnedPrefab = prefab;
                return prefab;
            }
            roll -= weight;
        }

        lastSpawnedPrefab = lastValidPrefab;
        return lastValidPrefab;
    }

    private bool IsCachedValidEnemyPrefab(int index)
    {
        if (spawnPrefabs == null || index < 0 || index >= spawnPrefabs.Length) return false;
        return spawnPrefabValidCache != null && index < spawnPrefabValidCache.Length
            ? spawnPrefabValidCache[index]
            : IsValidEnemyPrefab(spawnPrefabs[index]);
    }

    private void BuildSpawnTable()
    {
        List<GameObject> prefabs = new List<GameObject>(
            (enemyPrefabs != null ? enemyPrefabs.Length : 0) +
            (specialEnemyPrefabs != null ? specialEnemyPrefabs.Length : 0));
        List<float> weights = new List<float>(prefabs.Capacity);
        List<bool> specialFlags = new List<bool>(prefabs.Capacity);

        if (enemyPrefabs != null)
        {
            for (int i = 0; i < enemyPrefabs.Length; i++)
            {
                GameObject prefab = enemyPrefabs[i];
                float weight = enemySpawnPercentages != null && i < enemySpawnPercentages.Length
                    ? Mathf.Max(0f, enemySpawnPercentages[i]) : 1f;
                int existing = IndexOfPrefab(prefabs, prefab);
                if (existing >= 0)
                    weights[existing] += weight;
                else
                {
                    prefabs.Add(prefab);
                    weights.Add(weight);
                    specialFlags.Add(false);
                }
            }
        }

        if (specialEnemyPrefabs != null)
        {
            for (int i = 0; i < specialEnemyPrefabs.Length; i++)
            {
                GameObject prefab = specialEnemyPrefabs[i];
                if (prefab == null) continue;
                int existing = IndexOfPrefab(prefabs, prefab);
                if (existing >= 0)
                {
                    specialFlags[existing] = true;
                    // Se já consta na lista normal, preserva o peso escolhido pelo usuário.
                }
                else
                {
                    prefabs.Add(prefab);
                    weights.Add(specialBaseSpawnWeight);
                    specialFlags.Add(true);
                }
            }
        }

        spawnPrefabs = prefabs.ToArray();
        spawnBaseWeights = weights.ToArray();
        spawnPrefabSpecialCache = specialFlags.ToArray();
        spawnPrefabValidCache = new bool[spawnPrefabs.Length];
    }

    private static bool ContainsPrefab(GameObject[] prefabs, GameObject candidate)
    {
        if (prefabs == null || candidate == null) return false;
        for (int i = 0; i < prefabs.Length; i++)
            if (prefabs[i] == candidate) return true;
        return false;
    }

    private static int IndexOfPrefab(List<GameObject> prefabs, GameObject candidate)
    {
        if (candidate == null) return -1;
        for (int i = 0; i < prefabs.Count; i++)
            if (prefabs[i] == candidate) return i;
        return -1;
    }

    private void ValidateEnemyConfiguration()
    {
        if (spawnPrefabs == null || spawnPrefabs.Length == 0)
        {
            Debug.LogError("EnemySpawnSystem: nenhum prefab foi atribuído em Enemy Prefabs ou Special Enemy Prefabs.", this);
            return;
        }

        int validCount = 0;
        int invalidCount = 0;
        for (int i = 0; i < spawnPrefabs.Length; i++)
        {
            GameObject prefab = spawnPrefabs[i];
            if (prefab == null)
            {
                Debug.LogWarning("EnemySpawnSystem: existe uma entrada vazia nas listas de inimigos.", this);
                invalidCount++;
                continue;
            }

            CRManager cr = GetEnemyCR(prefab);
            if (cr == null)
            {
                Debug.LogWarning("EnemySpawnSystem: o prefab '" + prefab.name + "' foi ignorado porque não tem CRManager no objeto raiz ou em um filho.", prefab);
                invalidCount++;
                continue;
            }
            if (cr.Type != CRManager.EntityType.Enemy)
            {
                Debug.LogWarning("EnemySpawnSystem: o prefab '" + prefab.name + "' foi ignorado porque seu CRManager não está configurado como Enemy.", prefab);
                invalidCount++;
                continue;
            }

            spawnPrefabValidCache[i] = true;
            float weight = GetSpawnWeight(i);
            if (weight <= 0f)
            {
                Debug.Log("EnemySpawnSystem: prefab válido '" + prefab.name + "' está desativado no sorteio (peso 0).", prefab);
                continue;
            }

            validCount++;
        }

        if (validCount == 0)
            Debug.LogError("EnemySpawnSystem: nenhum inimigo está elegível para spawn. Verifique os avisos anteriores e os pesos no Inspector.", this);
        else if (validCount == 1)
            Debug.LogWarning("EnemySpawnSystem: apenas um tipo de inimigo está elegível. Confira as referências e os CRManager dos demais prefabs para variar a horda.", this);
        else if (showDebugInfo)
            Debug.Log("EnemySpawnSystem: " + validCount + " tipo(s) de inimigo elegível(is) para spawn" + (invalidCount > 0 ? "; " + invalidCount + " inválido(s)." : "."), this);
    }

    private bool IsValidEnemyPrefab(GameObject prefab)
    {
        if (prefab == null)
            return false;

        CRManager cr = GetEnemyCR(prefab);
        return cr != null && cr.Type == CRManager.EntityType.Enemy;
    }

    private float GetSpawnWeight(int index)
    {
        if (spawnBaseWeights == null || index < 0 || index >= spawnBaseWeights.Length)
            return 0f;

        float weight = Mathf.Max(0f, spawnBaseWeights[index]);
        if (spawnPrefabSpecialCache != null && index < spawnPrefabSpecialCache.Length && spawnPrefabSpecialCache[index])
            weight *= 1f + escalationLevel * specialWeightIncreasePer30Seconds;
        return weight;
    }

    private void RegisterIndependentlyDrivenEnemy(CRManager enemyCR)
    {
        RegisterIndependentEnemy(enemyCR);
    }

    /// <summary>Registro público para inimigos com IA própria, inclusive inimigos de onda.</summary>
    public void RegisterIndependentEnemy(CRManager enemyCR)
    {
        if (enemyCR == null || enemyCR.Type != CRManager.EntityType.Enemy || independentlyDrivenEnemies.Contains(enemyCR))
            return;
        EnemyBasicMovement movement = FindMovementForCR(enemyCR);
        if (movement != null && movement.isActiveAndEnabled) return;
        independentlyDrivenEnemies.Add(enemyCR);
    }

    /// <summary>Remove imediatamente inimigos de IA própria que retornam ao pool.</summary>
    public void UnregisterIndependentEnemy(CRManager enemyCR)
    {
        if (enemyCR == null) return;
        for (int i = independentlyDrivenEnemies.Count - 1; i >= 0; i--)
        {
            if (independentlyDrivenEnemies[i] == enemyCR)
            {
                independentlyDrivenEnemies.RemoveAt(i);
                break;
            }
        }
    }

    /// <summary>Força de separação local para reduzir empilhamento sem consultar a física em cada inimigo.</summary>
    public Vector2 CalculateSeparationVector(Transform requester, Vector2 position, float radius)
    {
        if (radius <= 0f) return Vector2.zero;
        float radiusSquared = radius * radius;
        Vector2 force = Vector2.zero;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyBasicMovement other = enemies[i];
            if (other == null || other.transform == requester || !other.isActiveAndEnabled) continue;
            AccumulateSeparation(ref force, position, other.transform.position, radius, radiusSquared);
        }

        for (int i = 0; i < independentlyDrivenEnemies.Count; i++)
        {
            CRManager other = independentlyDrivenEnemies[i];
            if (other == null || other.transform == requester || other.IsDead || !other.gameObject.activeInHierarchy) continue;
            AccumulateSeparation(ref force, position, other.transform.position, radius, radiusSquared);
        }

        return Vector2.ClampMagnitude(force, 1.5f);
    }

    private static void AccumulateSeparation(ref Vector2 force, Vector2 position, Vector3 otherPosition, float radius, float radiusSquared)
    {
        Vector2 delta = position - (Vector2)otherPosition;
        float distanceSquared = delta.sqrMagnitude;
        if (distanceSquared <= 0.0001f || distanceSquared >= radiusSquared) return;
        float distance = Mathf.Sqrt(distanceSquared);
        force += (delta / distance) * (1f - distance / radius);
    }

    /// <summary>Um inimigo alertador chama os próximos para acelerar por alguns segundos.</summary>
    public void AlertNearbyEnemies(Vector2 center, float radius, float duration, float speedMultiplier)
    {
        float radiusSquared = radius * radius;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyBasicMovement enemy = enemies[i];
            if (enemy == null || !enemy.isActiveAndEnabled) continue;
            Vector2 delta = (Vector2)enemy.transform.position - center;
            if (delta.sqrMagnitude <= radiusSquared)
                enemy.ApplyHordeAlert(duration, speedMultiplier);
        }
    }

    /// <summary>Multiplicador global temporário de velocidade usado pelos eventos caóticos.</summary>
    public void SetEnemySpeedMultiplier(float multiplier)
    {
        enemySpeedMultiplier = Mathf.Clamp(multiplier, 0.2f, 4f);
    }

    /// <summary>Spawn forçado de um prefab específico, sempre pelo ObjectPoolManager.</summary>
    public GameObject ForceSpawnEnemy(GameObject prefab, Vector3 position, float healthMultiplier = 1f, bool bypassAliveCap = false)
    {
        // Ondas de eventos podem ultrapassar temporariamente o limite para garantir o espetáculo.
        if (prefab == null || (!bypassAliveCap && AliveEnemyCount >= currentMaxAliveEnemies)) return null;
        if (!IsValidEnemyPrefab(prefab)) return null;
        if (pool == null) pool = ObjectPoolManager.Instance;
        if (pool == null) return null;

        GameObject spawned = pool.Spawn(prefab, position, Quaternion.identity);
        if (spawned == null) return null;
        CRManager cr = GetEnemyCR(spawned);
        if (cr == null || cr.Type != CRManager.EntityType.Enemy)
        {
            pool.Despawn(spawned);
            return null;
        }
        if (healthMultiplier < 0.999f)
            cr.SetCR(cr.CurrentCR * Mathf.Clamp(healthMultiplier, 0.1f, 2f));

        EnemyBasicMovement movement = GetEnemyMovement(spawned);
        if (movement != null && movement.isActiveAndEnabled) RegisterEnemy(movement);
        else RegisterIndependentEnemy(cr);
        return spawned;
    }

    /// <summary>Multiplicador de cadência solicitado por eventos temporários.</summary>
    public void SetSpawnRateMultiplier(float multiplier)
    {
        spawnRateMultiplier = Mathf.Clamp(multiplier, 0.1f, 8f);
    }

    private void CleanupInactiveIndependentlyDrivenEnemies()
    {
        if (Time.time < nextInactiveCleanupTime)
            return;

        nextInactiveCleanupTime = Time.time + inactiveEnemyCleanupInterval;

        for (int i = independentlyDrivenEnemies.Count - 1; i >= 0; i--)
        {
            CRManager cr = independentlyDrivenEnemies[i];
            if (cr == null || !cr.gameObject.activeInHierarchy || cr.IsDead)
                independentlyDrivenEnemies.RemoveAt(i);
        }
    }

    private static CRManager GetEnemyCR(GameObject target)
    {
        if (target == null)
            return null;

        CRManager cr = target.GetComponent<CRManager>();
        if (cr == null)
            cr = target.GetComponentInChildren<CRManager>(true);
        return cr;
    }

    private static EnemyBasicMovement GetEnemyMovement(GameObject target)
    {
        if (target == null)
            return null;

        EnemyBasicMovement movement = target.GetComponent<EnemyBasicMovement>();
        if (movement == null)
            movement = target.GetComponentInChildren<EnemyBasicMovement>(true);
        return movement;
    }

    private static EnemyBasicMovement FindMovementForCR(CRManager cr)
    {
        if (cr == null)
            return null;

        EnemyBasicMovement movement = cr.GetComponent<EnemyBasicMovement>();
        if (movement == null)
            movement = cr.GetComponentInParent<EnemyBasicMovement>();
        if (movement == null)
            movement = cr.GetComponentInChildren<EnemyBasicMovement>(true);
        return movement;
    }

    private void DespawnInvalidInstance(GameObject spawnedInstance)
    {
        if (spawnedInstance == null)
            return;

        if (pool != null)
            pool.Despawn(spawnedInstance);
    }

    private Vector3 GetRandomSpawnPosition()
    {
        if (spawnAreaObject == null)
            return new Vector3(transform.position.x, transform.position.y, spawnZ);

        Transform area = spawnAreaObject.transform;
        Vector3 center = area.position;
        Vector3 half = new Vector3(Mathf.Abs(area.lossyScale.x) * 0.5f, Mathf.Abs(area.lossyScale.y) * 0.5f, 0f);

        return new Vector3(
            Random.Range(center.x - half.x, center.x + half.x),
            Random.Range(center.y - half.y, center.y + half.y),
            spawnZ);
    }

    private void FindPlayer()
    {
        if (playerTarget != null && playerTarget.gameObject.activeInHierarchy)
        {
            playerCR = playerTarget.GetComponent<CRManager>();
            if (playerCR == null) playerCR = playerTarget.GetComponentInParent<CRManager>();
            if (playerCR == null) playerCR = playerTarget.GetComponentInChildren<CRManager>(true);
            return;
        }

        // O singleton é um fallback barato quando a Tag Player não foi configurada.
        CRManager activePlayer = CRManager.PlayerInstance;
        if (activePlayer != null && activePlayer.isActiveAndEnabled && !activePlayer.IsDead)
        {
            playerCR = activePlayer;
            playerTarget = activePlayer.transform;
            return;
        }

        GameObject player = null;
        if (!string.IsNullOrEmpty(playerTag) && !warnedAboutInvalidPlayerTag)
        {
            try
            {
                player = GameObject.FindGameObjectWithTag(playerTag);
            }
            catch (UnityException)
            {
                warnedAboutInvalidPlayerTag = true;
                Debug.LogWarning("EnemySpawnSystem: a Tag de jogador '" + playerTag + "' não existe. Atribua Player Target no Inspector ou crie a Tag. O sistema continuará tentando localizar CRManager.PlayerInstance.", this);
            }
        }

        if (player == null)
        {
            playerTarget = null;
            playerCR = null;
            return;
        }

        playerTarget = player.transform;
        playerCR = player.GetComponent<CRManager>();
        if (playerCR == null) playerCR = player.GetComponentInParent<CRManager>();
        if (playerCR == null) playerCR = player.GetComponentInChildren<CRManager>(true);
    }

    private void IgnorePlayerEnemyCollisions()
    {
        if (!ignorePlayerVsEnemyCollisions || spawnPrefabs == null)
            return;

        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer < 0 && playerTarget != null)
            playerLayer = playerTarget.gameObject.layer;
        if (playerLayer < 0)
        {
            Debug.LogWarning("EnemySpawnSystem: configure a layer Player para evitar que inimigos bloqueiem o movimento do jogador.", this);
            return;
        }

        for (int i = 0; i < spawnPrefabs.Length; i++)
        {
            GameObject prefab = spawnPrefabs[i];
            if (prefab == null) continue;

            Collider2D[] colliders = prefab.GetComponentsInChildren<Collider2D>(true);
            for (int c = 0; c < colliders.Length; c++)
            {
                Collider2D col = colliders[c];
                if (col == null) continue;
                int enemyLayerForCollider = col.gameObject.layer;
                if (enemyLayerForCollider != playerLayer)
                    Physics2D.IgnoreLayerCollision(playerLayer, enemyLayerForCollider, true);
            }
        }
    }

    private void OnGUI()
    {
        if (!showDebugInfo)
            return;

        GUI.Label(
            new Rect(12f, 12f, 360f, 24f),
            $"Crocau | Cacaus: {AliveEnemyCount}/{maxAliveEnemies} | Fila: {pendingSpawns} | IA central: {enemies.Count}");
    }

    private void OnDisable()
    {
        spawnRateMultiplier = 1f;
        enemySpeedMultiplier = 1f;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void OnValidate()
    {
        maxAliveEnemies = Mathf.Max(1, maxAliveEnemies);
        absoluteEnemyCap = Mathf.Max(maxAliveEnemies, absoluteEnemyCap);
        maxAliveIncreasePer30Seconds = Mathf.Max(0, maxAliveIncreasePer30Seconds);
        specialBaseSpawnWeight = Mathf.Max(0f, specialBaseSpawnWeight);
        specialWeightIncreasePer30Seconds = Mathf.Max(0f, specialWeightIncreasePer30Seconds);
        maxPendingSpawns = Mathf.Max(0, maxPendingSpawns);
        maxSpawnsPerFrame = Mathf.Max(1, maxSpawnsPerFrame);
        spawnInterval = Mathf.Max(0.01f, spawnInterval);
        minimumSpawnsOnDeath = Mathf.Clamp(minimumSpawnsOnDeath, 0, 20);
        maximumSpawnsOnDeath = Mathf.Clamp(maximumSpawnsOnDeath, minimumSpawnsOnDeath, 20);
        aiUpdatesPerFixedUpdate = Mathf.Max(1, aiUpdatesPerFixedUpdate);
        playerSearchInterval = Mathf.Max(0.1f, playerSearchInterval);
        inactiveEnemyCleanupInterval = Mathf.Max(0.1f, inactiveEnemyCleanupInterval);
        prewarmPerEnemyPrefab = Mathf.Clamp(prewarmPerEnemyPrefab, 0, 160);
        prewarmPerSpecialPrefab = Mathf.Clamp(prewarmPerSpecialPrefab, 0, 160);

        // Mantém o array de percentuais alinhado ao array de prefabs sem apagar
        // valores que o usuário já configurou no Inspector.
        int prefabCount = enemyPrefabs != null ? enemyPrefabs.Length : 0;
        if (enemySpawnPercentages == null)
        {
            enemySpawnPercentages = new float[prefabCount];
            for (int i = 0; i < prefabCount; i++)
                enemySpawnPercentages[i] = 1f;
        }
        else if (enemySpawnPercentages.Length != prefabCount)
        {
            int oldLength = enemySpawnPercentages.Length;
            System.Array.Resize(ref enemySpawnPercentages, prefabCount);
            for (int i = oldLength; i < prefabCount; i++)
                enemySpawnPercentages[i] = 1f;
        }

        for (int i = 0; i < enemySpawnPercentages.Length; i++)
            enemySpawnPercentages[i] = Mathf.Clamp(enemySpawnPercentages[i], 0f, 10000f);
    }
}
