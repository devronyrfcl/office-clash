using System.Collections;
using System.Collections.Generic;
using Cinemachine;
using MoreMountains.Feedbacks;
using UnityEngine;
using UnityEngine.Events;

[DisallowMultipleComponent]
public class PlayerHitFeedback : MonoBehaviour
{
    [SerializeField] float flashDuration = .24f;
    [SerializeField] float lightShakeAmplitude = .035f;
    [SerializeField] float heavyShakeAmplitude = .075f;
    MMF_Player visualFeedback, localFeedback;
    MMF_CameraShake cameraFeedback;
    MMF_Player jumpFeedback, landingFeedback, localLandingFeedback;
    Vector3 movementPosition;
    Coroutine flash;
    float damageFraction;
    readonly Dictionary<Material, TintMaterial> tintMaterials = new Dictionary<Material, TintMaterial>();
    readonly List<FlashTarget> flashingRenderers = new List<FlashTarget>();

    struct FlashTarget
    {
        public Renderer renderer;
        public Material[] materials;
    }

    class TintMaterial
    {
        public Material material;
        public int colorProperty;
        public bool hasColor, hasEmission;
        public Color originalColor, originalEmission;
    }

    public static float DamageTintStrength(float fraction) => Mathf.InverseLerp(.03f, .4f, fraction);

    MMF_Player CreatePlayer(string label, params MMF_Feedback[] feedbacks)
    {
        var child = new GameObject(label);
        child.SetActive(false);
        child.transform.SetParent(transform, false);
        var player = child.AddComponent<MMF_Player>();
        player.AutoInitialization = false;
        player.InitializationMode = MMFeedbacks.InitializationModes.Script;
        player.FeedbacksList = new List<MMF_Feedback>(feedbacks);
        player.Events = new MMFeedbacksEvents();
        player.Events.Initialization();
        child.SetActive(true);
        player.Initialization();
        return player;
    }

    void Initialize()
    {
        var flashEvent = new MMF_Events { Label = "Character hit flash", PlayEvents = new UnityEvent() };
        flashEvent.PlayEvents.AddListener(BeginFlash);
        visualFeedback = CreatePlayer("Feel - Character Hit", flashEvent);
        cameraFeedback = new MMF_CameraShake { Label = "Local damage shake", Channel = FeelHitCameraShake.Channel };
        var vibration = new MMF_Events { Label = "Settings-controlled vibration", PlayEvents = new UnityEvent() };
        vibration.PlayEvents.AddListener(() => { if (AudioManager.Instance != null) AudioManager.Instance.Vibrate(); });
        localFeedback = CreatePlayer("Feel - Local Damage", cameraFeedback, vibration);
    }

    public void Play(bool heavy, bool localPlayer, float healthFractionLost = .2f)
    {
        if (!isActiveAndEnabled || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        if (visualFeedback == null) Initialize();
        damageFraction = Mathf.Clamp01(healthFractionLost);
        visualFeedback.PlayFeedbacks();
        if (!localPlayer) return;
        EnsureCameraShake();
        cameraFeedback.CameraShakeProperties = new MMCameraShakeProperties(heavy ? .18f : .12f,
            heavy ? heavyShakeAmplitude : lightShakeAmplitude, 28f);
        localFeedback.PlayFeedbacks();
    }

    public void PlayJump(bool landing, Vector3 position, bool localPlayer)
    {
        if (!isActiveAndEnabled || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        if (jumpFeedback == null)
        {
            var takeoff = new MMF_Events { Label = "Takeoff poof", PlayEvents = new UnityEvent() };
            takeoff.PlayEvents.AddListener(() => HitEffects.PlayJump(false, movementPosition));
            jumpFeedback = CreatePlayer("Feel - Jump", takeoff);
            var touchdown = new MMF_Events { Label = "Landing ground burst", PlayEvents = new UnityEvent() };
            touchdown.PlayEvents.AddListener(() => HitEffects.PlayJump(true, movementPosition));
            landingFeedback = CreatePlayer("Feel - Landing", touchdown);
            localLandingFeedback = CreatePlayer("Feel - Local Landing", new MMF_CameraShake {
                Label = "Soft landing bump", Channel = FeelHitCameraShake.Channel,
                CameraShakeProperties = new MMCameraShakeProperties(.1f, .014f, 22f)
            });
        }
        movementPosition = position;
        (landing ? landingFeedback : jumpFeedback).PlayFeedbacks();
        if (landing && localPlayer)
        {
            EnsureCameraShake();
            localLandingFeedback.PlayFeedbacks();
        }
    }

    static void EnsureCameraShake()
    {
        var camera = FindAnyObjectByType<CinemachineVirtualCamera>();
        if (camera != null && camera.GetComponent<FeelHitCameraShake>() == null)
            camera.gameObject.AddComponent<FeelHitCameraShake>();
    }

    void BeginFlash()
    {
        if (flash != null) StopCoroutine(flash);
        RestoreMaterials();
        flash = StartCoroutine(Flash());
    }

    IEnumerator Flash()
    {
        CollectFlashRenderers();
        float strength = DamageTintStrength(damageFraction);
        float duration = Mathf.Max(.16f, flashDuration) + strength * .14f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            float progress = Mathf.Clamp01(elapsed / duration);
            float pulse = strength >= .5f ? Mathf.Lerp(.35f, 1f, .5f + .5f * Mathf.Cos(progress * Mathf.PI * 4f)) : 1f;
            SetTint(strength, (1f - progress) * pulse);
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }
        RestoreMaterials();
        flash = null;
    }

    void CollectFlashRenderers()
    {
        var owner = GetComponent<PlayerHealth>();
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer)) continue;
            if (renderer.GetComponentInParent<Canvas>() != null) continue;
            if (renderer.GetComponentInParent<ThrowableItem>() != null || renderer.GetComponentInParent<PlayerHealth>() != owner) continue;
            var materials = renderer.sharedMaterials;
            if (materials.Length == 0) continue;
            flashingRenderers.Add(new FlashTarget { renderer = renderer, materials = materials });
            var replacement = new Material[materials.Length];
            for (int i = 0; i < replacement.Length; i++) replacement[i] = GetTintMaterial(materials[i]);
            renderer.sharedMaterials = replacement;
        }
    }

#if UNITY_EDITOR
    public void PreviewDamageTint(float healthFractionLost)
    {
        RestoreMaterials();
        CollectFlashRenderers();
        SetTint(DamageTintStrength(healthFractionLost), 1f);
    }

    public void ClearDamageTintPreview() => RestoreMaterials();
#endif

    Material GetTintMaterial(Material source)
    {
        if (source == null) return null;
        if (tintMaterials.TryGetValue(source, out var cached)) return cached.material;
        var entry = new TintMaterial { material = new Material(source) { name = source.name + " (Damage Tint)", hideFlags = HideFlags.HideAndDontSave } };
        entry.colorProperty = source.HasProperty("_BaseColor") ? Shader.PropertyToID("_BaseColor") : Shader.PropertyToID("_Color");
        entry.hasColor = source.HasProperty(entry.colorProperty);
        entry.originalColor = entry.hasColor ? source.GetColor(entry.colorProperty) : Color.white;
        entry.hasEmission = source.HasProperty("_EmissionColor");
        if (entry.hasEmission)
        {
            entry.originalEmission = source.GetColor("_EmissionColor");
            entry.material.EnableKeyword("_EMISSION");
        }
        tintMaterials.Add(source, entry);
        return entry.material;
    }

    void SetTint(float strength, float pulse)
    {
        Color red = Color.Lerp(new Color(1f, .24f, .16f), new Color(2f, .025f, .015f), strength);
        foreach (var entry in tintMaterials.Values)
        {
            if (entry.material == null) continue;
            if (entry.hasColor)
            {
                var tinted = Color.Lerp(entry.originalColor, red, Mathf.Lerp(.55f, .95f, strength) * pulse);
                tinted.a = entry.originalColor.a;
                entry.material.SetColor(entry.colorProperty, tinted);
            }
            // Emission keeps the red readable on dark clothing and in dim rooms.
            if (entry.hasEmission) entry.material.SetColor("_EmissionColor", entry.originalEmission +
                new Color(1f, .015f, .005f) * (Mathf.Lerp(.15f, 1.25f, strength) * pulse));
        }
    }

    void RestoreMaterials()
    {
        foreach (var target in flashingRenderers)
            if (target.renderer != null) target.renderer.sharedMaterials = target.materials;
        flashingRenderers.Clear();
    }

    void OnDisable()
    {
        if (flash != null) StopCoroutine(flash);
        flash = null;
        RestoreMaterials();
    }

    void OnDestroy()
    {
        RestoreMaterials();
        foreach (var entry in tintMaterials.Values)
        {
            if (entry.material == null) continue;
#if UNITY_EDITOR
            if (!Application.isPlaying) DestroyImmediate(entry.material);
            else
#endif
                Destroy(entry.material);
        }
        tintMaterials.Clear();
    }
}
