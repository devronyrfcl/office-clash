using UnityEngine;
using UnityEngine.AI;

public class MapNavigation : MonoBehaviour
{
    [SerializeField] NavMeshData navigationData;
    NavMeshDataInstance instance;

    void OnEnable()
    {
        if (navigationData != null && !instance.valid) instance = NavMesh.AddNavMeshData(navigationData);
    }

    void OnDisable()
    {
        if (instance.valid) instance.Remove();
    }
}
