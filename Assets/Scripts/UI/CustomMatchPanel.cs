using TMPro;
using UnityEngine.UI;
using UnityEngine;
using System;
using PlayFab;
using PlayFab.ClientModels;

public class CustomMatchPanel : MonoBehaviour
{
    [Serializable] class Invitation { public string id, senderId, senderName, room, region; public long expiresAt; }
    [Serializable] class InvitationList { public Invitation[] invitations; public long serverTime; }
    [Serializable] class InviteRequest { public string friendId, inviteId, room, region; }
    [Serializable] class DismissRequest { public string inviteId; }
    [Serializable] class ServiceResult { public bool ok; public string message; }
    [SerializeField] GameObject setupPanel, waitingPanel;
    [SerializeField] TMP_Text mapText, timeText, botsText, waitingSettings;
    [SerializeField] TMP_Text[] playerNames;
    [SerializeField] Image[] playerAvatars;
    int timeIndex = 1;
    readonly int[] minutes = { 3, 5, 10 };
    bool botsEnabled = true;
    MainMenuController menu;
    InvitePopup invitePopup;
    TMP_Text roomText, timerText, previewText;
    Button inviteButton, startButton;
    float nextPoll, openedAt;
    bool busy, polling;
    string displayedInvite;

    void Awake()
    {
        menu = FindObjectOfType<MainMenuController>();
        invitePopup = FindObjectOfType<InvitePopup>();
        foreach (var text in waitingPanel.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name == "Text_Room") roomText = text;
            else if (text.name == "Text_Timer") timerText = text;
            else if (text.name == "Text_Preview") previewText = text;
        }
        foreach (var button in waitingPanel.GetComponentsInChildren<Button>(true))
        {
            if (button.name == "Button_Invite") { inviteButton = button; button.onClick.AddListener(OpenFriends); }
            else if (button.name == "Button_StartMatch") { startButton = button; button.onClick.AddListener(StartMatch); }
        }
        foreach (var button in setupPanel.GetComponentsInChildren<Button>(true))
            if (button.name == "Button_PreviewWaiting") button.GetComponentInChildren<TMP_Text>(true).text = "CREATE ROOM";
    }

    void Update()
    {
        if (menu != null && menu.InCustomRoom && waitingPanel.activeInHierarchy)
        {
            var runner = menu.CustomRunner;
            if (roomText != null) roomText.text = "ROOM: " + runner.SessionInfo.Name;
            if (timerText != null) timerText.text = "WAITING: " + Mathf.FloorToInt(Time.realtimeSinceStartup - openedAt) + "s";
            if (startButton != null) startButton.interactable = menu.IsCustomHost;
            if (inviteButton != null) inviteButton.interactable = menu.IsCustomHost;
            string[] names = new string[MatchSettings.PlayerCapacity]; Sprite[] avatars = new Sprite[MatchSettings.PlayerCapacity]; int i = 0;
            var roster = runner.GetComponent<CustomRoomRoster>();
            var picker = FindObjectOfType<ProfileAvatarPicker>();
            if (roster != null) foreach (var player in roster.Players)
            {
                if (i >= names.Length) break;
                names[i] = player.name;
                if (picker != null) avatars[i] = picker.FindAvatar(player.avatar);
                i++;
            }
            SetPlayers(names, avatars);
        }
        if (!busy && menu != null && menu.CustomMatchesAvailable && !polling && displayedInvite == null && PlayFabClientAPI.IsClientLoggedIn() && Time.unscaledTime >= nextPoll && !menu.InCustomRoom)
        { nextPoll = Time.unscaledTime + 10f; PollInvitations(); }
    }

    public void OpenSetup() { if (busy) return; setupPanel.SetActive(true); waitingPanel.SetActive(false); setupPanel.transform.SetAsLastSibling(); UpdateSettings(); }
    public void CloseSetup() { if (!busy) setupPanel.SetActive(false); }
    public void ChangeTime() { if (busy) return; timeIndex = (timeIndex + 1) % minutes.Length; UpdateSettings(); }
    public void ChangeMap() { if (busy || menu == null) return; menu.NextMap(); UpdateSettings(); }
    public void ToggleBots() { if (busy) return; botsEnabled = !botsEnabled; UpdateSettings(); }
    public async void PreviewWaitingRoom()
    {
        if (busy || menu == null) return;
        busy = true;
        string error = await menu.CreateCustomRoom(minutes[timeIndex], botsEnabled);
        busy = false;
        if (this == null) return;
        if (error != null) { ShowError(error); return; }
        var stats = FindObjectOfType<LobbyPlayerStats>(); if (stats != null) stats.Refresh();
        ShowWaiting();
    }
    void ShowWaiting()
    {
        openedAt = Time.realtimeSinceStartup;
        var properties = menu.CustomRunner.SessionInfo.Properties;
        int matchMinutes = properties.TryGetValue("match_minutes", out var time) ? (int)time : 5;
        bool bots = properties.TryGetValue("match_bots", out var bot) && (bool)bot;
        waitingSettings.text = menu.RoomMapName.ToUpperInvariant() + "  •  " + matchMinutes + " MIN  •  BOTS " + (bots ? "ON" : "OFF");
        if (previewText != null) previewText.text = menu.IsCustomHost ? "HOST" : "WAITING FOR HOST";
        setupPanel.SetActive(false); waitingPanel.SetActive(true); waitingPanel.transform.SetAsLastSibling();
    }

    void OpenFriends() { var friends = FindObjectOfType<FriendsPanel>(); if (friends != null) friends.Open(); }
    void StartMatch() { if (menu == null || !menu.StartCustomMatch()) ShowError("At least two players are needed when bots are off."); }
    void ShowError(string message) { var lobby = FindObjectOfType<Lobby>(); if (lobby != null) lobby.ShowMatchError(message); else Debug.LogWarning(message); }

    public void InviteFriend(string friendId, Action<string> done)
    {
        if (menu == null || !menu.IsCustomHost || string.IsNullOrEmpty(friendId)) { done?.Invoke("Create a custom room before inviting a friend."); return; }
        var runner = menu.CustomRunner;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "sendMatchInvitation", FunctionParameter = new InviteRequest { friendId = friendId, inviteId = Guid.NewGuid().ToString("N"), room = runner.SessionInfo.Name, region = runner.SessionInfo.Region } }, response => {
            ServiceResult value = response.Error == null && response.FunctionResult is string json ? JsonUtility.FromJson<ServiceResult>(json) : null;
            done?.Invoke(value != null && value.ok ? "Invitation sent." : (value != null && !string.IsNullOrEmpty(value.message) ? value.message : "Could not send invitation."));
        }, error => done?.Invoke("Could not send invitation."));
    }

    void PollInvitations()
    {
        polling = true;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "getMatchInvitations" }, response => {
            polling = false;
            if (this == null || response.Error != null || !(response.FunctionResult is string json) || invitePopup == null) return;
            InvitationList list;
            try { list = JsonUtility.FromJson<InvitationList>(json); } catch (Exception) { return; }
            if (list?.invitations == null || list.invitations.Length == 0) return;
            var invite = list.invitations[0];
            if (invite == null || invite.expiresAt <= list.serverTime) return;
            if (invitePopup.Show(invite.senderName, () => AcceptInvitation(invite), () => Dismiss(invite.id))) displayedInvite = invite.id;
        }, error => { polling = false; });
    }

    async void AcceptInvitation(Invitation invite)
    {
        Dismiss(invite.id);
        if (menu == null) return;
        string error = await menu.JoinCustomRoom(invite.room, invite.region);
        if (this == null) return;
        if (error != null) ShowError(error); else ShowWaiting();
    }
    void Dismiss(string id)
    {
        displayedInvite = null; nextPoll = Time.unscaledTime + 2f;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "dismissMatchInvitation", FunctionParameter = new DismissRequest { inviteId = id } }, result => { }, error => { });
    }
    // Called by the future room/invitation system with its authoritative roster.
    public void SetPlayers(string[] names, Sprite[] avatars)
    {
        if (playerNames == null || playerAvatars == null) return;
        for (int i = 0; i < playerNames.Length && i < playerAvatars.Length; i++)
        {
            bool occupied = names != null && i < names.Length && !string.IsNullOrWhiteSpace(names[i]);
            if (playerNames[i] != null) playerNames[i].text = occupied ? names[i] : "OPEN SLOT";
            if (playerAvatars[i] != null)
            {
                Sprite avatar = occupied && avatars != null && i < avatars.Length ? avatars[i] : null;
                playerAvatars[i].sprite = avatar;
                playerAvatars[i].enabled = avatar != null;
            }
        }
    }
    public async void BackToSetup() { if (menu != null && menu.InCustomRoom) await menu.LeaveCustomRoom(); if (this != null) OpenSetup(); }
    void UpdateSettings() { mapText.text = (menu != null ? menu.SelectedMapName.ToUpperInvariant() : "OFFICE") + "  >"; timeText.text = minutes[timeIndex] + " MIN"; botsText.text = botsEnabled ? "ON" : "OFF"; }
}
