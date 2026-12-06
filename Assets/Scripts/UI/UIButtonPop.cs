using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Small scale "pop" on a menu button when it's hovered or selected (mouse, keyboard or gamepad)
// and a squash when pressed. Uses unscaled time, so it works while the game is paused.
public class UIButtonPop : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
    ISelectHandler, IDeselectHandler
{
    public float hoverScale = 1.06f;
    public float pressedScale = 0.96f;
    public float speed = 14f;

    private Selectable selectable;
    private bool hovered, selected, pressed;
    private Vector3 baseScale = Vector3.one;

    void Awake()
    {
        selectable = GetComponent<Selectable>();
        baseScale = transform.localScale;
    }

    void OnDisable()
    {
        hovered = selected = pressed = false;
        transform.localScale = baseScale;
    }

    void Update()
    {
        bool interactable = selectable == null || selectable.IsInteractable();
        float target = !interactable ? 1f : pressed ? pressedScale : (hovered || selected) ? hoverScale : 1f;
        float t = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
        transform.localScale = Vector3.Lerp(transform.localScale, baseScale * target, t);
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) { hovered = false; pressed = false; }
    public void OnPointerDown(PointerEventData eventData) => pressed = true;
    public void OnPointerUp(PointerEventData eventData) => pressed = false;
    public void OnSelect(BaseEventData eventData) => selected = true;
    public void OnDeselect(BaseEventData eventData) => selected = false;
}
