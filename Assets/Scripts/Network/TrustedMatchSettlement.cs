#if UNITY_SERVER && ENABLE_PLAYFABSERVER_API
using System;
using System.Collections.Generic;
using Fusion;
using PlayFab;
using PlayFab.ServerModels;
using UnityEngine;

// This component only runs in a dedicated-server build with server APIs enabled.
// Photon custom authentication must enforce verified PlayFab IDs before activation.
public class TrustedMatchSettlement : MonoBehaviour
{
    [Serializable] class SettlementArgs
    {
        public string secret, matchId, outcome;
        public int eliminations, damageDealt;
    }

    RoundManager round;
    bool submitted;

    void Awake() { round = GetComponent<RoundManager>(); }

    void Update()
    {
        if (submitted || round == null || round.Object == null || !round.Object.IsValid ||
            !round.HasStateAuthority || round.Runner == null || !round.Runner.IsServer ||
            round.State != RoundState.Ended) return;
        submitted = true;

        if (Environment.GetEnvironmentVariable("OFFICE_CLASH_TRUSTED_MATCH_REPORTING") != "1" ||
            Environment.GetEnvironmentVariable("OFFICE_CLASH_PHOTON_AUTH_ENFORCED") != "1")
        {
            Debug.LogWarning("Trusted match settlement is disabled.");
            return;
        }
        string playfabKey = Environment.GetEnvironmentVariable("OFFICE_CLASH_PLAYFAB_SECRET");
        string settlementSecret = Environment.GetEnvironmentVariable("OFFICE_CLASH_SETTLEMENT_SECRET");
        if (string.IsNullOrEmpty(playfabKey) || string.IsNullOrEmpty(settlementSecret))
        {
            Debug.LogWarning("Trusted match settlement credentials are not configured.");
            return;
        }
        PlayFabSettings.staticSettings.DeveloperSecretKey = playfabKey;
        string matchId = round.MatchId.ToString();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var player in round.Runner.ActivePlayers)
        {
            if (!round.TryGetResult(player, out var stats)) continue;
            string id = round.Runner.GetPlayerUserId(player);
            if (!IsPlayFabId(id) || !seen.Add(id))
            {
                Debug.LogWarning("A match participant has no unique verified PlayFab ID; skipping settlement.");
                continue;
            }
            bool won = !round.BotWon && round.Winner != PlayerRef.None && round.Winner == player;
            var request = new ExecuteCloudScriptServerRequest {
                PlayFabId = id,
                FunctionName = "settleMatchReward",
                GeneratePlayStreamEvent = false,
                FunctionParameter = new SettlementArgs {
                    secret = settlementSecret, matchId = matchId, outcome = won ? "win" : "played",
                    eliminations = stats.Eliminations, damageDealt = stats.DamageDealt
                }
            };
            PlayFabServerAPI.ExecuteCloudScript(request,
                result => { if (result.Error != null) Debug.LogWarning("Match settlement failed; review the server-side reward record."); },
                error => Debug.LogWarning("Match settlement could not be confirmed; do not retry without reconciliation."));
        }
    }

    static bool IsPlayFabId(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 32) return false;
        foreach (char c in value) if (!Uri.IsHexDigit(c)) return false;
        return true;
    }
}
#endif
