using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Contadores flutuantes de dano e cura do Crocau.
/// Cria um pequeno pool em tempo de inicialização e reutiliza os textos durante a partida.
/// Pode ser colocado manualmente na cena para editar as cores; se não existir, é criado sob demanda.
/// </summary>
[DisallowMultipleComponent]
public sealed class CrocauDamageNumberManager : MonoBehaviour
{
    [Header("POOL E ANIMAÇÃO")]
    [SerializeField, Min(4)] private int prewarmCount = 24;
    [SerializeField, Min(4)] private int maximumActiveNumbers = 64;
    [SerializeField, Min(0.1f)] private float lifetime = 0.78f;
    [SerializeField, Min(0f)] private float riseDistance = 1.15f;
    [SerializeField, Min(0f)] private float horizontalJitter = 0.32f;

    [Header("APARÊNCIA")]
    [SerializeField] private TMP_FontAsset fontAsset;
    [SerializeField, Min(0.1f)] private float normalFontSize = 3.2f;
    [SerializeField, Min(0.1f)] private float criticalFontSize = 4.4f;
    [SerializeField] private Color enemyDamageColor = new Color(1f, 0.93f, 0.72f, 1f);
    [SerializeField] private Color playerDamageColor = new Color(1f, 0.28f, 0.24f, 1f);
    [SerializeField] private Color criticalColor = new Color(1f, 0.78f, 0.12f, 1f);
    [SerializeField] private Color healingColor = new Color(0.28f, 1f, 0.48f, 1f);
    [SerializeField] private int sortingOrder = 120;

    private struct ActivePopup
    {
        public TextMeshPro text;
        public Vector3 origin;
        public float age;
        public float duration;
        public float rise;
        public Color baseColor;
    }

    private static CrocauDamageNumberManager instance;
    private readonly Stack<TextMeshPro> available = new Stack<TextMeshPro>(96);
    private readonly List<ActivePopup> active = new List<ActivePopup>(96);
    private TMP_FontAsset cachedFont;

    public static CrocauDamageNumberManager Instance => instance;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        cachedFont = fontAsset != null ? fontAsset : TMP_Settings.defaultFontAsset;
        if (cachedFont == null)
            Debug.LogWarning("CrocauDamageNumberManager: nenhum TMP Font Asset padrão foi encontrado. Atribua um fontAsset pelo Inspector.", this);
        Prewarm();
    }

    private void Prewarm()
    {
        int count = Mathf.Clamp(prewarmCount, 4, Mathf.Max(4, maximumActiveNumbers));
        for (int i = 0; i < count; i++)
        {
            TextMeshPro text = CreateTextObject();
            if (text == null) break;
            text.gameObject.SetActive(false);
            available.Push(text);
        }
    }

    private TextMeshPro CreateTextObject()
    {
        GameObject go = new GameObject("Crocau Damage Number", typeof(TextMeshPro));
        go.transform.SetParent(transform, false);
        TextMeshPro text = go.GetComponent<TextMeshPro>();
        if (text == null)
        {
            Destroy(go);
            return null;
        }

        if (cachedFont != null)
            text.font = cachedFont;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.richText = false;
        text.fontSize = normalFontSize;
        text.outlineWidth = 0.12f;
        text.outlineColor = new Color(0.12f, 0.055f, 0.025f, 0.9f);
        MeshRenderer meshRenderer = text.GetComponent<MeshRenderer>();
        if (meshRenderer != null)
            meshRenderer.sortingOrder = sortingOrder;
        return text;
    }

    /// <summary>Pré-aquece o pool antes do primeiro combate, evitando pico de criação no primeiro acerto.</summary>
    public static void EnsureInitialized()
    {
        EnsureInstance();
    }

    public static void ShowDamage(Vector3 position, float amount, bool critical, bool isPlayer)
    {
        EnsureInstance();
        if (instance != null)
            instance.Spawn(position, amount, critical, isPlayer, false);
    }

    public static void ShowHealing(Vector3 position, float amount)
    {
        EnsureInstance();
        if (instance != null)
            instance.Spawn(position, amount, false, false, true);
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;
        GameObject managerObject = new GameObject("Crocau Damage Number Manager");
        managerObject.AddComponent<CrocauDamageNumberManager>();
    }

    private void Spawn(Vector3 position, float amount, bool critical, bool isPlayer, bool healing)
    {
        if (amount <= 0f || active.Count >= maximumActiveNumbers)
            return;

        TextMeshPro text = available.Count > 0 ? available.Pop() : CreateTextObject();
        if (text == null) return;

        float shownAmount = Mathf.Max(1f, Mathf.Round(amount));
        string amountText = shownAmount.ToString("0");
        text.text = healing ? "+" + amountText : isPlayer ? "-" + amountText : critical ? "CRIT " + amountText : amountText;
        text.fontSize = critical ? criticalFontSize : normalFontSize;
        text.color = healing ? healingColor : critical ? criticalColor : isPlayer ? playerDamageColor : enemyDamageColor;

        Vector2 jitter = Random.insideUnitCircle * horizontalJitter;
        Vector3 origin = position + new Vector3(jitter.x, 0.32f + Mathf.Abs(jitter.y) * 0.25f, 0f);
        text.transform.position = origin;
        text.transform.localScale = Vector3.one * (critical ? 1.12f : 1f);
        text.gameObject.SetActive(true);

        active.Add(new ActivePopup
        {
            text = text,
            origin = origin,
            age = 0f,
            duration = Mathf.Max(0.1f, lifetime),
            rise = riseDistance * (critical ? 1.15f : 1f),
            baseColor = text.color
        });
    }

    private void Update()
    {
        float delta = Time.unscaledDeltaTime;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            ActivePopup popup = active[i];
            if (popup.text == null)
            {
                active.RemoveAt(i);
                continue;
            }

            popup.age += delta;
            float progress = Mathf.Clamp01(popup.age / popup.duration);
            popup.text.transform.position = popup.origin + Vector3.up * (popup.rise * (progress * (2f - progress)));
            float scalePulse = 1f + (1f - progress) * 0.12f;
            popup.text.transform.localScale = Vector3.one * scalePulse;
            Color color = popup.baseColor;
            color.a = 1f - Mathf.SmoothStep(0.55f, 1f, progress);
            popup.text.color = color;

            if (progress >= 1f)
            {
                popup.text.gameObject.SetActive(false);
                available.Push(popup.text);
                active.RemoveAt(i);
            }
            else
            {
                active[i] = popup;
            }
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void OnValidate()
    {
        prewarmCount = Mathf.Max(4, prewarmCount);
        maximumActiveNumbers = Mathf.Max(4, maximumActiveNumbers);
        lifetime = Mathf.Max(0.1f, lifetime);
        normalFontSize = Mathf.Max(0.1f, normalFontSize);
        criticalFontSize = Mathf.Max(0.1f, criticalFontSize);
    }
}
