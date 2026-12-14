#if UNITY_SERVER
using System;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.SceneManagement;

// Runs only in a dedicated server build launched with OFFICE_CLASH_DEDICATED_SERVER=1.
public class DedicatedServerSession : MonoBehaviour
{
    NetworkRunner runner;
    Spawner spawner;
    int capacity;
    float firstPlayerAt = -1f;
    bool sessionReady;
    float endedAt = -1f;
    public static bool Enabled { get; private set; }
    public static bool ReadyToStart { get; private set; }

    public async void StartServer(NetworkRunner networkRunner, int maxPlayers)
    {
        Enabled = true;
        ReadyToStart = false;
        runner = networkRunner;
        capacity = Mathf.Clamp(maxPlayers, 2, MatchSettings.PlayerCapacity);
        spawner = runner.GetComponent<Spawner>();
        string account = Environment.GetEnvironmentVariable("OFFICE_CLASH_SERVER_CUSTOM_ID");
        if (spawner == null || string.IsNullOrWhiteSpace(account))
        {
            Debug.LogError("Dedicated server requires a Spawner and a configured server PlayFab account.");
            return;
        }
        try
        {
            var login = new TaskCompletionSource<bool>();
            PlayFabClientAPI.LoginWithCustomID(new LoginWithCustomIDRequest {
                CustomId = account, CreateAccount = false
            }, result => login.TrySetResult(true), error =>
                login.TrySetException(new InvalidOperationException("Server PlayFab login failed.")));
            await login.Task;
            var auth = await PlayFabPhotonAuthentication.RequestAsync();
            if (this == null || runner == null) return;
            var sceneManager = runner.GetComponent<NetworkSceneManagerDefault>();
            if (sceneManager == null) sceneManager = runner.gameObject.AddComponent<NetworkSceneManagerDefault>();
            runner.ProvideInput = false;
            int index = SceneUtility.GetBuildIndexByScenePath("Assets/Scenes/Office.unity");
            if (index < 0) throw new InvalidOperationException("Office scene is absent from server build.");
            var started = await runner.StartGame(new StartGameArgs {
                GameMode = GameMode.Server, Address = NetAddress.Any(),
                PlayerCount = capacity, CustomLobbyName = "OfficeQuickMatchV2",
                Scene = SceneRef.FromIndex(index), SceneManager = sceneManager, AuthValues = auth
            });
            if (!started.Ok)
                throw new InvalidOperationException("Dedicated Fusion session could not start: " + started.ShutdownReason);
            sessionReady = true;
            Debug.Log("Dedicated Fusion session ready.");
        }
        catch (Exception exception)
        {
            Debug.LogError("Dedicated server startup failed: " + exception.Message);
        }
    }

    void Update()
    {
        if (!sessionReady || runner == null || !runner.IsRunning) return;
        if (ReadyToStart)
        {
            var round = RoundManager.Instance;
            if (round != null && round.State == RoundState.Ended)
            {
                if (endedAt < 0f) endedAt = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - endedAt >= 30f) Application.Quit();
            }
            return;
        }
        int players = 0;
        foreach (var player in runner.ActivePlayers) players++;
        if (players == 0) { firstPlayerAt = -1f; return; }
        if (firstPlayerAt < 0) firstPlayerAt = Time.realtimeSinceStartup;
        if (players < capacity && Time.realtimeSinceStartup - firstPlayerAt < 20f) return;
        runner.SessionInfo.IsOpen = false;
        spawner.SpawnDedicatedBots(Mathf.Max(0, capacity - players));
        ReadyToStart = true;
    }

    void OnDestroy() { Enabled = false; ReadyToStart = false; }
}
#endif
