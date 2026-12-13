using System;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BoxingSetup
{
    const string VisualPath = "Assets/Resources/BoxingGloveVisual.prefab";
    const string PickupPath = "Assets/Prefab/Items/BoxingGlovesPickup.prefab";
    const string ModelPath = "Assets/Mnostva_Art/Prefabs/Interiors/Boxing Gloves.fbx";

    [MenuItem("Office Clash/Setup Single-Use Boxing")]
    public static void Configure()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Use Edit mode for boxing setup.");
        var visual = CreateVisual();
        var pickup = CreatePickup(visual);
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Layer Lab/GUI Pro-CasualGame/ResourcesData/Sprites/Components/Icon_ItemIcons/128/Icon_BoxingGloves.png");
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab/Network" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset.GetComponent<NetworkPlayer>() == null) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var combat = root.GetComponent<BoxingCombat>();
                if (combat == null) combat = root.AddComponent<BoxingCombat>();
                var settings = new SerializedObject(combat);
                settings.FindProperty("gloveIcon").objectReferenceValue = icon;
                settings.ApplyModifiedPropertiesWithoutUndo();
                new Fusion.Editor.NetworkObjectBakerEditTime().Bake(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (var path in GameMaps.ScenePaths) PlacePickups(path, pickup);
        AssetDatabase.SaveAssets();
        Debug.Log("Single-use boxing configured for all characters and three maps.");
    }

    static GameObject CreateVisual()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null) throw new InvalidOperationException("Boxing Gloves FBX not found.");
        var root = new GameObject("Boxing Glove Visual");
        try
        {
            var child = Object.Instantiate(model, root.transform);
            child.name = "Boxing Gloves FBX";
            child.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            child.transform.localPosition = -(child.transform.localRotation * new Vector3(.1f, .05f, 0f));
            foreach (var collider in child.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            var converted = new Dictionary<Material, Material>();
            foreach (var renderer in child.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (source == null) continue;
                    if (!converted.TryGetValue(source, out var material))
                    {
                        string path = "Assets/Resources/Boxing_" + source.name.Replace("/", "_") + ".mat";
                        material = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (material == null)
                        {
                            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                            material.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
                            var texture = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
                            if (texture != null) material.SetTexture("_BaseMap", texture);
                            material.SetFloat("_Smoothness", .35f);
                            material.SetFloat("_Cull", 0f);
                            AssetDatabase.CreateAsset(material, path);
                        }
                        converted.Add(source, material);
                    }
                    materials[i] = material;
                }
                renderer.sharedMaterials = materials;
            }
            return PrefabUtility.SaveAsPrefabAsset(root, VisualPath);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static GameObject CreatePickup(GameObject visual)
    {
        var root = new GameObject("Boxing Gloves Pickup - Single Use");
        try
        {
            root.AddComponent<NetworkObject>();
            var pickup = root.AddComponent<BoxingPickup>();
            var collider = root.AddComponent<SphereCollider>(); collider.isTrigger = true; collider.radius = .7f; collider.center = Vector3.up * .3f;
            var display = new GameObject("Gloves Display").transform;
            display.SetParent(root.transform, false); display.localPosition = Vector3.up * .4f;
            for (int i = 0; i < 2; i++)
            {
                var glove = PrefabUtility.InstantiatePrefab(visual) as GameObject;
                glove.transform.SetParent(display, false);
                glove.transform.localPosition = new Vector3(i == 0 ? -.2f : .2f, 0f, 0f);
                glove.transform.localRotation = Quaternion.Euler(-25f, i == 0 ? -20f : 20f, 0f);
                glove.transform.localScale = new Vector3(i == 0 ? -1.2f : 1.2f, 1.2f, 1.2f);
            }
            var labelObject = new GameObject("Boxing Label");
            labelObject.transform.SetParent(root.transform, false);
            labelObject.transform.localPosition = Vector3.up * .95f;
            labelObject.transform.localScale = Vector3.one * .16f;
            var label = labelObject.AddComponent<TextMeshPro>();
            label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Layer Lab/GUI Pro-CasualGame/ResourcesData/Fonts/LilitaOne-Regular SDF.asset");
            label.text = "BOXING\n1 USE - GRAB";
            label.fontSize = 12f; label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.sizeDelta = new Vector2(10f, 4f);
            var settings = new SerializedObject(pickup);
            settings.FindProperty("visual").objectReferenceValue = display;
            settings.FindProperty("label").objectReferenceValue = label;
            settings.ApplyModifiedPropertiesWithoutUndo();
            new Fusion.Editor.NetworkObjectBakerEditTime().Bake(root);
            return PrefabUtility.SaveAsPrefabAsset(root, PickupPath);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static void PlacePickups(string path, GameObject prefab)
    {
        var scene = SceneManager.GetSceneByPath(path);
        bool openedForSetup = !scene.IsValid() || !scene.isLoaded;
        if (openedForSetup) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var old = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Boxing Pickups");
            if (old != null) Object.DestroyImmediate(old);
            var floors = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Collider>())
                .Where(collider => collider.GetComponent<GameplayFloor>() != null ||
                    (collider.name.StartsWith("Floor_") && collider.transform.root.name == "Mnostva_Office_Level")).ToList();
            if (floors.Count == 0) throw new InvalidOperationException("No walkable floors in " + scene.name);
            var spawns = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SpawnPoint>()).ToList();
            var candidates = new List<Vector3>();
            Physics.SyncTransforms();
            foreach (var spawn in spawns)
            for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
            {
                if (x * x + z * z < 4) continue;
                var origin = spawn.transform.position + new Vector3(x, 6f, z);
                RaycastHit surface = default; bool found = false;
                foreach (var floor in floors)
                    if (floor.Raycast(new Ray(origin, Vector3.down), out var hit, 10f) && (!found || hit.point.y > surface.point.y)) { found = true; surface = hit; }
                if (!found) continue;
                var position = surface.point + Vector3.up * .05f;
                bool blocked = Physics.OverlapSphere(position + Vector3.up * .6f, .35f, ~0, QueryTriggerInteraction.Ignore)
                    .Any(collider => collider.gameObject.scene == scene && !floors.Contains(collider));
                if (!blocked) candidates.Add(position);
            }
            if (candidates.Count < 3) throw new InvalidOperationException("Not enough clear boxing pickup positions in " + scene.name);
            var container = new GameObject("Boxing Pickups"); SceneManager.MoveGameObjectToScene(container, scene);
            var chosen = new List<Vector3>();
            for (int i = 0; i < 3; i++)
            {
                var point = candidates.OrderByDescending(candidate => chosen.Count == 0 ? 0f : chosen.Min(other => (other - candidate).sqrMagnitude)).First();
                chosen.Add(point); candidates.Remove(point);
                var pickup = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
                pickup.name = "Boxing Pickup " + (i + 1).ToString("00");
                pickup.transform.SetParent(container.transform, false); pickup.transform.position = point;
            }
            Fusion.Editor.NetworkObjectPostprocessor.BakeScene(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log(scene.name + ": three hand-placed, non-respawning boxing pickups saved.");
        }
        finally
        {
            if (openedForSetup) EditorSceneManager.CloseScene(scene, true);
        }
    }
}
