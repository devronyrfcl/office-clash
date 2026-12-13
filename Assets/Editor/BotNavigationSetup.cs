using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class BotNavigationSetup
{
    [MenuItem("Office Clash/Navigation/Bake All Maps")]
    public static void BakeAll()
    {
        foreach (var path in GameMaps.ScenePaths) Bake(path);
    }

    public static void Bake(string path)
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Bake navigation in Edit mode.");
        if (!AssetDatabase.IsValidFolder("Assets/Navigation")) AssetDatabase.CreateFolder("Assets", "Navigation");
        var scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var roots = scene.GetRootGameObjects();
            var ground = roots.SelectMany(root => root.GetComponentsInChildren<GameplayFloor>())
                .Select(marker => marker.GetComponent<BoxCollider>()).Single(collider => collider != null);
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = ground.transform.localToWorldMatrix * Matrix4x4.Translate(ground.center), size = ground.size, area = 0 }
            };
            int movable = 0;
            foreach (var collider in roots.SelectMany(root => root.GetComponentsInChildren<Collider>()))
            {
                if (!collider.enabled || collider.isTrigger || collider == ground || collider.GetComponentInParent<NetworkPlayer>() != null || collider.GetComponentInParent<BoxingPickup>() != null) continue;
                if (collider.attachedRigidbody != null)
                {
                    var item = collider.GetComponentInParent<ThrowableItem>();
                    if (item != null && item.GetComponent<MovableNavigationObstacle>() == null &&
                        collider.bounds.size.y > .4f && Mathf.Max(collider.bounds.size.x, collider.bounds.size.z) > .7f)
                    {
                        ConfigureMovable(item);
                        movable++;
                    }
                    continue;
                }
                var renderer = collider.GetComponent<Renderer>();
                if (renderer == null || !renderer.enabled) continue;
                if (collider is MeshCollider mesh && mesh.sharedMesh != null)
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mesh.sharedMesh, transform = mesh.transform.localToWorldMatrix, area = 1 });
            }
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = .45f;
            settings.agentHeight = 1.6f;
            settings.agentClimb = .25f;
            settings.agentSlope = 40f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = .12f;
            settings.minRegionArea = .5f;
            var bounds = ground.bounds;
            bounds.Expand(new Vector3(2f, 16f, 2f));
            string assetPath = "Assets/Navigation/" + scene.name + " Navigation.asset";
            var data = AssetDatabase.LoadAssetAtPath<NavMeshData>(assetPath);
            if (data == null)
            {
                data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                if (data == null) throw new InvalidOperationException("Navigation bake failed: " + scene.name);
                data.name = scene.name + " Navigation";
                AssetDatabase.CreateAsset(data, assetPath);
            }
            else if (!NavMeshBuilder.UpdateNavMeshData(data, settings, sources, bounds))
                throw new InvalidOperationException("Navigation rebake failed: " + scene.name);
            var loader = roots.SelectMany(root => root.GetComponentsInChildren<MapNavigation>(true)).FirstOrDefault();
            if (loader == null)
            {
                var root = new GameObject("Map Navigation");
                SceneManager.MoveGameObjectToScene(root, scene);
                loader = root.AddComponent<MapNavigation>();
            }
            var serialized = new SerializedObject(loader);
            serialized.FindProperty("navigationData").objectReferenceValue = data;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            var instance = NavMesh.AddNavMeshData(data);
            try
            {
                var spawns = roots.SelectMany(root => root.GetComponentsInChildren<SpawnPoint>()).ToArray();
                int covered = 0, connected = 0;
                var positions = new List<Vector3>();
                foreach (var spawn in spawns)
                    if (NavMesh.SamplePosition(spawn.transform.position, out var hit, 2f, NavMesh.AllAreas)) { covered++; positions.Add(hit.position); }
                var testPath = new NavMeshPath();
                foreach (var position in positions)
                    if (NavMesh.CalculatePath(positions[0], position, NavMesh.AllAreas, testPath) && testPath.status == NavMeshPathStatus.PathComplete) connected++;
                Debug.Log(scene.name + ": baked " + sources.Count + " navigation sources, " + movable + " movable obstacles; spawn coverage=" + covered + "/" + spawns.Length + ", connected=" + connected + "/" + positions.Count);
                if (covered != spawns.Length || connected != positions.Count) throw new InvalidOperationException(scene.name + " has unreachable spawn points; inspect navigation before saving.");
            }
            finally { instance.Remove(); }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save navigation: " + scene.name);
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    static void ConfigureMovable(ThrowableItem item)
    {
        var renderers = item.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        var local = new Bounds(); bool first = true;
        foreach (var renderer in renderers)
        {
            var world = renderer.bounds;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var point = item.transform.InverseTransformPoint(world.center + Vector3.Scale(world.extents, new Vector3(x, y, z)));
                if (first) { local = new Bounds(point, Vector3.zero); first = false; } else local.Encapsulate(point);
            }
        }
        var obstacle = item.GetComponent<NavMeshObstacle>();
        if (obstacle == null) obstacle = item.gameObject.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = local.center;
        obstacle.size = local.size;
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
        obstacle.carvingMoveThreshold = .25f;
        obstacle.carvingTimeToStationary = .5f;
        obstacle.enabled = false;
        item.gameObject.AddComponent<MovableNavigationObstacle>();
    }
}
