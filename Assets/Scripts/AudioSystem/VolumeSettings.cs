using UnityEngine;
using UnityEngine.UI;

public class VolumeSettings : MonoBehaviour
{
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;

    public const string MusicVolumeKey = "musicVolume";
    public const string SfxVolumeKey = "sfxVolume";
    const float DefaultVolume = 1f;

    void OnEnable()
    {
        if (musicSlider != null)
        {
            musicSlider.SetValueWithoutNotify(GetSaved(MusicVolumeKey));
            musicSlider.onValueChanged.AddListener(OnMusicChanged);
        }
        if (sfxSlider != null)
        {
            sfxSlider.SetValueWithoutNotify(GetSaved(SfxVolumeKey));
            sfxSlider.onValueChanged.AddListener(OnSfxChanged);
        }
        ApplySavedVolumes(AudioManager.Instance);
    }

    void OnDisable()
    {
        if (musicSlider != null) musicSlider.onValueChanged.RemoveListener(OnMusicChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(OnSfxChanged);
    }

    public void SetMusicVolume() { if (musicSlider != null) OnMusicChanged(musicSlider.value); }
    public void SetsfxVolume() { if (sfxSlider != null) OnSfxChanged(sfxSlider.value); }

    void OnMusicChanged(float value) { SetVolume(MusicVolumeKey, value, true); }
    void OnSfxChanged(float value) { SetVolume(SfxVolumeKey, value, false); }

    static float GetSaved(string key) => Mathf.Clamp01(PlayerPrefs.GetFloat(key, DefaultVolume));
    static void SetVolume(string key, float value, bool music)
    {
        value = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(key, value);
        PlayerPrefs.Save();
        var manager = AudioManager.Instance;
        if (manager == null) return;
        var source = music ? manager.musicSource : manager.sfxSource;
        if (source != null) source.volume = value;
    }

    public static void ApplySavedVolumes(AudioManager manager)
    {
        if (manager == null) return;
        if (manager.musicSource != null) manager.musicSource.volume = GetSaved(MusicVolumeKey);
        if (manager.sfxSource != null) manager.sfxSource.volume = GetSaved(SfxVolumeKey);
    }
}
