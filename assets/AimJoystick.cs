using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Joystick de mira com captura de ponteiro; aceita toque e mouse.
/// </summary>
[DisallowMultipleComponent]
public sealed class AimJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [Header("REFERÊNCIAS")]
    [SerializeField] private RectTransform background;
    [SerializeField] private RectTransform handle;

    [Header("CONFIGURAÇÕES")]
    [SerializeField, Min(1f)] private float handleRange = 65f;

    public Vector2 Direction { get; private set; }

    private int activePointerId = int.MinValue;
    private bool pointerActive;

    private void Awake()
    {
        if (background == null)
            background = transform as RectTransform;
        if (handle == null && background != null)
        {
            Transform child = background.Find("Handle");
            if (child != null) handle = child as RectTransform;
        }
        ResetJoystick();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData == null || background == null || handle == null)
            return;
        activePointerId = eventData.pointerId;
        pointerActive = true;
        UpdateDirection(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!pointerActive || eventData == null || eventData.pointerId != activePointerId)
            return;
        UpdateDirection(eventData);
    }

    private void UpdateDirection(PointerEventData eventData)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            background, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            return;

        Vector2 offset = localPoint - background.rect.center;
        float travel = Mathf.Min(handleRange, Mathf.Min(background.rect.width, background.rect.height) * 0.5f);
        if (travel <= 0.01f)
        {
            ResetJoystick();
            return;
        }

        Direction = Vector2.ClampMagnitude(offset / travel, 1f);
        handle.anchoredPosition = Direction * travel;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData == null || eventData.pointerId != activePointerId)
            return;
        ResetJoystick();
    }

    private void OnDisable()
    {
        ResetJoystick();
    }

    private void ResetJoystick()
    {
        Direction = Vector2.zero;
        pointerActive = false;
        activePointerId = int.MinValue;
        if (handle != null)
            handle.anchoredPosition = Vector2.zero;
    }
}
