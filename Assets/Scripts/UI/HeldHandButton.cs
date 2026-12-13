using UnityEngine;
using UnityEngine.UI;

// Shows the white button artwork while the corresponding hand contains an item.
public class HeldHandButton : MonoBehaviour
{
    [SerializeField] int handIndex;
    [SerializeField] Sprite occupiedSprite;
    Image background;
    Sprite emptySprite;
    bool? shownOccupied;

    void Awake()
    {
        background = GetComponent<Image>();
        if (background != null) emptySprite = background.sprite;
    }

    void Update()
    {
        NetworkPlayer player = NetworkPlayer.Local;
        bool occupied = false;
        if (player != null && player.Object != null && player.Object.IsValid)
        {
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            occupied = inventory != null && inventory.Object != null && inventory.Object.IsValid && inventory.GetHandItem(handIndex).IsValid;
            var boxing = player.GetComponent<BoxingCombat>();
            occupied |= boxing != null && boxing.Object != null && boxing.Object.IsValid && boxing.Equipped;
        }
        if (shownOccupied == occupied) return;
        shownOccupied = occupied;
        if (background != null) background.sprite = occupied && occupiedSprite != null ? occupiedSprite : emptySprite;
    }
}
