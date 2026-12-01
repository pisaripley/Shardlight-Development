using UnityEngine;

/// Alert level for the ruins. +1 each time a golem throws you out (max 3). While it's up, golems keep
/// hunting and notice you faster. Drops by 1 after calmDownTime seconds unseen. Creates itself when needed.
public class WantedSystem : MonoBehaviour
{
    [Range(1, 5)] public int maxLevel = 3;
    public float calmDownTime = 25f, suspicionBoostPerLevel = .35f, huntSpeedBoost = 1.25f;

    static WantedSystem inst;
    int level; float timer;

    public static int Level => inst ? inst.level : 0;
    public static int MaxLevel => inst ? inst.maxLevel : 3;
    public static bool IsActive => Level > 0;
    public static float SuspicionMultiplier => 1f + Level * (inst ? inst.suspicionBoostPerLevel : 0f);
    public static float HuntSpeed => inst ? inst.huntSpeedBoost : 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset0() { inst = null; searchUntil = 0f; }

    // Shared search area: when a golem loses you after a chase, every enemy sweeps this area (red on the radar).
    // Future enemy scripts can read SearchActive / SearchCenter / SearchRadius and join in.
    static Vector3 searchCenter; static float searchUntil, searchRadius = 12f;
    public static bool SearchActive => Time.time < searchUntil;
    public static Vector3 SearchCenter => searchCenter;
    public static float SearchRadius => searchRadius;
    public static void SetSearch(Vector3 center, float radius = 12f) { searchCenter = center; searchRadius = radius; searchUntil = Time.time + 2f; }
    public static void KeepSearching() => searchUntil = Mathf.Max(searchUntil, Time.time + 1f);

    public static void ReportCaught() { if (!inst) new GameObject("WantedSystem").AddComponent<WantedSystem>(); inst.Set(inst.level + 1); }
    public static void ReportSeen() { if (inst) inst.timer = 0f; }
    public static void Clear() { if (inst) inst.Set(0); }
    /// Extra calm-down time (prayer): the alert level drops sooner.
    public static void Calm(float seconds) { if (inst && inst.level > 0) inst.timer += seconds; }

    void Awake() { if (inst && inst != this) Destroy(this); else inst = this; }
    void Update() { if (level > 0 && (timer += Time.deltaTime) >= calmDownTime) Set(level - 1); }
    void Set(int l) { level = Mathf.Clamp(l, 0, maxLevel); timer = 0f; }
}