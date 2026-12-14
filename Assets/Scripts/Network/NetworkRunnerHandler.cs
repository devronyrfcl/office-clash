using UnityEngine;
using Fusion;
using Fusion.Sockets;
using System.Threading.Tasks;
using System;
using UnityEngine.SceneManagement;
using System.Linq;

public class NetworkRunnerHandler : MonoBehaviour
{
    [SerializeField] private NetworkRunner networkRunnerPrefab;
    private NetworkRunner networkRunner;

    [Header("Session")]
    [SerializeField] private GameMode gameMode = GameMode.AutoHostOrClient;

    //Leave empty to join any open match (quick match), or set a name to join a specific room
    [SerializeField] private string sessionName = "";

    [SerializeField] private int maxPlayers = MatchSettings.PlayerCapacity;


    void Awake()
    {
        maxPlayers = Mathf.Clamp(maxPlayers, 1, MatchSettings.PlayerCapacity);
        networkRunner = FindObjectOfType<NetworkRunner>();
    }


    void Start()
    {
        if (SessionRecovery.IsRecovering) return;
#if UNITY_SERVER
        if (Environment.GetEnvironmentVariable("OFFICE_CLASH_DEDICATED_SERVER") == "1")
        {
            if (networkRunner != null && (networkRunner.IsRunning || networkRunner.IsStarting)) return;
            if (networkRunner == null) networkRunner = Instantiate(networkRunnerPrefab);
            DontDestroyOnLoad(networkRunner.gameObject);
            var dedicated = networkRunner.gameObject.AddComponent<DedicatedServerSession>();
            dedicated.StartServer(networkRunner, maxPlayers);
            return;
        }
#endif
        // A runner started from MainMenu persists while Fusion loads this scene.
        if (networkRunner != null && (networkRunner.IsRunning || networkRunner.IsStarting))
            return;

        if (networkRunner == null)
        {
            networkRunner = Instantiate(networkRunnerPrefab);
            networkRunner.name = "Network Runner";
        }
        // Fusion may reload Office while joining; the runner must survive that load.
        DontDestroyOnLoad(networkRunner.gameObject);

        if (networkRunner.GetComponent<MatchReturnToMenu>() == null)
            networkRunner.gameObject.AddComponent<MatchReturnToMenu>();
        StartSession();
    }

    async void StartSession()
    {
        string session = string.IsNullOrWhiteSpace(sessionName) ? null : sessionName;

        Utils.DebugLog($"Starting {gameMode} in session {session ?? "(quick match)"}");

        var created = networkRunner;
        try
        {
            StartGameResult result = await InitializeNetworkRunner(created, gameMode, session, NetAddress.Any(), SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex), null);
            if (this == null || SessionRecovery.IsRecovering || created == null) return;
            if (result.Ok) Utils.DebugLog($"Joined session {created.SessionInfo.Name} as {created.GameMode}");
            else created.GetComponent<MatchReturnToMenu>()?.StartFailed(result.ShutdownReason);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Could not start match: " + exception.Message);
            if (created != null) created.GetComponent<MatchReturnToMenu>()?.ConnectionError("Could not start the match. Please try again.");
        }
    }

    INetworkSceneManager GetSceneManager(NetworkRunner runner)
    {
        var sceneManager = runner.GetComponents(typeof(MonoBehaviour)).OfType<INetworkSceneManager>().FirstOrDefault();

        if (sceneManager == null)
        {
            sceneManager = runner.gameObject.AddComponent<NetworkSceneManagerDefault>();
        }
        return sceneManager;
    }

    protected virtual Task<StartGameResult> InitializeNetworkRunner(NetworkRunner networkRunner, GameMode gameMode, string sessionName, NetAddress address, SceneRef scene, Action<NetworkRunner> initialized)
    {
        INetworkSceneManager sceneManager = GetSceneManager(networkRunner);

        networkRunner.ProvideInput = true;

        return networkRunner.StartGame(new StartGameArgs
        {
            GameMode = gameMode,
            Address = address,
            Scene = scene,
            SessionName = sessionName,
            PlayerCount = maxPlayers,
            CustomLobbyName = "OurLobbyID",
            SceneManager = sceneManager,
        });
    }
}
