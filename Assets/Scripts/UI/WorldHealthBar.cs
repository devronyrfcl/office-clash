using TMPro;
using UnityEngine;
using UnityEngine.UI;

//Health bar above a character. Lives on a world space canvas inside the player prefab,
//follows the player and always faces the camera. The local player sees the HUD bar instead
public class WorldHealthBar : MonoBehaviour
{
    [SerializeField] PlayerHealth health;
    [SerializeField] Slider slider;
    [SerializeField] Image fill;
    [SerializeField] Canvas canvas;
    [SerializeField] TMP_Text healthValue;
    [SerializeField] TMP_Text playerName;
    [SerializeField] TMP_Text levelText;
    [SerializeField] Image avatarImage;
    [SerializeField] Sprite[] botAvatars;
    static readonly string[] BotNames = { "Rafi", "Maya", "Nabil", "Asha", "Tanvir", "Riya", "Sami", "Nila", "Arif", "Tisha", "Fahim", "Nora", "Zara", "Rohan", "Mina", "Adil" };
    NetworkPlayer networkPlayer;
    int shownSeed = -1;
    bool profileShown;

    //Height above the player's root, the ragdoll root is around the hips
    [SerializeField] float height = 2.4f;

    [SerializeField] bool hideForLocalPlayer = true;

    [SerializeField] Color fullColor = new Color(0.25f, 0.9f, 0.3f);
    [SerializeField] Color halfColor = new Color(1f, 0.85f, 0.15f);
    [SerializeField] Color lowColor = new Color(0.95f, 0.2f, 0.15f);

    Camera cachedCamera;
    void Awake() { if (health != null) networkPlayer = health.GetComponent<NetworkPlayer>(); }

    void LateUpdate()
    {
        bool isSpawned = health != null && health.Object != null && health.Object.IsValid;

        bool isVisible = isSpawned && !health.IsEliminated && !(hideForLocalPlayer && health.Object.HasInputAuthority);

        canvas.enabled = isVisible;

        if (!isVisible)
            return;

        UpdateProfile();
        if (cachedCamera == null)
            cachedCamera = Camera.main;

        //Stay upright above the player even when the body is ragdolling, and face the camera
        transform.position = health.transform.position + Vector3.up * height;

        if (cachedCamera != null)
            transform.rotation = cachedCamera.transform.rotation;

        float value = health.MaxHealth > 0 ? (float)health.Health / health.MaxHealth : 0f;

        slider.value = value;
        if (healthValue != null) healthValue.text = $"{Mathf.Max(0, health.Health)}/{health.MaxHealth}";

        fill.color = value > 0.5f ? Color.Lerp(halfColor, fullColor, (value - 0.5f) * 2f) : Color.Lerp(lowColor, halfColor, value * 2f);
    }
    void UpdateProfile()
    {
        if (networkPlayer == null || networkPlayer.Object == null || !networkPlayer.Object.IsValid) return;
        if (networkPlayer.IsBot)
        {
            int seed = networkPlayer.BotProfileSeed;
            if (seed == 0 || (profileShown && shownSeed == seed)) return;
            shownSeed = seed;
            profileShown = true;
            uint value = (uint)seed;
            if (playerName != null) playerName.text = BotNames[(int)(value % (uint)BotNames.Length)];
            if (levelText != null) levelText.text = "LV " + (1 + (value / 17u) % 20u);
            if (avatarImage != null)
            {
                avatarImage.enabled = botAvatars != null && botAvatars.Length > 0;
                if (avatarImage.enabled) avatarImage.sprite = botAvatars[(int)((value / 379u) % (uint)botAvatars.Length)];
            }
        }
        else if (!profileShown)
        {
            profileShown = true;
            // Real profile metadata is not yet synced into Fusion matches.
            if (playerName != null) playerName.text = "PLAYER " + networkPlayer.Object.InputAuthority.PlayerId;
            if (levelText != null) levelText.text = "LV --";
            if (avatarImage != null) avatarImage.enabled = false;
        }
    }

}
