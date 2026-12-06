using Fusion;
using UnityEngine;

// A local-only preview of the server's current grab target.
public class LootIndicator : MonoBehaviour
{
    [SerializeField] Material outlineMaterial;
    [SerializeField] Sprite handSprite;
    GameObject outlineRoot, marker;
    NetworkId shown;
    Transform target;
    Camera viewCamera;
    float markerHeight;

    void LateUpdate()
    {
        var player = NetworkPlayer.Local;
        if (player == null || player.Object == null || !player.Object.IsValid ||
            player.Runner == null || MatchPauseMenu.IsOpen || !RoundManager.CanTakeDamage)
        { Clear(); return; }
        var inventory = player.GetComponent<PlayerInventory>();
        var id = inventory != null ? inventory.GrabPreviewId : default;
        if (!id.IsValid || !player.Runner.TryFindObject(id, out NetworkObject item) || item == null)
        { Clear(); return; }
        var throwable = item.GetComponent<ThrowableItem>();
        if (throwable == null || throwable.IsPocketed)
        { Clear(); return; }
        if (id != shown || target == null) SetTarget(id, item.transform);
        if (target == null || marker == null) return;
        marker.transform.position = target.position + Vector3.up * markerHeight;
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera != null) marker.transform.rotation = viewCamera.transform.rotation;
    }

    void SetTarget(NetworkId id, Transform selected)
    {
        Clear();
        shown = id;
        target = selected;
        outlineRoot = new GameObject("Local Loot Outline");
        outlineRoot.transform.SetParent(selected, false);
        bool hasBounds = false;
        Bounds bounds = default;
        foreach (var filter in selected.GetComponentsInChildren<MeshFilter>(false))
        {
            if (filter.sharedMesh == null || outlineMaterial == null) continue;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled) continue;
            if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; } else bounds.Encapsulate(renderer.bounds);
            var shell = new GameObject("Outline");
            shell.transform.SetParent(filter.transform, false);
            var mesh = shell.AddComponent<MeshFilter>(); mesh.sharedMesh = filter.sharedMesh;
            var outline = shell.AddComponent<MeshRenderer>();
            var materials = new Material[Mathf.Max(1, filter.sharedMesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++) materials[i] = outlineMaterial;
            outline.sharedMaterials = materials;
            outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outline.receiveShadows = false;
            shell.transform.SetParent(outlineRoot.transform, true);
        }
        markerHeight = hasBounds ? Mathf.Max(.25f, bounds.max.y - selected.position.y + .3f) : .6f;
        if (handSprite != null)
        {
            marker = new GameObject("Local Grab Marker");
            var sprite = marker.AddComponent<SpriteRenderer>();
            sprite.sprite = handSprite; sprite.color = Color.white;
            sprite.sortingOrder = 20;
            marker.transform.localScale = Vector3.one * .32f;
        }
    }

    void Clear()
    {
        if (outlineRoot != null) Destroy(outlineRoot);
        if (marker != null) Destroy(marker);
        outlineRoot = marker = null; target = null; shown = default;
    }
    void OnDisable() { Clear(); }
}
