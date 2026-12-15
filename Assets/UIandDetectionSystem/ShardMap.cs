// The level map: a painted top-down view of each level (baked by Tools > Shard > Beautify > Bake Level Maps
// into Resources/Maps), shown two ways:
//   Minimap - under the radar in the HUD's bottom-left corner. It turns and scrolls with the radar, so the
//             blips (golems, shards) sit on the real ground around you.
//   World map - the whole level on parchment, with you (arrow), the shards still out there (gold) and the level's
//               name. Open/close: M, gamepad View/Back, or Pause > Map. In VR it appears on the HUD visor.
// A level with no baked map simply shows no map.
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public static class ShardMap
{
    public static bool IsOpen => full && full.gameObject.activeSelf;

    static Texture2D tex; static Vector2 centre; static float size; static string loadedFor;
    static RawImage mini; static RectTransform full, fullImage, arrow, objPin, objDot; static TextMeshProUGUI title;
    static readonly System.Collections.Generic.List<(RectTransform dot, Transform door)> doorDots = new System.Collections.Generic.List<(RectTransform, Transform)>();
    static readonly System.Collections.Generic.List<RectTransform> pins = new System.Collections.Generic.List<RectTransform>();

    static bool Load()
    {
        string scene = SceneManager.GetActiveScene().name;
        if (loadedFor == scene) return tex;
        loadedFor = scene; tex = null;
        var info = Resources.Load<TextAsset>("Maps/" + scene);
        var img = Resources.Load<Texture2D>("Maps/" + scene);
        if (!info || !img) return false;
        var f = info.text.Split(' ');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        centre = new Vector2(float.Parse(f[0], ci), float.Parse(f[1], ci)); size = float.Parse(f[2], ci);
        tex = img; return true;
    }

    // ------------------------------------------------------------------------------------- minimap (HUD radar)
    /// Called by the HUD when it builds the radar: the map goes under the blips.
    public static void AttachMinimap(RectTransform radarWorld)
    {
        mini = null;
        if (!Load()) return;
        var go = new GameObject("Minimap", typeof(RectTransform)); go.transform.SetParent(radarWorld, false); go.transform.SetAsFirstSibling();
        var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
        mini = go.AddComponent<RawImage>(); mini.texture = tex; mini.raycastTarget = false; mini.color = new Color(1f, 1f, 1f, .62f);
        objDot = Rect("Objective", radarWorld, new Vector2(.5f, .5f), Vector2.zero, new Vector2(16f, 16f));   // yellow diamond: where to go
        objDot.gameObject.AddComponent<Image>().color = ShardObjectiveMarker.Yellow; objDot.localRotation = Quaternion.Euler(0f, 0f, 45f);
        doorDots.Clear();
        foreach (var d in Object.FindObjectsByType<LocationDoor>(FindObjectsSortMode.None))   // blue squares: ways into other places
        {
            var dd = Rect("Door", radarWorld, new Vector2(.5f, .5f), Vector2.zero, new Vector2(13f, 13f));
            dd.gameObject.AddComponent<Image>().color = LocationDoor.Blue; doorDots.Add((dd, d.transform));
        }
    }

    /// Called by the HUD each frame with the radar's scale (UI pixels per metre).
    public static void UpdateMinimap(Vector3 viewer, float ppm)
    {
        if (!mini) return;
        mini.rectTransform.anchoredPosition = new Vector2(centre.x - viewer.x, centre.y - viewer.z) * ppm;
        mini.rectTransform.sizeDelta = Vector2.one * size * ppm;
        foreach (var (dot, door) in doorDots)
            if (dot && door) dot.anchoredPosition = Vector2.ClampMagnitude(new Vector2(door.position.x - viewer.x, door.position.z - viewer.z) * ppm, 108f);
        if (objDot)
        {
            var t = ShardObjectiveMarker.Target; objDot.gameObject.SetActive(t.HasValue);
            if (t.HasValue) { var d = new Vector2(t.Value.x - viewer.x, t.Value.z - viewer.z) * ppm; objDot.anchoredPosition = Vector2.ClampMagnitude(d, 108f); }   // far away: pinned to the rim, pointing the way
        }
    }

    // ------------------------------------------------------------------------------------- world map
    /// Called by the HUD once its canvas exists.
    public static void AttachWorldMap(RectTransform canvas, TMP_FontAsset font)
    {
        full = null; pins.Clear();
        if (!Load()) return;
        var root = Rect("World Map", canvas, new Vector2(.5f, .5f), Vector2.zero, new Vector2(860f, 940f));
        full = root;
        var shade = Rect("Shade", root, new Vector2(.5f, .5f), Vector2.zero, new Vector2(4000f, 4000f));
        shade.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, .55f);
        var parchment = Rect("Parchment", root, new Vector2(.5f, .5f), Vector2.zero, new Vector2(860f, 940f));
        parchment.gameObject.AddComponent<Image>().color = new Color(.86f, .78f, .62f, .97f);
        var border = Rect("Border", root, new Vector2(.5f, .5f), new Vector2(0f, -30f), new Vector2(804f, 804f));
        border.gameObject.AddComponent<Image>().color = new Color(.36f, .26f, .16f, 1f);
        fullImage = Rect("Map", root, new Vector2(.5f, .5f), new Vector2(0f, -30f), new Vector2(790f, 790f));
        var raw = fullImage.gameObject.AddComponent<RawImage>(); raw.texture = tex; raw.raycastTarget = false;

        title = Text(root, font, LevelTitle(), 36, new Color(.3f, .2f, .1f), new Vector2(0f, 425f), FontStyles.Bold);
        title.characterSpacing = 8;
        Text(root, font, "M / View: close", 18, new Color(.3f, .2f, .1f, .7f), new Vector2(0f, -448f), FontStyles.Normal);

        // the objective: a pulsing yellow diamond
        objPin = Rect("Objective", fullImage, new Vector2(.5f, .5f), Vector2.zero, new Vector2(30f, 30f));
        objPin.gameObject.AddComponent<Image>().color = ShardObjectiveMarker.Yellow; objPin.localRotation = Quaternion.Euler(0f, 0f, 45f);
        // you: a gold arrow
        arrow = Rect("You", fullImage, new Vector2(.5f, .5f), Vector2.zero, new Vector2(34f, 34f));
        arrow.gameObject.AddComponent<Image>().sprite = ArrowSprite();
        arrow.GetComponent<Image>().color = new Color(.85f, .2f, .12f);
        root.gameObject.SetActive(false);
    }

    public static void Toggle() { if (full) Show(!full.gameObject.activeSelf); }
    public static void Show(bool on)
    {
        if (!full) return;
        full.gameObject.SetActive(on);
        if (on) { RefreshPins(); ShardlightHUD.PlayChime(0); }
    }

    /// Called by the HUD every frame: keyboard / gamepad toggle and the "you are here" arrow.
    public static void Tick(Transform viewer)
    {
        var kb = UnityEngine.InputSystem.Keyboard.current; var pad = UnityEngine.InputSystem.Gamepad.current;
        if (full && !ShardlightMenus.IsOpen && ((kb != null && kb.mKey.wasPressedThisFrame) || (pad != null && pad.selectButton.wasPressedThisFrame))) Toggle();
        if (full && ShardlightMenus.IsOpen && IsOpen) Show(false);
        if (!IsOpen || !viewer) return;
        arrow.anchoredPosition = ToMap(viewer.position);
        if (objPin)
        {
            var t = ShardObjectiveMarker.Target; objPin.gameObject.SetActive(t.HasValue);
            if (t.HasValue) { objPin.anchoredPosition = ToMap(t.Value); objPin.localScale = Vector3.one * (1f + .15f * Mathf.Sin(Time.unscaledTime * 4f)); }
        }
        arrow.localRotation = Quaternion.Euler(0f, 0f, -viewer.eulerAngles.y);
    }

    static Vector2 ToMap(Vector3 w) => new Vector2(w.x - centre.x, w.z - centre.y) / size * fullImage.sizeDelta.x;

    // shards still waiting in this level: gold diamonds
    static void RefreshPins()
    {
        foreach (var p in pins) if (p) Object.Destroy(p.gameObject);
        pins.Clear();
        foreach (var s in Object.FindObjectsByType<ShardPickup>(FindObjectsSortMode.None))
        {
            if (!s.isActiveAndEnabled) continue;
            var pin = Rect("Shard", fullImage, new Vector2(.5f, .5f), ToMap(s.transform.position), new Vector2(22f, 22f));
            var img = pin.gameObject.AddComponent<Image>(); img.color = new Color(1f, .78f, .2f);
            pin.localRotation = Quaternion.Euler(0f, 0f, 45f);
            pins.Add(pin);
        }
        foreach (var d in Object.FindObjectsByType<LocationDoor>(FindObjectsSortMode.None))
        {
            var pin = Rect("Door", fullImage, new Vector2(.5f, .5f), ToMap(d.transform.position), new Vector2(24f, 24f));
            pin.gameObject.AddComponent<Image>().color = LocationDoor.Blue; pins.Add(pin);
        }
        arrow.SetAsLastSibling();
    }

    static string LevelTitle()
    {
        string scene = SceneManager.GetActiveScene().name;
        int i = System.Array.IndexOf(Story.Chapters, scene);
        return i >= 0 && i < Story.Titles.Length ? Story.Titles[i] : scene.ToUpper();
    }

    // ------------------------------------------------------------------------------------- UI bits
    static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(.5f, .5f);
        rt.anchoredPosition = pos; rt.sizeDelta = size; return rt;
    }
    static TextMeshProUGUI Text(Transform parent, TMP_FontAsset font, string s, float size, Color c, Vector2 pos, FontStyles style)
    {
        var rt = Rect("Text", parent, new Vector2(.5f, .5f), pos, new Vector2(800f, 60f));
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>(); if (font) t.font = font;
        t.text = s; t.fontSize = size; t.color = c; t.fontStyle = style; t.alignment = TextAlignmentOptions.Center; t.raycastTarget = false;
        return t;
    }
    static Sprite arrowSprite;
    static Sprite ArrowSprite()
    {
        if (arrowSprite) return arrowSprite;
        const int n = 64; var t = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = (x + .5f) / n * 2f - 1f, v = (y + .5f) / n * 2f - 1f;
            // arrowhead pointing up: inside the triangle (0,.9) (-.7,-.8) (.7,-.8), notched at the back
            bool inside = v < .9f && v > -.8f && Mathf.Abs(u) < (.9f - v) * .41f && !(v < -.3f && Mathf.Abs(u) < (-.3f - v) * .9f);
            t.SetPixel(x, y, new Color(1f, 1f, 1f, inside ? 1f : 0f));
        }
        t.Apply();
        return arrowSprite = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }
}
