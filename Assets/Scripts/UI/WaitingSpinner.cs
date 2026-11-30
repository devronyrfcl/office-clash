using UnityEngine;

public class WaitingSpinner : MonoBehaviour
{
    void Update() { transform.Rotate(0, 0, -180f * Time.unscaledDeltaTime); }
}
