using UnityEngine;

// A lightweight idle for preview models that were supplied without animation clips.
public class CharacterPreviewIdle : MonoBehaviour
{
    Vector3 initialScale;
    Quaternion initialRotation;

    void Awake()
    {
        initialScale = transform.localScale;
        initialRotation = transform.localRotation;
        foreach (Transform bone in GetComponentsInChildren<Transform>(true))
        {
            if (bone.name == "upperarm.l") bone.Rotate(Vector3.forward, -55f, Space.World);
            else if (bone.name == "upperarm.r") bone.Rotate(Vector3.forward, 55f, Space.World);
        }
    }

    void Update()
    {
        float breathing = Mathf.Sin(Time.time * 2f);
        transform.localScale = Vector3.Scale(initialScale, new Vector3(1f - breathing * .004f, 1f + breathing * .008f, 1f - breathing * .004f));
        transform.localRotation = initialRotation * Quaternion.Euler(0f, Mathf.Sin(Time.time * .9f) * 2f, Mathf.Sin(Time.time * 1.1f) * .7f);
    }
}
