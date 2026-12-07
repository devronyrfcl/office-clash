using System;
using System.Collections.Generic;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;

public static class MatchRewards
{
    [Serializable] public class Claim
    {
        public string matchId;
        public bool won;
        public bool entryOnly;
        public int eliminations, damageDealt, placement;
    }
    [Serializable] class QueueData { public List<Claim> claims = new List<Claim>(); }
    [Serializable] public class Response
    {
        public bool ok, uncertain, alreadySettled;
        public int gold, xp;
        public string message;
    }

    const string Prefix = "PendingMatchRewards_";
    static bool sending;
    public static event Action<string, Response> Completed;
    public static event Action<string, Response> EntryCompleted;


    public static void BeginMatch(string matchId)
    {
        string player = PlayerId();
        if (string.IsNullOrEmpty(player) || string.IsNullOrEmpty(matchId)) return;
        var queue = Load(player);
        if (!queue.claims.Exists(item => item != null && item.entryOnly && item.matchId == matchId))
        {
            queue.claims.Insert(0, new Claim { matchId = matchId, entryOnly = true });
            Save(player, queue);
        }
        RetryPending();
    }

    public static void Submit(Claim claim)
    {
        string player = PlayerId();
        if (string.IsNullOrEmpty(player) || claim == null || string.IsNullOrEmpty(claim.matchId)) return;
        BeginMatch(claim.matchId);
        var queue = Load(player);
        if (!queue.claims.Exists(item => item != null && !item.entryOnly && item.matchId == claim.matchId))
        {
            queue.claims.Add(claim);
            Save(player, queue);
        }
        RetryPending();
    }

    public static void RetryPending()
    {
        string player = PlayerId();
        if (sending || string.IsNullOrEmpty(player)) return;
        var queue = Load(player);
        if (queue.claims.Count == 0) return;
        var claim = queue.claims[0];
        if (claim == null || string.IsNullOrEmpty(claim.matchId)) return;
        sending = true;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest {
            FunctionName = claim.entryOnly ? "beginClientMatch" : "claimClientMatch", FunctionParameter = claim
        }, result => {
            sending = false;
            if (PlayerId() != player) return;
            Response response = null;
            try { if (result.Error == null && result.FunctionResult is string json) response = JsonUtility.FromJson<Response>(json); } catch (Exception) { }
            if (response == null) response = new Response { uncertain = true, message = "Reward could not be confirmed." };
            if (response.ok || !response.uncertain)
            {
                var latest = Load(player);
                latest.claims.RemoveAll(item => item != null && item.matchId == claim.matchId && item.entryOnly == claim.entryOnly);
                Save(player, latest);
            }
            if (claim.entryOnly) EntryCompleted?.Invoke(claim.matchId, response);
            else Completed?.Invoke(claim.matchId, response);
            if (response.ok)
            {
                if (!claim.entryOnly && !response.alreadySettled) UIAudio.Reward();
                var stats = UnityEngine.Object.FindObjectOfType<LobbyPlayerStats>();
                if (stats != null && stats.isActiveAndEnabled) stats.Refresh();
                RetryPending();
            }
        }, error => {
            sending = false;
            if (PlayerId() == player)
            {
                var failure = new Response { uncertain = true, message = "Match update could not be confirmed." };
                if (claim.entryOnly) EntryCompleted?.Invoke(claim.matchId, failure);
                else Completed?.Invoke(claim.matchId, failure);
            }
        });
    }

    static string PlayerId()
    {
        return PlayFabClientAPI.IsClientLoggedIn() && PlayFabSettings.staticPlayer != null
            ? PlayFabSettings.staticPlayer.PlayFabId : null;
    }
    static QueueData Load(string player)
    {
        string json = PlayerPrefs.GetString(Prefix + player, "");
        if (string.IsNullOrEmpty(json)) return new QueueData();
        try { var data = JsonUtility.FromJson<QueueData>(json); if (data != null && data.claims != null) return data; }
        catch (Exception) { }
        return new QueueData();
    }
    static void Save(string player, QueueData data)
    {
        if (data.claims.Count == 0) PlayerPrefs.DeleteKey(Prefix + player);
        else PlayerPrefs.SetString(Prefix + player, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }
}
