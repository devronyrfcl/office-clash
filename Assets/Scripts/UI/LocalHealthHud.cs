using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Displays only the local player's replicated health in the match HUD.
public class LocalHealthHud : MonoBehaviour
{
    [SerializeField] Slider slider;
    [SerializeField] TMP_Text valueText;

    void Update()
    {
        var health = PlayerHealth.Local;
        bool ready = health != null && health.Object != null && health.Object.IsValid;
        if (!ready)
        {
            if (slider != null) slider.value = 0f;
            if (valueText != null) valueText.text = "-- / --";
            return;
        }
        if (slider != null) slider.normalizedValue = health.MaxHealth > 0 ? Mathf.Clamp01((float)health.Health / health.MaxHealth) : 0f;
        if (valueText != null) valueText.text = Mathf.Max(0, health.Health) + " / " + health.MaxHealth;
    }
}
