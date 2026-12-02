#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class CharacterSelectionSetup
{
    static readonly string[] Models = { "Knight", "Barbarian", "Mage", "Ranger", "Rogue", "Rogue_Hooded" };
    const string Original = "Assets/Prefab/Network/Network Character Prefab.prefab";
    const string Folder = "Assets/Prefab/Network/Characters";

    [MenuItem("Office Clash/Setup Character Selection")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("Exit Play mode before setting up character selection."); return; }
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/MainMenu.unity") { Debug.LogError("Open the MainMenu scene before setting up character selection."); return; }
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Prefab/Network", "Characters");
        for (int i = 1; i < Models.Length; i++) CreateVariant(Models[i]);
        ConfigureRunner();
        var canvas = GameObject.Find("Main Menu Canvas");
        if (canvas == null) throw new Exception("Main Menu Canvas was not found.");
        var screen = canvas.transform.Find("Character"); var lobby = canvas.transform.Find("Lobby");
        if (screen == null || lobby == null) throw new Exception("Character or Lobby panel is missing.");
        foreach (string path in new[] { "Group_Center/Button_Arrow_L", "Group_Center/Button_Arrow_R", "Top/Button_Home" })
        {
            var target = screen.Find(path);
            if (target == null) throw new Exception("Missing character control: " + path);
            if (target.GetComponent<Button>() == null) Undo.AddComponent<Button>(target.gameObject);
        }
        var nameRect = screen.Find("Group_Left/Name_Group/Text_Name") as RectTransform;
        var nameIcon = screen.Find("Group_Left/Name_Group/Icon_Ability") as RectTransform;
        if (nameRect != null) { Undo.RecordObject(nameRect, "Resize character name"); nameRect.sizeDelta = new Vector2(260, nameRect.sizeDelta.y); nameRect.anchoredPosition = new Vector2(130, nameRect.anchoredPosition.y); }
        if (nameIcon != null) { Undo.RecordObject(nameIcon, "Move character name icon"); nameIcon.anchoredPosition = new Vector2(285, nameIcon.anchoredPosition.y); }
        var open = lobby.GetComponentsInChildren<Button>(true).FirstOrDefault(x => x.name == "Button_Character Selection");
        if (open == null) throw new Exception("Character Selection button is missing.");
        var controller = canvas.GetComponent<CharacterSelectionPanel>();
        if (controller == null) controller = Undo.AddComponent<CharacterSelectionPanel>(canvas); else Undo.RecordObject(controller, "Set up character selection");
        var so = new SerializedObject(controller);
        so.FindProperty("openButton").objectReferenceValue = open;
        so.FindProperty("characterScreen").objectReferenceValue = screen.gameObject;
        so.FindProperty("lobbyScreen").objectReferenceValue = lobby.gameObject;
        var array = so.FindProperty("characterModels"); array.arraySize = Models.Length;
        for (int i = 0; i < Models.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = LoadModel(Models[i]);
        var original = AssetDatabase.LoadAssetAtPath<GameObject>(Original);
        so.FindProperty("previewAnimator").objectReferenceValue = original.GetComponentsInChildren<Animator>(true).First(a => a.name == "Knight Animate").runtimeAnimatorController;
        so.ApplyModifiedProperties(); EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets(); EditorApplication.ExecuteMenuItem("Tools/Fusion/Rebuild Prefab Table");
        Debug.Log("Character selection is connected to the MainMenu Character panel.");
    }

    static GameObject LoadModel(string name)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/KayKit_Adventurers_2.0_FREE/Characters/fbx/" + name + ".fbx");
        if (model == null) throw new Exception("Missing character model: " + name);
        return model;
    }
    static void CreateVariant(string name)
    {
        string path = Folder + "/Network Character " + name + ".prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
        var root = PrefabUtility.LoadPrefabContents(Original);
        try
        {
            var skins = LoadModel(name).GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var rigs = root.GetComponentsInChildren<Animator>(true).Where(a => a.name == "Knight" || a.name == "Knight Animate").ToArray();
            if (rigs.Length != 2) throw new Exception("Unexpected player rig structure.");
            foreach (var rig in rigs)
            {
                var oldSkins = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.transform.parent == rig.transform).ToArray();
                var skeleton = rig.transform.Find("Rig_Medium");
                if (skeleton == null) throw new Exception("Player skeleton is missing.");
                var bones = skeleton.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                foreach (var skin in skins)
                {
                    if (skin.rootBone == null || !bones.ContainsKey(skin.rootBone.name) || skin.bones.Any(b => b == null || !bones.ContainsKey(b.name))) throw new Exception("Missing bone in " + name);
                    var copy = UnityEngine.Object.Instantiate(skin.gameObject, rig.transform, false); copy.name = skin.name;
                    var renderer = copy.GetComponent<SkinnedMeshRenderer>(); renderer.bones = skin.bones.Select(b => bones[b.name]).ToArray(); renderer.rootBone = bones[skin.rootBone.name]; copy.SetActive(rig.name == "Knight");
                }
                foreach (var skin in oldSkins) UnityEngine.Object.DestroyImmediate(skin.gameObject);
            }
            if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) throw new Exception("Could not save " + path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
    static void ConfigureRunner()
    {
        const string path = "Assets/Prefab/Network/Network Runner Prefab.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var spawner = root.GetComponent<Spawner>(); if (spawner == null) throw new Exception("Runner has no Spawner.");
            var so = new SerializedObject(spawner); var array = so.FindProperty("characterPrefabs"); array.arraySize = Models.Length;
            for (int i = 0; i < Models.Length; i++)
            {
                string prefabPath = i == 0 ? Original : Folder + "/Network Character " + Models[i] + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                array.GetArrayElementAtIndex(i).objectReferenceValue = prefab.GetComponent<NetworkPlayer>();
            }
            so.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
#endif
