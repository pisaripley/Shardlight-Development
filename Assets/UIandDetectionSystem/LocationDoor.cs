// The way between a location's outside and inside (castle grounds <-> great hall). A glowing marker on the ground
// at the doorway; walk into it and the screen fades and you arrive at the matching door on the other side, facing
// into the room (or out onto the grounds). The castle itself can't be walked into, and halls can't be walked out of:
// this marker is the only way through.
// Set-up: Tools > Shard > Story > Build Location Doors places these (and the seals) in every location.
// "Forward" (blue axis) points to where the player should stand on arrival.
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(BoxCollider))]
public class LocationDoor : MonoBehaviour
{
    public string leadsTo = "Castle Interior";
    public string label = "Enter the castle";
    [Tooltip("Stays shut until this story flag is set (e.g. puzzle:rune_gate). Empty = always open.")] public string requiresFlag = "";
    [Tooltip("...or until this mission is passed (for saves from before the lock existed).")] public string orMissionDone = "";
    public string lockedHint = "The way is sealed. Solve the {rune lock} first.";
    [Tooltip("Also stays shut until the player carries this shard (e.g. Warmth). Empty = no shard needed.")] public string requiresShard = "";
    bool Locked => (!string.IsNullOrEmpty(requiresFlag) && !Story.Has(requiresFlag) && (string.IsNullOrEmpty(orMissionDone) || !ShardMissions.IsDone(orMissionDone)))
                || (!string.IsNullOrEmpty(requiresShard) && !ShardlightHUD.HasShard(requiresShard));
    float lockedSaid = -9f;
    [Tooltip("Invisible (no ring, beam or glow) until unlocked, then it lights up.")] public bool hiddenWhileLocked = false;
    [Tooltip("Ends the chapter instead of loading Leads To: passes this mission, shows the outro, then the next chapter.")] public string endsChapterWithMission = "";
    [TextArea(1, 2)] public string outro = "";
    Transform beam; bool wasLocked;

    static string arrivingFrom; static float arrivedAt;
    Transform ring; Light glow; bool busy; Material beamMat;
    public static readonly Color Blue = new Color(.35f, .7f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
    static void Loaded(Scene s, LoadSceneMode m)
    {
        arrivedAt = Time.unscaledTime;
        if (string.IsNullOrEmpty(arrivingFrom)) return;
        foreach (var d in FindObjectsByType<LocationDoor>(FindObjectsSortMode.None))
            if (d.leadsTo == arrivingFrom) { d.StartCoroutine(d.Arrive()); break; }
        arrivingFrom = null;
    }

    IEnumerator Arrive()
    {
        yield return null; yield return null;                       // let the player rig settle first
        var f = transform.forward; f.y = 0f;
        Story.MovePlayer(transform.position + f.normalized * 2.4f, Quaternion.LookRotation(f).eulerAngles.y);
    }

    void Reset() { var b = GetComponent<BoxCollider>(); b.isTrigger = true; b.size = new Vector3(3.6f, 3f, 1.2f); b.center = new Vector3(0f, 1.5f, 0f); }

    void Start()
    {
        GetComponent<BoxCollider>().isTrigger = true;
        // the marker: a soft ring on the floor, a faint column of light, a gentle glow
        var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        var c = Blue;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c); else mat.color = c;
        var r = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(r.GetComponent<Collider>());
        r.name = "Marker"; r.transform.SetParent(transform, false); r.transform.localPosition = new Vector3(0f, .03f, 0f); r.transform.localScale = new Vector3(1.6f, .01f, 1.6f);
        r.GetComponent<Renderer>().sharedMaterial = mat; ring = r.transform;
        // a tall blue beam: "this way to another place" (yellow beams are objectives)
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        beamMat = new Material(sh ? sh : Shader.Find("Sprites/Default"));
        if (sh) { beamMat.SetFloat("_Surface", 1f); beamMat.SetFloat("_Blend", 2f); beamMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); beamMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One); beamMat.SetFloat("_ZWrite", 0f); beamMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); beamMat.renderQueue = 3000; }
        var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(b.GetComponent<Collider>());
        b.name = "Beam"; b.transform.SetParent(transform, false); b.transform.localPosition = Vector3.up * 4f; b.transform.localScale = new Vector3(1.6f, 4f, 1.6f);
        beam = b.transform; wasLocked = Locked;
        var br = b.GetComponent<Renderer>(); br.sharedMaterial = beamMat; br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; br.receiveShadows = false;
        var lg = new GameObject("Glow"); lg.transform.SetParent(transform, false); lg.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        glow = lg.AddComponent<Light>(); glow.type = LightType.Point; glow.color = c; glow.range = 4f; glow.intensity = 1.2f; glow.shadows = LightShadows.None;
    }

    void Update()
    {
        float p = .5f + .5f * Mathf.Sin(Time.time * 1.6f);            // slow breathing, never a flash
        if (ring) ring.localScale = new Vector3(1.5f + .2f * p, .01f, 1.5f + .2f * p);
        if (glow) glow.intensity = .8f + .6f * p;
        bool locked = Locked;
        if (ring) ring.gameObject.SetActive(!locked);   // no "walk in here" ring while it's sealed
        if (hiddenWhileLocked) { if (beam) beam.gameObject.SetActive(!locked); if (glow) glow.enabled = !locked; }
        if (wasLocked && !locked) ShardlightHUD.PlayChime(2);   // it just opened
        wasLocked = locked;
        if (hiddenWhileLocked && locked) return;
        if (beamMat) { var bc = Locked ? new Color(.45f, .45f, .5f) : Blue; bc.a = (Locked ? .08f : .22f) + .1f * p; beamMat.color = bc; if (beamMat.HasProperty("_BaseColor")) beamMat.SetColor("_BaseColor", bc); }
        var cam = Camera.main;
        if (cam && Vector3.Distance(cam.transform.position, transform.position) < 4f) ShardlightHUD.SetContext(Locked ? (requiresFlag == "echoes:gate" ? "Hall sealed by the three monuments" : "Sealed by the rune lock") : label);
    }

    void OnTriggerEnter(Collider other)
    {
        if (busy || Time.unscaledTime - arrivedAt < 2f || !Story.IsPlayer(other) || ShardlightFail.Showing) return;
        if (Locked) { if (Time.unscaledTime - lockedSaid > 4f) { lockedSaid = Time.unscaledTime; ShardlightHUD.ShowHint(lockedHint, 4f); } return; }
        if (!string.IsNullOrEmpty(endsChapterWithMission)) { busy = true; StartCoroutine(EndChapter()); return; }
        busy = true; arrivingFrom = gameObject.scene.name;
        Story.SaveShards();
        Story.Load(leadsTo, label.ToUpperInvariant());
    }

    IEnumerator EndChapter()
    {
        Story.Set("mission:" + endsChapterWithMission);
        Story.Set("chapter:" + Story.Home(gameObject.scene.name));   // so the mission runner doesn't also end it
        Story.LockMovement(true);
        ShardlightHUD.PlayChime(1);
        if (!string.IsNullOrEmpty(outro)) yield return ShardMissions.Card("CHAPTER COMPLETE", outro, 4f);
        Story.NextChapter();
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, .8f, .4f, .4f); Gizmos.matrix = transform.localToWorldMatrix;
        var b = GetComponent<BoxCollider>(); if (b) Gizmos.DrawCube(b.center, b.size);
        Gizmos.color = Color.blue; Gizmos.DrawLine(Vector3.up, Vector3.up + Vector3.forward * 2.4f);
    }
}
