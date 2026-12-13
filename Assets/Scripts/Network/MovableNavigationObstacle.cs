using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshObstacle))]
public class MovableNavigationObstacle : MonoBehaviour
{
    NavMeshObstacle obstacle;
    ThrowableItem item;
    Rigidbody body;
    float nextCheck;

    void Awake()
    {
        obstacle = GetComponent<NavMeshObstacle>();
        item = GetComponent<ThrowableItem>();
        body = GetComponent<Rigidbody>();
    }

    void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + .2f;
        bool blocks = item != null && item.Object != null && item.Object.IsValid && item.HasStateAuthority &&
            !item.IsPocketed && body != null && !HandGrabHandler.IsBodyHeld(body) && body.linearVelocity.sqrMagnitude < .25f;
        if (obstacle.enabled != blocks) obstacle.enabled = blocks;
    }
}
