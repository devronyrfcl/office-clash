using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using System;

public class Spawner : SimulationBehaviour, INetworkRunnerCallbacks
{
    
    [SerializeField] NetworkPlayer networkPlayerPrefab;
    [SerializeField] NetworkPlayer[] characterPrefabs;

    [SerializeField] float fallbackSpawnRadius = 3f;
    bool waitForOffice;
    readonly HashSet<PlayerRef> spawnedPlayers = new HashSet<PlayerRef>();
    readonly Dictionary<PlayerRef, int> playerSpawnSlots = new Dictionary<PlayerRef, int>();
    readonly HashSet<int> botSpawnSlots = new HashSet<int>();
    int botFillTarget;
    public void FillWithBotsOnMatchLoad(int playerCapacity) { botFillTarget = Mathf.Clamp(playerCapacity, 0, MatchSettings.PlayerCapacity); }
    public void WaitForMatchScene() { waitForOffice = true; }
    
    public void OnConnectedToServer(NetworkRunner runner)
    {
        GetComponent<MatchReturnToMenu>()?.MarkConnected();
    }

    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
    {
        GetComponent<MatchReturnToMenu>()?.ConnectionFailed(reason);
    }

    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
    {
    }

    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data)
    {
    }

    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
    {
        GetComponent<MatchReturnToMenu>()?.Disconnected(reason);
    }

    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken)
    {
        GetComponent<MatchReturnToMenu>()?.HostLeft();
    }

    public void OnInput(NetworkRunner runner, NetworkInput input)
    {
        if(NetworkPlayer.Local != null)
            input.Set(NetworkPlayer.Local.GetNetworkInput());
            
        
    }

    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input)
    {
    }

    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player)
    {
    }

    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player)
    {
    }

    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        var roster = GetComponent<CustomRoomRoster>(); if (roster != null) roster.PlayerJoined(runner, player);
        if (runner.IsServer && !waitForOffice) SpawnPlayer(runner, player);
    }

    void SpawnPlayer(NetworkRunner runner, PlayerRef player)
    {
        if (!spawnedPlayers.Add(player)) return;
        GetSpawnPose(player, out Vector3 position, out Quaternion rotation);
        int index = player == runner.LocalPlayer ? CharacterSelection.Selected : CharacterSelection.FromToken(runner.GetPlayerConnectionToken(player));
        var prefab = characterPrefabs != null && index < characterPrefabs.Length && characterPrefabs[index] != null ? characterPrefabs[index] : networkPlayerPrefab;
        runner.Spawn(prefab, position, rotation, player);
    }

    //Each player gets their own spawn point, without any the players are spread in a circle
    void GetSpawnPose(PlayerRef player, out Vector3 position, out Quaternion rotation)
    {
        int slot;
        if (!playerSpawnSlots.TryGetValue(player, out slot))
        {
            slot = -1;
            for (int candidate = 0; candidate < SpawnPoint.Count; candidate++)
            {
                if (playerSpawnSlots.ContainsValue(candidate) || botSpawnSlots.Contains(candidate)) continue;
                slot = candidate;
                playerSpawnSlots[player] = candidate;
                break;
            }
        }
        Transform spawnPoint = slot >= 0 ? SpawnPoint.Get(slot) : null;

        if(spawnPoint != null)
        {
            position = spawnPoint.position;
            rotation = spawnPoint.rotation;
            return;
        }

        float angle = player.PlayerId * 36f;

        position = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * fallbackSpawnRadius;
        rotation = Quaternion.LookRotation(-position.normalized, Vector3.up);
    }

    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
    {
        var roster = GetComponent<CustomRoomRoster>(); if (roster != null) roster.PlayerLeft(runner, player);
        spawnedPlayers.Remove(player);
        playerSpawnSlots.Remove(player);
    }

    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
    {
        var roster = GetComponent<CustomRoomRoster>(); if (roster != null) roster.Receive(runner, key, data);
    }

    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress)
    {
    }

    public void OnSceneLoadDone(NetworkRunner runner)
    {
        if (!waitForOffice || !GameMaps.IsGameplayScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path)) return;
        waitForOffice = false;
        if (runner.IsServer)
        {
            int humans = 0;
            foreach (var player in runner.ActivePlayers) { SpawnPlayer(runner, player); humans++; }
            SpawnBots(runner, Mathf.Max(0, botFillTarget - humans));
        }
    }

#if UNITY_SERVER
    public void SpawnDedicatedBots(int count)
    {
        var runner = GetComponent<NetworkRunner>();
        if (runner != null && runner.IsServer) SpawnBots(runner, count);
    }
#endif

    void SpawnBots(NetworkRunner runner, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int slot = -1;
            for (int candidate = 0; candidate < SpawnPoint.Count; candidate++)
                if (!playerSpawnSlots.ContainsValue(candidate) && !botSpawnSlots.Contains(candidate)) { slot = candidate; break; }
            Transform point = slot >= 0 ? SpawnPoint.Get(slot) : null;
            if (slot >= 0) botSpawnSlots.Add(slot);
            Vector3 position = point != null ? point.position : Quaternion.Euler(0, i * 36f, 0) * Vector3.forward * fallbackSpawnRadius;
            Quaternion rotation = point != null ? point.rotation : Quaternion.LookRotation(-position.normalized, Vector3.up);
            runner.Spawn(networkPlayerPrefab, position, rotation, PlayerRef.None,
                (spawnRunner, obj) => obj.GetComponent<NetworkPlayer>().SetAsBot());
        }
    }

    public void OnSceneLoadStart(NetworkRunner runner)
    {
    }

    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList)
    {
    }

    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
    {
        var flow = GetComponent<MatchReturnToMenu>();
        if (flow != null) flow.NetworkShutdown(shutdownReason);
    }

    public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message)
    {
    }
}
