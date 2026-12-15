// Tools > Shardlight > Build Castle (3 Floors)
// One click builds a whole castle keep (36 x 56 m), or a whole new scene with it:
//   Underground  The cells: a long dungeon corridor lined with barred cells and a warden's store room.
//   Floor 1      Visitors + the watch: grand foyer with fountain and columns, guest lounge / dining / dormitory,
//                the guard station with holding cells, and a locked GRATE over the stairs down to the dungeon.
//   Floor 2      Royalty: a marble ballroom + throne hall under a floating MAGIC ORB that sweeps coloured light
//                around the room, the royal dining room, study and bedchamber, and the royal gallery.
//   Floor 3      The sentries: barracks, the watch hall with its map table and arrow slits, the armory and
//                the captain's quarters (the Dungeon Key is on the captain's desk by default).
//   Roof         Battlements, four corner towers and sky-bridges joining them, with golem sentries on patrol.
// Stairs: grand stairs 1 > 2 (middle of the foyer), 2 > 3 (east gallery), 3 > roof (west barracks), roof > towers.
// Everything is generated (textures, materials, meshes) into Assets/Shardlight Generated/Castle Keep, so it needs
// no asset packs. Uses ShardlightMagicOrb, ShardlightLockedGate and ShardlightInteractable if they're installed.
// Quest: static geometry, a modest number of lights (or tick Baked lights), no realtime shadows except the sun.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class ShardlightCastleKeep : EditorWindow
{
    enum KeySpot { CaptainsDesk_Floor3, GuardOffice_Floor1, RoyalBedchamber_Floor2 }
    KeySpot keySpot = KeySpot.CaptainsDesk_Floor3;
    bool golems = true, bakedLights, magicOrb = true, exterior = true, ruinedLook;
    string sceneName = "Castle Interior";
    float groundsExtent = 90f;

    const string RootName = "Castle Keep (Shardlight)", Folder = "Assets/Shardlight Generated/Castle Keep";
    const float HW = 18f, HD = 28f, T = .8f, S = .4f;                 // half width, half depth, wall thickness, slab thickness
    const float YB = -5f, Y1 = 0f, Y2 = 6.5f, Y3 = 14.5f, YR = 20f, YT = 26f;   // floor tops: dungeon, 1, 2, 3, roof, tower tops

    enum Look { Prologue, Ruins }
    Look look = Look.Prologue;

    [MenuItem("Tools/Shardlight/Build Castle Interior")]
    static void Open() => GetWindow<ShardlightCastleKeep>("Castle Interior");
    [MenuItem("Tools/Shardlight/Build Castle (3 Floors)")]
    static void OpenAlso() => Open();

    Vector2 scroll;
    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox("A three-floor castle keep with a dungeon, a royal ballroom with a magic orb, a sentry floor and a roof of towers and sky-bridges. Build it into the open scene (where the Scene view is looking), or press Create Castle Scene for a level of its own.", MessageType.None);
        keySpot = (KeySpot)EditorGUILayout.EnumPopup(new GUIContent("Dungeon key is on", "Where the key to the dungeon grate waits."), keySpot);
        golems = EditorGUILayout.Toggle(new GUIContent("Golem sentries on the roof", "Places your Golem Guard prefab twice on the roof with patrol routes."), golems);
        magicOrb = EditorGUILayout.Toggle(new GUIContent("Magic orb in the ballroom", "A floating crystal that sweeps soft coloured light around the ballroom (slow, no flashing)."), magicOrb);
        look = (Look)EditorGUILayout.EnumPopup(new GUIContent("Look", "Prologue: the castle at its height. Ruins (Ancient Ruins / Climax): the same castle after the fall: torn banners, toppled furniture, rubble, broken battlements, boarded windows, dimmer light."), look);
        ruinedLook = look == Look.Ruins;
        exterior = EditorGUILayout.Toggle(new GUIContent("Grounds outside", "Grass, a stone path to the gate and sunlight. Turn off when placing the keep inside an existing level."), exterior);
        bakedLights = EditorGUILayout.Toggle(new GUIContent("Baked lights (best for Quest)", "Torches and chandeliers cost nothing at runtime, but you must press Generate Lighting (Window > Rendering > Lighting). The orb's moving lights stay live."), bakedLights);
        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Build here", GUILayout.Height(30)))
            {
                BuildAt(PivotHere()); if (ruinedLook) Ruin();
                foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) if (go.name.StartsWith("Explorer Player")) FixNearClip(go.transform);
                RebakeThisScene(false);
            }
            if (GUILayout.Button("Remove", GUILayout.Height(30))) Remove();
        }
        if (GUILayout.Button(new GUIContent("Rebake NavMesh (this scene)", "Turns off any old NavMesh in this scene (e.g. one copied over from the Prologue) and bakes a fresh one for what's here now."), GUILayout.Height(24))) RebakeThisScene(true);
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Its own scene", EditorStyles.boldLabel);
        sceneName = EditorGUILayout.TextField("Scene name", sceneName);
        GUI.enabled = !string.IsNullOrWhiteSpace(sceneName);
        if (GUILayout.Button("Create Interior Scene", GUILayout.Height(34))) CreateScene();
        GUI.enabled = true;
        EditorGUILayout.EndScrollView();
    }

    static Vector3 PivotHere()
    {
        var v = SceneView.lastActiveSceneView; Vector3 p = v ? v.pivot : Vector3.zero;
        p.y = Selection.activeTransform ? Selection.activeTransform.position.y : 0f;
        return new Vector3(Mathf.Round(p.x), p.y, Mathf.Round(p.z));
    }

    // =====================================================================================================
    //  materials, textures, meshes
    // =====================================================================================================
    Material stone, stoneWarm, stoneDark, cream, marble, wood, woodDark, iron, gold, red, blue, purple, carpet, linen,
             glass, flame, crystal, beam, grass, path, water, paper, green, books1, books2, books3;
    Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>(); List<Mesh> newMeshes = new List<Mesh>();

    void Materials()
    {
        Directory.CreateDirectory(Folder);
        var stoneTex = Tex("Stone", StonePixel); var marbleTex = Tex("Marble", MarblePixel); var woodTex = Tex("Planks", WoodPixel);
        stone     = Mat("Stone",        new Color(.74f, .72f, .69f), stoneTex, .15f);
        stoneWarm = Mat("Stone Warm",   new Color(.86f, .79f, .68f), stoneTex, .18f);
        stoneDark = Mat("Stone Dungeon", new Color(.36f, .35f, .35f), stoneTex, .25f);
        cream     = Mat("Royal Wall",   new Color(.97f, .93f, .84f), stoneTex, .3f);
        marble    = Mat("Marble Floor", Color.white, marbleTex, .85f);
        wood      = Mat("Wood",         new Color(.62f, .43f, .27f), woodTex, .3f);
        woodDark  = Mat("Wood Dark",    new Color(.34f, .22f, .14f), woodTex, .35f);
        iron      = Mat("Iron",         new Color(.2f, .2f, .22f), null, .55f, .8f);
        gold      = Mat("Gold",         new Color(1f, .78f, .34f), null, .8f, 1f, new Color(.35f, .22f, .04f));
        red       = Mat("Cloth Red",    new Color(.6f, .08f, .1f), null, .2f);
        blue      = Mat("Cloth Blue",   new Color(.12f, .22f, .55f), null, .2f);
        purple    = Mat("Cloth Royal",  new Color(.36f, .12f, .55f), null, .25f);
        carpet    = Mat("Carpet",       new Color(.55f, .07f, .1f), null, .1f);
        linen     = Mat("Linen",        new Color(.93f, .91f, .86f), null, .1f);
        glass     = Mat("Window Light", new Color(.75f, .85f, 1f), null, .9f, 0f, new Color(.55f, .7f, .95f) * 1.4f);
        flame     = Mat("Flame",        new Color(1f, .6f, .2f), null, 0f, 0f, new Color(1f, .5f, .12f) * 3f);
        crystal   = Mat("Orb Crystal",  new Color(.7f, .55f, 1f), null, .95f, 0f, new Color(.55f, .3f, 1f) * 2.2f);
        grass     = Mat("Grass",        new Color(.3f, .45f, .2f), stoneTex, .05f);
        grass.SetTextureScale("_BaseMap", new Vector2(.2f, .2f));
        path      = Mat("Path",         new Color(.62f, .6f, .55f), stoneTex, .1f);
        water     = Mat("Fountain Water", new Color(.3f, .6f, .9f), null, .95f, 0f, new Color(.15f, .4f, .7f) * .8f);
        paper     = Mat("Parchment",    new Color(.92f, .85f, .68f), null, .05f);
        green     = Mat("Leaves",       new Color(.22f, .45f, .2f), null, .2f);
        books1    = Mat("Books A",      new Color(.45f, .12f, .1f), null, .2f);
        books2    = Mat("Books B",      new Color(.1f, .25f, .35f), null, .2f);
        books3    = Mat("Books C",      new Color(.35f, .3f, .12f), null, .2f);
        beam      = Additive("Orb Beam");
        AssetDatabase.SaveAssets();
    }

    static Material Mat(string name, Color c, Texture2D tex, float smooth, float metal = 0f, Color emission = default)
    {
        string p = Folder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
        m.shader = sh;
        m.SetColor("_BaseColor", c); m.SetColor("_Color", c);
        if (tex) { m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex); }
        m.SetFloat("_Smoothness", smooth); m.SetFloat("_Glossiness", smooth); m.SetFloat("_Metallic", metal);
        if (emission.maxColorComponent > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive; }
        else m.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Additive(string name)   // soft light beams: unlit, additive, fade along the beam (vertex alpha)
    {
        string p = Folder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
        m.shader = sh;
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetColor("_BaseColor", new Color(.5f, .4f, .9f, .35f));
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---- generated textures (2 m per tile) --------------------------------------------------------------
    delegate float Pixel(int x, int y, out float tint);
    static Texture2D Tex(string name, Pixel f)
    {
        string p = Folder + "/" + name + ".png";
        if (!File.Exists(p))
        {
            const int n = 256; var t = new Texture2D(n, n, TextureFormat.RGB24, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float tint; float v = f(x, y, out tint);
                t.SetPixel(x, y, new Color(v * (1f + tint * .06f), v, v * (1f - tint * .06f)));
            }
            File.WriteAllBytes(p, t.EncodeToPNG()); Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(p);
            var imp = (TextureImporter)AssetImporter.GetAtPath(p); imp.wrapMode = TextureWrapMode.Repeat; imp.anisoLevel = 4; imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }
    static float Hash(int a, int b) { int h = a * 374761393 + b * 668265263; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; }
    static float Noise(float x, float y)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Hash(xi & 255, yi & 255), b = Hash((xi + 1) & 255, yi & 255), c = Hash(xi & 255, (yi + 1) & 255), d = Hash((xi + 1) & 255, (yi + 1) & 255);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }
    static float StonePixel(int x, int y, out float tint)   // blocks 1 m x 0.5 m, staggered, with mortar
    {
        int row = y / 64, xx = (x + (row % 2) * 64) & 255, col = xx / 128, lx = xx % 128, ly = y % 64;
        tint = Hash(row, col) - .5f;
        float grain = Noise(x * .09f, y * .09f) * .1f + Noise(x * .35f, y * .35f) * .05f;
        if (lx < 3 || ly < 3) return .42f + grain * .5f;
        float edge = Mathf.Min(Mathf.Min(lx, 127 - lx), Mathf.Min(ly, 63 - ly)); float bevel = Mathf.Clamp01(edge / 6f);
        return (.68f + Hash(row * 7, col * 3) * .18f + grain) * (.82f + .18f * bevel);
    }
    static float MarblePixel(int x, int y, out float tint)  // 1 m tiles, ivory and blush, soft veins
    {
        bool dark = ((x / 128) + (y / 128)) % 2 == 1; tint = dark ? .6f : .1f;
        if (x % 128 < 2 || y % 128 < 2) return .55f;
        float vein = Mathf.Abs(Mathf.Sin((x * .7f + y * .45f) * .05f + Noise(x * .03f, y * .03f) * 7f));
        float v = (dark ? .8f : .97f) - Mathf.Pow(1f - vein, 12f) * .18f + Noise(x * .2f, y * .2f) * .03f;
        return v;
    }
    static float WoodPixel(int x, int y, out float tint)    // planks 25 cm wide with grain
    {
        int plank = x / 32, joint = (int)(Hash(plank, 9) * 256f); tint = .3f;
        if (x % 32 == 0 || ((y + joint) & 255) < 2) return .35f;
        float g = Mathf.Sin((y + Hash(plank, 1) * 100f) * .25f + Noise(x * .15f, y * .02f) * 6f) * .05f;
        return .62f + Hash(plank, 4) * .16f + g + Noise(x * .5f, y * .05f) * .06f;
    }

    // ---- meshes with real-world UVs (so 50 m walls don't stretch their stones) ----------------------------
    Mesh BoxMesh(Vector3 s)
    {
        string key = "bx" + Mathf.Round(s.x * 100) + "_" + Mathf.Round(s.y * 100) + "_" + Mathf.Round(s.z * 100);
        Mesh m; if (meshes.TryGetValue(key, out m) && m) return m;
        m = new Mesh { name = key };
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var tri = new List<int>();
        Vector3 h = s * .5f;
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var nn in normals)
        {
            Vector3 u = Mathf.Abs(nn.y) > .5f ? Vector3.right : Vector3.Cross(Vector3.up, nn).normalized;
            Vector3 w = Vector3.Cross(nn, u);
            int i0 = v.Count;
            for (int k = 0; k < 4; k++)
            {
                float a = (k == 1 || k == 2) ? 1f : -1f, b = k >= 2 ? 1f : -1f;
                var p = Vector3.Scale(nn + u * a + w * b, h);
                v.Add(p); n.Add(nn);
                uv.Add(new Vector2(Vector3.Dot(p, u) * .5f, Vector3.Dot(p, w) * .5f));   // 2 m per texture tile
            }
            tri.Add(i0); tri.Add(i0 + 1); tri.Add(i0 + 2); tri.Add(i0); tri.Add(i0 + 2); tri.Add(i0 + 3);   // clockwise = facing out (Unity's front side)
        }
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds(); m.RecalculateTangents();
        meshes[key] = m; newMeshes.Add(m); return m;
    }
    Mesh CylMesh(float r, float h, int seg)
    {
        string key = "c" + Mathf.Round(r * 100) + "_" + Mathf.Round(h * 100) + "_" + seg;
        Mesh m; if (meshes.TryGetValue(key, out m) && m) return m;
        m = new Mesh { name = key };
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            v.Add(d * r + Vector3.down * h * .5f); v.Add(d * r + Vector3.up * h * .5f);
            float u = a * r * .5f; uv.Add(new Vector2(u, 0)); uv.Add(new Vector2(u, h * .5f));
            if (i < seg) { int k = i * 2; tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 3); tri.Add(k + 2); }
        }
        for (int cap = 0; cap < 2; cap++)
        {
            float y = cap == 0 ? -h * .5f : h * .5f; int c = v.Count; v.Add(new Vector3(0, y, 0)); uv.Add(Vector2.zero);
            for (int i = 0; i <= seg; i++) { float a = i * Mathf.PI * 2f / seg; var p = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); v.Add(p); uv.Add(new Vector2(p.x * .5f, p.z * .5f)); }
            for (int i = 0; i < seg; i++) { if (cap == 1) { tri.Add(c); tri.Add(c + i + 2); tri.Add(c + i + 1); } else { tri.Add(c); tri.Add(c + i + 1); tri.Add(c + i + 2); } }
        }
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
        meshes[key] = m; newMeshes.Add(m); return m;
    }
    Mesh ConeMesh(float length, float r0, float r1, int seg)   // the orb's light beams: bright at the orb, fading out
    {
        string key = "beam" + Mathf.Round(length * 10) + "_" + Mathf.Round(r1 * 100);
        Mesh m; if (meshes.TryGetValue(key, out m) && m) return m;
        m = new Mesh { name = key };
        var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg; var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            v.Add(d * r0); col.Add(new Color(1, 1, 1, 1f));
            v.Add(d * r1 + Vector3.forward * length); col.Add(new Color(0, 0, 0, 0f));   // additive: black = invisible
            if (i < seg) { int k = i * 2; tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 3); tri.Add(k + 2); }
        }
        m.SetVertices(v); m.SetColors(col); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
        meshes[key] = m; newMeshes.Add(m); return m;
    }
    void SaveMeshes()
    {
        if (newMeshes.Count == 0) return;
        string p = Folder + "/Castle Meshes " + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".asset";
        AssetDatabase.CreateAsset(newMeshes[0], p);
        for (int i = 1; i < newMeshes.Count; i++) AssetDatabase.AddObjectToAsset(newMeshes[i], p);
        AssetDatabase.SaveAssets(); newMeshes.Clear();
    }

    // =====================================================================================================
    //  building blocks
    // =====================================================================================================
    Transform root, group;
    readonly List<GameObject> floors = new List<GameObject>();
    int lightCount;

    Transform Group(string name) { var g = new GameObject(name).transform; g.SetParent(root, false); group = g; return g; }
    Transform Sub(string name) { var g = new GameObject(name).transform; g.SetParent(group, false); return g; }

    GameObject Box(string name, Vector3 center, Vector3 size, Material m, bool collide = true, Transform parent = null)
    {
        var go = new GameObject(name); go.transform.SetParent(parent ? parent : group, false); go.transform.localPosition = center;
        go.AddComponent<MeshFilter>().sharedMesh = BoxMesh(size); go.AddComponent<MeshRenderer>().sharedMaterial = m;
        if (collide) go.AddComponent<BoxCollider>().size = size;
        return go;
    }
    GameObject BoxMinMax(string name, float x0, float y0, float z0, float x1, float y1, float z1, Material m, bool collide = true)
        => Box(name, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f), new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), Mathf.Abs(z1 - z0)), m, collide);
    GameObject Cyl(string name, Vector3 center, float r, float h, Material m, bool collide = true, int seg = 16, Transform parent = null)
    {
        var go = new GameObject(name); go.transform.SetParent(parent ? parent : group, false); go.transform.localPosition = center;
        var mesh = CylMesh(r, h, seg);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = m;
        if (collide) { if (r > 1.5f) go.AddComponent<MeshCollider>().sharedMesh = mesh; else { var c = go.AddComponent<CapsuleCollider>(); c.radius = r; c.height = Mathf.Max(h, r * 2f); } }
        return go;
    }
    GameObject Ball(string name, Vector3 center, float d, Material m, Transform parent = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); go.name = name; Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent ? parent : group, false); go.transform.localPosition = center; go.transform.localScale = Vector3.one * d;
        go.GetComponent<MeshRenderer>().sharedMaterial = m; return go;
    }
    Light Lamp(string name, Vector3 pos, Color c, float range, float intensity, Transform parent = null)
    {
        var go = new GameObject(name); go.transform.SetParent(parent ? parent : group, false); go.transform.localPosition = pos;
        var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
        if (bakedLights) l.lightmapBakeType = LightmapBakeType.Baked;
        lightCount++; return l;
    }
    void Floor(GameObject g) { floors.Add(g); }

    // a floor slab (top at y) covering the keep, with rectangular openings for stairwells
    void Slab(string name, float y, Material m, params Rect[] holes)
    {
        float x0 = -HW - T * .5f, x1 = HW + T * .5f, z0 = -HD - T * .5f, z1 = HD + T * .5f;
        ceilingMat = y <= Y1 + .01f ? stoneDark : y <= Y2 + .01f ? wood : y <= Y3 + .01f ? cream : woodDark;   // what the room below sees overhead
        SlabArea(name, y, m, x0, x1, z0, z1, holes);
        ceilingMat = null;
    }
    Material ceilingMat;
    void SlabArea(string name, float y, Material m, float x0, float x1, float z0, float z1, params Rect[] holes)
    {
        var xs = new List<float> { x0, x1 };
        foreach (var h in holes) { xs.Add(Mathf.Clamp(h.xMin, x0, x1)); xs.Add(Mathf.Clamp(h.xMax, x0, x1)); }
        xs.Sort();
        for (int i = 0; i < xs.Count - 1; i++)
        {
            float a = xs[i], b = xs[i + 1]; if (b - a < .01f) continue;
            var zs = new List<Vector2>();
            foreach (var h in holes) if (h.xMin < b - .01f && h.xMax > a + .01f) zs.Add(new Vector2(h.yMin, h.yMax));
            zs.Sort((p, q) => p.x.CompareTo(q.x));
            float cur = z0;
            foreach (var z in zs) { if (z.x > cur + .01f) Piece(name, a, b, cur, z.x, y, m); cur = Mathf.Max(cur, z.y); }
            if (z1 > cur + .01f) Piece(name, a, b, cur, z1, y, m);
        }
    }

    void Piece(string name, float a, float b, float z0, float z1, float y, Material m)
    {
        Floor(BoxMinMax(name, a, y - S, z0, b, y, z1, m));
        if (ceilingMat) BoxMinMax("Ceiling", a, y - S - .05f, z0, b, y - S - .02f, z1, ceilingMat, false);   // its own layer, 2 cm clear of the slab
    }

    struct Gap { public float at, width, height, sill; public Gap(float a, float w, float h, float s = 0f) { at = a; width = w; height = h; sill = s; } }
    // an axis-aligned wall from (ax,az) to (bx,bz), with door / arch gaps measured along it from the start
    void Wall(string name, float ax, float az, float bx, float bz, float y0, float h, Material m, params Gap[] gaps)
    {
        bool alongX = Mathf.Abs(bz - az) < .01f; float len = alongX ? Mathf.Abs(bx - ax) : Mathf.Abs(bz - az);
        float sx = alongX ? Mathf.Sign(bx - ax) : 0f, sz = alongX ? 0f : Mathf.Sign(bz - az);
        var list = new List<Gap>(gaps); list.Sort((p, q) => p.at.CompareTo(q.at));
        float cur = 0f;
        System.Action<float, float, float, float> piece = (from, to, lo, hi) =>
        {
            if (to - from < .01f || hi - lo < .01f) return;
            float mid = (from + to) * .5f, l = to - from;
            var c = new Vector3(ax + sx * mid, (lo + hi) * .5f, az + sz * mid);
            var s = alongX ? new Vector3(l, hi - lo, T) : new Vector3(T, hi - lo, l);
            Box(name, c, s, m);
        };
        foreach (var g in list)
        {
            float g0 = g.at - g.width * .5f, g1 = g.at + g.width * .5f;
            piece(cur, g0, y0, y0 + h);
            piece(g0, g1, y0 + g.sill + g.height, y0 + h);          // lintel
            if (g.sill > 0f) piece(g0, g1, y0, y0 + g.sill);      // below a window
            cur = g1;
        }
        piece(cur, len, y0, y0 + h);
    }

    // stairs rising from 'bottom' along 'dir': solid stone steps to look at, one smooth invisible ramp to walk on
    void Stairs(string name, Vector3 bottom, Vector3 dir, float rise, float width, Material m, Material edge = null)
    {
        var g = Sub(name);
        int n = Mathf.CeilToInt(rise / .2f); float riser = rise / n, run = .33f;
        var side = Vector3.Cross(Vector3.up, dir);
        for (int i = 0; i < n; i++)
        {
            float top = riser * (i + 1);
            var c = bottom + dir * (run * (i + .5f)) + Vector3.up * (top * .5f);
            var size = new Vector3(Mathf.Abs(side.x) * width + Mathf.Abs(dir.x) * run, top, Mathf.Abs(side.z) * width + Mathf.Abs(dir.z) * run);
            Box("Step " + (i + 1), c, size, m, false, g);
            if (edge) Box("Nosing", c + Vector3.up * (top * .5f + .01f) + dir * (run * .5f - .04f), new Vector3(Mathf.Abs(side.x) * width + Mathf.Abs(dir.x) * .08f, .02f, Mathf.Abs(side.z) * width + Mathf.Abs(dir.z) * .08f), edge, false, g);
        }
        float total = run * n, len = Mathf.Sqrt(total * total + rise * rise);
        var ramp = new GameObject("Walk Ramp"); ramp.transform.SetParent(g, false);
        ramp.transform.localPosition = bottom + dir * (total * .5f) + Vector3.up * (rise * .5f + riser * .5f);   // through the middle of each step's top
        ramp.transform.localRotation = Quaternion.LookRotation(dir) * Quaternion.Euler(-Mathf.Atan2(rise, total) * Mathf.Rad2Deg, 0, 0);
        ramp.AddComponent<BoxCollider>().size = new Vector3(width, .1f, len + .1f);
        Floor(ramp);
    }

    // a balustrade: posts + rail to look at, one invisible wall to stop falls
    void Rail(string name, Vector3 a, Vector3 b, Material m)
    {
        var g = Sub(name); var d = b - a; float len = d.magnitude; var dir = d / len;
        int posts = Mathf.Max(2, Mathf.RoundToInt(len / 1.1f) + 1);
        for (int i = 0; i < posts; i++) Box("Post", a + dir * (len * i / (posts - 1)) + Vector3.up * .5f, new Vector3(.09f, 1f, .09f), m, false, g);
        var mid = (a + b) * .5f;
        var railSize = Mathf.Abs(dir.x) > .5f ? new Vector3(len, .08f, .14f) : new Vector3(.14f, .08f, len);
        Box("Handrail", mid + Vector3.up * 1.04f, railSize, m, false, g);
        var blocker = new GameObject("Rail Blocker"); blocker.transform.SetParent(g, false); blocker.transform.localPosition = mid + Vector3.up * .6f;
        blocker.AddComponent<BoxCollider>().size = Mathf.Abs(dir.x) > .5f ? new Vector3(len, 1.2f, .2f) : new Vector3(.2f, 1.2f, len);
    }

    // a lit window on an outer wall (a glowing pane on both faces, with a stone sill)
    void Window(Vector3 c, bool onXWall, float w, float h)
    {
        float off = T * .5f + .03f;
        for (int s = -1; s <= 1; s += 2)
        {
            var p = c + (onXWall ? new Vector3(s * off, 0, 0) : new Vector3(0, 0, s * off));
            Box("Window", p, onXWall ? new Vector3(.04f, h, w) : new Vector3(w, h, .04f), glass, false);
            Box("Sill", p + Vector3.down * (h * .5f + .06f), onXWall ? new Vector3(.2f, .12f, w + .3f) : new Vector3(w + .3f, .12f, .2f), stone, false);
            Box("Mullion", p + (onXWall ? new Vector3(s * .02f, 0, 0) : new Vector3(0, 0, s * .02f)), onXWall ? new Vector3(.05f, h, .08f) : new Vector3(.08f, h, .05f), iron, false);
        }
    }
    void Slit(Vector3 c, bool onXWall)   // arrow slit
    {
        float off = T * .5f + .02f;
        for (int s = -1; s <= 1; s += 2) Box("Arrow Slit", c + (onXWall ? new Vector3(s * off, 0, 0) : new Vector3(0, 0, s * off)), onXWall ? new Vector3(.04f, 1.5f, .22f) : new Vector3(.22f, 1.5f, .04f), glass, false);
    }

    // ---- furniture & dressing --------------------------------------------------------------------------
    void Table(Vector3 p, float len, float wid, bool alongX, Material top)
    {
        var g = Sub("Table"); g.localPosition = p;
        var s = alongX ? new Vector3(len, .08f, wid) : new Vector3(wid, .08f, len);
        Box("Top", new Vector3(0, .78f, 0), s, top, true, g);
        for (int i = 0; i < 4; i++) Box("Leg", new Vector3((i % 2 == 0 ? -1 : 1) * (s.x * .5f - .1f), .38f, (i < 2 ? -1 : 1) * (s.z * .5f - .1f)), new Vector3(.08f, .76f, .08f), woodDark, false, g);
    }
    void Bench(Vector3 p, float len, bool alongX)
    {
        var g = Sub("Bench"); g.localPosition = p;
        Box("Seat", new Vector3(0, .45f, 0), alongX ? new Vector3(len, .07f, .4f) : new Vector3(.4f, .07f, len), wood, true, g);
        Box("Legs", new Vector3(0, .21f, 0), alongX ? new Vector3(len - .2f, .42f, .08f) : new Vector3(.08f, .42f, len - .2f), woodDark, false, g);
    }
    void Chair(Vector3 p, Vector3 facing, Material seat)
    {
        var g = Sub("Chair"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(facing);
        Box("Seat", new Vector3(0, .46f, 0), new Vector3(.46f, .06f, .46f), seat, true, g);
        Box("Back", new Vector3(0, .95f, -.21f), new Vector3(.46f, .9f, .05f), woodDark, false, g);
        Box("Legs", new Vector3(0, .22f, 0), new Vector3(.4f, .44f, .4f), woodDark, false, g);
    }
    void Bed(Vector3 p, Vector3 headTowards, bool royal)
    {
        var g = Sub(royal ? "Royal Bed" : "Bed"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(headTowards);
        float w = royal ? 2.4f : 1f, l = royal ? 2.6f : 2.1f;
        Box("Frame", new Vector3(0, .25f, 0), new Vector3(w + .1f, .5f, l), royal ? woodDark : wood, true, g);
        Box("Mattress", new Vector3(0, .58f, 0), new Vector3(w, .2f, l - .1f), linen, false, g);
        Box("Blanket", new Vector3(0, .7f, -.25f), new Vector3(w + .04f, .06f, l * .65f), royal ? purple : blue, false, g);
        Box("Pillow", new Vector3(0, .74f, l * .5f - .35f), new Vector3(w * .8f, .14f, .4f), linen, false, g);
        Box("Headboard", new Vector3(0, .8f, l * .5f), new Vector3(w + .1f, 1.6f, .1f), royal ? woodDark : wood, false, g);
        if (royal)
        {
            for (int i = 0; i < 4; i++) Box("Canopy Post", new Vector3((i % 2 == 0 ? -1 : 1) * (w * .5f + .05f), 1.4f, (i < 2 ? -1 : 1) * (l * .5f)), new Vector3(.1f, 2.8f, .1f), gold, false, g);
            Box("Canopy", new Vector3(0, 2.82f, 0), new Vector3(w + .3f, .08f, l + .2f), purple, false, g);
        }
    }
    void Shelf(Vector3 p, Vector3 facing, float len)
    {
        var g = Sub("Bookshelf"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(facing);
        Box("Case", new Vector3(0, 1.2f, 0), new Vector3(len, 2.4f, .4f), woodDark, true, g);
        var mats = new[] { books1, books2, books3 };
        for (int r = 0; r < 4; r++) Box("Books", new Vector3(0, .35f + r * .55f, .12f), new Vector3(len - .2f, .4f, .22f), mats[(r + Mathf.Abs(Mathf.RoundToInt(p.x * 3f + p.z))) % 3], false, g);
    }
    void Barrel(Vector3 p) => Cyl("Barrel", p + Vector3.up * .45f, .3f, .9f, wood, true, 10);
    void Crate(Vector3 p, float s) => Box("Crate", p + Vector3.up * (s * .5f), Vector3.one * s, wood);
    void Rack(Vector3 p, Vector3 facing)
    {
        var g = Sub("Weapon Rack"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(facing);
        Box("Frame", new Vector3(0, 1f, 0), new Vector3(1.6f, .08f, .3f), woodDark, true, g);
        Box("Base", new Vector3(0, .1f, 0), new Vector3(1.6f, .2f, .4f), woodDark, false, g);
        for (int i = 0; i < 5; i++)
        {
            Box("Spear", new Vector3(-.6f + i * .3f, 1.1f, 0), new Vector3(.04f, 2.1f, .04f), wood, false, g);
            Box("Tip", new Vector3(-.6f + i * .3f, 2.2f, 0), new Vector3(.06f, .2f, .02f), iron, false, g);
        }
    }
    void Bunk(Vector3 p, Vector3 headTowards)
    {
        var g = Sub("Bunk"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(headTowards);
        for (int lvl = 0; lvl < 2; lvl++)
        {
            Box("Bunk Frame", new Vector3(0, .35f + lvl * 1.2f, 0), new Vector3(1f, .1f, 2f), wood, lvl == 0, g);
            Box("Bunk Bedroll", new Vector3(0, .45f + lvl * 1.2f, 0), new Vector3(.9f, .1f, 1.9f), lvl == 0 ? red : linen, false, g);
        }
        for (int i = 0; i < 4; i++) Box("Bunk Post", new Vector3((i % 2 == 0 ? -1 : 1) * .48f, .95f, (i < 2 ? -1 : 1) * .98f), new Vector3(.07f, 1.9f, .07f), woodDark, false, g);
    }
    void Bars(string name, Vector3 a, Vector3 b, float y0, float h, Transform parent = null)   // iron bars between two points
    {
        var g = parent ? parent : Sub(name); var d = b - a; float len = d.magnitude; var dir = d / len;
        int n = Mathf.Max(2, Mathf.RoundToInt(len / .22f));
        for (int i = 0; i <= n; i++) Cyl("Bar", a + dir * (len * i / n) + Vector3.up * (y0 + h * .5f) - Vector3.up * a.y, .03f, h, iron, false, 6, g);
        for (int k = 0; k < 3; k++)
            Box("Band", (a + b) * .5f + Vector3.up * (y0 + .15f + k * (h - .3f) * .5f) - Vector3.up * a.y, Mathf.Abs(dir.x) > .5f ? new Vector3(len, .06f, .06f) : new Vector3(.06f, .06f, len), iron, false, g);
        var block = new GameObject("Bars Blocker"); block.transform.SetParent(g, false); block.transform.localPosition = (a + b) * .5f + Vector3.up * (y0 + h * .5f) - Vector3.up * a.y;
        block.AddComponent<BoxCollider>().size = Mathf.Abs(dir.x) > .5f ? new Vector3(len, h, .12f) : new Vector3(.12f, h, len);
    }
    void Torch(Vector3 p, Vector3 outOfWall, bool light)
    {
        var g = Sub("Torch"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(outOfWall);
        Box("Bracket", new Vector3(0, 0, .08f), new Vector3(.08f, .08f, .16f), iron, false, g);
        Cyl("Handle", new Vector3(0, .12f, .16f), .035f, .4f, wood, false, 6, g);
        Ball("Flame", new Vector3(0, .38f, .16f), .16f, flame, g);
        if (light) Lamp("Torch Light", new Vector3(0, .45f, .4f), new Color(1f, .62f, .32f), 7f, 1.6f, g);
    }
    void Chandelier(Vector3 p, float ringR, bool light, Material metal)
    {
        var g = Sub("Chandelier"); g.localPosition = p;
        Cyl("Chain", new Vector3(0, .9f, 0), .03f, 1.8f, metal, false, 6, g);
        Cyl("Ring", Vector3.zero, ringR, .08f, metal, false, 20, g);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f; var c = new Vector3(Mathf.Cos(a) * ringR, .12f, Mathf.Sin(a) * ringR);
            Cyl("Candle", c, .04f, .18f, linen, false, 6, g); Ball("Candle Flame", c + Vector3.up * .14f, .07f, flame, g);
        }
        if (light) Lamp("Chandelier Light", new Vector3(0, -.3f, 0), new Color(1f, .78f, .5f), ringR * 9f, 2.4f, g);
    }
    void Banner(Vector3 p, Vector3 outOfWall, Material cloth, float h)
    {
        var g = Sub("Banner"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(outOfWall);
        Box("Rod", new Vector3(0, 0, .12f), new Vector3(1.3f, .05f, .05f), gold, false, g);
        Box("Cloth", new Vector3(0, -h * .5f, .1f), new Vector3(1.1f, h, .03f), cloth, false, g);
        Box("Trim", new Vector3(0, -h + .05f, .09f), new Vector3(1.1f, .1f, .035f), gold, false, g);
        Box("Emblem", new Vector3(0, -h * .38f, .08f), new Vector3(.4f, .4f, .02f), gold, false, g);
    }
    void Painting(Vector3 p, Vector3 outOfWall, float w, float h, Material canvas)
    {
        var g = Sub("Painting"); g.localPosition = p; g.localRotation = Quaternion.LookRotation(outOfWall);
        Box("Frame", new Vector3(0, 0, .03f), new Vector3(w + .2f, h + .2f, .05f), gold, false, g);
        Box("Canvas", new Vector3(0, 0, .06f), new Vector3(w, h, .02f), canvas, false, g);
    }
    void Column(Vector3 p, float h, Material shaft, Material cap)
    {
        var g = Sub("Column"); g.localPosition = p;
        Box("Base", new Vector3(0, .2f, 0), new Vector3(1.1f, .4f, 1.1f), cap, true, g);
        Cyl("Shaft", new Vector3(0, h * .5f, 0), .38f, h - .8f, shaft, true, 16, g);
        Box("Capital", new Vector3(0, h - .2f, 0), new Vector3(1.1f, .4f, 1.1f), cap, false, g);
    }
    void Statue(Vector3 p, Material m)
    {
        var g = Sub("Statue"); g.localPosition = p;
        Box("Plinth", new Vector3(0, .6f, 0), new Vector3(1f, 1.2f, 1f), stone, true, g);
        Cyl("Robe", new Vector3(0, 1.9f, 0), .3f, 1.4f, m, false, 12, g);
        Ball("Head", new Vector3(0, 2.8f, 0), .38f, m, g);
        Box("Arm", new Vector3(.35f, 2.1f, .15f), new Vector3(.14f, .14f, .7f), m, false, g);
    }
    void Plant(Vector3 p)
    {
        var g = Sub("Potted Plant"); g.localPosition = p;
        Cyl("Pot", new Vector3(0, .3f, 0), .3f, .6f, stoneWarm, true, 10, g);
        Ball("Leaves", new Vector3(0, 1f, 0), 1f, green, g); Ball("Leaves", new Vector3(.2f, 1.4f, .1f), .7f, green, g);
    }
    void Rug(Vector3 p, float w, float l, Material m)   // nothing overlaps: the gold border is four strips around the carpet, all 2.5 cm proud of the floor
    {
        float y = .0125f, th = .025f, bw = .15f;
        Box("Rug", p + Vector3.up * y, new Vector3(w, th, l), m, false);
        Box("Rug Border", p + new Vector3(0, y, l * .5f + bw * .5f), new Vector3(w + bw * 2f, th, bw), gold, false);
        Box("Rug Border", p + new Vector3(0, y, -l * .5f - bw * .5f), new Vector3(w + bw * 2f, th, bw), gold, false);
        Box("Rug Border", p + new Vector3(w * .5f + bw * .5f, y, 0), new Vector3(bw, th, l), gold, false);
        Box("Rug Border", p + new Vector3(-w * .5f - bw * .5f, y, 0), new Vector3(bw, th, l), gold, false);
    }
    void Brazier(Vector3 p)
    {
        var g = Sub("Brazier"); g.localPosition = p;
        Cyl("Stand", new Vector3(0, .5f, 0), .08f, 1f, iron, true, 8, g);
        Cyl("Bowl", new Vector3(0, 1.05f, 0), .45f, .2f, iron, false, 12, g);
        Ball("Fire", new Vector3(0, 1.25f, 0), .5f, flame, g);
        Lamp("Brazier Light", new Vector3(0, 1.8f, 0), new Color(1f, .6f, .3f), 9f, 2f, g);
    }
    void Merlons(Vector3 a, Vector3 b, float y, float thick)
    {
        var d = b - a; float len = d.magnitude; var dir = d / len; int n = Mathf.FloorToInt(len / 1.6f);
        for (int i = 0; i < n; i++)
        {
            var c = a + dir * ((i + .5f) * len / n); c.y = y + .4f;
            Box("Merlon", c, Mathf.Abs(dir.x) > .5f ? new Vector3(.9f, .8f, thick) : new Vector3(thick, .8f, .9f), stone);
        }
    }

    // =====================================================================================================
    //  the keep
    // =====================================================================================================
    void BuildAt(Vector3 at)
    {
        Remove();
        Materials();
        floors.Clear(); lightCount = 0;
        root = new GameObject(RootName).transform; root.position = at;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build castle keep");

        Dungeon();
        FloorOne();
        FloorTwo();
        FloorThree();
        Roof();
        if (exterior) Grounds();
        DungeonKey();

        var start = new GameObject("Player Start").transform; start.SetParent(root, false); start.localPosition = new Vector3(0, 0, -24f);

        // everything static except what moves
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.GetComponent<Light>() || IsUnder(t, "Magic Orb") || IsUnder(t, "Dungeon Key") || IsUnder(t, "Bars (lift)")) continue;   // things that move stay movable
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }
        AddTeleportAreas();
        SaveMeshes();

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Selection.activeTransform = root;
        Debug.Log("Castle Keep: built 3 floors, the dungeon and the roof (" + lightCount + " lights" + (bakedLights ? ", baked: press Generate Lighting" : "") + "). The Dungeon Key is " + KeyWhere() + ".");
    }
    static bool IsUnder(Transform t, string name) { for (var p = t; p; p = p.parent) if (p.name == name) return true; return false; }
    string KeyWhere() => keySpot == KeySpot.GuardOffice_Floor1 ? "on the guard office desk (floor 1)" : keySpot == KeySpot.RoyalBedchamber_Floor2 ? "on the royal bedchamber's dresser (floor 2)" : "on the captain's desk (floor 3)";

    /// For other tools (e.g. Castle Grounds): build the keep at a spot, turned to face a direction, optionally ruined.
    public static Transform BuildForScene(Vector3 position, float yaw, bool withGrounds, float groundsSize, bool ruined, bool baked)
    {
        var w = CreateInstance<ShardlightCastleKeep>();
        try
        {
            w.exterior = withGrounds; w.groundsExtent = groundsSize; w.bakedLights = baked;
            w.BuildAt(position);
            w.root.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (ruined) w.Ruin();
            return w.root;
        }
        finally { DestroyImmediate(w); }
    }

    // after the fall: banners torn down, furniture toppled, rubble everywhere, battlements broken. Paths stay clear.
    void Ruin()
    {
        var rnd = new System.Random(7);
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (!t) continue;
            string n = t.name;
            if (n == "Banner" || n == "Flag" || n == "Cloth") { t.gameObject.SetActive(false); continue; }
            if ((n == "Bench" || n == "Chair" || n == "Table") && rnd.NextDouble() < .45) t.localRotation *= Quaternion.Euler(rnd.NextDouble() < .5 ? 82f : -82f, (float)rnd.NextDouble() * 60f, 0f);
            if ((n == "Merlon" || n == "Tower Merlon") && rnd.NextDouble() < .35) t.gameObject.SetActive(false);
            if (n == "Window") { var r = t.GetComponent<MeshRenderer>(); if (r) r.sharedMaterial = stoneDark; }
            if (n.StartsWith("Chandelier Light") || n.StartsWith("Hall Light") || n.StartsWith("Gallery Light") || n.StartsWith("Study Light")) { var l = t.GetComponent<Light>(); if (l) l.intensity *= .35f; }
        }
        group = Group("Rubble");
        float[] levels = { Y1, Y2, Y3, YR };
        for (int lvl = 0; lvl < levels.Length; lvl++)
            for (int i = 0; i < 9; i++)
            {
                float x = (float)(rnd.NextDouble() * 2 - 1) * (HW - 2f), z = (float)(rnd.NextDouble() * 2 - 1) * (HD - 2f);
                if (Mathf.Abs(x) < 4f) x += Mathf.Sign(x == 0 ? 1 : x) * 4f;   // leave the middle walkways clear
                var pile = Sub("Rubble Pile"); pile.localPosition = new Vector3(x, levels[lvl], z);
                for (int k = 0; k < 6; k++)
                {
                    float sz = .3f + (float)rnd.NextDouble() * .7f;
                    var b = Box("Rubble", new Vector3((float)(rnd.NextDouble() - .5) * 2f, sz * .4f, (float)(rnd.NextDouble() - .5) * 2f), new Vector3(sz, sz * .7f, sz * 1.2f), stoneDark, false, pile);
                    b.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 40f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 40f);
                }
            }
        foreach (var t in root.Find("Rubble").GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
        SaveMeshes();
    }

    // ---- underground: the cells ------------------------------------------------------------------------
    void Dungeon()
    {
        Group("Underground - Cells");
        float y = YB, top = Y1 - S, h = top - y;
        SlabArea("Dungeon Floor", y, stoneDark, -HW - T * .5f, -4f + T * .5f, -12f - T * .5f, HD + T * .5f);
        Wall("Dungeon Wall", -HW, -12f, -HW, HD, y, h, stoneDark);
        Wall("Dungeon Wall", -4f, -12f, -4f, HD, y, h, stoneDark);
        Wall("Dungeon Wall", -HW, -12f, -4f, -12f, y, h, stoneDark);
        Wall("Dungeon Wall", -HW, HD, -4f, HD, y, h, stoneDark);
        Wall("Store Room Wall", -HW, -4f, -4f, -4f, y, h, stoneDark, new Gap(7f, 2f, 2.6f));     // door at x = -11
        Wall("Stairwell Wall", -13f, 16f, -13f, 25f, y, h, stoneDark);

        // west cells (4) and east cells (7), barred onto the corridor x -13..-9
        for (float z = -4f; z <= 16.01f; z += 5f) Wall("Cell Wall", -HW, z, -13f, z, y, h, stoneDark);
        Bars("West Cell Bars", new Vector3(-13f, y, -4f), new Vector3(-13f, y, 16f), y, 2.8f);
        Box("Bars Header", new Vector3(-13f, y + 2.8f + (h - 2.8f) * .5f, 6f), new Vector3(T, h - 2.8f, 20f), stoneDark);
        for (float z = -4f; z <= 24.01f; z += 4f) Wall("Cell Wall", -9f, z, -4f, z, y, h, stoneDark);
        Bars("East Cell Bars", new Vector3(-9f, y, -4f), new Vector3(-9f, y, 24f), y, 2.8f);
        Box("Bars Header", new Vector3(-9f, y + 2.8f + (h - 2.8f) * .5f, 10f), new Vector3(T, h - 2.8f, 28f), stoneDark);
        for (float z = -1.5f; z < 16f; z += 5f) { Bench(new Vector3(-17f, y, z), 1.8f, false); Cyl("Bucket", new Vector3(-14.2f, y + .2f, z + 1.6f), .18f, .4f, wood, true, 8); }
        for (float z = -2f; z < 24f; z += 4f) Bench(new Vector3(-5f, y, z), 1.8f, false);
        for (float z = 0f; z < 24f; z += 8f) Box("Chains", new Vector3(-4.5f, y + 2f, z), new Vector3(.05f, 1.2f, .3f), iron, false);

        // warden's store room (south)
        Table(new Vector3(-11f, y, -8f), 2.2f, 1f, true, woodDark);
        Barrel(new Vector3(-17f, y, -11f)); Barrel(new Vector3(-16.3f, y, -11.2f)); Barrel(new Vector3(-17.1f, y, -10.3f));
        Crate(new Vector3(-6f, y, -11f), 1f); Crate(new Vector3(-6f, y + 1f, -11f), .8f); Crate(new Vector3(-7.2f, y, -11.1f), .9f);
        Rack(new Vector3(-4.6f, y, -8f), Vector3.left);

        Torch(new Vector3(-12.6f, y + 2.4f, 22f), Vector3.right, true);
        Torch(new Vector3(-9.4f, y + 2.4f, 6f), Vector3.left, true);
        Torch(new Vector3(-11f, y + 2.4f, -11.6f), Vector3.forward, true);
        Torch(new Vector3(-12.6f, y + 2.4f, -2f), Vector3.right, false);
    }

    // ---- floor 1: visitors + the watch -----------------------------------------------------------------
    void FloorOne()
    {
        Group("Floor 1 - Visitors & Guard Station");
        float y = Y1, h = Y2 - S - Y1;
        Slab("Floor 1", y, stoneWarm, new Rect(-17f, 17f, 4f, 9f));              // stair hole down to the cells
        // outer walls
        Wall("Outer Wall S", -HW - T * .5f, -HD, HW + T * .5f, -HD, y, h, stoneWarm, new Gap(HW + T * .5f, 5f, 5f));   // the gate
        Wall("Outer Wall N", -HW - T * .5f, HD, HW + T * .5f, HD, y, h, stoneWarm);
        Wall("Outer Wall W", -HW, -HD, -HW, HD, y, h, stoneWarm);
        Wall("Outer Wall E", HW, -HD, HW, HD, y, h, stoneWarm);
        for (float z = -20f; z <= 20f; z += 10f) { Window(new Vector3(HW, y + 3.2f, z), true, 1.6f, 2.6f); }
        Window(new Vector3(-9f, y + 3.4f, HD), false, 1.6f, 2.6f); Window(new Vector3(9f, y + 3.4f, HD), false, 1.6f, 2.6f);
        Window(new Vector3(-9f, y + 3.4f, -HD), false, 1.6f, 2.6f); Window(new Vector3(9f, y + 3.4f, -HD), false, 1.6f, 2.6f);

        // the gate: big doors swung open
        Box("Gate Arch", new Vector3(0, y + 5.25f, -HD - .5f), new Vector3(6.4f, .5f, .4f), stone);
        var dl = Box("Gate Door", new Vector3(-2.4f, y + 2.5f, -HD + 1.2f), new Vector3(.18f, 5f, 2.5f), woodDark); dl.transform.localRotation = Quaternion.Euler(0, -10, 0);
        var dr = Box("Gate Door", new Vector3(2.4f, y + 2.5f, -HD + 1.2f), new Vector3(.18f, 5f, 2.5f), woodDark); dr.transform.localRotation = Quaternion.Euler(0, 10, 0);

        // interior walls: guard wing (x -18..-8), guest wing (x 8..18)
        Wall("Guard Wing Wall", -8f, -HD, -8f, HD, y, h, stoneWarm, new Gap(8f, 2.2f, 3f), new Gap(28f, 2.2f, 3f), new Gap(47f, 2.2f, 3f));
        Wall("Guest Wing Wall", 8f, -HD, 8f, HD, y, h, stoneWarm, new Gap(10f, 4f, 4.2f), new Gap(28f, 4f, 4.2f), new Gap(46f, 4f, 4.2f));

        // --- the foyer: carpet, fountain, columns, benches, grand stairs up
        Rug(new Vector3(0, y, -15f), 3.2f, 25f, carpet);
        var f = Sub("Fountain"); f.localPosition = new Vector3(0, y, -15f);
        Cyl("Basin", new Vector3(0, .35f, 0), 2.2f, .7f, stone, true, 24, f); Cyl("Water", new Vector3(0, .62f, 0), 2.0f, .1f, water, false, 24, f);
        Cyl("Pillar", new Vector3(0, 1.2f, 0), .3f, 1.8f, stone, true, 12, f); Cyl("Bowl", new Vector3(0, 2.1f, 0), .8f, .2f, stone, false, 16, f); Ball("Spout", new Vector3(0, 2.4f, 0), .3f, water, f);
        for (float z = -24f; z <= 0f; z += 6f) { Column(new Vector3(-5.5f, y, z), h, stoneWarm, stone); Column(new Vector3(5.5f, y, z), h, stoneWarm, stone); }
        for (float z = -22f; z <= -4f; z += 6f) { Bench(new Vector3(-7f, y, z), 2f, false); Bench(new Vector3(7f, y, z), 2f, false); }
        Banner(new Vector3(-8f + T * .5f, y + 5.5f, -18f), Vector3.right, red, 3.5f); Banner(new Vector3(8f - T * .5f, y + 5.5f, -18f), Vector3.left, red, 3.5f);
        Banner(new Vector3(-8f + T * .5f, y + 5.5f, -6f), Vector3.right, blue, 3.5f); Banner(new Vector3(8f - T * .5f, y + 5.5f, -6f), Vector3.left, blue, 3.5f);
        Chandelier(new Vector3(0, y + 4.6f, -20f), .9f, true, iron); Chandelier(new Vector3(0, y + 4.6f, -8f), .9f, true, iron);
        Stairs("Grand Stairs (to Royal Floor)", new Vector3(0, y, 2f), Vector3.forward, Y2 - Y1, 6f, stoneWarm, gold);
        Box("Stair Wall", new Vector3(-3.2f, y + 1.6f, 7.5f), new Vector3(.4f, 3.2f, 11f), stone, true); Box("Stair Wall", new Vector3(3.2f, y + 1.6f, 7.5f), new Vector3(.4f, 3.2f, 11f), stone, true);
        // visitors' hall behind the stairs
        Table(new Vector3(0, y, 18f), 5f, 1.4f, true, woodDark); Table(new Vector3(0, y, 23f), 5f, 1.4f, true, woodDark);
        for (int i = -2; i <= 2; i++) { Chair(new Vector3(i * 1f, y, 16.8f), Vector3.forward, red); Chair(new Vector3(i * 1f, y, 19.2f), Vector3.back, red); }
        Statue(new Vector3(-6f, y, 26f), stone); Statue(new Vector3(6f, y, 26f), stone);
        Painting(new Vector3(0, y + 3.6f, HD - T * .5f), Vector3.back, 6f, 3f, blue);
        Plant(new Vector3(-6.5f, y, 15f)); Plant(new Vector3(6.5f, y, 15f));
        Lamp("Hall Light", new Vector3(0, y + 4.5f, 20f), new Color(1f, .85f, .65f), 12f, 1.6f);

        // --- guard wing: office, holding cells, the grate down
        Wall("Guard Office Wall", -HW, -12f, -8f, -12f, y, h, stoneWarm, new Gap(7f, 2f, 3f));
        Wall("Stair Room Wall", -HW, 14f, -8f, 14f, y, h, stoneWarm, new Gap(8f, 2f, 3f));
        Table(new Vector3(-13f, y, -20f), 2.4f, 1.1f, true, woodDark); Chair(new Vector3(-13f, y, -21.1f), Vector3.forward, red);
        Box("Papers", new Vector3(-13.6f, y + .835f, -20f), new Vector3(.5f, .02f, .4f), paper, false);
        Rack(new Vector3(-HW + .6f, y, -24f), Vector3.right); Rack(new Vector3(-HW + .6f, y, -16f), Vector3.right);
        Painting(new Vector3(-8f - T * .5f, y + 2.4f, -22f), Vector3.left, .8f, 1.1f, paper); Painting(new Vector3(-8f - T * .5f, y + 2.4f, -20f), Vector3.left, .8f, 1.1f, paper);   // wanted posters
        Banner(new Vector3(-13f, y + 5.4f, -HD + T * .5f), Vector3.forward, blue, 3f);
        Barrel(new Vector3(-9f, y, -26.8f)); Crate(new Vector3(-10.2f, y, -27f), .9f);
        Lamp("Guard Office Light", new Vector3(-13f, y + 4.2f, -20f), new Color(1f, .8f, .55f), 10f, 1.4f);
        // holding cells along the west wall
        for (float z = -11f; z <= 13.01f; z += 4.8f) Wall("Holding Cell Wall", -HW, z, -13.5f, z, y, h, stoneWarm);
        Bars("Holding Cell Bars", new Vector3(-13.5f, y, -11f), new Vector3(-13.5f, y, 13f), y, 3f);
        Box("Bars Header", new Vector3(-13.5f, y + 3f + (h - 3f) * .5f, 1f), new Vector3(T, h - 3f, 24f), stoneWarm);
        for (float z = -8.6f; z < 13f; z += 4.8f) Bench(new Vector3(-17.2f, y, z), 1.6f, false);
        Torch(new Vector3(-8.4f, y + 2.6f, -6f), Vector3.left, true); Torch(new Vector3(-8.4f, y + 2.6f, 8f), Vector3.left, false);
        // the stair room and its grate
        Rail("Stairwell Rail", new Vector3(-13f, y, 17f), new Vector3(-13f, y, 26f), iron);
        Rail("Stairwell Rail", new Vector3(-17f, y, 26f), new Vector3(-13f, y, 26f), iron);
        Rail("Stairwell Rail", new Vector3(-17f, y, 17f), new Vector3(-17f, y, 26f), iron);
        Stairs("Stairs Down (to the Cells)", new Vector3(-15f, YB, 17f + 25 * .33f), Vector3.back, Y1 - YB, 3.8f, stoneDark);
        Grate(new Vector3(-15f, y, 16.85f), 4f);
        Table(new Vector3(-10f, y, 22f), 1.6f, .9f, false, woodDark); Chair(new Vector3(-9.2f, y, 22f), Vector3.left, red);
        Torch(new Vector3(-8.4f, y + 2.6f, 20f), Vector3.left, true);

        // --- guest wing: lounge, dining, dormitory
        Wall("Guest Room Wall", 8f, -10f, HW, -10f, y, h, stoneWarm, new Gap(5f, 2.2f, 3f));
        Wall("Guest Room Wall", 8f, 10f, HW, 10f, y, h, stoneWarm, new Gap(5f, 2.2f, 3f));
        Rug(new Vector3(13f, y, -19f), 5f, 7f, blue);
        Bench(new Vector3(13f, y, -22f), 3f, true); Bench(new Vector3(13f, y, -16f), 3f, true); Table(new Vector3(13f, y, -19f), 1.6f, .8f, true, wood);
        Shelf(new Vector3(HW - .5f, y, -24f), Vector3.left, 3f); Shelf(new Vector3(HW - .5f, y, -14f), Vector3.left, 3f);
        var fire = Sub("Fireplace"); fire.localPosition = new Vector3(13f, y, -HD + .9f);
        Box("Hearth", new Vector3(0, 1.3f, 0), new Vector3(3f, 2.6f, 1f), stone, true, fire); Box("Firebox", new Vector3(0, .7f, .45f), new Vector3(1.8f, 1.2f, .2f), iron, false, fire);
        Ball("Fire", new Vector3(0, .6f, .6f), .8f, flame, fire); Lamp("Fire Light", new Vector3(0, 1f, 1.5f), new Color(1f, .55f, .25f), 9f, 1.8f, fire);
        Table(new Vector3(13f, y, 0f), 7f, 1.4f, false, wood);
        for (int i = -3; i <= 3; i++) { Chair(new Vector3(11.9f, y, i * 1f), Vector3.right, blue); Chair(new Vector3(14.1f, y, i * 1f), Vector3.left, blue); }
        Chandelier(new Vector3(13f, y + 4.6f, 0f), .7f, true, iron);
        for (int i = 0; i < 4; i++) Bed(new Vector3(i < 2 ? 10f : 16f, y, 14f + (i % 2) * 7f), i < 2 ? Vector3.left : Vector3.right, false);
        Crate(new Vector3(12.5f, y, 26.5f), .7f); Crate(new Vector3(13.5f, y, 26.5f), .7f);
        Lamp("Dormitory Light", new Vector3(13f, y + 4.2f, 19f), new Color(1f, .82f, .6f), 10f, 1.2f);
    }

    void Grate(Vector3 at, float width)   // the locked portcullis at the head of the dungeon stairs
    {
        var g = new GameObject("Dungeon Grate").transform; g.SetParent(group, false); g.localPosition = at;
        var lift = new GameObject("Bars (lift)").transform; lift.SetParent(g, false);
        Bars("Grate Bars", new Vector3(-width * .5f, 0, 0), new Vector3(width * .5f, 0, 0), 0f, 3.2f, lift);
        foreach (var c in lift.GetComponentsInChildren<BoxCollider>()) Object.DestroyImmediate(c);
        g.gameObject.AddComponent<BoxCollider>().size = new Vector3(width, 3.2f, .3f);
        g.GetComponent<BoxCollider>().center = new Vector3(0, 1.6f, 0);
        Box("Grate Frame", new Vector3(at.x, at.y + 3.4f, at.z), new Vector3(width + .4f, .4f, .4f), stone, false);
        var gate = AddByName(g.gameObject, "ShardlightLockedGate");
        if (gate)
        {
            var so = new SerializedObject(gate);
            Set(so, "keyId", "dungeon_key"); Set(so, "keyName", "Dungeon Key"); Set(so, "gateName", "grate");
            var bars = so.FindProperty("bars"); if (bars != null) bars.objectReferenceValue = lift;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ---- floor 2: royalty --------------------------------------------------------------------------------
    void FloorTwo()
    {
        Group("Floor 2 - Royal Floor");
        float y = Y2, h = Y3 - S - Y2;
        Slab("Floor 2", y, marble, new Rect(-3.4f, 2f, 6.8f, 11.4f));
        Wall("Outer Wall S", -HW - T * .5f, -HD, HW + T * .5f, -HD, y, h, cream);
        Wall("Outer Wall N", -HW - T * .5f, HD, HW + T * .5f, HD, y, h, cream);
        Wall("Outer Wall W", -HW, -HD, -HW, HD, y, h, cream);
        Wall("Outer Wall E", HW, -HD, HW, HD, y, h, cream);
        for (float z = -21f; z <= 21f; z += 7f) { Window(new Vector3(HW, y + 3.8f, z), true, 2f, 4.4f); Window(new Vector3(-HW, y + 3.8f, z), true, 2f, 4.4f); }
        for (float x = -6f; x <= 6f; x += 6f) { Window(new Vector3(x, y + 3.8f, -HD), false, 2f, 4.4f); }

        Wall("Royal Quarters Wall", -11f, -HD, -11f, HD, y, h, cream, new Gap(8f, 2.4f, 3.4f), new Gap(26f, 2.4f, 3.4f), new Gap(46f, 2.4f, 3.4f));
        Wall("Gallery Wall", 11f, -HD, 11f, HD, y, h, cream, new Gap(1.8f, 3f, 3.6f), new Gap(32f, 4f, 4.6f), new Gap(48f, 4f, 4.6f));

        // --- the ballroom and throne hall
        Rail("Grand Stair Rail", new Vector3(-3.4f, y, 2f), new Vector3(-3.4f, y, 13.4f), gold);
        Rail("Grand Stair Rail", new Vector3(3.4f, y, 2f), new Vector3(3.4f, y, 13.4f), gold);
        Rail("Grand Stair Rail", new Vector3(-3.4f, y, 2f), new Vector3(3.4f, y, 2f), gold);
        for (float z = -24f; z <= 24f; z += 8f) { Column(new Vector3(-9f, y, z), h, cream, gold); Column(new Vector3(9f, y, z), h, cream, gold); }
        var dais = Sub("Throne Dais"); dais.localPosition = new Vector3(0, y, 25f);
        Box("Dais", new Vector3(0, .3f, 0), new Vector3(12f, .6f, 5f), marble, true, dais); Box("Dais Step", new Vector3(0, .15f, -2.9f), new Vector3(9f, .3f, .8f), marble, true, dais);
        Box("Dais Carpet", new Vector3(0, .6125f, 0), new Vector3(4f, .025f, 5f), carpet, false, dais);
        var throne = Sub("Throne"); throne.localPosition = new Vector3(0, y + .6f, 26f); throne.localRotation = Quaternion.LookRotation(Vector3.back);
        Box("Seat", new Vector3(0, .5f, 0), new Vector3(1.4f, 1f, 1.2f), gold, true, throne); Box("Cushion", new Vector3(0, 1.03f, 0), new Vector3(1.1f, .1f, .9f), purple, false, throne);
        Box("Back", new Vector3(0, 1.9f, -.55f), new Vector3(1.5f, 2.8f, .2f), gold, false, throne); Box("Back Cloth", new Vector3(0, 1.7f, -.43f), new Vector3(1.1f, 1.8f, .04f), purple, false, throne);
        Box("Arm", new Vector3(-.75f, .95f, 0), new Vector3(.2f, .3f, 1.2f), gold, false, throne); Box("Arm", new Vector3(.75f, .95f, 0), new Vector3(.2f, .3f, 1.2f), gold, false, throne);
        Ball("Crest", new Vector3(0, 3.4f, -.55f), .35f, crystal, throne);
        Banner(new Vector3(-4f, y + 7f, HD - T * .5f), Vector3.back, purple, 5f); Banner(new Vector3(4f, y + 7f, HD - T * .5f), Vector3.back, purple, 5f); Banner(new Vector3(0, y + 7.4f, HD - T * .5f), Vector3.back, red, 5.5f);
        Rug(new Vector3(0, y, 18f), 3f, 10f, carpet);
        Chandelier(new Vector3(0, y + 6.2f, 20f), 1.4f, true, gold); Chandelier(new Vector3(0, y + 6.2f, -24f), 1.4f, true, gold);
        // the dance floor under the orb
        Cyl("Dance Floor Inlay", new Vector3(0, y + .01f, -12f), 7f, .02f, gold, false, 48); Cyl("Dance Floor", new Vector3(0, y + .035f, -12f), 6.7f, .02f, marble, false, 48);   // 2.5 cm apart: no flicker
        if (magicOrb) MagicOrb(new Vector3(0, y + 5.6f, -12f));
        for (float z = -20f; z <= -4f; z += 8f) { Bench(new Vector3(-7.5f, y, z), 2.4f, false); Bench(new Vector3(7.5f, y, z), 2.4f, false); }
        Plant(new Vector3(-7.5f, y, 22f)); Plant(new Vector3(7.5f, y, 22f)); Plant(new Vector3(-7.5f, y, -26.5f)); Plant(new Vector3(7.5f, y, -26.5f));

        // --- royal quarters: dining (S), study (middle), bedchamber (N)
        Wall("Royal Room Wall", -HW, -10f, -11f, -10f, y, h, cream, new Gap(3.5f, 2f, 3.2f));
        Wall("Royal Room Wall", -HW, 8f, -11f, 8f, y, h, cream, new Gap(3.5f, 2f, 3.2f));
        Table(new Vector3(-14.5f, y, -19f), 9f, 1.6f, false, woodDark); Rug(new Vector3(-14.5f, y, -19f), 4.4f, 12f, red);
        for (int i = -4; i <= 4; i += 2) { Chair(new Vector3(-15.8f, y, -19f + i), Vector3.right, purple); Chair(new Vector3(-13.2f, y, -19f + i), Vector3.left, purple); }
        Chair(new Vector3(-14.5f, y, -24.2f), Vector3.forward, purple);
        Chandelier(new Vector3(-14.5f, y + 5.8f, -19f), .9f, true, gold);
        Painting(new Vector3(-HW + T * .5f, y + 3.5f, -17.5f), Vector3.right, 2.6f, 2f, red);
        Shelf(new Vector3(-HW + .5f, y, -6f), Vector3.right, 3f); Shelf(new Vector3(-HW + .5f, y, -1f), Vector3.right, 3f); Shelf(new Vector3(-HW + .5f, y, 4f), Vector3.right, 3f);
        Table(new Vector3(-13.5f, y, -1f), 2f, 1f, false, woodDark); Chair(new Vector3(-12.6f, y, -1f), Vector3.left, purple);
        var globe = Sub("Globe"); globe.localPosition = new Vector3(-12.5f, y, 5.5f); Cyl("Stand", new Vector3(0, .5f, 0), .05f, 1f, gold, true, 8, globe); Ball("World", new Vector3(0, 1.25f, 0), .6f, blue, globe);
        Rug(new Vector3(-14.5f, y, -1f), 4f, 6f, blue);
        Lamp("Study Light", new Vector3(-14.5f, y + 5f, -1f), new Color(1f, .82f, .6f), 9f, 1.2f);
        Bed(new Vector3(-15.5f, y, 22f), Vector3.forward, true); Rug(new Vector3(-14.5f, y, 18f), 5f, 6f, purple);
        Box("Wardrobe", new Vector3(-17.3f, y + 1.3f, 12f), new Vector3(.9f, 2.6f, 2f), woodDark); Box("Wardrobe", new Vector3(-11.8f, y + 1.3f, 26.5f), new Vector3(1.6f, 2.6f, .9f), woodDark);
        var dresser = Sub("Dresser"); dresser.localPosition = new Vector3(-11.9f, y, 14f);
        Box("Dresser", new Vector3(0, .5f, 0), new Vector3(.7f, 1f, 1.8f), woodDark, true, dresser); Box("Mirror", new Vector3(.3f, 1.7f, 0), new Vector3(.05f, 1.2f, .9f), glass, false, dresser);
        Chandelier(new Vector3(-14.5f, y + 5.8f, 18f), .8f, true, gold);

        // --- the royal gallery (east) and the stairs up to the sentries
        Rail("Sentry Stair Rail", new Vector3(12.1f, Y3, -24f), new Vector3(12.1f, Y3, -10.4f), iron);
        Stairs("Stairs Up (to the Sentry Floor)", new Vector3(14.5f, y, -24f), Vector3.forward, Y3 - Y2, 4f, cream, gold);
        Box("Stair Wall", new Vector3(12.2f, y + 3.8f, -17f), new Vector3(.3f, 7.6f, 14f), cream);
        for (int i = 0; i < 4; i++) Painting(new Vector3(HW - T * .5f, y + 3.6f, 3.5f + i * 7f), Vector3.left, 2.6f, 1.8f, i % 2 == 0 ? red : blue);   // between the windows
        Statue(new Vector3(14.5f, y, 2f), cream); Statue(new Vector3(14.5f, y, 16f), gold);
        Bench(new Vector3(14.5f, y, 9f), 2.4f, false); Bench(new Vector3(14.5f, y, 23f), 2.4f, false);
        Rug(new Vector3(14.5f, y, 12f), 2.4f, 26f, red);
        Lamp("Gallery Light", new Vector3(14.5f, y + 5.5f, 12f), new Color(1f, .85f, .65f), 14f, 1.5f);
    }

    void MagicOrb(Vector3 at)
    {
        var root2 = new GameObject("Magic Orb").transform; root2.SetParent(group, false); root2.localPosition = at;
        var orb = new GameObject("Orb").transform; orb.SetParent(root2, false);
        Ball("Crystal", Vector3.zero, 1.5f, crystal, orb); Ball("Core", Vector3.zero, .75f, gold, orb);
        var rings = new Transform[2];
        for (int i = 0; i < 2; i++) { var r = Cyl("Ring", Vector3.zero, 1.35f, .04f, gold, false, 32, root2); r.transform.localRotation = Quaternion.Euler(i == 0 ? 62 : 0, 0, i == 0 ? 0 : 58); rings[i] = r.transform; }
        var spin = new GameObject("Light Sweep").transform; spin.SetParent(root2, false);
        var beams = new List<Renderer>(); var lights = new List<Light>();
        var cone = ConeMesh(11f, .2f, 1.5f, 14);
        for (int i = 0; i < 6; i++)
        {
            var b = new GameObject("Beam " + (i + 1)); b.transform.SetParent(spin, false); b.transform.localRotation = Quaternion.Euler(52f + (i % 2) * 14f, i * 60f, 0);
            b.AddComponent<MeshFilter>().sharedMesh = cone; var mr = b.AddComponent<MeshRenderer>(); mr.sharedMaterial = beam;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; beams.Add(mr);
        }
        for (int i = 0; i < 3; i++)
        {
            var go = new GameObject("Sweep Light " + (i + 1)); go.transform.SetParent(spin, false); go.transform.localRotation = Quaternion.Euler(58f, i * 120f + 30f, 0);
            var l = go.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 30f; l.innerSpotAngle = 12f; l.range = 18f; l.intensity = 9f; l.shadows = LightShadows.None; lights.Add(l); lightCount++;
        }
        var glowLight = Lamp("Orb Glow", Vector3.zero, new Color(.7f, .5f, 1f), 10f, 1.4f, root2); glowLight.lightmapBakeType = LightmapBakeType.Realtime;
        // drifting motes of light
        var ps = new GameObject("Motes").AddComponent<ParticleSystem>(); ps.transform.SetParent(root2, false);
        var main = ps.main; main.startLifetime = 7f; main.startSpeed = .12f; main.startSize = .07f; main.maxParticles = 160; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.75f, .6f, 1f), new Color(1f, .85f, .5f));
        var em = ps.emission; em.rateOverTime = 20f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 6f;
        var col = ps.colorOverLifetime; col.enabled = true; var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .3f), new GradientAlphaKey(0, 1) }); col.color = grad;
        var pr = ps.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = beam;

        var orbComp = AddByName(root2.gameObject, "ShardlightMagicOrb");
        if (orbComp)
        {
            var so = new SerializedObject(orbComp);
            so.FindProperty("spinner").objectReferenceValue = spin; so.FindProperty("orb").objectReferenceValue = orb;
            SetArray(so, "rings", rings); SetArray(so, "lights", lights.ToArray()); SetArray(so, "beams", beams.ToArray());
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ---- floor 3: the sentries ----------------------------------------------------------------------------
    void FloorThree()
    {
        Group("Floor 3 - Sentry Floor");
        float y = Y3, h = YR - S - Y3;
        Slab("Floor 3", y, wood, new Rect(12.1f, -24f, 4.8f, 13.6f));
        Wall("Outer Wall S", -HW - T * .5f, -HD, HW + T * .5f, -HD, y, h, stone);
        Wall("Outer Wall N", -HW - T * .5f, HD, HW + T * .5f, HD, y, h, stone);
        Wall("Outer Wall W", -HW, -HD, -HW, HD, y, h, stone);
        Wall("Outer Wall E", HW, -HD, HW, HD, y, h, stone);
        for (float x = -15f; x <= 15f; x += 3.75f) { Slit(new Vector3(x, y + 2.2f, -HD), false); Slit(new Vector3(x, y + 2.2f, HD), false); }
        for (float z = -24f; z <= 24f; z += 4f) { Slit(new Vector3(-HW, y + 2.2f, z), true); Slit(new Vector3(HW, y + 2.2f, z), true); }
        Wall("Barracks Wall", -6f, -HD, -6f, HD, y, h, stone, new Gap(10f, 2f, 3f), new Gap(28f, 2f, 3f), new Gap(46f, 2f, 3f));
        Wall("Armory Wall", 6f, -HD, 6f, HD, y, h, stone, new Gap(10f, 2f, 3f), new Gap(28f, 2f, 3f), new Gap(46f, 2f, 3f));
        Wall("Captain's Wall", 6f, 0f, HW, 0f, y, h, stone, new Gap(3f, 1.8f, 3f));

        Rail("Stairwell Rail", new Vector3(16.9f, y, -24f), new Vector3(16.9f, y, -10.4f), iron);
        Rail("Stairwell Rail", new Vector3(12.1f, y, -24f), new Vector3(16.9f, y, -24f), iron);
        // barracks (west) and the stairs to the roof
        for (int i = 0; i < 5; i++) { Bunk(new Vector3(-16.9f, y, -24f + i * 3.6f), Vector3.left); Bunk(new Vector3(-7.4f, y, -24f + i * 3.6f), Vector3.right); }
        for (int i = 0; i < 5; i++) { Crate(new Vector3(-15.6f, y, -24f + i * 3.6f), .6f); Crate(new Vector3(-8.7f, y, -24f + i * 3.6f), .6f); }
        Table(new Vector3(-12f, y, 3f), 4f, 1.2f, false, wood); Bench(new Vector3(-13.2f, y, 3f), 4f, false); Bench(new Vector3(-10.8f, y, 3f), 4f, false);
        Rack(new Vector3(-6.6f, y, 6f), Vector3.left); Rack(new Vector3(-6.6f, y, 24f), Vector3.left);
        Rail("Roof Stair Rail", new Vector3(-12.6f, y, 10f), new Vector3(-12.6f, y, 19.6f), iron);
        Stairs("Stairs Up (to the Roof)", new Vector3(-15f, y, 10f), Vector3.forward, YR - Y3, 4f, stone);
        Lamp("Barracks Light", new Vector3(-12f, y + 4f, -16f), new Color(1f, .78f, .5f), 11f, 1.2f); Lamp("Barracks Light", new Vector3(-12f, y + 4f, 8f), new Color(1f, .78f, .5f), 11f, 1.2f);

        // the watch hall (middle): map table, telescope
        var map = Sub("Map Table"); map.localPosition = new Vector3(0, y, 0);
        Box("Table", new Vector3(0, .45f, 0), new Vector3(4f, .9f, 6f), woodDark, true, map); Box("Map", new Vector3(0, .915f, 0), new Vector3(3.6f, .02f, 5.6f), paper, false, map);
        Box("Model Keep", new Vector3(0, 1.1f, 0), new Vector3(.6f, .4f, .9f), stone, false, map);
        for (int i = 0; i < 6; i++) Cyl("Marker", new Vector3(-1.4f + (i % 3) * 1.4f, 1f, -2f + (i / 3) * 4f), .06f, .16f, i % 2 == 0 ? red : blue, false, 8, map);
        var scope = Sub("Telescope"); scope.localPosition = new Vector3(0, y, -HD + 2f);
        Cyl("Tripod", new Vector3(0, .6f, 0), .05f, 1.2f, wood, true, 6, scope); var tube = Cyl("Tube", new Vector3(0, 1.3f, -.2f), .09f, 1.2f, gold, false, 10, scope); tube.transform.localRotation = Quaternion.Euler(70, 0, 0);
        Banner(new Vector3(0, y + 4.6f, HD - T * .5f), Vector3.back, blue, 3f);
        Lamp("Watch Hall Light", new Vector3(0, y + 4f, 0), new Color(1f, .82f, .55f), 13f, 1.4f);

        // armory (south-east, around the arriving stairs) and captain's quarters (north-east)
        Rack(new Vector3(6.6f, y, -26f), Vector3.right); Rack(new Vector3(6.6f, y, -20f), Vector3.right); Rack(new Vector3(6.6f, y, -6f), Vector3.right);
        for (int i = 0; i < 3; i++) { var stand = Sub("Armor Stand"); stand.localPosition = new Vector3(9f, y, -26f + i * 3f); Cyl("Pole", new Vector3(0, .9f, 0), .05f, 1.8f, wood, true, 6, stand); Box("Breastplate", new Vector3(0, 1.4f, 0), new Vector3(.5f, .6f, .3f), iron, false, stand); Ball("Helm", new Vector3(0, 1.9f, 0), .3f, iron, stand); }
        Barrel(new Vector3(17f, y, -4f)); Barrel(new Vector3(16.3f, y, -3.4f)); Crate(new Vector3(9.5f, y, -2f), .9f);
        Torch(new Vector3(HW - .45f, y + 2.6f, -6f), Vector3.left, true);
        Bed(new Vector3(16.3f, y, 24f), Vector3.right, false); Rug(new Vector3(12f, y, 14f), 4f, 6f, red);
        Table(new Vector3(12f, y, 6f), 2.2f, 1.1f, true, woodDark); Chair(new Vector3(12f, y, 4.9f), Vector3.forward, red);
        Box("Captain's Papers", new Vector3(11.4f, y + .835f, 6f), new Vector3(.5f, .02f, .4f), paper, false);
        Shelf(new Vector3(HW - .5f, y, 10f), Vector3.left, 2.6f); Banner(new Vector3(HW - T * .5f, y + 4.4f, 18f), Vector3.left, red, 2.8f);
        Lamp("Captain's Light", new Vector3(12f, y + 4f, 12f), new Color(1f, .8f, .55f), 10f, 1.2f);
    }

    // ---- the roof: battlements, towers, sky-bridges ------------------------------------------------------
    void Roof()
    {
        Group("Roof - Battlements, Towers & Bridges");
        float y = YR;
        Slab("Roof", y, stone, new Rect(-17.4f, 10f, 4.8f, 9.8f));
        Rail("Roof Stair Rail", new Vector3(-17.4f, y, 10f), new Vector3(-12.6f, y, 10f), iron);
        Rail("Roof Stair Rail", new Vector3(-17.4f, y, 10f), new Vector3(-17.4f, y, 19.8f), iron);
        Rail("Roof Stair Rail", new Vector3(-12.6f, y, 10f), new Vector3(-12.6f, y, 19.8f), iron);
        // parapet and merlons around the edge
        float ph = 1.1f;
        Wall("Parapet", -HW - T * .5f, -HD, HW + T * .5f, -HD, y, ph, stone); Wall("Parapet", -HW - T * .5f, HD, HW + T * .5f, HD, y, ph, stone);
        Wall("Parapet", -HW, -HD, -HW, HD, y, ph, stone); Wall("Parapet", HW, -HD, HW, HD, y, ph, stone);
        Merlons(new Vector3(-HW, 0, -HD), new Vector3(HW, 0, -HD), y + ph, T); Merlons(new Vector3(-HW, 0, HD), new Vector3(HW, 0, HD), y + ph, T);
        Merlons(new Vector3(-HW, 0, -HD), new Vector3(-HW, 0, HD), y + ph, T); Merlons(new Vector3(HW, 0, -HD), new Vector3(HW, 0, HD), y + ph, T);
        // four corner towers, from the ground to the sky-bridges
        float r = 4.2f;
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0 ? -1 : 1) * HW, z = (i < 2 ? -1 : 1) * HD;
            var tw = Sub("Tower " + "SW SE NW NE".Split(' ')[i]); tw.localPosition = new Vector3(x, 0, z);
            Floor(Cyl("Tower", new Vector3(0, YT * .5f, 0), r, YT, stone, true, 28, tw));
            Cyl("Tower Band", new Vector3(0, Y2 - .2f, 0), r + .15f, .4f, stoneWarm, false, 28, tw); Cyl("Tower Band", new Vector3(0, Y3 - .2f, 0), r + .15f, .4f, stoneWarm, false, 28, tw);
            for (int k = 0; k < 14; k++)
            {
                float a = k * Mathf.PI * 2f / 14f; var p = new Vector3(Mathf.Cos(a) * (r - .3f), YT + .55f, Mathf.Sin(a) * (r - .3f));
                if (Mathf.Cos(a) * Mathf.Sign(x) + Mathf.Sin(a) * Mathf.Sign(z) < .35f) continue;   // keep the inner side open for the bridges and stairs
                var mer = Box("Tower Merlon", p, new Vector3(.9f, 1.1f, .6f), stone, true, tw); mer.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)));
            }
            Cyl("Flag Pole", new Vector3(0, YT + 2.5f, 0), .06f, 5f, wood, false, 6, tw);
            Box("Flag", new Vector3(.75f, YT + 4.4f, 0), new Vector3(1.4f, .9f, .03f), i % 2 == 0 ? purple : red, false, tw);
            for (int k = 0; k < 6; k++) { float a = k * Mathf.PI / 3f; Slit(new Vector3(x + Mathf.Cos(a) * r, Y3 + 2.2f, z + Mathf.Sin(a) * r), Mathf.Abs(Mathf.Cos(a)) > .5f); }
            if (i == 0 || i == 3) Brazier(new Vector3(x - Mathf.Sign(x) * 1.6f, YT, z + Mathf.Sign(z) * 1.6f));
        }
        // sky-bridges joining the tower tops along all four sides
        float bw = 3f;
        SkyBridge(new Vector3(-HW + r, YT, -HD), new Vector3(HW - r, YT, -HD), bw);
        SkyBridge(new Vector3(-HW + r, YT, HD), new Vector3(HW - r, YT, HD), bw);
        SkyBridge(new Vector3(-HW, YT, -HD + r), new Vector3(-HW, YT, HD - r), bw);
        SkyBridge(new Vector3(HW, YT, -HD + r), new Vector3(HW, YT, HD - r), bw);
        // stairs from the roof up to two of the towers
        Stairs("Stairs Up (to the SW Tower)", new Vector3(-15.5f, y, -11f), Vector3.back, YT - YR, 2.5f, stone);
        Floor(BoxMinMax("Tower Landing", -16.75f, YT - .4f, -25.2f, -14.25f, YT, -11f - 30 * .33f, stone));
        Stairs("Stairs Up (to the NE Tower)", new Vector3(15.5f, y, 11f), Vector3.forward, YT - YR, 2.5f, stone);
        Floor(BoxMinMax("Tower Landing", 14.25f, YT - .4f, 11f + 30 * .33f, 16.75f, YT, 25.2f, stone));
        Brazier(new Vector3(-10f, y, -24f)); Brazier(new Vector3(10f, y, 24f));
    }
    void SkyBridge(Vector3 a, Vector3 b, float w)
    {
        var d = b - a; float len = d.magnitude; var dir = d / len; bool alongX = Mathf.Abs(dir.x) > .5f;
        var mid = (a + b) * .5f;
        Floor(Box("Sky-Bridge Deck", mid + Vector3.down * .25f, alongX ? new Vector3(len + .4f, .5f, w) : new Vector3(w, .5f, len + .4f), stone));
        var side = alongX ? Vector3.forward : Vector3.right;
        Rail("Sky-Bridge Rail", a + side * (w * .5f - .1f), b + side * (w * .5f - .1f), iron);
        Rail("Sky-Bridge Rail", a - side * (w * .5f - .1f), b - side * (w * .5f - .1f), iron);
        int piers = Mathf.Max(1, Mathf.RoundToInt(len / 9f));
        for (int i = 1; i < piers; i++) { var p = a + dir * (len * i / piers); Box("Bridge Pier", new Vector3(p.x, (YR + 1.1f + YT - .5f) * .5f, p.z), new Vector3(1f, YT - .5f - YR - 1.1f, 1f), stone); }
        for (int i = 0; i <= piers; i++) { var p = a + dir * (len * i / piers); Box("Lantern Post", p + side * (w * .5f - .1f) + Vector3.up * 1.2f, new Vector3(.12f, 2.4f, .12f), iron, false); Ball("Lantern", p + side * (w * .5f - .1f) + Vector3.up * 2.5f, .25f, flame); }
    }

    // ---- outside: grass, path, sun --------------------------------------------------------------------------
    void Grounds()
    {
        Group("Grounds");
        float e = groundsExtent;
        SlabArea("Grass", Y1 - .02f, grass, -e, e, -e, e, new Rect(-HW - T * .5f, -HD - T * .5f, HW * 2f + T, HD * 2f + T));
        Box("Path", new Vector3(0, Y1 + .015f, -HD - 25f), new Vector3(4.5f, .03f, 50f), path, false);
        // trim between floors on the outside
        for (int k = 0; k < 2; k++)
        {
            float yy = k == 0 ? Y2 - .2f : Y3 - .2f;
            Box("String Course", new Vector3(0, yy, -HD - T * .5f - .1f), new Vector3(HW * 2f + T + .4f, .35f, .2f), stoneWarm, false);
            Box("String Course", new Vector3(0, yy, HD + T * .5f + .1f), new Vector3(HW * 2f + T + .4f, .35f, .2f), stoneWarm, false);
            Box("String Course", new Vector3(-HW - T * .5f - .1f, yy, 0), new Vector3(.2f, .35f, HD * 2f + T + .4f), stoneWarm, false);
            Box("String Course", new Vector3(HW + T * .5f + .1f, yy, 0), new Vector3(.2f, .35f, HD * 2f + T + .4f), stoneWarm, false);
        }
        for (int side = -1; side <= 1; side += 2)   // two guard posts on the approach
        {
            var post = Sub(side < 0 ? "Guard Post West" : "Guard Post East"); post.localPosition = new Vector3(side * 6.5f, Y1, -HD - 12f);
            Box("Post Floor", new Vector3(0, .15f, 0), new Vector3(3.2f, .3f, 3.2f), stone, true, post);
            for (int i = 0; i < 4; i++) Box("Post Pillar", new Vector3((i % 2 == 0 ? -1 : 1) * 1.4f, 1.55f, (i < 2 ? -1 : 1) * 1.4f), new Vector3(.3f, 2.5f, .3f), woodDark, true, post);
            Box("Post Roof", new Vector3(0, 2.95f, 0), new Vector3(3.6f, .3f, 3.6f), woodDark, true, post);
            Box("Post Wall", new Vector3(side * 1.45f, 1.1f, 0), new Vector3(.2f, 1.6f, 2.8f), stone, true, post);
            Banner(new Vector3(side * 1.3f, 2.7f, 0), new Vector3(-side, 0, 0), red, 1.6f);
            Brazier(new Vector3(side * 6.5f - side * 2.6f, Y1, -HD - 12f + 2.4f));
        }
        Torch(new Vector3(-3.4f, Y1 + 3f, -HD - T * .5f - .05f), Vector3.back, true); Torch(new Vector3(3.4f, Y1 + 3f, -HD - T * .5f - .05f), Vector3.back, false);
        bool hasSun = false;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) hasSun = true;
        if (!hasSun)
        {
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.transform.SetParent(root, false);
            sun.type = LightType.Directional; sun.color = new Color(1f, .93f, .82f); sun.intensity = 1.1f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f); RenderSettings.sun = sun;
        }
    }

    // ---- the dungeon key -----------------------------------------------------------------------------------
    void DungeonKey()
    {
        Vector3 at = keySpot == KeySpot.GuardOffice_Floor1 ? new Vector3(-12.3f, Y1 + .84f, -20f)
                   : keySpot == KeySpot.RoyalBedchamber_Floor2 ? new Vector3(-11.9f, Y2 + 1.03f, 14.4f)
                   : new Vector3(12.6f, Y3 + .84f, 6.1f);
        group = root;
        var key = new GameObject("Dungeon Key").transform; key.SetParent(root, false); key.localPosition = at; key.localRotation = Quaternion.Euler(0, 30, 0);
        Box("Shaft", new Vector3(0, .02f, 0), new Vector3(.32f, .035f, .035f), gold, false, key);
        var bow = Cyl("Bow", new Vector3(-.2f, .02f, 0), .07f, .035f, gold, false, 12, key);
        Box("Bit", new Vector3(.14f, .02f, .05f), new Vector3(.05f, .035f, .08f), gold, false, key); Box("Bit", new Vector3(.08f, .02f, .04f), new Vector3(.03f, .035f, .06f), gold, false, key);
        Lamp("Key Glint", new Vector3(0, .3f, 0), new Color(1f, .85f, .5f), 1.5f, .6f, key).lightmapBakeType = LightmapBakeType.Realtime;
        key.gameObject.AddComponent<BoxCollider>().size = new Vector3(.5f, .12f, .2f);
        var it = AddByName(key.gameObject, "ShardlightInteractable");
        if (it)
        {
            var so = new SerializedObject(it);
            var kind = so.FindProperty("kind"); if (kind != null) kind.enumValueIndex = 0;   // Item
            Set(so, "displayName", "Dungeon Key"); Set(so, "itemId", "dungeon_key");
            Set(so, "description", "A heavy iron key. It opens the grate over the stairs to the cells below the guard station.");
            var drop = so.FindProperty("dropToGround"); if (drop != null) drop.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ---- golem sentries on the roof ------------------------------------------------------------------------
    void PlaceGolems(UnityEngine.SceneManagement.Scene scene) => PlaceRoofSentries(scene, root);
    public static void PlaceRoofSentries(UnityEngine.SceneManagement.Scene scene, Transform root)
    {
        GameObject prefab = null;
        foreach (var guid in AssetDatabase.FindAssets("Golem Guard t:Prefab"))
        {
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (p && p.name.StartsWith("Golem Guard")) { prefab = p; break; }
        }
        if (!prefab) { Debug.LogWarning("Castle Keep: no 'Golem Guard' prefab found, so no sentries were placed."); return; }
        Vector3[][] routes =
        {
            new[] { new Vector3(-9f, YR, -22f), new Vector3(-9f, YR, 2f), new Vector3(0f, YR, 5f), new Vector3(0f, YR, -22f) },
            new[] { new Vector3(9f, YR, 22f), new Vector3(9f, YR, -2f), new Vector3(0f, YR, -6f), new Vector3(0f, YR, 22f) },
        };
        for (int g = 0; g < routes.Length; g++)
        {
            var route = new GameObject("Sentry Route " + (char)('A' + g)).transform; route.SetParent(root, false);
            var pts = new Transform[routes[g].Length];
            for (int i = 0; i < pts.Length; i++) { pts[i] = new GameObject("Point " + (i + 1)).transform; pts[i].SetParent(route, false); pts[i].localPosition = routes[g][i]; }
            var golem = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            golem.name = "Roof Sentry " + (char)('A' + g);
            golem.transform.SetPositionAndRotation(pts[0].position, root.rotation);
            foreach (var mb in golem.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb && mb.GetType().Name == "GolemGuardAI") { var so = new SerializedObject(mb); SetArray(so, "guardPoints", pts); so.ApplyModifiedPropertiesWithoutUndo(); }
        }
    }

    // ---- teleport areas for VR controllers (XRI), if the package is there -----------------------------------
    void AddTeleportAreas()
    {
        var t = FindType("UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationArea") ?? FindType("UnityEngine.XR.Interaction.Toolkit.TeleportationArea");
        if (t == null) return;
        foreach (var f in floors) if (f && f.GetComponent<Collider>() && !f.GetComponent(t)) f.AddComponent(t);
    }

    // =====================================================================================================
    //  whole scene
    // =====================================================================================================
    void CreateScene()
    {
        string name = sceneName.Trim();
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
        string folder = AssetDatabase.IsValidFolder("Assets/GAME SCENES") ? "Assets/GAME SCENES" : "Assets";
        string path = folder + "/" + name + ".unity";
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (File.Exists(path) && !EditorUtility.DisplayDialog("Scene already exists", path + " already exists. Replace it with a new castle?", "Replace", "Cancel")) return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        foreach (var go in scene.GetRootGameObjects()) if (go.GetComponent<Camera>()) Object.DestroyImmediate(go);   // the player brings its own camera
        foreach (var go in scene.GetRootGameObjects()) { var l = go.GetComponent<Light>(); if (l && l.type == LightType.Directional) { l.transform.rotation = Quaternion.Euler(42f, -35f, 0f); l.color = new Color(1f, .93f, .82f); RenderSettings.sun = l; } }
        Selection.activeTransform = null;

        EditorUtility.DisplayProgressBar("Castle Keep", "Building three floors, the cells and the roof...", .3f);
        try
        {
            BuildAt(Vector3.zero);
            if (ruinedLook) Ruin();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            if (ruinedLook)
            {
                RenderSettings.ambientSkyColor = new Color(.32f, .36f, .46f); RenderSettings.ambientEquatorColor = new Color(.24f, .25f, .29f); RenderSettings.ambientGroundColor = new Color(.1f, .1f, .12f);
                RenderSettings.fogColor = new Color(.42f, .46f, .54f); RenderSettings.fogDensity = .011f;
                if (RenderSettings.sun) { RenderSettings.sun.color = new Color(.75f, .82f, 1f); RenderSettings.sun.intensity = .7f; }
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(.5f, .52f, .6f); RenderSettings.ambientEquatorColor = new Color(.42f, .38f, .34f); RenderSettings.ambientGroundColor = new Color(.2f, .18f, .16f);
                RenderSettings.fogColor = new Color(.55f, .6f, .68f); RenderSettings.fogDensity = .006f;
            }
            EditorSceneManager.SaveScene(scene, path);
            EditorUtility.DisplayProgressBar("Castle Keep", "Baking the NavMesh...", .7f);
            bool baked = BakeNavMesh(folder, name);   // before the player and golems, so they don't carve holes in it
            GameObject player = null;
            foreach (var guid in AssetDatabase.FindAssets("Explorer Player t:Prefab"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab && prefab.name == "Explorer Player") { player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene); break; }
            }
            var start = root.Find("Player Start");
            if (player && start) player.transform.SetPositionAndRotation(start.position, root.rotation);
            if (player) FixNearClip(player.transform);
            if (golems) PlaceGolems(scene);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene, path);

            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(e => e.path == path)) { list.Add(new EditorBuildSettingsScene(path, true)); EditorBuildSettings.scenes = list.ToArray(); }

            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Castle scene ready",
                "Saved " + path + " and added it to Build Profiles.\n\n"
                + (player ? "You start in the foyer, facing the fountain.\n" : "Couldn't find the Explorer Player prefab: drag your player in and put it at \"Player Start\".\n")
                + (baked ? "NavMesh baked on every floor and the roof.\n" : "Couldn't bake the NavMesh: select \"NavMesh (castle)\" and press Bake.\n")
                + "The Dungeon Key is " + KeyWhere() + ".\n"
                + (bakedLights ? "\nLights are baked: Window > Rendering > Lighting > Generate Lighting.\n" : "")
                + "\nTo reach it in the story, add \"" + name + "\" to the chapter list in Story.cs.", "OK");
        }
        finally { EditorUtility.ClearProgressBar(); }
    }

    public static bool BakeNavMesh(string folder, string sceneName)
    {
        var surfaceType = FindType("Unity.AI.Navigation.NavMeshSurface");
        var go = new GameObject("NavMesh (castle)");
        if (surfaceType == null) return false;
        var surface = go.AddComponent(surfaceType);
        try
        {
            var geo = surfaceType.GetProperty("useGeometry");   // walk on colliders (the smooth stair ramps), not on the step meshes
            if (geo != null) geo.SetValue(surface, System.Enum.ToObject(geo.PropertyType, 1));
            surfaceType.GetMethod("BuildNavMesh").Invoke(surface, null);
            var prop = surfaceType.GetProperty("navMeshData");
            var data = prop.GetValue(surface) as Object;
            if (!data) return false;
            string dir = folder + "/" + sceneName;
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(folder, sceneName);
            string asset = dir + "/NavMesh.asset";
            AssetDatabase.DeleteAsset(asset); AssetDatabase.CreateAsset(data, asset);
            prop.SetValue(surface, data); EditorUtility.SetDirty(surface);
            return true;
        }
        catch (System.Exception e) { Debug.LogWarning("Castle Keep: NavMesh bake failed (" + e.GetBaseException().Message + "). Select \"NavMesh (castle)\" and press Bake."); return false; }
    }

    /// Old NavMesh surfaces off (undoable), a fresh bake of this scene saved in the scene's own folder.
    public static void RebakeThisScene(bool tellMe)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path)) { if (tellMe) EditorUtility.DisplayDialog("Save the scene first", "Save this scene once, then rebake, so the NavMesh has a folder to live in.", "OK"); return; }
        int off = 0; var paused = new List<GameObject>();
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go.name == "NavMesh (castle)") { Undo.DestroyObjectImmediate(go); continue; }
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb && mb.GetType().Name == "NavMeshSurface" && mb.gameObject.name != "NavMesh (castle)") { Undo.RecordObject(mb, "Old NavMesh off"); mb.enabled = false; off++; }
            bool mover = go.name.StartsWith("Explorer Player");
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb && mb.GetType().Name == "GolemGuardAI") mover = true;
            if (mover && go.activeSelf) { go.SetActive(false); paused.Add(go); }   // player and golems out of the way while baking
        }
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))   // a castle's old bake object lives under the castle
            if (t && t.name == "NavMesh (castle)") Undo.DestroyObjectImmediate(t.gameObject);
        bool ok;
        try { ok = BakeNavMesh(Path.GetDirectoryName(scene.path).Replace('\\', '/'), scene.name + " Castle"); }
        finally { foreach (var g in paused) if (g) g.SetActive(true); }
        EditorSceneManager.MarkSceneDirty(scene);
        if (tellMe || !ok)
            EditorUtility.DisplayDialog("NavMesh", ok ? "Fresh NavMesh baked for " + scene.name + (off > 0 ? " (" + off + " old NavMesh surface" + (off > 1 ? "s" : "") + " switched off)" : "") + ". Save the scene (Ctrl+S)." : "Couldn't bake: is the AI Navigation package installed?", "OK");
    }

    /// The player camera's near clip was set for a quarter-size player; 5 cm keeps depth precise (no flickering surfaces).
    public static void FixNearClip(Transform player)
    {
        if (!player) return;
        foreach (var cam in player.GetComponentsInChildren<Camera>(true))
            if (cam.nearClipPlane < .05f) { Undo.RecordObject(cam, "Near clip"); cam.nearClipPlane = .05f; EditorUtility.SetDirty(cam); }
    }

    // =====================================================================================================
    //  helpers
    // =====================================================================================================
    static System.Type FindType(string fullName)
    {
        foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies()) { var t = a.GetType(fullName); if (t != null) return t; }
        return null;
    }
    static Component AddByName(GameObject go, string typeName)   // so the tool still compiles if a runtime script is missing
    {
        var t = FindType(typeName);
        if (t == null) { Debug.LogWarning("Castle Keep: " + typeName + ".cs isn't in the project, so '" + go.name + "' was built without it."); return null; }
        return go.AddComponent(t);
    }
    static void Set(SerializedObject so, string prop, string value) { var p = so.FindProperty(prop); if (p != null) p.stringValue = value; }
    static void SetArray(SerializedObject so, string prop, Object[] items)
    {
        var p = so.FindProperty(prop); if (p == null) return;
        p.arraySize = items.Length; for (int i = 0; i < items.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }

    static void Remove()
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t && t.parent == null && t.name == RootName) Undo.DestroyObjectImmediate(t.gameObject);
    }
}