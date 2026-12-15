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

    static string arrivingFrom; static float arrivedAt;
    Transform ring; Light glow; bool busy;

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
        var c = new Color(1f, .85f, .5f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c); else mat.color = c;
        var r = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(r.GetComponent<Collider>());
        r.name = "Marker"; r.transform.SetParent(transform, false); r.transform.localPosition = new Vector3(0f, .03f, 0f); r.transform.localScale = new Vector3(1.6f, .01f, 1.6f);
        r.GetComponent<Renderer>().sharedMaterial = mat; ring = r.transform;
        var lg = new GameObject("Glow"); lg.transform.SetParent(transform, false); lg.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        glow = lg.AddComponent<Light>(); glow.type = LightType.Point; glow.color = c; glow.range = 4f; glow.intensity = 1.2f; glow.shadows = LightShadows.None;
    }

    void Update()
    {
        float p = .5f + .5f * Mathf.Sin(Time.time * 1.6f);            // slow breathing, never a flash
        if (ring) ring.localScale = new Vector3(1.5f + .2f * p, .01f, 1.5f + .2f * p);
        if (glow) glow.intensity = .8f + .6f * p;
        var cam = Camera.main;
        if (cam && Vector3.Distance(cam.transform.position, transform.position) < 4f) ShardlightHUD.SetContext(label);
    }

    void OnTriggerEnter(Collider other)
    {
        if (busy || Time.unscaledTime - arrivedAt < 2f || !Story.IsPlayer(other) || ShardlightFail.Showing) return;
        busy = true; arrivingFrom = gameObject.scene.name;
        Story.SaveShards();
        Story.Load(leadsTo, label.ToUpperInvariant());
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, .8f, .4f, .4f); Gizmos.matrix = transform.localToWorldMatrix;
        var b = GetComponent<BoxCollider>(); if (b) Gizmos.DrawCube(b.center, b.size);
        Gizmos.color = Color.blue; Gizmos.DrawLine(Vector3.up, Vector3.up + Vector3.forward * 2.4f);
    }
}
