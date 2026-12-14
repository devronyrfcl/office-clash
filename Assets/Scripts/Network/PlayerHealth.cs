using System.Collections.Generic;
using Fusion;
using UnityEngine;

public class PlayerHealth : NetworkBehaviour
{
    static readonly List<PlayerHealth> allPlayers = new List<PlayerHealth>();

    public static IReadOnlyList<PlayerHealth> All => allPlayers;

    public static PlayerHealth Local { get; private set; }

    [SerializeField] int maxHealth = 100;
    [SerializeField] int heavyHitSoundDamage = 20;

    //How long an eliminated body lies around before it is removed
    [SerializeField] float despawnDelay = 5f;

    public int MaxHealth => maxHealth;

    [Networked] public int Health { get; set; }
    [Networked] public NetworkBool IsEliminated { get; set; }

    //Last player that hurt us, used to credit eliminations
    [Networked] public PlayerRef LastAttacker { get; set; }
    [Networked] public NetworkId LastAttackerObject { get; set; }
    [Networked] uint HitSequence { get; set; }
    [Networked] Vector3 HitPosition { get; set; }
    [Networked] Vector3 HitNormal { get; set; }
    [Networked] NetworkBool HeavyHit { get; set; }
    [Networked] int HitDamage { get; set; }

    [Networked] TickTimer invulnerableTimer { get; set; }
    [Networked] TickTimer despawnTimer { get; set; }

    NetworkPlayer networkPlayer;
    PlayerHitFeedback hitFeedback;
    uint previousRenderedHitSequence;

    //Briefly protected from being knocked down again after getting up
    public bool IsInvulnerable => !invulnerableTimer.ExpiredOrNotRunning(Runner);

    void Awake()
    {
        networkPlayer = GetComponent<NetworkPlayer>();
        hitFeedback = GetComponent<PlayerHitFeedback>();
        if (hitFeedback == null) hitFeedback = gameObject.AddComponent<PlayerHitFeedback>();
    }

    public override void Spawned()
    {
        allPlayers.Add(this);

        if (Object.HasInputAuthority)
            Local = this;

        if (HasStateAuthority)
            Health = maxHealth;
        previousRenderedHitSequence = HitSequence;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        allPlayers.Remove(this);

        if (Local == this)
            Local = null;
    }

    public override void Render()
    {
        if (Object == null || !Object.IsValid) return;
        if (HitSequence != previousRenderedHitSequence)
        {
            HitEffects.Play(HitPosition, HitNormal, HeavyHit);
            hitFeedback.Play(HeavyHit, Object.HasInputAuthority && (networkPlayer == null || !networkPlayer.IsBot),
                HitDamage / (float)Mathf.Max(1, maxHealth));
        }
        previousRenderedHitSequence = HitSequence;
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority)
            return;

        if (IsEliminated && despawnTimer.Expired(Runner))
        {
            despawnTimer = TickTimer.None;
            Runner.Despawn(Object);
        }
    }

    //Host only. Returns true when the damage was applied
    public bool ApplyDamage(float amount, PlayerRef attacker, bool ignoreRoundState = false, bool clearAttacker = false, NetworkId attackerObject = default,
        Vector3? hitPosition = null, Vector3? hitNormal = null)
    {
        if (!HasStateAuthority || IsEliminated)
            return false;

        if (!ignoreRoundState && !RoundManager.CanTakeDamage)
            return false;

        int damage = Mathf.Max(1, Mathf.RoundToInt(amount));

        int previousHealth = Health;
        Health = Mathf.Max(0, Health - damage);
        if (Health < previousHealth)
        {
            HitPosition = hitPosition ?? transform.position + Vector3.up * .9f;
            HitNormal = hitNormal ?? Vector3.up;
            HeavyHit = previousHealth - Health >= heavyHitSoundDamage;
            HitDamage = previousHealth - Health;
            HitSequence++;
            byte soundIndex = (byte)(damage >= heavyHitSoundDamage ? Random.Range(12, 22) : Random.Range(0, 12));
            RPC_PlayHitFeedback(soundIndex, hitPosition ?? transform.position + Vector3.up * .9f, hitNormal ?? Vector3.up);
        }

        if (clearAttacker || attacker != PlayerRef.None || attackerObject.IsValid)
        {
            LastAttacker = attacker;
            LastAttackerObject = attackerObject;
        }
        if (RoundManager.Instance != null)
            RoundManager.Instance.RecordDamage(this, attacker, attackerObject, previousHealth - Health);

        if (Health == 0)
            Eliminate();

        return true;
    }


    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    void RPC_PlayHitFeedback(byte soundIndex, Vector3 position, Vector3 normal)
    {
        if (AudioManager.Instance == null) return;
        string sound;
        if (soundIndex < 4)
            sound = "punch_slap_whack_hit_" + (soundIndex + 1).ToString("00");
        else if (soundIndex < 12)
            sound = "punch_general_body_impact_" + (soundIndex - 3).ToString("00");
        else
            sound = "punch_low_deep_impact_" + (soundIndex - 11).ToString("00");

        if (Object.HasInputAuthority && (networkPlayer == null || !networkPlayer.IsBot))
            AudioManager.Instance.PlaySFX(sound);
        else
            AudioManager.Instance.PlaySFXAt(sound, position);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_GiveUp()
    {
        if (!HasStateAuthority || IsEliminated) return;
        Health = 0;
        LastAttacker = PlayerRef.None;
        LastAttackerObject = default;
        Eliminate();
    }

    public void Heal(int amount)
    {
        if (!HasStateAuthority || IsEliminated)
            return;

        Health = Mathf.Min(maxHealth, Health + amount);
    }

    public void StartInvulnerability(float seconds)
    {
        if (!HasStateAuthority)
            return;

        invulnerableTimer = TickTimer.CreateFromSeconds(Runner, seconds);
    }

    void Eliminate()
    {
        IsEliminated = true;
        if (RoundManager.Instance != null)
            RoundManager.Instance.RecordElimination(this, LastAttacker, LastAttackerObject);
        despawnTimer = TickTimer.CreateFromSeconds(Runner, despawnDelay);

        if (networkPlayer != null)
            networkPlayer.OnEliminated();

        Utils.DebugLog($"Player {Object.InputAuthority} eliminated by {LastAttacker}");
    }
}
