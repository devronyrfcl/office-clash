using System.Collections.Generic;
using CartoonFX;
using UnityEngine;

[CreateAssetMenu(menuName = "Office Clash/Hit Effects")]
public class HitEffects : ScriptableObject
{
    public GameObject lightHitPrefab;
    public GameObject heavyHitPrefab;
    public GameObject jumpPrefab;
    public GameObject landingPrefab;
    [Min(.1f)] public float jumpScale = .25f;
    [Min(.1f)] public float landingScale = .45f;
    [Min(.1f)] public float lightHitScale = .9f;
    [Min(.1f)] public float heavyHitScale = 1.2f;
    [Min(0f)] public float cameraOffset = .4f;
    [Min(1)] public int maximumActiveEffects = 24;

    static HitEffects settings;
    static bool warnedMissingSettings;
    static readonly List<GameObject> activeEffects = new List<GameObject>();
    static readonly RaycastHit[] groundHits = new RaycastHit[24];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        activeEffects.Clear();
        warnedMissingSettings = false;
        settings = Resources.Load<HitEffects>("HitEffects");
    }

    public static void Play(Vector3 position, Vector3 normal, bool heavy)
    {
        if (!LoadSettings()) return;
        Vector3 direction = normal.sqrMagnitude > .001f ? normal.normalized : Vector3.up;
        position += direction * .06f;
        var camera = Camera.main;
        if (camera != null) position += (camera.transform.position - position).normalized * settings.cameraOffset;
        Quaternion rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
        Spawn(heavy ? settings.heavyHitPrefab : settings.lightHitPrefab, position, rotation,
            heavy ? settings.heavyHitScale : settings.lightHitScale, heavy ? "Heavy Hit FX" : "Light Hit FX");
    }

    public static void PlayJump(bool landing, Vector3 position)
    {
        if (!LoadSettings()) return;
        int count = Physics.RaycastNonAlloc(position + Vector3.up * .3f, Vector3.down, groundHits, 3f, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider.GetComponentInParent<NetworkPlayer>() != null || hit.normal.y < .5f || hit.distance >= nearest) continue;
            nearest = hit.distance;
            position = hit.point + Vector3.up * .04f;
        }
        Spawn(landing ? settings.landingPrefab : settings.jumpPrefab, position, Quaternion.identity,
            landing ? settings.landingScale : settings.jumpScale, landing ? "Landing FX" : "Jump FX");
    }

    static bool LoadSettings()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return false;
        if (settings == null) settings = Resources.Load<HitEffects>("HitEffects");
        if (settings == null)
        {
            if (!warnedMissingSettings) Debug.LogWarning("Hit particles could not load Resources/HitEffects.");
            warnedMissingSettings = true;
            return false;
        }
        return true;
    }

    static void Spawn(GameObject prefab, Vector3 position, Quaternion rotation, float scale, string label)
    {
        activeEffects.RemoveAll(effect => effect == null);
        if (activeEffects.Count >= settings.maximumActiveEffects) return;
        if (prefab == null) return;
        var instance = Instantiate(prefab, position, rotation);
        instance.name = label;
        instance.transform.localScale = prefab.transform.localScale * scale;
        instance.SetActive(true);
        foreach (var effect in instance.GetComponentsInChildren<CFXR_Effect>(true))
        {
            effect.clearBehavior = CFXR_Effect.ClearBehavior.Destroy;
            if (effect.cameraShake != null) effect.cameraShake.enabled = false;
        }
        foreach (var particles in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = particles.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        activeEffects.Add(instance);
        Destroy(instance, 4f);
    }
}
