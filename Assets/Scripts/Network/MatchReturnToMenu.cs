using System;
using Fusion;
using PlayFab;
using PlayFab.ClientModels;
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
    TMP_Text resultLabel, returnLabel;
    Button returnButton;
    MatchResultView sceneResult;
    float returnAt, allowHostAt;
    bool returning, resultShown;
    [Serializable] class RewardQuery { public string matchId; }
    [Serializable] class RewardResponse { public bool ok, pending, uncertain; public int gold, xp; }
    string rewardMatchId;
    string entryMatchId;
    bool entryPaid;
    float nextEntryRetry;
    bool rewardQuerying, rewardFinished;
    float nextRewardCheck;

    void Awake() { runner = GetComponent<NetworkRunner>(); }
    void OnEnable() { MatchRewards.Completed += OnRewardCompleted; MatchRewards.EntryCompleted += OnEntryCompleted; }
    void OnDisable() { MatchRewards.Completed -= OnRewardCompleted; MatchRewards.EntryCompleted -= OnEntryCompleted; }

    void Update()
    {
        if (returning || SceneManager.GetActiveScene().path != OfficeScene || runner == null) return;
        var round = RoundManager.Instance;

        if (round != null && round.Object != null && round.Object.IsValid &&
            (round.State == RoundState.Playing || round.State == RoundState.Ended) &&
            round.TryGetResult(runner.LocalPlayer, out _) && PlayFabClientAPI.IsClientLoggedIn())
        {
            string id = round.MatchId.ToString();
            if (entryMatchId != id)
            {
                entryMatchId = id;
                nextEntryRetry = Time.realtimeSinceStartup + 3f;
                MatchRewards.BeginMatch(id);
            }
            else if (!entryPaid && Time.realtimeSinceStartup >= nextEntryRetry)
            {
                nextEntryRetry = Time.realtimeSinceStartup + 3f;
                MatchRewards.RetryPending();
            }
        }

        if (!resultShown && round != null && round.Object != null && round.Object.IsValid && round.State == RoundState.Ended)
        {
            resultShown = true;
            string title = round.BotWon ? "BOT WINS" : round.Winner == PlayerRef.None ? "DRAW" : round.Winner == runner.LocalPlayer ? "YOU WIN!" : "MATCH OVER";
            bool hasStats = round.TryGetResult(runner.LocalPlayer, out MatchResultEntry stats);
            ShowResult(title, hasStats, stats);
            rewardMatchId = round.MatchId.ToString();
            rewardFinished = true;
            if (hasStats && PlayFabClientAPI.IsClientLoggedIn() && !string.IsNullOrEmpty(rewardMatchId))
            {
                if (sceneResult != null) sceneResult.SetRewardStatus("SAVING REWARDS...");
                MatchRewards.Submit(new MatchRewards.Claim {
                    matchId = rewardMatchId, won = !round.BotWon && round.Winner != PlayerRef.None && round.Winner == runner.LocalPlayer,
                    placement = stats.Placement, eliminations = stats.Eliminations, damageDealt = stats.DamageDealt
                });
            }
            // Give clients time to leave before the host shuts down the session.
            returnAt = Time.realtimeSinceStartup + (runner.IsServer ? 15f : 12f);
            allowHostAt = Time.realtimeSinceStartup + (runner.IsServer ? 12f : 0f);
        }
        if (resultShown && !rewardFinished && !rewardQuerying && Time.realtimeSinceStartup >= nextRewardCheck) CheckRewardStatus();
        if (resultShown && sceneResult != null)
        {
            bool canLeave = !runner.IsServer || Time.realtimeSinceStartup >= allowHostAt;
            sceneResult.SetReturnState(canLeave, Mathf.Max(0, Mathf.CeilToInt(returnAt - Time.realtimeSinceStartup)));
        }
        if (resultShown && returnButton != null)
        {
            bool canLeave = !runner.IsServer || Time.realtimeSinceStartup >= allowHostAt;
            returnButton.interactable = canLeave;
            int seconds = Mathf.Max(0, Mathf.CeilToInt(returnAt - Time.realtimeSinceStartup));
            returnLabel.text = canLeave ? "RETURN TO LOBBY  (" + seconds + ")" : "WAITING FOR PLAYERS  (" + seconds + ")";
        }
        if (resultShown && Time.realtimeSinceStartup >= returnAt) ReturnToMenu();
    }


    void OnEntryCompleted(string matchId, MatchRewards.Response response)
    {
        if (this == null || matchId != entryMatchId) return;
        if (response.ok) { entryPaid = true; return; }
        if (response.uncertain || returning || resultShown) return;
        resultShown = true;
        ShowResult("MATCH ENTRY FAILED", false, default);
        if (sceneResult != null) sceneResult.SetRewardStatus(response.message);
        returnAt = Time.realtimeSinceStartup + 3f;
        allowHostAt = Time.realtimeSinceStartup;
    }

    void OnRewardCompleted(string matchId, MatchRewards.Response response)
    {
        if (this == null || matchId != rewardMatchId || sceneResult == null) return;
        string status = response.ok ? "REWARDS   +" + response.gold + " GOLD   +" + response.xp + " XP" :
            response.uncertain ? "REWARDS NOT CONFIRMED" : "REWARDS NOT AVAILABLE";
        sceneResult.SetRewardStatus(status);
    }

    void CheckRewardStatus()
    {
        if (string.IsNullOrEmpty(rewardMatchId) || !PlayFabClientAPI.IsClientLoggedIn()) { rewardFinished = true; return; }
        rewardQuerying = true;
        nextRewardCheck = Time.realtimeSinceStartup + 3f;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "getMatchRewardStatus", FunctionParameter = new RewardQuery { matchId = rewardMatchId } }, result => {
            if (this == null || returning) return;
            rewardQuerying = false;
            RewardResponse response = null;
            try { if (result.Error == null && result.FunctionResult is string json) response = JsonUtility.FromJson<RewardResponse>(json); } catch (Exception) { }
            if (response == null) { rewardFinished = true; return; }
            string status;
            if (response.ok && response.gold >= 0 && response.xp >= 0) { status = "REWARDS   +" + response.gold + " GOLD   +" + response.xp + " XP"; rewardFinished = true; }
            else if (response.pending) status = "REWARDS PENDING";
            else { status = response.uncertain ? "REWARD STATUS NEEDS CHECKING" : "REWARDS NOT AVAILABLE"; rewardFinished = true; }
            if (sceneResult != null) sceneResult.SetRewardStatus(status);
        }, error => { if (this != null) { rewardQuerying = false; rewardFinished = true; } });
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
        Lobby.PrepareMatchReturn();
        TouchInput.Reset();
        if (overlay != null) Destroy(overlay);
        var old = runner;
        try { if (old != null && old.IsRunning) await old.Shutdown(); }
        catch (Exception e) { Debug.LogWarning("Match shutdown: " + e.Message); }
        if (old != null) Destroy(old.gameObject);
        if (SceneManager.GetActiveScene().path != MenuScene)
            SceneManager.LoadScene(MenuScene, LoadSceneMode.Single);
    }

#if UNITY_EDITOR
    public void PreviewResult() { ShowResult("YOU WIN!", true, new MatchResultEntry { Placement = 1, Eliminations = 3, DamageDealt = 245 }); }
#endif

    void ShowResult(string title, bool hasStats, MatchResultEntry stats)
    {
        foreach (var candidate in Resources.FindObjectsOfTypeAll<MatchResultView>())
        {
            if (candidate != null && candidate.gameObject.scene.IsValid() && candidate.gameObject.scene.path == OfficeScene)
            {
                sceneResult = candidate;
                sceneResult.Show(title, hasStats, stats, ReturnToMenu);
                return;
            }
        }
        overlay = new GameObject("Match Result", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = overlay.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
        var scaler = overlay.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
        var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(overlay.transform, false);
        var rect = panel.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.sizeDelta = new Vector2(850, 480);
        panel.GetComponent<Image>().color = new Color(.04f, .09f, .17f, .92f);
        var text = new GameObject("Result Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        text.transform.SetParent(panel.transform, false);
        var textRect = text.GetComponent<RectTransform>(); textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one; textRect.offsetMin = new Vector2(30, 105); textRect.offsetMax = new Vector2(-30, -15);
        string placement = hasStats && stats.Placement > 0 ? "#" + stats.Placement : "--";
        string eliminations = hasStats ? stats.Eliminations.ToString() : "--";
        string damage = hasStats ? stats.DamageDealt.ToString() : "--";
        resultLabel = text.GetComponent<TMP_Text>();
        resultLabel.text = title + "\n\nPLACEMENT   " + placement + "\nELIMINATIONS   " + eliminations + "\nDAMAGE DEALT   " + damage + "\n\nREWARDS NOT AVAILABLE";
        resultLabel.alignment = TextAlignmentOptions.Center; resultLabel.enableAutoSizing = true; resultLabel.fontSizeMin = 24; resultLabel.fontSizeMax = 52; resultLabel.raycastTarget = false;
        var buttonObject = new GameObject("Return to Lobby", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(panel.transform, false);
        var buttonRect = (RectTransform)buttonObject.transform; buttonRect.anchorMin = new Vector2(.5f, 0f); buttonRect.anchorMax = new Vector2(.5f, 0f); buttonRect.pivot = new Vector2(.5f, 0f); buttonRect.sizeDelta = new Vector2(560, 70); buttonRect.anchoredPosition = new Vector2(0, 22);
        var buttonImage = buttonObject.GetComponent<Image>(); buttonImage.color = new Color(.1f, .52f, .8f, 1f);
        returnButton = buttonObject.GetComponent<Button>(); returnButton.targetGraphic = buttonImage; returnButton.onClick.AddListener(ReturnToMenu);
        var labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)); labelObject.transform.SetParent(buttonObject.transform, false);
        var labelRect = (RectTransform)labelObject.transform; labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one; labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        returnLabel = labelObject.GetComponent<TMP_Text>(); returnLabel.alignment = TextAlignmentOptions.Center; returnLabel.fontSize = 30; returnLabel.raycastTarget = false;
    }
}
