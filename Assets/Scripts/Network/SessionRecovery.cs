using System;
using System.Collections;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

// Owns teardown independently of the runner: OnShutdown can destroy that runner during recovery.
public class SessionRecovery : MonoBehaviour
{
    const string MenuScene = "Assets/Scenes/MainMenu.unity";
    const float ShutdownTimeout = 8f;
    static SessionRecovery active;
    static bool quitting;
    public static bool IsRecovering => active != null;
    public static bool IsQuitting => quitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState() { active = null; quitting = false; }

    public static void ApplicationQuitting() { quitting = true; }

    public static void ReturnToLobby(NetworkRunner runner, string title = null, string message = null, bool alreadyShutdown = false)
    {
#if UNITY_SERVER
        Debug.LogWarning("Server session ended: " + message);
        return;
#else
        if (quitting || active != null) return;
        var root = new GameObject("Session Recovery");
        active = root.AddComponent<SessionRecovery>();
        DontDestroyOnLoad(root);
        var flow = runner != null ? runner.GetComponent<MatchReturnToMenu>() : null;
        if (flow != null) flow.ExpectShutdown();
        Lobby.PrepareMatchReturn(title, message);
        TouchInput.Reset();
        foreach (var menu in FindObjectsByType<MainMenuController>(FindObjectsInactive.Include)) menu.PrepareForNetworkReturn();
        foreach (var pause in FindObjectsByType<MatchPauseMenu>(FindObjectsInactive.Include)) pause.Close();
        foreach (var loading in FindObjectsByType<MatchLoadingScreen>(FindObjectsInactive.Include)) loading.Cancel();
        active.StartCoroutine(active.Recover(runner, alreadyShutdown));
#endif
    }

    IEnumerator Recover(NetworkRunner runner, bool alreadyShutdown)
    {
        // Never call Shutdown recursively from a Fusion connection/shutdown callback.
        yield return null;
        Task shutdown = null;
        if (runner != null && !alreadyShutdown && !runner.IsShutdown)
        {
            try { shutdown = runner.Shutdown(false); }
            catch (Exception exception) { Debug.LogWarning("Session cleanup: " + exception.Message); }
        }
        float deadline = Time.realtimeSinceStartup + ShutdownTimeout;
        while (shutdown != null && !shutdown.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
        if (shutdown != null)
        {
            if (shutdown.IsFaulted) Debug.LogWarning("Session cleanup: " + shutdown.Exception.GetBaseException().Message);
            else if (!shutdown.IsCompleted) shutdown.ContinueWith(task => { var observed = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }
        if (runner != null) Destroy(runner.gameObject);
        NetworkPlayer.Local = null;
        TouchInput.Reset();
        yield return null;
        // A scene-load callback may have created another persistent overlay while shutdown ran.
        foreach (var loading in FindObjectsByType<MatchLoadingScreen>(FindObjectsInactive.Include)) loading.Cancel();
        // Reload even if already in MainMenu to discard stale custom-room/loading state.
        var load = SceneManager.LoadSceneAsync(MenuScene, LoadSceneMode.Single);
        if (load != null) yield return load;
        yield return null;
        Destroy(gameObject);
    }

    void OnDestroy() { if (active == this) active = null; }
    void OnApplicationQuit() { quitting = true; }
}
