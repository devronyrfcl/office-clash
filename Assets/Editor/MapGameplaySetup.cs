using System;
using System.Collections.Generic;
using System.Linq;
using Cinemachine;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class MapGameplaySetup
{
    static readonly string[] RuntimeRoots = {
        "Main Camera", "Virtual Camera", "HUD Canvas", "Network Runner Handler",
        "Item System", "Round Manager", "EventSystem", "Player Spawn Points"
    };

    static Scene Open(string path)
    {
        var scene = SceneManager.GetSceneByPath(path);
        return scene.IsValid() && scene.isLoaded ? scene : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
    }

    [MenuItem("Office Clash/Maps/Configure New Maps From Office")]
    public static void Configure()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Configure maps outside Play mode.");
        var office = Open(GameMaps.ScenePaths[0]);
        var roots = office.GetRootGameObjects();
        var sources = RuntimeRoots.Select(name => roots.Single(root => root.name == name)).ToArray();
        var siblingIndices = sources.Select(root => root.transform.GetSiblingIndex()).ToArray();
        var group = new GameObject("Office Gameplay Template");
        SceneManager.MoveGameObjectToScene(group, office);
        GameObject template = null;
        try
        {
            foreach (var source in sources) source.transform.SetParent(group.transform, true);
            group.SetActive(false);
            template = Object.Instantiate(group);
            template.name = "Gameplay";
            SceneManager.MoveGameObjectToScene(template, office);
        }
        finally
        {
            foreach (var source in sources) source.transform.SetParent(null, true);
            for (int i = 0; i < sources.Length; i++) sources[i].transform.SetSiblingIndex(siblingIndices[i]);
            Object.DestroyImmediate(group);
        }
        try
        {
            for (int i = 1; i < GameMaps.ScenePaths.Length; i++) ConfigureMap(Open(GameMaps.ScenePaths[i]), template);
            ConfigureMenu(Open("Assets/Scenes/MainMenu.unity"));
            var scenes = EditorBuildSettings.scenes.ToList();
            foreach (var path in new[] { "Assets/Scenes/MainMenu.unity" }.Concat(GameMaps.ScenePaths))
            {
                var entry = scenes.FirstOrDefault(scene => scene.path == path);
                if (entry != null) entry.enabled = true;
                else scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        finally { if (template != null) Object.DestroyImmediate(template); }
        Debug.Log("All three maps registered; new maps configured with Office gameplay.");
    }

    static void ConfigureMap(Scene scene, GameObject template)
    {
        var existing = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Gameplay");
        if (existing != null) Object.DestroyImmediate(existing);
        var floorColliders = new List<Collider>();
        var floorBounds = new Bounds();
        bool haveBounds = false;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var camera in root.GetComponentsInChildren<Camera>(true))
            {
                camera.enabled = false;
                if (camera.CompareTag("MainCamera")) camera.tag = "Untagged";
            }
            foreach (var listener in root.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                string name = renderer.name.ToLowerInvariant();
                if (name != "room floor" && name != "zone flooring" && name != "green ground plane") continue;
                var collider = renderer.GetComponent<Collider>();
                if (collider == null)
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    var box = renderer.gameObject.AddComponent<BoxCollider>();
                    box.center = filter.sharedMesh.bounds.center;
                    var size = filter.sharedMesh.bounds.size;
                    size.y = Mathf.Max(size.y, .02f);
                    box.size = size;
                    collider = box;
                }
                if (collider.GetComponent<GameplayFloor>() == null) collider.gameObject.AddComponent<GameplayFloor>();
                floorColliders.Add(collider);
                if (name == "green ground plane") continue;
                if (!haveBounds) { floorBounds = renderer.bounds; haveBounds = true; }
                else floorBounds.Encapsulate(renderer.bounds);
            }
            foreach (var terrain in root.GetComponentsInChildren<TerrainCollider>())
            {
                if (terrain.GetComponent<GameplayFloor>() == null) terrain.gameObject.AddComponent<GameplayFloor>();
                floorColliders.Add(terrain);
            }
        }
        if (!haveBounds) throw new InvalidOperationException("No playable floor found in " + scene.name);
        var gameplay = Object.Instantiate(template);
        gameplay.name = "Gameplay";
        SceneManager.MoveGameObjectToScene(gameplay, scene);
        gameplay.SetActive(true);
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Layer Lab/GUI Pro-CasualGame/ResourcesData/Fonts/LilitaOne-Regular SDF.asset");
        foreach (var text in gameplay.GetComponentsInChildren<TMP_Text>(true))
            if (text.font == null && font != null) { text.font = font; text.fontSharedMaterial = font.material; }
        Vector3 offset = new Vector3(floorBounds.center.x, 0f, floorBounds.center.z);
        gameplay.transform.Find("Main Camera").position += offset;
        gameplay.transform.Find("Virtual Camera").position += offset;
        var spawns = gameplay.transform.Find("Player Spawn Points");
        for (int i = spawns.childCount - 1; i >= 0; i--) Object.DestroyImmediate(spawns.GetChild(i).gameObject);
        Physics.SyncTransforms();
        var candidates = FindSpawnCandidates(scene, floorBounds, floorColliders);
        if (candidates.Count < 10) throw new InvalidOperationException("Not enough clear spawn locations in " + scene.name);
        var chosen = new List<Vector3>();
        for (int i = 0; i < 10; i++)
        {
            Vector3 best = candidates[0];
            float bestScore = float.MinValue;
            foreach (var point in candidates)
            {
                float score = chosen.Count == 0 ? (point - floorBounds.center).sqrMagnitude : chosen.Min(other => (point - other).sqrMagnitude);
                if (score > bestScore) { best = point; bestScore = score; }
            }
            chosen.Add(best);
            candidates.Remove(best);
            var pointObject = new GameObject("Player Spawn Point " + (i + 1).ToString("00"));
            pointObject.transform.SetParent(spawns, false);
            pointObject.transform.position = best + Vector3.up * .3f;
            var direction = floorBounds.center - best; direction.y = 0;
            pointObject.transform.rotation = direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            pointObject.AddComponent<SpawnPoint>();
        }
        var itemSpawner = gameplay.GetComponentInChildren<ItemSpawner>(true);
        var serialized = new SerializedObject(itemSpawner);
        serialized.FindProperty("automaticAreaMin").vector2Value = new Vector2(floorBounds.min.x + .7f, floorBounds.min.z + .7f);
        serialized.FindProperty("automaticAreaMax").vector2Value = new Vector2(floorBounds.max.x - .7f, floorBounds.max.z - .7f);
        serialized.FindProperty("floorProbeHeight").floatValue = Mathf.Max(8f, floorBounds.max.y + 8f);
        int placedItems = scene.GetRootGameObjects().Sum(root => root.GetComponentsInChildren<ThrowableItem>().Length);
        serialized.FindProperty("maxActiveItems").intValue = Mathf.Max(40, placedItems + 20);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AddBoundary(gameplay.transform, floorBounds);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.name);
        Debug.Log(scene.name + ": Office gameplay, 10 clear spawns, " + floorColliders.Count + " walkable floors, " + placedItems + " existing throwable items.");
    }

    static List<Vector3> FindSpawnCandidates(Scene scene, Bounds bounds, List<Collider> floors)
    {
        var candidates = new List<Vector3>();
        for (float x = bounds.min.x + 1f; x <= bounds.max.x - 1f; x += 1.25f)
        for (float z = bounds.min.z + 1f; z <= bounds.max.z - 1f; z += 1.25f)
        {
            var ray = new Ray(new Vector3(x, bounds.max.y + 6f, z), Vector3.down);
            bool found = false; RaycastHit surface = default;
            foreach (var floor in floors)
                if (floor.Raycast(ray, out var hit, 15f) && (!found || hit.point.y > surface.point.y)) { surface = hit; found = true; }
            if (!found) continue;
            Vector3 point = surface.point;
            bool blocked = Physics.OverlapCapsule(point + Vector3.up * .65f, point + Vector3.up * 1.65f, .5f, ~0, QueryTriggerInteraction.Ignore)
                .Any(collider => collider.gameObject.scene == scene && !floors.Contains(collider));
            if (!blocked) candidates.Add(point);
        }
        return candidates;
    }

    static void AddBoundary(Transform parent, Bounds bounds)
    {
        var root = new GameObject("Arena Boundaries"); root.transform.SetParent(parent, false);
        float low = bounds.min.y - 1f, height = 6f;
        AddWall(root.transform, "West", new Vector3(bounds.min.x - .5f, low + height * .5f, bounds.center.z), new Vector3(.5f, height, bounds.size.z + 2f));
        AddWall(root.transform, "East", new Vector3(bounds.max.x + .5f, low + height * .5f, bounds.center.z), new Vector3(.5f, height, bounds.size.z + 2f));
        AddWall(root.transform, "South", new Vector3(bounds.center.x, low + height * .5f, bounds.min.z - .5f), new Vector3(bounds.size.x + 2f, height, .5f));
        AddWall(root.transform, "North", new Vector3(bounds.center.x, low + height * .5f, bounds.max.z + .5f), new Vector3(bounds.size.x + 2f, height, .5f));
    }
    static void AddWall(Transform parent, string name, Vector3 position, Vector3 size)
    {
        var wall = new GameObject(name); wall.transform.SetParent(parent, false); wall.transform.position = position;
        wall.AddComponent<BoxCollider>().size = size;
    }

    static void ConfigureMenu(Scene scene)
    {
        var menu = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MainMenuController>(true)).Single();
        var serialized = new SerializedObject(menu);
        var battle = serialized.FindProperty("quickMatchButton").objectReferenceValue as Button;
        var mapTransform = battle.transform.parent.Find("Button_MapSelection");
        var map = mapTransform != null ? mapTransform.GetComponent<Button>() : Object.Instantiate(battle, battle.transform.parent);
        map.name = "Button_MapSelection";
        map.onClick = new Button.ButtonClickedEvent();
        var rect = (RectTransform)map.transform;
        var battleRect = (RectTransform)battle.transform;
        rect.localScale = Vector3.one;
        rect.sizeDelta = new Vector2(battleRect.sizeDelta.x, 84f);
        rect.anchoredPosition = battleRect.anchoredPosition + Vector2.up * 180f;
        var label = map.GetComponentInChildren<TMP_Text>(true);
        foreach (Transform child in map.transform) if (!label.transform.IsChildOf(child)) child.gameObject.SetActive(false);
        label.name = "Text_Map";
        label.text = "MAP: OFFICE  >";
        label.enableAutoSizing = true; label.fontSizeMin = 22; label.fontSizeMax = 36;
        label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(12, 6); label.rectTransform.offsetMax = new Vector2(-12, -6);
        serialized.FindProperty("mapSelectionButton").objectReferenceValue = map;
        serialized.FindProperty("mapSelectionText").objectReferenceValue = label;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var custom = menu.GetComponent<CustomMatchPanel>();
        if (custom == null) custom = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CustomMatchPanel>(true)).Single();
        var customSerialized = new SerializedObject(custom);
        var mapLabel = customSerialized.FindProperty("mapText").objectReferenceValue as TMP_Text;
        var mapButton = mapLabel.GetComponent<Button>();
        if (mapButton == null) mapButton = mapLabel.gameObject.AddComponent<Button>();
        mapLabel.raycastTarget = true; mapLabel.text = "OFFICE  >";
        mapButton.targetGraphic = mapLabel;
        mapButton.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(mapButton.onClick, custom.ChangeMap);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
