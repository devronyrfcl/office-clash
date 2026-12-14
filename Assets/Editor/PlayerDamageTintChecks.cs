using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class PlayerDamageTintChecks
{
    [MenuItem("Office Clash/Validation/Check Player Damage Tint")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Use Edit mode for material checks.");
        Require(PlayerHitFeedback.DamageTintStrength(.05f) < PlayerHitFeedback.DamageTintStrength(.2f) &&
            PlayerHitFeedback.DamageTintStrength(.2f) < PlayerHitFeedback.DamageTintStrength(.4f), "Damage tint must increase with damage.");
        int checkedCharacters = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab/Network" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset.GetComponent<PlayerHealth>() == null) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var feedback = root.GetComponent<PlayerHitFeedback>();
                if (feedback == null) feedback = root.AddComponent<PlayerHitFeedback>();
                var renderers = root.GetComponentsInChildren<Renderer>().Where(renderer =>
                    (renderer is MeshRenderer || renderer is SkinnedMeshRenderer) && renderer.GetComponentInParent<Canvas>() == null).ToArray();
                var originals = renderers.Select(renderer => renderer.sharedMaterials).ToArray();
                var material = originals.SelectMany(materials => materials).First(source => source != null && source.HasProperty("_EmissionColor"));
                Color originalEmission = material.GetColor("_EmissionColor");
                int probeIndex = Array.FindIndex(originals, materials => materials.Contains(material));
                int slot = Array.IndexOf(originals[probeIndex], material);
                feedback.PreviewDamageTint(.05f);
                float lightRed = renderers[probeIndex].sharedMaterials[slot].GetColor("_EmissionColor").r;
                feedback.PreviewDamageTint(.4f);
                var bright = renderers[probeIndex].sharedMaterials[slot];
                Require(bright != material && bright.GetColor("_EmissionColor").r > lightRed, "Heavy damage must create a brighter independent red tint.");
                Require(bright.GetColor("_EmissionColor").r > bright.GetColor("_EmissionColor").g, "Damage flash must be red.");
                if (material.HasProperty("_BaseMap")) Require(bright.GetTexture("_BaseMap") == material.GetTexture("_BaseMap"), "Character texture must be preserved.");
                Require(material.GetColor("_EmissionColor") == originalEmission, "Shared source material must not change.");
                feedback.ClearDamageTintPreview();
                for (int i = 0; i < renderers.Length; i++) Require(renderers[i].sharedMaterials.SequenceEqual(originals[i]), "Original materials must be restored.");
                checkedCharacters++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        Require(checkedCharacters == 6, "Expected all six network character prefabs.");
        Debug.Log("Damage tint checks passed on six characters: increasing red intensity, preserved textures, unchanged shared materials and complete restoration. No Play mode used.");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
