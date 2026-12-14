using System;
using System.Collections.Generic;
using System.Linq;
using MoreMountains.Feedbacks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CharacterMovementFeedbackSetup
{
    const string DemoScene = "Assets/Feel/FeelDemos/Wheel/FeelWheel.unity";
    const string PrefabPath = "Assets/Prefab/Effects/Character Movement FeelWheel.prefab";

    [MenuItem("Office Clash/Feedback/Set Up FeelWheel Character Effects")]
    public static void Configure()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Configure effects in Edit mode.");
        if (!AssetDatabase.IsValidFolder("Assets/Prefab/Effects")) AssetDatabase.CreateFolder("Assets/Prefab", "Effects");
        var scene = SceneManager.GetSceneByPath(DemoScene);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Additive);
        GameObject root = null;
        GameObject prefab;
        try
        {
            var transforms = scene.GetRootGameObjects().SelectMany(item => item.GetComponentsInChildren<Transform>(true)).ToArray();
            root = new GameObject("Movement Feedback (FeelWheel)");
            root.SetActive(false);
            var smokeObject = UnityEngine.Object.Instantiate(transforms.First(item => item.name == "SmokeParticles").gameObject, root.transform);
            smokeObject.name = "FeelWheel Smoke";
            smokeObject.transform.localPosition = new Vector3(0f, .06f, -.22f);
            smokeObject.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            smokeObject.transform.localScale = Vector3.one * .22f;
            var smoke = smokeObject.GetComponent<ParticleSystem>();
            foreach (var particles in smokeObject.GetComponentsInChildren<ParticleSystem>(true))
            {
                bool rocks = particles != smoke;
                if (rocks)
                {
                    particles.transform.localPosition = Vector3.zero;
                    particles.transform.localRotation = Quaternion.identity;
                    particles.transform.localScale = Vector3.one;
                }
                var main = particles.main;
                main.playOnAwake = false; main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.startSpeed = new ParticleSystem.MinMaxCurve(.25f, .55f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(.3f, .6f);
                main.startSize = rocks ? new ParticleSystem.MinMaxCurve(.08f, .16f) : new ParticleSystem.MinMaxCurve(.0675f, .15f);
                main.maxParticles = rocks ? 32 : 48;
                main.gravityModifier = rocks ? .1f : -.015f;
                var emission = particles.emission; emission.rateOverTime = rocks ? 18f : 12f;
                var shape = particles.shape; shape.angle = 25f; shape.radius = .25f;
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var renderer = particles.GetComponent<ParticleSystemRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            // GroundSparks is the demo's animated dust hierarchy, not an electrical spark effect.
            var dust = UnityEngine.Object.Instantiate(transforms.First(item => item.name == "GroundSparks").gameObject, root.transform);
            dust.name = "FeelWheel Ground Dust";
            dust.transform.localPosition = Vector3.zero; dust.transform.localRotation = Quaternion.identity; dust.transform.localScale = Vector3.one;
            int side = 0;
            foreach (Transform child in dust.transform)
            {
                child.localPosition = side++ == 0 ? new Vector3(-.272f, .02f, -.868f) : new Vector3(.085f, .02f, -.837f);
                child.localRotation = Quaternion.Euler(0f, 180f, 0f);
                child.localScale = Vector3.one * .5f;
                var resizer = child.Find("Resizer");
                if (resizer != null)
                {
                    resizer.localPosition = new Vector3(0f, 0f, -.7f);
                    resizer.localRotation = Quaternion.identity;
                    resizer.localScale = Vector3.one * .3f;
                }
            }
            foreach (var sprite in dust.GetComponentsInChildren<SpriteRenderer>(true))
            {
                sprite.transform.localPosition = Vector3.zero;
                sprite.transform.localRotation = Quaternion.Euler(90f, 0f, -90f);
                sprite.color = new Color(1f, 1f, 1f, .5f);
                sprite.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (var animator in dust.GetComponentsInChildren<Animator>(true)) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            dust.SetActive(false);
            var start = CreatePlayer(root.transform, "Feel - Start Moving", new MMF_Particles { Label = "FeelWheel smoke play", BoundParticleSystem = smoke, Mode = MMF_Particles.Modes.Play },
                new MMF_SetActive { Label = "Ground dust on", TargetGameObject = dust, SetStateOnPlay = true, StateOnPlay = MMF_SetActive.PossibleStates.Active });
            var stop = CreatePlayer(root.transform, "Feel - Stop Moving", new MMF_Particles { Label = "FeelWheel smoke stop", BoundParticleSystem = smoke, Mode = MMF_Particles.Modes.Stop },
                new MMF_SetActive { Label = "Ground dust off", TargetGameObject = dust, SetStateOnPlay = true, StateOnPlay = MMF_SetActive.PossibleStates.Inactive });
            var component = root.AddComponent<CharacterMovementFeedback>();
            var serialized = new SerializedObject(component);
            serialized.FindProperty("movingFeedback").objectReferenceValue = start;
            serialized.FindProperty("stoppingFeedback").objectReferenceValue = stop;
            serialized.FindProperty("smoke").objectReferenceValue = smoke;
            serialized.FindProperty("groundDust").objectReferenceValue = dust;
            var sprites = dust.GetComponentsInChildren<SpriteRenderer>(true);
            var property = serialized.FindProperty("dustSprites"); property.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
            prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
        int count = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab/Network" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset.GetComponent<NetworkPlayer>() == null) continue;
            var character = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var old in character.GetComponentsInChildren<CharacterMovementFeedback>(true)) UnityEngine.Object.DestroyImmediate(old.gameObject);
                PrefabUtility.InstantiatePrefab(prefab, character.transform);
                new Fusion.Editor.NetworkObjectBakerEditTime().Bake(character);
                PrefabUtility.SaveAsPrefabAsset(character, path);
                count++;
            }
            finally { PrefabUtility.UnloadPrefabContents(character); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Adapted FeelWheel smoke, rocks and ground dust with Feel start/stop feedbacks on " + count + " character prefabs.");
    }

    static MMF_Player CreatePlayer(Transform parent, string name, params MMF_Feedback[] feedbacks)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        var player = root.AddComponent<MMF_Player>();
        player.AutoInitialization = false;
        player.InitializationMode = MMFeedbacks.InitializationModes.Script;
        player.FeedbacksList = new List<MMF_Feedback>(feedbacks);
        player.Events = new MMFeedbacksEvents();
        player.Events.Initialization();
        return player;
    }
}
