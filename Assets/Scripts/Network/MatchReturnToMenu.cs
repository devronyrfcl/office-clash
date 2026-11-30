using System;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Lives on the runner so every peer can return when the round ends or the host disconnects.
public class MatchReturnToMenu : MonoBehaviour
{
    const string MenuScene = "Assets/Scenes/MainMenu.unity";
    const string OfficeScene = "Assets/Scenes/Office.unity";
    NetworkRunner runner;
    GameObject overlay;
    TMP_Text resultLabel;
    float returnAt;
    bool returning, resultShown;

    void Awake() { runner = GetComponent<NetworkRunner>(); }

    void Update()
    {
        if (returning || SceneManager.GetActiveScene().path != OfficeScene || runner == null) return;
        var round = RoundManager.Instance;
        if (!resultShown && round != null && round.Object != null && round.Object.IsValid && round.State == RoundState.Ended)
        {
            resultShown = true;
            string title = round.BotWon ? "BOT WINS" : round.Winner == PlayerRef.None ? "DRAW" : round.Winner == runner.LocalPlayer ? "YOU WIN!" : "MATCH OVER";
            bool hasStats = round.TryGetResult(runner.LocalPlayer, out MatchResultEntry stats);
            ShowResult(title, hasStats, stats);
            // Give clients time to leave before the host shuts down the session.
            returnAt = Time.realtimeSinceStartup + (runner.IsServer ? 15f : 12f);
        }
        if (resultShown && Time.realtimeSinceStartup >= returnAt) ReturnToMenu();
    }

    public void NetworkShutdown()
    {
        if (returning || SceneManager.GetActiveScene().path != OfficeScene) return;
        ReturnToMenu();
    }

    async void ReturnToMenu()
    {
        if (returning) return;
        returning = true;
        TouchInput.Reset();
        if (overlay != null) Destroy(overlay);
        var old = runner;
        try { if (old != null && old.IsRunning) await old.Shutdown(); }
        catch (Exception e) { Debug.LogWarning("Match shutdown: " + e.Message); }
        if (old != null) Destroy(old.gameObject);
        if (SceneManager.GetActiveScene().path == OfficeScene)
            SceneManager.LoadScene(MenuScene, LoadSceneMode.Single);
    }

    void ShowResult(string title, bool hasStats, MatchResultEntry stats)
    {
        overlay = new GameObject("Match Result", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = overlay.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
        var scaler = overlay.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
        var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(overlay.transform, false);
        var rect = panel.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.sizeDelta = new Vector2(850, 480);
        panel.GetComponent<Image>().color = new Color(.04f, .09f, .17f, .92f);
        var text = new GameObject("Result Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        text.transform.SetParent(panel.transform, false);
        var textRect = text.GetComponent<RectTransform>(); textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one; textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        string placement = hasStats && stats.Placement > 0 ? "#" + stats.Placement : "--";
        string eliminations = hasStats ? stats.Eliminations.ToString() : "--";
        string damage = hasStats ? stats.DamageDealt.ToString() : "--";
        resultLabel = text.GetComponent<TMP_Text>();
        resultLabel.text = title + "\n\nPLACEMENT   " + placement + "\nELIMINATIONS   " + eliminations + "\nDAMAGE DEALT   " + damage + "\n\nREWARDS UNAVAILABLE\nReturning to menu...";
        resultLabel.alignment = TextAlignmentOptions.Center; resultLabel.enableAutoSizing = true; resultLabel.fontSizeMin = 24; resultLabel.fontSizeMax = 52; resultLabel.raycastTarget = false;
    }
}
