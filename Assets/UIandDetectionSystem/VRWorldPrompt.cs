using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// VR: a small label that floats just above the thing you can use ("Trigger  Talk to Tomas"), facing you,
/// instead of a line of text stuck in the corner of the HUD. Call Show every frame while it applies; it fades out
/// by itself when you stop. It keeps the same size in your eyes at any distance and is never hidden by walls.
public sealed class VRWorldPrompt : MonoBehaviour
{
    static VRWorldPrompt inst;
    static int shownFrame = -10;
    static Vector3 target;
    static string message;

    /// Show the prompt above this object for this frame. {Words} in braces are drawn in gold.
    public static void Show(Component over, string text)
    {
        if (!over) return;
        if (!inst) inst = new GameObject("VR World Prompt").AddComponent<VRWorldPrompt>();
        shownFrame = Time.frameCount;
        target = Above(over);
        message = text;
    }

    // Just above the object's top, but kept at or a little under eye height: you never look far up or down to read it,
    // and it stays clear of the HUD's hint panel, which sits above eye level.
    static Vector3 Above(Component c)
    {
        var b = new Bounds(c.transform.position, Vector3.zero); bool any = false;
        foreach (var r in c.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any) foreach (var col in c.GetComponentsInChildren<Collider>()) { if (!any) { b = col.bounds; any = true; } else b.Encapsulate(col.bounds); }
        var p = new Vector3(b.center.x, b.max.y + .18f, b.center.z);
        var cam = Camera.main;
        if (cam)
        {
            float eye = cam.transform.position.y;
            p.y = Mathf.Clamp(p.y, eye - .55f, eye - .08f);
        }
        return p;
    }

    RectTransform canvasRT;
    CanvasGroup group;
    TextMeshProUGUI label;
    string shown;

    void Awake()
    {
        DontDestroyOnLoad(gameObject);
        var go = new GameObject("Prompt Canvas", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        go.layer = 5;
        var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 640;
        canvasRT = (RectTransform)go.transform; canvasRT.sizeDelta = new Vector2(10, 10);
        group = go.AddComponent<CanvasGroup>(); group.alpha = 0f; group.blocksRaycasts = group.interactable = false;

        var overlay = new Material(Shader.Find("UI/Default")); overlay.SetFloat("unity_GUIZTestMode", 8f);   // drawn over walls, like the HUD

        var box = new GameObject("Box", typeof(RectTransform)).GetComponent<RectTransform>();
        box.SetParent(canvasRT, false); box.anchorMin = box.anchorMax = box.pivot = new Vector2(.5f, 0f);
        var bg = box.gameObject.AddComponent<Image>(); bg.color = new Color(.06f, .07f, .09f, .88f); bg.material = overlay; bg.raycastTarget = false;
        var layout = box.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.padding = new RectOffset(26, 26, 14, 14);
        layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        var fit = box.gameObject.AddComponent<ContentSizeFitter>(); fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var edge = new GameObject("Edge", typeof(RectTransform)).GetComponent<RectTransform>();
        edge.SetParent(box, false); edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        edge.anchorMin = new Vector2(0, 1); edge.anchorMax = Vector2.one; edge.pivot = new Vector2(.5f, 1f); edge.sizeDelta = new Vector2(0, 3);
        var eImg = edge.gameObject.AddComponent<Image>(); eImg.color = new Color(1f, .82f, .42f); eImg.material = overlay; eImg.raycastTarget = false;

        label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        label.transform.SetParent(box, false);
        if (ShardlightMenus.Instance && ShardlightMenus.Instance.font) label.font = ShardlightMenus.Instance.font;
        label.fontSize = 30; label.fontStyle = FontStyles.Bold; label.color = new Color(.97f, .94f, .87f);
        label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
        label.fontMaterial.SetFloat("unity_GUIZTestMode", 8f);
        label.outlineWidth = .15f; label.outlineColor = new Color32(0, 0, 0, 200);
    }

    void LateUpdate()
    {
        bool on = shownFrame >= Time.frameCount - 1 && !ShardlightMenus.IsOpen && Project.Forest.PlayerRuntimeMode.VRActive;
        group.alpha = Mathf.MoveTowards(group.alpha, on ? 1f : 0f, Time.unscaledDeltaTime * (on ? 6f : 8f));
        if (group.alpha <= 0f) return;
        if (on && message != shown) { shown = message; label.text = message.Replace("{", "<color=#FFD16B>").Replace("}", "</color>"); }
        var cam = Camera.main; if (!cam) return;
        var eye = cam.transform.position;
        float d = Mathf.Max(.3f, Vector3.Distance(eye, target));
        canvasRT.position = target;
        canvasRT.rotation = Quaternion.LookRotation(target - eye, Vector3.up);   // faces you, stays upright
        canvasRT.localScale = Vector3.one * (.0011f * d);                         // same size to the eye at any distance (text about 2 degrees tall)
    }

    void OnDestroy() { if (inst == this) inst = null; }
}
