using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Scroll navigation for shop sections, including the Energy purchases.
public class ShopPanel : MonoBehaviour
{
    [SerializeField] GameObject shop;
    [SerializeField] GameObject lobby;
    [SerializeField] ScrollRect scroll;
    [SerializeField] RectTransform focus;
    [SerializeField] RectTransform[] tabs;
    [SerializeField] RectTransform[] sections;
    [SerializeField] Button[] openButtons;
    [SerializeField] Button[] closeButtons;

    void Awake()
    {
        for (int i = 0; i < openButtons.Length; i++)
        {
            int section = i == 0 ? 2 : i == 1 ? 3 : 4;
            if (openButtons[i] != null) openButtons[i].onClick.AddListener(() => Open(section));
        }
        foreach (Button button in closeButtons) if (button != null) button.onClick.AddListener(Close);
        for (int i = 0; i < tabs.Length; i++)
        {
            int category = i;
            if (tabs[i] == null) continue;
            Button button = tabs[i].GetComponent<Button>();
            if (button != null) button.onClick.AddListener(() => GoTo(category));
        }
        if (scroll != null) scroll.onValueChanged.AddListener(_ => UpdateFocus());
    }

    public void Open(int category)
    {
        if (shop == null || lobby == null) return;
        CopyBalance("Stats_Gold"); CopyBalance("Stats_Gem"); CopyBalance("Stats_Energy");
        lobby.SetActive(false);
        shop.SetActive(true);
        shop.transform.SetAsLastSibling();
        Canvas.ForceUpdateCanvases();
        GoTo(category);
        var energyShop = GetComponent<EnergyShop>();
        if (energyShop != null && energyShop.enabled) energyShop.Open();
    }
    public void Close() { if (shop != null) shop.SetActive(false); if (lobby != null) lobby.SetActive(true); }
    void CopyBalance(string name)
    {
        var source = lobby.transform.Find("StatusBar_Group/" + name + "/Text_Value");
        var target = shop.transform.Find("Top/StatusBar_Group/" + name + "/Text_Value");
        var a = source != null ? source.GetComponent<TMP_Text>() : null;
        var b = target != null ? target.GetComponent<TMP_Text>() : null;
        if (a != null && b != null) b.text = a.text;
    }
    void GoTo(int category)
    {
        if (scroll == null || scroll.content == null || category < 0 || category >= sections.Length || sections[category] == null) return;
        scroll.gameObject.SetActive(true);
        if (focus != null) focus.gameObject.SetActive(true);
        var notice = shop.transform.Find("PreviewNotice");
        if (notice != null && notice.GetComponent<TMP_Text>() != null) notice.GetComponent<TMP_Text>().text = "SHOP PREVIEW  •  PURCHASES COMING SOON";
        float overflow = Mathf.Max(0, scroll.content.rect.width - ((RectTransform)scroll.transform).rect.width);
        Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.content, sections[category]);
        float left = bounds.min.x - scroll.content.rect.xMin;
        scroll.StopMovement();
        scroll.horizontalNormalizedPosition = overflow > 0 ? Mathf.Clamp01(left / overflow) : 0;
        UpdateFocus();
    }
    void UpdateFocus()
    {
        if (scroll == null || focus == null || tabs.Length == 0 || sections.Length != tabs.Length) return;
        float overflow = Mathf.Max(0, scroll.content.rect.width - ((RectTransform)scroll.transform).rect.width);
        float visibleCenter = scroll.content.rect.xMin + scroll.horizontalNormalizedPosition * overflow + ((RectTransform)scroll.transform).rect.width * .5f;
        int current = 0;
        float nearest = float.MaxValue;
        for (int i = 0; i < sections.Length; i++)
        {
            if (sections[i] == null) continue;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.content, sections[i]);
            float distance = Mathf.Abs(bounds.center.x - visibleCenter);
            if (distance < nearest) { nearest = distance; current = i; }
        }
        if (tabs[current] != null) { var position = focus.position; position.x = tabs[current].TransformPoint(tabs[current].rect.center).x; focus.position = position; }
    }
}
