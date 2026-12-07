using UnityEngine;

public class UIPanelAudio : MonoBehaviour
{
    bool armed;
    public void Bind() { armed = true; }
    void OnEnable() { if (armed) UIAudio.Play("ui_menu_popup"); }
}
