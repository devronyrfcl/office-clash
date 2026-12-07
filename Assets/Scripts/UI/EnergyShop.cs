using System;
using PlayFab;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class EnergyShop : MonoBehaviour
{
    [Serializable] class Availability { public bool available; }
    [Serializable] class Request { public string requestId; public int offer; }
    [Serializable] class Response { public bool ok, uncertain; public string message; public int energy, energyMax, diamonds; }
    const string PendingPrefix = "EnergyPurchasePending_";
    readonly int[] offers = { 10, 20, 30, 40, 60 };
    Button[] buttons;
    bool busy;

    void Awake()
    {
        if (!enabled) return;
        var root = transform.Find("Shop/ScrollRect/Content/Item_5/Group");
        if (root == null) return;
        buttons = new Button[offers.Length];
        int i = 0;
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
        {
            if (item.name != "Item_Gold" || i >= offers.Length) continue;
            int offer = offers[i];
            var button = item.GetComponent<Button>();
            if (button == null) button = item.gameObject.AddComponent<Button>();
            var graphic = item.GetComponent<Image>();
            button.targetGraphic = graphic;
            if (graphic != null) graphic.raycastTarget = true;
            button.onClick.AddListener(() => Buy(offer));
            buttons[i++] = button;
        }
    }
    public void Open()
    {
        SetBusy(true);
        SetText("Shop/PreviewNotice", "CHECKING ENERGY SHOP...");
        if (!PlayFabClientAPI.IsClientLoggedIn()) { SetText("Shop/PreviewNotice", "SIGN IN TO PURCHASE ENERGY"); return; }
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "getEnergyShopAvailability" }, result => {
            if (this == null) return;
            Availability availability = null;
            try { if (result.Error == null && result.FunctionResult is string json) availability = JsonUtility.FromJson<Availability>(json); } catch (Exception) { }
            bool ready = availability != null && availability.available;
            SetBusy(!ready);
            SetText("Shop/PreviewNotice", ready ? "ENERGY PACKS AVAILABLE  •  OTHER ITEMS ARE PREVIEWS" : "ENERGY PURCHASES ARE NOT AVAILABLE");
        }, error => { if (this != null) SetText("Shop/PreviewNotice", "ENERGY PURCHASES ARE NOT AVAILABLE"); });
    }
    void Buy(int offer)
    {
        if (busy || !PlayFabClientAPI.IsClientLoggedIn() || PlayFabSettings.staticPlayer == null) return;
        string player = PlayFabSettings.staticPlayer.PlayFabId;
        if (string.IsNullOrEmpty(player)) return;
        string key = PendingPrefix + player;
        if (PlayerPrefs.HasKey(key)) { Show("A previous Energy purchase needs checking. Contact support before trying again."); return; }
        string id = Guid.NewGuid().ToString("N");
        PlayerPrefs.SetString(key, id);
        PlayerPrefs.Save();
        SetBusy(true);
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest {
            FunctionName = "purchaseEnergy",
            FunctionParameter = new Request { requestId = id, offer = offer }
        }, result => {
            if (this == null) return;
            SetBusy(false);
            Response response = null;
            try { if (result.Error == null && result.FunctionResult is string json) response = JsonUtility.FromJson<Response>(json); } catch (Exception) { }
            if (response == null || response.uncertain) {
                UIAudio.Error();
                Show(response != null && !string.IsNullOrEmpty(response.message) ? response.message : "The purchase could not be confirmed. Contact support before trying again.");
                return;
            }
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
            if (response.ok) {
                UIAudio.Reward();
                SetText("Shop/Top/StatusBar_Group/Stats_Energy/Text_Value", response.energy + " / " + response.energyMax);
                SetText("Shop/Top/StatusBar_Group/Stats_Gem/Text_Value", response.diamonds.ToString("N0"));
            }
            if (!response.ok) UIAudio.Error();
            Show(string.IsNullOrEmpty(response.message) ? "Could not complete the purchase." : response.message);
        }, error => {
            if (this == null) return;
            SetBusy(false);
            UIAudio.Error();
            Show("The purchase could not be confirmed. Contact support before trying again.");
        });
    }
    void SetText(string path, string value) { var node = transform.Find(path); var text = node != null ? node.GetComponent<TMP_Text>() : null; if (text != null) text.text = value; }
    void SetBusy(bool value) { busy = value; if (buttons != null) foreach (var button in buttons) if (button != null) button.interactable = !value; }
    void Show(string message)
    {
        var popup = transform.Find("Popup_Notify");
        if (popup == null) { Debug.LogWarning(message); return; }
        foreach (var text in popup.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name == "Text_Title") text.text = "Energy Shop";
            else if (text.name == "Text_Info") text.text = message;
        }
        popup.gameObject.SetActive(true);
        popup.SetAsLastSibling();
    }
}
