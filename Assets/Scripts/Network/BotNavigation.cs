using UnityEngine;
using UnityEngine.AI;

// Supplies steering to the existing ragdoll motor; never moves a transform or a human player.
public class BotNavigation : MonoBehaviour
{
    NavMeshPath path;
    NavMeshPath query;
    readonly Vector3[] corners = new Vector3[96];
    readonly RaycastHit[] hits = new RaycastHit[32];
    Vector3 destination, progressPosition;
    int corner, cornerCount;
    float nextPathTime, progressTime, detourUntil;
    int detourSide = 1;
    public bool Stuck { get; private set; }

    void Awake() => Initialize();

    public void Initialize()
    {
        // Native NavMesh objects cannot be created in MonoBehaviour field initializers.
        // Also cover editor domain reloads and queries made before Awake.
        if (path == null) path = new NavMeshPath();
        if (query == null) query = new NavMeshPath();
    }

    public bool Reachable(Vector3 target, out float length)
    {
        Initialize();
        length = float.MaxValue;
        if (!NavMesh.SamplePosition(transform.position, out var start, 2f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(target, out var end, 2f, NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, query) ||
            query.status != NavMeshPathStatus.PathComplete) return false;
        int count = query.GetCornersNonAlloc(corners);
        length = 0f;
        for (int i = 1; i < count; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
        return count > 0;
    }

    public Vector3 Steer(Vector3 target, float stoppingDistance, NetworkPlayer owner)
    {
        Initialize();
        float now = Time.time;
        Vector3 flatTarget = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
        if (flatTarget.magnitude <= stoppingDistance &&
            NavMesh.SamplePosition(transform.position, out var stopStart, 2f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(target, out var stopEnd, 2f, NavMesh.AllAreas) &&
            !NavMesh.Raycast(stopStart.position, stopEnd.position, out _, NavMesh.AllAreas))
        {
            progressTime = now; progressPosition = transform.position; Stuck = false;
            return Vector3.zero;
        }
        if (now >= nextPathTime || (target - destination).sqrMagnitude > 2.25f)
        {
            destination = target;
            nextPathTime = now + .35f + (owner.BotProfileSeed % 7) * .02f;
            cornerCount = 0;
            if (NavMesh.SamplePosition(transform.position, out var start, 2f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(target, out var end, 2f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                cornerCount = path.GetCornersNonAlloc(corners);
                corner = cornerCount > 1 ? 1 : 0;
            }
        }
        // Reachable() uses a separate path, so recover the movement path's corners here.
        if (cornerCount == 0) return Vector3.zero;
        cornerCount = path.GetCornersNonAlloc(corners);
        while (corner < cornerCount - 1 && FlatDistance(corners[corner], transform.position) < .6f) corner++;
        Vector3 direction = Vector3.ProjectOnPlane(corners[corner] - transform.position, Vector3.up).normalized;
        Vector3 pathDirection = direction;
        if ((transform.position - progressPosition).sqrMagnitude > .16f) { progressPosition = transform.position; progressTime = now; Stuck = false; }
        else if (now - progressTime > 2f)
        {
            Stuck = true;
            detourSide = -detourSide;
            detourUntil = now + .8f;
            nextPathTime = 0f;
            progressTime = now;
        }
        if (now < detourUntil) direction = (direction * .2f + Vector3.Cross(Vector3.up, direction) * detourSide).normalized;
        Vector3 separation = Vector3.zero;
        foreach (var candidate in PlayerHealth.All)
        {
            if (candidate == null || candidate.Object == null || !candidate.Object.IsValid || candidate.Runner != owner.Runner || candidate.gameObject == gameObject || candidate.IsEliminated) continue;
            Vector3 away = Vector3.ProjectOnPlane(transform.position - candidate.transform.position, Vector3.up);
            float distance = away.magnitude;
            if (distance > .01f && distance < 1.65f) separation += away / distance * (1.65f - distance) * 1.3f;
        }
        direction = (direction + separation).normalized;
        // Local avoidance handles other characters and freshly moved props between path updates.
        if (Blocked(direction, owner))
        {
            Vector3 left = Quaternion.AngleAxis(-65f, Vector3.up) * direction;
            Vector3 right = Quaternion.AngleAxis(65f, Vector3.up) * direction;
            if (!Blocked(left, owner)) direction = left;
            else if (!Blocked(right, owner)) direction = right;
            else return Vector3.zero;
        }
        if (!NavMesh.SamplePosition(transform.position, out var current, 1.5f, NavMesh.AllAreas)) return Vector3.zero;
        if (NavMesh.Raycast(current.position, current.position + direction * .65f, out _, NavMesh.AllAreas))
        {
            if (Blocked(pathDirection, owner) || NavMesh.Raycast(current.position, current.position + pathDirection * .65f, out _, NavMesh.AllAreas)) return Vector3.zero;
            direction = pathDirection;
        }
        return direction * Mathf.Clamp(flatTarget.magnitude / 2f, .35f, 1f);
    }

    bool Blocked(Vector3 direction, NetworkPlayer owner)
    {
        int count = Physics.SphereCastNonAlloc(transform.position + Vector3.up * .65f, .32f, direction, hits, .85f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var collider = hits[i].collider;
            if (collider == null || IsOwnCollider(collider, owner) || collider.GetComponent<GameplayFloor>() != null) continue;
            var character = collider.GetComponentInParent<NetworkPlayer>();
            if (character != null && character == owner) continue;
            return true;
        }
        return false;
    }

    public static float FlatDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
    public static Vector2 EncodeMovement(Vector3 direction) => new Vector2(-direction.x, -direction.z);

    public static bool IsOwnCollider(Collider collider, NetworkPlayer owner)
    {
        if (collider.transform.IsChildOf(owner.transform)) return true;
        foreach (var hand in owner.Hands)
            if (hand != null && hand.HeldBody != null && collider.transform.IsChildOf(hand.HeldBody.transform)) return true;
        return false;
    }
}
