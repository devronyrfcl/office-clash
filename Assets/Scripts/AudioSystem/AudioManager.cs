using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance;
    public Sound[] musicSounds, sfxSounds;
    public AudioSource musicSource, sfxSource;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            if (GetComponent<UIAudioInstaller>() == null) gameObject.AddComponent<UIAudioInstaller>();
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        if (Instance != this) return;
        VolumeSettings.ApplySavedVolumes(this);
        PlaySceneMusic(SceneManager.GetActiveScene().name);
    }


    private void OnActiveSceneChanged(Scene previous, Scene next)
    {
        PlaySceneMusic(next.name);
    }

    private void PlaySceneMusic(string sceneName)
    {
        if (sceneName == "MainMenu") PlayMusic("BGM_MainMenu");
        else if (GameMaps.IsGameplayName(sceneName)) PlayMusic("BGM_Office");
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        Instance = null;
    }

    public void PlayMusic(string name)
    {
        Sound s = Array.Find(musicSounds ?? Array.Empty<Sound>(), x => x != null && x.name == name);
        if (s == null)
        {
            Debug.Log("Sound Not Found");
        }
        else if (musicSource != null && s.clip != null)
        {
            if (musicSource.clip == s.clip && musicSource.isPlaying) return;
            musicSource.loop = true;
            musicSource.clip = s.clip;
            musicSource.Play();
        }
    }

    public void StopMusic(string name)
    {
        Sound s = Array.Find(musicSounds ?? Array.Empty<Sound>(), x => x != null && x.name == name);
        if (s == null)
        {
            Debug.Log("Sound Not Found");
        }
        else if (musicSource != null)
        {
            musicSource.clip = s.clip;
            musicSource.Stop();
        }
    }


    [Header("World SFX")]
    [SerializeField] float worldSfxMinDistance = 5f;
    [SerializeField] float worldSfxMaxDistance = 25f;

    public void PlaySFXAt(string soundName, Vector3 position)
    {
        Sound sound = Array.Find(sfxSounds ?? Array.Empty<Sound>(), entry => entry != null && entry.name == soundName);
        if (sound == null || sound.clip == null)
        {
            Debug.LogWarning("SFX not found: " + soundName);
            return;
        }

        var instance = new GameObject("SFX: " + soundName);
        instance.transform.position = position;
        var source = instance.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.clip = sound.clip;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = Mathf.Max(0.01f, worldSfxMinDistance);
        source.maxDistance = Mathf.Max(source.minDistance, worldSfxMaxDistance);
        if (sfxSource != null)
        {
            source.outputAudioMixerGroup = sfxSource.outputAudioMixerGroup;
            source.volume = sfxSource.volume;
        }
        source.Play();
        Destroy(instance, sound.clip.length + 0.1f);
    }


    [Header("Vibration")]
    [SerializeField] float vibrationCooldown = 0.25f;
    float nextVibrationTime;

    public void Vibrate()
    {
        if (!GameSettingsToggles.VibrationEnabled || Time.unscaledTime < nextVibrationTime) return;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        Handheld.Vibrate();
        nextVibrationTime = Time.unscaledTime + Mathf.Max(0f, vibrationCooldown);
#endif
    }

    public void PlaySFX(string name)
    {
        Sound s = Array.Find(sfxSounds ?? Array.Empty<Sound>(), x => x != null && x.name == name);
        if (s == null)
        {
            Debug.Log("Sound Not Found");
        }
        else if (sfxSource != null && s.clip != null)
        {
            sfxSource.PlayOneShot(s.clip);
        }
    }
}
