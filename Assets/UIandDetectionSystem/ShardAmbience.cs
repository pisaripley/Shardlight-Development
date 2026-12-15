// Living sound around the player, per level: birdsong by day, crickets and owls at night, wind on high ground,
// water drips and a low fire crackle indoors. Runs by itself in every gameplay level.
// Use your own recordings: drop clips in Assets/Resources/Audio/Ambience/<Level>/ (any names). Clips whose name
// contains "loop" play continuously; the rest play now and then at random spots around you. If that folder has
// clips, the made-in-code sounds for that level are switched off.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ShardAmbience : MonoBehaviour
{
    class Recipe { public bool birds, crickets, owls, wind, drips, fire; }
    static readonly Dictionary<string, Recipe> Levels = new Dictionary<string, Recipe>
    {
        ["Prologue Castle"] = new Recipe { crickets = true, owls = true, wind = true },
        ["Forest"] = new Recipe { birds = true, crickets = true, owls = true },
        ["Mountain Pass"] = new Recipe { },                                          // its storm has its own wind
        ["Ancient Ruins"] = new Recipe { birds = true, crickets = true, wind = true },
        ["Climax Ancient Ruins"] = new Recipe { crickets = true, wind = true, fire = true },
        ["Castle Keep"] = new Recipe { birds = true, crickets = true, wind = true },
        ["Ruins Interior"] = new Recipe { crickets = true, owls = true, wind = true },
        ["Castle Interior"] = new Recipe { drips = true, fire = true },
        ["Ruins Castle Interior"] = new Recipe { drips = true, fire = true, wind = true },
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Begin(SceneManager.GetActiveScene());
        SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded;
    }
    static void Loaded(Scene s, LoadSceneMode m) { if (m == LoadSceneMode.Single) Begin(s); }
    static void Begin(Scene s)
    {
        if (!Levels.TryGetValue(s.name, out var r)) return;
        var go = new GameObject("Ambience"); SceneManager.MoveGameObjectToScene(go, s);
        go.AddComponent<ShardAmbience>().recipe = r;
    }

    Recipe recipe; AudioClip[] custom; readonly List<AudioSource> loops = new List<AudioSource>();
    float nextBird = 2f, nextNight = 4f, nextDrip = 1f, nextCustom = 3f;

    void Start()
    {
        custom = Resources.LoadAll<AudioClip>("Audio/Ambience/" + gameObject.scene.name);
        foreach (var c in custom)
            if (c.name.ToLower().Contains("loop")) Loop(c, .35f);
        if (custom.Length > 0) return;
        if (recipe.wind) Loop(Wind(), .12f);
        if (recipe.fire) Loop(Fire(), .1f);
    }

    void Loop(AudioClip c, float vol)
    {
        var s = ShardAudio.Configure(gameObject.AddComponent<AudioSource>(), ShardAudio.Bus.Ambience, false);
        s.clip = c; s.loop = true; s.volume = vol * ShardAudio.Volume(ShardAudio.Bus.Ambience); s.Play(); loops.Add(s);
    }

    void Update()
    {
        var cam = Camera.main; if (!cam) return;
        float t = Time.time, day = ShardlightSky.Daylight;
        if (custom.Length > 0)
        {
            if (t > nextCustom) { nextCustom = t + Random.Range(4f, 12f); var oneShots = System.Array.FindAll(custom, c => !c.name.ToLower().Contains("loop")); if (oneShots.Length > 0) Around(cam, oneShots[Random.Range(0, oneShots.Length)], .6f); }
            return;
        }
        if (recipe.birds && day > .35f && t > nextBird) { nextBird = t + Random.Range(1.5f, 6f) / day; Around(cam, Bird(Random.Range(0, 4)), .35f, 1f + Random.Range(-.1f, .1f)); }
        if (t > nextNight && day < .45f)
        {
            nextNight = t + Random.Range(2f, 6f);
            if (recipe.crickets) Around(cam, Cricket(), .2f, Random.Range(.9f, 1.15f));
            if (recipe.owls && Random.value < .18f) Around(cam, Owl(), .35f);
        }
        if (recipe.drips && t > nextDrip) { nextDrip = t + Random.Range(1.2f, 4f); Around(cam, Drip(), .3f, Random.Range(.8f, 1.3f)); }
    }

    static void Around(Camera cam, AudioClip c, float vol, float pitch = 1f)
    {
        var off = Random.insideUnitSphere * 12f; off.y = Mathf.Abs(off.y) * .5f + 2f;
        ShardAudio.PlayClip(c, cam.transform.position + off, ShardAudio.Bus.Ambience, vol, pitch, 25f);
    }

    // ------------------------------------------------------------------------- made in code
    static float N(System.Random r) => (float)r.NextDouble() * 2f - 1f;
    static AudioClip Bird(int kind) => ShardAudio.Synth("bird" + kind, .9f, t =>
    {
        // a few quick rising/falling whistles
        int notes = 2 + kind; float len = .9f / notes, k = t % len / len; int i = (int)(t / len);
        float f0 = 2600f + kind * 450f + (i % 2) * 500f, f = f0 * (1f + (kind % 2 == 0 ? .4f * k : -.3f * k) + .05f * Mathf.Sin(t * 180f));
        return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * 1.4f)) * .5f;
    });
    static AudioClip Cricket() => ShardAudio.Synth("cricket", .6f, t =>
    {
        float pulse = Mathf.Sin(2f * Mathf.PI * 30f * t) > .2f ? 1f : 0f, env = Mathf.Sin(Mathf.PI * t / .6f);
        return Mathf.Sin(2f * Mathf.PI * 4300f * t) * pulse * env * .35f;
    });
    static AudioClip Owl() => ShardAudio.Synth("owl", 1.4f, t =>
    {
        float k = t < .5f ? t / .5f : (t - .6f) / .8f; if (t > .5f && t < .6f) return 0f;
        float f = t < .5f ? 420f : 390f - 30f * k;
        return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(k)) * .5f;
    });
    static AudioClip Drip() => ShardAudio.Synth("drip", .25f, t => Mathf.Sin(2f * Mathf.PI * (900f + 2600f * t) * t) * Mathf.Exp(-t * 28f) * .6f);
    static AudioClip Wind()
    {
        var r = new System.Random(3); float a = 0f, b = 0f;
        return ShardAudio.Synth("ambient wind", 6f, t => { a += (N(r) - a) * .02f; b += (a - b) * .04f; return b * 5f * (.7f + .3f * Mathf.Sin(t * Mathf.PI / 3f)); });
    }
    static AudioClip Fire()
    {
        var r = new System.Random(5); float lp = 0f;
        return ShardAudio.Synth("fire crackle", 4f, t => { lp += (N(r) - lp) * .08f; float pop = r.NextDouble() < .0008 ? N(r) * 3f : 0f; return lp * .6f + pop; });
    }
}
