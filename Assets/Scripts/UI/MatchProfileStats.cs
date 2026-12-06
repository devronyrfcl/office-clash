using System;
using System.Collections.Generic;
using PlayFab;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;

public class MatchProfileStats : MonoBehaviour
{
    [Serializable] class Stats
    {
        public int matches, wins, eliminations, damage, bestPlacement;
    }
    int version;

    void OnEnable()
    {
        int request = ++version;
        if (!PlayFabClientAPI.IsClientLoggedIn()) return;
        PlayFabClientAPI.GetUserReadOnlyData(new GetUserDataRequest { Keys = new List<string> { "MatchStats" } }, result => {
            if (this == null || !isActiveAndEnabled || request != version) return;
            var stats = new Stats();
            try
            {
                if (result.Data != null && result.Data.TryGetValue("MatchStats", out var data) && data != null && !string.IsNullOrEmpty(data.Value))
                    stats = JsonUtility.FromJson<Stats>(data.Value) ?? stats;
            }
            catch (Exception) { return; }
            Set("MATCHES PLAYED", stats.matches.ToString("N0"));
            Set("WINS", stats.wins.ToString("N0"));
            Set("ELIMINATIONS", stats.eliminations.ToString("N0"));
            Set("DAMAGE DEALT", stats.damage.ToString("N0"));
            Set("BEST PLACEMENT", stats.bestPlacement > 0 ? "#" + stats.bestPlacement : "0");
            Set("WIN RATE", stats.matches > 0 ? (100f * stats.wins / stats.matches).ToString("0.#") + "%" : "0%");
        }, error => { if (this != null && request == version) Debug.LogWarning("Could not load match statistics."); });
    }
    void OnDisable() { version++; }
    void Set(string label, string value)
    {
        foreach (var text in GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name != "Text_Stat" || !string.Equals(text.text.Trim(), label, StringComparison.OrdinalIgnoreCase)) continue;
            var target = text.transform.parent.Find("Text_Value");
            var valueText = target != null ? target.GetComponent<TMP_Text>() : null;
            if (valueText != null) valueText.text = value;
        }
    }
}
