using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;

public class BoxingPickup : NetworkBehaviour
{
    static readonly List<BoxingPickup> pickups = new List<BoxingPickup>();
    public static IReadOnlyList<BoxingPickup> All => pickups;
    [SerializeField] Transform visual;
    [SerializeField] TMP_Text label;
    Vector3 visualOrigin;
    bool claimed;

    public override void Spawned()
    {
        pickups.Add(this);
        if (visual != null) visualOrigin = visual.localPosition;
    }

    public override void Despawned(NetworkRunner runner, bool hasState) { pickups.Remove(this); }

    public bool TryClaim(BoxingCombat player)
    {
        if (!HasStateAuthority || claimed || player == null || !player.CanEquip ||
            player.Runner != Runner || (player.transform.position - transform.position).sqrMagnitude > 2.25f)
            return false;
        claimed = true;
        player.Equip();
        Runner.Despawn(Object);
        return true;
    }

    public override void Render()
    {
        if (visual != null)
        {
            visual.localPosition = visualOrigin + Vector3.up * (Mathf.Sin(Time.time * 2f) * .06f);
            visual.localRotation = Quaternion.Euler(0f, Time.time * 25f, 0f);
        }
        if (label != null && Camera.main != null) label.transform.rotation = Camera.main.transform.rotation;
    }
}
