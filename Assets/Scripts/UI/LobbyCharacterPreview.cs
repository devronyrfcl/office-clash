using UnityEngine;
using UnityEngine.UI;

// Renders a cosmetic copy of the selected character in the existing lobby UI.
public class LobbyCharacterPreview : MonoBehaviour
{
    [SerializeField] GameObject[] characterModels;
    [SerializeField] RuntimeAnimatorController animatorController;
    const int PreviewLayer = 30;
    GameObject studio, model, previewObject;
    Camera previewCamera;
    RenderTexture texture;
    int shown = -1;

    void OnEnable()
    {
        CharacterSelection.Changed += Refresh;
        CreateStudio();
        Refresh();
    }
    void OnDisable()
    {
        CharacterSelection.Changed -= Refresh;
        if (previewObject != null) Destroy(previewObject);
        if (studio != null) Destroy(studio);
        if (texture != null) { texture.Release(); Destroy(texture); }
        previewObject = studio = model = null; previewCamera = null; texture = null; shown = -1;
    }
    void CreateStudio()
    {
        var image = GetComponent<Image>(); if (image != null) image.enabled = false;
        previewObject = new GameObject("Selected Character Preview", typeof(RectTransform), typeof(RawImage));
        previewObject.transform.SetParent(transform, false);
        var rect = (RectTransform)previewObject.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        var display = previewObject.GetComponent<RawImage>(); display.raycastTarget = false;
        studio = new GameObject("Lobby Character Preview Studio"); studio.transform.position = new Vector3(12000, 10000, 10000);
        var cameraObject = new GameObject("Lobby Preview Camera"); cameraObject.transform.SetParent(studio.transform, false);
        previewCamera = cameraObject.AddComponent<Camera>(); previewCamera.clearFlags = CameraClearFlags.SolidColor; previewCamera.backgroundColor = Color.clear;
        previewCamera.cullingMask = 1 << PreviewLayer; previewCamera.orthographic = true; previewCamera.nearClipPlane = .01f; previewCamera.farClipPlane = 100f;
        texture = new RenderTexture(768, 768, 24, RenderTextureFormat.ARGB32); previewCamera.targetTexture = texture; display.texture = texture;
        var lightObject = new GameObject("Lobby Preview Light"); lightObject.transform.SetParent(studio.transform, false); lightObject.transform.rotation = Quaternion.Euler(35, -35, 0);
        var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f; light.cullingMask = 1 << PreviewLayer;
    }
    void Refresh()
    {
        int index = CharacterSelection.Selected;
        if (index == shown || studio == null || characterModels == null || index >= characterModels.Length || characterModels[index] == null) return;
        shown = index;
        if (model != null) Destroy(model);
        model = Instantiate(characterModels[index], studio.transform); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.Euler(0, 180, 0);
        foreach (Transform child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = PreviewLayer;
        var animator = model.GetComponentInChildren<Animator>(); if (animator != null && animatorController != null) animator.runtimeAnimatorController = animatorController;
        var renderers = model.GetComponentsInChildren<Renderer>(); if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds; foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        float height = Mathf.Max(bounds.size.y, 1f); previewCamera.orthographicSize = height * .56f;
        Vector3 focus = bounds.center + Vector3.up * (height * .12f);
        previewCamera.transform.position = focus + Vector3.back * (height * 2.5f); previewCamera.transform.LookAt(focus);
    }
}
