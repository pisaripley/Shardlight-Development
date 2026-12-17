using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// Fail screens: DEAD (health ran out), CAPTURED (a golem carried you out), MISSION FAILED (left the area, broke a rule).
/// Starts by itself in every scene. Dead + Mission Failed freeze the world and wait for you to retry from the last
/// checkpoint; Captured is a banner over the golem's fade-out, then play carries on outside.
/// From code or a UnityEvent:  ShardlightFail.MissionFailed("You were seen by the watch");   ShardlightFail.Captured();
/// No flashing: everything eases in and out slowly.
public class ShardlightFail : MonoBehaviour
{
    public enum Kind { Dead, Captured, MissionFailed }
    public static bool Showing => me && me.showing;

    static ShardlightFail me;
    bool showing, vr; Canvas canvas; CanvasGroup group; Image shade, glow, crack; TextMeshProUGUI title, sub, prompt;
    InputAction retryIn; float lockout;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { if (me) return; var go = new GameObject("Fail Screen"); DontDestroyOnLoad(go); me = go.AddComponent<ShardlightFail>(); }

    // ---------------------------------------------------------------- calls
    public static void Dead(string why = "Your light went out.") => Get().Begin(Kind.Dead, why, true);
    public static void Captured(string why = "The guardian carried you out of the ruins.") => Get().Begin(Kind.Captured, why, false);
    public static void MissionFailed(string why = "You strayed from the mission.") => Get().Begin(Kind.MissionFailed, why, true);
    static ShardlightFail Get() { if (!me) Boot(); return me; }

    void Update()
    {
        // health ran out in a gameplay scene (the HUD only exists in gameplay scenes)
        if (!showing && ShardlightHUD.Instance && ShardlightHUD.Health <= 0f && Time.unscaledTime > lockout && !ShardlightCredits.Playing && !StudioIntro.Playing)
            Dead();
    }

    void Begin(Kind kind, string why, bool waitForRetry)
    {
        if (showing) return;
        StopAllCoroutines();
        StartCoroutine(Run(kind, why, waitForRetry));
    }

    IEnumerator Run(Kind kind, string why, bool waitForRetry)
    {
        showing = true;
        Build();
        Color col = kind == Kind.Dead ? new Color(.86f, .2f, .17f) : kind == Kind.Captured ? new Color(.78f, .85f, .95f) : new Color(1f, .64f, .26f);
        string word = kind == Kind.Dead ? "DEAD" : kind == Kind.Captured ? "CAPTURED" : "MISSION FAILED";
        title.text = word; title.color = col; sub.text = why; prompt.text = "";
        glow.color = new Color(col.r * .5f, col.g * .5f, col.b * .5f, 0f);
        crack.color = new Color(1f, .82f, .42f, 0f);
        Narrator.Say(word + ". " + why);

        float oldScale = Time.timeScale;
        if (waitForRetry) { Time.timeScale = 0f; Story.LockMovement(true); }
        if (vr && Camera.main) Place();

        // ease in: dark shade, then the word settles (wide letter spacing tightening), a gold crack draws under it
        for (float t = 0f; t < 2.2f; t += Time.unscaledDeltaTime)
        {
            float a = Mathf.SmoothStep(0f, 1f, t / .9f), w = Mathf.SmoothStep(0f, 1f, (t - .3f) / 1.1f), c = Mathf.SmoothStep(0f, 1f, (t - .8f) / .9f);
            group.alpha = 1f;
            shade.color = new Color(0f, 0f, 0f, .82f * a);
            glow.color = new Color(glow.color.r, glow.color.g, glow.color.b, .55f * a);
            title.alpha = w; title.characterSpacing = Mathf.Lerp(46f, 16f, w); title.transform.localScale = Vector3.one * Mathf.Lerp(1.08f, 1f, w);
            crack.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(0f, 860f, c), 3f); crack.color = new Color(1f, .82f, .42f, .9f * c);
            sub.alpha = Mathf.SmoothStep(0f, 1f, (t - 1.1f) / .8f);
            if (vr) Place();
            yield return null;
        }

        if (waitForRetry)
        {
            lockout = Time.unscaledTime + .4f;   // a held button from the moment you died doesn't skip straight past
            for (float t = 0f; ; t += Time.unscaledDeltaTime)
            {
                prompt.text = PromptText(); prompt.alpha = Mathf.SmoothStep(0f, 1f, t / .6f);
                if (vr) Place();
                if (Time.unscaledTime > lockout && (retryIn.WasPressedThisFrame() || (vr && QuestHands.Select))) break;
                yield return null;
            }
            // retry: back to the last checkpoint (or the chapter start), full health
            prompt.alpha = 0f;
            Time.timeScale = oldScale > 0f ? oldScale : 1f; Story.LockMovement(false);
            ShardlightHUD.Health = 1f; ShardlightHUD.Stamina = 1f;
            Story.Respawn();
            ShardlightHUD.PlayIntro();   // the HUD comes back in and the bars fill to your saved levels
            yield return new WaitForSecondsRealtime(.4f);   // the respawn fade covers the screen, then this lifts away underneath it
        }
        else
        {
            for (float t = 0f; t < 1.2f; t += Time.unscaledDeltaTime) { if (vr) Place(); yield return null; }   // read it during the golem's fade, then watch him shoo you off
        }

        for (float t = 0f; t < .7f; t += Time.unscaledDeltaTime) { group.alpha = 1f - Mathf.SmoothStep(0f, 1f, t / .7f); if (vr) Place(); yield return null; }
        group.alpha = 0f; canvas.enabled = false;
        lockout = Time.unscaledTime + 3f;   // give the respawned health a moment to register
        showing = false;
    }

    static string PromptText()
    {
        const string g = "<color=#FFD16B>", e = "</color>";
        if (UnityEngine.XR.XRSettings.isDeviceActive) return "Right thumb + middle or A to retry from checkpoint";
        if (ShardlightKeys.UsingGamepad) return g + (ShardlightKeys.PlayStation ? "Cross" : "A") + e + "   Retry from checkpoint";
        return g + "Enter" + e + "  or  " + g + "Space" + e + "   Retry from checkpoint";
    }

    // ---------------------------------------------------------------- building (once)
    void Build()
    {
        vr = UnityEngine.XR.XRSettings.isDeviceActive;
        if (retryIn == null)
        {
            retryIn = new InputAction("Retry", InputActionType.Button);
            retryIn.AddBinding("<Keyboard>/enter"); retryIn.AddBinding("<Keyboard>/space"); retryIn.AddBinding("<Gamepad>/buttonSouth");
            retryIn.AddBinding("<XRController>{RightHand}/{PrimaryButton}"); retryIn.AddBinding("<XRController>{RightHand}/{TriggerButton}");
            retryIn.Enable();
        }
        if (canvas) { canvas.enabled = true; return; }

        var go = new GameObject("Fail Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>(); group = go.GetComponent<CanvasGroup>(); group.alpha = 0f; group.blocksRaycasts = false;
        var root = (RectTransform)go.transform;
        Material over = null;
        if (vr)
        {   // in the headset: a panel 1.2 m ahead that follows your gaze gently, drawn over everything
            canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 32767;
            root.sizeDelta = new Vector2(1600, 900); root.localScale = Vector3.one * .0011f;
            over = new Material(Shader.Find("UI/Default")); over.SetFloat("unity_GUIZTestMode", 8f); over.renderQueue = 5000;
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32767;
            var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = .5f;
        }

        shade = Img(root, null, Color.clear, Vector2.zero, Vector2.zero, over); Stretch(shade.rectTransform, vr ? 1.6f : 1f);
        glow = Img(root, Glow(), Color.clear, new Vector2(0, 30), new Vector2(1500, 700), over);
        title = Text(root, 118, FontStyles.Bold, new Vector2(0, 60), over);
        crack = Img(root, null, Color.clear, new Vector2(0, -22), new Vector2(0, 3), over);
        sub = Text(root, 32, FontStyles.Italic, new Vector2(0, -80), over); sub.color = new Color(.97f, .94f, .87f);
        prompt = Text(root, 30, FontStyles.Bold, new Vector2(0, -230), over); prompt.color = new Color(.97f, .94f, .87f);
        canvas.enabled = true;
    }

    void Place()   // VR: keep the panel in front of your eyes (slow follow, so it doesn't swim)
    {
        var cam = Camera.main; if (!cam) return;
        var t = canvas.transform; float scale = Mathf.Max(.001f, Mathf.Abs(cam.transform.lossyScale.x));
        Vector3 want = cam.transform.position + cam.transform.forward * 1.2f * scale;
        t.position = Vector3.Lerp(t.position, want, t.position == Vector3.zero ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f));
        t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
        t.localScale = Vector3.one * .0011f * scale;
    }

    static void Stretch(RectTransform r, float over) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = new Vector2(1600f * (over - 1f), 900f * (over - 1f)); r.anchoredPosition = Vector2.zero; }
    static Image Img(Transform parent, Sprite s, Color c, Vector2 pos, Vector2 size, Material m)
    {
        var rt = new GameObject("Image", typeof(RectTransform)).GetComponent<RectTransform>(); rt.SetParent(parent, false);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        var i = rt.gameObject.AddComponent<Image>(); i.sprite = s; i.color = c; i.raycastTarget = false; if (m) i.material = m; return i;
    }
    static TextMeshProUGUI Text(Transform parent, float size, FontStyles style, Vector2 pos, Material m)
    {
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>(); t.transform.SetParent(parent, false);
        t.rectTransform.anchoredPosition = pos; t.rectTransform.sizeDelta = new Vector2(1500, size * 1.6f);
        t.fontSize = size; t.fontStyle = style; t.alignment = TextAlignmentOptions.Center; t.raycastTarget = false; t.alpha = 0f;
        t.outlineWidth = .2f; t.outlineColor = new Color32(0, 0, 0, 220);
        if (m) t.fontMaterial.SetFloat("unity_GUIZTestMode", 8f);
        return t;
    }
    static Sprite Glow()   // soft round light, made in code
    {
        const int n = 64; var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = (x + .5f) / n * 2f - 1f, v = (y + .5f) / n * 2f - 1f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 2f)));
        }
        tex.Apply(); return Sprite.Create(tex, new Rect(0, 0, n, n), Vector2.one * .5f);
    }
}