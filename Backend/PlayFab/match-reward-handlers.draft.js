// Draft settlement handler for a trusted, authenticated match service.
// Do not enable until the service validates PlayFab identities and owns result generation.
// Legacy currency and data APIs are separate operations; uncertain grants need reconciliation.
handlers.settleMatchReward = function (args) {
    var config = server.GetTitleInternalData({ Keys: ["MatchRewardsEnabled", "MatchSettlementSecret"] });
    var settings = config && config.Data || {};
    if (settings.MatchRewardsEnabled !== "true" || !settings.MatchSettlementSecret)
        return JSON.stringify({ ok: false, message: "Match rewards are unavailable." });
    if (!args || typeof args.secret !== "string" || args.secret !== settings.MatchSettlementSecret ||
        typeof args.matchId !== "string" || !/^[a-f0-9]{16}$/.test(args.matchId) ||
        !currentPlayerId || (args.outcome !== "win" && args.outcome !== "played") ||
        typeof args.eliminations !== "number" || args.eliminations < 0 || args.eliminations > 200 || Math.floor(args.eliminations) !== args.eliminations ||
        typeof args.damageDealt !== "number" || args.damageDealt < 0 || args.damageDealt > 1000000 || Math.floor(args.damageDealt) !== args.damageDealt)
        return JSON.stringify({ ok: false, message: "Invalid match settlement." });

    var matchId = args.matchId;
    var transactionKey = "MatchReward_" + matchId;
    var marker = "OCMR" + currentPlayerId + matchId;
    var progressionLock = "OCXP" + currentPlayerId;
    var state = { matchId: matchId, outcome: args.outcome, gold: args.outcome === "win" ? 200 : 100,
                  xp: args.outcome === "win" ? 100 : 50, eliminations: args.eliminations, damageDealt: args.damageDealt, status: "started" };
    var lockHeld = false;
    function release() { if (lockHeld) { server.DeleteSharedGroup({ SharedGroupId: progressionLock }); lockHeld = false; } }
    function record(status) {
        state.status = status;
        var data = {}; data[transactionKey] = JSON.stringify(state);
        server.UpdateUserInternalData({ PlayFabId: currentPlayerId, Data: data });
    }
    try {
        var existing = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: [transactionKey] });
        var recordValue = existing && existing.Data && existing.Data[transactionKey];
        if (recordValue && recordValue.Value) {
            var prior = JSON.parse(recordValue.Value);
            if (prior.status === "complete") return JSON.stringify({ ok: true, alreadySettled: true, gold: prior.gold, xp: prior.xp });
            return JSON.stringify({ ok: false, uncertain: true, message: "This reward requires reconciliation." });
        }
        try { server.CreateSharedGroup({ SharedGroupId: progressionLock }); lockHeld = true; }
        catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "A progression update requires reconciliation." }); }
        var progress = server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: ["Level", "XP"] }).Data || {};
        if (!progress.Level || !progress.XP) { release(); return JSON.stringify({ ok: false, message: "Progression is not initialized." }); }
        var level = readInteger(progress, "Level", 1, 1);
        var xp = readInteger(progress, "XP", 0, 0);
        var inv = server.GetUserInventory({ PlayFabId: currentPlayerId });
        if (!inv.VirtualCurrency || typeof inv.VirtualCurrency.GD !== "number" || inv.VirtualCurrency.GD > 2147483647 - state.gold) {
            release(); return JSON.stringify({ ok: false, message: "Gold balance is unavailable." });
        }
        // The persistent marker survives successful settlement and prevents duplicate grants.
        try { server.CreateSharedGroup({ SharedGroupId: marker }); }
        catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "This match reward requires reconciliation." }); }
        record("started");
        xp += state.xp;
        while (xp >= xpForNextLevel(level)) { xp -= xpForNextLevel(level); level++; }
        record("writing_progress");
        server.UpdateUserReadOnlyData({ PlayFabId: currentPlayerId, Data: { Level: String(level), XP: String(xp) } });
        record("adding_gold");
        var gold = server.AddUserVirtualCurrency({ PlayFabId: currentPlayerId, VirtualCurrency: "GD", Amount: state.gold });
        if (!gold || typeof gold.Balance !== "number") throw "Gold result unavailable";
        record("updating_statistics");
        var names = ["MatchesPlayed", "Wins", "Eliminations", "DamageDealt", "DailyMatchesPlayed", "DailyWins"];
        var oldStats = server.GetPlayerStatistics({ PlayFabId: currentPlayerId, StatisticNames: names }).Statistics || [];
        var values = {};
        for (var i = 0; i < oldStats.length; i++) values[oldStats[i].StatisticName] = oldStats[i].Value;
        var increments = [1, args.outcome === "win" ? 1 : 0, args.eliminations, args.damageDealt, 1, args.outcome === "win" ? 1 : 0];
        var writes = [];
        for (var j = 0; j < names.length; j++) {
            var next = (values[names[j]] || 0) + increments[j];
            if (next > 2147483647) throw "Statistic overflow";
            writes.push({ StatisticName: names[j], Value: next });
        }
        server.UpdatePlayerStatistics({ PlayFabId: currentPlayerId, Statistics: writes });
        record("complete");
        release();
        return JSON.stringify({ ok: true, gold: state.gold, xp: state.xp, level: level, currentXP: xp, goldBalance: gold.Balance });
    } catch (e) {
        return JSON.stringify({ ok: false, uncertain: true, message: "This match reward could not be confirmed and needs reconciliation." });
    }
};

// Players can read the outcome only; this endpoint never grants rewards.
handlers.getMatchRewardStatus = function (args) {
    if (!currentPlayerId || !args || typeof args.matchId !== "string" || !/^[a-f0-9]{16}$/.test(args.matchId))
        return JSON.stringify({ ok: false, message: "Invalid match." });
    var key = "MatchReward_" + args.matchId;
    var result = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: [key] });
    var entry = result && result.Data && result.Data[key];
    if (!entry || !entry.Value) return JSON.stringify({ ok: false, pending: true });
    try {
        var state = JSON.parse(entry.Value);
        if (state.status === "complete") return JSON.stringify({ ok: true, gold: state.gold, xp: state.xp });
        return JSON.stringify({ ok: false, uncertain: true });
    } catch (e) { return JSON.stringify({ ok: false, uncertain: true }); }
};
