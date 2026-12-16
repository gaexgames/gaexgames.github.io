using UnityEngine;

/// <summary>
/// Anima efeitos procedurais simples sem Animator, corrotina ou alocação por frame.
/// O tempo de vida/despawn continua sob responsabilidade do ObjectPoolManager.
/// </summary>
[DisallowMultipleComponent]
public sealed class CrocauEffectPulse : MonoBehaviour
{
    private SpriteRenderer cachedRenderer;
    private Vector3 fromScale;
    private Vector3 toScale;
    private Color baseColor;
    private float duration;
    private float elapsed;
    private bool animating;

    private void Awake()
    {
        cachedRenderer = GetComponentInChildren<SpriteRenderer>(true);
    }

    public void Play(Vector3 targetScale, Color tint, float lifetime, bool expanding)
    {
        if (cachedRenderer == null)
            cachedRenderer = GetComponentInChildren<SpriteRenderer>(true);

        if (cachedRenderer != null)
        {
            baseColor = tint;
            cachedRenderer.color = tint;
        }

        if (lifetime <= 0f)
        {
            animating = false;
            transform.localScale = targetScale;
            return;
        }

        duration = Mathf.Max(0.01f, lifetime);
        elapsed = 0f;
        if (expanding)
        {
            fromScale = targetScale * 0.18f;
            toScale = targetScale * 1.12f;
        }
        else
        {
            fromScale = targetScale * 0.9f;
            toScale = targetScale * 1.06f;
        }

        transform.localScale = fromScale;
        animating = true;
    }

    private void Update()
    {
        if (!animating) return;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        float eased = t * t * (3f - 2f * t);
        transform.localScale = Vector3.LerpUnclamped(fromScale, toScale, eased);

        if (cachedRenderer != null)
        {
            Color color = baseColor;
            color.a *= 1f - t;
            cachedRenderer.color = color;
        }

        if (t >= 1f) animating = false;
    }

    private void OnDisable()
    {
        animating = false;
    }
}
