// Tools > Shardlight > Fill Scene (Scatter)
// Fills an area with your own trees, bushes, ferns, grass, flowers, mushrooms and rocks so a scene stops looking empty.
//   1. Open a scene. Select the thing at the middle (the castle, a camp...) or leave nothing selected to use the Scene view centre.
//   2. Press "Find my vegetation" (it fills the lists from the packs in your project), set the sizes, press "Fill".
//   3. Don't like it? "Re-roll" tries another layout. "Clear" removes everything this tool placed. Ctrl+Z works too.
// Placement looks natural: trees grow in clumps (thicker toward the edges, framing the play area), bushes and ferns gather
// around the trees, grass and flowers fill the gaps, rocks are scattered and tilted to the ground. Nothing lands inside the
// keep-clear zone, on steep slopes, on top of other objects, or too close to the things listed under "Keep clear of".
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class ShardlightScatter : EditorWindow
{
    [System.Serializable] class Group
    {
        public string name; public List<GameObject> prefabs = new List<GameObject>();
        public int count; public Vector2 height; public float spacing; public bool alignToGround, keepColliders, nearTrees;   // height = how tall it ends up, in metres
        public bool open = true;
    }
    readonly List<Group> groups = new List<Group>
    {
        new Group { name = "Trees",            count = 60,  height = new Vector2(5f, 9f),     spacing = 4f,   keepColliders = true },
        new Group { name = "Bushes and ferns", count = 140, height = new Vector2(.5f, 1.3f),  spacing = 1.2f, nearTrees = true },
        new Group { name = "Grass and flowers",count = 260, height = new Vector2(.15f, .45f), spacing = .6f },
        new Group { name = "Rocks",            count = 45,  height = new Vector2(.4f, 2.2f),  spacing = 2.5f, alignToGround = true, keepColliders = true },
    };
    float sceneScale = 1f, radius = 60f, keepClear = 14f, edgeFraming = .6f, maxSlope = 35f, clumping = .6f; int seed = 1;
    Vector3 centre; bool centreSet;
    readonly List<GameObject> avoid = new List<GameObject>();
    LayerMask ground = ~0;
    Vector2 scroll;
    const string RootName = "Scatter (Shardlight)";

    [MenuItem("Tools/Shardlight/Fill Scene (Scatter)")]
    static void Open() => GetWindow<ShardlightScatter>("Fill Scene");

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox("Fills the area around the middle of your scene with your own vegetation and rocks. Everything goes under \"" + RootName + "\" and can be cleared or undone.", MessageType.None);

        EditorGUILayout.LabelField("Area", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("Middle", centreSet ? centre.ToString("F0") : "(selected object or Scene view centre)");
            if (GUILayout.Button("Use selection / view", GUILayout.Width(150))) { centre = PickCentre(); centreSet = true; SceneView.RepaintAll(); }
        }
        radius = EditorGUILayout.Slider(new GUIContent("Fill radius (m)", "How far out from the middle to fill."), radius, 10f, 300f);
        keepClear = EditorGUILayout.Slider(new GUIContent("Keep clear (m)", "Nothing is placed this close to the middle (the castle, a clearing)."), keepClear, 0f, radius * .8f);
        edgeFraming = EditorGUILayout.Slider(new GUIContent("Thicker at the edges", "0 = even everywhere. Higher = denser toward the edge, framing the play area and hiding the empty beyond."), edgeFraming, 0f, 1f);
        clumping = EditorGUILayout.Slider(new GUIContent("Clumping", "0 = evenly sprinkled. Higher = natural groves and clearings."), clumping, 0f, 1f);
        maxSlope = EditorGUILayout.Slider(new GUIContent("Steepest ground (°)", "Nothing grows on slopes steeper than this."), maxSlope, 5f, 70f);
        ground = LayerMaskField(new GUIContent("Ground layers", "Which layers count as ground."), ground);
        sceneScale = EditorGUILayout.Slider(new GUIContent("Scene scale", "1 = real-world size (a person is 1.7 m). If your castle was built smaller or bigger than life, match it here: e.g. 0.5 makes everything half size."), sceneScale, .1f, 3f);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Keep clear of (paths, walls, the spawn point...)", EditorStyles.boldLabel);
        for (int i = 0; i < avoid.Count; i++)
            using (new EditorGUILayout.HorizontalScope())
            {
                avoid[i] = (GameObject)EditorGUILayout.ObjectField(avoid[i], typeof(GameObject), true);
                if (GUILayout.Button("x", GUILayout.Width(22))) { avoid.RemoveAt(i); break; }
            }
        if (GUILayout.Button("Add selected objects")) foreach (var g in Selection.gameObjects) if (!avoid.Contains(g)) avoid.Add(g);

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("What to place", EditorStyles.boldLabel);
            if (GUILayout.Button("Find my vegetation", GUILayout.Width(150))) FindPrefabs();
        }
        foreach (var g in groups)
        {
            g.open = EditorGUILayout.Foldout(g.open, $"{g.name}  ({g.prefabs.Count} models, {g.count} to place)", true);
            if (!g.open) continue;
            EditorGUI.indentLevel++;
            g.count = EditorGUILayout.IntSlider("How many", g.count, 0, 800);
            g.height = MinMax("Height (m)", g.height, .05f, 25f);
            g.spacing = EditorGUILayout.Slider(new GUIContent("Space between (m)"), g.spacing, .2f, 12f);
            for (int i = 0; i < g.prefabs.Count; i++)
                using (new EditorGUILayout.HorizontalScope())
                {
                    g.prefabs[i] = (GameObject)EditorGUILayout.ObjectField(g.prefabs[i], typeof(GameObject), false);
                    if (GUILayout.Button("x", GUILayout.Width(22))) { g.prefabs.RemoveAt(i); break; }
                }
            var add = (GameObject)EditorGUILayout.ObjectField("Add model", null, typeof(GameObject), false);
            if (add) g.prefabs.Add(add);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space();
        int total = 0; foreach (var g in groups) total += g.prefabs.Count > 0 ? g.count : 0;
        EditorGUILayout.HelpBox(total > 700 ? $"{total} objects: heavy for Quest. Try fewer grass/flowers or a smaller radius."
                                            : $"{total} objects. Fine for Quest (they're marked static so Unity can batch them).", total > 700 ? MessageType.Warning : MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Fill", GUILayout.Height(30))) Fill();
            if (GUILayout.Button("Re-roll", GUILayout.Height(30))) { seed++; Fill(); }
            if (GUILayout.Button("Clear", GUILayout.Height(30))) Clear();
        }
        EditorGUILayout.EndScrollView();
    }

    void OnEnable() { SceneView.duringSceneGui += Draw; }
    void OnDisable() { SceneView.duringSceneGui -= Draw; }
    void Draw(SceneView v)   // shows the fill area and the keep-clear circle in the Scene view
    {
        var c = centreSet ? centre : PickCentre();
        Handles.color = new Color(.4f, 1f, .5f, .8f); Handles.DrawWireDisc(c, Vector3.up, radius);
        Handles.color = new Color(1f, .6f, .3f, .9f); Handles.DrawWireDisc(c, Vector3.up, keepClear);
    }

    static Vector3 PickCentre()
    {
        if (Selection.activeTransform) return Selection.activeTransform.position;
        var v = SceneView.lastActiveSceneView;
        return v ? v.pivot : Vector3.zero;
    }

    // ---------------------------------------------------------------- filling
    void Fill()
    {
        Clear(); heights.Clear();
        var c = centreSet ? centre : PickCentre();
        var root = new GameObject(RootName); Undo.RegisterCreatedObjectUndo(root, "Fill scene");
        root.transform.position = c;
        var rnd = new System.Random(seed);
        float nx = (float)rnd.NextDouble() * 1000f, nz = (float)rnd.NextDouble() * 1000f;
        var avoidBounds = new List<Bounds>();
        foreach (var a in avoid) if (a) foreach (var r in a.GetComponentsInChildren<Renderer>()) { var b = r.bounds; b.Expand(1.5f); avoidBounds.Add(b); }
        var trees = new List<Vector3>();
        var placed = new List<(Vector3 p, float r)>();
        int made = 0;

        foreach (var g in groups)
        {
            if (g.prefabs.Count == 0 || g.count == 0) continue;
            var parent = new GameObject(g.name).transform; parent.SetParent(root.transform, false);
            int done = 0, tries = 0;
            while (done < g.count && tries++ < g.count * 40)
            {
                Vector3 p;
                if (g.nearTrees && trees.Count > 0 && rnd.NextDouble() < .7)   // bushes and ferns gather around trees
                {
                    var t = trees[rnd.Next(trees.Count)]; float a = (float)rnd.NextDouble() * Mathf.PI * 2f, d = 1.5f + (float)rnd.NextDouble() * 4f;
                    p = t + new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                }
                else
                {
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f, u = (float)rnd.NextDouble();
                    float d = Mathf.Sqrt(Mathf.Lerp(keepClear * keepClear / (radius * radius), 1f, u)) * radius;   // even over the ring's area
                    p = c + new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                }
                float dist = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(c.x, c.z));
                if (dist < keepClear || dist > radius) continue;

                // how likely something grows here: groves (noise) and thicker toward the edge
                float noise = Mathf.PerlinNoise(nx + p.x * .045f, nz + p.z * .045f);
                float edge = Mathf.InverseLerp(keepClear, radius, dist);
                float chance = Mathf.Lerp(1f, Mathf.SmoothStep(0f, 1f, (noise - .25f) / .5f), clumping) * Mathf.Lerp(1f, .35f + edge, edgeFraming);
                if (g.name.StartsWith("Rocks")) chance = .6f + .4f * edge;   // rocks don't follow groves
                if (rnd.NextDouble() > chance) continue;

                // find the ground under it
                if (!Physics.Raycast(new Vector3(p.x, c.y + 500f, p.z), Vector3.down, out var hit, 2000f, ground, QueryTriggerInteraction.Ignore)) continue;
                if (hit.transform.IsChildOf(root.transform)) continue;
                if (Vector3.Angle(hit.normal, Vector3.up) > maxSlope) continue;
                if (hit.collider.attachedRigidbody) continue;                                        // not on props that move
                if (hit.point.y > c.y + 12f * sceneScale) continue;                                               // not on rooftops or tree canopies
                bool blocked = false;
                foreach (var b in avoidBounds) if (b.Contains(new Vector3(hit.point.x, b.center.y, hit.point.z))) { blocked = true; break; }
                if (blocked) continue;
                foreach (var q in placed) if ((q.p - hit.point).sqrMagnitude < Mathf.Pow(Mathf.Max(g.spacing * sceneScale, q.r), 2)) { blocked = true; break; }
                if (blocked) continue;

                var prefab = g.prefabs[rnd.Next(g.prefabs.Count)]; if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                float want = Mathf.Lerp(g.height.x, g.height.y, (float)rnd.NextDouble()) * sceneScale;
                float s = want / Mathf.Max(.01f, NativeHeight(prefab));                              // every pack ends up the same real size
                var up = g.alignToGround ? Vector3.Slerp(Vector3.up, hit.normal, .7f) : Vector3.up;
                go.transform.SetPositionAndRotation(hit.point - up * (g.alignToGround ? .15f * s : 0f),
                    Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0));
                go.transform.localScale = prefab.transform.localScale * s;
                if (!g.keepColliders) foreach (var col in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);   // you walk through grass and ferns
                foreach (var tr in go.GetComponentsInChildren<Transform>(true))                    // static so Unity batches them (cheap on Quest)
                    GameObjectUtility.SetStaticEditorFlags(tr.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                placed.Add((hit.point, g.spacing * sceneScale * .5f));
                if (g.name == "Trees") trees.Add(hit.point);
                done++; made++;
            }
        }
        Selection.activeGameObject = root;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log($"Fill Scene: placed {made} objects under \"{RootName}\". Re-roll for another layout, Clear to remove.");
    }

    readonly Dictionary<GameObject, float> heights = new Dictionary<GameObject, float>();
    float NativeHeight(GameObject prefab)   // how tall the model is at its own scale, in metres
    {
        if (heights.TryGetValue(prefab, out var h)) return h;
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(prefab); tmp.transform.position = new Vector3(0, -10000, 0);
        bool any = false; var b = new Bounds();
        foreach (var r in tmp.GetComponentsInChildren<Renderer>()) { if (r is ParticleSystemRenderer) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        Object.DestroyImmediate(tmp);
        return heights[prefab] = any ? b.size.y : 1f;
    }

    static void Clear()
    {
        foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (go && go.parent == null && go.name == RootName) Undo.DestroyObjectImmediate(go.gameObject);
    }

    // ---------------------------------------------------------------- finding the project's vegetation
    readonly List<string> pink = new List<string>();
    static bool Pink(GameObject go)   // a material URP can't draw renders bright pink
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (!m || !m.shader) return true;
                var n = m.shader.name;
                if (!m.shader.isSupported || n == "Hidden/InternalErrorShader" || n == "Standard" || n.StartsWith("Legacy Shaders/") || n.StartsWith("Nature/")) return true;
            }
        return false;
    }
    void FindPrefabs()
    {
        foreach (var g in groups) g.prefabs.Clear();
        pink.Clear();
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid); var n = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            var p = path.ToLowerInvariant();
            if (p.Contains("/demo") || p.Contains("sample") || p.Contains("/xr") || p.Contains("projector") || n.Contains("terrain") || n.Contains("cliff")) continue;
            int k = n.Contains("tree") || n.Contains("birch") || n.Contains("pine") || n.Contains("oak") || n.Contains("maple") ? 0
                  : n.Contains("bush") || n.Contains("fern") || n.Contains("shrub") ? 1
                  : n.Contains("grass") || n.Contains("flower") || n.Contains("mushroom") || n.Contains("plant") ? 2
                  : n.StartsWith("rock") || n.Contains("stone") || n.Contains("boulder") ? 3 : -1;
            if (k < 0) continue;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!go || !go.GetComponentInChildren<Renderer>()) continue;
            if (Pink(go)) { pink.Add(path); continue; }
            groups[k].prefabs.Add(go);
        }
        int all = 0; foreach (var g in groups) all += g.prefabs.Count;
        Debug.Log($"Fill Scene: found {all} models. Remove any you don't want with the x buttons.");
        if (pink.Count > 0) Debug.LogWarning("Fill Scene: skipped " + pink.Count + " models that show up pink (their materials use a shader URP can't draw):\n  " + string.Join("\n  ", pink)
            + "\nFix: select their materials and use Edit > Rendering > Materials > Convert Selected Built-in Materials to URP, then press Find my vegetation again.");
    }

    // ---------------------------------------------------------------- small UI helpers
    static Vector2 MinMax(string label, Vector2 v, float lo, float hi)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel(label);
            float a = v.x, b = v.y; a = EditorGUILayout.FloatField(a, GUILayout.Width(40));
            EditorGUILayout.MinMaxSlider(ref a, ref b, lo, hi); b = EditorGUILayout.FloatField(b, GUILayout.Width(40));
            return new Vector2(Mathf.Clamp(a, lo, b), Mathf.Clamp(b, a, hi));
        }
    }
    static LayerMask LayerMaskField(GUIContent label, LayerMask mask)
    {
        var names = UnityEditorInternal.InternalEditorUtility.layers;
        int m = 0; for (int i = 0; i < names.Length; i++) if ((mask.value & (1 << LayerMask.NameToLayer(names[i]))) != 0) m |= 1 << i;
        m = EditorGUILayout.MaskField(label, m, names);
        int r = 0; for (int i = 0; i < names.Length; i++) if ((m & (1 << i)) != 0) r |= 1 << LayerMask.NameToLayer(names[i]);
        return r;
    }
}