using UnityEngine;

/// <summary>Screen shake compartilhado, sem corrotinas nem alocações por impacto.</summary>
[DisallowMultipleComponent]
public sealed class CrocauScreenShake : MonoBehaviour
{
    private Vector3 origin;
    private float remaining;
    private float duration;
    private float strength;

    /// <summary>Adiciona o componente durante Awake, antes do primeiro impacto.</summary>
    public static void Prepare(Transform target)
    {
        if (target == null) return;
        if (target.GetComponent<CrocauScreenShake>() == null)
            target.gameObject.AddComponent<CrocauScreenShake>();
    }

    public static void Shake(Transform target, float amount, float seconds)
    {
        if (target == null || amount <= 0f || seconds <= 0f) return;
        CrocauScreenShake shake = target.GetComponent<CrocauScreenShake>();
        if (shake == null)
        {
            // Fallback defensivo. Os scripts do jogo chamam Prepare em Awake.
            shake = target.gameObject.AddComponent<CrocauScreenShake>();
        }
        shake.Add(amount, seconds);
    }

    public void Add(float amount, float seconds)
    {
        if (remaining <= 0f) origin = transform.localPosition;
        strength = Mathf.Max(strength, amount);
        remaining = Mathf.Max(remaining, seconds);
        duration = Mathf.Max(duration, seconds);
    }

    private void LateUpdate()
    {
        if (remaining > 0f)
        {
            remaining -= Time.unscaledDeltaTime;
            float fade = duration > 0f ? Mathf.Clamp01(remaining / duration) : 0f;
            Vector2 offset = Random.insideUnitCircle * (strength * fade);
            transform.localPosition = origin + new Vector3(offset.x, offset.y, 0f);
        }
        else if (strength > 0f)
        {
            transform.localPosition = origin;
            strength = 0f;
            duration = 0f;
        }
    }

    private void OnDisable()
    {
        if (strength > 0f) transform.localPosition = origin;
        remaining = 0f;
        strength = 0f;
        duration = 0f;
    }
}
