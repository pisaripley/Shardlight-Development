// Shardlight credits, timed to the music.
//
// The cards come from Resources/Credits/Credits.txt (edit that, not this). The song is Resources/Credits/CreditsTheme,
// and Resources/Credits/CreditsBeats.txt says where its beats and opening piano runs are. Names drop in one after another
// like the descending piano at the start of the song: one name per eighth note.
//
// Open from code:  ShardlightCredits.Play(() => { /* what to do after */ });
// Or as its own scene: put this on an empty GameObject and tick Play On Start (it loads Scene After when done).
// Skip: hold Esc, B, or the gamepad's B/Circle.

using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class ShardlightCredits : MonoBehaviour
{
    [Tooltip("Start by itself when the scene loads (for a separate Credits scene).")] public bool playOnStart;
    [Tooltip("Scene to load when the credits end, if they were started by Play On Start. Leave empty to stay.")] public string sceneAfter = "MainMenu";
    [Range(0f, 1f)] public float musicVolume = .8f;
    public float vrDistance = 1.6f, vrScale = .0012f;
    public Color gold = new Color(1f, .82f, .42f), ink = new Color(.97f, .94f, .87f);

    public static bool Playing => live;
    static bool live;

    // ---- the script
    class Card { public string section, role; public List<string> names = new List<string>(); public float at = -1f, start, end; public bool hook, end_; }
    class Bit { public RectTransform rt; public TextMeshProUGUI t, echo; public Image glint; public Vector2 home; public float land, leave, spacing, echoY; public bool up; public string counted; public bool landed; }
    class Live { public Card c; public List<Bit> bits = new List<Bit>(); public RectTransform rule, dl, dc, dr; public float ruleLand; }
    class Shard { public RectTransform rt; public Image img; public float speed, spin, tumble, phase, depth; public Vector2 vel; public float life = -1f; }

    readonly List<Card> cards = new List<Card>();
    readonly Dictionary<string, string> intro = new Dictionary<string, string>();
    float[] run1 = { }, run2 = { }, beats = { };
    float bpm = 172f, length = 176f, hook = 144.2f, hookEnd = 164.2f;

    // ---- runtime
    Action onDone, onCovered; bool covered, returned; bool vr; float t, holdSkip, fadeOut = -1f;
    AudioSource src; readonly List<AudioSource> paused = new List<AudioSource>();
    Camera cam; int camMask; CameraClearFlags camClear; Color camBg;
    RectTransform root, stage; CanvasGroup group;
    TextMeshProUGUI sectionLabel, skipHint, tally; string shownSection; RectTransform secL, secR;
    readonly List<Live> showing = new List<Live>(); int nextCard;
    readonly List<Bit> introBits = new List<Bit>(); Image titleGlow; TextMeshProUGUI subtitle, studio, gameBy;
    readonly List<Shard> shards = new List<Shard>(); float beatGlow; int lastBeat = -1;
    readonly Dictionary<string, int> counts = new Dictionary<string, int>(); readonly List<string> order = new List<string>(); float tallyBump;
    InputAction skip;
    readonly List<Shard> burst = new List<Shard>(); RectTransform burstLayer; Image sweep, warm, cool, vignette;
    static Sprite shardSprite, glowSprite; static Material shadowed; static TMP_FontAsset shadowedFont;

    // whenCovered runs once the credits fully cover the screen (hide the menu then, so it never shows a blank scene).
    // whenDone runs as the credits START fading out, so whatever comes next is already there underneath.
    public static ShardlightCredits Play(Action whenDone = null, Action whenCovered = null)
    {
        if (live) return null;
        var c = new GameObject("Credits").AddComponent<ShardlightCredits>();
        c.Begin(whenDone, whenCovered);
        return c;
    }

    void Start() { if (playOnStart && !live) Begin(() => { if (!string.IsNullOrEmpty(sceneAfter) && Application.CanStreamedLevelBeLoaded(sceneAfter)) SceneManager.LoadScene(sceneAfter); }); }

    void Begin(Action whenDone, Action whenCovered = null)
    {
        live = true; onDone = whenDone; onCovered = whenCovered;
        vr = UnityEngine.XR.XRSettings.isDeviceActive;
        ReadScript(); ReadBeats(); Schedule();
        skip = new InputAction(type: InputActionType.Button);
        skip.AddBinding("<Keyboard>/escape"); skip.AddBinding("<Gamepad>/buttonEast"); skip.AddBinding("<XRController>{RightHand}/{SecondaryButton}");
        skip.Enable();

        foreach (var a in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (a.isPlaying) { a.Pause(); paused.Add(a); }   // menu music and ambience wait until the credits are over
        src = gameObject.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 0f; src.volume = musicVolume;
        src.ignoreListenerPause = true; src.clip = Resources.Load<AudioClip>("Credits/CreditsCalm") ?? Resources.Load<AudioClip>("Credits/CreditsTheme");   // the calm theme first
        if (src.clip) src.Play(); else Debug.Log("Credits: no song at Resources/Credits/CreditsTheme, running silent.");

        BuildCanvas();
        if (vr && (cam = Camera.main))   // VR: just the credits floating in the dark
        { camMask = cam.cullingMask; camClear = cam.clearFlags; camBg = cam.backgroundColor; cam.cullingMask = 1 << 5; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; }
        BuildIntro();
        if (vr) Cover();   // in VR the menu floats nearer than the credits, so it has to go straight away (the view fades in from black)
    }

    void Cover() { if (covered) return; covered = true; onCovered?.Invoke(); }
    void Return()      // put the camera back and bring the next screen up underneath, while the credits are still on top
    {
        if (returned) return; returned = true;
        if (cam) { cam.cullingMask = camMask; cam.clearFlags = camClear; cam.backgroundColor = camBg; cam = null; }
        onDone?.Invoke();
    }

    void Finish()
    {
        if (!live) return;
        live = false;
        if (cam) { cam.cullingMask = camMask; cam.clearFlags = camClear; cam.backgroundColor = camBg; }
        foreach (var a in paused) if (a) a.UnPause();
        skip?.Dispose();
        Return(); Destroy(gameObject);
    }
    void OnDestroy() { if (live) { live = false; if (cam) { cam.cullingMask = camMask; cam.clearFlags = camClear; cam.backgroundColor = camBg; } foreach (var a in paused) if (a) a.UnPause(); skip?.Dispose(); } }

    // ---------------------------------------------------------------- reading the files
    void ReadScript()
    {
        var file = Resources.Load<TextAsset>("Credits/Credits");
        string text = file ? file.text : "[intro]\ntitle | SHARD\n[Team]\nMade by | Pisa Ripley, Keith Gutierrez, Seth Goodman, Jonathan Bergeron";
        string section = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim(); if (line.Length == 0 || line.StartsWith("#")) continue;
            if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2).Trim(); continue; }
            var c = new Card { section = section, hook = section.ToLowerInvariant() == "hook", end_ = section.ToLowerInvariant() == "end" };
            if (line.StartsWith("@")) { int sp = line.IndexOf(' '); if (sp > 0) { c.at = Seconds(line.Substring(1, sp - 1)); line = line.Substring(sp + 1).Trim(); } }
            int bar = line.IndexOf('|');
            c.role = (bar >= 0 ? line.Substring(0, bar) : line).Trim();
            if (bar >= 0)
            {
                string rest = line.Substring(bar + 1).Trim();
                if (rest.StartsWith("(")) c.names.Add(rest);                                   // a note, kept whole
                else foreach (var n in rest.Split(',')) if (n.Trim().Length > 0) c.names.Add(n.Trim());
            }
            if (section.ToLowerInvariant() == "intro") intro[c.role.ToLowerInvariant()] = bar >= 0 ? line.Substring(bar + 1).Trim() : "";
            else cards.Add(c);
        }
    }
    static float Seconds(string s)
    {
        float v; var p = s.Split(':');
        if (p.Length == 2 && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return int.Parse(p[0]) * 60 + v;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1f;
    }
    void ReadBeats()
    {
        var file = Resources.Load<TextAsset>(Resources.Load<AudioClip>("Credits/CreditsCalm") ? "Credits/CreditsCalmBeats" : "Credits/CreditsBeats"); if (!file) { beats = new float[0]; return; }
        foreach (var raw in file.text.Split('\n'))
        {
            var p = raw.Trim().Split(' '); if (p.Length < 2 || p[0].StartsWith("#")) continue;
            var v = new float[p.Length - 1];
            for (int i = 1; i < p.Length; i++) float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i - 1]);
            switch (p[0])
            {
                case "length": length = v[0]; break;
                case "bpm": bpm = v[0]; break;
                case "hook": hook = v[0]; break;
                case "hookEnd": hookEnd = v[0]; break;
                case "run1": run1 = v; break;
                case "run2": run2 = v; break;
                case "beats": beats = v; break;
            }
        }
    }

    float Beat => 60f / bpm;
    float BeatTime(int i)   // the i-th beat after the intro (uses the real beats, then keeps counting)
    {
        if (beats.Length == 0) return 20.4f + i * Beat;
        return i < beats.Length ? beats[Mathf.Max(0, i)] : beats[beats.Length - 1] + (i - beats.Length + 1) * Beat;
    }
    int BeatIndex(float time) { int i = 0; while (i < 4000 && BeatTime(i + 1) <= time) i++; return i; }

    // Each card gets a slice of the song that starts and ends on a beat.
    void Schedule()
    {
        var main = cards.FindAll(c => !c.hook && !c.end_ && c.at < 0);
        int first = 0, last = BeatIndex(hook - .2f);
        int per = main.Count > 0 ? Mathf.Clamp((last - first) / main.Count, 4, 16) : 8;
        per -= per % 2;   // change cards on every other beat at most, so they stay on the groove
        int b = first;
        foreach (var c in main) { c.start = BeatTime(b); b += per; c.end = BeatTime(b); }

        var pinned = cards.FindAll(c => c.at >= 0);
        foreach (var c in pinned) c.start = c.at;
        var hooks = cards.FindAll(c => c.hook);
        for (int i = 0; i < hooks.Count; i++)
        {
            if (hooks[i].at < 0) hooks[i].start = Mathf.Lerp(hook, hookEnd, i / (float)hooks.Count);
            hooks[i].end = i + 1 < hooks.Count ? (hooks[i + 1].at >= 0 ? hooks[i + 1].at : Mathf.Lerp(hook, hookEnd, (i + 1) / (float)hooks.Count)) : hookEnd;
        }
        var ends = cards.FindAll(c => c.end_);
        float endFrom = hookEnd, endTo = Mathf.Max(hookEnd + 6f, length - 1f);
        for (int i = 0; i < ends.Count; i++) { ends[i].start = Mathf.Lerp(endFrom, endTo, i / (float)ends.Count); ends[i].end = Mathf.Lerp(endFrom, endTo, (i + 1) / (float)ends.Count); }
        cards.Sort((x, y) => x.start.CompareTo(y.start));
    }

    // ---------------------------------------------------------------- building
    void BuildCanvas()
    {
        var go = new GameObject("Credits Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        go.layer = 5; go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>(); group = go.GetComponent<CanvasGroup>(); group.alpha = 0f;
        root = (RectTransform)go.transform;
        if (vr)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            root.sizeDelta = new Vector2(1600, 900);
            var c = Camera.main ? Camera.main.transform : null; float s = c ? Mathf.Abs(c.lossyScale.x) : 1f;
            root.localScale = Vector3.one * vrScale * s;
            if (c) { var flat = Flat(c); root.SetPositionAndRotation(c.position + flat * vrDistance * s, Quaternion.LookRotation(flat)); }
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 900;
            var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
        }
        var night = Img(Rect("Night", root), new Color(.015f, .016f, .03f, 1f)); Stretch(night.rectTransform);
        if (vr) { night.rectTransform.offsetMin = new Vector2(-800, -500); night.rectTransform.offsetMax = new Vector2(800, 500); }
        var glow = Img(Rect("Glow", root), new Color(.7f, .8f, 1f, .05f)); glow.sprite = GlowSprite(); Place(glow.rectTransform, new Vector2(0, 40), new Vector2(1500, 1000));
        warm = Img(Rect("Warm Light", root), new Color(1f, .72f, .38f, .06f)); warm.sprite = GlowSprite(); Place(warm.rectTransform, new Vector2(-420, 220), new Vector2(1300, 900));   // two soft colour fields that drift
        cool = Img(Rect("Cool Light", root), new Color(.45f, .62f, 1f, .07f)); cool.sprite = GlowSprite(); Place(cool.rectTransform, new Vector2(460, -200), new Vector2(1400, 1000));
        for (int i = 0; i < 26; i++)   // glass drifting down behind everything
        {
            float depth = i < 10 ? .35f : i < 20 ? .65f : 1f;
            var rt = Rect("Glass", root); float size = UnityEngine.Random.Range(22f, 50f) * (.45f + depth);
            Place(rt, new Vector2(UnityEngine.Random.Range(-800f, 800f), UnityEngine.Random.Range(-520f, 520f)), new Vector2(size, size * UnityEngine.Random.Range(1.2f, 1.9f)));
            rt.localRotation = Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f));
            var im = Img(rt, Color.clear); im.sprite = ShardSprite();
            shards.Add(new Shard { rt = rt, img = im, depth = depth, speed = UnityEngine.Random.Range(12f, 26f) * (.4f + depth), spin = UnityEngine.Random.Range(-12f, 12f), tumble = UnityEngine.Random.Range(.25f, .55f), phase = UnityEngine.Random.Range(0f, 6.3f) });
        }
        sweep = Img(Rect("Light Sweep", root), new Color(1f, .93f, .8f, 0f)); sweep.sprite = GlowSprite(); Place(sweep.rectTransform, new Vector2(-1400, 0), new Vector2(360, 2600)); sweep.rectTransform.localRotation = Quaternion.Euler(0, 0, -22);
        burstLayer = Rect("Shatter", root); Stretch(burstLayer);
        vignette = Img(Rect("Vignette", root), Color.white); vignette.sprite = VignetteSprite(); Stretch(vignette.rectTransform);   // darker edges pull the eye to the centre
        if (vr) { vignette.rectTransform.offsetMin = new Vector2(-60, -40); vignette.rectTransform.offsetMax = new Vector2(60, 40); }
        stage = Rect("Stage", root); Stretch(stage);
        sectionLabel = Label(root, "", 20, gold * new Color(1, 1, 1, .6f), TextAlignmentOptions.Center); sectionLabel.characterSpacing = 14; Place(sectionLabel.rectTransform, new Vector2(0, 300), new Vector2(1200, 34));
        secL = Img(Rect("Section Line", root), new Color(gold.r, gold.g, gold.b, 0f)).rectTransform; Place(secL, new Vector2(0, 300), new Vector2(0, 1.5f));
        secR = Img(Rect("Section Line", root), new Color(gold.r, gold.g, gold.b, 0f)).rectTransform; Place(secR, new Vector2(0, 300), new Vector2(0, 1.5f));
        tally = Label(root, "", 17, ink * new Color(1, 1, 1, .5f), TextAlignmentOptions.Center); tally.characterSpacing = 3; Place(tally.rectTransform, new Vector2(0, -352), new Vector2(1300, 34));   // bottom centre, clear of the glass
        skipHint = Label(root, vr ? "Hold right thumb + middle or B to skip" : ShardlightKeys.UsingGamepad ? (ShardlightKeys.PlayStation ? "Hold Circle to skip" : "Hold B to skip") : "Hold Esc to skip", 16, ink * new Color(1, 1, 1, .35f), TextAlignmentOptions.Center); skipHint.characterSpacing = 4; Place(skipHint.rectTransform, new Vector2(0, -400), new Vector2(600, 30));
    }

    void BuildIntro()
    {
        string title; if (!intro.TryGetValue("title", out title)) title = "SHARD";
        // the title, one letter per note of the opening piano run
        float size = 96f, gap = 18f, w = 0f; var widths = new List<float>();
        var probe = Label(stage, "", size, ink, TextAlignmentOptions.Center);
        foreach (char ch in title) { float cw = ch == ' ' ? size * .4f : probe.GetPreferredValues(ch.ToString()).x; widths.Add(cw); w += cw + gap; }
        Destroy(probe.gameObject); w -= gap;
        float x = -w / 2f;
        for (int i = 0; i < title.Length; i++)
        {
            float land = run1.Length > 0 ? run1[Mathf.Min(i, run1.Length - 1)] + (i >= run1.Length ? (i - run1.Length + 1) * .17f : 0f) : .6f + i * .18f;
            var l = Label(stage, title[i].ToString(), size, ink, TextAlignmentOptions.Center);
            var home = new Vector2(x + widths[i] / 2f, 70f); x += widths[i] + gap;
            Place(l.rectTransform, home, new Vector2(widths[i] + 20, 130));
            introBits.Add(new Bit { rt = l.rectTransform, t = l, home = home, land = land, leave = 11.3f + i * .05f, echo = Echo(l, home, 92f), echoY = home.y - 92f, glint = Glint(home, widths[i] + 60, 150) });
        }
        float accent = run1.Length > 0 ? run1[run1.Length - 1] + .5f : 3.4f;   // the long note after the run
        titleGlow = Img(Rect("Title Glow", stage), Color.clear); titleGlow.sprite = GlowSprite(); Place(titleGlow.rectTransform, new Vector2(0, 70), new Vector2(w + 400, 360));
        titleGlow.transform.SetAsFirstSibling();
        string s; subtitle = Label(stage, intro.TryGetValue("subtitle", out s) ? s : "", 28, gold, TextAlignmentOptions.Center); subtitle.characterSpacing = 6; Place(subtitle.rectTransform, new Vector2(0, -100), new Vector2(1200, 44));   // below the title's reflection
        studio = Label(stage, intro.TryGetValue("studio", out s) ? s.ToUpperInvariant() : "", 18, ink * new Color(1, 1, 1, .7f), TextAlignmentOptions.Center); studio.characterSpacing = 12; Place(studio.rectTransform, new Vector2(0, -170), new Vector2(1200, 34));
        introBits.Add(new Bit { rt = subtitle.rectTransform, t = subtitle, home = subtitle.rectTransform.anchoredPosition, land = accent, leave = 11.5f });
        introBits.Add(new Bit { rt = studio.rectTransform, t = studio, home = studio.rectTransform.anchoredPosition, land = 7.45f, leave = 11.6f });

        // "a game by", then the four of us, one name per note of the second run
        float r0 = run2.Length > 0 ? run2[0] : 12.4f;
        gameBy = Label(stage, "A GAME BY", 20, gold, TextAlignmentOptions.Center); gameBy.characterSpacing = 14; Place(gameBy.rectTransform, new Vector2(0, 170), new Vector2(800, 34));
        introBits.Add(new Bit { rt = gameBy.rectTransform, t = gameBy, home = gameBy.rectTransform.anchoredPosition, land = r0, leave = 19.4f });
        var by = new List<string>(); if (intro.TryGetValue("by", out s)) foreach (var n in s.Split(',')) if (n.Trim().Length > 0) by.Add(n.Trim());
        for (int i = 0; i < by.Count; i++)
        {
            int note = 1 + i * 2; float land = run2.Length > note ? run2[note] : r0 + .2f + i * .34f;
            var l = Label(stage, by[i], 46, ink, TextAlignmentOptions.Center); l.characterSpacing = 2;
            var home = new Vector2(0, 90 - i * 70); Place(l.rectTransform, home, new Vector2(1000, 64));
            introBits.Add(new Bit { rt = l.rectTransform, t = l, home = home, land = land, leave = 19.5f + i * .09f, counted = by[i] });
        }
        foreach (var b in introBits) b.t.alpha = 0f;
    }

    Live Show(Card c)
    {
        var lv = new Live { c = c }; float eighth = Beat / 2f;
        bool up = c.hook, big = c.end_;
        var role = Label(stage, big ? c.role : c.role.ToUpperInvariant(), big ? (c.role.Length > 24 ? 40 : 84) : 30, big ? ink : gold, TextAlignmentOptions.Center, big ? FontStyles.Normal : FontStyles.Bold);
        role.characterSpacing = big ? 6 : 10;
        var roleHome = new Vector2(0, big ? 60 : 165);
        Place(role.rectTransform, roleHome, new Vector2(1400, big ? 220 : 50));
        role.textWrappingMode = TextWrappingModes.Normal;
        var rb = new Bit { rt = role.rectTransform, t = role, home = roleHome, land = c.start, leave = c.end - Beat, up = up, spacing = role.characterSpacing };
        if (big && c.role.Length <= 24) { rb.echo = Echo(role, roleHome, 80f); rb.echoY = roleHome.y - 80f; }
        lv.bits.Add(rb);

        float ry = big ? -75 : 132;
        var rule = Img(Rect("Rule", stage), new Color(gold.r, gold.g, gold.b, .45f)); Place(rule.rectTransform, new Vector2(0, ry), new Vector2(0, 2));
        lv.rule = rule.rectTransform; lv.ruleLand = c.start + eighth;
        lv.dl = Diamond(new Vector2(0, ry), 8f); lv.dr = Diamond(new Vector2(0, ry), 8f); lv.dc = Diamond(new Vector2(0, ry), 12f);   // little cut-glass marks on the line

        int n = c.names.Count, cols = n > 5 ? 2 : 1, rows = Mathf.CeilToInt(n / (float)cols);
        float step = cols > 1 ? 54f : 64f, font = cols > 1 ? 34f : 44f;
        for (int i = 0; i < n; i++)
        {
            string name = c.names[i]; bool note = name.StartsWith("(");
            string shown = note ? name.Substring(1, name.Length - 1).TrimEnd(')') : name;
            string counted = null;
            if (!note)
            {
                int again = shown.IndexOf(" (again)", StringComparison.Ordinal);
                counted = again > 0 ? shown.Substring(0, again) : shown;
                if (again > 0) shown = counted + " <size=60%><color=#ffffff70>(again)</color></size>";
            }
            var l = Label(stage, shown, note ? (big ? 34 : 38) : font, note ? ink * new Color(1, 1, 1, .7f) : ink, TextAlignmentOptions.Center, note ? FontStyles.Italic : FontStyles.Normal);
            l.characterSpacing = 2;
            int col = cols > 1 ? i % cols : 0, row = cols > 1 ? i / cols : i;
            var home = new Vector2(cols > 1 ? (col == 0 ? -300 : 300) : 0, (big ? -135 : 80) - row * step);
            Place(l.rectTransform, home, new Vector2(900, 60));
            var gl = note ? null : Glint(home, Mathf.Min(900f, l.GetPreferredValues(shown).x + 140f), 90f);
            lv.bits.Add(new Bit { rt = l.rectTransform, t = l, home = home, land = c.start + eighth * (1 + i), leave = c.end - Beat + eighth * .5f * (1 + i), up = up, counted = counted, spacing = 2f, glint = gl });
        }
        foreach (var b in lv.bits) b.t.alpha = 0f;
        return lv;
    }

    // ---------------------------------------------------------------- every frame
    void Update()
    {
        if (!live) return;
        float dt = Time.unscaledDeltaTime;
        t += dt;
        if (src && src.isPlaying && src.clip && Mathf.Abs(src.time - t) > .06f) t = src.time;   // stay locked to the song

        // skip: hold for a moment so it can't happen by accident
        holdSkip = (skip.IsPressed() || (UnityEngine.XR.XRSettings.isDeviceActive && QuestHands.HoldingSelect)) ? holdSkip + dt : 0f;
        if (holdSkip > .8f && fadeOut < 0f) fadeOut = 0f;
        skipHint.alpha = Mathf.Lerp(skipHint.alpha, (t < 5f || skip.IsPressed()) ? .5f : 0f, dt * 3f);

        float end = Mathf.Max(length, cards.Count > 0 ? cards[cards.Count - 1].end : 0f);
        if (fadeOut < 0f && t > end + .5f) fadeOut = 0f;
        if (fadeOut >= 0f)
        {
            if (fadeOut == 0f) Return();
            fadeOut += dt; group.alpha = 1f - Mathf.Clamp01(fadeOut / 1.5f);
            if (src) src.volume = musicVolume * group.alpha;
            if (fadeOut > 1.6f) { Finish(); return; }
        }
        else { group.alpha = Mathf.Min(1f, group.alpha + dt * 1.5f); if (group.alpha >= 1f) Cover(); }

        if (vr) FollowHead(dt);

        // beat pulse (soft, never a flash)
        int bi = t >= BeatTime(0) ? BeatIndex(t) : -1;
        if (bi != lastBeat) { lastBeat = bi; if (bi >= 0) beatGlow = bi % 4 == 0 ? 1f : .5f; }
        beatGlow = Mathf.Max(0f, beatGlow - dt * 3f);

        Intro();
        while (nextCard < cards.Count && cards[nextCard].start <= t + .02f) showing.Add(Show(cards[nextCard++]));
        for (int i = showing.Count - 1; i >= 0; i--)
        {
            var lv = showing[i];
            if (i == showing.Count - 1 && lv.c.section != shownSection)
            { shownSection = lv.c.section; sectionLabel.text = lv.c.hook || lv.c.end_ ? "" : lv.c.section.ToUpperInvariant(); sectionLabel.alpha = 0f; Shatter(lv.c.hook); }
            bool gone = true;
            foreach (var b in lv.bits) gone &= Animate(b);
            float k = Mathf.Clamp01((t - lv.ruleLand) / .35f), out_ = Mathf.Clamp01((t - (lv.c.end - Beat)) / (Beat * .8f));
            float rw = Mathf.Lerp(0f, lv.c.end_ ? 300f : 220f, Ease(k)) * (1f - out_);
            lv.rule.sizeDelta = new Vector2(rw, 2f);
            float da = Ease(k) * (1f - out_);
            lv.dl.anchoredPosition = new Vector2(-rw / 2f - 10f, lv.rule.anchoredPosition.y); lv.dr.anchoredPosition = new Vector2(rw / 2f + 10f, lv.rule.anchoredPosition.y);
            lv.dl.GetComponent<Image>().color = lv.dr.GetComponent<Image>().color = new Color(gold.r, gold.g, gold.b, .7f * da);
            lv.dc.GetComponent<Image>().color = new Color(1f, .93f, .78f, da * (.75f + .25f * beatGlow));
            lv.dc.localRotation = Quaternion.Euler(0, 0, 45f + 90f * Ease(k));            // the centre mark turns into place
            if (gone && t > lv.c.end)
            {
                Destroy(lv.rule.gameObject); Destroy(lv.dl.gameObject); Destroy(lv.dr.gameObject); Destroy(lv.dc.gameObject);
                foreach (var b in lv.bits) { Destroy(b.rt.gameObject); if (b.glint) Destroy(b.glint.gameObject); if (b.echo) Destroy(b.echo.gameObject); }
                showing.RemoveAt(i);
            }
        }
        sectionLabel.alpha = Mathf.MoveTowards(sectionLabel.alpha, .6f, dt);
        float half = sectionLabel.text.Length > 0 ? sectionLabel.GetPreferredValues(sectionLabel.text).x / 2f + 28f : 0f, len = 90f * Ease(sectionLabel.alpha / .6f);
        secL.sizeDelta = secR.sizeDelta = new Vector2(sectionLabel.text.Length > 0 ? len : 0f, 1.5f);
        secL.anchoredPosition = new Vector2(-half - len / 2f, 300); secR.anchoredPosition = new Vector2(half + len / 2f, 300);
        secL.GetComponent<Image>().color = secR.GetComponent<Image>().color = new Color(gold.r, gold.g, gold.b, .35f * sectionLabel.alpha / .6f);
        warm.rectTransform.anchoredPosition = new Vector2(-420f + Mathf.Sin(t * .05f) * 260f, 220f + Mathf.Cos(t * .04f) * 140f);
        cool.rectTransform.anchoredPosition = new Vector2(460f + Mathf.Cos(t * .045f) * 280f, -200f + Mathf.Sin(t * .06f) * 150f);
        warm.color = new Color(1f, .72f, .38f, .05f + .02f * beatGlow);
        if (showing.Count > 0) { var role = showing[showing.Count - 1].bits[0]; if (role.rt && t >= role.land) role.rt.localScale = Vector3.one * (1f + .025f * beatGlow); }   // the role title breathes with the beat

        // the running joke: how many times each of us has shown up
        tallyBump = Mathf.Max(0f, tallyBump - dt * 2f);
        if (order.Count > 0)
        {
            var sb = new System.Text.StringBuilder("<size=80%><color=#ffd27a90>APPEARANCES</color></size>     ");
            for (int i = 0; i < order.Count; i++)
            {
                var n = order[i]; int sp = n.IndexOf(' ');
                if (i > 0) sb.Append("   <color=#ffffff40>\u00b7</color>   ");
                sb.Append(sp > 0 ? n.Substring(0, sp) : n).Append(" <color=#ffd27a>\u00d7").Append(counts[n]).Append("</color>");
            }
            tally.text = sb.ToString();
            tally.rectTransform.localScale = Vector3.one * (1f + .04f * tallyBump);
            tally.alpha = Mathf.Lerp(tally.alpha, t > 20f && t < hookEnd ? .55f : 0f, dt * 2f);
        }

        Glass(dt);
        Bursts(dt);
        float sw = Mathf.Repeat(t / 14f, 1f);   // a slow band of light drifts across now and then
        sweep.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-1400f, 1400f, sw), 0);
        sweep.color = new Color(1f, .93f, .8f, .07f * Mathf.Sin(sw * Mathf.PI));
    }

    // a sheet of glass breaking softly when a new section starts (no flash: the pieces just scatter and fall)
    void Shatter(bool upward)
    {
        for (int i = 0; i < 16; i++)
        {
            var rt = Rect("Piece", burstLayer); float size = UnityEngine.Random.Range(14f, 34f);
            Place(rt, new Vector2(UnityEngine.Random.Range(-260f, 260f), 300 + UnityEngine.Random.Range(-14f, 14f)), new Vector2(size, size * 1.6f));
            rt.localRotation = Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f));
            var im = Img(rt, new Color(.9f, .95f, 1f, 0f)); im.sprite = ShardSprite();
            float a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            burst.Add(new Shard { rt = rt, img = im, vel = new Vector2(Mathf.Cos(a) * 140f, Mathf.Sin(a) * 90f + (upward ? 160f : 40f)), spin = UnityEngine.Random.Range(-160f, 160f), life = 0f, depth = UnityEngine.Random.Range(.5f, 1f) });
        }
    }
    void Bursts(float dt)
    {
        for (int i = burst.Count - 1; i >= 0; i--)
        {
            var b = burst[i]; b.life += dt;
            b.vel.y -= 260f * dt; b.vel *= 1f - .6f * dt;
            b.rt.anchoredPosition += b.vel * dt;
            b.rt.localRotation = Quaternion.Euler(0, 0, b.rt.localEulerAngles.z + b.spin * dt);
            b.rt.localScale = new Vector3(Mathf.Max(.1f, Mathf.Abs(Mathf.Cos(b.life * 4f + b.depth * 6f))), 1f, 1f);
            float a = Mathf.Min(b.life / .12f, 1f) * Mathf.Clamp01(1f - (b.life - .5f) / 1.2f) * .55f * b.depth;
            b.img.color = new Color(.9f, .95f, 1f, a);
            if (b.life > 1.8f) { Destroy(b.rt.gameObject); burst.RemoveAt(i); }
        }
    }

    void Intro()
    {
        if (introBits.Count == 0) return;
        bool any = false;
        foreach (var b in introBits) any |= !Animate(b);
        float accent = run1.Length > 0 ? run1[run1.Length - 1] + .5f : 3.4f;
        float g = t < accent ? 0f : Mathf.Exp(-(t - accent) * 1.2f) * .22f + .05f;   // a slow warm swell behind the title, then it settles
        if (t > 11.3f) g *= Mathf.Clamp01(1f - (t - 11.3f) / .8f);
        titleGlow.color = new Color(1f, .85f, .55f, g);
        if (!any && t > 20f) { foreach (var b in introBits) { if (b.rt) Destroy(b.rt.gameObject); if (b.glint) Destroy(b.glint.gameObject); if (b.echo) Destroy(b.echo.gameObject); } introBits.Clear(); Destroy(titleGlow.gameObject); }
    }

    // A piece of text drops into place (or rises, during the hook), then falls away. Returns true once it has gone.
    bool Animate(Bit b)
    {
        if (!b.rt) return true;
        if (t < b.land) { b.t.alpha = 0f; if (b.echo) b.echo.alpha = 0f; if (b.glint) b.glint.color = Color.clear; return false; }
        if (!b.landed) { b.landed = true; if (b.counted != null) Count(b.counted); }
        float din = Mathf.Clamp01((t - b.land) / .32f), dout = Mathf.Clamp01((t - b.leave) / .45f);
        float from = b.up ? -70f : 70f, to = b.up ? 60f : -50f;
        b.rt.anchoredPosition = b.home + new Vector2(0, from * (1f - Ease(din)) + to * dout * dout);
        b.t.alpha = Ease(din) * (1f - dout);
        if (b.spacing > 0f) b.t.characterSpacing = b.spacing + 12f * (1f - Ease(din));            // letters gather in as it lands
        if (b.glint)                                                                              // a warm bloom that blooms on landing and settles
        {
            float since = t - b.land, bloom = since < .12f ? since / .12f : Mathf.Exp(-(since - .12f) * 2.2f);
            b.glint.rectTransform.anchoredPosition = b.rt.anchoredPosition;
            b.glint.color = new Color(1f, .82f, .5f, (.16f * bloom + .035f) * (1f - dout));
        }
        if (b.echo)                                                                               // faint mirror image, like a reflection on glass below
        {
            b.echo.rectTransform.anchoredPosition = new Vector2(b.rt.anchoredPosition.x, b.echoY - (b.rt.anchoredPosition.y - b.home.y));
            b.echo.alpha = b.t.alpha * .2f; b.echo.characterSpacing = b.t.characterSpacing;
        }
        return dout >= 1f;
    }
    static float Ease(float x) => 1f - (1f - x) * (1f - x) * (1f - x);

    void Count(string name)
    {
        if (!counts.ContainsKey(name)) { counts[name] = 0; order.Add(name); }
        counts[name]++; tallyBump = 1f;
    }

    void Glass(float dt)
    {
        foreach (var g in shards)
        {
            var p = g.rt.anchoredPosition; p.y -= g.speed * dt; p.x += Mathf.Sin(t * .3f + g.phase) * 4f * dt;
            if (p.y < -560f) { p.y = 560f; p.x = UnityEngine.Random.Range(-800f, 800f); }
            g.rt.anchoredPosition = p;
            g.rt.localRotation = Quaternion.Euler(0, 0, g.rt.localEulerAngles.z + g.spin * dt);
            float face = Mathf.Cos(t * g.tumble + g.phase);
            g.rt.localScale = new Vector3(Mathf.Max(.08f, Mathf.Abs(face)), 1f, 1f);
            float shine = Mathf.Pow(Mathf.Abs(face), 6f) + beatGlow * .12f * g.depth;   // turns toward you and catches the light; leans into the beat a little
            float a = (.25f + .4f * g.depth) * (.55f + .45f * Mathf.Abs(face));
            g.img.color = Color.Lerp(new Color(.8f, .88f, 1f, a), new Color(1f, .93f, .78f, Mathf.Min(1f, a + .25f)), Mathf.Clamp01(shine));
        }
    }

    void FollowHead(float dt)   // VR: if you turn away, the credits glide back in front of you
    {
        var c = Camera.main ? Camera.main.transform : null; if (!c) return;
        var flat = Flat(c); float s = Mathf.Abs(c.lossyScale.x);
        if (Vector3.Angle(flat, Vector3.ProjectOnPlane(root.forward, Vector3.up)) < 40f) return;
        float k = 1f - Mathf.Exp(-2.5f * dt);
        root.position = Vector3.Lerp(root.position, c.position + flat * vrDistance * s, k);
        root.rotation = Quaternion.Slerp(root.rotation, Quaternion.LookRotation(flat), k);
    }
    static Vector3 Flat(Transform c) { var f = Vector3.ProjectOnPlane(c.forward, Vector3.up); return f.sqrMagnitude < .01f ? Vector3.forward : f.normalized; }

    // ---------------------------------------------------------------- small helpers
    static RectTransform Rect(string name, Transform parent) { var go = new GameObject(name, typeof(RectTransform)); go.layer = 5; go.transform.SetParent(parent, false); return (RectTransform)go.transform; }
    static void Place(RectTransform r, Vector2 pos, Vector2 size) { r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = pos; r.sizeDelta = size; }
    static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
    static Image Img(RectTransform on, Color c) { var i = on.gameObject.AddComponent<Image>(); i.color = c; i.raycastTarget = false; return i; }
    static TextMeshProUGUI Label(Transform parent, string s, float size, Color c, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
    {
        var t = Rect("Text", parent).gameObject.AddComponent<TextMeshProUGUI>();
        var menus = ShardlightMenus.Instance; if (menus && menus.font) t.font = menus.font;        // same typeface as the menus
        t.text = s; t.fontSize = size * (PlayerPrefs.GetInt("bigText", 0) == 1 ? 1.15f : 1f); t.color = c; t.alignment = align; t.fontStyle = style; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        if (!shadowed || shadowedFont != t.font) { shadowedFont = t.font; shadowed = new Material(t.fontSharedMaterial); shadowed.EnableKeyword("UNDERLAY_ON"); shadowed.SetColor("_UnderlayColor", new Color(0, 0, 0, .6f)); shadowed.SetFloat("_UnderlaySoftness", .5f); }
        t.fontSharedMaterial = shadowed;   // one shared material for every line (cheap on Quest)
        return t;
    }
    Image Glint(Vector2 at, float w, float h)
    {
        var g = Img(Rect("Glint", stage), Color.clear); g.sprite = GlowSprite(); Place(g.rectTransform, at, new Vector2(w, h));
        g.transform.SetAsFirstSibling(); return g;                                                   // behind all the text
    }
    TextMeshProUGUI Echo(TextMeshProUGUI of, Vector2 home, float drop)
    {
        var e = Label(stage, of.text, of.fontSize / (PlayerPrefs.GetInt("bigText", 0) == 1 ? 1.15f : 1f), of.color, of.alignment, of.fontStyle);
        Place(e.rectTransform, home - new Vector2(0, drop), of.rectTransform.sizeDelta);
        e.rectTransform.localScale = new Vector3(1f, -1f, 1f);
        e.enableVertexGradient = true; e.colorGradient = new VertexGradient(new Color(1, 1, 1, 0), new Color(1, 1, 1, 0), Color.white, Color.white);   // fades away from the title
        e.alpha = 0f; e.transform.SetAsFirstSibling(); return e;
    }
    RectTransform Diamond(Vector2 at, float size)
    {
        var d = Img(Rect("Mark", stage), Color.clear); Place(d.rectTransform, at, new Vector2(size, size)); d.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); return d.rectTransform;
    }
    static Sprite vignetteSprite;
    static Sprite VignetteSprite()
    {
        if (vignetteSprite) return vignetteSprite;
        const int n = 64; var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float u = (x + .5f) / n * 2 - 1, v = (y + .5f) / n * 2 - 1; float r = Mathf.Sqrt(u * u * .8f + v * v); tex.SetPixel(x, y, new Color(0, 0, 0, Mathf.SmoothStep(0f, .75f, (r - .55f) / .75f))); }
        tex.Apply(); return vignetteSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }
    static Sprite GlowSprite()
    {
        if (glowSprite) return glowSprite;
        const int n = 64; var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float u = (x + .5f) / n * 2 - 1, v = (y + .5f) / n * 2 - 1; tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1 - Mathf.Sqrt(u * u + v * v)), 2f))); }
        tex.Apply(); return glowSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }
    static Sprite ShardSprite()   // a thin sliver of glass: clear body, bright edges
    {
        if (shardSprite) return shardSprite;
        const int n = 64; var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        Vector2 a = new Vector2(0, .95f), b = new Vector2(.55f, -.6f), c = new Vector2(-.45f, -.9f);
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            var p = new Vector2((x + .5f) / n * 2 - 1, (y + .5f) / n * 2 - 1);
            float e = Mathf.Min(Edge(p, a, b), Mathf.Min(Edge(p, b, c), Edge(p, c, a)));
            float s1 = Side(p, a, b), s2 = Side(p, b, c), s3 = Side(p, c, a); bool inside = (s1 <= 0 && s2 <= 0 && s3 <= 0) || (s1 >= 0 && s2 >= 0 && s3 >= 0);
            float alpha = inside ? .12f + Mathf.Clamp01(1f - e * 22f) * .8f : 0f;
            tex.SetPixel(x, y, new Color(.88f, .94f, 1f, alpha));
        }
        tex.Apply(); return shardSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }
    static float Side(Vector2 p, Vector2 a, Vector2 b) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
    static float Edge(Vector2 p, Vector2 a, Vector2 b) { var ab = b - a; float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude); return (a + ab * k - p).magnitude; }
}
