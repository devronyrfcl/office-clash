using Cinemachine;
using UnityEngine;

[DisallowMultipleComponent]
public class DynamicTopDownCamera : CinemachineExtension
{
    [Header("Movement framing")]
    [SerializeField, Min(0f)] float lookAheadTime = .24f;
    [SerializeField, Min(0f)] float maximumLookAhead = .9f;
    [SerializeField, Min(.01f)] float movementSmoothing = .35f;
    [SerializeField, Min(.1f)] float speedForMaximumZoom = 2.2f;
    [SerializeField, Range(0f, 10f)] float movingFieldOfViewBonus = 3f;

    Transform previousTarget;
    Vector3 previousPosition, lead, leadVelocity;
    float zoom, zoomVelocity;
    int updatedFrame = -1;

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase camera,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize) return;
        var target = camera.Follow;
        if (target == null || target != previousTarget || deltaTime <= 0f)
        {
            ResetMotion(target);
            return;
        }
        if (updatedFrame != Time.frameCount)
        {
            float step = Mathf.Min(deltaTime, .1f);
            Vector3 displacement = target.position - previousPosition;
            previousPosition = target.position;
            // Ignore teleports and vertical jump motion when measuring travel.
            displacement.y = 0f;
            if (displacement.sqrMagnitude > 64f)
            {
                ResetMotion(target);
                return;
            }
            Vector3 velocity = Vector3.ClampMagnitude(displacement / Mathf.Max(deltaTime, .001f), 6f);
            Vector3 desiredLead = Vector3.ClampMagnitude(velocity * lookAheadTime, maximumLookAhead);
            lead = Vector3.SmoothDamp(lead, desiredLead, ref leadVelocity, movementSmoothing, Mathf.Infinity, step);
            float desiredZoom = Mathf.Clamp01(velocity.magnitude / speedForMaximumZoom) * movingFieldOfViewBonus;
            zoom = Mathf.SmoothDamp(zoom, desiredZoom, ref zoomVelocity, movementSmoothing * 2f, Mathf.Infinity, step);
            updatedFrame = Time.frameCount;
        }
        state.PositionCorrection += lead;
        var lens = state.Lens;
        lens.FieldOfView = Mathf.Clamp(lens.FieldOfView + zoom, 20f, 90f);
        state.Lens = lens;
    }

    void ResetMotion(Transform target)
    {
        previousTarget = target;
        previousPosition = target != null ? target.position : Vector3.zero;
        lead = leadVelocity = Vector3.zero;
        zoom = zoomVelocity = 0f;
        updatedFrame = Time.frameCount;
    }

    void OnDisable() { ResetMotion(null); }
}
