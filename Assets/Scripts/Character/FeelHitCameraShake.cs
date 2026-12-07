using Cinemachine;
using MoreMountains.Feedbacks;
using MoreMountains.Tools;
using UnityEngine;

[DisallowMultipleComponent]
public class FeelHitCameraShake : CinemachineExtension
{
    public const int Channel = 74;
    float startedAt, duration, amplitude, frequency;

    protected override void OnEnable()
    {
        base.OnEnable();
        MMCameraShakeEvent.Unregister(OnShake);
        MMCameraShakeEvent.Register(OnShake);
    }

    void OnDisable()
    {
        MMCameraShakeEvent.Unregister(OnShake);
        duration = 0;
    }

    protected override void OnDestroy()
    {
        MMCameraShakeEvent.Unregister(OnShake);
        base.OnDestroy();
    }

    void OnShake(float seconds, float strength, float speed, float x, float y, float z,
        bool infinite, MMChannelData channel, bool unscaled)
    {
        if (!MMChannel.Match(channel, MMChannelModes.Int, Channel, null)) return;
        if (Time.unscaledTime < startedAt + duration && strength < amplitude) return;
        startedAt = Time.unscaledTime;
        duration = Mathf.Clamp(seconds, 0f, .3f);
        amplitude = Mathf.Clamp(strength, 0f, .12f);
        frequency = speed;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase camera,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Noise || duration <= 0) return;
        float elapsed = Time.unscaledTime - startedAt;
        if (elapsed >= duration) return;
        float fade = 1f - elapsed / duration;
        Vector3 offset = new Vector3(Mathf.Sin(elapsed * frequency * 2f * Mathf.PI),
            Mathf.Sin(elapsed * frequency * 1.7f * Mathf.PI), 0f) * amplitude * fade;
        state.PositionCorrection += state.CorrectedOrientation * offset;
    }
}
