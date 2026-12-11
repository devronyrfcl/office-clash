using Fusion;
using UnityEngine;

public enum RoundState : byte
{
    Waiting,
    Countdown,
    Playing,
    Ended
}

public struct MatchResultEntry : INetworkStruct
{
    public NetworkId CharacterId;
    public PlayerRef Player;
    public int Eliminations;
    public int DamageDealt;
    public int Placement;
    public NetworkBool IsBot;
}

//Put this on a scene object with a NetworkObject. The host decides when the round starts and who wins
public class RoundManager : NetworkBehaviour
{
    public static RoundManager Instance { get; private set; }

    //Without a round manager in the scene damage always works
    public static bool CanTakeDamage => Instance == null || Instance.State == RoundState.Playing;

    [SerializeField] int minPlayers = 2;
    [SerializeField] float countdownSeconds = 5f;

    [Networked] public RoundState State { get; set; }
    [Networked] public PlayerRef Winner { get; set; }
    [Networked] public NetworkBool BotWon { get; set; }
    [Networked] public int AliveCount { get; set; }
    [Networked] public int ResultCount { get; set; }
    [Networked] public int MatchDurationSeconds { get; set; }
    [Networked] public NetworkString<_16> MatchId { get; set; }
    [Networked, Capacity(10)] NetworkArray<MatchResultEntry> results { get; }
    [Networked] TickTimer countdownTimer { get; set; }
    [Networked] int playStartTick { get; set; }

    public int MinPlayers => minPlayers;

    //Seconds left until the round starts, 0 outside the countdown
    public float CountdownRemaining => State == RoundState.Countdown ? countdownTimer.RemainingTime(Runner) ?? 0f : 0f;

    //Seconds since the round started
    public float PlayingElapsed => State == RoundState.Playing || State == RoundState.Ended ? Mathf.Max(0f, (Runner.Tick.Raw - playStartTick) * Runner.DeltaTime) : 0f;
    public float RemainingTime => Mathf.Max(0f, MatchDurationSeconds - PlayingElapsed);

    public override void Spawned()
    {
        Instance = this;
#if UNITY_SERVER && ENABLE_PLAYFABSERVER_API
        if (HasStateAuthority && GetComponent<TrustedMatchSettlement>() == null) gameObject.AddComponent<TrustedMatchSettlement>();
#endif

        if (HasStateAuthority)
        {
            State = RoundState.Waiting;
            MatchId = System.Guid.NewGuid().ToString("N").Substring(0, 16);
            MatchDurationSeconds = 180;
            if (Runner.SessionInfo.IsValid && Runner.SessionInfo.Properties != null && Runner.SessionInfo.Properties.TryGetValue("match_minutes", out var minutes))
            {
                int value = (int)minutes;
                if (value == 3 || value == 5 || value == 10) MatchDurationSeconds = value * 60;
            }
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Instance == this)
            Instance = null;
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority)
            return;

        foreach (var player in PlayerHealth.All) EnsureResult(player);
        int playerCount = PlayerHealth.All.Count;

        switch (State)
        {
            case RoundState.Waiting:
#if UNITY_SERVER
                if (DedicatedServerSession.Enabled && !DedicatedServerSession.ReadyToStart) break;
#endif
                if (playerCount >= minPlayers)
                {
                    countdownTimer = TickTimer.CreateFromSeconds(Runner, countdownSeconds);
                    State = RoundState.Countdown;
                }
                break;

            case RoundState.Countdown:
                if (playerCount < minPlayers)
                {
                    countdownTimer = TickTimer.None;
                    State = RoundState.Waiting;
                }
                else if (countdownTimer.Expired(Runner))
                {
                    countdownTimer = TickTimer.None;
                    // Keep random matchmaking from placing new arrivals in an active round.
                    if (Runner.SessionInfo.IsValid)
                        Runner.SessionInfo.IsOpen = false;
                    playStartTick = Runner.Tick.Raw;
                    AliveCount = playerCount;
                    State = RoundState.Playing;
                }
                break;

            case RoundState.Playing:
                UpdatePlaying();
                break;
        }
    }

    int EnsureResult(PlayerHealth player)
    {
        if (player == null || player.Object == null || !player.Object.IsValid) return -1;
        for (int i = 0; i < ResultCount; i++) if (results.Get(i).CharacterId == player.Object.Id) return i;
        if (!HasStateAuthority || ResultCount >= 10) return -1;
        var character = player.GetComponent<NetworkPlayer>();
        int index = ResultCount++;
        results.Set(index, new MatchResultEntry {
            CharacterId = player.Object.Id, Player = player.Object.InputAuthority,
            IsBot = character != null && character.IsBot
        });
        return index;
    }

    int FindAttacker(PlayerRef player, NetworkId characterId)
    {
        for (int i = 0; i < ResultCount; i++)
        {
            var entry = results.Get(i);
            if (characterId.IsValid && entry.CharacterId == characterId) return i;
            if (!characterId.IsValid && player != PlayerRef.None && entry.Player == player) return i;
        }
        return -1;
    }

    public void RecordDamage(PlayerHealth victim, PlayerRef attacker, NetworkId attackerObject, int amount)
    {
        if (!HasStateAuthority || State != RoundState.Playing || amount <= 0) return;
        EnsureResult(victim);
        int index = FindAttacker(attacker, attackerObject);
        if (index < 0 || results.Get(index).CharacterId == victim.Object.Id) return;
        var entry = results.Get(index); entry.DamageDealt += amount; results.Set(index, entry);
    }

    public void RecordElimination(PlayerHealth victim, PlayerRef attacker, NetworkId attackerObject)
    {
        if (!HasStateAuthority || State != RoundState.Playing) return;
        int victimIndex = EnsureResult(victim);
        int stillAlive = 0;
        foreach (var p in PlayerHealth.All) if (p != null && !p.IsEliminated) stillAlive++;
        if (victimIndex >= 0) { var entry = results.Get(victimIndex); entry.Placement = stillAlive + 1; results.Set(victimIndex, entry); }
        int index = FindAttacker(attacker, attackerObject);
        if (index < 0 || index == victimIndex) return;
        var killer = results.Get(index); killer.Eliminations++; results.Set(index, killer);
    }

    public bool TryGetResult(PlayerRef player, out MatchResultEntry result)
    {
        for (int i = 0; i < ResultCount; i++)
        {
            var entry = results.Get(i);
            if (!entry.IsBot && entry.Player == player) { result = entry; return true; }
        }
        result = default;
        return false;
    }

    void UpdatePlaying()
    {
        int alive = 0;
        PlayerHealth lastAlive = null;

        foreach (PlayerHealth player in PlayerHealth.All)
        {
            if (player.IsEliminated)
                continue;

            alive++;
            lastAlive = player;
        }

        AliveCount = alive;

        if (alive > 1 && MatchDurationSeconds > 0 && PlayingElapsed >= MatchDurationSeconds)
        {
            PlayerHealth leader = null;
            int bestHealth = -1;
            bool tied = false;
            foreach (var player in PlayerHealth.All)
            {
                if (player == null || player.IsEliminated) continue;
                if (player.Health > bestHealth) { leader = player; bestHealth = player.Health; tied = false; }
                else if (player.Health == bestHealth) tied = true;
            }
            foreach (var survivor in PlayerHealth.All)
            {
                if (survivor == null || survivor.IsEliminated) continue;
                int placement = 1;
                foreach (var other in PlayerHealth.All)
                    if (other != null && !other.IsEliminated && other.Health > survivor.Health) placement++;
                int survivorIndex = EnsureResult(survivor);
                if (survivorIndex >= 0) { var entry = results.Get(survivorIndex); entry.Placement = placement; results.Set(survivorIndex, entry); }
            }
            if (tied) leader = null;
            Winner = leader != null ? leader.Object.InputAuthority : PlayerRef.None;
            BotWon = leader != null && leader.GetComponent<NetworkPlayer>() != null && leader.GetComponent<NetworkPlayer>().IsBot;
            if (leader != null)
            {
                int index = EnsureResult(leader);
                if (index >= 0) { var entry = results.Get(index); entry.Placement = 1; results.Set(index, entry); }
            }
            State = RoundState.Ended;
            return;
        }

        //Last player standing wins, nobody left means a draw
        if (alive <= 1)
        {
            Winner = lastAlive != null ? lastAlive.Object.InputAuthority : PlayerRef.None;
            BotWon = lastAlive != null && lastAlive.GetComponent<NetworkPlayer>() != null && lastAlive.GetComponent<NetworkPlayer>().IsBot;
            if (lastAlive != null)
            {
                int index = EnsureResult(lastAlive);
                if (index >= 0) { var entry = results.Get(index); entry.Placement = 1; results.Set(index, entry); }
            }
            State = RoundState.Ended;
        }
    }
}
