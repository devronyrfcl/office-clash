using UnityEngine;

public static class CameraRelativeInput
{
    public static Vector2 Movement(Vector2 input, Quaternion cameraRotation)
    {
        Vector3 direction = WorldDirection(input, cameraRotation);
        // The ragdoll joint reverses yaw, so movement uses the mirrored X convention.
        return new Vector2(-direction.x, -direction.z);
    }

    public static Vector2 Aim(Vector2 input, Quaternion cameraRotation)
    {
        Vector3 direction = WorldDirection(input, cameraRotation);
        return new Vector2(direction.x, -direction.z);
    }

    static Vector3 WorldDirection(Vector2 input, Quaternion rotation)
    {
        Vector3 forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
        if (forward.sqrMagnitude < .0001f)
            forward = Vector3.ProjectOnPlane(rotation * Vector3.up, Vector3.up);
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        return right * input.x + forward * input.y;
    }
}
