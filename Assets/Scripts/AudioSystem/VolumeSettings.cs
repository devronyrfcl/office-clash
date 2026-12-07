using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

public class VolumeSettings : MonoBehaviour
{
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;

    public const string MusicVolumeKey = "musicVolume";
    public const string SfxVolumeKey = "sfxVolume";
    const string MusicParameter = "music";
    const string SfxParameter = "sfx";
    const float DefaultVolume = 1f;
    const float MuteDecibels = -80f;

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
        PlayerPrefs.Save();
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
        var manager = AudioManager.Instance;
        if (manager == null) return;
        ApplyToSource(music ? manager.musicSource : manager.sfxSource,
            music ? MusicParameter : SfxParameter, value);
    }

    static void ApplyToSource(AudioSource source, string parameter, float value)
    {
        if (source == null) return;
        AudioMixerGroup group = source.outputAudioMixerGroup;
        AudioMixer mixer = group != null ? group.audioMixer : null;
        float decibels = value <= 0f ? MuteDecibels : Mathf.Max(MuteDecibels, 20f * Mathf.Log10(value));
        if (mixer != null && mixer.SetFloat(parameter, decibels))
            source.volume = 1f;
        else
            source.volume = value;
    }

    public static void ApplySavedVolumes(AudioManager manager)
    {
        if (manager == null) return;
        ApplyToSource(manager.musicSource, MusicParameter, GetSaved(MusicVolumeKey));
        ApplyToSource(manager.sfxSource, SfxParameter, GetSaved(SfxVolumeKey));
    }
}
