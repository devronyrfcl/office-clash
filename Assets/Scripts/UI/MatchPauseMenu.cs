using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A local menu only: the network simulation and other players continue running.
public class MatchPauseMenu : MonoBehaviour
{
    [SerializeField] GameObject pausePanel;
    [SerializeField] GameObject settingsPopup;
    public static bool IsOpen { get; private set; }
    GameObject subpanel;
    Transform menuFrame;
    Button buttonTemplate;
    TMP_Text titleTemplate;

    void Awake()
    {
        IsOpen = false;
        if (pausePanel == null) { Debug.LogError("Match pause menu needs Play_Pause."); enabled = false; return; }
        menuFrame = pausePanel.transform.Find("MenuFrame");
        var group = menuFrame != null ? menuFrame.Find("Group_Menu") : null;
        if (group == null) { Debug.LogError("Match pause controls are missing."); enabled = false; return; }
        buttonTemplate = group.Find("Button_Continue").GetComponent<Button>();
        titleTemplate = pausePanel.transform.Find("Text_Pause").GetComponent<TMP_Text>();
        Connect(buttonTemplate, Close);
        Connect(group.Find("Button_Setting").GetComponent<Button>(), OpenSettings);
        if (settingsPopup != null)
        {
            var close = settingsPopup.transform.Find("Popup/Button_Close");
            if (close != null) Connect(close.GetComponent<Button>(), CloseSettings);
            settingsPopup.SetActive(false);
        }
        Connect(group.Find("Button_GiveUp").GetComponent<Button>(), ConfirmGiveUp);
        var restart = group.Find("Button_ReStart");
        if (restart != null) restart.gameObject.SetActive(false);
        pausePanel.SetActive(false);
    }

    void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
        if (settingsPopup != null && settingsPopup.activeSelf) CloseSettings();
        else if (IsOpen) Close(); else Open();
    }
    void OnDestroy() { IsOpen = false; }

    public void Open()
    {
        if (pausePanel == null) return;
        ClearSubpanel();
        menuFrame.gameObject.SetActive(true);
        IsOpen = true;
        TouchInput.Reset();
        pausePanel.SetActive(true);
        pausePanel.transform.SetAsLastSibling();
    }

    public void Close()
    {
        ClearSubpanel();
        if (menuFrame != null) menuFrame.gameObject.SetActive(true);
        if (settingsPopup != null) settingsPopup.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(false);
        IsOpen = false;
        TouchInput.Reset();
    }

    void OpenSettings()
    {
        if (settingsPopup == null) { Debug.LogWarning("Settings popup is not assigned."); return; }
        settingsPopup.SetActive(true);
        settingsPopup.transform.SetAsLastSibling();
    }

    public void CloseSettings()
    {
        if (settingsPopup != null) settingsPopup.SetActive(false);
    }

    void ConfirmGiveUp()
    {
        BuildSubpanel("GIVE UP?");
        MakeText("You will be eliminated from this match.", .1f, .48f, .9f, .64f);
        MakeButton("CANCEL", .08f, .17f, .47f, .36f, BackToMenu);
        MakeButton("GIVE UP", .53f, .17f, .92f, .36f, GiveUp);
    }

    void GiveUp()
    {
        var player = PlayerHealth.Local;
        if (player == null || player.Object == null || !player.Object.IsValid || !player.Object.HasInputAuthority)
        {
            ClearSubpanel(); menuFrame.gameObject.SetActive(true);
            Debug.LogWarning("Cannot give up: local player is not ready.");
            return;
        }
        player.RPC_GiveUp();
        Close();
    }

    void BackToMenu() { ClearSubpanel(); menuFrame.gameObject.SetActive(true); }
    void ClearSubpanel() { if (subpanel != null) { Destroy(subpanel); subpanel = null; } }

    void BuildSubpanel(string title)
    {
        ClearSubpanel();
        menuFrame.gameObject.SetActive(false);
        subpanel = new GameObject("Pause Subpanel", typeof(RectTransform), typeof(Image));
        subpanel.transform.SetParent(pausePanel.transform, false);
        var rect = subpanel.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = new Vector2(950, 600);
        rect.anchoredPosition = Vector2.zero;
        var img = subpanel.GetComponent<Image>();
        var source = menuFrame.GetComponent<Image>();
        if (source != null) { img.sprite = source.sprite; img.type = source.type; img.color = source.color; }
        else img.color = new Color(.1f, .15f, .25f, .98f);
        MakeText(title, .1f, .75f, .9f, .95f);
        subpanel.transform.SetAsLastSibling();
    }

    TMP_Text MakeText(string text, float x, float y, float right, float top)
    {
        var item = Instantiate(titleTemplate.gameObject, subpanel.transform);
        item.SetActive(true);
        var label = item.GetComponent<TMP_Text>();
        label.text = text; label.enableAutoSizing = true; label.richText = false;
        Place(label.rectTransform, x, y, right, top);
        return label;
    }

    void MakeButton(string label, float x, float y, float right, float top, Action action)
    {
        var item = Instantiate(buttonTemplate.gameObject, subpanel.transform);
        item.SetActive(true);
        Place(item.GetComponent<RectTransform>(), x, y, right, top);
        var text = item.GetComponentInChildren<TMP_Text>(true);
        if (text != null) { text.text = label; text.enableAutoSizing = true; }
        var icon = item.transform.Find("Icon"); if (icon != null) icon.gameObject.SetActive(false);
        var button = item.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => action());
    }

    static void Connect(Button button, Action action)
    {
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => action());
    }
    static void Place(RectTransform rect, float x, float y, float right, float top)
    {
        rect.anchorMin = new Vector2(x, y); rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero; rect.localScale = Vector3.one;
    }
}
