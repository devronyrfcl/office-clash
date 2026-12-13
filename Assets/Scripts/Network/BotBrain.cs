using UnityEngine;

// Host-only decisions, using the same input buttons, damage and inventory as human players.
public class BotBrain : MonoBehaviour
{
    NetworkPlayer player;
    PlayerHealth health;
    PlayerInventory inventory;
    BoxingCombat boxing;
    BotNavigation navigation;
    PlayerHealth opponent;
    ThrowableItem loot, rejectedLoot;
    BoxingPickup glovePickup;
    float nextDecision, nextGrab, nextAttack, rejectUntil, lootDeadline;
    readonly ThrowableItem[] shortlist = new ThrowableItem[8];
    readonly float[] distances = new float[8];
    readonly RaycastHit[] sightHits = new RaycastHit[48];

    void Awake()
    {
        player = GetComponent<NetworkPlayer>();
        health = GetComponent<PlayerHealth>();
        inventory = GetComponent<PlayerInventory>();
        boxing = GetComponent<BoxingCombat>();
        navigation = GetComponent<BotNavigation>();
        if (navigation == null) navigation = gameObject.AddComponent<BotNavigation>();
    }

    public NetworkInputData Think()
    {
        var input = new NetworkInputData();
        if (!player.IsBot || !player.HasStateAuthority || health.IsEliminated || player.isKnockedDown ||
            (boxing != null && boxing.IsHeld) || !RoundManager.CanTakeDamage) return input;
        float now = Time.time;
        bool armed = inventory != null && inventory.HasHandItem;
        bool gloves = boxing != null && boxing.Equipped;
        if (now >= nextDecision || !ValidOpponent(opponent))
        {
            nextDecision = now + .7f + (player.BotProfileSeed % 5) * .07f;
            ChooseOpponent();
            if (!armed && !gloves) ChooseLoot();
        }
        if (opponent == null) return input;
        Vector3 opponentPosition = opponent.transform.position;
        Vector3 aim = Vector3.ProjectOnPlane(opponentPosition - transform.position, Vector3.up).normalized;
        input.aimInput = new Vector2(aim.x, -aim.z);
        float range = BotNavigation.FlatDistance(transform.position, opponentPosition);
        bool visible = ClearSight(opponentPosition + Vector3.up * .7f, opponent.transform);

        if (gloves)
        {
            input.movementInput = BotNavigation.EncodeMovement(navigation.Steer(opponentPosition, 1.4f, player));
            if (boxing.HeldTarget.IsValid || (visible && range < 1.75f && Vector3.Dot(transform.forward, aim) > .5f))
            {
                if (now >= nextAttack)
                {
                    // Alternate punches and grab/throw sequences between bots.
                    input.buttons.Set(boxing.HeldTarget.IsValid || player.BotProfileSeed % 2 == 0 ? InputButton.Throw : InputButton.Grab, true);
                    nextAttack = now + .65f;
                }
            }
            else if (range < 2f) input.movementInput = BotNavigation.EncodeMovement(aim * .2f);
            return input;
        }

        if (!armed)
        {
            bool seekGloves = glovePickup != null && glovePickup.Object != null && glovePickup.Object.IsValid;
            bool seekLoot = ValidLoot(loot);
            if (seekLoot && (now >= lootDeadline || navigation.Stuck))
            {
                rejectedLoot = loot; rejectUntil = now + 8f; loot = null; nextDecision = 0f; seekLoot = false;
            }
            Vector3 goal = seekGloves ? glovePickup.transform.position : seekLoot ? loot.transform.position : opponentPosition;
            float lootStop = seekGloves ? .9f : seekLoot ? .85f : 3.5f;
            if ((seekGloves || seekLoot) && !ClearSight(goal + Vector3.up * .1f, seekGloves ? glovePickup.transform : loot.transform)) lootStop = .25f;
            input.movementInput = BotNavigation.EncodeMovement(navigation.Steer(goal, lootStop, player));
            if ((seekGloves || seekLoot) && BotNavigation.FlatDistance(transform.position, goal) < 1.5f &&
                ClearSight(goal + Vector3.up * .1f, seekGloves ? glovePickup.transform : loot.transform) && now >= nextGrab)
            {
                input.buttons.Set(InputButton.Grab, true);
                nextGrab = now + .85f;
            }
            return input;
        }

        loot = null; glovePickup = null;
        // Approach through cover, then leave breathing room instead of ramming the target.
        Vector3 destination = opponentPosition;
        float stop = visible ? 6f : .8f;
        if (visible && range < 3.5f) { destination = transform.position - aim * 2.5f; stop = .4f; }
        input.movementInput = BotNavigation.EncodeMovement(navigation.Steer(destination, stop, player));
        if (player.grabState == GrabState.Charging)
        {
            if (player.throwCharge < .65f || !visible || range > 11f) input.buttons.Set(InputButton.Throw, true);
            else nextAttack = now + 1.1f;
        }
        else if (player.grabState == GrabState.None && now >= nextAttack && visible && range < 11f)
            input.buttons.Set(InputButton.Throw, true);
        return input;
    }

    bool ValidOpponent(PlayerHealth candidate) => candidate != null && candidate != health && candidate.Object != null &&
        candidate.Object.IsValid && candidate.Runner == player.Runner && !candidate.IsEliminated;

    void ChooseOpponent()
    {
        // Retain a reachable target to avoid switching every frame in a crowded fight.
        if (ValidOpponent(opponent) && navigation.Reachable(opponent.transform.position, out _)) return;
        opponent = null;
        float best = float.MaxValue;
        foreach (var candidate in PlayerHealth.All)
        {
            if (!ValidOpponent(candidate) || !navigation.Reachable(candidate.transform.position, out float length)) continue;
            float score = length + (candidate.IsInvulnerable ? 6f : 0f);
            if (score < best) { best = score; opponent = candidate; }
        }
    }

    bool ValidLoot(ThrowableItem item)
    {
        if (item == null || item.Object == null || !item.Object.IsValid || item.Runner != player.Runner ||
            !item.HasStateAuthority || item.IsPocketed || item.IsPushOnly || item.Data == null || item.IsDangerous ||
            (item == rejectedLoot && Time.time < rejectUntil)) return false;
        var body = item.GetComponent<Rigidbody>();
        if (body == null || body.isKinematic || body.linearVelocity.sqrMagnitude >= 4f || HandGrabHandler.IsBodyHeld(body)) return false;
        foreach (var hand in player.Hands)
            if (hand != null && body.mass <= hand.MaximumGrabMass) return true;
        return false;
    }

    void ChooseLoot()
    {
        glovePickup = null;
        if (ValidLoot(loot) && Time.time < lootDeadline && navigation.Reachable(loot.transform.position, out _)) return;
        loot = null;
        float best = float.MaxValue;
        foreach (var pickup in BoxingPickup.All)
        {
            if (pickup == null || pickup.Object == null || !pickup.Object.IsValid || pickup.Runner != player.Runner ||
                BotNavigation.FlatDistance(transform.position, pickup.transform.position) > 14f || !navigation.Reachable(pickup.transform.position, out float length)) continue;
            if (length < best) { best = length; glovePickup = pickup; }
        }
        for (int i = 0; i < shortlist.Length; i++) { shortlist[i] = null; distances[i] = float.MaxValue; }
        foreach (var item in ThrowableItem.Active)
        {
            if (!ValidLoot(item)) continue;
            float square = (item.transform.position - transform.position).sqrMagnitude;
            if (square > 400f) continue;
            for (int i = 0; i < shortlist.Length; i++)
            {
                if (square >= distances[i]) continue;
                for (int j = shortlist.Length - 1; j > i; j--) { shortlist[j] = shortlist[j - 1]; distances[j] = distances[j - 1]; }
                shortlist[i] = item; distances[i] = square; break;
            }
        }
        foreach (var item in shortlist)
        {
            if (item == null || !navigation.Reachable(item.transform.position, out float length)) continue;
            float score = length + (item.Data.itemClass == ItemClass.Big ? 3f : 0f);
            if (score >= best) continue;
            best = score; loot = item; glovePickup = null;
        }
        lootDeadline = Time.time + Mathf.Clamp(best / 1.5f + 4f, 6f, 16f);
    }

    bool ClearSight(Vector3 target, Transform targetRoot)
    {
        Vector3 origin = transform.position + Vector3.up * .7f;
        Vector3 delta = target - origin;
        int count = Physics.RaycastNonAlloc(origin, delta.normalized, sightHits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var collider = sightHits[i].collider;
            if (collider == null || BotNavigation.IsOwnCollider(collider, player) || collider.transform.IsChildOf(targetRoot)) continue;
            return false;
        }
        return count < sightHits.Length;
    }
}
