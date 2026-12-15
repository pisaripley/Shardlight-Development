#if UNITY_EDITOR
// Tools > Shard > Beautify
// Dresses each level so it feels like a place, not a test scene:
//   Outdoor levels - a far meadow under the horizon so the world never ends at a plane's edge, a ring of distant
//                    mountains and a tree line framing the play area, and ground cover (grass, flowers, ferns,
//                    mushrooms, rocks) clumped naturally where the player walks. The ground gets a real meadow
//                    material instead of green-tinted stone.
//   Halls         - every torch gets its flame and a warm flickering light; the great hall gets its missing back
//                   wall and ceiling.
// Everything added goes under "Dressing (Shard)" in the scene: run it again to rebuild, "Remove" to take it all out.
// Ground cover keeps clear of anything with a collider (walls, doors, levers, shards, golems' paths stay as they are),
// of the player start, and of steep slopes. Small plants sit on the "Detail" layer, which the game stops drawing
// beyond 35 m (ShardWorldLook), so dense grass stays cheap on Quest. Same seed each time: the same layout.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class ShardWorldDresser
{
    const string RootName = "Dressing (Shard)";
    static Transform current;
    const string Folder = "Assets/Shardlight Generated/Dressing";
    public const string DetailLayer = "Detail";

    class Recipe
    {
        public bool outdoor = true;
        public Vector2 centre; public float play = 60f;            // ground cover and tree line are placed around this area
        public float treeInner = 1.05f, treeOuter = 1.6f;          // tree line, as multiples of play
        public int trees = 120, mountains = 12; public float mountainDistance = 3.6f;
        public int grass = 1400, flowers = 260, ferns = 220, bushes = 110, mushrooms = 60, rocks = 70;
        public string[] treePrefabs = { Conifer1, Conifer2, Birch, Maple };
        public bool meadow = true;                                 // swap the green-tinted stone ground for grass
        public Color farGround = new Color(.28f, .36f, .2f);
        public int seed = 1;
    }
    const string Skog = "Assets/Skog/Prefabs/";
    const string Conifer1 = Skog + "Conifers/Conifer_01.prefab", Conifer2 = Skog + "Conifers/Conifer_02.prefab", Birch = Skog + "Birch/Birch.prefab", Maple = Skog + "Maple/Maple.prefab";

    static readonly Dictionary<string, Recipe> Recipes = new Dictionary<string, Recipe>
    {
        ["Forest"] = new Recipe { centre = new Vector2(0f, 0f), play = 52f, treeInner = 1.05f, treeOuter = 1.9f, trees = 160, mountains = 10, mountainDistance = 3.4f,
                                  grass = 1500, flowers = 200, ferns = 380, bushes = 140, mushrooms = 140, rocks = 60, meadow = false, farGround = new Color(.2f, .28f, .14f), seed = 11 },
        ["Prologue Castle"] = new Recipe { centre = new Vector2(-5f, -18f), play = 95f, trees = 220, mountains = 14, grass = 1600, flowers = 240, ferns = 220, bushes = 130, mushrooms = 50, rocks = 80, seed = 21 },
        ["Ancient Ruins"] = new Recipe { centre = new Vector2(-3f, -13f), play = 95f, trees = 200, mountains = 14, grass = 1500, flowers = 320, ferns = 200, bushes = 130, mushrooms = 40, rocks = 110,
                                         treePrefabs = new[] { Maple, Birch, Conifer1 }, farGround = new Color(.34f, .36f, .22f), seed = 41 },
        ["Climax Ancient Ruins"] = new Recipe { centre = new Vector2(-2f, 8f), play = 68f, trees = 170, mountains = 14, grass = 1300, flowers = 160, ferns = 160, bushes = 100, mushrooms = 30, rocks = 120,
                                                treePrefabs = new[] { Conifer1, Conifer2, Birch }, meadow = false, farGround = new Color(.25f, .24f, .16f), seed = 51 },
        ["Castle Keep"] = new Recipe { centre = new Vector2(0f, 0f), play = 92f, treeInner = 1.0f, treeOuter = 1.5f, trees = 180, mountains = 12, grass = 1100, flowers = 220, ferns = 140, bushes = 90, mushrooms = 30, rocks = 60, seed = 31 },
        ["Ruins Interior"] = new Recipe { centre = new Vector2(10f, 5f), play = 92f, treeInner = 1.0f, treeOuter = 1.5f, trees = 180, mountains = 12, grass = 1100, flowers = 90, ferns = 220, bushes = 110, mushrooms = 80, rocks = 120,
                                          treePrefabs = new[] { Conifer1, Conifer2, Birch }, seed = 61 },
        ["Castle Interior"] = new Recipe { outdoor = false },
        ["Ruins Castle Interior"] = new Recipe { outdoor = false },
    };
    public static readonly string[] Levels = { "Prologue Castle", "Forest", "Ancient Ruins", "Climax Ancient Ruins", "Castle Keep", "Ruins Interior", "Castle Interior", "Ruins Castle Interior" };

    [MenuItem("Tools/Shard/Beautify/Dress This Level")]
    static void DressThis()
    {
        var s = EditorSceneManager.GetActiveScene();
        if (!Recipes.ContainsKey(s.name)) { EditorUtility.DisplayDialog("Beautify", "No dressing recipe for \"" + s.name + "\".\nLevels: " + string.Join(", ", Levels), "OK"); return; }
        Debug.Log(Dress(s.name));
    }

    [MenuItem("Tools/Shard/Beautify/Dress All Levels")]
    static void DressAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        foreach (var n in Levels) Debug.Log(DressScene(n));
    }

    [MenuItem("Tools/Shard/Beautify/Remove Dressing (This Level)")]
    static void RemoveThis()
    {
        var root = GameObject.Find(RootName);
        if (root) Undo.DestroyObjectImmediate(root);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    /// Opens the level, dresses it and saves it.
    public static string DressScene(string level)
    {
        var scene = EditorSceneManager.OpenScene("Assets/GAME SCENES/" + level + ".unity", OpenSceneMode.Single);
        string log = Dress(level);
        EditorSceneManager.SaveScene(scene);
        return log;
    }

    public static string Dress(string level)
    {
        var r = Recipes[level];
        EnsureDetailLayer();
        var old = GameObject.Find(RootName); if (old) Object.DestroyImmediate(old);
        var root = new GameObject(RootName); Undo.RegisterCreatedObjectUndo(root, "Dress level");
        current = root.transform;
        var log = new List<string> { level + ":" };
        if (r.outdoor) DressOutdoor(r, root.transform, log);
        else DressHall(level, root.transform, log);
        if (!root.transform.Cast<Transform>().Any()) Object.DestroyImmediate(root);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return string.Join("  ", log);
    }

    // =========================================================================================== outdoor
    static void DressOutdoor(Recipe r, Transform root, List<string> log)
    {
        // Paths, steps and rugs often have no collider, so a ray would pass through them to the grass below.
        // Give every collider-less flat piece a temporary collider while placing, so nothing grows on them.
        var temp = new List<Collider>();
        foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (mr.GetComponent<Collider>() || mr.transform.IsChildOf(root)) continue;
            var mf = mr.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            temp.Add(mr.gameObject.AddComponent<MeshCollider>());
        }
        Physics.SyncTransforms();
        try { DressOutdoorInner(r, root, log); }
        finally { foreach (var c in temp) if (c) Object.DestroyImmediate(c); }
    }

    static void DressOutdoorInner(Recipe r, Transform root, List<string> log)
    {
        var rnd = new System.Random(r.seed);
        float groundY = GroundHeight(r.centre);

        // the ground: meadow instead of green-tinted stone
        if (r.meadow)
        {
            var meadow = MeadowMaterial();
            int swapped = 0;
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (mr.sharedMaterial && mr.sharedMaterial.name == "Grass" && mr.bounds.size.y < 1f && mr.bounds.size.x > 30f)
                { Undo.RecordObject(mr, "Meadow"); mr.sharedMaterial = meadow; swapped++; }
            log.Add("meadow ground x" + swapped);
        }

        // far ground: a wide disc just under the level's ground, so the horizon is fields, not the edge of a plane
        var far = GameObject.CreatePrimitive(PrimitiveType.Plane); far.name = "Far Ground";
        Object.DestroyImmediate(far.GetComponent<Collider>());
        far.transform.SetParent(root, false);
        far.transform.position = new Vector3(r.centre.x, groundY - .06f, r.centre.y); far.transform.localScale = new Vector3(400f, 1f, 400f);
        var fr = far.GetComponent<MeshRenderer>(); fr.sharedMaterial = FarGroundMaterial(r.meadow ? MeadowColour : r.farGround); fr.shadowCastingMode = ShadowCastingMode.Off;
        GameObjectUtility.SetStaticEditorFlags(far, StaticEditorFlags.BatchingStatic);

        // distant mountains
        var mountains = Group(root, "Mountains");
        var mPrefab = Load("Assets/Hill Rock Mountain Terrain/Prefab/mountain_terrain_02.prefab");
        float md = r.play * r.mountainDistance;
        for (int i = 0; i < r.mountains && mPrefab; i++)
        {
            float a = (i + (float)rnd.NextDouble() * .6f) / r.mountains * Mathf.PI * 2f;
            float d = md * (.95f + (float)rnd.NextDouble() * .35f);
            var m = Place(mPrefab, mountains, new Vector3(r.centre.x + Mathf.Cos(a) * d, groundY - 2f, r.centre.y + Mathf.Sin(a) * d));
            // the mesh is a 30 m mound: keep its footprint well outside the tree line, let it rise tall
            float s = Mathf.Lerp(.32f, .48f, (float)rnd.NextDouble()) * d / 30f;
            m.transform.localScale = new Vector3(s * Mathf.Lerp(.9f, 1.25f, (float)rnd.NextDouble()), s * Mathf.Lerp(1.3f, 2.1f, (float)rnd.NextDouble()), s * Mathf.Lerp(.9f, 1.25f, (float)rnd.NextDouble()));
            m.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            Scenery(m, false);
        }
        log.Add("mountains " + mountains.childCount);

        // tree line: clumps in a ring around the play area, thicker toward the outside
        var trees = Group(root, "Tree Line");
        var tp = r.treePrefabs.Select(Load).Where(p => p).ToArray();
        int placed = 0;
        for (int tries = 0; placed < r.trees && tries < r.trees * 6; tries++)
        {
            float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
            float u = Mathf.Sqrt((float)rnd.NextDouble());
            float d = r.play * Mathf.Lerp(r.treeInner, r.treeOuter, u);
            var p = new Vector3(r.centre.x + Mathf.Cos(a) * d, 0f, r.centre.y + Mathf.Sin(a) * d);
            if (!GroundAt(p, groundY, out var g, out var n, true)) continue;
            if (Blocked(g, 2.5f)) continue;
            var prefab = tp[rnd.Next(tp.Length)];
            var t = Place(prefab, trees, g - Vector3.up * .15f);
            float s = Mathf.Lerp(.85f, 1.35f, (float)rnd.NextDouble()) * (prefab.name == "Maple" ? .45f : prefab.name == "Birch" ? .7f : 1.2f);
            t.transform.localScale = Vector3.one * s; t.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            placed++;
            // a few more around it: trees grow in clumps
            for (int k = rnd.Next(0, 3); k > 0 && placed < r.trees; k--)
            {
                var q = g + new Vector3((float)rnd.NextDouble() * 8f - 4f, 0f, (float)rnd.NextDouble() * 8f - 4f);
                if (!GroundAt(q, groundY, out var g2, out _, true) || Blocked(g2, 2f)) continue;
                var t2 = Place(tp[rnd.Next(tp.Length)], trees, g2 - Vector3.up * .15f);
                t2.transform.localScale = Vector3.one * s * Mathf.Lerp(.7f, 1f, (float)rnd.NextDouble()); t2.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
                placed++;
            }
        }
        log.Add("trees " + placed);

        // ground cover around the play area: clumped, avoiding anything solid
        var avoid = KeepClear();
        var cover = Group(root, "Ground Cover");
        int detail = LayerMask.NameToLayer(DetailLayer);
        var clumps = new List<Vector3>();
        for (int i = 0; i < 70; i++) clumps.Add(RandomIn(r, rnd, .95f));
        log.Add("grass " + Scatter(cover, Skog + "Grass/GrassClump.prefab", r.grass, r, rnd, clumps, avoid, groundY, .9f, 1.8f, 7f, detail, .25f));
        log.Add("flowers " + Scatter(cover, Skog + "Flower/Flower.prefab", r.flowers, r, rnd, clumps, avoid, groundY, .7f, 1.3f, 5f, detail, .4f));
        log.Add("ferns " + Scatter(cover, Skog + "Fern/Fern.prefab", r.ferns, r, rnd, clumps, avoid, groundY, .8f, 1.6f, 6f, detail, .5f));
        log.Add("mushrooms " + Scatter(cover, Skog + "Mushrooms/Mushroom_01.prefab", r.mushrooms / 2, r, rnd, clumps, avoid, groundY, 1.5f, 3f, 3f, detail, .3f));
        log.Add("+" + Scatter(cover, Skog + "Mushrooms/Mushroom_02.prefab", r.mushrooms / 2, r, rnd, clumps, avoid, groundY, 1.5f, 3f, 3f, detail, .3f));
        log.Add("bushes " + Scatter(cover, Skog + "Bush/Bush.prefab", r.bushes, r, rnd, clumps, avoid, groundY, .7f, 1.4f, 8f, -1, 1f));
        log.Add("junipers " + Scatter(cover, Skog + "Juniper/Juniper.prefab", r.bushes / 2, r, rnd, clumps, avoid, groundY, .8f, 1.4f, 8f, -1, 1.2f));
        var rocks = new[] { "Rock_01", "Rock_02", "Rock_03", "Rock_04" };
        int rk = 0; foreach (var name in rocks) rk += Scatter(cover, Skog + "Rocks/" + name + ".prefab", r.rocks / 4, r, rnd, clumps, avoid, groundY, .6f, 2.2f, 10f, -1, 1.2f, true);
        log.Add("rocks " + rk);
    }

    // where the player walks gets left alone: the player start, and every collider that isn't ground
    static List<Bounds> KeepClear()
    {
        var list = new List<Bounds>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t.name.Contains("Player Start") || t.name.Contains("Respawn") || t.name.StartsWith("Explorer Player") || t.name.Contains("Checkpoint")
                || (t.name.Contains("Shard") && !t.name.Contains("(Shard") && !t.name.StartsWith("Shardlight")))
                list.Add(new Bounds(t.position, new Vector3(5f, 6f, 5f)));
        return list;
    }

    static int Scatter(Transform parent, string path, int count, Recipe r, System.Random rnd, List<Vector3> clumps, List<Bounds> avoid, float groundY,
                       float minScale, float maxScale, float spread, int layer, float clearance, bool tilt = false)
    {
        var prefab = Load(path); if (!prefab || count <= 0) return 0;
        var group = parent.Find(prefab.name) ?? Group(parent, prefab.name);
        int placed = 0;
        for (int tries = 0; placed < count && tries < count * 8; tries++)
        {
            // 75% gathered around clumps (meadows, thickets), 25% anywhere
            Vector3 p = rnd.NextDouble() < .75 ? clumps[rnd.Next(clumps.Count)] + Gauss(rnd) * spread : RandomIn(r, rnd, 1f);
            if (!GroundAt(p, groundY, out var g, out var n, false)) continue;
            if (Vector3.Angle(n, Vector3.up) > 28f) continue;
            if (Blocked(g, clearance) || avoid.Any(b => b.Contains(g + Vector3.up))) continue;
            var go = Place(prefab, group, g);
            go.transform.rotation = (tilt ? Quaternion.FromToRotation(Vector3.up, n) : Quaternion.identity) * Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            go.transform.localScale = Vector3.one * Mathf.Lerp(minScale, maxScale, (float)(rnd.NextDouble() * rnd.NextDouble()));
            if (layer >= 0) foreach (var c in go.GetComponentsInChildren<Transform>(true)) c.gameObject.layer = layer;
            if (!tilt) foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);   // plants never block the player
            foreach (var rend in go.GetComponentsInChildren<Renderer>()) if (layer >= 0) rend.shadowCastingMode = ShadowCastingMode.Off;
            placed++;
        }
        return placed;
    }

    static Vector3 RandomIn(Recipe r, System.Random rnd, float scale)
    {
        float a = (float)rnd.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)rnd.NextDouble()) * r.play * scale;
        return new Vector3(r.centre.x + Mathf.Cos(a) * d, 0f, r.centre.y + Mathf.Sin(a) * d);
    }
    static Vector3 Gauss(System.Random rnd)
    {
        double u1 = 1.0 - rnd.NextDouble(), u2 = rnd.NextDouble();
        double m = System.Math.Sqrt(-2.0 * System.Math.Log(u1));
        return new Vector3((float)(m * System.Math.Cos(2 * System.Math.PI * u2)), 0f, (float)(m * System.Math.Sin(2 * System.Math.PI * u2)));
    }

    // Ground under a point: the top-most walkable surface that is real ground (terrain or a large flat plane).
    // Beyond the level's ground (tree line, far field) use the far ground height.
    static bool GroundAt(Vector3 p, float groundY, out Vector3 point, out Vector3 normal, bool allowFar)
    {
        point = new Vector3(p.x, groundY, p.z); normal = Vector3.up;
        var hits = Physics.RaycastAll(new Vector3(p.x, 400f, p.z), Vector3.down, 800f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).ToArray();
        if (hits.Length == 0) return allowFar;
        var top = hits[0];
        if (!IsGround(top.collider)) return false;           // a roof, a wall, a rock: not here
        point = top.point; normal = top.normal;
        return true;
    }
    // Only soil counts as ground: terrain, or the level's big grass / earth planes. Paths, floors, plazas and steps
    // are left bare, so nothing grows on the stonework the player walks along.
    static readonly string[] Soil = { "Grass", "Meadow", "Floor" };
    static bool IsGround(Collider c)
    {
        if (c is TerrainCollider) return true;
        var b = c.bounds; if (b.size.y > 3f || (b.size.x < 25f && b.size.z < 25f)) return false;
        var r = c.GetComponent<Renderer>();
        return r && r.sharedMaterial && Soil.Contains(r.sharedMaterial.name);
    }
    static bool IsSurface(Collider c) { var b = c.bounds; return c is TerrainCollider || (b.size.y < 3f && (b.size.x > 25f || b.size.z > 25f)); }
    static bool Blocked(Vector3 g, float clearance)
    {
        foreach (var c in Physics.OverlapSphere(g + Vector3.up * (clearance + .15f), clearance, ~0, QueryTriggerInteraction.Collide))
            if (!IsSurface(c) && !(current && c.transform.IsChildOf(current))) return true;
        return false;
    }

    static float GroundHeight(Vector2 c)
    {
        var hits = Physics.RaycastAll(new Vector3(c.x, 400f, c.y), Vector3.down, 800f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits.OrderBy(h => h.distance)) if (IsGround(h.collider)) return h.point.y;
        var t = Object.FindFirstObjectByType<Terrain>(); if (t) return t.SampleHeight(new Vector3(c.x, 0f, c.y)) + t.transform.position.y;
        return 0f;
    }

    // =========================================================================================== halls
    static void DressHall(string level, Transform root, List<string> log)
    {
        var hall = GameObject.Find("Castle Interior (Shardlight)");
        if (!hall) { log.Add("no hall found"); return; }
        var h = hall.transform;
        var floor = h.Find("Floor"); var wallL = h.Find("Wall Left");
        Material wallMat = wallL ? wallL.GetComponent<Renderer>().sharedMaterial : null;
        if (floor && wallL && !h.Find("Wall Back") && !root.Find("Wall Back"))
        {
            // the great hall was missing its far wall and roof: the two end torches were hanging on nothing
            var fs = floor.lossyScale; float height = wallL.lossyScale.y;
            var back = Box(root, "Wall Back", new Vector3(floor.position.x, height / 2f, floor.position.z + fs.z / 2f - .3f), new Vector3(fs.x, height, .6f), wallMat);
            var woodMat = FindMat(h, "Prologue Wood") ?? wallMat;
            Box(root, "Ceiling", new Vector3(floor.position.x, height + .15f, floor.position.z), new Vector3(fs.x + 1.2f, .3f, fs.z), woodMat);
            for (float z = floor.position.z - fs.z / 2f + 3f; z < floor.position.z + fs.z / 2f; z += 4f)
                Box(root, "Rafter", new Vector3(floor.position.x, height - .25f, z), new Vector3(fs.x, .4f, .35f), woodMat);
            log.Add("back wall + ceiling");
        }

        // torches: complete the empty ones, give every one a warm flickering light
        var torches = h.Cast<Transform>().Where(t => t.name == "Torch").ToList();
        var full = torches.FirstOrDefault(t => t.childCount >= 3);
        var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Point).ToList();
        int completed = 0, lit = 0;
        foreach (var t in torches)
        {
            if (t.childCount == 0 && full)
            {
                foreach (Transform part in full)
                {
                    var copy = Object.Instantiate(part.gameObject, root);
                    copy.name = part.name;
                    // turn the copy to face out from its own wall (yaw only, so nothing ends up upside down)
                    var rot = Quaternion.LookRotation(WallDirection(t.position, floor)) * Quaternion.Inverse(Quaternion.LookRotation(WallDirection(full.position, floor)));
                    copy.transform.position = t.position + rot * (part.position - full.position);
                    copy.transform.rotation = rot * part.rotation;
                }
                completed++;
            }
            Vector3 flame = t.position + Vector3.up * .25f - WallDirection(t.position, floor) * .3f;
            if (lights.Any(l => Vector3.Distance(l.transform.position, flame) < 1.2f)) continue;
            var go = new GameObject("Torch Light"); go.transform.SetParent(root, false); go.transform.position = flame;
            var light = go.AddComponent<Light>(); light.type = LightType.Point; light.range = 7.5f; light.intensity = 1.7f;
            light.color = new Color(1f, .62f, .32f); light.shadows = LightShadows.None;
            go.AddComponent<ShardlightTorchFlicker>();
            lit++;
        }
        log.Add("torches completed " + completed + ", lit " + lit);

        // reflections: without a probe the polished floor mirrors the outdoor sky (a blue sheen indoors).
        // One small capture of the room when the level loads, then never again: cheap on Quest.
        if (floor)
        {
            var fs = floor.lossyScale; float height = wallL ? wallL.lossyScale.y : 8f;
            var pgo = new GameObject("Hall Reflections"); pgo.transform.SetParent(root, false);
            pgo.transform.position = new Vector3(floor.position.x, 2f, floor.position.z);
            var probe = pgo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = 128; probe.boxProjection = true; probe.hdr = false;
            probe.size = new Vector3(fs.x, height, fs.z); probe.center = new Vector3(0f, height / 2f - 2f, 0f);
            probe.cullingMask = ~(1 << 5);
            log.Add("reflection probe");
        }
    }

    static Vector3 WallDirection(Vector3 p, Transform floor)
    {
        if (!floor) return Vector3.left;
        Vector3 local = p - floor.position; var s = floor.lossyScale / 2f;
        float dx = s.x - Mathf.Abs(local.x), dz = s.z - Mathf.Abs(local.z);
        return dx < dz ? new Vector3(Mathf.Sign(local.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(local.z));
    }

    static Material FindMat(Transform root, string name) =>
        root.GetComponentsInChildren<Renderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == name);

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
        go.transform.SetParent(parent, false); go.transform.position = pos; go.transform.localScale = size;
        if (mat) go.GetComponent<Renderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
        return go;
    }

    // =========================================================================================== helpers
    static Transform Group(Transform parent, string name) { var g = new GameObject(name); g.transform.SetParent(parent, false); return g.transform; }
    static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
    static GameObject Place(GameObject prefab, Transform parent, Vector3 pos)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = pos;
        return go;
    }
    static void Scenery(GameObject go, bool shadows)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = false; }
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    static void EnsureDetailLayer()
    {
        if (LayerMask.NameToLayer(DetailLayer) >= 0) return;
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        for (int i = 8; i < 32; i++)
        {
            var l = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(l.stringValue)) { l.stringValue = DetailLayer; tm.ApplyModifiedProperties(); return; }
        }
    }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Shardlight Generated")) AssetDatabase.CreateFolder("Assets", "Shardlight Generated");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Shardlight Generated", "Dressing");
    }

    // A meadow: Skog's grass texture with its normal map, tiled at about 3 m, a fresh spring green.
    static readonly Color MeadowColour = new Color(.78f, .9f, .62f);
    static Material MeadowMaterial()
    {
        EnsureFolder();
        string path = Folder + "/Meadow.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Skog/Textures/Grass.png"));
        var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Skog/Textures/Grass_Normal.png");
        if (nrm) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", .8f); }
        m.SetColor("_BaseColor", MeadowColour);
        m.SetFloat("_Smoothness", .08f);
        m.SetTextureScale("_BaseMap", new Vector2(1.4f, 1.4f));
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material FarGroundMaterial(Color c)
    {
        EnsureFolder();
        string path = Folder + "/Far Ground " + ColorUtility.ToHtmlStringRGB(c) + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Skog/Textures/Grass.png"));
            m.SetTextureScale("_BaseMap", new Vector2(1400f, 1400f));   // same ~3 m grain as the meadow (the plane is 4 km)
            m.SetFloat("_Smoothness", 0f); m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        }
        m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
        return m;
    }
}
#endif
