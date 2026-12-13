using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AreaCollisionSetup
{
    static readonly HashSet<string> GroundNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Room floor", "Zone flooring", "Green ground plane", "Foundation", "Floor joint",
        "Open doorway threshold", "Checker tile", "West leg", "Northwest wing", "Northeast wing",
        "South wing", "Entry landing", "Exterior paving", "Paver bed", "Paving slab",
        "Entrance paving accent", "Entrance wayfinding inset", "Central floor ring", "Rec floor target"
    };

    [MenuItem("Office Clash/Maps/Rebuild Office and Corporate Area Collisions")]
    public static void RebuildOtherAreas()
    {
        Rebuild("Assets/Scenes/Office.unity", "Mnostva_Office_Level");
        Rebuild("Assets/Scenes/Corporate Area.unity", "Expanded Office");
    }

    static bool IsGround(MeshFilter mesh) => GroundNames.Contains(mesh.name) ||
        mesh.name.StartsWith("Floor_", StringComparison.OrdinalIgnoreCase) ||
        mesh.name.IndexOf("_Floor_", StringComparison.OrdinalIgnoreCase) >= 0;

    static bool IsInteraction(Component component) => component.GetComponentInParent<BoxingPickup>() != null ||
        component.GetComponentInParent<NetworkPlayer>() != null;

    static void Rebuild(string path, string mapRootName)
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Rebuild map collisions in Edit mode.");
        var scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var roots = scene.GetRootGameObjects();
            var mapRoot = roots.First(root => root.name == mapRootName);
            // Exclude inactive demo maps and gameplay/character geometry from the collision rebuild.
            var meshes = mapRoot.GetComponentsInChildren<MeshFilter>(true).ToList();
            foreach (var root in roots.Where(root => root.name == "Boxing Gloves" && root.activeSelf))
                meshes.AddRange(root.GetComponentsInChildren<MeshFilter>(true));
            var surfaces = meshes.Where(IsGround).Select(mesh => mesh.GetComponent<Renderer>())
                .Where(renderer => renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy).ToArray();
            if (surfaces.Length == 0) throw new InvalidOperationException("No ground surfaces in " + scene.name);
            var bounds = surfaces[0].bounds;
            foreach (var renderer in surfaces.Skip(1)) bounds.Encapsulate(renderer.bounds);
            var walkingFloors = surfaces.Where(renderer => renderer.name == "Room floor" ||
                renderer.name.StartsWith("Floor_", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (walkingFloors.Length == 0) throw new InvalidOperationException("No walkable floors in " + scene.name);
            float groundHeight = walkingFloors.Max(renderer => renderer.bounds.max.y);

            Undo.RegisterFullObjectHierarchyUndo(mapRoot, "Rebuild " + scene.name + " collisions");
            int removed = 0;
            foreach (var collider in roots.SelectMany(root => root.GetComponentsInChildren<Collider>(true)))
            {
                if (IsInteraction(collider)) continue;
                Undo.DestroyObjectImmediate(collider);
                removed++;
            }
            foreach (var marker in roots.SelectMany(root => root.GetComponentsInChildren<GameplayFloor>(true)))
                if (!IsInteraction(marker)) Undo.DestroyObjectImmediate(marker);
            string groundName = scene.name + " Ground Collider";
            foreach (var root in roots.Where(root => root.name == groundName)) Undo.DestroyObjectImmediate(root);
            foreach (var boundary in roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Where(transform => transform.name == "Arena Boundaries").ToArray())
                Undo.DestroyObjectImmediate(boundary.gameObject);

            var ground = new GameObject(groundName);
            SceneManager.MoveGameObjectToScene(ground, scene);
            Undo.RegisterCreatedObjectUndo(ground, "Create single map ground");
            ground.transform.position = new Vector3(bounds.center.x, groundHeight - .5f, bounds.center.z);
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(bounds.size.x, 1f, bounds.size.z);
            ground.AddComponent<GameplayFloor>();

            int added = 0;
            foreach (var mesh in meshes)
            {
                if (mesh.sharedMesh == null || IsGround(mesh) || IsInteraction(mesh)) continue;
                var renderer = mesh.GetComponent<Renderer>();
                if (renderer == null) continue;
                var collider = Undo.AddComponent<MeshCollider>(mesh.gameObject);
                collider.convex = mesh.GetComponentInParent<Rigidbody>() != null;
                collider.sharedMesh = mesh.sharedMesh;
                collider.enabled = renderer.enabled;
                added++;
            }
            Physics.SyncTransforms();
            var spawns = roots.SelectMany(root => root.GetComponentsInChildren<SpawnPoint>(true)).ToArray();
            foreach (var spawn in spawns)
                if (!box.Raycast(new Ray(spawn.transform.position + Vector3.up * 10f, Vector3.down), out _, 30f))
                    throw new InvalidOperationException("New ground misses spawn " + spawn.name);
            var items = mapRoot.GetComponentsInChildren<ThrowableItem>(true);
            foreach (var item in items)
                if (!item.GetComponentsInChildren<Collider>(true).Any())
                    throw new InvalidOperationException("Missing throwable collision: " + item.name);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.name);
            Debug.Log(scene.name + ": removed " + removed + " old colliders; saved " + added +
                " mesh colliders and one ground box. Ground top=" + groundHeight + ", size=" + box.size +
                "; verified " + spawns.Length + " spawns and " + items.Length + " throwable items.");
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }
}
