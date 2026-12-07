using UnityEngine;
using UnityEngine.UI;

public class UIAudioInstaller : MonoBehaviour
{
    float nextScan;
    void Update()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 1f;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
            foreach (var control in canvas.GetComponentsInChildren<Selectable>(true))
            {
                string name = control.name.ToLowerInvariant();
                if (name.Contains("throw") || name.Contains("jump") || name.Contains("joystick") || name.Contains("grab") || name.Contains("push") || name.Contains("revive")) continue;
                BindControl(control.gameObject);
            }
            foreach (var scroll in canvas.GetComponentsInChildren<ScrollRect>(true)) BindControl(scroll.gameObject);
            foreach (var rect in canvas.GetComponentsInChildren<RectTransform>(true))
            {
                if (!rect.name.StartsWith("Popup_") && rect.name != "Play_Result") continue;
                var audio = rect.GetComponent<UIPanelAudio>();
                if (audio == null) { audio = rect.gameObject.AddComponent<UIPanelAudio>(); audio.Bind(); }
            }
        }
    }

    static void BindControl(GameObject control)
    {
        var audio = control.GetComponent<UIInteractionAudio>();
        if (audio == null) audio = control.AddComponent<UIInteractionAudio>();
        audio.Bind();
    }
}
