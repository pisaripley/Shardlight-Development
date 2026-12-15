// Vane's Iron Army: waves of smaller, darker iron guardians that march at you and strike. Unlike the Watchers they
// can be hurt: sword, arrows and bombs break them into rubble. Started by a mission objective "army:<waves>:<per wave>",
// e.g. "army:3:4" = three waves of four. Each wave arrives on walkable ground ahead of you; clear it and the next comes.
// Soldiers are built from the level's own golem (same animations), so no extra models are needed.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class ShardArmy : MonoBehaviour
{
    public static bool Running => me;
    public static bool Cleared { get; private set; }
    static ShardArmy me;

    public static void Begin(int waves, int perWave)
    {
        if (me || Cleared) return;
        me = new GameObject("Iron Army").AddComponent<ShardArmy>();
        me.StartCoroutine(me.Run(waves, perWave));
    }
    /// New objective / new level: forget the last fight.
    public static void ResetArmy() { Cleared = false; if (me) Destroy(me.gameObject); me = null; }

    readonly List<GameObject> alive = new List<GameObject>();
    GameObject template;

    IEnumerator Run(int waves, int perWave)
    {
        var golem = FindFirstObjectByType<GolemGuardAI>();
        if (!golem) { Cleared = true; Destroy(gameObject); yield break; }   // nothing to build soldiers from
        template = MakeTemplate(golem.gameObject);
        for (int w = 1; w <= waves; w++)
        {
            ShardlightHUD.ShowHint("The Iron Army: wave " + w + " of " + waves, 4f);
            for (int i = 0; i < perWave + (w - 1); i++) { var s = Spawn(i, perWave); if (s) alive.Add(s); yield return new WaitForSeconds(.4f); }
            while (alive.Exists(a => a && a.activeInHierarchy)) yield return new WaitForSeconds(.5f);
            alive.Clear();
            if (w < waves) { ShardlightHUD.ShowHint("More are coming...", 3f); yield return new WaitForSeconds(4f); }
        }
        ShardlightHUD.ShowHint("The way through is open.", 4f);
        Cleared = true; me = null;
        Destroy(template); Destroy(gameObject);
    }

    // a copy of the golem with its guard brain, watcher behaviour and old damage removed
    static GameObject MakeTemplate(GameObject golem)
    {
        bool was = golem.activeSelf; golem.SetActive(false);          // copy it switched off, so no second guard brain wakes up
        var t = Instantiate(golem); t.name = "Iron Soldier"; golem.SetActive(was);
        foreach (var mb in t.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb is GolemGuardAI || mb is WatcherFreeze || mb is Damageable) DestroyImmediate(mb);
        t.transform.localScale = golem.transform.localScale * .62f;
        var block = new MaterialPropertyBlock();
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
        {
            r.GetPropertyBlock(block); block.SetColor("_BaseColor", new Color(.32f, .33f, .38f)); block.SetColor("_Color", new Color(.32f, .33f, .38f)); r.SetPropertyBlock(block);
        }
        return t;
    }

    GameObject Spawn(int i, int perWave)
    {
        var cam = Camera.main; if (!cam) return null;
        var f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, f);
        for (int tries = 0; tries < 12; tries++)
        {
            float ang = tries < 6 ? 0f : tries * 60f;                      // ahead first, then anywhere around
            var dir = Quaternion.Euler(0f, ang, 0f) * f;
            var p = cam.transform.position + dir * Random.Range(18f, 28f) + right * ((i - perWave * .5f) * 2.5f);
            if (!NavMesh.SamplePosition(p, out var hit, 8f, NavMesh.AllAreas)) continue;
            var s = Instantiate(template, hit.position, Quaternion.LookRotation(-dir)); s.SetActive(true);
            s.AddComponent<IronSoldier>();
            return s;
        }
        return null;
    }
}

public class IronSoldier : MonoBehaviour
{
    public float speed = 2.6f, reach = 2.2f, damage = .1f, windup = .7f, rest = 1.3f;
    NavMeshAgent agent; Animator anim; float next; bool striking; Vector3 home;
    readonly HashSet<string> parms = new HashSet<string>();

    void Start()
    {
        agent = GetComponent<NavMeshAgent>(); anim = GetComponentInChildren<Animator>(); home = transform.position;
        if (agent) { agent.enabled = true; agent.speed = speed; agent.stoppingDistance = reach * .8f; if (!agent.isOnNavMesh) agent.Warp(transform.position); }
        if (anim) foreach (var p in anim.parameters) parms.Add(p.name);
        // a body that weapons can hit (the golem it was copied from has none), then health
        var b = Damageable.Body(gameObject); var col = gameObject.AddComponent<CapsuleCollider>();
        col.center = transform.InverseTransformPoint(b.center); col.height = b.size.y / Mathf.Max(.01f, transform.lossyScale.y);
        col.radius = Mathf.Max(b.size.x, b.size.z) * .35f / Mathf.Max(.01f, transform.lossyScale.x);
        if (!GetComponent<Damageable>()) gameObject.AddComponent<Damageable>();
        next = Time.time + Random.Range(.5f, 1.5f);
    }

    void Update()
    {
        var cam = Camera.main; if (!cam || ShardlightFail.Showing) { Stop(); return; }
        Vector3 me = transform.position, you = cam.transform.position; you.y = me.y;
        float d = Vector3.Distance(me, you);
        if (!striking)
        {
            if (d > reach)
            {
                if (agent && agent.isOnNavMesh)
                {
                    agent.isStopped = false; agent.SetDestination(you); agent.updateRotation = false;
                    var dv = agent.desiredVelocity; dv.y = 0f;
                    if (dv.sqrMagnitude > .04f)
                    {
                        Face(me + dv);
                        float align = Mathf.Clamp01(Vector3.Dot(transform.forward, dv.normalized)), cap = speed * Mathf.Lerp(.15f, 1f, align * align);
                        if (agent.velocity.magnitude > cap) agent.velocity = agent.velocity.normalized * cap;
                    }
                }
                else transform.position = Vector3.MoveTowards(me, you, speed * Time.deltaTime);
            }
            else { Stop(); Face(you); if (Time.time > next) StartCoroutine(Strike()); }
        }
        float v = agent && agent.enabled ? Mathf.Max(0f, Vector3.Dot(agent.velocity, transform.forward)) : 0f;
        if (anim) { Set("Speed", v); Set("Forward", v / speed); }
    }

    IEnumerator Strike()
    {
        striking = true; Trigger("Attack"); Trigger("Punch"); Trigger("Grab");
        for (float t = 0; t < windup; t += Time.deltaTime) { var c = Camera.main; if (c) { var p = c.transform.position; p.y = transform.position.y; Face(p); } yield return null; }
        var cam = Camera.main;
        if (cam && Vector3.Distance(transform.position, new Vector3(cam.transform.position.x, transform.position.y, cam.transform.position.z)) < reach + .5f)
        { ShardlightHUD.Damage(damage); ShardAudio.Play("Golem_Stomp", transform.position); }
        next = Time.time + rest; striking = false;
    }

    void Stop() { if (agent && agent.isOnNavMesh) { agent.isStopped = true; agent.velocity = Vector3.zero; } }
    void Face(Vector3 p) { var to = p - transform.position; to.y = 0f; if (to.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 6f); }
    void Set(string n, float v) { if (parms.Contains(n)) anim.SetFloat(n, v); }
    void Trigger(string n) { if (parms.Contains(n)) anim.SetTrigger(n); }
}
