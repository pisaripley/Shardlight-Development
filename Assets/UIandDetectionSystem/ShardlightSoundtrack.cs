using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// Shardlight music + sound effects. Adds itself to the Ancient Ruins and Prologue Castle scenes; no setup needed.
/// Put the audio files in Assets/Resources/Audio/.
///  - Music: a calm exploration loop, plus a tension layer (drums, strings) that fades in when a golem is suspicious
///    or has spotted you, and fades out when things calm down. Both layers stay in time with each other.
///  - Ambience: wind and water loops, with birds, crows, falling rubble and distant golem groans around you.
///  - Footsteps on stone for the player, heavy stomps for golems (in 3D, so you can hear where they are).
///  - A chime when you pick up a shard.
/// Other scripts can call ShardlightSoundtrack.Play("Shard_Pickup") or ShardlightSoundtrack.PlayAt("Golem_Grind", position).
public class ShardlightSoundtrack : MonoBehaviour
{
    [Header("Music (Resources/Audio names)")]
    public string exploreTrack = "Ruins_Explore";
    public string tensionTrack = "Ruins_Tension";
    [Range(0, 1)] public float musicVolume = .4f;
    [Header("Ambience")]
    public string[] ambienceLoops = { "Amb_Wind", "Amb_Water" };
    [Range(0, 1)] public float ambienceVolume = .35f;
    public string[] distantSounds = { "Bird_1", "Bird_2", "Bird_3", "Crow", "Rubble_Distant", "Golem_Groan_Distant" };
    public Vector2 distantEvery = new Vector2(6f, 16f);   // seconds between distant sounds
    [Header("Footsteps")]
    [Range(0, 1)] public float footstepVolume = .45f;
    public float strideLength = 1.7f;                     // metres per step
    [Range(0, 1)] public float golemStepVolume = .9f;

    public static ShardlightSoundtrack Instance { get; private set; }
    static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

    AudioSource explore, tension, sfx; float tensionLevel, nextDistant, playerTravel; Vector3 lastPlayer; Transform player;
    readonly List<Golem> golems = new List<Golem>(); float nextScan; int lastShards;
    class Golem { public NavMeshAgent agent; public GolemGuardAI ai; public AudioSource src; public float travel; public Vector3 last; }

    // ---- auto-add to the story scenes (by name), like the HUD and sky
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd() { SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene; OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    static void OnScene(Scene s, LoadSceneMode m)
    {
        if (Object.FindAnyObjectByType<ShardlightSoundtrack>()) return;   // one already placed by hand
        string n = s.name.ToLowerInvariant();
        bool ruins = n.Contains("ruin"), castle = n.Contains("castle") || n.Contains("prologue");
        if (!ruins && !castle) return;
        var a = new GameObject("Shardlight Soundtrack").AddComponent<ShardlightSoundtrack>();
        SceneManager.MoveGameObjectToScene(a.gameObject, s);
        if (castle && !ruins)
        {
            a.exploreTrack = "Castle_Explore"; a.tensionTrack = "Castle_Tension";
            a.distantSounds = new[] { "Crow", "Rubble_Distant", "Golem_Groan_Distant", "Bird_2" };
            a.distantEvery = new Vector2(8f, 20f);
        }
    }

    public static AudioClip Clip(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!cache.TryGetValue(name, out var c) || !c) { c = Resources.Load<AudioClip>("Audio/" + name); cache[name] = c; if (!c) Debug.LogWarning("Shardlight Soundtrack: missing Assets/Resources/Audio/" + name); }
        return c;
    }
    public static void Play(string name, float volume = 1f) { var c = Clip(name); if (c && Instance) Instance.sfx.PlayOneShot(c, volume); }
    public static void PlayAt(string name, Vector3 pos, float volume = 1f, float pitch = 1f) => PlayAt(Clip(name), pos, volume, pitch);
    static void PlayAt(AudioClip c, Vector3 pos, float volume, float pitch)
    {
        if (!c) return;
        var go = new GameObject("SFX " + c.name); go.transform.position = pos;
        var s = go.AddComponent<AudioSource>(); s.clip = c; s.volume = volume; s.pitch = pitch; s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 3f; s.maxDistance = 45f; s.dopplerLevel = 0f; s.Play();
        Destroy(go, c.length / Mathf.Max(.1f, pitch) + .1f);
    }

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        // Old explore/tension music removed: each level's music now comes from Resources/Music (ShardlightSceneMusic).
        explore = Source(null, true, 0f); tension = Source(null, true, 0f);
        double at = AudioSettings.dspTime + .2;                         // start both layers on the same sample so they stay in time
        if (explore.clip) explore.PlayScheduled(at);
        if (tension.clip) tension.PlayScheduled(at);
        foreach (var a in ambienceLoops) { var s = Source(Clip(a), true, ambienceVolume); if (s.clip) { s.time = Random.value * s.clip.length; s.Play(); } }
        sfx = Source(null, false, 1f);
        nextDistant = Time.time + Random.Range(distantEvery.x, distantEvery.y);
        lastShards = ShardCount();
    }

    AudioSource Source(AudioClip c, bool loop, float vol)
    {
        var s = gameObject.AddComponent<AudioSource>(); s.clip = c; s.loop = loop; s.volume = vol; s.playOnAwake = false; s.spatialBlend = 0f; return s;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (Time.time > nextScan) Scan();

        // music: tension follows the golems (suspicious = half, spotted / alarm raised = full)
        float want = 0f;
        foreach (var g in golems)
        {
            if (!g.ai || !g.ai.isActiveAndEnabled) continue;
            var st = g.ai.CurrentState;
            if (st == GolemGuardAI.State.Chase || st == GolemGuardAI.State.Escort) want = 1f;
            else if (st == GolemGuardAI.State.Suspicious || st == GolemGuardAI.State.Investigate || st == GolemGuardAI.State.Search || g.ai.Suspicion > .15f) want = Mathf.Max(want, .55f);
        }
        if (WantedSystem.IsActive) want = Mathf.Max(want, .8f);
        tensionLevel = Mathf.MoveTowards(tensionLevel, want, dt * (want > tensionLevel ? .8f : .15f));   // rise fast, settle slowly
        float duck = ShardlightHUD.Praying ? .5f : 1f;                    // quieter while praying
        if (explore) explore.volume = musicVolume * duck * Mathf.Lerp(1f, .6f, tensionLevel);
        if (tension) tension.volume = musicVolume * duck * tensionLevel;

        // distant sounds somewhere around the player
        if (player && Time.time > nextDistant && distantSounds.Length > 0)
        {
            nextDistant = Time.time + Random.Range(distantEvery.x, distantEvery.y);
            var dir = Quaternion.Euler(0, Random.value * 360f, 0) * Vector3.forward;
            PlayAt(Clip(distantSounds[Random.Range(0, distantSounds.Length)]), player.position + dir * Random.Range(14f, 30f) + Vector3.up * Random.Range(0f, 6f), ambienceVolume * 1.6f, Random.Range(.9f, 1.1f));
        }

        // player footsteps
        if (player)
        {
            var p = player.position; var flat = new Vector3(p.x - lastPlayer.x, 0, p.z - lastPlayer.z); lastPlayer = p;
            if (flat.magnitude < 2f && Grounded()) playerTravel += flat.magnitude; else playerTravel = 0f;   // ignore teleports
            if (playerTravel > strideLength) { playerTravel = 0f; PlayAt(Clip("Step_Stone_" + Random.Range(1, 5)), p, footstepVolume, Random.Range(.9f, 1.1f)); }
        }

        // golem stomps
        foreach (var g in golems)
        {
            if (!g.agent || !g.agent.isActiveAndEnabled) continue;
            var p = g.agent.transform.position; g.travel += Vector3.Distance(p, g.last); g.last = p;
            if (g.travel > 1.9f) { g.travel = 0f; g.src.pitch = Random.Range(.85f, 1.05f); g.src.PlayOneShot(Clip("Golem_Stomp_" + Random.Range(1, 3)), golemStepVolume); }
        }

        // shard pickup chime
        int sh = ShardCount(); if (sh > lastShards) Play("Shard_Pickup", .9f); lastShards = sh;
    }

    bool Grounded() { var cc = player ? player.GetComponent<CharacterController>() : null; return !cc || cc.isGrounded || cc.velocity.y > -1f; }

    void Scan()   // find the player and any golems (they can spawn later)
    {
        nextScan = Time.time + 2f;
        if (!player)
        {
            var cc = FindAnyObjectByType<CharacterController>();
            player = cc ? cc.transform : (Camera.main ? Camera.main.transform : null);
            if (player) lastPlayer = player.position;
        }
        foreach (var ai in FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None))
        {
            if (golems.Exists(g => g.ai == ai)) continue;
            var src = ai.gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 4f; src.maxDistance = 40f; src.dopplerLevel = 0f; src.playOnAwake = false;
            golems.Add(new Golem { ai = ai, agent = ai.GetComponent<NavMeshAgent>(), src = src, last = ai.transform.position });
        }
        golems.RemoveAll(g => !g.ai);
    }

    static System.Reflection.FieldInfo shardField;
    static int ShardCount()   // reads the HUD's collected-shard list without changing the HUD
    {
        if (shardField == null) shardField = typeof(ShardlightHUD).GetField("shards", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return shardField != null && shardField.GetValue(null) is System.Collections.ICollection c ? c.Count : 0;
    }
}
