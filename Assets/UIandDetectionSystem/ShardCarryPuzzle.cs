using System.Collections;
using UnityEngine;

/// The simplest puzzle: carry the glowing orb from its pedestal to the empty bowl on the other side.
/// VR: grab it with the grip button (or your hand), walk it over and let go near the bowl; it snaps in.
/// Desktop: look at it and press Interact to pick it up, again to drop.
/// Solving sets story flag "puzzle:<id>", completes mission objective "id:<id>" and signals TutorialSequence "<id>".
/// Builds its own pedestal, orb and bowl: the pedestal sits on this object, the bowl at "Bowl Offset" (local).
public class ShardCarryPuzzle : MonoBehaviour
{
    public string puzzleId = "ball_gate";
    public Vector3 bowlOffset = new Vector3(-9f, 0f, 3f);
    public float snapRadius = .7f;
    [TextArea] public string introHint = "Carry the glowing {orb} to the empty {bowl} on the other side of the gate.";
    public string solvedHint = "The orb settles into the bowl. The gate's seal breaks.";

    public bool Solved { get; private set; }
    Transform orb, bowl; Rigidbody rb; Light orbLight, bowlLight; Material bowlGlow; Vector3 home; bool hinted;

    /// Where the objective marker should point: the orb until you've picked it up, then the bowl.
    public Vector3 MarkerPosition => Solved || !orb ? bowl.position : (Flat(orb.position - home) < 1f ? orb.position : bowl.position);
    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    void Start()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        var stone = new Material(lit) { color = new Color(.4f, .38f, .35f) };

        Part(PrimitiveType.Cylinder, transform, new Vector3(0, .5f, 0), new Vector3(.6f, .5f, .6f), stone, "Orb Pedestal");
        var b = new GameObject("Orb Bowl").transform; b.SetParent(transform, false); b.localPosition = bowlOffset; bowl = b;
        Part(PrimitiveType.Cylinder, b, new Vector3(0, .5f, 0), new Vector3(.6f, .5f, .6f), stone, "Bowl Pedestal");
        bowlGlow = new Material(unlit); SetColor(bowlGlow, new Color(.15f, .3f, .45f));
        var rim = Part(PrimitiveType.Cylinder, b, new Vector3(0, 1.03f, 0), new Vector3(.7f, .03f, .7f), bowlGlow, "Bowl Rim"); Destroy(rim.GetComponent<Collider>());
        bowlLight = Light(b, new Vector3(0, 1.4f, 0), new Color(.45f, .75f, 1f), .6f);

        var o = GameObject.CreatePrimitive(PrimitiveType.Sphere); o.name = "Light Orb"; orb = o.transform;
        orb.SetParent(transform, false); orb.localScale = Vector3.one * .28f; home = transform.TransformPoint(new Vector3(0, 1.2f, 0)); orb.position = home;
        var om = new Material(unlit); SetColor(om, new Color(1f, .85f, .45f)); o.GetComponent<Renderer>().sharedMaterial = om;
        orbLight = Light(orb, Vector3.zero, new Color(1f, .8f, .45f), 1.5f);
        rb = o.AddComponent<Rigidbody>(); rb.mass = .5f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        if (Story.Has(ShardRunePuzzle.FlagOf(puzzleId))) { Seat(false); return; }
        if (Project.Forest.PlayerRuntimeMode.VRActive)
        {
            var grab = o.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            o.AddComponent<Carryable>().allowHandCarry = true;
            grab.throwOnDetach = false; grab.useDynamicAttach = true;
        }
        else o.AddComponent<Carryable>();
    }

    static GameObject Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, string name)
    {
        var g = GameObject.CreatePrimitive(t); g.name = name; g.transform.SetParent(parent, false);
        g.transform.localPosition = pos; g.transform.localScale = scale; g.GetComponent<Renderer>().sharedMaterial = m; return g;
    }
    static Light Light(Transform parent, Vector3 pos, Color c, float intensity)
    {
        var l = new GameObject("Glow").AddComponent<Light>(); l.transform.SetParent(parent, false); l.transform.localPosition = pos;
        l.type = LightType.Point; l.color = c; l.range = 3f; l.intensity = intensity; l.shadows = LightShadows.None; return l;
    }
    static void SetColor(Material m, Color c) { m.color = c; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); }

    void Update()
    {
        if (Solved || !orb) return;
        var cam = Camera.main;
        if (cam && !hinted && Flat(cam.transform.position - transform.position) < 6f)
        {
            hinted = true;
            ShardlightHUD.ShowHint(Project.Forest.PlayerRuntimeMode.VRActive ? "Look at the {orb} and pinch right thumb + middle, or grab it. Walk to the empty {bowl}." : introHint, 6f);
        }
        if (bowlGlow) SetColor(bowlGlow, Color.Lerp(new Color(.12f, .25f, .4f), new Color(.35f, .65f, 1f), .5f + .5f * Mathf.Sin(Time.time * 2.5f)));   // "put it here"
        bool carried = orb.TryGetComponent<Carryable>(out var carry) && carry.allowHandCarry && carry.Held;
        if ((carried && Flat(orb.position - bowl.position) < snapRadius) ||
            Vector3.Distance(orb.position, bowl.position + Vector3.up * 1.15f) < snapRadius) { Seat(true); return; }
        if (!carried && cam && Flat(orb.position - cam.transform.position) > 10f &&
            Flat(orb.position - home) > 2f && !rb.isKinematic && rb.linearVelocity.sqrMagnitude < .05f)
            orb.position = home;
        if (orb.position.y < transform.position.y - 6f) { rb.linearVelocity = Vector3.zero; orb.position = home; }   // fell off the world: back on its pedestal
    }

    void Seat(bool now)
    {
        Solved = true;
        var grab = orb.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (grab) Destroy(grab);                                   // makes the hand let go
        var carry = orb.GetComponent<Carryable>(); if (carry) Destroy(carry);
        rb.isKinematic = true; rb.useGravity = false;
        StartCoroutine(SnapIn(now));
        Story.Set(ShardRunePuzzle.FlagOf(puzzleId)); ShardMissions.ObjectiveDone(puzzleId); TutorialSequence.Signal(puzzleId);
        if (now) { ShardlightHUD.PlayChime(1); ShardlightHUD.ShowHint(solvedHint, 4f); }
    }
    IEnumerator SnapIn(bool animate)
    {
        yield return null;                                         // let the grab release first
        Vector3 from = orb.position, to = bowl.position + Vector3.up * 1.2f;
        for (float t = 0; animate && t < 1f; t += Time.deltaTime / .35f) { orb.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, t)); yield return null; }
        orb.position = to; orb.rotation = Quaternion.identity;
        SetColor(bowlGlow, new Color(1f, .85f, .45f)); bowlLight.color = new Color(1f, .8f, .45f); bowlLight.intensity = 2.5f;
    }
}
