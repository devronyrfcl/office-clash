using System;
using System.Collections.Generic;
using System.Text;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;

public static class CharacterSelection
{
    public const string Catalog = "Characters";
    const string SelectedKey = "SelectedCharacter";
    public static readonly string[] Names = { "Knight", "Barbarian", "Mage", "Ranger", "Rogue", "Rogue Hooded" };
    public static readonly string[] ItemIds = { "Knight", "Barbarian", "Mage", "Ranger", "Rogue", "Rogue_Hooded" };
    [Serializable] class Token { public int character; }
    [Serializable] class PurchaseRequest { public string itemId, sessionTicket; }
    [Serializable] class PurchaseResponse { public bool ok, alreadyOwned, uncertain; public string message; }
    static readonly bool[] owned = new bool[6];
    static readonly uint[] prices = new uint[6];
    static string accountId;
    static int generation, selected;
    public static int? GoldBalance { get; private set; }
    static bool inventoryLoaded, selectionLoaded, catalogLoaded;
    public static event Action Changed;
    public static bool Ready => IsCurrent() && inventoryLoaded && selectionLoaded;
    public static bool CatalogReady => IsCurrent() && catalogLoaded;
    public static int Selected => Ready && IsOwned(selected) ? selected : 0;
    public static bool IsOwned(int index) => index == 0 || (Ready && index > 0 && index < owned.Length && owned[index]);
    public static uint Price(int index) => CatalogReady && index > 0 && index < prices.Length ? prices[index] : 0;
    static bool IsCurrent() => PlayFabClientAPI.IsClientLoggedIn() && PlayFabSettings.staticPlayer != null && accountId == PlayFabSettings.staticPlayer.PlayFabId;
    static bool Current(int request, string player) => generation == request && accountId == player && IsCurrent();
    static void Notify() { Changed?.Invoke(); }

    public static void Refresh()
    {
        int request = ++generation;
        accountId = PlayFabSettings.staticPlayer != null ? PlayFabSettings.staticPlayer.PlayFabId : null;
        string player = accountId;
        inventoryLoaded = selectionLoaded = catalogLoaded = false; selected = 0; GoldBalance = null;
        Array.Clear(owned, 0, owned.Length); Array.Clear(prices, 0, prices.Length); owned[0] = true; Notify();
        if (!IsCurrent() || string.IsNullOrEmpty(player)) return;
        PlayFabClientAPI.GetUserInventory(new GetUserInventoryRequest(), result => {
            if (!Current(request, player)) return;
            if (result.VirtualCurrency != null && result.VirtualCurrency.TryGetValue("GD", out int gold)) GoldBalance = gold;
            if (result.Inventory != null) foreach (var item in result.Inventory) if (item != null && item.CatalogVersion == Catalog)
                for (int i = 1; i < ItemIds.Length; i++) if (item.ItemId == ItemIds[i]) owned[i] = true;
            inventoryLoaded = true; Notify();
        }, error => { if (Current(request, player)) Notify(); });
        PlayFabClientAPI.GetUserData(new GetUserDataRequest { Keys = new List<string> { SelectedKey } }, result => {
            if (!Current(request, player)) return;
            if (result.Data != null && result.Data.TryGetValue(SelectedKey, out var entry) && entry != null)
                for (int i = 0; i < ItemIds.Length; i++) if (entry.Value == ItemIds[i]) selected = i;
            selectionLoaded = true; Notify();
        }, error => { if (Current(request, player)) Notify(); });
        PlayFabClientAPI.GetCatalogItems(new GetCatalogItemsRequest { CatalogVersion = Catalog }, result => {
            if (!Current(request, player)) return;
            if (result.Catalog != null) foreach (var item in result.Catalog) if (item != null && item.VirtualCurrencyPrices != null && item.VirtualCurrencyPrices.TryGetValue("GD", out var price))
                for (int i = 1; i < ItemIds.Length; i++) if (item.ItemId == ItemIds[i]) prices[i] = price;
            catalogLoaded = true; Notify();
        }, error => { if (Current(request, player)) Notify(); });
    }

    public static void Select(int index, Action<bool, string> completed)
    {
        if (!Ready || !IsOwned(index)) { completed?.Invoke(false, "This character is locked."); return; }
        string player = accountId; int request = generation;
        PlayFabClientAPI.UpdateUserData(new UpdateUserDataRequest { Data = new Dictionary<string, string> { { SelectedKey, ItemIds[index] } } }, result => {
            if (!Current(request, player)) return;
            selected = index; Notify(); completed?.Invoke(true, "Character selected.");
        }, error => { if (Current(request, player)) completed?.Invoke(false, "Could not save your selection. Please try again."); });
    }
    public static void Purchase(int index, Action<bool, string> completed)
    {
        if (!Ready || !CatalogReady || index <= 0 || index >= ItemIds.Length || IsOwned(index) || Price(index) == 0)
        { completed?.Invoke(false, "Character purchase is unavailable."); return; }
        string player = accountId; int request = generation;
        string ticket = PlayFabSettings.staticPlayer.ClientSessionTicket;
        PlayFabClientAPI.ExecuteCloudScript(new ExecuteCloudScriptRequest { FunctionName = "purchaseCharacter", FunctionParameter = new PurchaseRequest { itemId = ItemIds[index], sessionTicket = ticket } }, result => {
            if (!Current(request, player)) return;
            PurchaseResponse response = null;
            try { if (result.Error == null && result.FunctionResult is string json) response = JsonUtility.FromJson<PurchaseResponse>(json); } catch (Exception) { }
            if (response != null && response.ok) { if (!response.alreadyOwned) UIAudio.Reward(); Refresh(); completed?.Invoke(true, "Character purchased. Select it after your inventory refreshes."); }
            else { UIAudio.Error(); completed?.Invoke(false, response != null && !string.IsNullOrEmpty(response.message) ? response.message : "Could not confirm the purchase. Refresh your inventory before trying again."); }
        }, error => { if (Current(request, player)) { UIAudio.Error(); completed?.Invoke(false, "Could not confirm the purchase. Refresh your inventory before trying again."); } });
    }
    public static byte[] CreateToken() => Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Token { character = Selected }));
    public static int FromToken(byte[] data)
    {
        if (data == null || data.Length == 0 || data.Length > 512) return 0;
        try { var token = JsonUtility.FromJson<Token>(Encoding.UTF8.GetString(data)); return token != null && token.character >= 0 && token.character < Names.Length ? token.character : 0; }
        catch (Exception) { return 0; }
    }
}
