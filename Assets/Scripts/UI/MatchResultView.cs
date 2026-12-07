using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MatchResultView : MonoBehaviour
{
    Button returnButton;
    TMP_Text returnText;
    TMP_Text statsText;
    string statsSummary;
    Action returnAction;

    public void Show(string title, bool hasStats, MatchResultEntry stats, Action onReturn)
    {
        UIAudio.Play("ui_menu_popup_message", true);
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        returnAction = onReturn;
        var heading = transform.Find("Label_TitleLabel02_Orange/Text_Clear").GetComponent<TMP_Text>();
        heading.text = title;
        int placement = hasStats ? stats.Placement : 0;
        var starRoot = transform.Find("Star");
        var stars = new System.Collections.Generic.List<Image>();
        foreach (Transform child in starRoot)
            if (child.name == "Star" && child.GetComponent<Image>() != null) stars.Add(child.GetComponent<Image>());
        int count = placement == 1 ? 3 : placement == 2 ? 2 : placement == 3 ? 1 : 0;
        // Show filled stars from left to right; all are dim for fourth or below.
        stars.Sort((a, b) => ((RectTransform)a.transform).anchoredPosition.x.CompareTo(((RectTransform)b.transform).anchoredPosition.x));
        for (int i = 0; i < stars.Count; i++)
            stars[i].color = i < count ? Color.white : new Color(.25f, .25f, .25f, .6f);
        statsText = transform.Find("MatchStats").GetComponent<TMP_Text>();
        statsSummary = "PLACEMENT   " + (placement > 0 ? "#" + placement : "--") +
            "     ELIMINATIONS   " + (hasStats ? stats.Eliminations.ToString() : "--") +
            "\nDAMAGE DEALT   " + (hasStats ? stats.DamageDealt.ToString() : "--") +
            "";
        SetRewardStatus("REWARDS NOT AVAILABLE");
        returnButton = transform.Find("Button_Claim").GetComponent<Button>();
        returnText = transform.Find("Button_Claim/Text_Claim").GetComponent<TMP_Text>();
        returnButton.onClick.RemoveListener(ReturnToLobby);
        returnButton.onClick.AddListener(ReturnToLobby);
    }

    public void SetRewardStatus(string status)
    {
        if (statsText != null) statsText.text = statsSummary + "\n" + status;
    }

    public void SetReturnState(bool canLeave, int seconds)
    {
        if (returnButton == null || returnText == null) return;
        returnButton.interactable = canLeave;
        returnText.text = (canLeave ? "RETURN TO LOBBY" : "WAITING FOR PLAYERS") + "  (" + seconds + ")";
    }

    void ReturnToLobby() { returnAction?.Invoke(); }
}
