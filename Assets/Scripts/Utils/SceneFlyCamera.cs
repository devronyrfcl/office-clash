using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class SceneFlyCamera : MonoBehaviour
{
    [SerializeField, Min(0f)] float moveSpeed = 9f;
    [SerializeField, Min(1f)] float boostMultiplier = 2.5f;
    [SerializeField, Min(0f)] float mouseSensitivity = 2.5f;

    Camera sceneCamera;
    Vector3 overviewPosition;
    Quaternion overviewRotation;
    bool overviewOrthographic;
    bool hasMouseCapture;
    float pitch;
    float yaw;

    void Awake()
    {
        sceneCamera = GetComponent<Camera>();
        overviewPosition = transform.position;
        overviewRotation = transform.rotation;
        overviewOrthographic = sceneCamera.orthographic;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.R))
        {
            ReleaseMouse();
            transform.SetPositionAndRotation(overviewPosition, overviewRotation);
            sceneCamera.orthographic = overviewOrthographic;
            return;
        }

        if (hasMouseCapture && (Input.GetKeyDown(KeyCode.Escape) || Cursor.lockState != CursorLockMode.Locked))
        {
            ReleaseMouse();
            return;
        }

        if (!hasMouseCapture)
        {
            if (Application.isFocused && Input.GetMouseButtonDown(1))
                CaptureMouse();

            return;
        }

        Vector2 look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
        Vector3 movement = new Vector3(
            KeyAxis(KeyCode.A, KeyCode.D),
            KeyAxis(KeyCode.Q, KeyCode.E),
            KeyAxis(KeyCode.S, KeyCode.W));
        bool boost = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        ApplyFlightInput(movement, look, boost, Time.unscaledDeltaTime);
    }

    void CaptureMouse()
    {
        Vector3 angles = transform.eulerAngles;
        pitch = Mathf.DeltaAngle(0f, angles.x);
        yaw = angles.y;
        sceneCamera.orthographic = false;
        hasMouseCapture = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void ReleaseMouse()
    {
        if (!hasMouseCapture)
            return;

        hasMouseCapture = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused)
            ReleaseMouse();
    }

    void OnDisable()
    {
        ReleaseMouse();
    }

    void ApplyFlightInput(Vector3 movement, Vector2 look, bool boost, float deltaTime)
    {
        pitch = Mathf.Clamp(pitch - look.y * mouseSensitivity, -89f, 89f);
        yaw = Mathf.Repeat(yaw + look.x * mouseSensitivity, 360f);
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

        movement = Vector3.ClampMagnitude(movement, 1f);
        Vector3 direction = transform.right * movement.x + Vector3.up * movement.y + transform.forward * movement.z;
        float speed = boost ? moveSpeed * boostMultiplier : moveSpeed;
        transform.position += direction * (speed * deltaTime);
    }

    static float KeyAxis(KeyCode negative, KeyCode positive)
    {
        return (Input.GetKey(positive) ? 1f : 0f) - (Input.GetKey(negative) ? 1f : 0f);
    }
}
