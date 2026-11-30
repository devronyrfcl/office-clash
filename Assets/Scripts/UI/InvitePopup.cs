using System;
using TMPro;
using UnityEngine;

// Presentation for an invitation. The invitation transport supplies the
// callbacks; this component never starts or joins a match by itself.
public class InvitePopup : MonoBehaviour
{
    [SerializeField] GameObject popup;
    [SerializeField] TMP_Text message;
    Action accept;
    Action decline;

    public bool Show(string inviterName, Action onAccept, Action onDecline)
    {
        if (popup == null || message == null || onAccept == null || onDecline == null || popup.activeSelf) return false;
        accept = onAccept;
        decline = onDecline;
        message.text = (string.IsNullOrWhiteSpace(inviterName) ? "A player" : inviterName) + " invited you to play!";
        popup.SetActive(true);
        popup.transform.SetAsLastSibling();
        return true;
    }

    public void Accept() { Complete(true); }
    public void Decline() { Complete(false); }

    void Complete(bool accepted)
    {
        if (popup == null || !popup.activeSelf) return;
        Action callback = accepted ? accept : decline;
        accept = null;
        decline = null;
        popup.SetActive(false);
        callback?.Invoke();
    }
}
