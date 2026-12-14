using System;
using System.Collections.Generic;
using System.Text;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

// Roster data is cosmetic; it never authorizes players, fees, or rewards.
public class CustomRoomRoster : MonoBehaviour
{
    [Serializable] public class Entry { public int player, character; public string name, avatar; }
    [Serializable] class ListData { public Entry[] players; }
    static readonly ReliableKey RosterKey = ReliableKey.FromInts(79, 67, 82, 1);
    readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
    string localName, localAvatar;
    public Entry[] Players { get; private set; } = Array.Empty<Entry>();

    public void Configure(string name, string avatar) { localName = Safe(name, 25); localAvatar = Safe(avatar, 80); }
    public byte[] ConnectionToken() => Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Entry { name = localName, avatar = localAvatar, character = CharacterSelection.Selected }));
    static string Safe(string value, int max) { value = (value ?? "").Trim(); return value.Length > max ? value.Substring(0, max) : value; }

    public void PlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        if (!runner.IsServer) return;
        Entry entry = null;
        if (player == runner.LocalPlayer) entry = new Entry { name = localName, avatar = localAvatar };
        else
        {
            byte[] token = runner.GetPlayerConnectionToken(player);
            if (token != null && token.Length <= 512) try { entry = JsonUtility.FromJson<Entry>(Encoding.UTF8.GetString(token)); } catch (Exception) { }
        }
        if (entry == null) entry = new Entry();
        entry.player = player.PlayerId; entry.name = Safe(entry.name, 25); entry.avatar = Safe(entry.avatar, 80);
        if (string.IsNullOrEmpty(entry.name)) entry.name = "PLAYER " + player.PlayerId;
        entries[player.PlayerId] = entry;
        Broadcast(runner);
    }
    public void PlayerLeft(NetworkRunner runner, PlayerRef player) { if (runner.IsServer && entries.Remove(player.PlayerId)) Broadcast(runner); }
    void Broadcast(NetworkRunner runner)
    {
        Players = new List<Entry>(entries.Values).ToArray();
        byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new ListData { players = Players }));
        foreach (var player in runner.ActivePlayers) if (player != runner.LocalPlayer) runner.SendReliableDataToPlayer(player, RosterKey, bytes);
    }
    public void Receive(NetworkRunner runner, ReliableKey key, ReadOnlySpan<byte> data)
    {
        if (runner.IsServer || !key.Equals(RosterKey) || data.Length > 4096) return;
        try
        {
            var list = JsonUtility.FromJson<ListData>(Encoding.UTF8.GetString(data.ToArray()));
            if (list?.players != null && list.players.Length <= MatchSettings.PlayerCapacity) Players = list.players;
        }
        catch (Exception) { }
    }
}
