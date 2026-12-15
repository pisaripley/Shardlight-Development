// Where to go next, GTA style: a tall yellow beam of light with a pulsing ring on the ground at the current
// objective, plus a yellow pin on the world map and a yellow dot on the minimap (stuck to the rim when far).
// ShardMissions sets Target each frame (a place to reach, the person to talk to, the shard, the door); objectives
// without one place (explore, survive, fight) show nothing.
using UnityEngine;

public class ShardObjectiveMarker : MonoBehaviour
{
    /// The live objective position, or null for none.
    public static Vector3? Target;
    public static readonly Color Yellow = new Color(1f, .82f, .2f);

    static ShardObjectiveMarker me;
    Transform beam, ring; Material mat; float shown;

    public static void Ensure() { if (!me) me = new GameObject("Objective Marker").AddComponent<ShardObjectiveMarker>(); }

    void Start()
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        mat = new Material(sh ? sh : Shader.Find("Sprites/Default"));
        if (sh) { mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 2f); mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One); mat.SetFloat("_ZWrite", 0f); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000; }
        beam = Part(PrimitiveType.Cylinder, new Vector3(1.4f, 5f, 1.4f), 5f);
        ring = Part(PrimitiveType.Cylinder, new Vector3(2.6f, .02f, 2.6f), .03f);
    }

    Transform Part(PrimitiveType type, Vector3 scale, float y)
    {
        var g = GameObject.CreatePrimitive(type); Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(transform, false); g.transform.localScale = scale; g.transform.localPosition = Vector3.up * y;
        var r = g.GetComponent<Renderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return g.transform;
    }

    void Update()
    {
        var cam = Camera.main;
        bool on = Target.HasValue && cam;
        float near = on ? Vector3.Distance(Flat(cam.transform.position), Flat(Target.Value)) : 0f;
        shown = Mathf.MoveTowards(shown, on ? Mathf.Clamp01((near - 1.5f) / 3f) : 0f, Time.deltaTime * 2f);   // fades as you step into it
        if (on) transform.position = Vector3.Lerp(transform.position, Target.Value, near > 40f ? 1f : Time.deltaTime * 8f);   // follows a walking NPC smoothly
        float pulse = .5f + .5f * Mathf.Sin(Time.time * 2.4f);
        if (mat)
        {
            var c = Yellow; c.a = shown * (.28f + .12f * pulse);
            mat.color = c; if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }
        if (ring) ring.localScale = new Vector3(2.2f + .6f * pulse, .02f, 2.2f + .6f * pulse);
        if (beam) beam.gameObject.SetActive(shown > .01f);
        if (ring) ring.gameObject.SetActive(shown > .01f);
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
}
