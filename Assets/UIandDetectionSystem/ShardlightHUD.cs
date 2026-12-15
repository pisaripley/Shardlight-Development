using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

public enum StealthLevel { Hidden, Suspicious, Detected }

/// Shardlight HUD (VR + desktop). Top-left health + stamina with hints/shards/alert under, bottom objectives,
/// bottom-left radar, top-right DISCOVERED. Health: ShardlightHUD.Damage(.25f) / Heal(.25f).
/// Also watches the golems (stealth state + sounds). One per scene.
/// Code: ShardlightHUD.AddObjective("gate", "Sneak past the [Golem] to the {Castle Gate}"); CompleteObjective("gate");
///       ShowHint("..."); CollectShard("Echo");   {gold}  [red]
[DefaultExecutionOrder(-50)]
public class ShardlightHUD : MonoBehaviour
{
    [Serializable] public class Objective { public string id = "find_shard"; [TextArea(1, 3)] public string text = "Find the {Shard of Echo} hidden in the ruins"; public bool optional; [NonSerialized] public bool done; }

    [Header("Objectives - {gold}  [red]")]
    public List<Objective> objectives = new List<Objective> { new Objective() };
    public Color keyColor = new Color(1f, .78f, .27f), dangerColor = new Color(1f, .42f, .32f);
    [Header("Hints")]
    [TextArea(1, 3)] public string startHint = "Stay out of the golems' sight. Their vision cones show on your {radar}.";
    [Header("Shards")]
    public string[] shardNames = { "Sight", "Warmth", "Echo" };
    public Color[] shardColors = { new Color(1f, .93f, .62f), new Color(1f, .58f, .24f), new Color(.74f, .64f, 1f) };
    [Header("Discovered / Seeking")]
    [Tooltip("dimTime: seconds for SEEKING to fade red -> white -> grey while they search. fadeOutTime: vanish once they stop.")]
    public float blinkRate = 2f, dimTime = 15f, fadeOutTime = 1.5f;
    public bool showSnapshot = true;
    [Header("Radar")]
    public float radarRange = 30f, radarRangeDiscovered = 55f, radarSize = 240f, pursuitRadius = 7f, searchRadius = 11f;
    [Header("Health & Stamina")]
    public Color healthColor = new Color(.92f, .27f, .32f), staminaColor = new Color(1f, .83f, .3f);
    /// 0-1. Stamina is driven by the player's sprinting (DesktopForestPlayer).
    public static float Health = 1f, Stamina = 1f;
    public static bool Exhausted;
    /// What the player is holding ("bow", "bomb"...), set by WristInventory. Opens the aim ring.
    public static string HeldItem;
    /// Ammo for the held weapon ("bow"/"bomb", or null to hide), set by WristInventory. Refill 0-1 shows a recharge bar, -1 hides it.
    public static string AmmoKind; public static int AmmoCount, AmmoMax; public static float AmmoRefill = -1f;                      // ran out: no sprint until it refills a bit
    public static void Damage(float amount) { Health = Mathf.Clamp01(Health - amount); if (Instance && amount > 0f) Instance.hurt = 1f; }   // also flashes the screen red
    /// Spend stamina (sprint, jump, aim, swing). False = not enough, so don't do the action. Refills shortly after you stop.
    public static bool UseStamina(float amount)
    {
        if (Exhausted || Stamina <= 0f) return false;
        Stamina = Mathf.Max(0f, Stamina - amount); StaminaUsedAt = Time.time;
        if (Stamina <= 0f) Exhausted = true;
        return true;
    }
    public static float StaminaUsedAt = -9f;
    /// True while the player aims a bow or bomb (desktop): zooms the view, slows movement, tightens the reticle.
    public static bool Aiming;
    /// Spirit 0-1: fills while praying, fades slowly, and speeds up stamina recovery (DesktopForestPlayer).
    public static float Spirit = .5f;
    /// True while the player kneels in prayer: the screen gets a soft golden light.
    public static bool Praying;
    public static void Heal(float amount) => Health = Mathf.Clamp01(Health + amount);
    [Header("Safety check (start of the level)")]
    [Tooltip("Pause at the start and ask the player to clear their space, then continue on the battle-cry pose (VR) or Enter (desktop).")]
    public bool safetyCheck = true;
    static bool safetyShown;
    [Tooltip("Seconds the pose must be held.")] public float poseHold = 1f;
    [Tooltip("The warrior picture on the safety tab. Empty = loads BattleCry from a Resources folder.")] public Texture2D safetyImage;
    [Header("Layout")]
    public bool forceVR;
    public TMP_FontAsset font;
    [Tooltip("VR visor: how far in front of your eyes the HUD sits (metres), how wide it spans (degrees), and how tightly it follows your head.")]
    public float vrHudDistance = 1.1f, vrHudWidth = 70f, vrFollow = 10f;   // 70 deg: the HUD sits inside the sharp middle of the view
    Quaternion hudRot;
    [Header("Visor (helmet-style HUD)")]
    [Tooltip("Draw the HUD on a curved lens that wraps around your view, like a helmet display. Works in VR and on desktop.")]
    public bool visor = true;
    [Tooltip("VR: how wide the visor wraps (degrees) and how far the lens sits from your eyes (metres). Kept to 64 or less so every corner stays inside the headset's view.")]
    public float visorWidthVR = 62f, visorRadiusVR = 1.6f;
    const float VisorMaxVR = 64f, VisorVR = 50f;   // wider than this and the corner panels fall outside what each eye can see
    [Tooltip("Desktop: how much of the screen the visor covers (1 = edge to edge).")]
    [Range(.8f, 1f)] public float visorFillDesktop = .94f;
    [Tooltip("How much the lens wraps around you. 0 = flat, 1 = full helmet wrap. Keep it gentle (about 0.3-0.45).")]
    [Range(0f, 1f)] public float visorCurve = .35f;
    [Tooltip("A layer nothing else uses. The HUD is drawn privately on it, then shown on the curved lens.")]
    public int visorLayer = 30;
    RenderTexture visorRT; Camera visorCam; Transform visorTf; MeshFilter visorMesh; Material visorMat; float visorH, visorV, visorTick, visorFov, visorAspect;
    readonly List<Image> frameParts = new List<Image>(); Image crest, crestGlow;
    [Header("Colours")]
    public Color gold = new Color(1f, .82f, .42f), panel = new Color(.08f, .07f, .09f, .82f), textColor = new Color(.97f, .94f, .87f);
    public Color calm = new Color(.62f, .76f, .92f), suspicious = new Color(1f, .8f, .25f), detected = new Color(1f, .3f, .2f);
    [Header("Sounds (optional - chimes are generated if empty)")]
    public AudioClip objectiveClip, shardClip, suspiciousClip, detectedClip, caughtClip;
    [Range(0, 1)] public float volume = .7f;

    public static ShardlightHUD Instance { get; private set; }
    static readonly List<string> shards = new List<string>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset0() { Instance = null; shards.Clear(); Health = Stamina = 1f; Spirit = .5f; Exhausted = Praying = false; }

    bool built, vr, engaged, wasDetected, wasSus, wasCaught, searching;
    StealthLevel level;
    Image hurtImg; float hurt;
    Image border; float borderFlash; bool wasSusBorder, wasDetBorder; Sprite glowSprite;
    readonly List<RectTransform> waves = new List<RectTransform>(); readonly List<float> heat = new List<float>();
    GameObject safety; Image safetyGlow, safetyIcon; float poseTime, fistsTime, glow, shine = -1f, enterTime; bool entered; float skipTime; UnityEngine.InputSystem.InputAction skipIn; MonoBehaviour player; System.Reflection.MethodInfo handFn;
    CanvasGroup ammoGroup; Image ammoIcon, ammoBar; TextMeshProUGUI ammoText; Sprite arrowIcon, bombIcon; int lastAmmo = -1; float ammoPop;
    Image reticle, hitX; float hitFlash; bool hitKill;
    readonly Dictionary<string, Image> aims = new Dictionary<string, Image>();
    /// Flashes the hit marker on the reticle (red X when something breaks).
    public static void HitMarker(bool kill = false) { var h = Instance; if (h) { h.hitFlash = 1f; h.hitKill = kill; } }
    public Color spiritColor = new Color(.55f, .82f, 1f);
    Image hpFill, stFill, spFill; float hpShown = 1f, stShown = 1f, spShown = .5f, prayGlow; const float BarW = 220f;
    // intro: the HUD's panels appear one after another, then the bars fill to their (saved) levels
    class IntroPanel { public RectTransform rt; public CanvasGroup g; public Vector2 home, from; public float delay; }
    readonly List<IntroPanel> intro = new List<IntroPanel>();
    float introAt = -1f; bool introWaiting;
    Image faithIcon; Sprite[] faithFrames;
    const float IntroBars = .75f, BarFill = .85f, BarGap = .2f, IntroLength = IntroBars + 2f * BarGap + BarFill + .5f;
    /// Replay the HUD intro (e.g. after respawning at a checkpoint).
    public static void PlayIntro() { if (Instance && Instance.built) Instance.BeginIntro(); }
    float seek, fade, alpha, pop, yaw, range, golemScan, hintUntil;
    Vector3 seenFrom;                                   // eyes of the golem that spotted you (for the photo)
    RawImage photo; Image photoFrame;
    int lastWanted;
    Transform cam;
    RectTransform canvasRT, world, northRT; Image searchArea;
    TextMeshProUGUI hint, context, objMain, objExtra, disc, shardCount;
    GameObject alertRow;
    Image[] shardPips, alertPips;
    Image rim;
    AudioSource audioSrc;
    Sprite circle, ring, rounded;
    Material overlay;
    GolemGuardAI[] golems = new GolemGuardAI[0];
    ShardPickup[] pickups = new ShardPickup[0];
    readonly List<Blip> blips = new List<Blip>();
    readonly List<Image> shardMarks = new List<Image>();
    class Blip { public Image zone, dot; public RadarCone cone; }
    readonly List<Vector3> used = new List<Vector3>();   // search zones already drawn this frame

    // ---------------------------------------------------------------- public API
    public static void AddObjective(string id, string text, bool optional = false)
    {
        var h = Instance; if (!h) return;
        var o = h.Find(id);
        if (o == null) { h.objectives.Add(new Objective { id = id, text = text, optional = optional }); h.Play(h.objectiveClip, 0); Narrator.Say("New objective: " + text); }
        else { o.text = text; o.done = false; }
        h.RefreshObjectives();
    }
    public static void CompleteObjective(string id)
    {
        ShardMissions.ObjectiveDone(id);                     // mission steps waiting on "id:<id>"
        var h = Instance; var o = h ? h.Find(id) : null; if (o == null || o.done) return;
        o.done = true; h.Play(h.objectiveClip, 1); h.RefreshObjectives(); h.StartCoroutine(h.RemoveLater(o));
    }
    public static void SetObjectiveText(string id, string text) => AddObjective(id, text);
    public static void RemoveObjective(string id) { var h = Instance; if (h) { h.objectives.RemoveAll(o => o.id == id); h.RefreshObjectives(); } }
    /// A quiet second line in the hint panel for what's around you right now (the food you're next to, what your buttons do).
    /// Call it every frame while it applies; it disappears by itself when you stop. Never read aloud.
    public static void SetContext(string text) { contextText = text; contextFrame = Time.frameCount; }
    static string contextText; static int contextFrame = -10;
    public static void ShowHint(string text, float seconds = 5f) { var h = Instance; if (!h || !h.built) return; h.hint.text = h.Markup(text); h.hintUntil = Time.time + seconds; Narrator.Say(text); }
    public static void ShowMessage(string text, float seconds = 3f) => ShowHint(text, seconds);
    public static bool HasShard(string name) => shards.Contains(name);
    /// New game: forget collected shards.
    public static void ResetProgress() { shards.Clear(); Health = Stamina = 1f; Exhausted = false; }
    public static int ShardsCollected => shards.Count;
    public static void CollectShard(string name, AudioClip clip = null)
    {
        if (!shards.Contains(name)) shards.Add(name);
        var h = Instance; if (!h) return;
        h.RefreshShards(); h.Play(clip ? clip : h.shardClip, 2);
        ShowHint("{Shard of " + name + "} recovered", 3.5f);
    }
    /// Short status for the VR wrist watch (WristInventory): current objective, shards, alert. Plain text, no markup.
    public static string WristSummary
    {
        get
        {
            var h = Instance; if (!h) return "";
            var o = h.objectives.Find(x => !x.done && !x.optional) ?? h.objectives.Find(x => !x.done);
            string goal = o == null ? "No current objective" : Regex.Replace(o.text ?? "", @"[\{\}\[\]]", "");
            return goal + "\nShards " + shards.Count + "/" + h.shardNames.Length + (WantedSystem.Level > 0 ? "   Alert " + WantedSystem.Level : "");
        }
    }
    public static bool IsPlayer(Component c) { for (var t = c.transform; t; t = t.parent) if (t.CompareTag("Player")) return true; return false; }

    // Every gameplay scene gets a HUD (and so the safety check), even if nobody placed one.
    // Skipped in the main menu scene. A HUD you placed yourself is used as-is.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnScene;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnScene;
        OnScene(default, default);
    }
    static void OnScene(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (FindFirstObjectByType<ShardlightHUD>() || (ShardlightMenus.Instance && ShardlightMenus.Instance.isMainMenu)) return;
        new GameObject("ShardlightHUD (auto)").AddComponent<ShardlightHUD>().objectives.Clear();   // no placeholder objective in scenes you didn't set up
    }

    // ---------------------------------------------------------------- setup
    void Awake() { if (Instance && Instance != this) { enabled = false; return; } Instance = this; audioSrc = gameObject.AddComponent<AudioSource>(); range = radarRange; }
    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (visorRT) { visorRT.Release(); Destroy(visorRT); }
        if (visorCam) Destroy(visorCam.gameObject);
        if (visorTf) Destroy(visorTf.gameObject);
        if (canvasRT && visor) Destroy(canvasRT.gameObject);
    }

    IEnumerator Start()
    {
        yield return null;                                   // let XR start first
        vr = forceVR || XRSettings.isDeviceActive;
        cam = Camera.main ? Camera.main.transform : null;
        circle = Sdf(64, p => p.magnitude - 30f, 0);
        ring = Sdf(128, p => Mathf.Abs(p.magnitude - 60f) - 1.5f, 0);
        var heart = Sdf(64, p => { p.y += 4f; var q = new Vector2(p.x + p.y, p.y - p.x) * .7071f;   // square turned 45deg + two round lobes
            var d = new Vector2(Mathf.Max(Mathf.Abs(q.x) - 12f, 0), Mathf.Max(Mathf.Abs(q.y) - 12f, 0)).magnitude + Mathf.Min(Mathf.Max(Mathf.Abs(q.x) - 12f, Mathf.Abs(q.y) - 12f), 0);
            return Mathf.Min(d, Mathf.Min((p - new Vector2(-8.5f, 8.5f)).magnitude, (p - new Vector2(8.5f, 8.5f)).magnitude) - 12f); }, 0);
        var bolt = Sdf(64, p => Poly(p, new[] { new Vector2(6, 28), new Vector2(-15, -1), new Vector2(-2, -1), new Vector2(-6, -28), new Vector2(15, 5), new Vector2(2, 5) }), 0);
        rounded = Sdf(64, p => { var q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - new Vector2(18f, 18f); return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude - 12f; }, 20);

        var go = new GameObject("HUD Canvas", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvasRT = (RectTransform)go.transform;

        var canvas = go.GetComponent<Canvas>();
        if (vr && !visor) { overlay = new Material(Shader.Find("UI/Default")); overlay.SetFloat("unity_GUIZTestMode", 8f); }   // VR: HUD never clips into walls
        if (visor) SetupVisor(go, canvas);
        else if (vr) { canvas.renderMode = RenderMode.WorldSpace; canvasRT.sizeDelta = new Vector2(1600, 900); canvasRT.localScale = Vector3.one * (2f * vrHudDistance * Mathf.Tan(vrHudWidth * .5f * Mathf.Deg2Rad) / 1600f); }   // sized by angle, so it fills your view the same at any distance
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = .5f;
        }
        // VR: the visor is already inside the sharp middle of the view, so panels sit near its edges (spread out, not stacked
        // in one corner) and are scaled so text reads at about 2 degrees tall. Layout: vitals then hints down the left,
        // DISCOVERED + ammo top right, radar bottom right, objectives bottom centre.
        float m = vr ? 40f : 40f, k = 1f;
        if (vr) panel.a = Mathf.Max(panel.a, .9f);            // darker backing: text stands out against bright sky and snow

        // whole screen: red shade when you take damage (drawn first, so everything else sits on top)
        var hr = Rect("Hurt", canvasRT, Vector2.zero, Vector2.zero, Vector2.zero); hr.anchorMax = Vector2.one;
        hurtImg = Img(hr, Sdf(128, p => .2f - .6f * p.magnitude / 64f, 0), Color.clear);   // light tint in the middle, stronger at the edges
        // screen border that flashes when you're being noticed (9-sliced so it stays a thin edge at any screen size)
        var bd = Rect("Alert Border", canvasRT, Vector2.zero, Vector2.zero, Vector2.zero); bd.anchorMax = Vector2.one;
        border = Img(bd, Sdf(64, p => (32f - Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y))) / 22f - .5f, 24), Color.clear); border.type = Image.Type.Sliced;
        glowSprite = SoftGlow();
        if (visor && !vr) BuildVisorFrame();   // VR: no frame, just the map and your stats

        // top left: health (heart) + stamina (bolt) bars
        var vt = Rect("Vitals", canvasRT, new Vector2(0, 1), new Vector2(m, -m), new Vector2(BarW + 70f, 110f)); vt.localScale = Vector3.one * k;
        var vbg = Img(vt, rounded, panel); vbg.type = Image.Type.Sliced;
        faithFrames = new Sprite[6];   // faith: a face with a halo, from a straight mouth to a full smile (the morale system will set how full it can get)
        for (int i = 0; i < faithFrames.Length; i++) { float sm = i / (faithFrames.Length - 1f); faithFrames[i] = Sdf(64, q => FaithIcon(q, sm), 0); }
        var faith = faithFrames[faithFrames.Length - 1];
        hpFill = Bar(vt, heart, healthColor, 0); stFill = Bar(vt, bolt, staminaColor, 1); spFill = Bar(vt, faith, spiritColor, 2);
        faithIcon = vt.GetChild(vt.childCount - 2).GetComponent<Image>();   // (the icon Bar() just made)
        faithIcon.rectTransform.pivot = new Vector2(.5f, .5f); faithIcon.rectTransform.anchoredPosition += new Vector2(12f, -12f);   // spin about its centre

        // right under it: hint + shards + alert
        float tk = k * (PlayerPrefs.GetInt("bigText", 0) == 1 ? 1.25f : 1f);   // hint text size; "Large text" in Accessibility makes it bigger still
        var tl = hintsPanel = Rect("Hints", canvasRT, new Vector2(0, 1), new Vector2(m, -m - (vr ? 150f : 138f) * k), new Vector2((vr ? 460 : 600) * tk, 10));   // clear gap under the bars, wide enough that hints don't wrap into a column
        var bg = Img(tl, rounded, new Color(panel.r, panel.g, panel.b, Mathf.Max(panel.a, .78f))); bg.type = Image.Type.Sliced;   // a touch darker so the words stand out over busy ground
        var v = tl.gameObject.AddComponent<VerticalLayoutGroup>(); v.padding = new RectOffset(28, 28, 22, 22); v.spacing = 14; v.childControlHeight = v.childControlWidth = true; v.childForceExpandHeight = false;
        tl.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        hint = Text(tl, "", 27 * tk, textColor, FontStyles.Bold); hint.lineSpacing = 10; Bold(hint);
        context = Text(tl, "", 26 * tk, textColor, FontStyles.Bold); context.lineSpacing = 6; Bold(context);   // what's around you (see SetContext)
        shardCount = Text(tl, "", 20 * tk, gold, FontStyles.Bold);
        shardPips = Pips(shardCount.transform, shardNames.Length, 120f * tk, tk);
        var a = Text(tl, "ALERT", 20 * tk, detected, FontStyles.Bold); alertRow = a.gameObject;
        alertPips = Pips(a.transform, WantedSystem.MaxLevel, 120f * tk, tk);

        // bottom: objectives
        var ob = Rect("Objectives", canvasRT, new Vector2(.5f, 0), new Vector2(0, m), new Vector2(vr ? 500 : 980, 150));
        if (vr) { objGroup = ob.gameObject.AddComponent<CanvasGroup>(); objGroup.alpha = 0f; }   // VR: objectives only pop up for a few seconds when they change
        var pool = Img(Rect("Shadow", ob, new Vector2(.5f, .5f), new Vector2(0, -8), new Vector2(vr ? 620 : 1150, 230)), SoftGlow(), new Color(0f, 0f, 0f, .5f)); pool.rectTransform.pivot = new Vector2(.5f, .5f);   // darkens bright scenes behind the words
        objMain = Text(ob, "", 30 * k, textColor, FontStyles.Bold); objMain.alignment = TextAlignmentOptions.Bottom; Fill(objMain.rectTransform, 0, 84);   // the objective, bold
        objExtra = Text(ob, "", 20 * k, textColor * .82f); objExtra.alignment = TextAlignmentOptions.Top; Fill(objExtra.rectTransform, 96, 54); objExtra.lineSpacing = 14;

        // top right: DISCOVERED
        var tr = Rect("Discovered", canvasRT, new Vector2(1, 1), new Vector2(-m, -m), new Vector2(560, 200));
        disc = Text(tr, "DISCOVERED", 50 * k, detected, FontStyles.Bold); disc.alignment = TextAlignmentOptions.TopRight; disc.characterSpacing = 14; Fill(disc.rectTransform, 0, 64); disc.rectTransform.pivot = Vector2.one;
        photoFrame = Img(Rect("Photo", tr, new Vector2(1, 1), new Vector2(0, -72), Vector2.one * 112 * k), null, Color.clear);   // snapshot of you, under the word
        photo = Rect("Image", photoFrame.transform, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 104 * k).gameObject.AddComponent<RawImage>();
        photo.raycastTarget = false; if (overlay) photo.material = overlay;
        disc.alpha = 0; photo.color = Color.clear;

        // top right, under DISCOVERED + photo: ammo for the held bow / bombs
        arrowIcon = Sdf(64, p => Mathf.Min(Mathf.Min(Seg(p, new Vector2(-20, -20), new Vector2(14, 14)) - 2.5f,
                                                     Poly(p, new[] { new Vector2(24, 24), new Vector2(8, 18), new Vector2(18, 8) })),
                                           Mathf.Min(Seg(p, new Vector2(-20, -20), new Vector2(-24, -10)), Seg(p, new Vector2(-20, -20), new Vector2(-10, -24))) - 2.5f), 0);
        bombIcon = Sdf(64, p => Mathf.Min(Mathf.Min((p - new Vector2(-3, -4)).magnitude - 18f, Seg(p, new Vector2(8, 10), new Vector2(17, 21)) - 2.5f), (p - new Vector2(21, 25)).magnitude - 4f), 0);
        var am = Rect("Ammo", canvasRT, Vector2.one, new Vector2(-m, -m - 196f * k), new Vector2(180f, 60f)); am.localScale = Vector3.one * k;
        ammoGroup = am.gameObject.AddComponent<CanvasGroup>(); ammoGroup.alpha = 0f;
        var abg = Img(am, rounded, panel); abg.type = Image.Type.Sliced;
        ammoIcon = Img(Rect("Icon", am, new Vector2(0, .5f), new Vector2(14f, 0f), Vector2.one * 36f), arrowIcon, gold);
        ammoText = Text(am, "", 32, textColor, FontStyles.Bold); ammoText.alignment = TextAlignmentOptions.Right;
        var at = ammoText.rectTransform; at.anchorMin = Vector2.zero; at.anchorMax = Vector2.one; at.offsetMin = new Vector2(58f, 6f); at.offsetMax = new Vector2(-16f, -4f);
        ammoBar = Img(Rect("Recharge", am, Vector2.zero, new Vector2(58f, 8f), new Vector2(106f, 4f)), null, gold);

        // bottom left: radar (disk masks cones/zones to a circle)
        // (VR: bottom right instead, so the left column is free for hints)
        var frame = vr ? Rect("Radar", canvasRT, new Vector2(1, 0), new Vector2(-m, m), Vector2.one * radarSize) : Rect("Radar", canvasRT, Vector2.zero, new Vector2(m, m), Vector2.one * radarSize);
        frame.localScale = Vector3.one * (vr ? .85f * k : k);
        var disk = Rect("Disk", frame, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * radarSize); disk.pivot = new Vector2(.5f, .5f);
        Img(disk, circle, panel); disk.gameObject.AddComponent<Mask>();
        world = Rect("World", disk, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
        searchArea = Img(Rect("Search Area", world, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero), circle, Color.clear);   // shared red area enemies sweep after losing you
        ShardMap.AttachMinimap(world);                       // the level's painted map under the blips (if it has one)
        var you = Cone(disk, 32f, 30f); you.color = new Color(gold.r, gold.g, gold.b, .45f);
        Img(Rect("You", disk, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 10), circle, gold).rectTransform.pivot = new Vector2(.5f, .5f);
        rim = Img(frame, ring, gold);
        var n = Text(frame, "N", 16 * k, gold, FontStyles.Bold); n.alignment = TextAlignmentOptions.Center; northRT = n.rectTransform; northRT.anchorMin = northRT.anchorMax = new Vector2(.5f, .5f); northRT.sizeDelta = new Vector2(24, 24);

        // centre: reticle (desktop only; in VR you aim with your hands). A dot, plus a shape for the weapon you hold.
        if (!vr)
        {
            reticle = Img(Rect("Reticle", canvasRT, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 6f), circle, new Color(1, 1, 1, .85f));
            var shapes = new Dictionary<string, Sprite>
            {
                ["sword"] = Sdf(64, p => Mathf.Max(Mathf.Abs(p.magnitude - 18f) - 2f, 10f - Mathf.Abs(p.x)), 0),                     // ( )  melee brackets
                ["bow"] = Sdf(64, p => { p = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)); return Mathf.Min(Seg(p, new Vector2(0, 9), new Vector2(0, 22)), Seg(p, new Vector2(9, 0), new Vector2(22, 0))) - 2f; }, 0),   // + crosshair
                ["bomb"] = Sdf(64, p => Mathf.Min(Mathf.Abs(p.magnitude - 20f) - 2f, (p - new Vector2(0, -27)).magnitude - 3.5f), 0),   // ring + landing dot
                ["potion"] = Sdf(64, p => Mathf.Abs((p - new Vector2(0, -4)).magnitude - 12f) - 2f, 0),                                  // small soft circle
            };
            shapes["torch"] = shapes["sword"];
            foreach (var kv in shapes) aims[kv.Key] = Img(Rect(kv.Key, reticle.transform, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 44f), kv.Value, Color.clear);
            hitX = Img(Rect("Hit marker", reticle.transform, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 36f), Sdf(64, p => Seg(new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)), new Vector2(9, 9), new Vector2(19, 19)) - 2.5f, 0), Color.clear);
        }

        // only at the very start of the story (the first scene), once per play session
        if (safetyCheck && !safetyShown && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == Story.Chapters[0]) { safetyShown = true; BuildSafety(); }
        if (vr && !visor)   // curve the visor: corner panels turn in to face your eyes, like a helmet display
            foreach (RectTransform c in canvasRT)
                if (c.anchorMin == c.anchorMax)
                    c.localRotation = Quaternion.Euler((c.anchorMin.y - .5f) * -24f, (c.anchorMin.x - .5f) * 44f, 0f);
        ShardMap.AttachWorldMap(canvasRT, hint ? hint.font : null);   // full map (M / View / Pause > Map), drawn over the rest of the HUD
        built = true;
        PrepareIntro();
        if (showSnapshot) PlayerSnapshot.Get();            // start tracking your movement now, so the photo catches you mid-action
        RefreshShards(); RefreshObjectives(); ShowHint(startHint + (vr ? "\nControls: open the menu (left menu button) > {Controls}." : "\nPress {" + ShardlightKeys.Name("Controls") + "} for controls."), 9f);
    }

    // ---------------------------------------------------------------- per frame
    void Update()
    {
        if (!built) return;
        if (!cam && Camera.main) cam = Camera.main.transform;
        if (safety) Safety();
        if ((golemScan -= Time.deltaTime) <= 0f) { golemScan = 1f; golems = FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None); pickups = FindObjectsByType<ShardPickup>(FindObjectsSortMode.None); }
        Watch();
        hint.gameObject.SetActive(Time.time < hintUntil);
        bool ctx = contextFrame >= Time.frameCount - 1 && !string.IsNullOrEmpty(contextText) && !ShardlightMenus.IsOpen;
        if (context.gameObject.activeSelf != ctx) context.gameObject.SetActive(ctx);
        if (ctx) { var m = Markup(contextText); if (context.text != m) context.text = m; }
        int w = WantedSystem.Level;
        alertRow.SetActive(w > 0);
        if (vr && hintsPanel) { bool any = Time.time < hintUntil || ctx || w > 0; if (hintsPanel.gameObject.activeSelf != any) hintsPanel.gameObject.SetActive(any); }   // VR: the panel only shows while it has something to say
        if (objGroup) objGroup.alpha = Mathf.MoveTowards(objGroup.alpha, Time.unscaledTime < vrPingUntil && !ShardlightMenus.IsOpen ? 1f : 0f, Time.unscaledDeltaTime * 2f);
        for (int i = 0; i < alertPips.Length; i++) alertPips[i].color = i < w ? detected : new Color(1, 1, 1, .15f);
        Discovered();
        Alerts();
        Intro();
        Vitals();
        hurt = Mathf.MoveTowards(hurt, 0f, Time.deltaTime * 1.8f);
        prayGlow = Mathf.MoveTowards(prayGlow, Praying ? 1f : 0f, Time.unscaledDeltaTime * 1.2f);
        hurtImg.color = hurt > .01f ? new Color(.85f, .05f, .05f, .85f * hurt)
                      : new Color(1f, .85f, .45f, prayGlow * (.22f + .06f * Mathf.Sin(Time.unscaledTime * 2f)));   // red when hurt, warm gold while praying
        Ammo();
        if (reticle)
        {
            reticle.gameObject.SetActive(Cursor.lockState == CursorLockMode.Locked && !ShardlightMenus.IsOpen);
            float dt = Time.deltaTime;
            foreach (var kv in aims)   // the held weapon's shape fades and closes in
            {
                float a = Mathf.MoveTowards(kv.Value.color.a, kv.Key == HeldItem ? .9f : 0f, dt * 6f);
                kv.Value.color = new Color(gold.r, gold.g, gold.b, a);
                kv.Value.rectTransform.localScale = Vector3.one * (1.5f - .5f * a / .9f) * (Aiming ? .7f : 1f);   // tighter while aiming
            }
            hitFlash = Mathf.MoveTowards(hitFlash, 0f, dt * 4f);
            var hc = hitKill ? detected : Color.white; hc.a = hitFlash; hitX.color = hc;
            hitX.rectTransform.localScale = Vector3.one * (1f + .3f * hitFlash);
        }
        if (cam) Radar();
    }

    // stealth state from all golems, plus sounds and hints when it changes
    void Watch()
    {
        var l = StealthLevel.Hidden; bool caught = false; searching = WantedSystem.IsActive;
        foreach (var g in golems)
        {
            if (!g || !g.isActiveAndEnabled) continue;
            var s = g.CurrentState;
            var gl = s == GolemGuardAI.State.Chase || s == GolemGuardAI.State.Escort ? StealthLevel.Detected
                   : s == GolemGuardAI.State.Suspicious || g.Suspicion > .15f ? StealthLevel.Suspicious : StealthLevel.Hidden;
            if (gl > l) { l = gl; seenFrom = g.transform.position + Vector3.up * g.eyeHeight; }
            caught |= s == GolemGuardAI.State.Escort;
            searching |= g.IsHunting || s == GolemGuardAI.State.Investigate || s == GolemGuardAI.State.Search;
        }
        if (caught && !wasCaught) { Play(caughtClip, 6); ShowHint("The golem lifts you up and carries you out...", 3.5f); }
        else if (l > level) { Play(l == StealthLevel.Detected ? detectedClip : suspiciousClip, l == StealthLevel.Detected ? 4 : 3); Narrator.Say(l == StealthLevel.Detected ? "You've been spotted!" : "A golem is suspicious."); }
        int w = WantedSystem.Level;
        if (w > lastWanted) ShowHint("The ruins are on {alert}. The golems will search for you.", 4f);
        else if (w == 0 && lastWanted > 0) ShowHint("The ruins have settled. You're safe... for now.", 3.5f);
        wasCaught = caught; level = l; lastWanted = w;
    }

    // SEEKING (yellow, pulsing) while suspected; DISCOVERED (red) when spotted; then SEEKING again, fading
    // red -> white -> grey while they search, and gone once they stop. A photo of you sits underneath.
    // Being noticed: the screen border flashes yellow (one red flash when you're spotted). Each golem that's onto you
    // shows as red waves rippling at the screen edge in its direction; closer = brighter, bigger and faster.
    void Alerts()
    {
        float dt = Time.deltaTime, t = Time.time, comfort = vr ? .6f : 1f;   // softer in VR
        bool sus = level == StealthLevel.Suspicious, det = level == StealthLevel.Detected;
        if ((sus && !wasSusBorder) || (det && !wasDetBorder)) borderFlash = 1f;
        wasSusBorder = sus; wasDetBorder = det;
        borderFlash = Mathf.MoveTowards(borderFlash, 0f, dt * 2.5f);
        var bc = det ? detected : suspicious;
        bc.a = Mathf.Max(sus ? .22f + .2f * Mathf.Abs(Mathf.Sin(t * 6f)) : 0f, borderFlash) * comfort;
        border.color = bc;

        // Soft siren glow (no flashing): each golem that's onto you puts a gentle light at the screen edge in its
        // direction that slowly drifts between red and white. It grows bigger and brighter the closer it is and the
        // longer it's after you. Smooth fades only, so it's safe for photosensitive players.
        while (waves.Count < golems.Length)
        {
            var holder = Rect("Golem Glow", canvasRT, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            for (int k = 0; k < 2; k++) Img(Rect(k == 0 ? "Glow" : "Core", holder, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 128f), glowSprite, Color.clear);
            waves.Add(holder); heat.Add(0f);
        }
        Vector2 half = canvasRT.rect.size * .5f;
        for (int i = 0; i < waves.Count; i++)
        {
            var g = i < golems.Length ? golems[i] : null;
            var s = g && g.isActiveAndEnabled ? g.CurrentState : GolemGuardAI.State.Patrol;
            bool chase = s == GolemGuardAI.State.Chase || s == GolemGuardAI.State.Escort;
            bool aware = g && g.isActiveAndEnabled && (chase || s == GolemGuardAI.State.Suspicious || s == GolemGuardAI.State.Investigate || s == GolemGuardAI.State.Search || g.Suspicion > .15f);
            heat[i] = Mathf.Clamp01(heat[i] + (chase ? dt / 6f : aware ? dt / 12f : -dt / 2f));   // builds up over time
            float near = aware && cam ? Mathf.Clamp01(1f - (Vector3.Distance(g.transform.position, cam.position) - 2f) / (g.viewDistance * 1.5f)) : 0f;
            float strength = Mathf.Sqrt(near) * Mathf.Lerp(.35f, 1f, heat[i]) * (chase ? 1f : .6f) * comfort;
            waves[i].gameObject.SetActive(strength > .01f);
            if (strength <= .01f) continue;
            var local = cam.InverseTransformDirection(g.transform.position - cam.position);
            float ang = Mathf.Atan2(local.x, local.z);                                  // 0 = ahead (top), 90 = right, 180 = behind (bottom)
            waves[i].localRotation = Quaternion.Euler(0f, 0f, -ang * Mathf.Rad2Deg);
            float r = 1f / Mathf.Sqrt(Mathf.Pow(Mathf.Sin(ang) / half.x, 2) + Mathf.Pow(Mathf.Cos(ang) / half.y, 2));   // where that direction meets the screen edge
            float drift = .5f + .5f * Mathf.Sin(t * Mathf.Lerp(1.2f, 2.4f, heat[i] * near) + i);   // slow red <-> white blend, never a flash
            var c = Color.Lerp(new Color(1f, .16f, .14f), new Color(1f, .95f, .92f), drift * .7f);
            float size = Mathf.Lerp(260f, 560f, strength);
            float sway = Mathf.Sin(t * .9f + i * 2f) * size * .18f;                    // drifts gently side to side along the edge
            Light(waves[i].GetChild(0), new Vector2(sway, r), new Vector2(size * 1.6f, size), new Color(c.r, c.g, c.b, Mathf.Lerp(.25f, .8f, strength)));
            Light(waves[i].GetChild(1), new Vector2(sway * 1.4f, r), new Vector2(size * .7f, size * .45f), new Color(1f, Mathf.Lerp(.35f, .9f, drift), Mathf.Lerp(.3f, .85f, drift), strength * .7f));
        }
    }
    static void Light(Transform t, Vector2 pos, Vector2 size, Color c) { var rt = (RectTransform)t; rt.anchoredPosition = pos; rt.sizeDelta = size; t.GetComponent<Image>().color = c; }
    static Sprite SoftGlow()   // round light with a smooth falloff
    {
        var tex = new Texture2D(64, 64) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
        {
            float d = Mathf.Clamp01(new Vector2(x - 31.5f, y - 31.5f).magnitude / 32f);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, d), 1.6f)));
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 64, 64), new Vector2(.5f, .5f));
    }

    void Discovered()
    {
        float dt = Time.deltaTime; bool det = level == StealthLevel.Detected;
        if (det) { if (!engaged || !wasDetected) { pop = 1f; Snap(); } engaged = true; seek = 0f; fade = 1f; }
        else if (engaged)
        {
            if (searching) seek = Mathf.MoveTowards(seek, 1f, dt / dimTime);
            else if ((fade -= dt / fadeOutTime) <= 0f) engaged = false;
        }
        bool sus = !engaged && level == StealthLevel.Suspicious;
        if (sus && !wasSus) Snap();
        wasDetected = det; wasSus = sus;
        pop = Mathf.MoveTowards(pop, 0f, dt * 2.5f);

        float wave = .5f + .5f * Mathf.Sin(Time.time * (vr ? Mathf.Min(blinkRate, 1.2f) : blinkRate) * Mathf.PI * 2f);   // soft pulse, gentler in VR
        Color grey = new Color(.55f, .55f, .55f);
        Color c = det ? Color.Lerp(detected, Color.white, pop * .6f)
                : engaged ? (seek < .5f ? Color.Lerp(detected, Color.white, seek * 2f) : Color.Lerp(Color.white, grey, seek * 2f - 1f))
                : suspicious;
        alpha = det ? 1f : Mathf.MoveTowards(alpha, engaged ? fade : sus ? Mathf.Lerp(.35f, 1f, wave) : 0f, dt * 6f);
        string label = det ? "DISCOVERED" : engaged || sus ? "SEEKING" : disc.text;
        if (disc.text != label) disc.text = label;
        c.a = alpha; disc.color = c;
        disc.rectTransform.localScale = Vector3.one * (1f + .35f * pop * pop);

        bool pic = showSnapshot && photo.texture;
        photoFrame.color = pic ? c : Color.clear;                                    // frame matches the word's colour
        photo.color = pic ? new Color(Mathf.Lerp(1f, .6f, seek), Mathf.Lerp(1f, .6f, seek), Mathf.Lerp(1f, .6f, seek), alpha) : Color.clear;   // greys out with it
    }

    void Ammo()
    {
        float dt = Time.deltaTime;
        ammoGroup.alpha = Mathf.MoveTowards(ammoGroup.alpha, AmmoKind != null ? 1f : 0f, dt * 6f);
        if (AmmoKind == null) return;
        if (AmmoCount != lastAmmo) { if (lastAmmo >= 0) ammoPop = 1f; lastAmmo = AmmoCount; }
        ammoPop = Mathf.MoveTowards(ammoPop, 0f, dt * 5f);
        ammoIcon.sprite = AmmoKind == "bomb" ? bombIcon : arrowIcon;
        ammoText.text = AmmoCount + "<size=55%><alpha=#99> / " + AmmoMax;
        ammoText.color = AmmoCount == 0 ? detected : textColor;   // red when empty
        ammoText.rectTransform.localScale = Vector3.one * (1f + .15f * ammoPop);
        ammoBar.gameObject.SetActive(AmmoRefill >= 0f);
        ammoBar.rectTransform.sizeDelta = new Vector2(106f * Mathf.Clamp01(AmmoRefill), 4f);
    }

    void Vitals()
    {
        float dt = Time.deltaTime, low = .5f + .5f * Mathf.Sin(Time.time * 7f);
        if (introAt >= 0f || introWaiting)   // intro: each bar fills from empty to its level in turn, with one soft glint as it lands
        {
            float t = introWaiting ? -1f : Time.unscaledTime - introAt;
            hpShown = Health * Fill(t, 0); stShown = Stamina * Fill(t, 1); spShown = Spirit * Fill(t, 2);
            SetBar(hpFill, hpShown, Color.Lerp(healthColor, Color.white, Glint(t, 0)));
            SetBar(stFill, stShown, Color.Lerp(staminaColor, Color.white, Glint(t, 1)));
            SetBar(spFill, spShown, Color.Lerp(spiritColor, Color.white, Glint(t, 2)));
            return;
        }
        hpShown = Mathf.MoveTowards(hpShown, Health, dt * 1.5f); stShown = Mathf.MoveTowards(stShown, Stamina, dt * 3f);
        SetBar(hpFill, hpShown, Health < .25f ? Color.Lerp(healthColor, Color.white, low * .5f) : healthColor);   // pulses when low
        SetBar(stFill, stShown, Exhausted ? Color.Lerp(staminaColor, Color.grey, .6f) : staminaColor);
        spShown = Mathf.MoveTowards(spShown, Spirit, dt * 1.5f);
        SetBar(spFill, spShown, Praying ? Color.Lerp(spiritColor, Color.white, low * .4f) : spiritColor);   // shimmers while you pray
    }

    // ---------------------------------------------------------------- HUD intro
    void PrepareIntro()
    {
        intro.Clear();
        AddIntro("Visor Frame", Vector2.zero, 0f);
        AddIntro("Vitals", new Vector2(-70f, 0f), .15f);
        AddIntro("Hints", new Vector2(-70f, 0f), .3f);
        AddIntro("Radar", new Vector2(vr ? 50f : -50f, -40f), .45f);   // slides in from its own corner
        AddIntro("Objectives", new Vector2(0f, -50f), .6f);
        BeginIntro();
    }
    void AddIntro(string name, Vector2 from, float delay)
    {
        var rt = canvasRT.Find(name) as RectTransform; if (!rt) return;
        var g = rt.GetComponent<CanvasGroup>(); if (!g) g = rt.gameObject.AddComponent<CanvasGroup>();
        intro.Add(new IntroPanel { rt = rt, g = g, home = rt.anchoredPosition, from = from, delay = delay });
    }
    void BeginIntro()
    {
        foreach (var p in intro) { p.g.alpha = 0f; p.rt.anchoredPosition = p.home + p.from; }
        introWaiting = true; introAt = -1f;   // starts once the safety screen is closed
    }
    void Intro()
    {
        if (introWaiting)
        {
            if (safety) return;
            introWaiting = false; introAt = Time.unscaledTime + .25f;
        }
        if (introAt < 0f) return;
        float t = Time.unscaledTime - introAt;
        foreach (var p in intro)
        {
            if (!p.rt) continue;
            float e = Mathf.Clamp01((t - p.delay) / .5f); e = 1f - (1f - e) * (1f - e) * (1f - e);   // ease out
            p.g.alpha = e;
            p.rt.anchoredPosition = Vector2.LerpUnclamped(p.home + p.from, p.home, e);
        }
        FaithIntro(t);
        if (t > IntroLength + .6f) { foreach (var p in intro) if (p.rt) { p.g.alpha = 1f; p.rt.anchoredPosition = p.home; } FaithIntro(99f); introAt = -1f; }
    }
    void FaithIntro(float t)   // spins in with the panel, waits with a straight face, then a happy shake into the smile once its bar is full
    {
        if (!faithIcon) return;
        var r = faithIcon.rectTransform;
        float spin = Mathf.Clamp01((t - .15f) / .75f), e = 1f - Mathf.Pow(1f - spin, 3f);
        float pop = spin < 1f ? e * (1f + .25f * Mathf.Sin(spin * Mathf.PI)) : 1f;            // a little overshoot as it lands
        float ts = IntroBars + 2f * BarGap + BarFill;                                         // the moment the faith bar is full
        float shake = Mathf.Clamp01((t - ts) / .55f), wob = shake > 0f && shake < 1f ? Mathf.Sin(shake * Mathf.PI * 6f) * 12f * (1f - shake) : 0f;
        float smile = Mathf.Clamp01((t - ts - .2f) / .35f);
        r.localEulerAngles = new Vector3(0f, 0f, (1f - e) * 540f + wob);
        r.localScale = Vector3.one * pop * (1f + .12f * Mathf.Sin(smile * Mathf.PI));         // a small happy bounce as it smiles
        faithIcon.sprite = faithFrames[Mathf.RoundToInt(smile * (faithFrames.Length - 1))];
    }
    static float Fill(float t, int bar) { float x = Mathf.Clamp01((t - IntroBars - bar * BarGap) / BarFill); return x * x * (3f - 2f * x); }
    static float Glint(float t, int bar) { float x = (t - IntroBars - bar * BarGap - BarFill) / .45f; return x < 0f || x > 1f ? 0f : .35f * Mathf.Sin(x * Mathf.PI); }   // gentle, once
    static void SetBar(Image f, float v, Color c) { f.enabled = v > .02f; f.rectTransform.sizeDelta = new Vector2(BarW * v, 12f); f.color = c; }

    Image Bar(RectTransform p, Sprite icon, Color c, int row)
    {
        float cy = -(23f + row * 32f);
        Img(Rect("Icon", p, new Vector2(0, 1), new Vector2(14f, cy + 12f), Vector2.one * 24f), icon, c);
        var back = Img(Rect("Bar", p, new Vector2(0, 1), new Vector2(50f, cy + 6f), new Vector2(BarW, 12f)), rounded, new Color(1, 1, 1, .12f));
        var fill = Img(Rect("Fill", back.transform, new Vector2(0, 1), Vector2.zero, new Vector2(BarW, 12f)), rounded, c);
        back.type = fill.type = Image.Type.Sliced; back.pixelsPerUnitMultiplier = fill.pixelsPerUnitMultiplier = 3.4f;
        return fill;
    }
    // ---------------------------------------------------------------- safety check
    // Centre panel before play: clear your space. Continue with the battle cry: one fist raised above your head,
    // the other fist clenched down at your side (held briefly). Fallback: both fists closed for 3 s. Desktop: Enter.
    void BuildSafety()
    {
        var p = Rect("Safety Check", canvasRT, new Vector2(.5f, .5f), Vector2.zero, new Vector2(980f, 690f));
        safety = p.gameObject;
        var bg = Img(p, rounded, new Color(panel.r, panel.g, panel.b, .96f)); bg.type = Image.Type.Sliced;
        Img(Rect("Line", p, new Vector2(.5f, 1f), new Vector2(0f, -6f), new Vector2(900f, 3f)), null, gold);
        var title = Text(p, "BEFORE YOU BEGIN", 40, gold, FontStyles.Bold); title.alignment = TextAlignmentOptions.Top; title.characterSpacing = 10; Fill(title.rectTransform, 30, 56);
        var body = Text(p, Markup("Shard is played on your feet. You'll {swing}, {reach}, {throw} and {climb} with your arms, so check your surroundings first.\n\n" +
            "-  Clear at least {2 m x 2 m} (6.5 x 6.5 ft): an arm's length plus a step in every direction.\n" +
            "-  Move furniture, pets and people out of the way.\n" +
            "-  Keep your {boundary} on and stop if you get close to it."), 21, textColor);
        body.alignment = TextAlignmentOptions.TopLeft;
        var br = body.rectTransform; br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = new Vector2(60f, 350f); br.offsetMax = new Vector2(-60f, -100f);
        var how = Text(p, Markup(vr ? "Ready? Give the battle cry: raise one {fist} high above your head and clench the other {fist} down at your side.\n<size=75%><alpha=#BB>Controllers: squeeze both {grips} while you do it, or hold {A} to continue.</size>"
                                    : (UnityEngine.InputSystem.Gamepad.current != null ? "Ready? Press " + (ShardlightKeys.PlayStation ? "{Cross}" : "{A}") + " to begin.  <size=75%><alpha=#BB>(Keyboard: {Enter})</size>"
                                                                                       : "Ready? Press {Enter} to begin.")), 22, textColor, FontStyles.Bold);
        how.alignment = TextAlignmentOptions.Center;
        var hr = how.rectTransform; hr.anchorMin = Vector2.zero; hr.anchorMax = new Vector2(1f, 0f); hr.offsetMin = new Vector2(60f, 256f); hr.offsetMax = new Vector2(-60f, 346f);
        // bottom middle: the warrior, with a glow behind him that answers your raised arm
        safetyGlow = Img(Rect("Glow", p, new Vector2(.5f, 0f), new Vector2(0f, 0f), Vector2.one * 300f), Sdf(128, q => q.magnitude / 44f - .5f, 0), Color.clear);
        var icon = Soldier();
        if (icon) { safetyIcon = Img(Rect("Battle Cry", p, new Vector2(.5f, 0f), new Vector2(0f, 26f), Vector2.one * 230f), icon, new Color(.8f, .8f, .8f)); safetyIcon.preserveAspect = true; }
        foreach (var g in new Graphic[] { safetyGlow, safetyIcon }) if (g) { g.rectTransform.pivot = new Vector2(.5f, .5f); g.rectTransform.anchoredPosition = new Vector2(0f, 141f); }   // scale from the centre
        Time.timeScale = 0f;
        Narrator.Say("Before you begin. " + body.text + " " + how.text);   // read the safety check aloud
    }

    // Raising either arm makes the warrior glow; holding the full pose fills it up, then he flashes and play resumes.
    void Safety()
    {
        if (!ShardlightMenus.IsOpen) Time.timeScale = 0f;   // world waits
        float dt = Time.unscaledDeltaTime, progress, raised = 0f;
        if (shine >= 0f)   // the finishing flash
        {
            shine += dt / .7f;
            float f = 1f - shine;
            safetyGlow.color = new Color(1f, .93f, .7f, Mathf.Clamp01(f * 1.2f));
            safetyGlow.rectTransform.localScale = Vector3.one * (1f + .8f * shine);
            if (safetyIcon) { safetyIcon.color = Color.Lerp(Color.white, new Color(1f, .95f, .8f), f); safetyIcon.rectTransform.localScale = Vector3.one * (1f + .12f * Mathf.Sin(Mathf.Clamp01(shine) * Mathf.PI)); }
            if (shine < 1f) return;
            Destroy(safety); safety = null; skipIn?.Dispose(); skipIn = null;
            if (!ShardlightMenus.IsOpen) Time.timeScale = 1f;
            ShowHint(startHint + (vr ? "\nControls: open the menu (left menu button) > {Controls}." : "\nPress {" + ShardlightKeys.Name("Controls") + "} for controls."), 9f);
            return;
        }
        if (!vr)   // desktop: Enter makes the warrior glow up, then shine
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            if ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame))) entered = true;   // Enter, or Cross / Options
            progress = entered ? (enterTime += dt) / .6f : 0f;
        }
        else
        {
            bool fl = false, fr = false; Vector3 l = default, r = default;
            bool hl = PlayerHand(true, out l, out fl), hrd = PlayerHand(false, out r, out fr);
            float head = cam ? cam.position.y : 0f;
            bool lUp = hl && fl && l.y > head + .05f, lDown = hl && fl && l.y < head - .45f;
            bool rUp = hrd && fr && r.y > head + .05f, rDown = hrd && fr && r.y < head - .45f;
            if ((hl && l.y > head) || (hrd && r.y > head)) raised = .45f;   // either arm up: he starts to glow
            poseTime = (lUp && rDown) || (rUp && lDown) ? poseTime + dt : Mathf.Max(0f, poseTime - dt * 2f);
            fistsTime = fl && fr ? fistsTime + dt : 0f;
            // always-available way through (hands not tracked, or an older player script): hold A for 1.5 s
            if (skipIn == null) { skipIn = new UnityEngine.InputSystem.InputAction("Safety OK", UnityEngine.InputSystem.InputActionType.Button, "<XRController>{RightHand}/primaryButton"); skipIn.Enable(); }
            skipTime = skipIn.IsPressed() ? skipTime + dt : 0f;
            progress = Mathf.Max(Mathf.Max(poseTime / Mathf.Max(.1f, poseHold), fistsTime / 3f), skipTime / 1.5f);
        }
        float target = progress > 0f ? .45f + .55f * Mathf.Clamp01(progress) : raised;
        glow = Mathf.MoveTowards(glow, target, dt * 3f);
        float pulse = 1f + .05f * Mathf.Sin(Time.unscaledTime * 6f) * glow;
        safetyGlow.color = new Color(gold.r, gold.g, gold.b, glow * .9f);
        safetyGlow.rectTransform.localScale = Vector3.one * (.8f + .35f * glow) * pulse;
        if (safetyIcon) safetyIcon.color = Color.Lerp(new Color(.8f, .8f, .8f), Color.white, glow);
        if (progress < 1f) return;
        shine = 0f; Play(null, 2);   // shine, then back to the game
    }

    // Reads a hand from the player script by name, so the HUD still compiles if that script is an older copy.
    bool PlayerHand(bool left, out Vector3 pos, out bool fist)
    {
        pos = default; fist = false;
        if (!player)
            foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (b.GetType().Name == "DesktopForestPlayer") { player = b; handFn = b.GetType().GetMethod("Hand"); break; }
        if (!player || handFn == null) return false;
        var args = new object[] { left, null, null };
        bool ok = (bool)handFn.Invoke(player, args);
        pos = (Vector3)args[1]; fist = (bool)args[2];
        return ok;
    }

    // Battle-cry warrior icon: Assets/Resources/BattleCry.png (any import settings). Missing = no icon.
    Sprite Soldier()
    {
        var t = safetyImage ? safetyImage : Resources.Load<Texture2D>("BattleCry");
        if (!t) foreach (var r in Resources.LoadAll<Texture2D>("")) if (r.name.ToLower().Contains("battle")) { t = r; break; }   // e.g. "BattleCry (1)" from a download
        if (!t) { Debug.LogWarning("[HUD] Safety image not found. Drag BattleCry.png into 'Safety Image' on the HUD, or put it in a folder named Resources.", this); return null; }
        return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f));
    }

    static float FaithIcon(Vector2 p, float smile)   // round face, open eyes, closed mouth (no teeth) from straight (0) to smiling (1), halo above
    {
        Vector2 c = new Vector2(0f, -7f);
        float face = (p - c).magnitude - 18.5f;
        float ey = -2.5f + smile * 3.2f, ex = 6.5f - smile * .6f;                             // as it smiles the eyes lift and glance up toward the halo
        float eyes = Mathf.Min(Ellipse(p - new Vector2(-ex, ey), 2.6f, 2.9f + smile * .5f), Ellipse(p - new Vector2(ex, ey), 2.6f, 2.9f + smile * .5f));
        float mouth = 99f; const float w = 7.4f, depth = 5.2f, top = -11.2f; Vector2 prev = Vector2.zero;   // mouth: a curve that dips by 'smile'
        for (int i = 0; i <= 12; i++)
        {
            float x = -w + 2f * w * i / 12f, u = x / w;
            var pt = new Vector2(x, top - smile * depth * (1f - u * u) + (1f - smile) * -1.5f);
            if (i > 0) mouth = Mathf.Min(mouth, Seg(p, prev, pt));
            prev = pt;
        }
        mouth -= 1.9f;
        float head = Mathf.Max(face, -Mathf.Min(eyes, mouth));                                // eyes and mouth cut out of the face
        Vector2 h = new Vector2(p.x, p.y - 23.5f); float rx = 14.5f, ry = 4.2f;              // halo: an ellipse ring
        var q = new Vector2(h.x, h.y * rx / ry); float lq = Mathf.Max(q.magnitude, .001f);
        float grad = new Vector2(q.x / lq, q.y / lq * rx / ry).magnitude;
        float halo = Mathf.Abs((lq - rx) / grad) - 2f;
        return Mathf.Min(head, halo);
    }
    static float Ellipse(Vector2 p, float rx, float ry) { var q = new Vector2(p.x / rx, p.y / ry); return (q.magnitude - 1f) * Mathf.Min(rx, ry); }
    static float Seg(Vector2 p, Vector2 a, Vector2 b) { Vector2 e = b - a, w = p - a; return (w - e * Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude)).magnitude; }
    // signed distance to a polygon (for the lightning bolt icon)
    static float Poly(Vector2 p, Vector2[] v)
    {
        float d = float.MaxValue; bool inside = false;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
        {
            Vector2 e = v[i] - v[j], w = p - v[j];
            d = Mathf.Min(d, (w - e * Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude)).magnitude);
            if ((v[i].y > p.y) != (v[j].y > p.y) && p.x < e.x * (p.y - v[j].y) / e.y + v[j].x) inside = !inside;
        }
        return inside ? -d : d;
    }

    void Snap()
    {
        if (!showSnapshot || !cam) return;
        if (vr) SetLayer(canvasRT, 5);                     // keep the floating VR HUD out of the photo
        photo.texture = PlayerSnapshot.Get().Take(seenFrom == Vector3.zero ? cam.position + cam.forward * 3f : seenFrom);
    }

    static void SetLayer(Transform t, int layer) { t.gameObject.layer = layer; foreach (Transform c in t) SetLayer(c, layer); }

    void Radar()
    {
        bool alarmed = level == StealthLevel.Detected || engaged || WantedSystem.SearchActive;
        range = Mathf.Lerp(range, alarmed ? radarRangeDiscovered : radarRange, 1f - Mathf.Exp(-2.5f * Time.deltaTime));   // map zooms out, markers keep size
        rim.color = Color.Lerp(gold, detected, Mathf.InverseLerp(radarRange, radarRangeDiscovered, range));
        float r = radarSize * .5f, ppm = (r - 4f) / range, edge = r - 10f, y = cam.eulerAngles.y;
        world.localRotation = Quaternion.Euler(0, 0, y);   // forward is always up
        ShardMap.UpdateMinimap(cam.position, ppm); ShardMap.Tick(cam);
        northRT.anchoredPosition = new Vector2(-Mathf.Sin(y * Mathf.Deg2Rad), Mathf.Cos(y * Mathf.Deg2Rad)) * (r - 14f);

        while (blips.Count < golems.Length) blips.Add(new Blip
        {
            zone = Img(Rect("Zone", world, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero), circle, Color.clear),
            cone = Cone(world, 50f, 50f),
            dot = Img(Rect("Golem", world, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 12), circle, Color.white),
        });
        bool sweep = WantedSystem.SearchActive;
        searchArea.gameObject.SetActive(sweep);
        if (sweep)
        {
            float f = .5f + .5f * Mathf.Sin(Time.time * 2.5f);
            searchArea.rectTransform.anchoredPosition = Map(WantedSystem.SearchCenter, ppm);
            searchArea.rectTransform.sizeDelta = Vector2.one * WantedSystem.SearchRadius * ppm * 2f;
            searchArea.color = new Color(detected.r, detected.g, detected.b, .2f + .15f * f);
        }
        used.Clear();
        for (int i = 0; i < blips.Count; i++)
        {
            var b = blips[i]; var g = i < golems.Length ? golems[i] : null;
            bool on = g && g.isActiveAndEnabled;
            b.zone.gameObject.SetActive(on); b.cone.gameObject.SetActive(on); b.dot.gameObject.SetActive(on);
            if (!on) continue;
            var s = g.CurrentState;
            bool chase = s == GolemGuardAI.State.Chase || s == GolemGuardAI.State.Escort;
            bool hunt = g.IsHunting || s == GolemGuardAI.State.Investigate || s == GolemGuardAI.State.Search;
            Color col = chase ? detected : hunt || s == GolemGuardAI.State.Suspicious ? suspicious : calm;

            // red around you in a chase; yellow where a golem is just checking out a noise or glimpse
            // (after a chase, the shared red search area above takes over)
            Vector3 zc = chase ? cam.position : g.LastKnownPosition;
            bool zone = (chase || (hunt && !sweep)) && !used.Exists(u => (u - zc).sqrMagnitude < 9f);
            b.zone.gameObject.SetActive(zone);
            if (zone)
            {
                used.Add(zc);
                float f = .5f + .5f * Mathf.Sin(Time.time * (chase ? 6f : 2.5f));
                b.zone.rectTransform.anchoredPosition = Map(zc, ppm);
                b.zone.rectTransform.sizeDelta = Vector2.one * (chase ? pursuitRadius : searchRadius) * ppm * 2f;
                b.zone.color = new Color(col.r, col.g, col.b, .18f + .14f * f);
            }

            Vector2 p = Map(g.transform.position, ppm); bool far = p.magnitude > edge;
            if (far) p = p.normalized * edge;
            b.cone.gameObject.SetActive(!far);
            b.cone.rectTransform.anchoredPosition = b.dot.rectTransform.anchoredPosition = p;
            b.cone.Set(g.viewAngle, g.viewDistance * ShardlightSky.Visibility * ppm);   // cones shrink at night and in fog
            b.cone.rectTransform.localRotation = Quaternion.Euler(0, 0, -g.transform.eulerAngles.y);
            b.cone.color = new Color(col.r, col.g, col.b, chase ? .4f : .25f);
            b.dot.color = far ? col * .7f : col;
            b.dot.rectTransform.localScale = Vector3.one * (chase ? 1f + .3f * Mathf.Sin(Time.time * 10f) : 1f);
        }

        while (shardMarks.Count < pickups.Length) { var d = Img(Rect("Shard", world, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 9), null, gold); d.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); shardMarks.Add(d); }
        for (int i = 0; i < shardMarks.Count; i++)
        {
            var sp = i < pickups.Length ? pickups[i] : null; bool on = sp && sp.isActiveAndEnabled;
            shardMarks[i].gameObject.SetActive(on); if (!on) continue;
            Vector2 p = Map(sp.transform.position, ppm); if (p.magnitude > edge) p = p.normalized * edge;
            shardMarks[i].rectTransform.anchoredPosition = p;
            shardMarks[i].color = ShardColor(Array.IndexOf(shardNames, sp.shardName));
        }
    }

    // VR: the HUD is a visor that stays with your head (turns and tilts with you, never rolls), with a slight
    // smooth lag so it feels attached to you rather than glued to the lens.
    void LateUpdate()
    {
        if (visor && visorTf)
        {
            bool show = !ShardlightMenus.IsOpen;                                 // menus get the whole view: the HUD steps aside
            if (visorTf.gameObject.activeSelf != show) visorTf.gameObject.SetActive(show);
            if (show) UpdateVisor();
            return;
        }
        if (!built || !vr || !cam) return;
        hudRot = VrHudRotation();
        canvasRT.SetPositionAndRotation(cam.position + hudRot * Vector3.forward * vrHudDistance, hudRot);
    }

    // VR: the HUD stays level at the horizon and does NOT turn or tilt with your head, so you can move your eyes and
    // head to read any corner of it. It moves with you as you walk, and only swings round (smoothly) once you've
    // turned your body more than vrTurnBeforeFollow degrees away from it.
    float hudYaw; bool hudTurning; bool hudPlaced;
    [Tooltip("VR: how far (degrees) you can turn away from the HUD before it swings round to face you again.")] public float vrTurnBeforeFollow = 40f;
    Quaternion VrHudRotation()
    {
        var f = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
        float yaw = f.sqrMagnitude > .01f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : hudYaw;
        if (!hudPlaced) { hudYaw = yaw; hudPlaced = true; }
        float off = Mathf.Abs(Mathf.DeltaAngle(hudYaw, yaw));
        if (off > vrTurnBeforeFollow) hudTurning = true;
        if (hudTurning)
        {
            hudYaw = Mathf.LerpAngle(hudYaw, yaw, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
            if (off < 2f) hudTurning = false;
        }
        return Quaternion.Euler(0f, hudYaw, 0f);
    }

    // VR: only the map and your stats stay up. Objectives pop up for a few seconds when they change, then go.
    RectTransform hintsPanel; CanvasGroup objGroup; float vrPingUntil;
    /// VR: shows the current objective for a few seconds.
    public static void PingVR(float seconds = 4f) { var h = Instance; if (h) h.vrPingUntil = Mathf.Max(h.vrPingUntil, Time.unscaledTime + seconds); }

    // ---------------------------------------------------------------- visor (helmet-style HUD)
    // The HUD is drawn flat, out of sight, by a private camera into a texture. That texture is shown on a curved
    // lens (a slice of a sphere centred on your eyes), so the corner panels bend around you and tilt toward
    // your eyes like a helmet display instead of floating as a flat window. Edges fade softly.
    void SetupVisor(GameObject go, Canvas canvas)
    {
        var camC = cam ? cam.GetComponent<Camera>() : null;
        VisorAngles(camC, out visorH, out visorV);
        canvas.renderMode = RenderMode.WorldSpace;
        go.transform.SetParent(null, false);                                  // lives on its own, far below the world
        float ch = vr ? 20f * visorV : 1080f;                                 // VR: 20 canvas units per degree, so text size in the eye doesn't depend on the visor's size
        canvasRT.sizeDelta = new Vector2(ch * visorH / visorV, ch);           // same shape as the lens, so nothing stretches in the middle
        canvasRT.localScale = Vector3.one * .001f;
        canvasRT.SetPositionAndRotation(new Vector3(0f, -10000f, 0f), Quaternion.identity);

        int w = vr ? 2048 : Mathf.Clamp(Screen.width, 1280, 2560), h = Mathf.Max(256, Mathf.RoundToInt(w * visorV / visorH));
        visorRT = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "HUD Visor", useMipMap = false, antiAliasing = 1 };   // 24 = with stencil, so the radar's circular Mask clips its map
        visorRT.Create();
        visorCam = new GameObject("HUD Visor Camera").AddComponent<Camera>();
        visorCam.transform.SetPositionAndRotation(canvasRT.position - Vector3.forward, Quaternion.identity);
        visorCam.orthographic = true; visorCam.orthographicSize = ch * .0005f; visorCam.nearClipPlane = .1f; visorCam.farClipPlane = 5f;
        visorCam.clearFlags = CameraClearFlags.SolidColor; visorCam.backgroundColor = Color.clear;
        visorCam.cullingMask = 1 << visorLayer; visorCam.targetTexture = visorRT; visorCam.depth = -100f;
        visorCam.stereoTargetEye = StereoTargetEyeMask.None; visorCam.allowHDR = false; visorCam.allowMSAA = false; visorCam.useOcclusionCulling = false;
        canvas.worldCamera = visorCam;

        visorTf = new GameObject("HUD Visor").transform;
        visorMesh = visorTf.gameObject.AddComponent<MeshFilter>();
        var mr = visorTf.gameObject.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        var sh = Shader.Find("Shardlight/Visor");
        if (sh) visorMat = new Material(sh);
        else { visorMat = new Material(Shader.Find("UI/Default")); visorMat.SetFloat("unity_GUIZTestMode", 8f); Debug.LogWarning("HUD visor: put ShardlightVisor.shader in Assets/Resources for the best look."); }
        visorMat.mainTexture = visorRT; visorMat.renderQueue = 4000;
        mr.sharedMaterial = visorMat;
        visorMesh.sharedMesh = VisorLens(camC);
        visorFov = camC ? camC.fieldOfView : 0f; visorAspect = camC ? camC.aspect : 0f;
        HideVisorLayerFromCameras();
    }

    void VisorAngles(Camera c, out float h, out float v)
    {
        if (vr || !c) { h = Mathf.Min(visorWidthVR, VisorVR); v = h * .72f; return; }   // 50 x 36 degrees: the comfortable middle of the view   // taller than 16:9 (about 45 degrees), so panels have room above and below; (scenes saved with the old 86 get capped too)
        float vf = c.fieldOfView, hf = 2f * Mathf.Atan(Mathf.Tan(vf * .5f * Mathf.Deg2Rad) * c.aspect) * Mathf.Rad2Deg;
        h = hf * visorFillDesktop; v = vf * visorFillDesktop;
    }

    // A gently curved lens around the eye. curve blends a flat sheet (0) with a slice of a sphere (1).
    // fitX/fitY (desktop): the whole lens is squeezed to fit inside the screen, so no corner ever falls off the edge.
    static Mesh LensMesh(float h, float v, float radius, float curve, float fitX = 0f, float fitY = 0f)
    {
        const int nx = 48, ny = 24;
        var dirs = new Vector3[(nx + 1) * (ny + 1)]; var uv = new Vector2[dirs.Length]; var cols = new Color[dirs.Length];
        float th = Mathf.Tan(h * .5f * Mathf.Deg2Rad), tv = Mathf.Tan(v * .5f * Mathf.Deg2Rad), maxX = 0f, maxY = 0f;
        for (int j = 0, i = 0; j <= ny; j++)
            for (int x = 0; x <= nx; x++, i++)
            {
                float u = (float)x / nx, w = (float)j / ny;
                var flat = new Vector3(th * (2f * u - 1f), tv * (2f * w - 1f), 1f).normalized;
                var round = Quaternion.Euler(-(w - .5f) * v, (u - .5f) * h, 0f) * Vector3.forward;
                var d = Vector3.Slerp(flat, round, curve);
                dirs[i] = d; uv[i] = new Vector2(u, w); cols[i] = Color.white;
                maxX = Mathf.Max(maxX, Mathf.Abs(d.x / d.z)); maxY = Mathf.Max(maxY, Mathf.Abs(d.y / d.z));
            }
        float kx = fitX > 0f ? fitX / maxX : 1f, ky = fitY > 0f ? fitY / maxY : 1f;
        var verts = new Vector3[dirs.Length];
        for (int i = 0; i < dirs.Length; i++)
        {
            var d = dirs[i];
            verts[i] = new Vector3(d.x / d.z * kx, d.y / d.z * ky, 1f).normalized * radius;
        }
        var tris = new int[nx * ny * 6];
        for (int j = 0, t = 0; j < ny; j++)
            for (int x = 0; x < nx; x++)
            {
                int a = j * (nx + 1) + x, b = a + nx + 1;
                tris[t++] = a; tris[t++] = b; tris[t++] = a + 1; tris[t++] = a + 1; tris[t++] = b; tris[t++] = b + 1;
            }
        var m = new Mesh { name = "Visor Lens", vertices = verts, uv = uv, colors = cols, triangles = tris };
        m.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 4f);   // never culled
        return m;
    }

    Mesh VisorLens(Camera c)
    {
        if (vr || !c) return LensMesh(visorH, visorV, visorRadiusVR, visorCurve);
        float fx = Mathf.Tan(c.fieldOfView * .5f * Mathf.Deg2Rad) * c.aspect * visorFillDesktop, fy = Mathf.Tan(c.fieldOfView * .5f * Mathf.Deg2Rad) * visorFillDesktop;
        return LensMesh(visorH, visorV, Mathf.Max(.5f, c.nearClipPlane * 3f), visorCurve, fx, fy);
    }

    void HideVisorLayerFromCameras()   // only the private camera should see the flat HUD
    {
        foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if (c != visorCam) c.cullingMask &= ~(1 << visorLayer);
    }

    void UpdateVisor()
    {
        if (!cam) { cam = Camera.main ? Camera.main.transform : null; if (!cam) return; }
        if ((visorTick -= Time.unscaledDeltaTime) <= 0f)   // a few times a second: new HUD bits onto the private layer, other cameras kept off it
        {
            visorTick = .25f;
            foreach (var t in canvasRT.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = visorLayer;
            HideVisorLayerFromCameras();
            var c = cam.GetComponent<Camera>();
            if (!vr && c && (Mathf.Abs(c.fieldOfView - visorFov) > .5f || Mathf.Abs(c.aspect - visorAspect) > .01f))   // window resized or zoomed
            {
                visorFov = c.fieldOfView; visorAspect = c.aspect;
                VisorAngles(c, out visorH, out visorV);
                canvasRT.sizeDelta = new Vector2(1080f * visorH / visorV, 1080f); visorCam.aspect = visorH / visorV;
                visorMesh.sharedMesh = VisorLens(c);
            }
        }
        if (vr) visorTf.SetPositionAndRotation(cam.position, VrHudRotation());
        else visorTf.SetPositionAndRotation(cam.position, cam.rotation);

        // the frame breathes softly and warms toward red when you're spotted (smooth, never flashing)
        float t2 = Time.unscaledTime, danger = level == StealthLevel.Detected ? 1f : level == StealthLevel.Suspicious ? .45f : 0f;
        var fc = Color.Lerp(gold, dangerColor, danger);
        foreach (var part in frameParts) { var a = part.color.a; part.color = new Color(fc.r, fc.g, fc.b, a); }
        if (crest) crest.color = new Color(fc.r, fc.g, fc.b, .55f + .15f * Mathf.Sin(t2 * 1.3f));
        if (crestGlow) crestGlow.color = new Color(fc.r, fc.g, fc.b, .16f + .08f * Mathf.Sin(t2 * 1.3f));
    }

    RectTransform frameHolder;
    Image Part(Vector2 corner, Vector2 pos, Vector2 size, float alpha, Sprite sp = null)
    {
        var r = Rect("Line", frameHolder, corner, pos, size); r.pivot = new Vector2(.5f, .5f);
        var im = Img(r, sp, new Color(gold.r, gold.g, gold.b, alpha)); frameParts.Add(im); return im;
    }

    // Shardlight's visor frame: thin gold filigree with a shard crest, corner brackets and rune ticks along the sides
    void BuildVisorFrame()
    {
        var holder = Rect("Visor Frame", canvasRT, Vector2.zero, Vector2.zero, Vector2.zero); holder.anchorMax = Vector2.one;
        frameHolder = holder;
        var diamond = Sdf(64, p => (Mathf.Abs(p.x) + Mathf.Abs(p.y)) * .7071f - 20f, 0);
        var diamondLine = Sdf(64, p => Mathf.Abs((Mathf.Abs(p.x) + Mathf.Abs(p.y)) * .7071f - 18f) - 1.6f, 0);

        // top: a long hairline that thickens toward a central shard crest
        Part(new Vector2(.5f, 1f), new Vector2(-250f, -16f), new Vector2(380f, 1.5f), .35f);
        Part(new Vector2(.5f, 1f), new Vector2(250f, -16f), new Vector2(380f, 1.5f), .35f);
        Part(new Vector2(.5f, 1f), new Vector2(-82f, -16f), new Vector2(60f, 3f), .6f);
        Part(new Vector2(.5f, 1f), new Vector2(82f, -16f), new Vector2(60f, 3f), .6f);
        Part(new Vector2(.5f, 1f), new Vector2(-446f, -16f), Vector2.one * 9f, .55f, diamond);
        Part(new Vector2(.5f, 1f), new Vector2(446f, -16f), Vector2.one * 9f, .55f, diamond);
        var cg = Rect("Crest Glow", holder, new Vector2(.5f, 1f), new Vector2(0f, -16f), new Vector2(180f, 90f)); cg.pivot = new Vector2(.5f, .5f);
        crestGlow = Img(cg, glowSprite, Color.clear);
        crest = Part(new Vector2(.5f, 1f), new Vector2(0f, -16f), new Vector2(30f, 38f), .6f, diamondLine);
        frameParts.Remove(crest);
        Part(new Vector2(.5f, 1f), new Vector2(0f, -16f), Vector2.one * 10f, .85f, diamond);

        // corner brackets, set in a little from the edge
        const float arm = 84f, inset = 14f;
        foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
        {
            var dir = new Vector2(c.x == 0 ? 1 : -1, c.y == 0 ? 1 : -1);
            Part(c, new Vector2(dir.x * (inset + arm * .5f), dir.y * inset), new Vector2(arm, 2f), .45f);
            Part(c, new Vector2(dir.x * inset, dir.y * (inset + arm * .5f)), new Vector2(2f, arm), .45f);
            Part(c, new Vector2(dir.x * (inset + 7f), dir.y * (inset + 7f)), Vector2.one * 7f, .55f, diamond);
        }

        // rune ticks down the left and right edges, like a gauge etched into the lens
        for (int i = -4; i <= 4; i++)
        {
            float len = i == 0 ? 26f : (i % 2 == 0 ? 16f : 9f), a = i == 0 ? .5f : .28f;
            Part(new Vector2(0f, .5f), new Vector2(inset + len * .5f, i * 22f), new Vector2(len, 1.5f), a);
            Part(new Vector2(1f, .5f), new Vector2(-inset - len * .5f, i * 22f), new Vector2(len, 1.5f), a);
        }
    }

    // ---------------------------------------------------------------- helpers
    Objective Find(string id) => objectives.Find(o => o.id == id);
    IEnumerator RemoveLater(Objective o) { yield return new WaitForSeconds(2f); objectives.Remove(o); RefreshObjectives(); }

    void RefreshObjectives()
    {
        if (!built) return;
        var main = objectives.Find(o => !o.optional) ?? (objectives.Count > 0 ? objectives[0] : null);
        var newMain = main == null ? "" : Format(main); if (newMain != objMain.text && newMain != "") PingVR(6f); objMain.text = newMain;
        var extra = new List<string>();
        foreach (var o in objectives) if (o != main && extra.Count < 2) extra.Add(Format(o));
        objExtra.text = string.Join("\n", extra);
    }
    string Format(Objective o) { var t = (o.optional ? "<i>Optional:</i> " : "") + Markup(o.text); return o.done ? "<alpha=#88><s>" + t + "</s>" : t; }
    string Markup(string s) => Regex.Replace(Regex.Replace(s ?? "", @"\{([^}]*)\}", "<color=#" + ColorUtility.ToHtmlStringRGB(keyColor) + ">$1</color>"),
                                             @"\[([^\]]*)\]", "<color=#" + ColorUtility.ToHtmlStringRGB(dangerColor) + ">$1</color>");

    void RefreshShards()
    {
        if (!built) return;
        for (int i = 0; i < shardPips.Length; i++) shardPips[i].color = shards.Contains(shardNames[i]) ? ShardColor(i) : new Color(1, 1, 1, .15f);
        shardCount.text = "SHARDS<pos=50%>" + shards.Count + " / " + shardNames.Length;
    }
    Color ShardColor(int i) => i >= 0 && i < shardColors.Length ? shardColors[i] : gold;
    Vector2 Map(Vector3 w, float ppm) => new Vector2(w.x - cam.position.x, w.z - cam.position.z) * ppm;

    void Play(AudioClip clip, int chime) { var c = clip ? clip : Chime(chime); if (c) audioSrc.PlayOneShot(c, volume); }
    /// UI sounds for other scripts: 0 new objective, 1 done, 2 shard, 7 click, 8 dialogue blip.
    public static void PlayChime(int i) { var h = Instance; if (h && h.audioSrc) h.Play(null, i); }

    static readonly float[][] Chimes = { new[] { 523f, 659f }, new[] { 659f, 784f, 988f }, new[] { 523f, 659f, 784f, 1047f }, new[] { 392f, 466f }, new[] { 880f, 880f, 1047f }, null, new[] { 587f, 494f, 392f }, new[] { 1319f }, new[] { 784f } };
    static readonly Dictionary<int, AudioClip> chimeCache = new Dictionary<int, AudioClip>();
    static AudioClip Chime(int i)   // soft bell notes, so there's sound before you add real clips
    {
        if (chimeCache.TryGetValue(i, out var c) && c) return c;
        var f = Chimes[i]; if (f == null) return null;
        const int rate = 44100; int per = rate / 8, total = per * f.Length + rate / 2;
        var data = new float[total];
        for (int n = 0; n < f.Length; n++)
            for (int s = 0; n * per + s < total; s++) { float t = s / (float)rate; data[n * per + s] += Mathf.Sin(2 * Mathf.PI * f[n] * t) * Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * 6f) * .25f; }
        c = AudioClip.Create("chime" + i, total, 1, rate, false); c.SetData(data, 0);
        return chimeCache[i] = c;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 corner, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = rt.pivot = corner; rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }
    static void Fill(RectTransform rt, float top, float h) { rt.anchorMin = new Vector2(0, 1); rt.anchorMax = Vector2.one; rt.pivot = new Vector2(.5f, 1); rt.anchoredPosition = new Vector2(0, -top); rt.sizeDelta = new Vector2(0, h); }
    Image Img(Component on, Sprite s, Color c) { var i = on.gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; if (overlay) i.material = overlay; return i; }
    TextMeshProUGUI Text(Transform parent, string s, float size, Color c, FontStyles style = FontStyles.Normal)
    {
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(parent, false); if (font) t.font = font;
        t.text = s; t.fontSize = size; t.color = c; t.fontStyle = style; t.raycastTarget = false;
        t.characterSpacing = 1.5f; t.lineSpacing = 8f; t.wordSpacing = 4f;                // a little air so words don't clump
        var mat = t.fontMaterial;                                                          // soft dark shadow under the letters: readable on snow or sky
        mat.EnableKeyword("UNDERLAY_ON"); mat.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, .75f));
        mat.SetFloat("_UnderlaySoftness", .45f); mat.SetFloat("_UnderlayDilate", .25f); mat.SetFloat("_UnderlayOffsetX", .35f); mat.SetFloat("_UnderlayOffsetY", -.35f);
        if (overlay) mat.SetFloat("unity_GUIZTestMode", 8f);   // VR: draw over walls
        return t;
    }
    static void Bold(TextMeshProUGUI t)   // crisp dark edge around each letter: readable at a glance over grass, snow or sky
    {
        t.outlineWidth = .18f; t.outlineColor = new Color32(0, 0, 0, 220);
        t.characterSpacing = 2f;
    }
    Image[] Pips(Transform parent, int count, float x, float size = 1f)
    {
        var a = new Image[count];
        for (int i = 0; i < count; i++) { var r = Rect("Pip", parent, new Vector2(0, .5f), new Vector2(x + i * 26f * size, 0), Vector2.one * 14f * size); r.pivot = new Vector2(.5f, .5f); r.localRotation = Quaternion.Euler(0, 0, 45); a[i] = Img(r, null, Color.white); }
        return a;
    }
    RadarCone Cone(Transform parent, float half, float radius)
    {
        var go = new GameObject("Cone", typeof(RectTransform)); go.transform.SetParent(parent, false);
        var c = go.AddComponent<RadarCone>(); c.raycastTarget = false; c.Set(half, radius); if (overlay) c.material = overlay;
        return c;
    }
    static Sprite Sdf(int size, Func<Vector2, float> f, int border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            px[y * size + x] = new Color(1, 1, 1, Mathf.Clamp01(.5f - f(new Vector2(x + .5f - size / 2f, y + .5f - size / 2f))));
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
    }
}