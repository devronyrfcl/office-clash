using UnityEngine;

// Keep the button object active so it can detect when a chair comes into range.
[RequireComponent(typeof(CanvasGroup))]
public class PushButtonVisibility : MonoBehaviour
{
    CanvasGroup group;
    void Awake() { group = GetComponent<CanvasGroup>(); SetVisible(false); }
    void Update()
    {
        NetworkPlayer player = NetworkPlayer.Local;
        SetVisible(player != null && player.CanPushChair());
    }
    void SetVisible(bool visible)
    {
        group.alpha = visible ? 1f : 0f;
        group.interactable = visible;
        group.blocksRaycasts = visible;
    }
}
