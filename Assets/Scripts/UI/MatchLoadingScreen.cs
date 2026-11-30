using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MatchLoadingScreen : MonoBehaviour
{
    Slider slider;
    TMP_Text text;
    bool finishing;

    public static MatchLoadingScreen Create(GameObject template)
    {
        if (template == null) return null;
        Canvas source = template.GetComponentInParent<Canvas>();
        var root = new GameObject("Match Loading Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        var targetScaler = root.GetComponent<CanvasScaler>();
        var sourceScaler = source != null ? source.GetComponent<CanvasScaler>() : null;
        if (sourceScaler != null)
        {
            targetScaler.uiScaleMode = sourceScaler.uiScaleMode;
            targetScaler.referenceResolution = sourceScaler.referenceResolution;
            targetScaler.screenMatchMode = sourceScaler.screenMatchMode;
            targetScaler.matchWidthOrHeight = sourceScaler.matchWidthOrHeight;
            targetScaler.referencePixelsPerUnit = sourceScaler.referencePixelsPerUnit;
        }
        DontDestroyOnLoad(root);
        var copy = Instantiate(template, root.transform, false);
        copy.name = "Popup_LoadingScreenBeforeMatch";
        copy.SetActive(true);
        var overlay = root.AddComponent<MatchLoadingScreen>();
        overlay.slider = copy.GetComponentInChildren<Slider>(true);
        overlay.text = overlay.slider != null ? overlay.slider.GetComponentInChildren<TMP_Text>(true) : null;
        if (overlay.slider == null || overlay.text == null)
        {
            Debug.LogError("Match loading popup requires a Slider with a TMP text child.");
            Destroy(root);
            return null;
        }
        overlay.slider.minValue = 0;
        overlay.slider.maxValue = 1;
        overlay.slider.value = 0;
        overlay.text.text = "CONNECTING...";
        return overlay;
    }

    public void UpdateSceneProgress(float progress)
    {
        if (finishing) return;
        // Unity's async operation typically reaches 0.9 before scene activation.
        float normalized = Mathf.Clamp01(progress / 0.9f);
        slider.value = Mathf.Min(.99f, normalized);
        text.text = Mathf.FloorToInt(slider.value * 100) + "%";
    }

    public void Complete()
    {
        if (finishing) return;
        finishing = true;
        slider.value = 1;
        text.text = "100%";
        StartCoroutine(HideWhenComplete());
    }
    IEnumerator HideWhenComplete() { yield return new WaitForSecondsRealtime(.25f); Destroy(gameObject); }
    public void Cancel() { Destroy(gameObject); }
}
