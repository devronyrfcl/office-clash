using System;
using PlayFab;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;

public class MissionsPanel : MonoBehaviour
{
    [Serializable] class DailyStatus
    {
        public int checkIn;
        public string date;
        public bool checkInClaimed;
        public bool matchClaimed;
        public bool winClaimed;
        public bool matchTracking;
        public int matches;
        public int wins;
        public int resetSeconds;
    }
    [SerializeField] GameObject missionsScreen;
    [SerializeField] GameObject lobbyScreen;
    [SerializeField] LobbyPlayerStats playerStats;
    [SerializeField] GameObject dailyRows;
    [SerializeField] GameObject dailyFocus;
    [SerializeField] GameObject campaignFocus;
    [SerializeField] GameObject clanFocus;
    [SerializeField] GameObject challengeFocus;
    [SerializeField] TMP_Text heading;
    [SerializeField] TMP_Text message;
    [SerializeField] TMP_Text goldText;
    [SerializeField] TMP_Text diamondText;
    [SerializeField] TMP_Text energyText;
    [Header("Daily progress")]
    [SerializeField] TMP_Text checkInProgress;
    [SerializeField] TMP_Text matchProgress;
    [SerializeField] TMP_Text winProgress;
    [SerializeField] GameObject resetDisplay;
    [SerializeField] TMP_Text resetTime;



    [Serializable] class EnergyStatus { public int energy; public int energyMax; }
    void RefreshMissionBalances()
    {
        if (!PlayFabClientAPI.IsClientLoggedIn()) return;
        PlayFabClientAPI.GetUserInventory(new GetUserInventoryRequest(), result => {
            if (this == null || !isActiveAndEnabled || result.VirtualCurrency == null) return;
            if (result.VirtualCurrency.TryGetValue("GD", out int gold)) goldText.text = gold.ToString("N0");
            if (result.VirtualCurrency.TryGetValue("DM", out int diamonds)) diamondText.text = diamonds.ToString("N0");
        }, error => { });
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "getProgression" }, result => {
            if (this == null || !isActiveAndEnabled || result.Error != null) return;
            try {
                var data = JsonUtility.FromJson<EnergyStatus>(result.FunctionResult as string);
                if (data != null && data.energyMax > 0) energyText.text = data.energy + " / " + data.energyMax;
            } catch (Exception) { }
        }, error => { });
    }

    [Serializable] class MissionClaimResult
    {
        public bool ok;
        public bool uncertain;
        public string message;
    }

    DailyStatus dailyStatus;
    bool claiming;
    readonly string[] missionIds = { "checkin", "match", "win" };
    readonly string[] rewardLabels = { "50 GOLD", "3 DIAMONDS", "10 ENERGY" };
    readonly UnityEngine.UI.Button[] claimButtons = new UnityEngine.UI.Button[3];

    void Awake()
    {
        var content = dailyRows.transform.Find("Content");
        if (content == null) return;
        for (int i = 0; i < missionIds.Length; i++)
        {
            var row = content.Find("Office Mission " + (i + 1));
            if (row == null) continue;
            var reward = row.Find("Reward_Gold/Text_500");
            if (reward != null) reward.GetComponent<TMP_Text>().text = rewardLabels[i];
            var alert = row.Find("Alert_l_Red");
            if (alert != null) alert.gameObject.SetActive(false);
            var button = row.Find("Button_Claim_Green");
            if (button == null) continue;
            claimButtons[i] = button.GetComponent<UnityEngine.UI.Button>();
            int index = i;
            claimButtons[i].onClick.AddListener(() => ClaimMission(index));
        }
        SetClaimButtons();
    }

    void SetClaimButtons()
    {
        for (int i = 0; i < claimButtons.Length; i++)
        {
            var button = claimButtons[i];
            if (button == null) continue;
            bool claimed = dailyStatus != null && (i == 0 ? dailyStatus.checkInClaimed : i == 1 ? dailyStatus.matchClaimed : dailyStatus.winClaimed);
            bool complete = dailyStatus != null && (i == 0 ? dailyStatus.checkIn >= 1 : i == 1 ? dailyStatus.matches >= 1 : dailyStatus.wins >= 1);
            button.interactable = !claiming && complete && !claimed;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = claimed ? "CLAIMED" : complete ? "CLAIM" : "LOCKED";
        }
    }

    void ClaimMission(int index)
    {
        if (claiming || dailyStatus == null || index < 0 || index >= missionIds.Length) return;
        claiming = true;
        SetClaimButtons();
        message.text = "Collecting reward...";
        int version = requestVersion;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest {
            FunctionName = "claimDailyMission",
            FunctionParameter = new { mission = missionIds[index], date = dailyStatus.date }
        }, result => {
            claiming = false;
            if (!Current(version)) return;
            MissionClaimResult response = null;
            try { response = JsonUtility.FromJson<MissionClaimResult>(result.FunctionResult as string); } catch (Exception) { }
            if (result.Error != null || response == null || !response.ok)
            {
                UIAudio.Error();
                SetClaimButtons();
                message.text = response != null && !string.IsNullOrEmpty(response.message) ? response.message : "Could not confirm the reward. Check your balance before retrying.";
                if (response != null && response.uncertain && claimButtons[index] != null) claimButtons[index].interactable = false;
                return;
            }
            UIAudio.Reward();
            RefreshMissionBalances();
            RefreshDaily();
        }, error => {
            claiming = false;
            if (!Current(version)) return;
            UIAudio.Error();
            SetClaimButtons();
            if (claimButtons[index] != null) claimButtons[index].interactable = false;
            message.text = "Could not confirm the reward. Check your balance before retrying.";
        });
    }

    bool dailyActive;
    int requestVersion;
    float resetAt;
    bool hasResetTime;

    public void Open()
    {
        goldText.text = playerStats.GoldBalance;
        diamondText.text = playerStats.DiamondBalance;
        energyText.text = playerStats.EnergyBalance;
        lobbyScreen.SetActive(false);
        missionsScreen.SetActive(true);
        missionsScreen.transform.SetAsLastSibling();
        ShowDaily();
        RefreshMissionBalances();
    }

    public void Close()
    {
        dailyActive = false;
        requestVersion++;
        missionsScreen.SetActive(false);
        lobbyScreen.SetActive(true);
    }

    public void ShowDaily()
    {
        SetFocus(dailyFocus);
        dailyActive = true;
        dailyRows.SetActive(true);
        heading.text = "DAILY MISSIONS";
        RefreshDaily();
    }

    public void ShowCampaign()
    {
        dailyActive = false;
        requestVersion++;
        resetDisplay.SetActive(false);
        SetFocus(campaignFocus);
        dailyRows.SetActive(false);
        heading.text = "CAMPAIGN LOCKED";
        message.text = "Campaign missions will be available later.";
    }

    public void ShowClan()
    {
        dailyActive = false;
        requestVersion++;
        resetDisplay.SetActive(false);
        SetFocus(clanFocus);
        dailyRows.SetActive(false);
        heading.text = "CLAN LOCKED";
        message.text = "Clan missions will be available later.";
    }

    public void ShowChallenges()
    {
        dailyActive = false;
        requestVersion++;
        resetDisplay.SetActive(false);
        SetFocus(challengeFocus);
        dailyRows.SetActive(false);
        heading.text = "CHALLENGES";
        message.text = "No challenges available yet.";
    }

    void SetFocus(GameObject selected)
    {
        dailyFocus.SetActive(selected == dailyFocus);
        campaignFocus.SetActive(selected == campaignFocus);
        clanFocus.SetActive(selected == clanFocus);
        challengeFocus.SetActive(selected == challengeFocus);
    }

    void RefreshDaily()
    {
        int version = ++requestVersion;
        hasResetTime = false;
        resetDisplay.SetActive(false);
        dailyStatus = null;
        SetClaimButtons();
        checkInProgress.text = matchProgress.text = winProgress.text = "Loading...";
        message.text = "Loading daily missions...";
        if (!PlayFabClientAPI.IsClientLoggedIn())
        {
            ShowError("Sign in to view daily missions.");
            return;
        }
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "getDailyMissions" }, result =>
        {
            if (!Current(version)) return;
            if (result.Error != null) { ShowError("Could not load daily missions. Please try again."); return; }
            try
            {
                string json = result.FunctionResult as string;
                var data = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<DailyStatus>(json);
                if (data == null || data.checkIn != 1 || data.resetSeconds < 1 || data.resetSeconds > 86400 || data.matches < 0 || data.wins < 0)
                    throw new FormatException("Invalid daily mission status");
                dailyStatus = data;
                SetClaimButtons();
                checkInProgress.text = "Signed in today: 1 / 1";
                matchProgress.text = data.matchTracking ? "Matches: " + Mathf.Min(data.matches, 1) + " / 1" : "Match tracking not available yet";
                winProgress.text = data.matchTracking ? "Wins: " + Mathf.Min(data.wins, 1) + " / 1" : "Match tracking not available yet";
                message.text = "Complete missions and collect your rewards.";
                resetAt = Time.realtimeSinceStartup + data.resetSeconds;
                hasResetTime = true;
                resetDisplay.SetActive(true);
                UpdateCountdown();
            }
            catch (Exception)
            {
                ShowError("Could not read daily missions. Please try again.");
            }
        }, error =>
        {
            if (Current(version)) ShowError("Could not load daily missions. Please try again.");
        });
    }

    void Update()
    {
        if (!dailyActive || !hasResetTime) return;
        if (Time.realtimeSinceStartup >= resetAt)
        {
            hasResetTime = false;
            RefreshDaily();
            return;
        }
        UpdateCountdown();
    }

    void UpdateCountdown()
    {
        int seconds = Mathf.Max(0, Mathf.CeilToInt(resetAt - Time.realtimeSinceStartup));
        resetTime.text = string.Format("{0:00}h {1:00}m", seconds / 3600, seconds % 3600 / 60);
    }

    void ShowError(string text)
    {
        checkInProgress.text = matchProgress.text = winProgress.text = "-- / --";
        message.text = text;
    }

    bool Current(int version) => this != null && isActiveAndEnabled && dailyActive && version == requestVersion;
}
