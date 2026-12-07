using System;
using UnityEngine;

public static class UIAudio
{
    static float nextSound;

    public static void Play(string prefix, bool priority = false)
    {
        var manager = AudioManager.Instance;
        if (manager == null || (!priority && Time.unscaledTime < nextSound)) return;
        var sounds = Array.FindAll(manager.sfxSounds ?? Array.Empty<Sound>(), sound =>
        {
            if (sound == null || string.IsNullOrEmpty(sound.name) || sound.clip == null || (!priority && sound.clip.length > 2f)) return false;
            if (sound.name == prefix) return true;
            return sound.name.StartsWith(prefix + "_", StringComparison.Ordinal) &&
                int.TryParse(sound.name.Substring(prefix.Length + 1), out _);
        });
        if (sounds.Length == 0) return;
        nextSound = Time.unscaledTime + .07f;
        manager.PlaySFX(sounds[UnityEngine.Random.Range(0, sounds.Length)].name);
    }

    public static void Reward() => Play("ui_menu_popup_message_reward", true);
    public static void Error() => Play("ui_menu_button_error", true);
}
