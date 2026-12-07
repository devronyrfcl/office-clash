using UnityEngine;
using UnityEngine.UI;

public class GameSettingsToggles : MonoBehaviour
{
    [SerializeField] Button vibrationButton;
    [SerializeField] Image vibrationBackground, vibrationHandle;
    [SerializeField] Sprite backgroundOn, backgroundOff, handleOn, handleOff;
    [SerializeField] float handleOffset = 43.1f;
    const string VibrationKey = "settings.vibration";

    public static bool VibrationEnabled => PlayerPrefs.GetInt(VibrationKey, 1) != 0;

    void OnEnable()
    {
        if (vibrationButton != null) vibrationButton.onClick.AddListener(ToggleVibration);
        RefreshVibration();
    }

    void OnDisable()
    {
        if (vibrationButton != null) vibrationButton.onClick.RemoveListener(ToggleVibration);
    }

    void ToggleVibration()
    {
        bool enabled = !VibrationEnabled;
        PlayerPrefs.SetInt(VibrationKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
        RefreshVibration();
        if (enabled) Vibrate();
    }

    void RefreshVibration()
    {
        bool enabled = VibrationEnabled;
        if (vibrationBackground != null) vibrationBackground.sprite = enabled ? backgroundOn : backgroundOff;
        if (vibrationHandle != null)
        {
            vibrationHandle.sprite = enabled ? handleOn : handleOff;
            var rect = vibrationHandle.rectTransform;
            var position = rect.anchoredPosition;
            position.x = enabled ? Mathf.Abs(handleOffset) : -Mathf.Abs(handleOffset);
            rect.anchoredPosition = position;
        }
    }

    public static void Vibrate()
    {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        if (VibrationEnabled) Handheld.Vibrate();
#endif
    }
}
