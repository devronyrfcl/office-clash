using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using Fusion.Photon.Realtime;
using PlayFab;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenuController : MonoBehaviour
{
    [SerializeField] NetworkRunner runnerPrefab;
    [SerializeField] Button quickMatchButton;
    [SerializeField] TMP_Text statusText;
    [SerializeField] GameObject matchLoadingPopup;
    [SerializeField] GameObject waitingPopup;
    [SerializeField] TMP_Text waitingText;
    [SerializeField] string officeScenePath = "Assets/Scenes/Office.unity";
    [SerializeField] Button mapSelectionButton;
    [SerializeField] TMP_Text mapSelectionText;
    int selectedMap;
    const string MapPreference = "SelectedMatchMap";
    public string SelectedMapName => GameMaps.Names[selectedMap];
    public int RoomMapIndex => InCustomRoom
        ? (runner.SessionInfo.Properties != null && runner.SessionInfo.Properties.TryGetValue("match_map", out var map) ? GameMaps.Validate((int)map) : 0)
        : selectedMap;
    public string RoomMapName => GameMaps.Names[RoomMapIndex];
    [SerializeField] int maxPlayers = MatchSettings.PlayerCapacity;
    [SerializeField] float matchmakingWaitSeconds = 20f;
    [Tooltip("Enable after configuring PlayFab custom authentication in Photon and the PlayFab Photon add-on.")]
    [SerializeField] bool usePlayFabPhotonAuthentication;
    [Tooltip("Join only dedicated servers; never create a player-hosted room.")]
    [SerializeField] bool useDedicatedServer;
    [Tooltip("Enable only after deploying and validating the custom-room CloudScript handlers.")]
    [SerializeField] bool customMatchesEnabled;
    float joinedAt;
    NetworkRunner runner;
    bool connecting, joined, startingMatch;
    bool customRoom;
    int attempt;

    void Awake()
    {
        maxPlayers = Mathf.Clamp(maxPlayers, 1, MatchSettings.PlayerCapacity);
        selectedMap = GameMaps.Validate(PlayerPrefs.GetInt(MapPreference, 0));
        UpdateSelectedMap();
        if (mapSelectionButton != null) mapSelectionButton.onClick.AddListener(NextMap);
        quickMatchButton.onClick.AddListener(QuickMatch);
        if (waitingPopup != null) waitingPopup.SetActive(false);
    }
    void OnDestroy()
    {
        if (quickMatchButton != null) quickMatchButton.onClick.RemoveListener(QuickMatch);
        if (mapSelectionButton != null) mapSelectionButton.onClick.RemoveListener(NextMap);
    }
    public void NextMap()
    {
        if (connecting) return;
        selectedMap = (selectedMap + 1) % GameMaps.ScenePaths.Length;
        PlayerPrefs.SetInt(MapPreference, selectedMap);
        PlayerPrefs.Save();
        UpdateSelectedMap();
    }
    void UpdateSelectedMap()
    {
        officeScenePath = GameMaps.ScenePaths[selectedMap];
        if (mapSelectionText != null) mapSelectionText.text = "MAP: " + SelectedMapName.ToUpperInvariant() + "  >";
    }


    [Serializable] class MatchEnergyStatus { public int energy; public int energyMax; }

    async Task<string> CheckMatchEnergy()
    {
        if (!PlayFabClientAPI.IsClientLoggedIn()) return "Please sign in before playing.";
        var completion = new TaskCompletionSource<ExecuteCloudScriptResult>();
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "getProgression" },
            result => completion.TrySetResult(result),
            error => completion.TrySetResult(null));
        if (await Task.WhenAny(completion.Task, Task.Delay(15000)) != completion.Task)
            return "The server did not respond. Check your internet connection and try again.";
        var result = await completion.Task;
        if (result == null || result.Error != null) return "Could not check Energy. Please try again.";
        try
        {
            var data = JsonUtility.FromJson<MatchEnergyStatus>(result.FunctionResult as string);
            if (data == null || data.energyMax <= 0) return "Could not check Energy. Please try again.";
            return data.energy < 1 ? "You need at least 1 Energy to play a match." : null;
        }
        catch (Exception) { return "Could not check Energy. Please try again."; }
    }

    public async void QuickMatch()
    {
        if (connecting || SessionRecovery.IsRecovering) return;
        if (!CharacterSelection.Ready) { CharacterSelection.Refresh(); ShowConnectionError("Loading your characters. Please try again in a moment."); return; }
        int sceneIndex = SceneUtility.GetBuildIndexByScenePath(officeScenePath);
        if (runnerPrefab == null || sceneIndex < 0 || waitingPopup == null || matchLoadingPopup == null)
        { ShowConnectionError("Unable to start a match. Check the game setup."); return; }
        int thisAttempt = ++attempt;
        connecting = true; joined = false; startingMatch = false;
        quickMatchButton.interactable = false;
        waitingPopup.SetActive(true); waitingPopup.transform.SetAsLastSibling();
        if (waitingText != null) waitingText.text = "CONNECTING...";
        NetworkRunner created = null;
        string connectionError = "Could not connect to a match. Please try again.";
        try
        {
            var energyError = await CheckMatchEnergy();
            if (this == null || thisAttempt != attempt) return;
            if (energyError != null) { connectionError = energyError; throw new InvalidOperationException(energyError); }
            var auth = (usePlayFabPhotonAuthentication || useDedicatedServer) ? await PlayFabPhotonAuthentication.RequestAsync() : null;
            if (this == null || thisAttempt != attempt) return;
            created = Instantiate(runnerPrefab);
            runner = created;
            created.name = "Network Runner";
            DontDestroyOnLoad(created.gameObject);
            created.ProvideInput = true;
            if (created.GetComponent<MatchReturnToMenu>() == null) created.gameObject.AddComponent<MatchReturnToMenu>();
            var spawner = created.GetComponent<Spawner>();
            if (spawner == null) throw new InvalidOperationException("Runner prefab is missing its Spawner.");
            spawner.WaitForMatchScene();
            var existing = created.GetComponent<NetworkSceneManagerDefault>();
            if (existing != null) throw new InvalidOperationException("Runner prefab already has a scene manager.");
            var sceneManager = created.gameObject.AddComponent<MatchSceneManager>();
            sceneManager.Configure(matchLoadingPopup, sceneIndex);
            var result = await created.StartGame(new StartGameArgs
            {
                GameMode = useDedicatedServer ? GameMode.Client : GameMode.AutoHostOrClient, Address = NetAddress.Any(), SessionName = null,
                PlayerCount = maxPlayers, CustomLobbyName = "OfficeQuickMatchV4_5P_Map" + selectedMap,
                SessionProperties = new Dictionary<string, SessionProperty> { { "match_map", selectedMap } },
                SceneManager = sceneManager, AuthValues = auth, ConnectionToken = CharacterSelection.CreateToken(),
                EnableClientSessionCreation = useDedicatedServer ? false : (bool?)null
            });
            if (this == null || thisAttempt != attempt) return;
            if (result.Ok) { joinedAt = Time.realtimeSinceStartup; joined = true; return; }
            connectionError = NetworkFailureMessages.ForShutdown(result.ShutdownReason, false);
            Debug.LogWarning($"Quick Match failed: {result.ShutdownReason}");
        }
        catch (Exception exception) { Debug.LogWarning("Could not join match: " + exception.Message); }
        if (this == null || thisAttempt != attempt) return;
        if (created != null)
        {
            var flow = created.GetComponent<MatchReturnToMenu>();
            if (flow != null) flow.ConnectionError(connectionError);
            else SessionRecovery.ReturnToLobby(created, "Could not join match", connectionError);
            return;
        }
        runner = null; connecting = false; quickMatchButton.interactable = true; waitingPopup.SetActive(false);
        ShowConnectionError(connectionError);
    }

    void Update()
    {
        if (SessionRecovery.IsRecovering) return;
        if (mapSelectionButton != null) mapSelectionButton.interactable = !connecting;
        if (!connecting || !joined || startingMatch) return;
        if (runner == null || !runner.IsRunning)
        {
            SessionRecovery.ReturnToLobby(runner, NetworkFailureMessages.LostTitle, "Disconnected while finding a match. Please try again.");
            return;
        }
        if (customRoom) return;
        int count = 0; foreach (var player in runner.ActivePlayers) count++;
        float secondsLeft = Mathf.Max(0f, matchmakingWaitSeconds - (Time.realtimeSinceStartup - joinedAt));
        if (waitingText != null)
            waitingText.text = "WAITING FOR PLAYERS\n" + count + " / " + maxPlayers +
                "\nEST. START: " + Mathf.CeilToInt(secondsLeft) + "s";
        if (runner.IsSceneAuthority && (count >= maxPlayers || secondsLeft <= 0f))
        {
            startingMatch = true;
            var spawner = runner.GetComponent<Spawner>();
            if (spawner != null) spawner.FillWithBotsOnMatchLoad(maxPlayers);
            runner.SessionInfo.IsOpen = false;
            try { runner.LoadScene(SceneRef.FromIndex(SceneUtility.GetBuildIndexByScenePath(officeScenePath)), LoadSceneMode.Single); }
            catch (Exception exception)
            {
                Debug.LogWarning("Could not load match: " + exception.Message);
                SessionRecovery.ReturnToLobby(runner, "Match loading failed", "Could not load the selected map. Please try again.");
            }
        }
    }

    [Serializable] class FeeRequest { public string operationId; }
    [Serializable] class FeeResponse { public bool ok, uncertain; public string message; }

    public bool InCustomRoom => customRoom && joined && runner != null && runner.IsRunning;
    public bool CustomMatchesAvailable => customMatchesEnabled;
    public bool IsCustomHost => InCustomRoom && runner.IsServer;
    public NetworkRunner CustomRunner => InCustomRoom ? runner : null;

    public async Task<string> CreateCustomRoom(int minutes, bool bots)
    {
        if (!customMatchesEnabled) return "Custom matches are not available yet.";
        if (minutes != 3 && minutes != 5 && minutes != 10) return "Invalid match time.";
        string playerId = PlayFabSettings.staticPlayer.PlayFabId;
        string pendingKey = "CustomRoomPendingFee_" + playerId;
        if (string.IsNullOrEmpty(playerId)) return "Please sign in first.";
        if (PlayerPrefs.HasKey(pendingKey)) return "A previous room payment could not be confirmed. Check your balance and contact support before creating another room.";
        string room = "OC-" + Guid.NewGuid().ToString("N");
        string error = await ConnectCustomRoom(room, null, true, minutes, bots);
        if (error != null) return error;
        try
        {
            // Persist before sending: a closed app or lost response must not trigger a new debit.
            PlayerPrefs.SetString(pendingKey, room.Substring(3)); PlayerPrefs.Save();
            var completion = new TaskCompletionSource<ExecuteCloudScriptResult>();
            PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "payCustomRoomFee", FunctionParameter = new FeeRequest { operationId = room.Substring(3) } },
                response => completion.TrySetResult(response), failure => completion.TrySetException(new Exception("Could not confirm the Gold charge. Check your balance before trying again.")));
            var response = await completion.Task;
            var fee = response.Error == null ? JsonUtility.FromJson<FeeResponse>(response.FunctionResult as string) : null;
            if (fee == null || !fee.ok) { if (fee != null && !fee.uncertain) { PlayerPrefs.DeleteKey(pendingKey); PlayerPrefs.Save(); } string message = fee != null ? fee.message : "Could not confirm the room payment. Check your balance and contact support before retrying."; await LeaveCustomRoom(); return message; }
            if (!InCustomRoom || !runner.IsServer) { await LeaveCustomRoom(); return "Room disconnected after payment. Check your balance and contact support before retrying."; }
            runner.SessionInfo.IsOpen = true;
            PlayerPrefs.DeleteKey(pendingKey); PlayerPrefs.Save();
            return null;
        }
        catch (Exception) { await LeaveCustomRoom(); return "Could not confirm the Gold charge. Check your balance before trying again."; }
    }

    public Task<string> JoinCustomRoom(string room, string region) => customMatchesEnabled ? ConnectCustomRoom(room, region, false, 0, false) : Task.FromResult("Custom matches are not available yet.");

    async Task<string> ConnectCustomRoom(string room, string region, bool host, int minutes, bool bots)
    {
        if (connecting || SessionRecovery.IsRecovering) return "Leave your current match first.";
        int sceneIndex = SceneUtility.GetBuildIndexByScenePath(officeScenePath);
        if (runnerPrefab == null || sceneIndex < 0 || matchLoadingPopup == null) return "Match setup is unavailable.";
        int thisAttempt = ++attempt;
        connecting = true; customRoom = true; joined = false; startingMatch = false;
        if (quickMatchButton != null) quickMatchButton.interactable = false;
        NetworkRunner created = null;
        try
        {
            var energyError = await CheckMatchEnergy();
            if (this == null || thisAttempt != attempt) return "Connection cancelled.";
            if (energyError != null) { runner = null; connecting = joined = customRoom = false; if (quickMatchButton != null) quickMatchButton.interactable = true; return energyError; }
            var auth = await PlayFabPhotonAuthentication.RequestAsync();
            if (this == null || thisAttempt != attempt) return "Connection cancelled.";
            created = Instantiate(runnerPrefab); runner = created; created.name = "Custom Room Runner";
            DontDestroyOnLoad(created.gameObject); created.ProvideInput = true;
            if (created.GetComponent<MatchReturnToMenu>() == null) created.gameObject.AddComponent<MatchReturnToMenu>();
            var stats = FindObjectOfType<LobbyPlayerStats>(); var picker = FindObjectOfType<ProfileAvatarPicker>();
            var roster = created.gameObject.AddComponent<CustomRoomRoster>();
            roster.Configure(stats != null ? stats.PlayerName : "Player", picker != null && picker.CurrentAvatar != null ? picker.CurrentAvatar.name : "");
            var spawner = created.GetComponent<Spawner>();
            if (spawner == null) throw new InvalidOperationException("Missing match spawner.");
            spawner.WaitForMatchScene();
            if (created.GetComponent<NetworkSceneManagerDefault>() != null) throw new InvalidOperationException("Duplicate scene manager.");
            var sceneManager = created.gameObject.AddComponent<MatchSceneManager>(); sceneManager.Configure(matchLoadingPopup, sceneIndex);
            var appSettings = PhotonAppSettings.Global.AppSettings.GetCopy();
            if (!string.IsNullOrWhiteSpace(region)) appSettings.FixedRegion = region;
            var result = await created.StartGame(new StartGameArgs {
                GameMode = host ? GameMode.Host : GameMode.Client, SessionName = room, Address = NetAddress.Any(),
                PlayerCount = maxPlayers, CustomLobbyName = "OfficeCustomRoomsV2_5P", IsVisible = false, IsOpen = host ? false : (bool?)null,
                EnableClientSessionCreation = false, AuthValues = auth, SceneManager = sceneManager, CustomPhotonAppSettings = appSettings, ConnectionToken = roster.ConnectionToken(),
                SessionProperties = host ? new Dictionary<string, SessionProperty> { { "match_minutes", minutes }, { "match_bots", bots }, { "match_map", selectedMap } } : null
            });
            if (this == null || thisAttempt != attempt) return "Connection cancelled.";
            if (result.Ok) { joined = true; joinedAt = Time.realtimeSinceStartup; return null; }
            created.GetComponent<MatchReturnToMenu>()?.StartFailed(result.ShutdownReason);
        }
        catch (Exception ex) { Debug.LogWarning("Custom room connection failed: " + ex.Message); }
        if (created != null && !SessionRecovery.IsRecovering)
            SessionRecovery.ReturnToLobby(created, "Could not join room", "Could not connect to the room. It may be closed, full, or unavailable in that region.");
        if (thisAttempt == attempt) { runner = null; connecting = joined = customRoom = false; if (quickMatchButton != null) quickMatchButton.interactable = true; }
        return "Could not connect to the room. It may be closed, full, or unavailable in that region.";
    }

    public bool StartCustomMatch()
    {
        if (!IsCustomHost || startingMatch) return false;
        int count = 0; foreach (var player in runner.ActivePlayers) count++;
        bool bots = runner.SessionInfo.Properties.TryGetValue("match_bots", out var setting) && (bool)setting;
        if (count < 2 && !bots) return false;
        startingMatch = true;
        if (bots) runner.GetComponent<Spawner>().FillWithBotsOnMatchLoad(maxPlayers);
        runner.SessionInfo.IsOpen = false;
        try
        {
            runner.LoadScene(SceneRef.FromIndex(GameMaps.BuildIndex(RoomMapIndex)), LoadSceneMode.Single);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Could not load custom match: " + exception.Message);
            SessionRecovery.ReturnToLobby(runner, "Match loading failed", "Could not load the selected map. Please try again.");
            return false;
        }
    }

    public async Task LeaveCustomRoom()
    {
        ++attempt; customRoom = connecting = joined = startingMatch = false;
        if (quickMatchButton != null) quickMatchButton.interactable = true;
        var old = runner; runner = null;
        if (old != null) { old.GetComponent<MatchReturnToMenu>()?.ExpectShutdown(); try { if (!old.IsShutdown) await old.Shutdown(); } catch (Exception e) { Debug.LogWarning(e.Message); } if (old != null) Destroy(old.gameObject); }
    }

    public async void CancelMatchmaking()
    {
        if (!connecting || startingMatch) return;
        ++attempt; connecting = false; joined = false;
        quickMatchButton.interactable = true; statusText.text = "BATTLE";
        if (waitingPopup != null) waitingPopup.SetActive(false);
        var old = runner; runner = null;
        if (old != null) { old.GetComponent<MatchReturnToMenu>()?.ExpectShutdown(); try { await old.Shutdown(); } catch (Exception e) { Debug.LogWarning(e.Message); } if (old != null) Destroy(old.gameObject); }
    }

    public void PrepareForNetworkReturn()
    {
        ++attempt;
        connecting = joined = startingMatch = customRoom = false;
        runner = null;
        if (quickMatchButton != null) quickMatchButton.interactable = false;
        if (waitingPopup != null) waitingPopup.SetActive(false);
        if (statusText != null) statusText.text = "BATTLE";
    }
    void ShowConnectionError(string message)
    {
        if (statusText != null) statusText.text = "BATTLE";
        var lobby = FindObjectOfType<Lobby>();
        if (lobby != null) lobby.ShowMatchError(message); else Debug.LogWarning(message);
    }
}
