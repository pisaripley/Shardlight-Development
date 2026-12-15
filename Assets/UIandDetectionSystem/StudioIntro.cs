using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// "Sous Chef Games" intro. Plays once each time the game starts, before the main menu or anything else,
/// like a real game booting up. No scene or setup needed: just keep this file in the project.
/// Black screen with kitchen sounds that build up, a microwave beeps, it blows, and the hat + name blast in.
/// It starts before the first scene: that scene loads behind the logo but stays switched off (no menu, music or scripts)
/// until the intro ends. Meanwhile shared art loads and shaders warm up.
public class StudioIntro : MonoBehaviour
{
    public static bool Playing { get; private set; }
    static bool shown;
    const float Boom = 5.5f;             // when the microwave blows (seconds into the sound)
    public float length = 9.85f;
    public Color glass = new Color(.93f, .91f, .88f), liquid = new Color(1f, .22f, .06f), accent = new Color(1f, .45f, .1f);   // bone-white hat, fire red, hot orange

    const int Layer = 31;   // the intro draws on its own layer with its own camera, above everything in the menu
    CanvasGroup all; Image fill, bar, glowBg, hatImg, tipL, tipR; TextMeshProUGUI tag, word, sub, skipText; Image skipBar; float skipHold; UnityEngine.InputSystem.InputAction skipIn; AudioSource sfx, voices; Camera view; float oldScale; RectTransform rootRt; Vector3 rootScale;
    RectTransform[] bubbles = new RectTransform[28], smoke = new RectTransform[6];   // embers and smoke
    Vector2[] ePos = new Vector2[28], eVel = new Vector2[28]; float[] eLife = new float[28], eMax = new float[28], eSize = new float[28]; bool burst;
    static readonly Color Molten = new Color(1f, .52f, .18f), Ember = new Color(1f, .85f, .45f), DeepRed = new Color(.62f, .1f, .04f);
    // GTA-style opening: sunset sky + comic panels of the kitchen slamming in during the build-up, then the logo
    CanvasGroup collage; Image sky, flash, gamesBox; RectTransform[] panels, art; Vector2[] panelHome, panelFrom; float[] panelAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetFlag() { shown = false; Playing = false; }   // works even with "Enter Play Mode Options" (no domain reload)

    static StudioIntro me;
    readonly System.Collections.Generic.List<GameObject> held = new System.Collections.Generic.List<GameObject>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()   // runs before the first scene exists: the logo is on screen from the very first frame
    {
        if (shown) return; shown = true;
        Debug.Log("Studio Intro: playing before the first scene starts");
        var go = new GameObject("Studio Intro"); DontDestroyOnLoad(go);
        me = go.AddComponent<StudioIntro>();
        Playing = true; me.oldScale = Time.timeScale; Time.timeScale = 0f; AudioListener.pause = true;
        me.Build();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void HoldScene() { if (me) me.Hold(); }   // the menu loads in the background, then waits switched off until the intro ends

    void Hold()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            foreach (var r in SceneManager.GetSceneAt(i).GetRootGameObjects())
                if (r.activeSelf) { r.SetActive(false); held.Add(r); }
    }

    IEnumerator Start()
    {
        Hold();
        yield return null;
        Hold();   // catch anything added on the first frame (HUD, sky)
        try { Resources.LoadAll(""); Shader.WarmupAllShaders(); }   // preload shared art and compile shaders while the logo shows
        catch (System.Exception e) { Debug.LogWarning("Studio Intro preload: " + e.Message); }

        // black screen + kitchen sounds, build-up, microwave beeps, BOOM, then the logo. Picture follows the sound's clock.
        sfx.Play(); if (voices.clip) voices.Play(); all.alpha = 1f;
        for (float t = 0f; t < length; t = sfx.isPlaying ? Mathf.Max(t, sfx.time) : t + Time.unscaledDeltaTime)
        {
            float b = t - Boom;
            if (b < 0f) { Collage(t, Time.unscaledDeltaTime); if (SkipHeld()) break; yield return null; continue; }   // the build-up: art panels slam in
            Collage(t, Time.unscaledDeltaTime);

            all.alpha = Mathf.Clamp01((length - t) / .8f);                                                    // gentle fade at the very end
            Reveal(b, Time.unscaledDeltaTime);
            if (gamesBox) gamesBox.color = new Color(1f, .27f, .5f, sub.alpha);   // "GAMES" sits in a hot-pink tag, GTA style
            if (SkipHeld()) break;                                                                            // held to skip
            yield return null;
        }
        skipIn?.Dispose();
        Hold();
        Time.timeScale = oldScale; AudioListener.pause = false; Playing = false;
        DestroyImmediate(view.GetComponent<AudioListener>());
        foreach (var r in held) if (r) r.SetActive(true);   // now the menu starts for real
        Destroy(view.gameObject); Destroy(gameObject);
    }

    // ---- the reveal: everything lands red-hot like freshly forged metal, then cools to bone white
    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
    static float Back(float x) { x = Mathf.Clamp01(x) - 1f; return 1f + 2.70158f * x * x * x + 1.70158f * x * x; }   // overshoot, then settle

    void Reveal(float b, float dt)
    {
        float heat = 1f - Smooth(.3f, 2.8f, b);                                                            // 1 = molten, 0 = cooled

        // slow push-in on the whole logo (subtle, comfortable in VR)
        rootRt.localScale = rootScale * (1f + .035f * Smooth(0f, length - Boom, b));

        // warm blast light behind, breathing down as things cool
        glowBg.color = new Color(liquid.r, liquid.g, liquid.b, .5f * Smooth(0f, .3f, b) * (.35f + .65f * heat));

        // hat: drops in heavy, wobbles on a damped spring, glows molten and cools from the top down
        var hr = hatImg.rectTransform;
        hr.anchoredPosition = new Vector2(0f, 110f + 70f * Mathf.Exp(-b * 9f) * Mathf.Cos(b * 18f));
        hr.localRotation = Quaternion.Euler(0, 0, -9f - 14f * Mathf.Exp(-b * 7f) * Mathf.Cos(b * 14f));
        hr.localScale = Vector3.one * (1f - .15f * Mathf.Exp(-b * 8f));
        var hc = Color.Lerp(glass, Molten, heat); hc.a = Mathf.Clamp01(b / .12f); hatImg.color = hc;
        fill.fillAmount = heat; fill.color = new Color(1f, .35f, .08f, .55f * heat);

        // smoke rolls up and spreads
        for (int i = 0; i < smoke.Length; i++)
        {
            float life = Mathf.Clamp01((b - i * .12f) / 3.2f);
            smoke[i].anchoredPosition = new Vector2((i - 2.5f) * 40f + Mathf.Sin(i * 3.1f + b * .6f) * 30f, 120f + life * 150f);
            smoke[i].sizeDelta = Vector2.one * Mathf.Lerp(180f, 620f, Mathf.Sqrt(life));
            smoke[i].GetComponent<Image>().color = new Color(.55f, .5f, .46f, .11f * Smooth(0f, .15f, life) * (1f - life));
        }

        Embers(b, dt);

        // SOUS CHEF: letters drop in one by one, land hot, then cool
        word.alpha = 1f;
        Letters(word, (i, n) =>
        {
            float t0 = .45f + i * .055f, k = Mathf.Clamp01((b - t0) / .35f), cool = Smooth(t0 + .3f, t0 + 1.7f, b);
            var c = Color.Lerp(Molten, glass, cool); c.a = Mathf.Clamp01(k * 3f);
            float shimmer = Mathf.Sin(b * 6f + i) * 1.5f * (1f - cool);                                     // heat haze wobble while hot
            return (new Vector2(0f, 80f * (1f - Back(k)) + shimmer), Mathf.Lerp(1.35f, 1f, Back(k)), c);
        });

        // underline burns outward from the middle with glowing tips, then cools to deep red
        float u = Smooth(1.0f, 1.45f, b);
        bar.rectTransform.localScale = new Vector3(u, 1f, 1f);
        bar.color = Color.Lerp(Molten, DeepRed, Smooth(1.4f, 2.8f, b)) * new Color(1, 1, 1, u > 0f ? 1f : 0f);
        float tipA = Mathf.Clamp01(u * 5f) * (1f - Smooth(1.45f, 1.9f, b));
        tipL.rectTransform.anchoredPosition = new Vector2(-380f * u, -185f); tipR.rectTransform.anchoredPosition = new Vector2(380f * u, -185f);
        tipL.color = tipR.color = new Color(Ember.r, Ember.g, Ember.b, tipA);

        // GAMES settles in, WE KEEP IT COOKIN' rises in letter by letter
        float g = Smooth(1.3f, 1.8f, b); sub.alpha = g; sub.characterSpacing = Mathf.Lerp(60f, 30f, g);
        tag.maxVisibleCharacters = 99; tag.alpha = 1f;
        Letters(tag, (i, n) =>
        {
            float k = Mathf.Clamp01((b - 1.9f - i * .035f) / .25f);
            return (new Vector2(0f, -12f * (1f - k)), 1f, new Color(1f, 1f, 1f, .85f * k));
        });
    }

    void Embers(float b, float dt)
    {
        if (!burst)   // the blast: sparks fly out of the hat
        {
            burst = true;
            for (int i = 0; i < bubbles.Length; i++)
            {
                float ang = Mathf.Lerp(15f, 165f, Random.value) * Mathf.Deg2Rad;
                ePos[i] = new Vector2(Random.Range(-40f, 40f), 120f); eVel[i] = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Random.Range(250f, 650f);
                eLife[i] = 0f; eMax[i] = Random.Range(1.2f, 2.4f); eSize[i] = Random.Range(10f, 24f);
            }
        }
        for (int i = 0; i < bubbles.Length; i++)
        {
            eLife[i] += dt;
            if (eLife[i] > eMax[i] && b < length - Boom - 1.5f)   // afterwards: lazy sparks drifting up off the hot hat
            {
                ePos[i] = new Vector2(Random.Range(-90f, 90f), Random.Range(140f, 200f)); eVel[i] = new Vector2(Random.Range(-20f, 20f), Random.Range(40f, 90f));
                eLife[i] = 0f; eMax[i] = Random.Range(1.5f, 2.6f); eSize[i] = Random.Range(6f, 14f);
            }
            eVel[i] *= Mathf.Exp(-1.8f * dt); eVel[i].y += 60f * dt;                                        // drag + heat rising
            ePos[i] += eVel[i] * dt + new Vector2(Mathf.Sin(b * 2.3f + i) * 12f * dt, 0f);
            float h = 1f - Mathf.Clamp01(eLife[i] / eMax[i]), flicker = .78f + .22f * Mathf.Sin(b * 9f + i * 1.7f);   // slow, gentle flicker
            var c = Color.Lerp(DeepRed, Ember, Mathf.Pow(h, 1.5f)); c.a = Mathf.Pow(h, .8f) * flicker;
            bubbles[i].anchoredPosition = ePos[i]; bubbles[i].sizeDelta = Vector2.one * eSize[i] * (.5f + .5f * h);
            bubbles[i].GetComponent<Image>().color = c;
        }
    }

    // move, scale and colour each letter of a TextMeshPro text on its own
    static void Letters(TextMeshProUGUI tx, System.Func<int, int, (Vector2 offset, float scale, Color color)> f)
    {
        tx.ForceMeshUpdate();
        var info = tx.textInfo; int n = info.characterCount;
        for (int i = 0; i < n; i++)
        {
            var ch = info.characterInfo[i]; if (!ch.isVisible) continue;
            var (off, sc, col) = f(i, n);
            var mesh = info.meshInfo[ch.materialReferenceIndex]; int v = ch.vertexIndex;
            Vector3 mid = (mesh.vertices[v] + mesh.vertices[v + 2]) * .5f; Color32 c32 = col;
            for (int k = 0; k < 4; k++) { mesh.vertices[v + k] = mid + (mesh.vertices[v + k] - mid) * sc + (Vector3)off; mesh.colors32[v + k] = c32; }
        }
        tx.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
    }


    // Hold Space, Cross / A on a controller, or A on the Quest's right controller to skip (a tap won't skip by accident)
    const float SkipTime = .8f;
    bool SkipHeld()
    {
        if (skipIn == null)
        {
            skipIn = new UnityEngine.InputSystem.InputAction("Skip Intro", UnityEngine.InputSystem.InputActionType.Button);
            UnityEngine.InputSystem.InputActionSetupExtensions.AddBinding(skipIn, "<Keyboard>/space"); UnityEngine.InputSystem.InputActionSetupExtensions.AddBinding(skipIn, "<Gamepad>/buttonSouth");
            UnityEngine.InputSystem.InputActionSetupExtensions.AddBinding(skipIn, "<XRController>{RightHand}/primaryButton"); UnityEngine.InputSystem.InputActionSetupExtensions.AddBinding(skipIn, "<XRController>{RightHand}/{PrimaryButton}");
            skipIn.Enable();
        }
        bool held = skipIn.IsPressed();
        skipHold = held ? skipHold + Time.unscaledDeltaTime : Mathf.Max(0f, skipHold - Time.unscaledDeltaTime * 2f);
        float f = Mathf.Clamp01(skipHold / SkipTime);
        if (skipText)
        {
            skipText.text = SkipLabel();
            skipText.alpha = Mathf.MoveTowards(skipText.alpha, held || f > 0f ? 1f : .55f, Time.unscaledDeltaTime * 3f);   // quiet until you press, then bright
            skipBar.rectTransform.sizeDelta = new Vector2(220f * f, 4f); skipBar.color = new Color(1f, .85f, .45f, f > 0f ? .95f : 0f);
        }
        return f >= 1f;
    }
    static string SkipLabel()
    {
        if (UnityEngine.XR.XRSettings.isDeviceActive) return "Hold  A  to skip";
        var pad = UnityEngine.InputSystem.Gamepad.current;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        bool padRecent = pad != null && (kb == null || pad.lastUpdateTime >= kb.lastUpdateTime);
        if (padRecent) return pad is UnityEngine.InputSystem.DualShock.DualShockGamepad ? "Hold  CROSS  to skip" : "Hold  A  to skip";
        return "Hold  SPACE  to skip";
    }

    void Build()
    {
        // a black camera drawn last covers the menu; it only sees the intro's layer
        view = new GameObject("Intro Camera").AddComponent<Camera>(); view.transform.SetParent(transform, false); view.gameObject.AddComponent<AudioListener>();   // the scene's own ears are switched off for now
        view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = Color.black; view.cullingMask = 1 << Layer;
        view.depth = 100f; view.nearClipPlane = .05f;
        var head = view.gameObject.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();   // in the headset the logo stays put in the world (comfortable)
        head.trackingType = UnityEngine.InputSystem.XR.TrackedPoseDriver.TrackingType.RotationOnly;   // look around; height stays fixed
        head.rotationInput = new UnityEngine.InputSystem.InputActionProperty(new UnityEngine.InputSystem.InputAction("Head Rot", binding: "<XRHMD>/centerEyeRotation"));
        head.rotationAction.Enable();
        transform.position = Vector3.up * 1.6f;   // eye height for desktop

        // world-space canvas 3 m ahead: shows on a monitor and in the headset alike
        var go = new GameObject("Intro", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        go.transform.SetParent(transform, false);
        var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.WorldSpace; c.worldCamera = view;
        var root = (RectTransform)go.transform; root.sizeDelta = new Vector2(1600, 900); root.localScale = Vector3.one * .00217f;
        root.localPosition = Vector3.forward * 3f; root.localRotation = Quaternion.identity;   // 3 m in front of where the player starts
        all = go.GetComponent<CanvasGroup>(); all.alpha = 0f;

        glowBg = Img(root, Glow(), Color.clear, new Vector2(0, 60), new Vector2(1000, 900));   // blast glow behind
        var hat = hatImg = Img(root, Hat(), Color.clear, new Vector2(0, 110), new Vector2(250, 230)); hat.rectTransform.localRotation = Quaternion.Euler(0, 0, -9f);   // hat cocked to the side
        fill = Img(hat.rectTransform, Hat(), liquid, Vector2.zero, new Vector2(250, 230));
        fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Vertical; fill.fillAmount = 0f; fill.color = Color.clear;
        for (int i = 0; i < smoke.Length; i++) { smoke[i] = Img(root, Glow(), Color.clear, new Vector2(0, 110), Vector2.one * 200f).rectTransform; smoke[i].SetSiblingIndex(1); }   // smoke behind the hat
        for (int i = 0; i < bubbles.Length; i++) bubbles[i] = Img(root, Glow(), Color.clear, Vector2.zero, Vector2.one * 16f).rectTransform;

        word = Text(root, "SOUS CHEF", 120, glass, new Vector2(0, -110)); word.fontStyle = FontStyles.Bold | FontStyles.Italic;
        bar = Img(root, null, Color.clear, new Vector2(0, -185), new Vector2(760, 8));   // red underline
        sub = Text(root, "GAMES", 30, accent, new Vector2(0, -225)); sub.fontStyle = FontStyles.Bold;
        tag = Text(root, "WE KEEP IT COOKIN'", 34, new Color(1f, 1f, 1f, .85f), new Vector2(0, -330)); tag.fontStyle = FontStyles.Italic; tag.characterSpacing = 12f; tag.maxVisibleCharacters = 0;
        tipL = Img(root, Glow(), Color.clear, new Vector2(0, -185), new Vector2(46, 46)); tipR = Img(root, Glow(), Color.clear, new Vector2(0, -185), new Vector2(46, 46));   // burning tips of the underline
        skipText = Text(root, "", 26, new Color(1f, 1f, 1f, .9f), new Vector2(0, -410)); skipText.characterSpacing = 6f;   // "Hold Space to skip", low and quiet
        var track = Img(root, null, new Color(1f, 1f, 1f, .12f), new Vector2(0, -440), new Vector2(220, 4));
        skipBar = Img(track.rectTransform, null, Color.clear, Vector2.zero, new Vector2(0, 4));
        skipBar.rectTransform.anchorMin = skipBar.rectTransform.anchorMax = skipBar.rectTransform.pivot = new Vector2(0f, .5f);   // grows left to right
        BuildCollage(root);
        rootRt = root; rootScale = root.localScale;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;

        sfx = gameObject.AddComponent<AudioSource>(); sfx.clip = Kitchen(); sfx.volume = .8f; sfx.ignoreListenerPause = true;
        voices = gameObject.AddComponent<AudioSource>(); voices.clip = Resources.Load<AudioClip>("IntroKitchenVoices"); voices.volume = .9f; voices.ignoreListenerPause = true;   // cooks yelling orders (Assets/Resources/IntroKitchenVoices.ogg)
    }

    static Image Img(Transform parent, Sprite s, Color c, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject("Image", typeof(RectTransform)).GetComponent<RectTransform>(); rt.SetParent(parent, false);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        var i = rt.gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; return i;
    }
    static TextMeshProUGUI Text(Transform parent, string s, float size, Color c, Vector2 pos)
    {
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>(); t.transform.SetParent(parent, false);
        t.rectTransform.anchoredPosition = pos; t.rectTransform.sizeDelta = new Vector2(1400, 120);
        t.text = s; t.fontSize = size; t.color = c; t.alignment = TextAlignmentOptions.Center; t.alpha = 0f; return t;
    }

    // ---- GTA-style collage (all drawn in code)
    static readonly string[] Tags = { "PREP", "SEAR", "SIMMER", "CHOP", "SERVE" };
    static readonly Color[] Tops = { new Color(1f, .35f, .55f), new Color(1f, .55f, .15f), new Color(.45f, .3f, 1f), new Color(.15f, .75f, .9f), new Color(1f, .8f, .25f) };
    static readonly Color[] Bottoms = { new Color(.35f, .05f, .3f), new Color(.6f, .1f, .05f), new Color(.1f, .05f, .3f), new Color(.05f, .2f, .35f), new Color(.55f, .2f, .05f) };

    void BuildCollage(RectTransform root)
    {
        var cg = new GameObject("Collage", typeof(RectTransform), typeof(CanvasGroup)); cg.transform.SetParent(root, false); cg.transform.SetAsFirstSibling();
        var crt = (RectTransform)cg.transform; crt.sizeDelta = root.sizeDelta; collage = cg.GetComponent<CanvasGroup>(); collage.alpha = 1f;
        sky = Img(crt, Gradient(new Color(.95f, .3f, .45f), new Color(.12f, .04f, .22f)), Color.clear, Vector2.zero, new Vector2(1700, 1000));   // sunset
        // panel layout: like cover art, a few big frames overlapping at slight angles
        Vector2[] pos = { new Vector2(-470, 170), new Vector2(330, 210), new Vector2(-180, -170), new Vector2(520, -190), new Vector2(60, 40) };
        Vector2[] size = { new Vector2(560, 380), new Vector2(620, 340), new Vector2(520, 360), new Vector2(460, 380), new Vector2(430, 300) };
        float[] tilt = { 4f, -3f, -5f, 3f, -2f };
        System.Func<Sprite>[] shapes = { Hat, Knife, Pan, Pot, Cleaver };
        int n = pos.Length; panels = new RectTransform[n]; art = new RectTransform[n]; panelHome = pos; panelFrom = new Vector2[n]; panelAt = new float[n];
        for (int i = 0; i < n; i++)
        {
            var frame = Img(crt, null, Color.white, pos[i], size[i] + new Vector2(16, 16));                       // thick white border
            frame.rectTransform.localRotation = Quaternion.Euler(0, 0, tilt[i]); frame.gameObject.AddComponent<RectMask2D>();
            var inner = Img(frame.rectTransform, Gradient(Tops[i], Bottoms[i]), Color.white, Vector2.zero, size[i]);
            inner.gameObject.AddComponent<RectMask2D>();
            var a = Img(inner.rectTransform, shapes[i](), new Color(.05f, .02f, .08f, .92f), new Vector2(size[i].x * .12f, -size[i].y * .05f), Vector2.one * size[i].y * .95f);   // the silhouette
            var dots = Img(inner.rectTransform, Halftone(), new Color(0f, 0f, 0f, .22f), Vector2.zero, size[i] * 1.2f); dots.type = Image.Type.Tiled;   // comic print dots
            var tagBox = Img(inner.rectTransform, null, Color.black, new Vector2(-size[i].x * .5f + 95f, -size[i].y * .5f + 38f), new Vector2(170, 48));
            var tagText = Text(tagBox.rectTransform, Tags[i], 34, Color.white, Vector2.zero); tagText.alpha = 1f; tagText.fontStyle = FontStyles.Bold | FontStyles.Italic; tagText.rectTransform.sizeDelta = new Vector2(170, 48);
            panels[i] = frame.rectTransform; art[i] = a.rectTransform;
            var dir = (pos[i].x < 0 ? Vector2.left : Vector2.right) * 1300f + Vector2.up * (i % 2 == 0 ? 220f : -220f);
            panelFrom[i] = pos[i] + dir; panelAt[i] = .35f + i * .95f;
            frame.rectTransform.anchoredPosition = panelFrom[i];
        }
        flash = Img(crt, null, Color.clear, Vector2.zero, new Vector2(1700, 1000));
        // "GAMES" in a tilted pink tag under the wordmark
        gamesBox = Img(root, null, Color.clear, sub.rectTransform.anchoredPosition, new Vector2(230, 56));
        gamesBox.rectTransform.localRotation = Quaternion.Euler(0, 0, -4f); gamesBox.transform.SetSiblingIndex(sub.transform.GetSiblingIndex());
        sub.color = Color.white;
    }

    void Collage(float t, float dt)
    {
        if (!collage) return;
        float b = t - Boom;
        sky.color = new Color(1f, 1f, 1f, Smooth(0f, .6f, t));
        for (int i = 0; i < panels.Length; i++)
        {
            float k = Mathf.Clamp01((t - panelAt[i]) / .45f);
            panels[i].anchoredPosition = Vector2.LerpUnclamped(panelFrom[i], panelHome[i], Back(k));          // slam in, small overshoot
            art[i].localScale = Vector3.one * (1f + .08f * Mathf.Clamp01((t - panelAt[i]) / 5f));            // slow push-in on the art
            art[i].anchoredPosition += Vector2.right * dt * 6f;
        }
        if (b >= 0f)   // the BOOM: white flash, the collage burns away, the logo takes over
        {
            flash.color = new Color(1f, .95f, .85f, 1f - Smooth(0f, .5f, b));
            collage.alpha = 1f - Smooth(.05f, .35f, b);
            if (collage.alpha <= 0f) { collage.gameObject.SetActive(false); collage = null; }
        }
    }

    static Sprite Gradient(Color top, Color bottom)
    {
        var tex = new Texture2D(2, 64) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++) { var c = Color.Lerp(bottom, top, y / 63f); tex.SetPixel(0, y, c); tex.SetPixel(1, y, c); }
        tex.Apply(); return Sprite.Create(tex, new Rect(0, 0, 2, 64), new Vector2(.5f, .5f));
    }
    static Sprite Halftone() => Shape(16, (u, v) => Mathf.Clamp01((.55f - Mathf.Sqrt(u * u + v * v)) * 8f));
    static Sprite Knife() => Shape(128, (u, v) => { float blade = (v > -.15f && v < .18f && u > -.2f && u < .9f && v < .18f - (u - .2f) * .25f * Mathf.Max(0f, u - .2f) * 3f) ? 1f : 0f; float handle = (v > -.12f && v < .1f && u > -.85f && u < -.2f) ? 1f : 0f; return Mathf.Max(blade, handle); });
    static Sprite Pan() => Shape(128, (u, v) =>
    {
        float pan = (Mathf.Abs(u + .1f) < .5f && v > -.45f && v < -.25f) ? 1f : 0f, handle = (u > .4f && u < .95f && v > -.36f && v < -.28f) ? 1f : 0f;
        float flame = 0f; for (int f = -2; f <= 2; f++) { float x = u + .1f - f * .17f, y = v + .2f; float h = .35f + .15f * Mathf.Cos(f * 1.7f); if (y > 0f && y < h && Mathf.Abs(x) < .09f * (1f - y / h) + .02f) flame = 1f; }
        return Mathf.Max(Mathf.Max(pan, handle), flame);
    });
    static Sprite Pot() => Shape(128, (u, v) =>
    {
        float pot = (Mathf.Abs(u) < .5f && v > -.7f && v < .0f) ? 1f : 0f, rim = (Mathf.Abs(u) < .6f && v >= .0f && v < .08f) ? 1f : 0f;
        float steam = 0f; for (int s = -1; s <= 1; s++) { float x = u - s * .25f - .06f * Mathf.Sin(v * 12f + s); if (v > .15f && v < .85f && Mathf.Abs(x) < .035f) steam = 1f; }
        return Mathf.Max(Mathf.Max(pot, rim), steam);
    });
    static Sprite Cleaver() => Shape(128, (u, v) =>
    {
        float blade = (u > -.35f && u < .55f && v > -.1f && v < .45f) && !((u - .35f) * (u - .35f) + (v - .3f) * (v - .3f) < .006f) ? 1f : 0f;   // with the hanging hole
        float handle = (u > -.85f && u < -.35f && v > .05f && v < .22f) ? 1f : 0f; return Mathf.Max(blade, handle);
    });

    // ---- drawn shapes and sound (no asset files)
    static Sprite Hat() => Shape(128, (u, v) =>   // chef's toque: puffy top + band, with a thin line between them
    {
        System.Func<float, float, float, float> C = (x, y, r) => r - Mathf.Sqrt((u - x) * (u - x) + (v - y) * (v - y));
        float top = Mathf.Max(Mathf.Max(C(0f, .25f, .42f), Mathf.Max(C(-.42f, .05f, .34f), C(.42f, .05f, .34f))), Mathf.Max(C(-.22f, .48f, .3f), C(.22f, .48f, .3f)));
        bool puff = top > 0f && v > -.42f, band = Mathf.Abs(u) < .42f && v <= -.48f && v >= -.9f;
        return puff || band ? 1f : 0f;
    });
    static Sprite Glow() => Shape(64, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 2f));
    static Sprite Shape(int n, System.Func<float, float, float> a)
    {
        var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) tex.SetPixel(x, y, new Color(1, 1, 1, a((x + .5f) / n * 2f - 1f, (y + .5f) / n * 2f - 1f)));
        tex.Apply(); return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }
    static AudioClip Kitchen()   // made in code: a busy kitchen getting louder (clanking, chopping, sizzle; the voices are a separate clip), microwave beeps, explosion, glass, popcorn
    {
        const int rate = 32000; var d = new float[(int)(rate * 9f)]; var rng = new System.Random(3);
        float lp = 0f, r1 = 0f, r2 = 0f;
        var chops = new System.Collections.Generic.List<float>();
        for (float c = .25f, gap = .5f; c < 4.5f; c += gap, gap = Mathf.Max(.11f, gap * .9f)) chops.Add(c);   // chopping speeds up
        float[] beeps = { 4.7f, 4.95f, 5.2f };
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)rate, n = (float)rng.NextDouble() * 2f - 1f, x = 0f;
            lp += (n - lp) * .3f; float hiss = n - lp;
            if (t < 4.6f)   // kitchen (stops dead right before the beeps)
            {
                x += hiss * (.05f + .08f * t / 4.6f) * (.7f + .3f * Mathf.Sin(t * 23f));                          // sizzling pan, getting louder
                foreach (var c in chops) { float k = t - c; if (k >= 0f && k < .12f) x += (Mathf.Sin(2f * Mathf.PI * 170f * k) * .5f + lp * .6f) * Mathf.Exp(-k * 55f) * .5f + Mathf.Sin(2f * Mathf.PI * 950f * k) * Mathf.Exp(-k * 90f) * .15f; }   // knife on board
            }
            foreach (var bp in beeps) { float k = t - bp; if (k >= 0f && k < .14f) x += (Mathf.Sin(2f * Mathf.PI * 1950f * k) + .25f * Mathf.Sin(2f * Mathf.PI * 5850f * k)) * Mathf.Clamp01(k * 300f) * Mathf.Clamp01((.14f - k) * 300f) * .22f; }   // BEEP BEEP BEEP
            float b = t - Boom;
            if (b >= 0f)   // explosion: sharp crack, deep boom that drops in pitch, dark rolling rumble
            {
                x += n * Mathf.Exp(-b * 120f) * .7f;
                x += Mathf.Sin(2f * Mathf.PI * (68f * b - 14f * b * b)) * Mathf.Exp(-b * 2.6f) * Mathf.Clamp01(b * 800f) * .75f;
                r1 += (n - r1) * .06f; r2 += (r1 - r2) * .06f;
                x += r2 * Mathf.Exp(-b * 1.2f) * 5f;
            }
            d[i] = Mathf.Clamp(x, -1f, 1f);
        }
        int kEnd = (int)(4.6f * rate);   // the kitchen cuts out here
        for (int e = 0; e < 55; e++)   // clanking: spoons, knives, pots and pans hitting things, busier and busier
        {
            float when = 4.5f * Mathf.Sqrt((float)rng.NextDouble()), kind = (float)rng.NextDouble(), lo, hi, dec, amp, scrape = 0f;
            int hits;
            if (kind < .4f) { lo = 1200f; hi = 5200f; dec = 70f; amp = .05f; hits = 1 + rng.Next(3); }            // spoon / knife clatter
            else if (kind < .7f) { lo = 350f; hi = 2400f; dec = 26f; amp = .07f; hits = 1 + rng.Next(2); }        // pot or pan bang
            else if (kind < .88f) { lo = 600f; hi = 3600f; dec = 45f; amp = .05f; hits = 2 + rng.Next(3); }       // tray / lid rattle
            else { lo = 900f; hi = 4000f; dec = 60f; amp = .035f; hits = 1; scrape = .18f + .15f * (float)rng.NextDouble(); }   // spatula scraping a pan
            float loud = amp * (.5f + .5f * when / 4.5f);
            var fr = new float[8]; var dc = new float[8];
            for (int m = 0; m < 8; m++) { fr[m] = lo + (hi - lo) * Mathf.Pow((float)rng.NextDouble(), 1.6f); dc[m] = dec * (.6f + .9f * (float)rng.NextDouble()); }   // uneven, clashing tones = metal, not a bell
            float ht = 0f;
            for (int h = 0; h < hits; h++, ht += .025f + .05f * (float)rng.NextDouble())
            {
                int st = (int)((when + ht) * rate); float g = loud * (h == 0 ? 1f : .45f + .4f * (float)rng.NextDouble()), plp = 0f;
                for (int i = 0; i < rate / 3 && st + i < kEnd; i++)
                {
                    float k = i / (float)rate, n = (float)rng.NextDouble() * 2f - 1f, x = 0f;
                    for (int m = 0; m < 8; m++) x += Mathf.Sin(2f * Mathf.PI * fr[m] * k + m) * Mathf.Exp(-k * dc[m]);
                    x *= .25f;
                    plp += (n - plp) * .5f; x += (n - plp) * Mathf.Exp(-k * 400f) * 1.2f;                          // the hard "tick" of contact
                    if (scrape > 0f && k < scrape) x += (n - plp) * (.6f + .4f * Mathf.Sin(k * 180f)) * Mathf.Sin(Mathf.PI * k / scrape) * .9f;   // scraping
                    d[st + i] += x * g * Mathf.Clamp01(k * 3000f);
                }
            }
        }

        int at = (int)(Boom * rate);
        System.Func<double> R = rng.NextDouble;
        for (int i = (int)(.02f * rate); i < rate / 2 && at + i < d.Length; i++)   // glass shatters: bright burst (noise flipped every sample = only the high end)
        { float n = (float)R() * 2f - 1f, k = i / (float)rate; d[at + i] += n * Mathf.Exp(-(k - .02f) * 11f) * .22f * ((i & 1) == 0 ? 1f : -1f); }
        for (int s = 0; s < 90; s++)   // ...then shards tinkling down, thick at first, then the last few bits
        {
            float when = .03f + 1.4f * Mathf.Pow((float)R(), 2.2f), f = 2600f + (float)R() * 5200f, dec = 22f + (float)R() * 30f, amp = .03f + .07f * (1f - when / 1.45f);
            int st = at + (int)(when * rate);
            for (int i = 0; i < rate / 4 && st + i < d.Length; i++) { float k = i / (float)rate; d[st + i] += (Mathf.Sin(2f * Mathf.PI * f * k) + .5f * Mathf.Sin(2f * Mathf.PI * f * 1.53f * k)) * Mathf.Exp(-k * dec) * amp; }
        }
        for (int p = 0; p < 48; p++)   // popcorn popping: slow start, a flurry, then a few stragglers
        {
            float when = 1.0f + 2.3f * ((float)R() + (float)R() + (float)R()) / 3f, f = 380f + (float)R() * 300f, amp = .18f + .22f * (float)R();
            int st = at + (int)(when * rate); float plp = 0f;
            for (int i = 0; i < rate / 20 && st + i < d.Length; i++)
            {
                float k = i / (float)rate, n = (float)R() * 2f - 1f; plp += (n - plp) * .35f;
                d[st + i] += (Mathf.Sin(2f * Mathf.PI * f * k * (1f - k * 6f)) * .7f + plp * .8f) * Mathf.Exp(-k * 130f) * amp + n * Mathf.Exp(-k * 900f) * amp * .5f;
            }
        }
        for (int i = 0; i < d.Length; i++) d[i] = Mathf.Clamp(d[i], -1f, 1f);
        var clip = AudioClip.Create("Sous Chef kitchen", d.Length, 1, rate, false); clip.SetData(d, 0); return clip;
    }

#if UNITY_EDITOR
    // the older version made Play always start from a "Studio Intro" scene; undo that
    [UnityEditor.InitializeOnLoadMethod] static void ClearOldStartScene() => UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene = null;
#endif
}