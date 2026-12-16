using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fábrica híbrida de efeitos do Crocau. Prefabs customizados e templates procedurais
/// são sempre clonados/reutilizados pelo ObjectPoolManager. Texturas e sprites são cacheados.
/// </summary>
public static class CrocauEffectFactory
{
    public enum EffectKind { Explosion, Warning, Bomb, HeatAura, Caramel, Shockwave, Critical, Fever, BulletTrail }

    private static readonly Dictionary<int, Sprite> sprites = new Dictionary<int, Sprite>(8);
    private static readonly Dictionary<int, GameObject> templates = new Dictionary<int, GameObject>(8);
    private static bool warnedMissingPool;
    private static Material cachedLineMaterial;

    /// <summary>Cria e pré-aquece todos os templates padrão durante a inicialização da cena.</summary>
    public static void PrewarmDefaults()
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return;
        for (int i = 0; i <= (int)EffectKind.BulletTrail; i++)
            GetTemplate((EffectKind)i, pool);
    }

    public static GameObject Spawn(GameObject prefab, EffectKind kind, Vector3 position, Vector3 scale,
        Color color, float lifetime, Transform parent = null)
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null)
        {
            if (!warnedMissingPool)
            {
                warnedMissingPool = true;
                Debug.LogError("Crocau: efeitos procedurais/customizados exigem um ObjectPoolManager ativo na cena.");
            }
            return null;
        }

        GameObject source = prefab != null ? prefab : GetTemplate(kind, pool);
        if (source == null) return null;

        GameObject instance = pool.Spawn(source, position, Quaternion.identity, parent);
        if (instance == null) return null;
        instance.transform.localScale = scale;

        SpriteRenderer renderer = instance.GetComponentInChildren<SpriteRenderer>(true);
        if (renderer != null) renderer.color = color;

        CrocauEffectPulse pulse = instance.GetComponent<CrocauEffectPulse>();
        if (pulse != null)
        {
            bool expanding = kind == EffectKind.Explosion || kind == EffectKind.Shockwave || kind == EffectKind.Critical;
            pulse.Play(scale, color, lifetime, expanding);
        }

        ParticleSystem particles = instance.GetComponentInChildren<ParticleSystem>(true);
        if (particles != null)
        {
            particles.Clear(true);
            particles.Play(true);
        }

        if (lifetime > 0f) pool.ReturnAfter(instance, lifetime);
        return instance;
    }

    /// <summary>Cria um rastro procedural com LineRenderer a partir do pool global.</summary>
    public static GameObject SpawnLineTrail(Vector2 start, Vector2 end, float startWidth, float endWidth,
        Color color, float lifetime)
    {
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool == null) return null;

        GameObject template = GetTemplate(EffectKind.BulletTrail, pool);
        GameObject instance = pool.Spawn(template, start, Quaternion.identity);
        if (instance == null) return null;

        LineRenderer line = instance.GetComponent<LineRenderer>();
        if (line == null)
        {
            pool.Despawn(instance);
            return null;
        }

        line.useWorldSpace = true;
        line.positionCount = 2;
        line.startWidth = startWidth;
        line.endWidth = endWidth;
        line.startColor = color;
        Color endColor = color;
        endColor.a = 0f;
        line.endColor = endColor;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        if (lifetime > 0f) pool.ReturnAfter(instance, lifetime);
        return instance;
    }

    public static void Return(GameObject instance)
    {
        if (instance == null) return;
        ObjectPoolManager pool = ObjectPoolManager.Instance;
        if (pool != null) pool.Despawn(instance);
    }

    private static GameObject GetTemplate(EffectKind kind, ObjectPoolManager pool)
    {
        int key = (int)kind;
        if (templates.TryGetValue(key, out GameObject existing) && existing != null)
            return existing;

        GameObject template = new GameObject("__Crocau_Procedural_" + kind);
        template.hideFlags = HideFlags.DontSave;
        template.transform.SetParent(pool.transform, false);
        template.SetActive(false);

        if (kind == EffectKind.BulletTrail)
        {
            LineRenderer line = template.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = 0.055f;
            line.endWidth = 0.014f;
            line.startColor = new Color(1f, 0.78f, 0.32f, 1f);
            line.endColor = new Color(1f, 0.78f, 0.32f, 0f);
            line.numCapVertices = 2;
            line.sortingOrder = 40;
            if (cachedLineMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader != null) cachedLineMaterial = new Material(shader) { name = "Crocau Procedural Line Material" };
            }
            if (cachedLineMaterial != null) line.sharedMaterial = cachedLineMaterial;
        }
        else
        {
            SpriteRenderer renderer = template.AddComponent<SpriteRenderer>();
            template.AddComponent<CrocauEffectPulse>();
            renderer.sprite = GetSprite(kind);
            renderer.color = Color.white;
            renderer.sortingOrder = kind == EffectKind.Warning ? -2 : 60;
        }

        templates[key] = template;
        int count = kind == EffectKind.BulletTrail ? 128 :
            (kind == EffectKind.Bomb ? 12 : (kind == EffectKind.Caramel || kind == EffectKind.Fever ? 4 : 6));
        pool.Prewarm(template, count);
        return template;
    }

    private static Sprite GetSprite(EffectKind kind)
    {
        int key = (int)kind;
        if (sprites.TryGetValue(key, out Sprite cached) && cached != null)
            return cached;

        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        texture.name = "Crocau Procedural " + kind;
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        float center = (size - 1) * 0.5f;
        float radius = center - 2f;
        float inner = kind == EffectKind.Warning || kind == EffectKind.HeatAura || kind == EffectKind.Caramel ? radius * 0.78f : 0f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(radius - distance + 1.5f);
                if (inner > 0f) alpha *= Mathf.Clamp01(distance - inner + 1.5f);
                if (kind == EffectKind.Critical || kind == EffectKind.Explosion || kind == EffectKind.Shockwave)
                {
                    float spikes = 0.82f + 0.18f * Mathf.Abs(Mathf.Sin(Mathf.Atan2(dy, dx) * 6f));
                    alpha *= spikes;
                }
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        sprite.name = "Crocau Procedural " + kind;
        sprites[key] = sprite;
        return sprite;
    }
}
