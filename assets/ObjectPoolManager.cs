using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pool com pré-aquecimento e limites reais. Não cria objetos ilimitadamente durante a partida.
/// </summary>
[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public sealed class ObjectPoolManager : MonoBehaviour
{
    [Serializable]
    private sealed class PoolEntry
    {
        public GameObject prefab;
        [Min(0)] public int prewarmCount = 16;
        [Min(1)] public int maxInstances = 64;
    }

    private sealed class Pool
    {
        public GameObject prefab;
        public int maxInstances;
        public int totalInstances;
        public readonly Stack<GameObject> inactive = new Stack<GameObject>();
    }

    private struct DelayedReturn
    {
        public GameObject instance;
        public int token;
        public float returnAt;
    }

    [Header("LIMITES GLOBAIS")]
    [Min(1)] [SerializeField] private int maxTotalInstances = 768;
    [Min(1)] [SerializeField] private int defaultMaxInstancesPerPrefab = 192;
    [Tooltip("Desligado: Spawn só reutiliza instâncias pré-aquecidas e nunca faz Instantiate durante o jogo. Ligue apenas para testar/configurar pools.")]
    [SerializeField] private bool allowRuntimePoolExpansion = false;
    [SerializeField] private bool persistBetweenScenes;

    [Header("PRÉ-AQUECIMENTO")]
    [SerializeField] private PoolEntry[] poolsToPrewarm;

    private static ObjectPoolManager instance;

    private readonly Dictionary<GameObject, Pool> pools = new Dictionary<GameObject, Pool>(64);
    private readonly Dictionary<GameObject, GameObject> instanceToPrefab = new Dictionary<GameObject, GameObject>(1024);
    private readonly Dictionary<GameObject, int> spawnTokens = new Dictionary<GameObject, int>(1024);
    private readonly HashSet<GameObject> activeInstances = new HashSet<GameObject>(1024);
    private readonly List<DelayedReturn> delayedReturns = new List<DelayedReturn>(4096);

    private Transform poolRoot;
    private int totalInstances;
    private int rejectedSpawns;

    public static ObjectPoolManager Instance
    {
        get { return instance; }
    }

    public int ActiveCount => activeInstances.Count;
    public int TotalCount => totalInstances;
    public int RejectedSpawnCount => rejectedSpawns;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogError("Crocau: existe mais de um ObjectPoolManager na cena. Deixe apenas um.", this);
            Destroy(gameObject);
            return;
        }

        instance = this;
        if (persistBetweenScenes) DontDestroyOnLoad(gameObject);

        GameObject root = new GameObject("__Crocau_ObjectPools");
        root.transform.SetParent(transform, false);
        root.SetActive(false); // Itens pré-aquecidos não executam OnEnable até serem usados.
        poolRoot = root.transform;

        if (poolsToPrewarm != null)
        {
            for (int i = 0; i < poolsToPrewarm.Length; i++)
            {
                PoolEntry entry = poolsToPrewarm[i];
                if (entry == null || entry.prefab == null) continue;
                Prewarm(entry.prefab, entry.prewarmCount, entry.maxInstances);
            }
        }

        // Gera/cacheia e pré-aquece os efeitos procedurais antes da primeira horda.
        CrocauEffectFactory.PrewarmDefaults();
    }

    public void Prewarm(GameObject prefab, int amount)
    {
        Prewarm(prefab, amount, defaultMaxInstancesPerPrefab);
    }

    private void Prewarm(GameObject prefab, int amount, int maxForPrefab)
    {
        if (prefab == null || amount <= 0) return;
        Pool pool = GetOrCreatePool(prefab, maxForPrefab);
        int allowed = Mathf.Min(amount, pool.maxInstances - pool.totalInstances);
        allowed = Mathf.Min(allowed, maxTotalInstances - totalInstances);

        for (int i = 0; i < allowed; i++)
        {
            GameObject created = CreateInstance(pool);
            if (created == null) break;
            pool.inactive.Push(created);
        }
    }

    public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
    {
        if (prefab == null) return null;

        if (!pools.TryGetValue(prefab, out Pool pool))
        {
            if (!allowRuntimePoolExpansion)
            {
                rejectedSpawns++;
                return null;
            }
            pool = GetOrCreatePool(prefab, defaultMaxInstancesPerPrefab);
        }

        GameObject instance = null;
        while (pool.inactive.Count > 0 && instance == null)
            instance = pool.inactive.Pop();

        if (instance == null)
        {
            if (!allowRuntimePoolExpansion || pool.totalInstances >= pool.maxInstances || totalInstances >= maxTotalInstances)
            {
                rejectedSpawns++;
                return null;
            }
            instance = CreateInstance(pool);
        }

        if (instance == null) return null;

        instance.transform.SetParent(parent, false);
        instance.transform.SetPositionAndRotation(position, rotation);

        int token = 0;
        spawnTokens.TryGetValue(instance, out token);
        spawnTokens[instance] = token + 1;
        activeInstances.Add(instance);
        instance.SetActive(true);
        return instance;
    }

    public bool Despawn(GameObject instance)
    {
        if (instance == null || !instanceToPrefab.TryGetValue(instance, out GameObject prefab))
            return false;
        if (!activeInstances.Remove(instance))
            return false;

        int token = 0;
        spawnTokens.TryGetValue(instance, out token);
        spawnTokens[instance] = token + 1;

        instance.SetActive(false);
        instance.transform.SetParent(poolRoot, false);

        if (!pools.TryGetValue(prefab, out Pool pool))
            return false;
        pool.inactive.Push(instance);
        return true;
    }

    public bool ReturnAfter(GameObject instance, float seconds)
    {
        if (instance == null || !activeInstances.Contains(instance))
            return false;
        if (seconds <= 0f)
            return Despawn(instance);

        // Não permite que a lista aumente de capacidade durante combate.
        // Se o limite for atingido, devolve imediatamente o item ao pool.
        if (delayedReturns.Count >= delayedReturns.Capacity)
            return Despawn(instance);

        int token = 0;
        spawnTokens.TryGetValue(instance, out token);
        delayedReturns.Add(new DelayedReturn
        {
            instance = instance,
            token = token,
            returnAt = Time.time + seconds
        });
        return true;
    }

    private void Update()
    {
        for (int i = delayedReturns.Count - 1; i >= 0; i--)
        {
            DelayedReturn item = delayedReturns[i];
            if (Time.time < item.returnAt) continue;
            delayedReturns.RemoveAt(i);

            if (item.instance == null || !activeInstances.Contains(item.instance))
                continue;

            int currentToken = 0;
            spawnTokens.TryGetValue(item.instance, out currentToken);
            if (currentToken == item.token)
                Despawn(item.instance);
        }
    }

    private Pool GetOrCreatePool(GameObject prefab, int maxForPrefab)
    {
        if (!pools.TryGetValue(prefab, out Pool pool))
        {
            pool = new Pool
            {
                prefab = prefab,
                maxInstances = Mathf.Max(1, maxForPrefab)
            };
            pools.Add(prefab, pool);
        }
        return pool;
    }

    private GameObject CreateInstance(Pool pool)
    {
        if (pool == null || pool.totalInstances >= pool.maxInstances || totalInstances >= maxTotalInstances)
            return null;

        // Instancia sob o manager ativo para executar Awake durante o pré-aquecimento.
        GameObject created = Instantiate(pool.prefab, transform);
        created.name = pool.prefab.name + " (Pooled)";
        created.SetActive(false);
        created.transform.SetParent(poolRoot, false);

        pool.totalInstances++;
        totalInstances++;
        instanceToPrefab[created] = pool.prefab;
        spawnTokens[created] = 0;
        return created;
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    private void OnValidate()
    {
        maxTotalInstances = Mathf.Max(1, maxTotalInstances);
        defaultMaxInstancesPerPrefab = Mathf.Max(1, defaultMaxInstancesPerPrefab);
    }
}
