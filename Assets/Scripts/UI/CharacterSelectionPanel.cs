using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Drives the existing GUI Pro Character screen. The displayed stats are samples.
public class CharacterSelectionPanel : MonoBehaviour
{
    [SerializeField] Button openButton;
    [SerializeField] GameObject characterScreen, lobbyScreen;
    [SerializeField] GameObject[] characterModels;
    [SerializeField] GameObject[] upcomingModels;
    [SerializeField] RuntimeAnimatorController previewAnimator;
    GameObject studio, model;
    Camera previewCamera;
    RenderTexture texture;
    RawImage preview;
    int index;
    bool busy;
    bool showSavedWhenLoaded;
    string status;
    const int PreviewLayer = 30;
    static readonly int[,] Stats = { { 72, 65, 65, 80, 100 }, { 88, 52, 86, 60, 120 }, { 62, 65, 95, 42, 80 }, { 75, 82, 74, 50, 90 }, { 80, 92, 72, 45, 85 }, { 78, 90, 75, 48, 88 } };
    static readonly string[] UpcomingNames = { "Business Avatar", "Curly Doll in Black", "Tech Guy", "Pink Suit Figurine", "Professional Pose", "Security Guard", "The Little Gentleman", "Tiny Executive" };
    int PreviewCount => CharacterSelection.Names.Length + Mathf.Min(UpcomingNames.Length, upcomingModels != null ? upcomingModels.Length : 0);
    bool IsUpcoming => index >= CharacterSelection.Names.Length;

    void Awake()
    {
        if (openButton != null) openButton.onClick.AddListener(Open);
        if (characterScreen == null) return;
        Bind("Group_Center/Button_Arrow_L", () => Step(-1));
        Bind("Group_Center/Button_Arrow_R", () => Step(1));
        Bind("Group_Center/BottomMenu/Button_Selet", Select);
        Bind("Top/Button_Back", Close);
        Bind("Top/Button_Home", Close);
        Bind("Group_Center/BottomMenu/Button_Upgrade", Purchase);
        characterScreen.SetActive(false);
    }
    void OnEnable() { CharacterSelection.Changed += OnSelectionChanged; }
    void OnDisable() { CharacterSelection.Changed -= OnSelectionChanged; }
    void OnDestroy() { if (openButton != null) openButton.onClick.RemoveListener(Open); Cleanup(); }
    void Bind(string path, UnityEngine.Events.UnityAction action) { var t = characterScreen.transform.Find(path); var b = t != null ? t.GetComponent<Button>() : null; if (b != null) b.onClick.AddListener(action); }
    public void Open()
    {
        if (characterScreen == null) return;
        showSavedWhenLoaded = !CharacterSelection.Ready;
        if (showSavedWhenLoaded) CharacterSelection.Refresh();
        index = CharacterSelection.Selected; status = null;
        if (lobbyScreen != null) lobbyScreen.SetActive(false);
        characterScreen.SetActive(true); characterScreen.transform.SetAsLastSibling();
        SetupPreview(); ShowCharacter();
    }
    public void Close() { if (busy) return; Cleanup(); if (characterScreen != null) characterScreen.SetActive(false); if (lobbyScreen != null) lobbyScreen.SetActive(true); }
    void Select()
    {
        if (busy || !CharacterSelection.Ready || !CharacterSelection.IsOwned(index) || index == CharacterSelection.Selected) return;
        busy = true; status = "Saving selection..."; ShowCharacter();
        CharacterSelection.Select(index, (ok, message) => { if (this == null) return; busy = false; status = message; ShowCharacter(); });
    }
    void Purchase()
    {
        if (busy || !CharacterSelection.Ready || CharacterSelection.IsOwned(index) || CharacterSelection.Price(index) == 0) return;
        busy = true; status = "Purchasing..."; ShowCharacter();
        CharacterSelection.Purchase(index, (ok, message) => { if (this == null) return; busy = false; status = message; ShowCharacter(); });
    }
    void Step(int direction) { if (busy) return; showSavedWhenLoaded = false; index = (index + direction + PreviewCount) % PreviewCount; status = null; ShowCharacter(); }
    void OnSelectionChanged() { if (this != null && characterScreen != null && characterScreen.activeInHierarchy) { if (showSavedWhenLoaded && CharacterSelection.Ready) { index = CharacterSelection.Selected; showSavedWhenLoaded = false; } ShowCharacter(); } }
    void SetButton(string path, bool interactable) { var t = characterScreen.transform.Find(path); var b = t != null ? t.GetComponent<Button>() : null; if (b != null) b.interactable = interactable; }
    void SetText(string path, string value) { var t = characterScreen.transform.Find(path); var text = t != null ? t.GetComponent<TMP_Text>() : null; if (text != null) text.text = value; }
    void ShowCharacter()
    {
        SetText("Group_Left/Name_Group/Text_Name", (IsUpcoming ? UpcomingNames[index - CharacterSelection.Names.Length] : CharacterSelection.Names[index]).ToUpperInvariant());
        var nameTransform = characterScreen.transform.Find("Group_Left/Name_Group/Text_Name");
        var nameLabel = nameTransform != null ? nameTransform.GetComponent<TMP_Text>() : null;
        if (nameLabel != null) { nameLabel.enableAutoSizing = true; nameLabel.fontSizeMin = 20; nameLabel.fontSizeMax = 42; }
        SetText("Group_Left/Text_Stats", "CHARACTER OVERVIEW");
        SetText("Top/Button_Back/Text_PanelName", "CHARACTERS");
        SetText("Group_Left/Text_Info", IsUpcoming ? "Character preview — coming soon" : !string.IsNullOrEmpty(status) ? status : !CharacterSelection.Ready ? "Loading character ownership..." : "Preview stats — progression coming later");
        SetText("Group_Left/Rank/Text_Rank", "ROOKIE");
        SetText("Group_Left/Level_Info/Level/Text_Lv", "1");
        SetText("Group_Left/Level_Info/Exp/Text_Exp", "0 / 100 XP");
        SetText("Group_Left/Level_Info/Tropy/Text_Trophy", "0");
        SetText("Group_Left/Text_Rune", "RUNES • COMING SOON");
        SetText("Group_Right/Text_Skills", "SKILLS • COMING SOON");
        SetText("Group_Right/Text_Stats", "PREVIEW STATS");
        string[] keys = { "Attack", "MoveSpeed", "Damage", "Defense", "Health" };
        string[] labels = { "ATTACK", "SPEED", "DAMAGE", "DEFENSE", "HEALTH" };
        for (int i = 0; i < keys.Length; i++) { SetText("Group_Right/Ability/" + keys[i] + "/Text_Stats", labels[i]); SetText("Group_Right/Ability/" + keys[i] + "/Text_Value", IsUpcoming ? "--" : Stats[index, i].ToString()); }
        bool ready = CharacterSelection.Ready;
        bool unlocked = ready && CharacterSelection.IsOwned(index);
        uint price = CharacterSelection.Price(index);
        SetText("Group_Center/BottomMenu/Button_Selet/Text_Select", IsUpcoming ? "COMING SOON" : !ready ? "LOADING" : !unlocked ? "LOCKED" : index == CharacterSelection.Selected ? "SELECTED" : "SELECT");
        SetText("Group_Center/BottomMenu/Button_Upgrade/Label_Upgrade/Text_Upgrade", IsUpcoming ? "COMING SOON" : unlocked ? "OWNED" : "BUY CHARACTER");
        SetText("Group_Center/BottomMenu/Button_Upgrade/Text_Gold", unlocked ? "--" : price > 0 ? price.ToString("N0") : "--");
        SetButton("Group_Center/BottomMenu/Button_Selet", !busy && unlocked && index != CharacterSelection.Selected);
        SetButton("Group_Center/BottomMenu/Button_Upgrade", !busy && ready && !unlocked && price > 0);
        var stats = lobbyScreen != null ? lobbyScreen.GetComponent<LobbyPlayerStats>() : null;
        if (stats != null) { SetText("Top/StatusBar_Group/Stats_Energy/Text_Value", stats.EnergyBalance); SetText("Top/StatusBar_Group/Stats_Gold/Text_Value", stats.GoldBalance); SetText("Top/StatusBar_Group/Stats_Gem/Text_Value", stats.DiamondBalance); }
        if (CharacterSelection.GoldBalance.HasValue) SetText("Top/StatusBar_Group/Stats_Gold/Text_Value", CharacterSelection.GoldBalance.Value.ToString("N0"));
        ShowModel();
    }
    void SetupPreview()
    {
        if (studio != null) return;
        var frame = characterScreen.transform.Find("Group_Center/Character/Character") as RectTransform;
        if (frame == null) return;
        var old = frame.GetComponent<Image>(); if (old != null) old.enabled = false;
        var go = new GameObject("Character 3D Preview", typeof(RectTransform), typeof(RawImage)); go.transform.SetParent(frame, false);
        var rect = (RectTransform)go.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        preview = go.GetComponent<RawImage>(); preview.raycastTarget = false;
        studio = new GameObject("Character Preview Studio"); studio.transform.position = new Vector3(10000, 10000, 10000);
        var cam = new GameObject("Preview Camera"); cam.transform.SetParent(studio.transform, false);
        previewCamera = cam.AddComponent<Camera>(); previewCamera.clearFlags = CameraClearFlags.SolidColor; previewCamera.backgroundColor = Color.clear; previewCamera.cullingMask = 1 << PreviewLayer; previewCamera.orthographic = true; previewCamera.nearClipPlane = .01f; previewCamera.farClipPlane = 100f;
        texture = new RenderTexture(768, 768, 24, RenderTextureFormat.ARGB32); previewCamera.targetTexture = texture; preview.texture = texture;
        var lightObject = new GameObject("Preview Light"); lightObject.transform.SetParent(studio.transform, false); lightObject.transform.rotation = Quaternion.Euler(35, -35, 0);
        var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f; light.cullingMask = 1 << PreviewLayer;
    }
    void ShowModel()
    {
        if (model != null) Destroy(model);
        GameObject source = IsUpcoming ? (upcomingModels != null && index - CharacterSelection.Names.Length < upcomingModels.Length ? upcomingModels[index - CharacterSelection.Names.Length] : null) : (characterModels != null && index < characterModels.Length ? characterModels[index] : null);
        if (studio == null || source == null) return;
        model = Instantiate(source, studio.transform); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.Euler(0, 180, 0);
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = PreviewLayer;
        var animator = model.GetComponentInChildren<Animator>();
        if (IsUpcoming) { if (animator != null) animator.enabled = false; model.AddComponent<CharacterPreviewIdle>(); }
        else if (animator != null && previewAnimator != null) animator.runtimeAnimatorController = previewAnimator;
        else
        {
            // KayKit's static FBX has no Animator; lower its arms for a relaxed preview.
            foreach (var bone in model.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "upperarm.l") bone.Rotate(Vector3.forward, -55f, Space.World);
                else if (bone.name == "upperarm.r") bone.Rotate(Vector3.forward, 55f, Space.World);
            }
        }
        var renderers = model.GetComponentsInChildren<Renderer>(); if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        float height = Mathf.Max(bounds.size.y, 1f); previewCamera.orthographicSize = height * .56f;
        Vector3 focus = bounds.center + Vector3.up * (height * .12f);
        previewCamera.transform.position = focus + Vector3.back * (height * 2.5f); previewCamera.transform.LookAt(focus);
    }
    void Cleanup()
    {
        if (preview != null) Destroy(preview.gameObject); preview = null;
        if (studio != null) Destroy(studio); studio = null; model = null; previewCamera = null;
        if (texture != null) { texture.Release(); Destroy(texture); texture = null; }
    }
}
