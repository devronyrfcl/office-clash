using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
            VolumeSettings.ApplySavedVolumes(this);
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        if (Instance == this && musicSource != null)
            PlayMusic("BGM_Manu");
    }

    public void PlayMusic(string name)
    {
        Sound s = Array.Find(musicSounds ?? Array.Empty<Sound>(), x => x != null && x.name == name);
        if (s == null)
        {
            Debug.Log("Sound Not Found");
        }
        else if (musicSource != null)
        {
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
