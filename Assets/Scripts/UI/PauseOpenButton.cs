using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class PauseOpenButton : MonoBehaviour
{
    Button button;
    void Awake() { button = GetComponent<Button>(); button.onClick.AddListener(Open); }
    void OnDestroy() { if (button != null) button.onClick.RemoveListener(Open); }
    void Open()
    {
        var menu = GetComponentInParent<Canvas>()?.GetComponent<MatchPauseMenu>();
        if (menu != null) menu.Open();
    }
}
