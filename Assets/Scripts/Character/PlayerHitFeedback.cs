using System.Collections;
using System.Collections.Generic;
using Cinemachine;
using MoreMountains.Feedbacks;
using UnityEngine;
using UnityEngine.Events;

[DisallowMultipleComponent]
public class PlayerHitFeedback : MonoBehaviour
{
    [SerializeField] float flashDuration = .12f;
    [SerializeField] float lightShakeAmplitude = .035f;
    [SerializeField] float heavyShakeAmplitude = .075f;
    MMF_Player visualFeedback, localFeedback;
    MMF_CameraShake cameraFeedback;
    MMF_Player jumpFeedback, landingFeedback, localLandingFeedback;
    Vector3 movementPosition;
    Coroutine flash;
    Material flashMaterial;
    readonly List<FlashTarget> flashingRenderers = new List<FlashTarget>();

    struct FlashTarget
    {
        public Renderer renderer;
        public Material[] materials;
    }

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
        flashMaterial = Resources.Load<Material>("HitFlash");
        var flashEvent = new MMF_Events { Label = "Character hit flash", PlayEvents = new UnityEvent() };
        flashEvent.PlayEvents.AddListener(BeginFlash);
        visualFeedback = CreatePlayer("Feel - Character Hit", flashEvent);
        cameraFeedback = new MMF_CameraShake { Label = "Local damage shake", Channel = FeelHitCameraShake.Channel };
        var vibration = new MMF_Events { Label = "Settings-controlled vibration", PlayEvents = new UnityEvent() };
        vibration.PlayEvents.AddListener(() => { if (AudioManager.Instance != null) AudioManager.Instance.Vibrate(); });
        localFeedback = CreatePlayer("Feel - Local Damage", cameraFeedback, vibration);
    }

    public void Play(bool heavy, bool localPlayer)
    {
        if (!isActiveAndEnabled || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        if (visualFeedback == null) Initialize();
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
        if (flashMaterial != null) flash = StartCoroutine(Flash());
    }

    IEnumerator Flash()
    {
        var owner = GetComponent<PlayerHealth>();
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer)) continue;
            if (renderer.GetComponentInParent<ThrowableItem>() != null || renderer.GetComponentInParent<PlayerHealth>() != owner) continue;
            var materials = renderer.sharedMaterials;
            if (materials.Length == 0) continue;
            flashingRenderers.Add(new FlashTarget { renderer = renderer, materials = materials });
            var replacement = new Material[materials.Length];
            for (int i = 0; i < replacement.Length; i++) replacement[i] = flashMaterial;
            renderer.sharedMaterials = replacement;
        }
        yield return new WaitForSecondsRealtime(flashDuration);
        RestoreMaterials();
        flash = null;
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
}
