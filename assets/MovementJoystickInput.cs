using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Anexe ao painel do joystick de movimento e configure PlayerController e Handle.
/// Funciona com touch Android e mouse no PC, sem polling de Input.touches.
/// </summary>
[DisallowMultipleComponent]
public sealed class MovementJoystickInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [SerializeField] private PlayerController playerController;
    [SerializeField] private RectTransform background;
    [SerializeField] private RectTransform handle;
    [SerializeField, Range(0.1f, 1f)] private float handleTravelPercent = 0.72f;
    [SerializeField, Range(0f, 0.5f)] private float deadzone = 0.12f;

    private int activePointerId = int.MinValue;
    private bool pointerActive;

    private void Awake()
    {
        if (background == null) background = transform as RectTransform;
        if (handle == null && background != null)
        {
            Transform child = background.Find("Handle");
            if (child != null) handle = child as RectTransform;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData == null || playerController == null || background == null) return;
        activePointerId = eventData.pointerId;
        pointerActive = true;
        UpdateInput(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!pointerActive || eventData == null || eventData.pointerId != activePointerId) return;
        UpdateInput(eventData);
    }

    private void UpdateInput(PointerEventData eventData)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            background, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            return;

        Vector2 offset = localPoint - background.rect.center;
        float radius = Mathf.Min(background.rect.width, background.rect.height) * 0.5f;
        if (radius <= 0.01f) return;

        Vector2 raw = Vector2.ClampMagnitude(offset / radius, 1f);
        float magnitude = raw.magnitude;
        Vector2 input = magnitude <= deadzone
            ? Vector2.zero
            : raw.normalized * Mathf.InverseLerp(deadzone, 1f, magnitude);

        if (handle != null)
            handle.anchoredPosition = raw * radius * handleTravelPercent;
        playerController.SetExternalJoystickInput(input);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData == null || eventData.pointerId != activePointerId) return;
        ResetInput();
    }

    private void OnDisable() => ResetInput();

    private void ResetInput()
    {
        pointerActive = false;
        activePointerId = int.MinValue;
        if (handle != null) handle.anchoredPosition = Vector2.zero;
        if (playerController != null) playerController.ClearExternalJoystickInput();
    }
}
