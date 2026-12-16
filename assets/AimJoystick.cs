using UnityEngine;
using UnityEngine.EventSystems;

public class AimJoystick : MonoBehaviour,
    IPointerDownHandler,
    IDragHandler,
    IPointerUpHandler
{
    [Header("REFERÊNCIAS")]
    [SerializeField] private RectTransform background;
    [SerializeField] private RectTransform handle;

    [Header("CONFIGURAÇÕES")]
    [SerializeField, Min(1f)] private float handleRange = 65f;

    public Vector2 Direction { get; private set; }

    private void Awake()
    {
        ResetJoystick();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        OnDrag(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (background == null || handle == null)
            return;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            background,
            eventData.position,
            eventData.pressEventCamera,
            out Vector2 localPoint))
        {
            Vector2 direction = Vector2.ClampMagnitude(
                localPoint / handleRange, 1f);

            Direction = direction;
            handle.anchoredPosition = direction * handleRange;
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        ResetJoystick();
    }

    private void OnDisable()
    {
        ResetJoystick();
    }

    private void ResetJoystick()
    {
        Direction = Vector2.zero;

        if (handle != null)
            handle.anchoredPosition = Vector2.zero;
    }
}
