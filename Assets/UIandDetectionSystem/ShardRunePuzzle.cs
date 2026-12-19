using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// A small memory puzzle that works the same in VR and on desktop: a row of carved stones lights up one by one,
/// then the player touches them in the same order (VR: point at / reach the stone and pull the trigger;
/// desktop: look at it and press Interact). A wrong stone dims them all and the order plays again.
/// When solved it sets the story flag "puzzle:<id>", completes mission objectives "id:<id>",
/// signals TutorialSequence "<id>" and fires On Solved. Remembers being solved across saves.
/// Builds its own stones (in a row along this object's X axis, facing this object's -Z, i.e. towards the player).
public class ShardRunePuzzle : MonoBehaviour
{
    public string puzzleId = "rune_gate";
    [Range(3, 5)] public int stones = 3;
    public float spacing = 1.6f;
    [Tooltip("The order plays when the player comes this close.")] public float showRange = 7f;
    [TextArea] public string introHint = "Watch the {runes} light up, then touch them in the same order.";
    public string solvedHint = "The runes answer. Something unlocks.";
    public UnityEvent onSolved;
    [Tooltip("Lights switched on when it's solved (e.g. over the throne).")] public Light[] lightOnSolve;
    [Tooltip("The stones sink into the floor and disappear once solved.")] public bool vanishWhenSolved = true;
    [Tooltip("Stay solved after leaving and coming back. Off = the stones are always there when you walk in.")] public bool remember = false;

    static readonly Color[] RuneColors = { new Color(1f, .78f, .35f), new Color(.4f, .75f, 1f), new Color(.5f, 1f, .6f), new Color(1f, .45f, .4f), new Color(.85f, .55f, 1f) };
    static readonly string[] RuneNames = { "sun rune", "moon rune", "leaf rune", "flame rune", "star rune" };

    public bool Solved { get; private set; }
    public static string FlagOf(string id) => "puzzle:" + id;

    readonly List<Material> glyphs = new List<Material>(); readonly List<Light> lights = new List<Light>();
    int[] order; int progress; bool showing, shownOnce; float lastPress = -9f;

    void Start()
    {
        Build();
        // a fixed order per puzzle (so a retry isn't a different puzzle), never simply left to right
        var rng = new System.Random(puzzleId.GetHashCode());
        do { order = new int[stones]; for (int i = 0; i < stones; i++) order[i] = i; for (int i = stones - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); } }
        while (IsSorted(order));
        if (!remember) Story.Unset(FlagOf(puzzleId));   // always a fresh puzzle on arrival (also clears it from older saves)
        if (Story.Has(FlagOf(puzzleId))) { Solved = true; for (int i = 0; i < stones; i++) Lit(i, 1f); Finish(false); if (vanishWhenSolved) gameObject.SetActive(false); }
        else for (int i = 0; i < stones; i++) Lit(i, .08f);
    }
    static bool IsSorted(int[] a) { for (int i = 1; i < a.Length; i++) if (a[i] < a[i - 1]) return false; return true; }

    void Build()
    {
        var stoneMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        stoneMat.color = new Color(.36f, .34f, .32f); if (stoneMat.HasProperty("_Smoothness")) stoneMat.SetFloat("_Smoothness", .15f);
        var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        for (int i = 0; i < stones; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Cube); s.name = "Rune Stone " + (i + 1);
            s.transform.SetParent(transform, false);
            s.transform.localPosition = new Vector3((i - (stones - 1) * .5f) * spacing, .6f, 0f);
            s.transform.localScale = new Vector3(.7f, 1.2f, .35f);
            s.GetComponent<Renderer>().sharedMaterial = stoneMat;
            s.AddComponent<RuneStone>().Setup(this, i);
            // the carved rune: a glowing disc on the face towards the player, plus a little light
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(g.GetComponent<Collider>()); g.name = "Rune";
            g.transform.SetParent(s.transform, false); g.transform.localPosition = new Vector3(0f, .15f, -.51f);
            g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); g.transform.localScale = new Vector3(.55f, .02f, .32f);
            var m = new Material(unlit); glyphs.Add(m); g.GetComponent<Renderer>().sharedMaterial = m;
            var l = new GameObject("Rune Light").AddComponent<Light>(); l.transform.SetParent(s.transform, false); l.transform.localPosition = new Vector3(0f, .15f, -1.2f);
            l.type = LightType.Point; l.range = 3f; l.shadows = LightShadows.None; l.color = RuneColors[i % RuneColors.Length]; lights.Add(l);
        }
    }

    void Lit(int i, float k)
    {
        var c = Color.Lerp(new Color(.08f, .08f, .08f), RuneColors[i % RuneColors.Length], k);
        glyphs[i].color = c; if (glyphs[i].HasProperty("_BaseColor")) glyphs[i].SetColor("_BaseColor", c);
        lights[i].intensity = 2.5f * k;
    }

    void Update()
    {
        if (Solved || showing) return;
        var cam = Camera.main; if (!cam) return;
        Vector3 a = cam.transform.position, b = transform.position; a.y = b.y = 0f;
        bool near = Vector3.Distance(a, b) < showRange;
        if (near && !shownOnce) { shownOnce = true; ShardlightHUD.ShowHint(introHint, 6f); StartCoroutine(Show(1.2f)); }
        if (!near && progress == 0) shownOnce = false;   // walked away: play it again on the way back
    }

    IEnumerator Show(float delay)
    {
        showing = true; progress = 0;
        for (int i = 0; i < stones; i++) Lit(i, .08f);
        yield return new WaitForSeconds(delay);
        foreach (int i in order)
        {
            ShardlightHUD.PlayChime(7);
            for (float t = 0; t < 1f; t += Time.deltaTime / .25f) { Lit(i, t); yield return null; }
            yield return new WaitForSeconds(.5f);
            for (float t = 1; t > 0f; t -= Time.deltaTime / .25f) { Lit(i, Mathf.Max(.08f, t)); yield return null; }
            Lit(i, .08f);
            yield return new WaitForSeconds(.25f);
        }
        showing = false;
    }

    public string PromptFor(int i) => Solved || showing ? "" : "Touch the " + RuneNames[i % RuneNames.Length];

    public void Press(int i)
    {
        if (Solved || showing || Time.time - lastPress < .3f) return;
        lastPress = Time.time;
        if (order[progress] == i)
        {
            Lit(i, 1f); progress++;
            if (progress >= stones) { Solved = true; Finish(true); }
        }
        else
        {
            ShardlightHUD.ShowHint("Wrong order. Watch the {runes} again.", 3f);
            StartCoroutine(Show(1f));
        }
    }

    void Finish(bool now)
    {
        Story.Set(FlagOf(puzzleId)); ShardMissions.ObjectiveDone(puzzleId); TutorialSequence.Signal(puzzleId);
        if (lightOnSolve != null) foreach (var l in lightOnSolve) if (l) l.enabled = true;
        if (now) { ShardlightHUD.PlayChime(1); ShardlightHUD.ShowHint(solvedHint, 4f); StartCoroutine(Celebrate()); }
        onSolved?.Invoke();
    }
    IEnumerator Celebrate()
    {
        for (float t = 0; t < 1.5f; t += Time.deltaTime) { for (int i = 0; i < stones; i++) Lit(i, .6f + .4f * Mathf.Abs(Mathf.Sin(t * 6f + i))); yield return null; }
        for (int i = 0; i < stones; i++) Lit(i, 1f);
        if (!vanishWhenSolved) yield break;
        yield return new WaitForSeconds(.6f);
        Vector3 from = transform.position;
        for (float t = 0; t < 1.6f; t += Time.deltaTime)
        {
            transform.position = from + Vector3.down * 1.4f * Mathf.SmoothStep(0, 1, t / 1.6f) + Vector3.right * Mathf.Sin(t * 45f) * .01f;   // grinding down into the floor
            yield return null;
        }
        gameObject.SetActive(false);
    }
}

/// One stone of a ShardRunePuzzle: the thing the interact prompt / trigger targets.
public class RuneStone : MonoBehaviour, IInteractable
{
    ShardRunePuzzle puzzle; int index;
    public void Setup(ShardRunePuzzle p, int i) { puzzle = p; index = i; }
    public string Prompt => puzzle ? puzzle.PromptFor(index) : "";
    public void Interact() { if (puzzle) puzzle.Press(index); }
}
