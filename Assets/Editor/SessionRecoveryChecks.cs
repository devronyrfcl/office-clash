using System;
using Fusion;
using Fusion.Sockets;
using UnityEditor;
using UnityEngine;

public static class SessionRecoveryChecks
{
    [MenuItem("Office Clash/Validation/Check Session Recovery")]
    public static void Run()
    {
        if (EditorApplication.isPlaying || SessionRecovery.IsRecovering)
            throw new InvalidOperationException("Run these checks in Edit mode with no recovery in progress.");
        int messages = 0;
        foreach (ShutdownReason reason in Enum.GetValues(typeof(ShutdownReason)))
        {
            Require(!string.IsNullOrWhiteSpace(NetworkFailureMessages.ForShutdown(reason, false)), "Missing startup failure message");
            Require(!string.IsNullOrWhiteSpace(NetworkFailureMessages.ForShutdown(reason, true)), "Missing disconnect message");
            messages += 2;
        }
        Require(NetworkFailureMessages.ForShutdown(ShutdownReason.HostMigration, true) == NetworkFailureMessages.HostLeft, "Host departure message");
        Require(NetworkFailureMessages.ForDisconnect(NetDisconnectReason.ByRemote) == NetworkFailureMessages.HostLeft, "Remote shutdown message");
        Require(NetworkFailureMessages.ForDisconnect(NetDisconnectReason.Timeout) == NetworkFailureMessages.LostConnection, "Connection timeout message");
        Require(NetworkFailureMessages.ForShutdown(ShutdownReason.ConnectionTimeout, false) != NetworkFailureMessages.ForShutdown(ShutdownReason.ConnectionTimeout, true), "Startup and connected timeout messages must differ");
        Require(NetworkFailureMessages.ForConnectFailure(NetConnectFailedReason.ServerFull).Contains("full"), "Full-room message");

        var root = new GameObject("Temporary Session Recovery Check");
        root.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var runner = root.AddComponent<NetworkRunner>();
            var flow = root.AddComponent<MatchReturnToMenu>();
            var callbacks = root.AddComponent<Spawner>();
            Require(!flow.IsLeaving, "Fresh runner must allow recovery");
            // An intentional Cancel/Leave marks the session before Fusion emits its callbacks.
            flow.ExpectShutdown();
            Require(flow.IsLeaving, "Intentional exit not marked");
            callbacks.OnConnectFailed(runner, default, NetConnectFailedReason.Timeout);
            callbacks.OnDisconnectedFromServer(runner, NetDisconnectReason.ByRemote);
            callbacks.OnHostMigration(runner, default);
            callbacks.OnShutdown(runner, ShutdownReason.Error);
            callbacks.OnShutdown(runner, ShutdownReason.Ok);
            flow.ConnectionError("Late connection error");
            Require(!SessionRecovery.IsRecovering, "Intentional exit callbacks must not create a recovery or an error popup");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }

        Debug.Log("Session recovery checks passed: " + messages + " shutdown messages, host/timeout/full-room distinctions and six late callbacks suppressed after intentional exit. No session started.");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
