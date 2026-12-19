// The Watchers: guardians that only move when you aren't looking at them.
// While any part of a Watcher is on screen and not hidden behind something, it is stone: it stops dead, its
// animation freezes mid-step, and it can't turn, chase or grab you. Look away (or put a rock between you) and it
// carries on hunting at full speed. Added by itself to every golem in the levels listed below.
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public class WatcherFreeze : MonoBehaviour
{
    static readonly string[] Levels = { "Mountain Pass" };
    [Tooltip("Beyond this distance it moves even if you can see it (fog hides it anyway).")] public float sightRange = 60f;

    GolemGuardAI ai; NavMeshAgent agent; Animator anim; Collider[] own; Renderer[] bodies;
    bool frozen; float animSpeed = 1f;
    public bool Frozen => frozen;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    static void Loaded(Scene s, LoadSceneMode m)
    {
        if (System.Array.IndexOf(Levels, s.name) < 0) return;
        foreach (var g in FindObjectsByType<GolemGuardAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))   // inactive too: a scene can load with them switched off
            if (!g.GetComponent<WatcherFreeze>()) g.gameObject.AddComponent<WatcherFreeze>();
    }

    void Start()
    {
        ai = GetComponent<GolemGuardAI>(); agent = GetComponent<NavMeshAgent>(); anim = GetComponentInChildren<Animator>();
        own = GetComponentsInChildren<Collider>(); bodies = GetComponentsInChildren<Renderer>();
    }

    void LateUpdate()
    {
        bool seen = Seen();
        if (seen && !frozen) { frozen = true; if (anim) { animSpeed = anim.speed; anim.speed = 0f; } if (ai) ai.enabled = false; }
        else if (!seen && frozen) { frozen = false; if (anim) anim.speed = animSpeed; if (ai) ai.enabled = true; if (agent && agent.isOnNavMesh) agent.isStopped = false; }
        if (frozen && agent && agent.isOnNavMesh) { agent.isStopped = true; agent.velocity = Vector3.zero; }
    }

    // on screen (any of a few points on its body) and a clear line from your eyes to it
    bool Seen()
    {
        var cam = Camera.main; if (!cam || ShardlightFail.Showing) return false;
        var b = Body(); var eye = cam.transform.position;
        if (Vector3.Distance(eye, b.center) > sightRange) return false;
        Vector3[] points = { b.center, b.center + Vector3.up * b.extents.y * .8f, b.center - Vector3.up * b.extents.y * .6f,
                             b.center + cam.transform.right * b.extents.x * .7f, b.center - cam.transform.right * b.extents.x * .7f };
        foreach (var p in points)
        {
            var v = cam.WorldToViewportPoint(p);
            if (v.z <= 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) continue;
            if (Clear(eye, p)) return true;
        }
        return false;
    }

    bool Clear(Vector3 from, Vector3 to)
    {
        var dir = to - from; float dist = dir.magnitude;
        foreach (var h in Physics.RaycastAll(from, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore))
        {
            if (System.Array.IndexOf(own, h.collider) >= 0 || Story.IsPlayer(h.collider)) continue;
            return false;                                         // a rock, a wall, a tree in the way
        }
        return true;
    }

    Bounds Body()
    {
        var b = new Bounds(transform.position + Vector3.up * 2f, Vector3.one * 2f); bool init = false;
        foreach (var r in bodies) if (r && r.enabled && !(r is ParticleSystemRenderer)) { if (!init) { b = r.bounds; init = true; } else b.Encapsulate(r.bounds); }
        return b;
    }
}

/// Fair start: when a level loads (or you respawn), any golem standing within 25 m of you is walked back to at least
/// 30 m away, out of sight, so nothing can spot you the moment you arrive. Runs in every level.
public static class GolemFairStart
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    static void Loaded(Scene s, LoadSceneMode m) { if (m == LoadSceneMode.Single) new GameObject("Golem Fair Start").AddComponent<Runner>(); }

    class Runner : MonoBehaviour
    {
        System.Collections.IEnumerator Start()
        {
            yield return new WaitForSeconds(.5f);                   // after the player is placed (checkpoint, door, start)
            var cam = Camera.main;
            if (cam)
            {
                var you = cam.transform.position;
                foreach (var g in FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None))
                {
                    if (Vector3.Distance(g.transform.position, you) > 25f) continue;
                    var agent = g.GetComponent<NavMeshAgent>();
                    for (int i = 0; i < 24; i++)
                    {
                        var away = (g.transform.position - you); away.y = 0f; if (away.sqrMagnitude < .1f) away = Vector3.forward;
                        var p = you + Quaternion.Euler(0f, (i % 8) * 45f, 0f) * away.normalized * (30f + i * 2f);
                        if (!NavMesh.SamplePosition(p, out var hit, 6f, NavMesh.AllAreas) || Vector3.Distance(hit.position, you) < 28f) continue;
                        if (agent && agent.isOnNavMesh) agent.Warp(hit.position); else g.transform.position = hit.position;
                        break;
                    }
                }
            }
            Destroy(gameObject);
        }
    }
}
