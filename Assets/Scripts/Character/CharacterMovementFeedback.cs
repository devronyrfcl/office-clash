using MoreMountains.Feedbacks;
using UnityEngine;

// FeelWheel smoke and ground dust, driven locally by replicated character motion on every peer.
public class CharacterMovementFeedback : MonoBehaviour
{
    [SerializeField] MMF_Player movingFeedback;
    [SerializeField] MMF_Player stoppingFeedback;
    [SerializeField] ParticleSystem smoke;
    [SerializeField] GameObject groundDust;
    [SerializeField] SpriteRenderer[] dustSprites;
    [SerializeField] float minimumSpeed = .28f;
    readonly RaycastHit[] groundHits = new RaycastHit[24];
    NetworkPlayer owner;
    PlayerHealth health;
    Vector3 lastPosition;
    float smoothedSpeed;
    bool moving, initialized;

    void Awake()
    {
        owner = GetComponentInParent<NetworkPlayer>();
        health = GetComponentInParent<PlayerHealth>();
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { enabled = false; return; }
        movingFeedback.Initialization();
        stoppingFeedback.Initialization();
        initialized = true;
        if (dustSprites != null) foreach (var sprite in dustSprites)
            if (sprite != null) sprite.transform.localRotation = Quaternion.Euler(90f, 0f, -90f);
        lastPosition = owner != null ? owner.transform.position : transform.position;
        ClearEffects();
    }

    void LateUpdate()
    {
        if (owner == null || owner.Object == null || !owner.Object.IsValid) { SetMoving(false); return; }
        Vector3 position = owner.transform.position;
        float delta = Time.deltaTime;
        float displacement = Vector3.ProjectOnPlane(position - lastPosition, Vector3.up).magnitude;
        float measuredSpeed = delta > .0001f ? displacement / delta : 0f;
        lastPosition = position;
        // Ignore teleport/spawn jumps instead of making a burst across the entire map.
        if (displacement > 2f) { smoothedSpeed = 0f; ClearEffects(); return; }
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, measuredSpeed, 1f - Mathf.Exp(-12f * delta));
        float speed = Mathf.Max(smoothedSpeed, owner.networkedMovementSpeed / .4f);
        bool grounded = TryGround(position, out var surface);
        bool canMove = owner.IsActiveRagdoll && health != null && !health.IsEliminated;
        if (grounded)
        {
            transform.position = surface.point + surface.normal * .045f;
            Vector3 forward = Vector3.ProjectOnPlane(owner.transform.forward, surface.normal);
            transform.rotation = forward.sqrMagnitude > .001f ? Quaternion.LookRotation(forward, surface.normal) : Quaternion.identity;
        }
        bool shouldMove = grounded && canMove && speed >= minimumSpeed;
        SetMoving(shouldMove);
    }

    bool TryGround(Vector3 position, out RaycastHit surface)
    {
        int count = Physics.RaycastNonAlloc(position + Vector3.up * .15f, Vector3.down, groundHits, .8f, ~0, QueryTriggerInteraction.Ignore);
        surface = default;
        float nearest = .7f;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider == null || hit.normal.y < .65f || hit.distance >= nearest ||
                hit.collider.GetComponentInParent<NetworkPlayer>() != null || hit.collider.GetComponentInParent<ThrowableItem>() != null) continue;
            nearest = hit.distance;
            surface = hit;
        }
        return surface.collider != null;
    }

    void SetMoving(bool value)
    {
        if (!initialized || moving == value) return;
        moving = value;
        if (moving) movingFeedback.PlayFeedbacks();
        else
        {
            movingFeedback.StopFeedbacks();
            stoppingFeedback.PlayFeedbacks();
        }
    }

    void ClearEffects()
    {
        moving = false;
        if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (groundDust != null) groundDust.SetActive(false);
    }

    void OnDisable()
    {
        if (initialized) { movingFeedback.StopFeedbacks(); stoppingFeedback.StopFeedbacks(); }
        ClearEffects();
    }
}
