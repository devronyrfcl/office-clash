using System.Collections.Generic;
using Fusion;
using UnityEngine;

//Put this on a scene object with a NetworkObject. Only the host spawns items
public class ItemSpawner : NetworkBehaviour
{
    [SerializeField] NetworkObject[] itemPrefabs;

    [Header("Item source")]
    [SerializeField] bool scenePlacedItemsOnly = true;


    [Header("Automatic floor spawning")]
    [SerializeField] bool useAutomaticFloorSpawning;
    [SerializeField] int automaticItemCount = 20;
    [SerializeField] Vector2 automaticAreaMin = new Vector2(-13.5f, -13.5f);
    [SerializeField] Vector2 automaticAreaMax = new Vector2(13.5f, 13.5f);
    [SerializeField] float floorProbeHeight = 8f;
    [SerializeField] int positionAttempts = 50;
    readonly List<AutoSlot> automaticSlots = new List<AutoSlot>();
    class AutoSlot { public NetworkObject item; public Vector3 origin; public float respawnAt; }

    void InitializeAutomaticSlots()
    {
        automaticSlots.Clear();
        for (int i = 0; i < Mathf.Max(0, automaticItemCount); i++)
            automaticSlots.Add(new AutoSlot());
        foreach (var slot in automaticSlots) SpawnAutomatically(slot);
    }

    void UpdateAutomaticSlots()
    {
        foreach (var slot in automaticSlots)
        {
            if (slot.item != null)
            {
                if ((slot.item.transform.position - slot.origin).sqrMagnitude <= takenDistance * takenDistance)
                    continue;
                slot.item = null;
                slot.respawnAt = Time.time + respawnDelay;
            }
            if (Time.time >= slot.respawnAt) SpawnAutomatically(slot);
        }
    }

    void SpawnAutomatically(AutoSlot slot)
    {
        if (ThrowableItem.ActiveCount >= maxActiveItems) return;
        NetworkObject prefab = PickPrefab(null);
        if (prefab == null) { slot.respawnAt = Time.time + respawnDelay; return; }
        var box = prefab.GetComponent<BoxCollider>();
        if (box == null) { slot.respawnAt = Time.time + 1f; return; }
        var scale = prefab.transform.localScale;
        Vector3 center = Vector3.Scale(box.center, scale);
        Vector3 size = Vector3.Scale(box.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        Quaternion rotation = Quaternion.Euler(0f, Random.Range(0, 4) * 90f, 0f);
        for (int attempt = 0; attempt < positionAttempts; attempt++)
        {
            float x = Random.Range(automaticAreaMin.x, automaticAreaMax.x);
            float z = Random.Range(automaticAreaMin.y, automaticAreaMax.y);
            bool nearPlayerSpawn = false;
            float clearance = 1.25f + Mathf.Max(size.x, size.z) * .5f;
            for (int i = 0; i < SpawnPoint.Count; i++)
            {
                var playerSpawn = SpawnPoint.Get(i);
                if (playerSpawn == null) continue;
                Vector2 offset = new Vector2(x - playerSpawn.position.x, z - playerSpawn.position.z);
                if (offset.sqrMagnitude < clearance * clearance) { nearPlayerSpawn = true; break; }
            }
            if (nearPlayerSpawn) continue;
            var hits = Physics.RaycastAll(new Vector3(x, floorProbeHeight, z), Vector3.down, floorProbeHeight + 5f, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit floor = default;
            bool found = false;
            foreach (var hit in hits)
            {
                bool legacyFloor = hit.collider.name.StartsWith("Floor_") && hit.collider.transform.root.name == "Mnostva_Office_Level";
                if ((!legacyFloor && hit.collider.GetComponent<GameplayFloor>() == null) || hit.normal.y < .5f) continue;
                if (!found || hit.point.y > floor.point.y) { floor = hit; found = true; }
            }
            if (!found) continue;
            Vector3 position = new Vector3(x, floor.point.y + .03f + size.y * .5f - center.y, z);
            Vector3 boxCenter = position + rotation * center;
            var overlaps = Physics.OverlapBox(boxCenter, size * .5f + Vector3.one * .06f, rotation, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            foreach (var overlap in overlaps)
            {
                if (overlap == floor.collider) continue;
                blocked = true; break;
            }
            if (blocked) continue;
            slot.item = Runner.Spawn(prefab, position, rotation);
            slot.origin = position;
            slot.respawnAt = -1f;
            return;
        }
        slot.respawnAt = Time.time + 2f;
    }

    [Header("Respawn")]
    //An item counts as taken when it is this far from its spawn point
    [SerializeField] float takenDistance = 1.5f;
    [SerializeField] float respawnDelay = 20f;

    [Header("Limits")]
    //No new items are spawned while this many exist, thrown items included
    [SerializeField] int maxActiveItems = 40;

    //Items that fall out of the world are removed
    [SerializeField] float despawnBelowY = -30f;

    class Slot
    {
        public ItemSpawnPoint point;
        public NetworkObject item;
        public float respawnAt = -1f;
    }

    readonly Dictionary<ItemSpawnPoint, Slot> slots = new Dictionary<ItemSpawnPoint, Slot>();

    public override void Spawned()
    {
        if(!HasStateAuthority || scenePlacedItemsOnly)
            return;

        if (useAutomaticFloorSpawning) { InitializeAutomaticSlots(); return; }

        //Fill every point once at the start
        foreach (ItemSpawnPoint point in ItemSpawnPoint.All)
            SpawnAt(GetSlot(point));
    }

    public override void FixedUpdateNetwork()
    {
        if(!HasStateAuthority)
            return;

        RemoveLostItems();
        if (scenePlacedItemsOnly) return;
        if (useAutomaticFloorSpawning) { UpdateAutomaticSlots(); return; }

        foreach (ItemSpawnPoint point in ItemSpawnPoint.All)
        {
            Slot slot = GetSlot(point);

            if(slot.item != null)
            {
                if(!IsTaken(slot))
                    continue;

                //Forget it, the item now belongs to whoever picked it up and the timer starts
                slot.item = null;
                slot.respawnAt = Time.time + respawnDelay;
                continue;
            }

            if(slot.respawnAt < 0f)
                slot.respawnAt = Time.time + respawnDelay;

            if(Time.time >= slot.respawnAt)
                SpawnAt(slot);
        }
    }

    Slot GetSlot(ItemSpawnPoint point)
    {
        if(!slots.TryGetValue(point, out Slot slot))
        {
            slot = new Slot { point = point };
            slots.Add(point, slot);
        }

        return slot;
    }

    bool IsTaken(Slot slot)
    {
        Vector3 offset = slot.item.transform.position - slot.point.transform.position;

        return offset.sqrMagnitude > takenDistance * takenDistance;
    }

    void SpawnAt(Slot slot)
    {
        //Try again on the next tick when the office is full
        if(ThrowableItem.ActiveCount >= maxActiveItems)
            return;

        NetworkObject prefab = PickPrefab(slot.point);

        if(prefab == null)
            return;

        Transform pointTransform = slot.point.transform;

        slot.item = Runner.Spawn(prefab, pointTransform.position, pointTransform.rotation);
        slot.respawnAt = -1f;
    }

    NetworkObject PickPrefab(ItemSpawnPoint point)
    {
        NetworkObject[] pool = point != null && point.AllowedPrefabs != null && point.AllowedPrefabs.Length > 0 ? point.AllowedPrefabs : itemPrefabs;

        if(pool == null || pool.Length == 0)
            return null;

        //Weighted by ItemData.spawnWeight, prefabs without data count as 1
        float totalWeight = 0f;

        for (int i = 0; i < pool.Length; i++)
            totalWeight += GetWeight(pool[i]);

        if(totalWeight <= 0f)
            return null;

        float roll = Random.Range(0f, totalWeight);

        for (int i = 0; i < pool.Length; i++)
        {
            float weight = GetWeight(pool[i]);
            if (weight <= 0f) continue;
            roll -= weight;

            if(roll <= 0f)
                return pool[i];
        }

        // Float rounding can leave a tiny positive remainder.
        for (int i = pool.Length - 1; i >= 0; i--)
            if (GetWeight(pool[i]) > 0f) return pool[i];
        return null;
    }

    float GetWeight(NetworkObject prefab)
    {
        if (prefab == null) return 0f;
        if(prefab != null && prefab.TryGetComponent(out ThrowableItem item) && item.Data != null)
            return item.Data.spawnWeight;

        return 1f;
    }

    //Items that fell out of the world or were removed by something else
    void RemoveLostItems()
    {
        List<ThrowableItem> items = ThrowableItem.Active;

        for (int i = items.Count - 1; i >= 0; i--)
        {
            ThrowableItem item = items[i];

            if(item != null && item.transform.position.y < despawnBelowY && item.Object != null)
                Runner.Despawn(item.Object);
        }
    }
}
