// Vane's Iron Army: waves of smaller, darker iron guardians that march at you and strike. Unlike the Watchers they
// can be hurt: sword, arrows and bombs break them into rubble. Started by a mission objective "army:<waves>:<per wave>",
// e.g. "army:3:4" = three waves of four. Each wave arrives on walkable ground ahead of you; clear it and the next comes.
// Soldiers use their own armor and hurtbox, independent of the invincible Watchers.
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
        // The editor grants example items. Standalone players reaching the pass unarmed need a real sword.
        if (!Inventory.Items.Exists(i => WristInventory.KindOf(i.id, i.name) == "sword"))
            Inventory.Add("legion_sword", "Iron Sword", "Recovered at the mountain pass.", false);
        template = MakeTemplate();
        for (int w = 1; w <= waves; w++)
        {
            ShardlightHUD.ShowHint("The Iron Army: wave " + w + " of " + waves, 4f);
            for (int i = 0; i < perWave + (w - 1); i++) { var s = Spawn(i, perWave + w - 1); if (s) alive.Add(s); yield return new WaitForSeconds(.4f); }
            while (alive.Exists(a => a && a.activeInHierarchy)) yield return new WaitForSeconds(.5f);
            alive.Clear();
            if (w < waves) { ShardlightHUD.ShowHint("More are coming...", 3f); yield return new WaitForSeconds(4f); }
        }
        ShardlightHUD.ShowHint("The way through is open.", 4f);
        Cleared = true; me = null;
        Destroy(gameObject);
    }

    readonly List<Material> metals = new List<Material>();
    void OnDestroy()
    {
        foreach (var mat in metals) Destroy(mat);
    }

    Material Metal(Color color, float glow = 0)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        m.SetFloat("_Metallic", .35f);
        if (glow > 0) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", color * glow); }
        metals.Add(m);
        return m;
    }

    // Build once per encounter. All ranks share meshes and materials.
    GameObject MakeTemplate()
    {
        var root = new GameObject("Iron Legionnaire");
        root.SetActive(false);
        root.transform.SetParent(transform, false);
        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = .42f;
        agent.height = 2f;
        agent.acceleration = 14f;
        var body = root.AddComponent<CapsuleCollider>();
        body.center = Vector3.up;
        body.height = 2.1f;
        body.radius = .47f;
        var iron = Metal(new Color(.13f,.17f,.24f));
        var plate = Metal(new Color(.34f,.41f,.52f));
        var gold = Metal(new Color(.88f,.49f,.14f));
        var red = Metal(new Color(.56f,.025f,.045f));
        var ember = Metal(new Color(1f,.12f,.02f), 3f);

        Transform Part(Transform parent, string label, Vector3 pos, Vector3 size, Material material, float tilt = 0)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(part.GetComponent<Collider>());
            part.name = label;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = pos;
            part.transform.localScale = size;
            part.transform.localRotation = Quaternion.Euler(0,0,tilt);
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }
        var t = root.transform;
        Part(t,"Cuirass",new(0,1.24f,0),new(.62f,.65f,.4f),iron);
        Part(t,"Belt",new(0,1,0),new(.66f,.1f,.44f),gold);
        Part(t,"Tabard",new(0,.82f,.22f),new(.34f,.42f,.04f),red);
        Part(t,"Great helm",new(0,1.77f,0),new(.44f,.42f,.42f),plate);
        Part(t,"Visor",new(0,1.79f,.22f),new(.4f,.065f,.035f),ember);
        Part(t,"Nasal",new(0,1.75f,.25f),new(.055f,.28f,.035f),gold);
        Part(t,"Crest",new(0,2.03f,-.06f),new(.09f,.18f,.49f),red);
        for (int side = -1; side <= 1; side += 2)
        {
            Part(t,"Chevron",new(.135f*side,1.34f,.21f),new(.37f,.08f,.04f),gold,side*38);
            Part(t,"Pauldron",new(.46f*side,1.5f,0),new(.36f,.29f,.53f),plate,-side*12);
            Part(t,"Arm",new(.45f*side,1.16f,0),new(.23f,.55f,.26f),iron);
            Part(t,"Gauntlet",new(.45f*side,1.04f,.18f),new(.26f,.23f,.36f),plate);
            Part(t,side < 0 ? "Left" : "Right",new(.19f*side,.46f,0),new(.27f,.91f,.34f),iron);
        }
        Part(t,"Shield",new(-.5f,1.08f,.4f),new(.57f,.82f,.1f),red);
        Part(t,"Boss",new(-.5f,1.08f,.47f),new(.25f,.25f,.08f),gold,45);
        var sword = new GameObject("Sword").transform;
        sword.SetParent(t,false);
        sword.localPosition = new(.49f,1.04f,.36f);
        Part(sword,"Crossguard",new(0,.13f,0),new(.42f,.08f,.09f),gold);
        Part(sword,"Blade",new(0,.62f,0),new(.12f,.93f,.06f),plate);
        Part(sword,"Fuller",new(0,.59f,.033f),new(.025f,.78f,.01f),ember);
        root.AddComponent<IronSoldier>();
        var hp = root.AddComponent<Damageable>();
        hp.maxHealth = 35f;
        return root;
    }

    GameObject Spawn(int i, int perWave)
    {
        var cam = Camera.main; if (!cam) return null;
        var f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, f);
        for (int tries = 0; tries < 12; tries++)
        {
            float ang = tries < 6 ? 0f : tries * 60f;                      // ahead first, then anywhere around
            var dir = Quaternion.Euler(0f, ang, 0f) * f;
            var p = cam.transform.position + dir * Random.Range(18f, 28f) + right * ((i - (perWave - 1) * .5f) * 2.5f);
            if (!NavMesh.SamplePosition(p, out var hit, 8f, NavMesh.AllAreas)) continue;
            var s = Instantiate(template, hit.position, Quaternion.LookRotation(-dir), transform); s.SetActive(true);
            return s;
        }
        return null;
    }
}

public class IronSoldier : MonoBehaviour
{
    public float speed = 2.6f, reach = 1.65f, damage = .1f, windup = .7f, rest = 1.3f;
    NavMeshAgent agent;
    Transform left, right, sword;
    float next, phase;
    bool striking;
    public static readonly HashSet<IronSoldier> Active = new HashSet<IronSoldier>();
    public CapsuleCollider Body { get; private set; }
    void OnEnable() { Body = GetComponent<CapsuleCollider>(); Active.Add(this); }
    void OnDisable() { Active.Remove(this); }

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.speed = speed;
        agent.stoppingDistance = reach * .8f;
        left = transform.Find("Left");
        right = transform.Find("Right");
        sword = transform.Find("Sword");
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
        float stride = agent.isOnNavMesh ? Mathf.Clamp01(agent.velocity.magnitude / speed) : 0f;
        phase += stride * Time.deltaTime * 10f;
        float step = Mathf.Sin(phase) * stride;
        left.localPosition = new(-.19f,.46f + Mathf.Max(0,step)*.12f,step*.22f);
        right.localPosition = new(.19f,.46f + Mathf.Max(0,-step)*.12f,-step*.22f);
        if (!striking) sword.localRotation = Quaternion.Euler(15,0,-15);
    }

    IEnumerator Strike()
    {
        striking = true;
        for (float t = 0; t < windup; t += Time.deltaTime)
        {
            var c = Camera.main;
            if (c) { var p = c.transform.position; p.y = transform.position.y; Face(p); }
            float k = t / windup;
            float angle = k < .7f ? Mathf.Lerp(15,-50,k/.7f) : Mathf.Lerp(-50,100,(k-.7f)/.3f);
            sword.localRotation = Quaternion.Euler(angle,0,-15);
            yield return null;
        }
        var cam = Camera.main;
        if (cam && Vector3.Distance(transform.position, new Vector3(cam.transform.position.x, transform.position.y, cam.transform.position.z)) < reach + .5f)
        {
            if (WristInventory.BlockIronStrike(this))
            {
                sword.localRotation = Quaternion.Euler(-45,0,-35);
                yield return new WaitForSeconds(.65f);
            }
            else { ShardlightHUD.Damage(damage); ShardAudio.Play("Golem_Stomp", transform.position); }
        }
        next = Time.time + rest; striking = false;
    }

    void Stop() { if (agent && agent.isOnNavMesh) { agent.isStopped = true; agent.velocity = Vector3.zero; } }
    void Face(Vector3 p) { var to = p - transform.position; to.y = 0f; if (to.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 6f); }
}
