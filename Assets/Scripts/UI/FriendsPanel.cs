using System;
using PlayFab;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class FriendsPanel : MonoBehaviour
{
    [SerializeField] GameObject popup;
    [SerializeField] TMP_InputField playerName;
    [SerializeField] TMP_Text status;
    [SerializeField] Transform listContent;
    [SerializeField] GameObject rowTemplate;
    [SerializeField] Button addButton;
    [Serializable] class FriendProfileRequest { public string playFabId; }
    [Serializable] class FriendProfileResult { public string name, avatar; public int level, xp, xpTarget; }
    [Header("Preview")]
    [SerializeField] bool previewMode = true;
    [SerializeField] GameObject friendProfile;
    [SerializeField] TMP_Text profileName, profileId, profileLevel, profileXp;
    [SerializeField] Slider profileXpBar;
    [SerializeField] TMP_Text[] profileStats;
    [SerializeField] TMP_Text profileStatsHeading;
    [SerializeField] UnityEngine.UI.Image profileAvatar;
    [SerializeField] Sprite[] profileAvatars;
    [SerializeField] Button profileRemoveButton;
    string selectedFriendId;
    int profileVersion;
    int version;
    bool busy;

    public void Open()
    {
        if (popup == null) return;
        if (friendProfile != null) friendProfile.SetActive(false);
        popup.SetActive(true);
        popup.transform.SetAsLastSibling();
        Refresh();
    }

    public void Close()
    {
        version++;
        profileVersion++;
        busy = false;
        addButton.interactable = true;
        popup.SetActive(false);
        if (friendProfile != null) friendProfile.SetActive(false);
    }

    public void Refresh()
    {
        int request = ++version;
        ClearRows();
        playerName.interactable = !previewMode;
        addButton.interactable = !previewMode;
        if (previewMode) { ShowExamples(); return; }
        if (!PlayFabClientAPI.IsClientLoggedIn()) { status.text = "Please sign in to see your friends."; return; }
        status.text = "Loading friends...";
        PlayFabClientAPI.GetFriendsList(new GetFriendsListRequest(), result =>
        {
            if (!Current(request)) return;
            if (result.Friends == null || result.Friends.Count == 0) { status.text = "No friends yet. Add a player by display name."; return; }
            status.text = result.Friends.Count + (result.Friends.Count == 1 ? " friend" : " friends");
            foreach (var friend in result.Friends)
            {
                if (string.IsNullOrEmpty(friend.FriendPlayFabId)) continue;
                var row = Instantiate(rowTemplate, listContent);
                row.name = "Friend_Row";
                row.SetActive(true);
                var label = row.transform.Find("Name").GetComponent<TMP_Text>();
                label.text = !string.IsNullOrWhiteSpace(friend.TitleDisplayName) ? friend.TitleDisplayName : (!string.IsNullOrWhiteSpace(friend.Username) ? friend.Username : friend.FriendPlayFabId);
                var button = row.transform.Find("Remove").GetComponent<Button>();
                string id = friend.FriendPlayFabId;
                button.GetComponentInChildren<TMP_Text>(true).text = "INVITE";
                button.onClick.AddListener(() => Invite(id));
                var rowButton = row.GetComponent<Button>();
                if (rowButton == null) rowButton = row.AddComponent<Button>();
                string displayName = label.text;
                rowButton.onClick.AddListener(() => OpenFriendProfile(id, displayName));
            }
        }, error => { if (Current(request)) status.text = "Could not load friends. Close and try again."; });
    }

    public void Add()
    {
        if (previewMode) return;
        if (busy || !PlayFabClientAPI.IsClientLoggedIn()) return;
        string name = playerName.text.Trim();
        if (string.IsNullOrEmpty(name)) { status.text = "Enter the player's exact display name."; return; }
        busy = true; addButton.interactable = false; status.text = "Adding player...";
        int request = version;
        PlayFabClientAPI.AddFriend(new AddFriendRequest { FriendTitleDisplayName = name }, result =>
        {
            if (!Current(request)) return;
            busy = false; addButton.interactable = true;
            if (!result.Created) { status.text = "Could not add this player. Check the display name."; return; }
            playerName.text = "";
            Refresh();
        }, error =>
        {
            if (!Current(request)) return;
            busy = false; addButton.interactable = true;
            status.text = error.Error == PlayFabErrorCode.UsersAlreadyFriends ? "This player is already in your list." : "Could not add player. Check the display name and try again.";
        });
    }

    void ShowExamples()
    {
        status.text = "SAMPLE FRIENDS • TAP VIEW";
        string[] names = { "Rafi", "Maya", "Nabil", "Asha", "Tanvir" };
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            var row = Instantiate(rowTemplate, listContent);
            row.name = "Sample_Friend_" + names[i];
            row.SetActive(true);
            row.transform.Find("Name").GetComponent<TMP_Text>().text = names[i];
            var button = row.transform.Find("Remove").GetComponent<Button>();
            button.GetComponentInChildren<TMP_Text>(true).text = "INVITE";
            button.onClick.AddListener(() => Invite(null));
            var rowButton = row.GetComponent<Button>();
            if (rowButton == null) rowButton = row.AddComponent<Button>();
            rowButton.onClick.AddListener(() => ShowExampleProfile(index));
        }
    }

    void ShowExampleProfile(int index)
    {
        if (friendProfile == null) return;
        string[] names = { "Rafi", "Maya", "Nabil", "Asha", "Tanvir" };
        int[] levels = { 8, 12, 5, 16, 10 };
        int[][] values = {
            new[] { 36, 9, 42, 8920, 171, 27, 1, 25, 6320 },
            new[] { 68, 18, 83, 15400, 290, 53, 1, 26, 11020 },
            new[] { 14, 2, 10, 3040, 72, 9, 2, 14, 2700 },
            new[] { 105, 31, 140, 24000, 460, 87, 1, 30, 18700 },
            new[] { 52, 12, 65, 11800, 224, 39, 1, 23, 9300 }
        };
        selectedFriendId = null;
        if (profileRemoveButton != null) profileRemoveButton.interactable = false;
        if (profileStatsHeading != null) profileStatsHeading.text = "SAMPLE PLAYER STATS";
        profileName.text = names[index];
        profileId.text = "SAMPLE PLAYER";
        profileLevel.text = levels[index].ToString();
        profileXp.text = "250 / 500";
        profileXpBar.normalizedValue = .5f;
        for (int i = 0; i < profileStats.Length; i++)
            if (profileStats[i] != null) profileStats[i].text = i < values[index].Length ? values[index][i].ToString() + (i == 7 ? "%" : "") : "0";
        friendProfile.SetActive(true);
        friendProfile.transform.SetAsLastSibling();
    }

    void OpenFriendProfile(string id, string displayName)
    {
        if (friendProfile == null) return;
        int request = ++profileVersion;
        selectedFriendId = id;
        if (profileRemoveButton != null) profileRemoveButton.interactable = !busy;
        profileName.text = displayName;
        profileId.text = "#" + id;
        profileLevel.text = "--"; profileXp.text = "Loading..."; profileXpBar.normalizedValue = 0;
        if (profileStatsHeading != null) profileStatsHeading.text = "PLAYER STATS";
        foreach (var text in profileStats) if (text != null) text.text = "--";
        if (profileAvatar != null) profileAvatar.enabled = false;
        friendProfile.SetActive(true); friendProfile.transform.SetAsLastSibling();
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest {
            FunctionName = "getFriendProfile", FunctionParameter = new FriendProfileRequest { playFabId = id }
        }, result => {
            if (!ProfileCurrent(request)) return;
            try {
                string json = result.FunctionResult as string;
                var data = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<FriendProfileResult>(json);
                if (result.Error != null || data == null || data.level < 1 || data.xpTarget < 1) { profileXp.text = "Profile unavailable"; return; }
                if (!string.IsNullOrEmpty(data.name)) profileName.text = data.name;
                profileLevel.text = data.level.ToString(); profileXp.text = data.xp + " / " + data.xpTarget;
                profileXpBar.normalizedValue = Mathf.Clamp01((float)data.xp / data.xpTarget);
                if (profileAvatar != null && profileAvatars != null) foreach (var sprite in profileAvatars)
                    if (sprite != null && sprite.name == data.avatar) { profileAvatar.sprite = sprite; profileAvatar.color = Color.white; profileAvatar.enabled = true; break; }
            } catch (Exception) { profileXp.text = "Profile unavailable"; }
        }, error => { if (ProfileCurrent(request)) profileXp.text = "Profile unavailable"; });
    }
    bool ProfileCurrent(int request) => this != null && friendProfile != null && friendProfile.activeInHierarchy && request == profileVersion;
    public void CloseFriendProfile() { profileVersion++; if (friendProfile != null) friendProfile.SetActive(false); }

    void Invite(string id)
    {
        var rooms = FindObjectOfType<CustomMatchPanel>();
        if (rooms == null) { status.text = "Custom rooms are unavailable."; return; }
        status.text = "Sending invitation...";
        rooms.InviteFriend(id, message => { if (this != null && status != null) status.text = message; });
    }

    public void RemoveSelectedFriend()
    {
        if (previewMode || string.IsNullOrEmpty(selectedFriendId)) return;
        Remove(selectedFriendId);
    }

    void Remove(string id)
    {
        if (busy || !PlayFabClientAPI.IsClientLoggedIn()) return;
        busy = true; addButton.interactable = false;
        if (profileRemoveButton != null) profileRemoveButton.interactable = false;
        if (profileStatsHeading != null) profileStatsHeading.text = "REMOVING...";
        int request = version;
        PlayFabClientAPI.RemoveFriend(new RemoveFriendRequest { FriendPlayFabId = id }, result =>
        {
            if (!Current(request)) return;
            busy = false; addButton.interactable = true; CloseFriendProfile(); Refresh();
        }, error =>
        {
            if (!Current(request)) return;
            busy = false; addButton.interactable = true;
            if (profileRemoveButton != null) profileRemoveButton.interactable = true;
            if (profileStatsHeading != null) profileStatsHeading.text = "COULD NOT REMOVE. TRY AGAIN.";
        });
    }

    void ClearRows()
    {
        foreach (Transform child in listContent) if (child.gameObject != rowTemplate) Destroy(child.gameObject);
    }
    bool Current(int request) => this != null && popup != null && popup.activeInHierarchy && version == request;
}
