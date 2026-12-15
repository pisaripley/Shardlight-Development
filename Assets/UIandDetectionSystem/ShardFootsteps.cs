// Footsteps that match what you walk on: grass, stone, wood, dirt, snow, carpet, water. Adds itself to the player.
// The surface is read from the ground under you (terrain layer or material name). Steps follow real distance
// moved, so walking, sprinting and VR roomscale all sound right.
// Your own recordings: Assets/Resources/Audio/Footsteps/<surface>_1, _2 ... (e.g. stone_1.wav). Missing surfaces
// use soft steps made in code. Add a word to Keywords below to teach it a new material.
using UnityEngine;
using UnityEngine.SceneManagement;

public class ShardFootsteps : MonoBehaviour
{
    public float stride = .75f, volume = .5f;
    static readonly (string surface, string[] words)[] Keywords =
    {
        ("snow", new[] { "snow", "ice", "frost" }),
        ("water", new[] { "water", "puddle" }),
        ("carpet", new[] { "carpet", "rug", "cloth", "banner" }),
        ("wood", new[] { "wood", "plank", "bark", "timber", "beam" }),
        ("grass", new[] { "grass", "meadow", "moss", "leaf", "fern", "newlayer" }),
        ("dirt", new[] { "dirt", "mud", "sand", "ground", "soil", "path" }),
        ("stone", new[] { "stone", "rock", "brick", "tile", "floor", "castle", "wall", "marble", "cobble", "plaster" }),
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; Attach(); }
    static void Loaded(Scene s, LoadSceneMode m) => Attach();
    static void Attach()
    {
        var p = Story.Player();
        if (p && !p.GetComponent<ShardFootsteps>() && !(ShardlightMenus.Instance && ShardlightMenus.Instance.isMainMenu)) p.gameObject.AddComponent<ShardFootsteps>();
    }

    Vector3 last; float travelled; bool left;

    void Update()
    {
        var cam = Camera.main; if (!cam) return;
        var p = cam.transform.position; p.y = 0f;
        float d = Vector3.Distance(p, last); last = p;
        if (d > 2f || Time.deltaTime <= 0f) return;                  // teleports don't make steps
        travelled += d;
        if (travelled < stride) return;
        travelled = 0f; left = !left;
        if (!Physics.Raycast(cam.transform.position, Vector3.down, out var hit, 2.6f, ~0, QueryTriggerInteraction.Ignore)) return;   // airborne or climbing
        string surface = Surface(hit);
        var at = hit.point + cam.transform.right * (left ? -.12f : .12f);
        if (!ShardAudio.Play("Footsteps/" + surface, at, ShardAudio.Bus.Footsteps, volume, .08f))
            ShardAudio.PlayClip(Fallback(surface), at, ShardAudio.Bus.Footsteps, volume, Random.Range(.9f, 1.1f), 15f);
    }

    public static string Surface(RaycastHit hit)
    {
        string name = "";
        if (hit.collider is TerrainCollider tc && tc.GetComponent<Terrain>() is Terrain t) name = TerrainLayer(t, hit.point);
        else { var r = hit.collider.GetComponent<Renderer>(); name = r && r.sharedMaterial ? r.sharedMaterial.name : hit.collider.name; }
        name = name.ToLower();
        foreach (var k in Keywords) foreach (var w in k.words) if (name.Contains(w)) return k.surface;
        if (SceneManager.GetActiveScene().name == "Mountain Pass") return "snow";
        return "stone";
    }

    static string TerrainLayer(Terrain t, Vector3 p)
    {
        var td = t.terrainData; if (td.terrainLayers.Length == 0) return "grass";
        var local = p - t.transform.position;
        int x = Mathf.Clamp((int)(local.x / td.size.x * td.alphamapWidth), 0, td.alphamapWidth - 1), z = Mathf.Clamp((int)(local.z / td.size.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
        var a = td.GetAlphamaps(x, z, 1, 1); int best = 0;
        for (int i = 1; i < a.GetLength(2); i++) if (a[0, 0, i] > a[0, 0, best]) best = i;
        var l = td.terrainLayers[best]; return l ? l.name + (l.diffuseTexture ? " " + l.diffuseTexture.name : "") : "grass";
    }

    // soft made-in-code steps: filtered noise, brighter for stone, muffled for grass and carpet, crunchy for snow
    static AudioClip Fallback(string s)
    {
        float cut = s == "stone" ? .5f : s == "wood" ? .3f : s == "snow" ? .6f : s == "water" ? .4f : s == "dirt" ? .2f : .1f;
        float len = s == "snow" || s == "grass" ? .22f : .14f, decay = s == "stone" ? 38f : s == "wood" ? 30f : 18f;
        var r = new System.Random(s.GetHashCode()); float lp = 0f;
        return ShardAudio.Synth("step " + s, len, t =>
        {
            float n = (float)r.NextDouble() * 2f - 1f; lp += (n - lp) * cut;
            float body = s == "wood" ? Mathf.Sin(2f * Mathf.PI * 140f * t) * .6f : 0f;
            float crunch = s == "snow" ? (r.NextDouble() < .3 ? n : 0f) * .6f : 0f;
            float slosh = s == "water" ? Mathf.Sin(2f * Mathf.PI * (300f + 500f * t) * t) * .3f : 0f;
            return (lp + body + crunch + slosh) * Mathf.Exp(-t * decay) * .9f;
        });
    }
}
