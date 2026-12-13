using System.Collections;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

[DisallowMultipleComponent]
public class BoxingCombat : NetworkBehaviour
{
    [SerializeField] int punchDamage = 25;
    [SerializeField] int throwDamage = 40;
    [SerializeField] float reach = 1.8f;
    [SerializeField] float maximumHoldSeconds = 3f;
    [SerializeField] Sprite gloveIcon;
    [Networked] public NetworkBool Equipped { get; set; }
    [Networked] public NetworkBool Spent { get; set; }
    [Networked] public NetworkId HeldBy { get; set; }
    [Networked] public NetworkId HeldTarget { get; set; }
    [Networked] Vector3 AttackDirection { get; set; }
    [Networked] byte AttackHand { get; set; }
    [Networked] TickTimer actionTimer { get; set; }
    [Networked] TickTimer impactTimer { get; set; }
    [Networked] TickTimer holdTimer { get; set; }
    [Networked] NetworkBool punchPending { get; set; }

    NetworkPlayer player;
    PlayerHealth health;
    ConfigurableJoint carryJoint;
    readonly List<CollisionPair> collisionPairs = new List<CollisionPair>();
    readonly Transform[] gloves = new Transform[2];
    readonly Vector3[] gloveOrigins = new Vector3[2];
    int swingingHand = -1;
    float swingSign;
    Coroutine collisionRestore;
    bool carryingArms;
    readonly float[] carryingSigns = new float[2];
    struct CollisionPair { public Collider first, second; }

    public Sprite Icon => gloveIcon;
    public bool IsHeld => HeldBy.IsValid;
    public bool CanEquip => Object != null && Object.IsValid && HasStateAuthority && !Equipped && !IsHeld &&
        health != null && !health.IsEliminated && player.IsActiveRagdoll &&
        (RoundManager.Instance == null || RoundManager.Instance.State != RoundState.Ended);

    void Awake()
    {
        player = GetComponent<NetworkPlayer>();
        health = GetComponent<PlayerHealth>();
    }

    public void Equip()
    {
        if (!CanEquip) return;
        player.DropItemsForBoxing();
        Equipped = true;
        Spent = false;
        RPC_PlaySound(false);
    }

    public bool TickCombat(NetworkButtons buttons, NetworkButtons pressed)
    {
        if (!HasStateAuthority) return false;
        if (HeldBy.IsValid && (!Runner.TryFindObject(HeldBy, out var holder) ||
            holder.GetComponent<BoxingCombat>() == null || holder.GetComponent<BoxingCombat>().HeldTarget != Object.Id))
            HeldBy = default;
        if (health.IsEliminated || !player.IsActiveRagdoll)
        {
            ReleaseTarget();
            StopSwing();
            if (health.IsEliminated) { Equipped = false; Spent = false; }
            if (Spent) FinishUse();
            return Equipped || IsHeld;
        }
        if (IsHeld) return true;
        if (!Equipped)
        {
            if (!pressed.IsSet(InputButton.Grab)) return false;
            BoxingPickup best = null;
            float distance = 2.25f;
            foreach (var pickup in BoxingPickup.All)
            {
                if (pickup == null || pickup.Object == null || !pickup.Object.IsValid || pickup.Runner != Runner) continue;
                float candidate = (pickup.transform.position - transform.position).sqrMagnitude;
                if (candidate >= distance || !ClearPath(pickup.transform.position + Vector3.up * .3f, null)) continue;
                distance = candidate; best = pickup;
            }
            return best != null && best.TryClaim(this);
        }
        if (!RoundManager.CanTakeDamage)
        {
            ReleaseTarget();
            StopSwing();
            if (Spent) FinishUse();
            return true;
        }
        if (HeldTarget.IsValid)
        {
            if (!TryTarget(out var victim) || victim.health.IsEliminated || carryJoint == null || holdTimer.ExpiredOrNotRunning(Runner))
            {
                ReleaseTarget();
                FinishUse();
            }
            else if (pressed.IsSet(InputButton.Grab)) { ReleaseTarget(); FinishUse(); }
            else if (AttackPressed(pressed)) ThrowTarget(victim);
            else if (carryJoint != null)
            {
                carryJoint.connectedAnchor = CarryPosition();
                for (int i = 0; i < 2; i++)
                    if (player.Hands[i].Arm != null) player.Hands[i].Arm.SetSwingAngle(Vector3.Cross(Vector3.up, Forward()), carryingSigns[i] * 45f);
            }
            return true;
        }
        if (Spent)
        {
            UpdatePunch();
            if (actionTimer.ExpiredOrNotRunning(Runner)) FinishUse();
            return true;
        }
        if (pressed.IsSet(InputButton.Grab)) GrabTarget();
        else if (AttackPressed(pressed)) Punch(pressed);
        return true;
    }

    static bool AttackPressed(NetworkButtons pressed) => pressed.IsSet(InputButton.Throw) ||
        pressed.IsSet(InputButton.ThrowLeft) || pressed.IsSet(InputButton.ThrowSecond);

    Vector3 Forward()
    {
        var direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        return direction.sqrMagnitude > .001f ? direction.normalized : Vector3.forward;
    }

    BoxingCombat FindOpponent(Vector3? attackDirection = null)
    {
        BoxingCombat best = null;
        float distance = reach * reach;
        foreach (var candidate in PlayerHealth.All)
        {
            if (candidate == null || candidate == health || candidate.Object == null || !candidate.Object.IsValid ||
                candidate.Runner != Runner || !candidate.HasStateAuthority || candidate.IsEliminated || candidate.IsInvulnerable) continue;
            var combat = candidate.GetComponent<BoxingCombat>();
            if (combat == null || combat.IsHeld || combat.HeldTarget.IsValid) continue;
            if (Mathf.Abs(candidate.transform.position.y - transform.position.y) > reach) continue;
            Vector3 delta = Vector3.ProjectOnPlane(candidate.transform.position - transform.position, Vector3.up);
            float square = delta.sqrMagnitude;
            if (square >= distance || (square > .001f && Vector3.Dot(attackDirection ?? Forward(), delta.normalized) < .35f)) continue;
            if (!ClearPath(candidate.transform.position + Vector3.up * .7f, candidate.gameObject)) continue;
            best = combat; distance = square;
        }
        return best;
    }

    bool ClearPath(Vector3 destination, GameObject target)
    {
        Vector3 origin = transform.position + Vector3.up * .7f;
        Vector3 direction = destination - origin;
        float distance = direction.magnitude;
        if (distance < .01f) return true;
        foreach (var hit in Physics.RaycastAll(origin, direction / distance, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            var owner = hit.collider.GetComponentInParent<NetworkPlayer>();
            if (owner == player || (target != null && hit.collider.transform.IsChildOf(target.transform))) continue;
            return false;
        }
        return true;
    }

    void Punch(NetworkButtons pressed)
    {
        Spent = true;
        AttackDirection = Forward();
        AttackHand = (byte)(pressed.IsSet(InputButton.ThrowSecond) ? 1 : 0);
        actionTimer = TickTimer.CreateFromSeconds(Runner, .42f);
        impactTimer = TickTimer.CreateFromSeconds(Runner, .12f);
        punchPending = true;
        var hand = player.Hands[AttackHand];
        if (hand != null && hand.Arm != null)
        {
            swingingHand = AttackHand;
            Vector3 arm = hand.transform.position - hand.Arm.transform.position;
            Vector3 axis = Vector3.Cross(Vector3.up, AttackDirection);
            swingSign = Vector3.Dot(Quaternion.AngleAxis(45f, axis) * arm, AttackDirection) > Vector3.Dot(arm, AttackDirection) ? 1f : -1f;
            hand.Arm.BeginSwing(1400f, 65f, 35f);
        }
        RPC_PlaySound(true);
    }

    void UpdatePunch()
    {
        float elapsed = .42f - (actionTimer.RemainingTime(Runner) ?? 0f);
        if (swingingHand >= 0)
            player.Hands[swingingHand].Arm.SetSwingAngle(Vector3.Cross(Vector3.up, AttackDirection),
                swingSign * 85f * Mathf.Sin(Mathf.Clamp01(elapsed / .42f) * Mathf.PI));
        if (!punchPending || !impactTimer.ExpiredOrNotRunning(Runner)) return;
        punchPending = false;
        var victim = FindOpponent(AttackDirection);
        if (victim != null && Damage(victim, punchDamage))
            victim.player.ApplyBoxingImpulse(AttackDirection * 4.5f + Vector3.up * 1.5f);
    }

    bool Damage(BoxingCombat victim, int amount) => victim.health.ApplyDamage(amount, Object.InputAuthority,
        clearAttacker: Object.InputAuthority == PlayerRef.None, attackerObject: Object.Id,
        hitPosition: victim.transform.position + Vector3.up * .8f, hitNormal: -Forward());

    Vector3 CarryPosition()
    {
        Vector3 hands = (player.Hands[0].transform.position + player.Hands[1].transform.position) * .5f;
        return hands + Forward() * .65f + Vector3.up * .35f;
    }

    void GrabTarget()
    {
        if (collisionPairs.Count > 0) return;
        var victim = FindOpponent();
        if (victim == null) return;
        RestoreCollisions();
        victim.player.OnPlayerBodyPartHit();
        victim.HeldBy = Object.Id;
        HeldTarget = victim.Object.Id;
        Spent = true;
        holdTimer = TickTimer.CreateFromSeconds(Runner, maximumHoldSeconds);
        var body = victim.GetComponent<Rigidbody>();
        carryJoint = body.gameObject.AddComponent<ConfigurableJoint>();
        carryJoint.autoConfigureConnectedAnchor = false;
        carryJoint.anchor = body.centerOfMass;
        carryJoint.connectedAnchor = CarryPosition();
        carryJoint.xMotion = carryJoint.yMotion = carryJoint.zMotion = ConfigurableJointMotion.Locked;
        carryJoint.angularXMotion = carryJoint.angularYMotion = carryJoint.angularZMotion = ConfigurableJointMotion.Free;
        carryJoint.projectionMode = JointProjectionMode.PositionAndRotation;
        carryJoint.projectionDistance = .1f;
        carryingArms = true;
        for (int i = 0; i < 2; i++)
        {
            var hand = player.Hands[i];
            if (hand.Arm == null) continue;
            Vector3 arm = hand.transform.position - hand.Arm.transform.position;
            Vector3 axis = Vector3.Cross(Vector3.up, Forward());
            carryingSigns[i] = Vector3.Dot(Quaternion.AngleAxis(45f, axis) * arm, Forward()) > Vector3.Dot(arm, Forward()) ? 1f : -1f;
            hand.Arm.BeginSwing(1400f, 65f, 35f);
        }
        foreach (var first in GetComponentsInChildren<Collider>())
        foreach (var second in victim.GetComponentsInChildren<Collider>())
        {
            Physics.IgnoreCollision(first, second, true);
            collisionPairs.Add(new CollisionPair { first = first, second = second });
        }
        RPC_PlaySound(false);
    }

    bool TryTarget(out BoxingCombat target)
    {
        target = null;
        if (!HeldTarget.IsValid || !Runner.TryFindObject(HeldTarget, out var obj)) return false;
        target = obj.GetComponent<BoxingCombat>();
        return target != null && target.HeldBy == Object.Id;
    }

    void ThrowTarget(BoxingCombat victim)
    {
        Vector3 direction = Forward();
        ReleaseTarget();
        Spent = true;
        punchPending = false;
        actionTimer = TickTimer.CreateFromSeconds(Runner, .3f);
        AttackDirection = direction;
        Damage(victim, throwDamage);
        victim.player.ApplyBoxingImpulse(direction * 11f + Vector3.up * 4.5f);
        RPC_PlaySound(true);
    }

    void ReleaseTarget()
    {
        if (carryingArms)
        {
            for (int i = 0; i < 2; i++) if (player.Hands[i].Arm != null) player.Hands[i].Arm.EndSwing();
            carryingArms = false;
        }
        if (carryJoint != null)
        {
            carryJoint.xMotion = carryJoint.yMotion = carryJoint.zMotion = ConfigurableJointMotion.Free;
            Destroy(carryJoint); carryJoint = null;
        }
        if (Object != null && Object.IsValid && HasStateAuthority)
        {
            if (TryTarget(out var victim)) victim.HeldBy = default;
            HeldTarget = default;
        }
        if (collisionPairs.Count > 0)
        {
            if (!isActiveAndEnabled) RestoreCollisions();
            else if (collisionRestore == null) collisionRestore = StartCoroutine(RestoreAfterRelease());
        }
    }

    IEnumerator RestoreAfterRelease()
    {
        yield return new WaitForSeconds(.4f);
        RestoreCollisions();
        collisionRestore = null;
    }

    void RestoreCollisions()
    {
        foreach (var pair in collisionPairs)
            if (pair.first != null && pair.second != null) Physics.IgnoreCollision(pair.first, pair.second, false);
        collisionPairs.Clear();
    }

    void StopSwing()
    {
        if (swingingHand >= 0 && player.Hands[swingingHand] != null && player.Hands[swingingHand].Arm != null)
            player.Hands[swingingHand].Arm.EndSwing();
        swingingHand = -1;
    }

    void FinishUse()
    {
        StopSwing();
        punchPending = false;
        Equipped = false;
        Spent = false;
    }

    public override void Render()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        if (Equipped && gloves[0] == null) CreateGloveVisuals();
        for (int i = 0; i < gloves.Length; i++)
        {
            if (gloves[i] == null) continue;
            if (!Equipped) { Destroy(gloves[i].gameObject); gloves[i] = null; continue; }
            float progress = Spent ? 1f - (actionTimer.RemainingTime(Runner) ?? 0f) / .42f : 0f;
            Vector3 offset = Spent && i == AttackHand ? transform.forward * (.14f * Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI)) : Vector3.zero;
            gloves[i].localPosition = gloveOrigins[i] + gloves[i].parent.InverseTransformVector(offset);
        }
    }

    void CreateGloveVisuals()
    {
        var prefab = Resources.Load<GameObject>("BoxingGloveVisual");
        if (prefab == null) return;
        for (int i = 0; i < gloves.Length; i++)
        {
            var hand = player.Hands[i].transform;
            gloves[i] = Instantiate(prefab, hand).transform;
            gloves[i].localPosition = Vector3.zero;
            gloves[i].rotation = transform.rotation;
            gloves[i].localScale = new Vector3(i == 0 ? -1.25f : 1.25f, 1.25f, 1.25f);
            gloveOrigins[i] = gloves[i].localPosition;
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    void RPC_PlaySound(bool attack)
    {
        if (AudioManager.Instance == null) return;
        string sound = attack ? "whoosh_swish_small_01" : "foley_object_grab_pickup_1";
        if (Object.HasInputAuthority && !player.IsBot)
        {
            AudioManager.Instance.PlaySFX(sound);
            if (attack) AudioManager.Instance.Vibrate();
        }
        else AudioManager.Instance.PlaySFXAt(sound, transform.position);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        ReleaseTarget();
        RestoreCollisions();
        StopSwing();
    }

    void OnDestroy()
    {
        if (carryJoint != null)
        {
            carryJoint.xMotion = carryJoint.yMotion = carryJoint.zMotion = ConfigurableJointMotion.Free;
            Destroy(carryJoint);
        }
        RestoreCollisions();
    }
}
