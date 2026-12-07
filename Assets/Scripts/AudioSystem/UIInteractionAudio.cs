using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class UIInteractionAudio : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IEndDragHandler
{
    bool bound, dragging, selected;
    float nextTick;

    public void Bind()
    {
        if (bound) return;
        bound = true;
        var button = GetComponent<Button>();
        if (button != null) button.onClick.AddListener(Click);
        var toggle = GetComponent<Toggle>();
        if (toggle != null) toggle.onValueChanged.AddListener(_ => UIAudio.Play("ui_button_socket_movement"));
        var slider = GetComponent<Slider>();
        if (slider != null) slider.onValueChanged.AddListener(_ => Tick(slider.interactable && dragging));
        var input = GetComponent<TMP_InputField>();
        if (input != null) input.onValueChanged.AddListener(_ => Tick(selected));
        var dropdown = GetComponent<TMP_Dropdown>();
        if (dropdown != null) dropdown.onValueChanged.AddListener(_ => UIAudio.Play("ui_menu_button_confirm"));
        var legacyDropdown = GetComponent<Dropdown>();
        if (legacyDropdown != null) legacyDropdown.onValueChanged.AddListener(_ => UIAudio.Play("ui_menu_button_confirm"));
        var scrollbar = GetComponent<Scrollbar>();
        if (scrollbar != null) scrollbar.onValueChanged.AddListener(_ => Tick(dragging));
        var scroll = GetComponent<ScrollRect>();
        if (scroll != null) scroll.onValueChanged.AddListener(_ => Tick(dragging));
    }

    void Click()
    {
        var name = gameObject.name.ToLowerInvariant();
        string cue = name.Contains("close") || name.Contains("back") || name.Contains("cancel") || name.Contains("decline")
            ? "ui_menu_button_cancel"
            : name.Contains("confirm") || name.Contains("_ok") || name.Contains("send") || name.Contains("accept")
                ? "ui_menu_button_confirm"
                : name.Contains("toggle") || name.Contains("vibration") ? "ui_button_socket_movement"
                : name.Contains("next") || name.Contains("previous") || name.Contains("tab") ? "ui_menu_button_scroll_page"
                : name.Contains("character") || name.Contains("ranking") || name.Contains("friend") || name.Contains("shop") || name.Contains("inbox")
                    ? "ui_menu_button_click" : "ui_button_simple_click";
        UIAudio.Play(cue);
    }

    void Tick(bool active)
    {
        if (!active || Time.unscaledTime < nextTick) return;
        nextTick = Time.unscaledTime + .16f;
        UIAudio.Play(GetComponent<TMP_InputField>() != null ? "ui_menu_button_keystroke" : "ui_menu_button_scroll");
    }

    public void OnSelect(BaseEventData data) { selected = true; if (GetComponent<TMP_InputField>() != null) UIAudio.Play("ui_menu_button_beep"); }
    public void OnDeselect(BaseEventData data) { selected = false; }
    public void OnPointerDown(PointerEventData data) { dragging = true; }
    public void OnPointerUp(PointerEventData data) { dragging = false; }
    public void OnBeginDrag(PointerEventData data) { dragging = true; }
    public void OnEndDrag(PointerEventData data) { dragging = false; }
    void OnDisable() { dragging = selected = false; }
}
