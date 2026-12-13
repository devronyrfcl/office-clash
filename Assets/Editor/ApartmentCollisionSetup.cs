using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class ApartmentCollisionSetup
{
    const string ScenePath = "Assets/Scenes/Apartment.unity";
    static readonly HashSet<string> GroundMeshes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "House foundation", "Pantry projection", "Room floor", "Landscape surround", "Lawn",
        "Patio slab", "Front door landing", "Tile line", "Ceramic tile", "Patio paver",
        "Stepping stone", "Entrance threshold", "Open doorway threshold"
    };

    [MenuItem("Office Clash/Maps/Rebuild Apartment Collisions")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Use Edit mode to rebuild map colliders.");
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var roots = scene.GetRootGameObjects();
            var house = roots.First(root => root.name == "House Level");
            var meshes = house.GetComponentsInChildren<MeshFilter>(true);
            var groundRenderers = meshes.Where(IsGround).Select(mesh => mesh.GetComponent<Renderer>())
                .Where(renderer => renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy).ToArray();
            if (groundRenderers.Length == 0) throw new InvalidOperationException("Apartment has no ground meshes.");
            var bounds = groundRenderers[0].bounds;
            foreach (var renderer in groundRenderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            float groundHeight = meshes.First(mesh => mesh.name == "Room floor").GetComponent<Renderer>().bounds.max.y;

            Undo.RegisterFullObjectHierarchyUndo(house, "Rebuild Apartment map collisions");
            int removed = 0;
            foreach (var collider in roots.SelectMany(root => root.GetComponentsInChildren<Collider>(true)))
            {
                // Pickups are interactions rather than map collision geometry.
                if (collider.GetComponentInParent<BoxingPickup>() != null) continue;
                Undo.DestroyObjectImmediate(collider);
                removed++;
            }
            foreach (var marker in roots.SelectMany(root => root.GetComponentsInChildren<GameplayFloor>(true)))
                Undo.DestroyObjectImmediate(marker);
            foreach (var old in roots.Where(root => root.name == "Apartment Ground Collider"))
                Undo.DestroyObjectImmediate(old);
            var gameplay = roots.First(root => root.name == "Gameplay");
            var boundaries = gameplay.transform.Find("Arena Boundaries");
            if (boundaries != null) Undo.DestroyObjectImmediate(boundaries.gameObject);

            var ground = new GameObject("Apartment Ground Collider");
            SceneManager.MoveGameObjectToScene(ground, scene);
            Undo.RegisterCreatedObjectUndo(ground, "Create single Apartment ground");
            ground.transform.position = new Vector3(bounds.center.x, groundHeight - .5f, bounds.center.z);
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(bounds.size.x, 1f, bounds.size.z);
            ground.AddComponent<GameplayFloor>();

            int added = 0;
            foreach (var mesh in meshes)
            {
                if (mesh.sharedMesh == null || IsGround(mesh)) continue;
                var renderer = mesh.GetComponent<Renderer>();
                if (renderer == null) continue;
                var collider = Undo.AddComponent<MeshCollider>(mesh.gameObject);
                collider.convex = mesh.GetComponentInParent<Rigidbody>() != null;
                collider.sharedMesh = mesh.sharedMesh;
                collider.enabled = renderer.enabled;
                added++;
            }
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save Apartment.");
            Debug.Log("Apartment collisions saved: removed " + removed + ", added " + added +
                " mesh colliders and one ground box. Ground top=" + groundHeight + ", size=" + box.size);
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    static bool IsGround(MeshFilter mesh)
    {
        string name = mesh.name.ToLowerInvariant();
        return GroundMeshes.Contains(mesh.name) || name.Contains("_floor_");
    }
}
