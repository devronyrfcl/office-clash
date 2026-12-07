// Office Clash - PlayFab legacy CloudScript (merge any other existing handlers before deploying).
// Set DiscordWebhookUrl in PlayFab INTERNAL Title Data; never put webhook secrets in client code.

function discordNotify(message) {
    var result = server.GetTitleInternalData({ Keys: ["DiscordWebhookUrl"] });
    var url = result.Data && result.Data.DiscordWebhookUrl;
    if (!url) {
        log.error("DiscordWebhookUrl is missing from Internal Title Data.");
        return;
    }
    http.request(url, "post", JSON.stringify({ content: message }), "application/json", {});
}

function playerDisplayName() {
    var result = server.GetPlayerProfile({ PlayFabId: currentPlayerId });
    return result.PlayerProfile && result.PlayerProfile.DisplayName || "Unknown Player";
}

// Character ownership lives in the legacy inventory; the catalog controls prices.
// The per-player/item lock prevents simultaneous duplicate debits. If the
// purchase response is uncertain, retain the lock and reconcile via inventory.
var CHARACTER_CATALOG = "Characters";
var CHARACTER_ITEMS = { Barbarian: true, Mage: true, Ranger: true, Rogue: true, Rogue_Hooded: true };
handlers.purchaseCharacter = function (args) {
    var item = args && args.itemId;
    var ticket = args && args.sessionTicket;
    if (!currentPlayerId || !ticket || !item || !Object.prototype.hasOwnProperty.call(CHARACTER_ITEMS, item)) return JSON.stringify({ ok: false, message: "Invalid character purchase." });
    var auth;
    try { auth = server.AuthenticateSessionTicket({ SessionTicket: ticket }); }
    catch (e) { return JSON.stringify({ ok: false, message: "Please sign in again." }); }
    if (!auth || auth.IsSessionTicketExpired || !auth.UserInfo || auth.UserInfo.PlayFabId !== currentPlayerId)
        return JSON.stringify({ ok: false, message: "Please sign in again." });
    var inventory = server.GetUserInventory({ PlayFabId: currentPlayerId });
    var items = inventory.Inventory || [];
    for (var i = 0; i < items.length; i++) if (items[i].ItemId === item && items[i].CatalogVersion === CHARACTER_CATALOG)
        return JSON.stringify({ ok: true, alreadyOwned: true });
    var catalog = server.GetCatalogItems({ CatalogVersion: CHARACTER_CATALOG }).Catalog || [];
    var price = null;
    for (var c = 0; c < catalog.length; c++) if (catalog[c].ItemId === item && catalog[c].VirtualCurrencyPrices) price = catalog[c].VirtualCurrencyPrices.GD;
    if (typeof price !== "number" || price <= 0 || Math.floor(price) !== price) return JSON.stringify({ ok: false, message: "Character price is unavailable." });
    if (!inventory.VirtualCurrency || typeof inventory.VirtualCurrency.GD !== "number") return JSON.stringify({ ok: false, message: "Gold is unavailable." });
    if (inventory.VirtualCurrency.GD < price) return JSON.stringify({ ok: false, message: "Not enough Gold." });
    var lock = "character_" + currentPlayerId + "_" + item;
    try { server.CreateSharedGroup({ SharedGroupId: lock }); }
    catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "This purchase is being checked. Please refresh your character list or contact support." }); }
    var response;
    try {
        var raw = http.request("https://" + script.titleId + ".playfabapi.com/Client/PurchaseItem", "post",
            JSON.stringify({ CatalogVersion: CHARACTER_CATALOG, ItemId: item, VirtualCurrency: "GD", Price: price }),
            "application/json", { "X-Authorization": ticket }, false);
        response = JSON.parse(raw);
    } catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Could not confirm the purchase. Refresh your character list before trying again." }); }
    if (response && response.code === 200 && response.data && response.data.Items && response.data.Items.length)
        return JSON.stringify({ ok: true });
    // A definite client error means no purchase was made; release for retry.
    if (response && response.code >= 400 && response.code < 500) {
        try { server.DeleteSharedGroup({ SharedGroupId: lock }); } catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Purchase could not be completed. Please contact support." }); }
        return JSON.stringify({ ok: false, message: response.error === "InsufficientFunds" ? "Not enough Gold." : "Purchase could not be completed. Please try again." });
    }
    return JSON.stringify({ ok: false, uncertain: true, message: "Could not confirm the purchase. Refresh your character list or contact support." });
};

handlers.newUserRegistered = function (args) {
    discordNotify("Hello, " + playerDisplayName() + ". Welcome to Office Clash. Player ID is: " + currentPlayerId);
};

handlers.newUserWelcome = function (args) {
    discordNotify("Player Logged In: " + playerDisplayName());
};

handlers.validateScore = function (args) {
    var score = args && Number(args.score);
    if (!isFinite(score)) return { valid: false, message: "Invalid score." };
    if (score > 100) discordNotify("Player " + currentPlayerId + " submitted a score above 100.");
    return { valid: score <= 100 };
};

handlers.playerLoggedIn = function (args) {
    discordNotify("Player Logged In: " + currentPlayerId);
};

// Progression and energy defaults. XP awards and energy spending must be performed
// by trusted server-side match logic, not by passing amounts from the game client.
var PROGRESSION_ENERGY_MAX = 60;
var PROGRESSION_ENERGY_RECHARGE_MS = 5 * 60 * 1000;

function xpForNextLevel(level) {
    return 100 + (level - 1) * 50;
}

// Helper for future trusted server-side match rewards. It is not a public handler.
function applyExperience(progress, amount) {
    if (amount < 0 || Math.floor(amount) !== amount) throw "Invalid XP amount";
    progress.xp += amount;
    while (progress.xp >= xpForNextLevel(progress.level)) {
        progress.xp -= xpForNextLevel(progress.level);
        progress.level++;
    }
    return progress;
}

function readInteger(data, key, fallback, minimum) {
    if (!data || !data[key] || data[key].Value === undefined) return fallback;
    var raw = data[key].Value;
    if (!/^\d+$/.test(raw)) throw "Invalid progression data: " + key;
    var value = Number(raw);
    if (!isFinite(value) || value < minimum || Math.floor(value) !== value)
        throw "Invalid progression data: " + key;
    return value;
}

handlers.getProgression = function () {
    if (!currentPlayerId) throw "Player must be signed in";
    var keys = ["Level", "XP", "Energy", "EnergyUpdatedAt"];
    var data = server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: keys }).Data || {};
    var now = Date.now();
    var isNew = !data.Level && !data.XP && !data.Energy && !data.EnergyUpdatedAt;
    if (!isNew && (!data.Level || !data.XP || !data.Energy || !data.EnergyUpdatedAt))
        throw "Incomplete progression data; contact support";

    var level = readInteger(data, "Level", 1, 1);
    var xp = readInteger(data, "XP", 0, 0);
    var energy = readInteger(data, "Energy", PROGRESSION_ENERGY_MAX, 0);
    var updated = readInteger(data, "EnergyUpdatedAt", now, 0);
    if (updated > now) throw "Invalid energy timestamp";

    if (isNew) {
        server.UpdateUserReadOnlyData({ PlayFabId: currentPlayerId, Data: {
            Level: String(level), XP: String(xp), Energy: String(energy), EnergyUpdatedAt: String(updated)
        }});
    }

    // Recharge is calculated from server time; future spending must persist a new baseline.
    var regenerated = Math.floor((now - updated) / PROGRESSION_ENERGY_RECHARGE_MS);
    var currentEnergy = Math.min(PROGRESSION_ENERGY_MAX, energy + regenerated);
    return JSON.stringify({
        level: level, xp: xp, xpTarget: xpForNextLevel(level),
        energy: currentEnergy, energyMax: PROGRESSION_ENERGY_MAX
    });
};

// Rename via the authenticated player's session and charge legacy gold.
// These legacy operations are separate; refund is attempted when the rename fails.
handlers.changeDisplayName = function (args) {
    var newName = args && typeof args.newName === "string" ? args.newName.trim() : "";
    var ticket = args && args.sessionTicket;
    if (!currentPlayerId || !ticket) return JSON.stringify({ ok: false, message: "Please sign in again." });
    if (newName.length < 3 || newName.length > 25)
        return JSON.stringify({ ok: false, message: "Enter a name between 3 and 25 characters." });

    var auth;
    try { auth = server.AuthenticateSessionTicket({ SessionTicket: ticket }); }
    catch (e) { return JSON.stringify({ ok: false, message: "Your session has expired. Please sign in again." }); }
    if (!auth || auth.IsSessionTicketExpired || !auth.UserInfo || auth.UserInfo.PlayFabId !== currentPlayerId)
        return JSON.stringify({ ok: false, message: "Your session has expired. Please sign in again." });
    var existingName = auth.UserInfo.TitleInfo && auth.UserInfo.TitleInfo.DisplayName;
    if (existingName && existingName === newName)
        return JSON.stringify({ ok: false, message: "That is already your display name." });

    var inventory = server.GetUserInventory({ PlayFabId: currentPlayerId });
    if (!inventory.VirtualCurrency || typeof inventory.VirtualCurrency.GD !== "number")
        return JSON.stringify({ ok: false, message: "Gold currency is not configured. Please contact support." });
    if (inventory.VirtualCurrency.GD < 50)
        return JSON.stringify({ ok: false, message: "You need 50 gold to change your name." });

    var debit;
    try { debit = server.SubtractUserVirtualCurrency({ PlayFabId: currentPlayerId, VirtualCurrency: "GD", Amount: 50 }); }
    catch (e) {
        // A timeout may occur after a remote operation was applied. Do not retry automatically.
        return JSON.stringify({ ok: false, uncertain: true, message: "Could not confirm the gold charge. Check your balance before trying again." });
    }
    if (!debit || typeof debit.Balance !== "number")
        return JSON.stringify({ ok: false, uncertain: true, message: "Could not confirm the gold charge. Check your balance before trying again." });

    var response = null;
    if (debit.Balance >= 0) {
        try {
            // No request/response logging: the header contains the player's session ticket.
            var raw = http.request("https://" + script.titleId + ".playfabapi.com/Client/UpdateUserTitleDisplayName", "post",
                JSON.stringify({ DisplayName: newName }), "application/json", { "X-Authorization": ticket }, false);
            response = JSON.parse(raw);
            if (response && response.code === 200 && response.data && response.data.DisplayName === newName)
                return JSON.stringify({ ok: true, displayName: response.data.DisplayName });
        } catch (e) { /* The rename may have succeeded even if its response was lost. */ }
    }

    try {
        server.AddUserVirtualCurrency({ PlayFabId: currentPlayerId, VirtualCurrency: "GD", Amount: 50 });
    } catch (e) {
        return JSON.stringify({ ok: false, uncertain: true, message: "Could not complete or refund this change. Please contact support before retrying." });
    }
    if (debit.Balance < 0) return JSON.stringify({ ok: false, message: "You need 50 gold to change your name." });
    // Refresh the account and balance after this response: an HTTP timeout can leave the name outcome uncertain.
    return JSON.stringify({ ok: false, uncertain: true, message: "The change could not be confirmed. Your gold was refunded; check your name before trying again." });
};

// Daily mission status is read-only. Match counters must only be updated by
// trusted match-result processing; the client cannot advance these objectives.
handlers.getDailyMissions = function () {
    if (!currentPlayerId) throw "Player must be signed in";
    var now = Date.now();
    var dayMs = 24 * 60 * 60 * 1000;
    var config = server.GetTitleData({ Keys: ["MissionMatchTrackingEnabled"] });
    var matchTracking = !!(config.Data && config.Data.MissionMatchTrackingEnabled === "true");
    var matches = 0, wins = 0;
    if (matchTracking) {
        var stats = server.GetPlayerStatistics({ PlayFabId: currentPlayerId, StatisticNames: ["DailyMatchesPlayed", "DailyWins"] });
        var values = stats.Statistics || [];
        for (var i = 0; i < values.length; i++) {
            if (values[i].StatisticName === "DailyMatchesPlayed") matches = Math.max(0, values[i].Value);
            if (values[i].StatisticName === "DailyWins") wins = Math.max(0, values[i].Value);
        }
    }
    return JSON.stringify({
        checkIn: 1,
        matchTracking: matchTracking,
        matches: matches,
        wins: wins,
        resetSeconds: Math.ceil((Math.floor(now / dayMs) * dayMs + dayMs - now) / 1000)
    });
};

// The popup is acknowledged separately after the client displays it. No rewards
// are granted by either handler; reward transactions need their own secure flow.
function dailyPopupState() {
    if (!currentPlayerId) throw "Player must be signed in";
    var now = new Date();
    var today = now.toISOString().slice(0, 10);
    var result = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: ["LoginCalendar", "DailyRewardClaimDate"] });
    var record = result.Data && result.Data.LoginCalendar;
    var state = record && record.Value ? JSON.parse(record.Value) : { lastShown: "" };
    if (!state || typeof state.lastShown !== "string")
        throw "Invalid login calendar data";
    var claimed = !!(result.Data && result.Data.DailyRewardClaimDate && result.Data.DailyRewardClaimDate.Value === today);
    return { today: today, state: state, day: now.getUTCDate(), daysInMonth: new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() + 1, 0)).getUTCDate(), claimed: claimed };
}

handlers.getDailyLoginPopup = function () {
    var current = dailyPopupState();
    var alreadyShown = current.state.lastShown === current.today;
    return JSON.stringify({
        shouldShow: !alreadyShown,
        date: current.today,
        day: current.day,
        daysInMonth: current.daysInMonth,
        claimed: current.claimed
    });
};

handlers.ackDailyLoginPopup = function (args) {
    var current = dailyPopupState();
    if (!args || args.date !== current.today) return JSON.stringify({ ok: false });
    if (current.state.lastShown !== current.today) {
        current.state.lastShown = current.today;
        server.UpdateUserInternalData({ PlayFabId: currentPlayerId, Data: { LoginCalendar: JSON.stringify(current.state) } });
    }
    return JSON.stringify({ ok: true });
};

// Prototype legacy claim: one server-created group is an at-most-once lock per
// player and UTC day. A failure after the lock requires manual reconciliation;
// never automatically retry an uncertain grant. Client Shared Group APIs must
// be denied in the title API policy so players cannot pre-create these locks.
handlers.claimDailyLoginReward = function (args) {
    var current = dailyPopupState();
    if (!args || args.date !== current.today)
        return JSON.stringify({ ok: false, message: "The day changed. Open the calendar again." });
    if (current.claimed) return JSON.stringify({ ok: true, alreadyClaimed: true, message: "Today's reward was already collected." });

    var type = (current.day - 1) % 3;
    var currency = type === 0 ? "GD" : (type === 1 ? "DM" : null);
    var amount = type === 0 ? 100 : (type === 1 ? 5 : 10);
    var energyNow = 0;
    if (currency) {
        var inventory = server.GetUserInventory({ PlayFabId: currentPlayerId });
        if (!inventory.VirtualCurrency || typeof inventory.VirtualCurrency[currency] !== "number")
            return JSON.stringify({ ok: false, message: "Reward currency is not configured. Please contact support." });
        if (inventory.VirtualCurrency[currency] > 2147483647 - amount)
            return JSON.stringify({ ok: false, message: "Your balance is too high to collect this reward." });
    } else {
        var energyData = server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: ["Energy", "EnergyUpdatedAt"] }).Data || {};
        if (!energyData.Energy || !energyData.EnergyUpdatedAt)
            return JSON.stringify({ ok: false, message: "Energy is not ready yet. Return to the lobby and try again." });
        var now = Date.now();
        var energy = readInteger(energyData, "Energy", 0, 0);
        var updated = readInteger(energyData, "EnergyUpdatedAt", now, 0);
        if (updated > now) return JSON.stringify({ ok: false, message: "Energy data is unavailable. Please contact support." });
        energyNow = Math.min(PROGRESSION_ENERGY_MAX, energy + Math.floor((now - updated) / PROGRESSION_ENERGY_RECHARGE_MS));
        if (energyNow + amount > PROGRESSION_ENERGY_MAX)
            return JSON.stringify({ ok: false, message: "You need 10 free energy capacity to collect this reward." });
    }

    var lockId = "OCDaily" + currentPlayerId + current.today.replace(/-/g, "");
    try { server.CreateSharedGroup({ SharedGroupId: lockId }); }
    catch (e) {
        return JSON.stringify({ ok: false, uncertain: true, message: "This claim may already be processing. Check your balance or contact support before trying again." });
    }
    try {
        if (currency) {
            server.AddUserVirtualCurrency({ PlayFabId: currentPlayerId, VirtualCurrency: currency, Amount: amount });
        } else {
            var remaining = (now - updated) % PROGRESSION_ENERGY_RECHARGE_MS;
            var newEnergy = energyNow + amount;
            server.UpdateUserReadOnlyData({ PlayFabId: currentPlayerId, Data: {
                Energy: String(newEnergy),
                EnergyUpdatedAt: String(newEnergy >= PROGRESSION_ENERGY_MAX ? now : now - remaining)
            }});
        }
        server.UpdateUserInternalData({ PlayFabId: currentPlayerId, Data: { DailyRewardClaimDate: current.today } });
        return JSON.stringify({ ok: true, reward: currency || "ENERGY", amount: amount, message: "Reward collected!" });
    } catch (e) {
        return JSON.stringify({ ok: false, uncertain: true, message: "The reward could not be confirmed. Check your balance or contact support before retrying." });
    }
};

// Return only the profile fields needed by the friends UI. Verify membership
// server-side rather than trusting a player ID supplied by the client.
handlers.getFriendProfile = function (args) {
    if (!currentPlayerId || !args || typeof args.playFabId !== "string" || !args.playFabId) throw "Invalid friend";
    var friends = server.GetFriendsList({ PlayFabId: currentPlayerId }).Friends || [];
    var friend = null;
    for (var i = 0; i < friends.length; i++) if (friends[i].FriendPlayFabId === args.playFabId) { friend = friends[i]; break; }
    if (!friend) throw "Player is not in your friends list";
    var data = server.GetUserReadOnlyData({ PlayFabId: args.playFabId, Keys: ["Level", "XP"] }).Data || {};
    var avatarData = server.GetUserData({ PlayFabId: args.playFabId, Keys: ["ProfileAvatar"] }).Data || {};
    var level = readInteger(data, "Level", 1, 1);
    var xp = readInteger(data, "XP", 0, 0);
    return JSON.stringify({ name: friend.TitleDisplayName || friend.Username || "Player", level: level, xp: xp,
        xpTarget: xpForNextLevel(level), avatar: avatarData.ProfileAvatar ? avatarData.ProfileAvatar.Value : "" });
};

// All Energy writers must take this lock. An uncertain operation leaves it in place for support.
function energyLockId() { return "OCEnergyLock" + currentPlayerId; }
function takeEnergyLock() { server.CreateSharedGroup({ SharedGroupId: energyLockId() }); }
function releaseEnergyLock() { server.DeleteSharedGroup({ SharedGroupId: energyLockId() }); }

var originalClaimDailyLoginReward = handlers.claimDailyLoginReward;
handlers.claimDailyLoginReward = function (args) {
    try { takeEnergyLock(); }
    catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "An Energy update is being checked. Please contact support before retrying." }); }
    var response;
    try {
        response = originalClaimDailyLoginReward(args);
        var parsed = typeof response === "string" ? JSON.parse(response) : response;
        if (!parsed || parsed.uncertain) return response;
        releaseEnergyLock();
        return response;
    } catch (e) {
        return JSON.stringify({ ok: false, uncertain: true, message: "The reward could not be confirmed. Contact support before retrying." });
    }
};

var ENERGY_OFFERS = {
    "10": { amount: 10, price: 5 }, "20": { amount: 20, price: 9 },
    "30": { amount: 30, price: 12 }, "40": { amount: 40, price: 16 },
    "60": { amount: 60, price: 20 }
};

handlers.purchaseEnergy = function (args) {
    if (!currentPlayerId || !args || typeof args.requestId !== "string" || !/^[a-f0-9]{32}$/.test(args.requestId) ||
        !Object.prototype.hasOwnProperty.call(ENERGY_OFFERS, String(args.offer)))
        return JSON.stringify({ ok: false, message: "Invalid Energy offer." });
    var offer = ENERGY_OFFERS[String(args.offer)];
    try { takeEnergyLock(); }
    catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "An Energy update is being checked. Contact support before trying again." }); }
    var lockHeld = true;
    function finish(result) {
        if (!result.uncertain && lockHeld) {
            try { releaseEnergyLock(); lockHeld = false; }
            catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "The purchase needs checking. Contact support before retrying." }); }
        }
        return JSON.stringify(result);
    }
    try {
        var data = server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: ["Energy", "EnergyUpdatedAt"] }).Data || {};
        if (!data.Energy || !data.EnergyUpdatedAt)
            return finish({ ok: false, message: "Energy is not ready. Return to the lobby and try again." });
        var now = Date.now();
        var energy = readInteger(data, "Energy", 0, 0);
        var updated = readInteger(data, "EnergyUpdatedAt", now, 0);
        if (updated > now) return finish({ ok: false, message: "Energy data is unavailable." });
        var current = Math.min(PROGRESSION_ENERGY_MAX, energy + Math.floor((now - updated) / PROGRESSION_ENERGY_RECHARGE_MS));
        if (current + offer.amount > PROGRESSION_ENERGY_MAX)
            return finish({ ok: false, message: "Not enough Energy capacity for this pack." });
        var inventory = server.GetUserInventory({ PlayFabId: currentPlayerId });
        if (!inventory.VirtualCurrency || typeof inventory.VirtualCurrency.DM !== "number")
            return finish({ ok: false, message: "Diamonds are unavailable." });
        if (inventory.VirtualCurrency.DM < offer.price)
            return finish({ ok: false, message: "Not enough Diamonds." });
        // This permanent request marker makes repeated request IDs fail closed.
        try { server.CreateSharedGroup({ SharedGroupId: "OCEnergyTxn" + currentPlayerId + args.requestId }); }
        catch (e) { return finish({ ok: false, uncertain: true, message: "This purchase may already be processing. Contact support before retrying." }); }
        var debit;
        try { debit = server.SubtractUserVirtualCurrency({ PlayFabId: currentPlayerId, VirtualCurrency: "DM", Amount: offer.price }); }
        catch (e) { return finish({ ok: false, uncertain: true, message: "The Diamond charge could not be confirmed. Contact support before retrying." }); }
        if (!debit || typeof debit.Balance !== "number" || debit.Balance < 0)
            return finish({ ok: false, uncertain: true, message: "The Diamond charge needs checking. Contact support before retrying." });
        var newEnergy = current + offer.amount;
        var remaining = (now - updated) % PROGRESSION_ENERGY_RECHARGE_MS;
        try { server.UpdateUserReadOnlyData({ PlayFabId: currentPlayerId, Data: {
            Energy: String(newEnergy), EnergyUpdatedAt: String(newEnergy >= PROGRESSION_ENERGY_MAX ? now : now - remaining)
        }}); }
        catch (e) { return finish({ ok: false, uncertain: true, message: "The Energy grant could not be confirmed. Contact support before retrying." }); }
        return finish({ ok: true, energy: newEnergy, energyMax: PROGRESSION_ENERGY_MAX, diamonds: debit.Balance, message: "Energy added." });
    } catch (e) {
        return finish({ ok: false, uncertain: true, message: "The purchase could not be confirmed. Contact support before retrying." });
    }
};

handlers.getEnergyShopAvailability = function () { return JSON.stringify({ available: true }); };

// Development match settlement: the client reports its Fusion result.
// Results are not independently verified and can be forged by modified clients.
// Never retry an uncertain legacy write automatically; reconcile it first.
handlers.claimClientMatch = function (args) {
    if (!currentPlayerId || !args || typeof args.matchId !== "string" || !/^[a-f0-9]{16}$/.test(args.matchId) ||
        typeof args.won !== "boolean" || typeof args.eliminations !== "number" ||
        args.eliminations < 0 || args.eliminations > 200 || Math.floor(args.eliminations) !== args.eliminations ||
        typeof args.damageDealt !== "number" || args.damageDealt < 0 || args.damageDealt > 1000000 ||
        Math.floor(args.damageDealt) !== args.damageDealt ||
        typeof args.placement !== "number" || args.placement < 0 || args.placement > 10 ||
        Math.floor(args.placement) !== args.placement)
        return JSON.stringify({ ok: false, message: "Invalid match result." });

    var key = "MatchReward_" + args.matchId;
    var globalLock = "OCMatchLock" + currentPlayerId;
    var marker = "OCMatch" + currentPlayerId + args.matchId;
    var acquired = false;
    var energyLockHeld = false;
    function finish(value) {
        if (!value.uncertain && energyLockHeld) {
            try { releaseEnergyLock(); energyLockHeld = false; }
            catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Energy update needs checking. Contact support." }); }
        }
        if (!value.uncertain && acquired) {
            try { server.DeleteSharedGroup({ SharedGroupId: globalLock }); acquired = false; }
            catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Reward needs checking. Contact support." }); }
        }
        return JSON.stringify(value);
    }
    function retryLater(message) {
        var release = JSON.parse(finish({ ok: false }));
        if (release.uncertain) return JSON.stringify(release);
        return JSON.stringify({ ok: false, uncertain: true, message: message });
    }
    function readRecord() {
        var data = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: [key] }).Data || {};
        return data[key] && data[key].Value ? JSON.parse(data[key].Value) : null;
    }
    function previous(record) {
        if (record && record.status === "complete")
            return { ok: true, alreadySettled: true, gold: record.gold, xp: record.xp };
        return { ok: false, uncertain: true, message: "This reward needs checking. Contact support." };
    }
    function writeRecord(record, stage) {
        record.status = stage;
        var fields = {}; fields[key] = JSON.stringify(record);
        server.UpdateUserInternalData({ PlayFabId: currentPlayerId, Data: fields });
    }
    try {
        var existing = readRecord();
        if (existing) return JSON.stringify(previous(existing));
        try { server.CreateSharedGroup({ SharedGroupId: globalLock }); acquired = true; }
        catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Another reward is being checked. Contact support." }); }
        existing = readRecord();
        if (existing) return finish(previous(existing));
        var entryKey = "MatchEntry_" + args.matchId;
        var data = server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: ["Level", "XP", "MatchStats", entryKey] }).Data || {};
        if (!data[entryKey] || data[entryKey].Value !== "paid") return retryLater("Match entry has not been confirmed.");
        if (!data.Level || !data.XP) return finish({ ok: false, message: "Player progression is not ready yet." });
        var level = readInteger(data, "Level", 1, 1);
        var xp = readInteger(data, "XP", 0, 0);
        var stats = data.MatchStats && data.MatchStats.Value ? JSON.parse(data.MatchStats.Value) : {};
        function nonnegative(value) { return typeof value === "number" && isFinite(value) && value >= 0 && Math.floor(value) === value ? value : 0; }
        var today = new Date().toISOString().slice(0, 10);
        if (stats.dailyDate !== today) { stats.dailyDate = today; stats.dailyMatches = 0; stats.dailyWins = 0; }
        stats.matches = nonnegative(stats.matches) + 1;
        stats.wins = nonnegative(stats.wins) + (args.won ? 1 : 0);
        stats.eliminations = nonnegative(stats.eliminations) + args.eliminations;
        stats.damage = nonnegative(stats.damage) + args.damageDealt;
        stats.dailyMatches = nonnegative(stats.dailyMatches) + 1;
        stats.dailyWins = nonnegative(stats.dailyWins) + (args.won ? 1 : 0);
        var oldBest = nonnegative(stats.bestPlacement);
        if (args.placement > 0 && (oldBest === 0 || args.placement < oldBest)) stats.bestPlacement = args.placement;
        var xpAward = args.won ? 100 : 50;
        var goldAward = args.won ? 200 : 100;
        xp += xpAward;
        while (xp >= xpForNextLevel(level)) { xp -= xpForNextLevel(level); level++; }
        var inv = server.GetUserInventory({ PlayFabId: currentPlayerId });
        if (!inv.VirtualCurrency || typeof inv.VirtualCurrency.GD !== "number" || inv.VirtualCurrency.GD > 2147483647 - goldAward)
            return finish({ ok: false, message: "Gold balance is unavailable." });
        var leaderboard = server.GetPlayerStatistics({ PlayFabId: currentPlayerId, StatisticNames: ["Wins"] });
        var existingWins = 0;
        var entries = leaderboard.Statistics || [];
        for (var i = 0; i < entries.length; i++) if (entries[i].StatisticName === "Wins") existingWins = nonnegative(entries[i].Value);
        stats.wins = Math.max(stats.wins, existingWins + (args.won ? 1 : 0));
        var record = { matchId: args.matchId, gold: goldAward, xp: xpAward, status: "started",
            nextLevel: level, nextXP: xp, goldBefore: inv.VirtualCurrency.GD, wins: stats.wins };
        try { server.CreateSharedGroup({ SharedGroupId: marker }); }
        catch (e) { return finish({ ok: false, uncertain: true, message: "This match reward needs checking. Contact support." }); }
        writeRecord(record, "started");
        writeRecord(record, "writing_progress");
        server.UpdateUserReadOnlyData({ PlayFabId: currentPlayerId, Data: {
            Level: String(level), XP: String(xp), MatchStats: JSON.stringify(stats)
        } });
        writeRecord(record, "adding_gold");
        var gold = server.AddUserVirtualCurrency({ PlayFabId: currentPlayerId, VirtualCurrency: "GD", Amount: goldAward });
        if (!gold || typeof gold.Balance !== "number") throw "Missing gold balance";
        writeRecord(record, "updating_leaderboard");
        server.UpdatePlayerStatistics({ PlayFabId: currentPlayerId, Statistics: [{ StatisticName: "Wins", Value: stats.wins }] });
        writeRecord(record, "complete");
        return finish({ ok: true, gold: goldAward, xp: xpAward, level: level, currentXP: xp, goldBalance: gold.Balance });
    } catch (e) {
        return finish({ ok: false, uncertain: true, message: "The match reward could not be confirmed. Contact support." });
    }
};

handlers.getMatchRewardStatus = function (args) {
    if (!currentPlayerId || !args || typeof args.matchId !== "string" || !/^[a-f0-9]{16}$/.test(args.matchId))
        return JSON.stringify({ ok: false, message: "Invalid match." });
    var key = "MatchReward_" + args.matchId;
    var result = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: [key] });
    var entry = result && result.Data && result.Data[key];
    if (!entry || !entry.Value) return JSON.stringify({ ok: false, pending: true });
    try {
        var record = JSON.parse(entry.Value);
        if (record.status === "complete") return JSON.stringify({ ok: true, gold: record.gold, xp: record.xp });
    } catch (e) {}
    return JSON.stringify({ ok: false, uncertain: true });
};

handlers.getDailyMissions = function () {
    if (!currentPlayerId) throw "Player must be signed in";
    var now = new Date();
    var today = now.toISOString().slice(0, 10);
    var dayMs = 24 * 60 * 60 * 1000;
    var data = server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: ["MatchStats"] }).Data || {};
    var stats = data.MatchStats && data.MatchStats.Value ? JSON.parse(data.MatchStats.Value) : {};
    return JSON.stringify({
        checkIn: 1, matchTracking: true,
        matches: stats.dailyDate === today ? (stats.dailyMatches || 0) : 0,
        wins: stats.dailyDate === today ? (stats.dailyWins || 0) : 0,
        resetSeconds: Math.ceil((Math.floor(now.getTime() / dayMs) * dayMs + dayMs - now.getTime()) / 1000)
    });
};

var originalDailyMissionStatus = handlers.getDailyMissions;
handlers.getDailyMissions = function () {
    var result = JSON.parse(originalDailyMissionStatus());
    var today = new Date().toISOString().slice(0, 10);
    var data = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: ["DailyMissionClaims"] }).Data || {};
    var claims = data.DailyMissionClaims && data.DailyMissionClaims.Value ? JSON.parse(data.DailyMissionClaims.Value) : {};
    result.date = today;
    result.checkInClaimed = claims.checkin === today;
    result.matchClaimed = claims.match === today;
    result.winClaimed = claims.win === today;
    return JSON.stringify(result);
};

handlers.claimDailyMission = function (args) {
    if (!currentPlayerId || !args || !/^(checkin|match|win)$/.test(args.mission || ""))
        return JSON.stringify({ ok: false, message: "Invalid mission." });
    var mission = args.mission;
    var today = new Date().toISOString().slice(0, 10);
    if (args.date !== today) return JSON.stringify({ ok: false, message: "The day changed. Refresh the missions." });
    var status = JSON.parse(handlers.getDailyMissions());
    if ((mission === "checkin" && status.checkInClaimed) || (mission === "match" && status.matchClaimed) || (mission === "win" && status.winClaimed))
        return JSON.stringify({ ok: true, alreadyClaimed: true, message: "Already collected." });
    if ((mission === "match" && status.matches < 1) || (mission === "win" && status.wins < 1))
        return JSON.stringify({ ok: false, message: "Complete this mission first." });
    var currency = mission === "checkin" ? "GD" : mission === "match" ? "DM" : null;
    var amount = mission === "checkin" ? 50 : mission === "match" ? 3 : 10;
    var energyLock = false, claimLock = false, markerMade = false;
    function done(result) {
        if (!result.uncertain) {
            try {
                if (energyLock) { releaseEnergyLock(); energyLock = false; }
                if (claimLock) { server.DeleteSharedGroup({ SharedGroupId: "OCMissionLock" + currentPlayerId }); claimLock = false; }
            } catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Reward needs checking. Contact support." }); }
        }
        return JSON.stringify(result);
    }
    try {
        try { server.CreateSharedGroup({ SharedGroupId: "OCMissionLock" + currentPlayerId }); claimLock = true; }
        catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Another mission claim is being checked. Try again later." }); }
        status = JSON.parse(handlers.getDailyMissions());
        if ((mission === "checkin" && status.checkInClaimed) || (mission === "match" && status.matchClaimed) || (mission === "win" && status.winClaimed))
            return done({ ok: true, alreadyClaimed: true, message: "Already collected." });
        if (new Date().toISOString().slice(0, 10) !== today)
            return done({ ok: false, message: "The day changed. Refresh the missions." });
        var now = Date.now(), energy = 0, updated = 0;
        if (currency) {
            var inventory = server.GetUserInventory({ PlayFabId: currentPlayerId });
            if (!inventory.VirtualCurrency || typeof inventory.VirtualCurrency[currency] !== "number" || inventory.VirtualCurrency[currency] > 2147483647 - amount)
                return done({ ok: false, message: "Reward balance is unavailable." });
        } else {
            try { takeEnergyLock(); energyLock = true; }
            catch (e) { return done({ ok: false, message: "Energy is being updated. Try again later." }); }
            var data = server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: ["Energy", "EnergyUpdatedAt"] }).Data || {};
            if (!data.Energy || !data.EnergyUpdatedAt) return done({ ok: false, message: "Energy is not ready yet." });
            energy = readInteger(data, "Energy", 0, 0);
            updated = readInteger(data, "EnergyUpdatedAt", now, 0);
            if (updated > now) return done({ ok: false, message: "Energy is unavailable." });
            energy = Math.min(PROGRESSION_ENERGY_MAX, energy + Math.floor((now - updated) / PROGRESSION_ENERGY_RECHARGE_MS));
            if (energy + amount > PROGRESSION_ENERGY_MAX) return done({ ok: false, message: "You need 10 free Energy capacity." });
        }
        try { server.CreateSharedGroup({ SharedGroupId: "OCMission" + currentPlayerId + today.replace(/-/g, "") + mission }); markerMade = true; }
        catch (e) { return done({ ok: false, uncertain: true, message: "This reward needs checking. Contact support." }); }
        if (currency) server.AddUserVirtualCurrency({ PlayFabId: currentPlayerId, VirtualCurrency: currency, Amount: amount });
        else {
            var next = energy + amount;
            var remainder = (now - updated) % PROGRESSION_ENERGY_RECHARGE_MS;
            server.UpdateUserReadOnlyData({ PlayFabId: currentPlayerId, Data: {
                Energy: String(next), EnergyUpdatedAt: String(next >= PROGRESSION_ENERGY_MAX ? now : now - remainder)
            } });
        }
        var saved = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: ["DailyMissionClaims"] }).Data || {};
        var claims = saved.DailyMissionClaims && saved.DailyMissionClaims.Value ? JSON.parse(saved.DailyMissionClaims.Value) : {};
        claims[mission] = today;
        server.UpdateUserInternalData({ PlayFabId: currentPlayerId, Data: { DailyMissionClaims: JSON.stringify(claims) } });
        return done({ ok: true, message: "Reward collected!" });
    } catch (e) {
        return done({ ok: false, uncertain: markerMade, message: markerMade ? "The reward could not be confirmed. Contact support." : "Could not load mission. Try again." });
    }
};


function inboxData(id, other) {
    var key = "Inbox_" + other;
    var data = server.GetUserInternalData({ PlayFabId: id, Keys: ["InboxThreads", key] }).Data || {};
    return {
        threads: data.InboxThreads && data.InboxThreads.Value ? JSON.parse(data.InboxThreads.Value) : [],
        messages: data[key] && data[key].Value ? JSON.parse(data[key].Value) : []
    };
}
function inboxSave(id, other, data) {
    while (data.messages.length > 25) data.messages.shift();
    var index = data.threads.indexOf(other);
    if (index >= 0) data.threads.splice(index, 1);
    data.threads.push(other);
    while (data.threads.length > 50) data.threads.shift();
    var values = { InboxThreads: JSON.stringify(data.threads) };
    values["Inbox_" + other] = JSON.stringify(data.messages);
    server.UpdateUserInternalData({ PlayFabId: id, Data: values });
}
handlers.getFriendInbox = function () {
    if (!currentPlayerId) throw "Sign in required";
    var data = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: ["InboxThreads"] }).Data || {};
    var threads = data.InboxThreads && data.InboxThreads.Value ? JSON.parse(data.InboxThreads.Value) : [];
    var keys = [];
    for (var i = 0; i < threads.length; i++) keys.push("Inbox_" + threads[i]);
    if (!keys.length) return JSON.stringify({ messages: [] });
    var result = server.GetUserInternalData({ PlayFabId: currentPlayerId, Keys: keys }).Data || {};
    var messages = [];
    for (var j = 0; j < keys.length; j++) {
        var entry = result[keys[j]];
        if (entry && entry.Value) messages = messages.concat(JSON.parse(entry.Value));
    }
    messages.sort(function (a, b) { return a.at - b.at; });
    return JSON.stringify({ messages: messages });
};
handlers.sendFriendMessage = function (args) {
    if (!currentPlayerId || !args || typeof args.friendId !== "string" || !/^[A-Fa-f0-9]{1,32}$/.test(args.friendId) ||
        typeof args.id !== "string" || !/^[a-f0-9]{32}$/.test(args.id) || typeof args.body !== "string")
        return JSON.stringify({ ok: false, message: "Invalid message." });
    var body = args.body.trim();
    if (!body || body.length > 120) return JSON.stringify({ ok: false, message: "Messages must be 1–120 characters." });
    if (args.friendId === currentPlayerId) return JSON.stringify({ ok: false, message: "Choose a friend." });
    var friends = server.GetFriendsList({ PlayFabId: currentPlayerId }).Friends || [];
    var friend = null;
    for (var i = 0; i < friends.length; i++) if (friends[i].FriendPlayFabId === args.friendId) { friend = friends[i]; break; }
    if (!friend) return JSON.stringify({ ok: false, message: "Add this player as a friend before messaging." });
    var ids = [currentPlayerId, args.friendId].sort(), locked = [], writing = false;
    try {
        for (var j = 0; j < ids.length; j++) {
            server.CreateSharedGroup({ SharedGroupId: "OCInboxLock" + ids[j] });
            locked.push(ids[j]);
        }
        var sender = inboxData(currentPlayerId, args.friendId), recipient = inboxData(args.friendId, currentPlayerId);
        var existing = null;
        for (var k = 0; k < recipient.messages.length; k++)
            if (recipient.messages[k].id === args.id && recipient.messages[k].from === currentPlayerId) existing = recipient.messages[k];
        if (existing && (existing.to !== args.friendId || existing.body !== body))
            return JSON.stringify({ ok: false, message: "Invalid message request." });
        var profile = server.GetPlayerProfile({ PlayFabId: currentPlayerId });
        var senderName = profile.PlayerProfile && profile.PlayerProfile.DisplayName || "Player";
        var recipientName = friend.TitleDisplayName || friend.Username || "Friend";
        var message = existing || { id: args.id, from: currentPlayerId, to: args.friendId, fromName: senderName,
            toName: recipientName, body: body, at: Date.now() };
        if (!existing) { recipient.messages.push(message); writing = true; inboxSave(args.friendId, currentPlayerId, recipient); }
        var senderHas = false;
        for (var n = 0; n < sender.messages.length; n++) if (sender.messages[n].id === args.id) senderHas = true;
        if (!senderHas) { sender.messages.push(message); writing = true; inboxSave(currentPlayerId, args.friendId, sender); }
        return JSON.stringify({ ok: true });
    } catch (e) {
        return JSON.stringify({ ok: false, uncertain: writing, message: writing ? "Delivery could not be confirmed. Retry this message." : "Inbox is busy or unavailable. Try again." });
    } finally {
        for (var m = locked.length - 1; m >= 0; m--) {
            try { server.DeleteSharedGroup({ SharedGroupId: "OCInboxLock" + locked[m] }); } catch (e) { log.error("Inbox lock could not be released"); }
        }
    }
};

handlers.beginClientMatch = function (args) {
    if (!currentPlayerId || !args || typeof args.matchId !== "string" || !/^[a-f0-9]{16}$/.test(args.matchId))
        return JSON.stringify({ ok: false, message: "Invalid match." });
    var entryKey = "MatchEntry_" + args.matchId;
    function read() {
        return server.GetUserReadOnlyData({ PlayFabId: currentPlayerId, Keys: [entryKey, "Energy", "EnergyUpdatedAt"] }).Data || {};
    }
    var data = read();
    if (data[entryKey] && data[entryKey].Value === "paid") return JSON.stringify({ ok: true });
    try { takeEnergyLock(); }
    catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Energy is being updated. Try again." }); }
    var writing = false;
    function finish(value) {
        try { releaseEnergyLock(); }
        catch (e) { return JSON.stringify({ ok: false, uncertain: true, message: "Energy needs checking." }); }
        return JSON.stringify(value);
    }
    try {
        data = read();
        if (data[entryKey] && data[entryKey].Value === "paid") return finish({ ok: true });
        if (!data.Energy || !data.EnergyUpdatedAt) return finish({ ok: false, uncertain: true, message: "Energy is not ready." });
        var now = Date.now();
        var energy = readInteger(data, "Energy", 0, 0);
        var updated = readInteger(data, "EnergyUpdatedAt", now, 0);
        if (updated > now) return finish({ ok: false, message: "Energy data is unavailable." });
        var current = Math.min(PROGRESSION_ENERGY_MAX, energy + Math.floor((now - updated) / PROGRESSION_ENERGY_RECHARGE_MS));
        if (current < 1) return finish({ ok: false, message: "You need 1 Energy to play." });
        var fields = {
            Energy: String(current - 1),
            EnergyUpdatedAt: String(current >= PROGRESSION_ENERGY_MAX ? now : now - ((now - updated) % PROGRESSION_ENERGY_RECHARGE_MS))
        };
        fields[entryKey] = "paid";
        writing = true;
        server.UpdateUserReadOnlyData({ PlayFabId: currentPlayerId, Data: fields });
        return finish({ ok: true, energy: current - 1 });
    } catch (e) {
        if (writing) {
            try {
                var check = read();
                if (check[entryKey] && check[entryKey].Value === "paid") return finish({ ok: true });
            } catch (ignored) {}
            return JSON.stringify({ ok: false, uncertain: true, message: "Energy charge could not be confirmed." });
        }
        return finish({ ok: false, uncertain: true, message: "Could not check Energy." });
    }
};
