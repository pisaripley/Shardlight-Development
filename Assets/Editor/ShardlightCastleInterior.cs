// Tools > Shardlight > Old Tools > Build Great Hall (single room)   (the full castle is Tools > Shardlight > Build Castle Interior)
// Builds a great hall in the open scene, in one click:
//   floor, walls, ceiling + beams, two rows of columns, a grand entrance, tall glowing windows, banners between the
//   columns, a carpet up the middle, a raised dais with a throne, torches that flicker softly, and the player at the door.
// Two looks: "Prologue" (the castle at its height: pale marble, warm light, gold and blue banners)
//            "Ruins"    (the same hall after the light broke: dark stone, broken columns, rubble, a hole in the roof, cold light).
// Uses the Medieval Castle pack's Column, Double Door Frame and stone textures when it finds them; simple shapes otherwise.
// Everything goes under "Castle Interior (Shardlight)". Rebuild replaces it; Remove deletes it; Ctrl+Z works.
// Quest: everything is static; torches use a small number of real lights (or switch to baked lights and Generate Lighting).
using System.Collections.Generic;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class ShardlightCastleInterior : EditorWindow
{
    enum Look { Prologue, Ruins }
    Look look = Look.Prologue;
    float width = 14f, length = 30f, height = 8f;
    int columnsPerSide = 5, torches = 6;
    bool windows = true, banners = true, carpet = true, throne = true, usePackPieces = true, bakedLights;
    int seed = 3;
    string sceneName = "Castle Interior"; bool buildAtOrigin;
    const string RootName = "Castle Interior (Shardlight)", MatFolder = "Assets/Shardlight Generated/Interior";

    [MenuItem("Tools/Shardlight/Old Tools/Build Great Hall (single room)")]
    static void Open() => GetWindow<ShardlightCastleInterior>("Castle Interior");

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Builds a great hall where the Scene view is looking (floor at the height of the selected object, or 0). Adjust and press Build again to rebuild.", MessageType.None);
        look = (Look)EditorGUILayout.EnumPopup(new GUIContent("Look", "Prologue: the castle at its height. Ruins: the same hall after the light broke."), look);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Size (metres)", EditorStyles.boldLabel);
        width = EditorGUILayout.Slider("Width", width, 8f, 30f);
        length = EditorGUILayout.Slider("Length", length, 12f, 60f);
        height = EditorGUILayout.Slider("Height", height, 4f, 16f);
        columnsPerSide = EditorGUILayout.IntSlider("Columns per side", columnsPerSide, 0, 10);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Details", EditorStyles.boldLabel);
        windows = EditorGUILayout.Toggle("Tall windows", windows);
        banners = EditorGUILayout.Toggle("Banners", banners);
        carpet = EditorGUILayout.Toggle("Carpet", carpet);
        throne = EditorGUILayout.Toggle("Dais and throne", throne);
        torches = EditorGUILayout.IntSlider(new GUIContent("Torches", "Wall torches with soft flickering light."), torches, 0, 12);
        bakedLights = EditorGUILayout.Toggle(new GUIContent("Baked torch lights", "Best for Quest: torches cost nothing at runtime, but you must press Generate Lighting (Window > Rendering > Lighting) to see them."), bakedLights);
        usePackPieces = EditorGUILayout.Toggle(new GUIContent("Use castle pack pieces", "Columns, door frame and stone textures from the Medieval Castle pack, where found."), usePackPieces);
        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Build", GUILayout.Height(30))) Build();
            if (look == Look.Ruins && GUILayout.Button("New rubble", GUILayout.Height(30))) { seed++; Build(); }
            if (GUILayout.Button("Remove", GUILayout.Height(30))) Remove();
        }

        EditorGUILayout.Space(12);
        EditorGUILayout.LabelField("Its own scene", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Makes a brand-new interior-only level with the settings above: new scene + Explorer Player at the door + the hall + no sky or sun + NavMesh baked, saved in GAME SCENES and added to Build Profiles.", MessageType.None);
        sceneName = EditorGUILayout.TextField("Scene name", sceneName);
        GUI.enabled = !string.IsNullOrWhiteSpace(sceneName);
        if (GUILayout.Button("Create Interior Scene", GUILayout.Height(34))) CreateScene();
        GUI.enabled = true;
    }

    // ---------------------------------------------------------------- a whole interior-only level, in one click
    void CreateScene()
    {
        string name = sceneName.Trim();
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
        string folder = AssetDatabase.IsValidFolder("Assets/GAME SCENES") ? "Assets/GAME SCENES" : "Assets";
        string path = folder + "/" + name + ".unity";
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (File.Exists(path) && !EditorUtility.DisplayDialog("Scene already exists", path + " already exists. Replace it with a new interior?", "Replace", "Cancel")) return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // the hall, centred on the world origin
        Selection.activeTransform = null;
        buildAtOrigin = true; try { Build(); } finally { buildAtOrigin = false; }
        // the same player every level uses (added after the hall, then put at the door)
        GameObject player = null;
        foreach (var guid in AssetDatabase.FindAssets("Explorer Player t:Prefab"))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (prefab && prefab.name == "Explorer Player") { player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene); break; }
        }

        var start = root.Find("Player Start");
        if (player && start) player.transform.SetPositionAndRotation(start.position, root.rotation);

        // interior only: no sky, no sun, black beyond the walls
        RenderSettings.skybox = null; RenderSettings.sun = null;
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; EditorUtility.SetDirty(cam); }

        EditorSceneManager.SaveScene(scene, path);
        bool baked = BakeNavMesh(folder, name);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene, path);

        // add to Build Profiles' scene list
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!list.Exists(e => e.path == path)) { list.Add(new EditorBuildSettingsScene(path, true)); EditorBuildSettings.scenes = list.ToArray(); }

        Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        EditorUtility.DisplayDialog("Interior scene ready",
            "Saved " + path + " and added it to Build Profiles.\n\n"
            + (player ? "Explorer Player is at the entrance.\n" : "Couldn't find the Explorer Player prefab: drag your player in and put it at \"Player Start\".\n")
            + (baked ? "NavMesh baked (golems can walk here).\n" : "Couldn't bake the NavMesh: select \"NavMesh (interior)\" and press Bake.\n")
            + (bakedLights ? "\nTorches are baked: open Window > Rendering > Lighting and press Generate Lighting.\n" : "")
            + "\nTo reach it in the story, add \"" + name + "\" to the chapter list in Story.cs.", "OK");
    }

    // NavMesh Surface (AI Navigation package), baked now and saved as an asset next to the scene so it survives reopening
    static bool BakeNavMesh(string folder, string sceneName)
    {
        System.Type surfaceType = null;
        foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies()) { surfaceType = a.GetType("Unity.AI.Navigation.NavMeshSurface"); if (surfaceType != null) break; }
        var go = new GameObject("NavMesh (interior)");
        if (surfaceType == null) return false;
        var surface = go.AddComponent(surfaceType);
        try
        {
            surfaceType.GetMethod("BuildNavMesh").Invoke(surface, null);
            var prop = surfaceType.GetProperty("navMeshData");
            var data = prop.GetValue(surface) as Object;
            if (!data) return false;
            string dir = folder + "/" + sceneName;
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(folder, sceneName);
            string asset = dir + "/NavMesh.asset";
            AssetDatabase.DeleteAsset(asset);
            AssetDatabase.CreateAsset(data, asset);
            prop.SetValue(surface, data);
            EditorUtility.SetDirty(surface);
            return true;
        }
        catch (System.Exception e) { Debug.LogWarning("Castle Interior: NavMesh bake failed (" + e.GetBaseException().Message + "). Select \"NavMesh (interior)\" and press Bake."); return false; }
    }

    // ---------------------------------------------------------------- palette
    Material stone, floorMat, trim, wood, cloth, cloth2, gold, carpetMat, glass, flame, rubble;
    void Materials()
    {
        bool ruin = look == Look.Ruins;
        Texture wallTex = usePackPieces ? PackTexture("CastleWallTexture") : null, floorTex = usePackPieces ? PackTexture("Floor") : null;
        stone     = Mat("Walls",   ruin ? new Color(.36f, .35f, .34f) : new Color(.93f, .91f, .87f), ruin ? .15f : .45f, wallTex, new Vector2(width / 3f, height / 3f));
        floorMat  = Mat("Floor",   ruin ? new Color(.30f, .29f, .28f) : new Color(.85f, .83f, .80f), ruin ? .1f : .7f, floorTex ? floorTex : wallTex, new Vector2(width / 2f, length / 2f));
        trim      = Mat("Trim",    ruin ? new Color(.28f, .27f, .26f) : new Color(.98f, .96f, .92f), ruin ? .1f : .5f);
        wood      = Mat("Wood",    ruin ? new Color(.20f, .15f, .11f) : new Color(.36f, .24f, .15f), .25f);
        cloth     = Mat("Banner",  ruin ? new Color(.22f, .16f, .18f) : new Color(.13f, .22f, .48f), .05f);
        cloth2    = Mat("Carpet",  ruin ? new Color(.25f, .10f, .10f) : new Color(.55f, .10f, .12f), .05f);
        carpetMat = cloth2;
        gold      = Mat("Gold",    ruin ? new Color(.35f, .30f, .20f) : new Color(.85f, .66f, .25f), .75f, null, Vector2.one, ruin ? 0f : .8f);
        glass     = Mat("Window",  Color.black, .9f, null, Vector2.one, 0f, ruin ? new Color(.18f, .26f, .42f) * 1.2f : new Color(.95f, .85f, .62f) * 1.6f);
        flame     = Mat("Flame",   Color.black, 0f, null, Vector2.one, 0f, new Color(1f, .55f, .18f) * 3f);
        rubble    = Mat("Rubble",  new Color(.33f, .32f, .30f), .1f);
    }
    static Texture PackTexture(string name)
    {
        foreach (var g in AssetDatabase.FindAssets(name + " t:Texture2D", new[] { "Assets/Advance Studios" }))
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g));
        foreach (var g in AssetDatabase.FindAssets(name + " t:Material", new[] { "Assets/Advance Studios" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
            if (m && m.mainTexture) return m.mainTexture;
        }
        return null;
    }
    Material Mat(string name, Color c, float smooth, Texture tex = null, Vector2 tiling = default, float metal = 0f, Color emission = default)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Shardlight Generated")) AssetDatabase.CreateFolder("Assets", "Shardlight Generated");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/Shardlight Generated", "Interior");
        string path = $"{MatFolder}/{look} {name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetColor("_BaseColor", c); m.color = c;
        m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        if (tex) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetTextureScale("_BaseMap", tiling == default ? Vector2.one : tiling); }
        else { m.SetTexture("_BaseMap", null); m.mainTexture = null; }
        if (emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }
        else m.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------------------------------------------------------------- building
    Transform root; System.Random rnd;
    void Build()
    {
        Remove();
        Materials();
        rnd = new System.Random(seed);
        bool ruin = look == Look.Ruins;
        var view = SceneView.lastActiveSceneView;
        Vector3 at = view && !buildAtOrigin ? view.pivot : Vector3.zero;
        at.y = Selection.activeTransform && !buildAtOrigin ? Selection.activeTransform.position.y : 0f;
        at = new Vector3(Mathf.Round(at.x), at.y, Mathf.Round(at.z));
        root = new GameObject(RootName).transform; root.position = at;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build castle interior");

        float hw = width / 2f, hl = length / 2f, t = .6f;          // half sizes, wall thickness
        // floor, ceiling, walls ------------------------------------------------------------
        Box("Floor", new Vector3(0, -.1f, 0), new Vector3(width + 2 * t, .2f, length + 2 * t), floorMat);
        var ceiling = Box("Ceiling", new Vector3(0, height + .2f, 0), new Vector3(width + 2 * t, .4f, length + 2 * t), stone);
        Box("Wall Left",  new Vector3(-hw - t / 2f, height / 2f, 0), new Vector3(t, height, length + 2 * t), stone);
        Box("Wall Right", new Vector3( hw + t / 2f, height / 2f, 0), new Vector3(t, height, length + 2 * t), stone);
        Box("Wall Back",  new Vector3(0, height / 2f, hl + t / 2f), new Vector3(width, height, t), stone);
        float door = Mathf.Min(4f, width * .35f), doorH = Mathf.Min(5f, height * .65f);   // the entrance gap in the front wall
        float side = (width - door) / 2f;
        Box("Wall Front L", new Vector3(-(door / 2f + side / 2f), height / 2f, -hl - t / 2f), new Vector3(side, height, t), stone);
        Box("Wall Front R", new Vector3( (door / 2f + side / 2f), height / 2f, -hl - t / 2f), new Vector3(side, height, t), stone);
        Box("Wall Front Top", new Vector3(0, doorH + (height - doorH) / 2f, -hl - t / 2f), new Vector3(door, height - doorH, t), stone);
        Box("Skirting", new Vector3(0, .15f, 0), new Vector3(width - .02f, .3f, length - .02f), trim, false, true);   // thin trim line where walls meet the floor (hollow box)
        // ceiling beams
        int beams = Mathf.Max(2, columnsPerSide + 1);
        for (int i = 0; i <= beams; i++)
        {
            float z = Mathf.Lerp(-hl, hl, i / (float)beams);
            Box("Beam", new Vector3(0, height - .25f, z), new Vector3(width, .5f, .45f), ruin ? wood : trim);
        }
        // entrance frame
        if (!PackPiece("Double Door Frame", new Vector3(0, 0, -hl - t / 2f), new Vector3(door + 1.2f, doorH + .8f, t + .4f), Quaternion.identity))
        {
            Box("Door Post L", new Vector3(-door / 2f - .25f, doorH / 2f, -hl - t / 2f), new Vector3(.5f, doorH, t + .3f), trim);
            Box("Door Post R", new Vector3( door / 2f + .25f, doorH / 2f, -hl - t / 2f), new Vector3(.5f, doorH, t + .3f), trim);
            Box("Door Lintel", new Vector3(0, doorH + .3f, -hl - t / 2f), new Vector3(door + 1f, .6f, t + .3f), trim);
        }

        // columns -----------------------------------------------------------------------------
        float inset = Mathf.Min(2.6f, hw * .35f);
        var columnZ = new List<float>();
        for (int i = 0; i < columnsPerSide; i++) columnZ.Add(Mathf.Lerp(-hl + 4f, hl - (throne ? 7f : 4f), columnsPerSide == 1 ? .5f : i / (float)(columnsPerSide - 1)));
        foreach (var z in columnZ)
            foreach (var x in new[] { -hw + inset, hw - inset })
            {
                bool broken = ruin && rnd.NextDouble() < .35;
                float h = broken ? height * (.3f + (float)rnd.NextDouble() * .35f) : height;
                Column(new Vector3(x, 0, z), h, broken);
                if (broken) Rubble(new Vector3(x, 0, z), 6, 2.2f);
            }

        // windows, banners, torches along the side walls ----------------------------------------
        var bays = new List<float>();   // the spaces between columns
        if (columnZ.Count >= 2) for (int i = 0; i < columnZ.Count - 1; i++) bays.Add((columnZ[i] + columnZ[i + 1]) / 2f);
        else bays.Add(0f);
        int torchesLeft = torches, lights = 0;
        for (int b = 0; b < bays.Count; b++)
            foreach (var sideSign in new[] { -1f, 1f })
            {
                float wx = sideSign * (hw - .02f);
                var face = Quaternion.LookRotation(new Vector3(-sideSign, 0, 0));   // facing into the hall
                if (windows && b % 2 == 0)
                {
                    float wh = height * .55f, ww = 1.4f;
                    var win = Box("Window", new Vector3(wx, height * .55f, bays[b]), new Vector3(.06f, wh, ww), glass, true);
                    Box("Window Sill", new Vector3(wx - sideSign * .12f, height * .55f - wh / 2f - .1f, bays[b]), new Vector3(.3f, .2f, ww + .5f), trim, true);
                    Box("Window Arch", new Vector3(wx - sideSign * .06f, height * .55f + wh / 2f + .15f, bays[b]), new Vector3(.18f, .3f, ww + .4f), trim, true);
                    Box("Window Mullion", new Vector3(wx - sideSign * .05f, height * .55f, bays[b]), new Vector3(.08f, wh, .1f), trim, true);
                }
                else if (banners)
                {
                    float bh = height * .5f;
                    Box("Banner", new Vector3(wx - sideSign * .08f, height - 1.2f - bh / 2f, bays[b]), new Vector3(.04f, bh, 1.3f), ruin && rnd.NextDouble() < .5 ? rubble : cloth, true);
                    Box("Banner Rod", new Vector3(wx - sideSign * .14f, height - 1.15f, bays[b]), new Vector3(.08f, .08f, 1.6f), gold, true);
                    Box("Banner Trim", new Vector3(wx - sideSign * .1f, height - 1.2f - bh + .05f, bays[b]), new Vector3(.05f, .12f, 1.3f), gold, true);
                }
                if (torchesLeft > 0)
                {
                    float tz = bays[b] + (windows && b % 2 == 0 ? 1.4f : -1.1f);
                    Torch(new Vector3(wx, 2.4f, tz), sideSign, lights++ < (bakedLights ? 99 : 4));
                    torchesLeft--;
                }
            }

        // carpet, dais, throne ----------------------------------------------------------------------
        if (carpet) Box("Carpet", new Vector3(0, .01f, -1.5f), new Vector3(Mathf.Min(3f, width * .22f), .02f, length - 7f), carpetMat, true);
        if (throne)
        {
            float dz = hl - 3.2f;
            Box("Dais Step 1", new Vector3(0, .15f, dz - .3f), new Vector3(width * .6f, .3f, 5.2f), trim);
            Box("Dais Step 2", new Vector3(0, .45f, dz + .2f), new Vector3(width * .45f, .3f, 4.2f), trim);
            var seat = new Vector3(0, .6f, dz + .8f);
            Box("Throne Seat", seat + new Vector3(0, .35f, 0), new Vector3(1.1f, .5f, .9f), ruin ? rubble : wood);
            Box("Throne Back", seat + new Vector3(0, 1.4f, .4f), new Vector3(1.1f, 2.2f, .2f), ruin ? rubble : wood);
            Box("Throne Crest", seat + new Vector3(0, 2.6f, .4f), new Vector3(.5f, .5f, .22f), gold).transform.localRotation = Quaternion.Euler(0, 0, 45);
            Box("Throne Arm L", seat + new Vector3(-.6f, .8f, 0), new Vector3(.15f, .3f, .9f), gold);
            Box("Throne Arm R", seat + new Vector3( .6f, .8f, 0), new Vector3(.15f, .3f, .9f), gold);
            if (!ruin) Box("Back Banner", new Vector3(0, height * .55f, hl - .06f), new Vector3(2.2f, height * .6f, .04f), cloth, true);
            if (torches > 0) { Torch(new Vector3(-width * .25f, 2.4f, hl - .02f), 0f, lights++ < (bakedLights ? 99 : 4)); Torch(new Vector3(width * .25f, 2.4f, hl - .02f), 0f, lights++ < (bakedLights ? 99 : 4)); }
        }

        // ruins: hole in the roof with moonlight, rubble everywhere ------------------------------------
        if (ruin)
        {
            Object.DestroyImmediate(ceiling);
            float hx = width * .25f, hz = -length * .1f, hs = 4f;
            Box("Ceiling A", new Vector3(0, height + .2f, (hz - hs / 2f - hl - t) / 2f), new Vector3(width + 2 * t, .4f, (hz - hs / 2f) - (-hl - t)), stone);
            Box("Ceiling B", new Vector3(0, height + .2f, (hz + hs / 2f + hl + t) / 2f), new Vector3(width + 2 * t, .4f, (hl + t) - (hz + hs / 2f)), stone);
            Box("Ceiling C", new Vector3((-hw - t + hx - hs / 2f) / 2f, height + .2f, hz), new Vector3((hx - hs / 2f) - (-hw - t), .4f, hs), stone);
            Box("Ceiling D", new Vector3((hw + t + hx + hs / 2f) / 2f, height + .2f, hz), new Vector3((hw + t) - (hx + hs / 2f), .4f, hs), stone);
            Rubble(new Vector3(hx, 0, hz), 22, 3.5f);
            for (int i = 0; i < 18; i++) Rubble(new Vector3(((float)rnd.NextDouble() - .5f) * width * .9f, 0, ((float)rnd.NextDouble() - .5f) * length * .9f), 2, 1f);
            var moon = NewChild("Moonlight", new Vector3(hx, height + 6f, hz)).AddComponent<Light>();
            moon.type = LightType.Spot; moon.spotAngle = 40f; moon.range = height + 14f; moon.intensity = 3f; moon.color = new Color(.62f, .72f, 1f);
            moon.transform.localRotation = Quaternion.Euler(90, 0, 0); moon.shadows = LightShadows.None;
            if (bakedLights) moon.lightmapBakeType = LightmapBakeType.Baked;
        }

        // the player starts at the entrance, facing the throne ------------------------------------------
        var spawn = NewChild("Player Start", new Vector3(0, 0, -hl + 2f));
        var rig = Object.FindFirstObjectByType<XROrigin>();
        if (rig) { Undo.RecordObject(rig.transform, "Move player"); rig.transform.SetPositionAndRotation(spawn.transform.position, root.rotation); }

        // lighting mood ----------------------------------------------------------------------------------
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor     = ruin ? new Color(.16f, .19f, .26f) : new Color(.55f, .50f, .44f);
        RenderSettings.ambientEquatorColor = ruin ? new Color(.12f, .12f, .14f) : new Color(.45f, .38f, .30f);
        RenderSettings.ambientGroundColor  = ruin ? new Color(.06f, .06f, .07f) : new Color(.30f, .25f, .20f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = ruin ? new Color(.07f, .08f, .11f) : new Color(.40f, .32f, .24f);
        RenderSettings.fogDensity = ruin ? .045f : .02f;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { Undo.RecordObject(l, "Interior lighting"); l.intensity = ruin ? .05f : .25f; }   // indoors: the sun barely reaches in

        foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            if (!tr.GetComponent<Light>())   // lights (and their flicker) stay movable
                GameObjectUtility.SetStaticEditorFlags(tr.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root.gameObject;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Debug.Log($"Castle Interior: built a {width:0}x{length:0} m {look} hall. {(rig ? "Moved the player rig to the entrance." : "No XR Origin found: place your player at \"Player Start\".")}"
                  + (bakedLights ? " Torches are baked: Window > Rendering > Lighting > Generate Lighting." : ""));
    }

    // ---------------------------------------------------------------- pieces
    GameObject Box(string name, Vector3 pos, Vector3 size, Material m, bool noCollider = false, bool hollowTrim = false)
    {
        if (hollowTrim)   // four thin strips around the room's base instead of a solid block
        {
            var g = NewChild(name, pos);
            float hw = size.x / 2f, hl = size.z / 2f, th = .12f;
            Child(g.transform, new Vector3(-hw + th / 2f, 0, 0), new Vector3(th, size.y, size.z), m);
            Child(g.transform, new Vector3( hw - th / 2f, 0, 0), new Vector3(th, size.y, size.z), m);
            Child(g.transform, new Vector3(0, 0,  hl - th / 2f), new Vector3(size.x, size.y, th), m);
            return g;
        }
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
        go.transform.SetParent(root, false); go.transform.localPosition = pos; go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (noCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }
    static void Child(Transform parent, Vector3 pos, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = size; go.GetComponent<Renderer>().sharedMaterial = m;
        Object.DestroyImmediate(go.GetComponent<Collider>());
    }
    GameObject NewChild(string name, Vector3 pos) { var g = new GameObject(name); g.transform.SetParent(root, false); g.transform.localPosition = pos; return g; }

    void Column(Vector3 pos, float h, bool broken)
    {
        if (!broken && PackPiece("Column", pos, new Vector3(1f, h, 1f), Quaternion.identity)) return;
        var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder); shaft.name = broken ? "Broken Column" : "Column";
        shaft.transform.SetParent(root, false); shaft.transform.localPosition = pos + Vector3.up * h / 2f; shaft.transform.localScale = new Vector3(.8f, h / 2f, .8f);
        if (broken) shaft.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 6f - 3f, 0, (float)rnd.NextDouble() * 6f - 3f);
        shaft.GetComponent<Renderer>().sharedMaterial = trim;
        Box("Column Base", pos + Vector3.up * .2f, new Vector3(1.2f, .4f, 1.2f), trim);
        if (!broken) Box("Column Capital", pos + Vector3.up * (h - .3f), new Vector3(1.2f, .4f, 1.2f), trim);
    }

    // A castle-pack prefab, scaled to fill the given box (width, height, depth). False if not found or switched off.
    bool PackPiece(string prefabName, Vector3 pos, Vector3 size, Quaternion rot)
    {
        if (!usePackPieces) return false;
        GameObject prefab = null;
        foreach (var g in AssetDatabase.FindAssets(prefabName + " t:Prefab", new[] { "Assets/Advance Studios" }))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p) == prefabName) { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p); break; }
        }
        if (!prefab) return false;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
        go.transform.localRotation = rot; go.transform.localScale = Vector3.one; go.transform.localPosition = Vector3.zero;
        var b = Bounds(go); if (b.size.y < .01f) { Object.DestroyImmediate(go); return false; }
        if (size.x > size.z * 1.5f && b.size.z > b.size.x * 1.2f)   // modelled facing sideways: turn it so its opening faces the hall
        { go.transform.localRotation = rot * Quaternion.Euler(0, 90, 0); b = Bounds(go); }
        var ls = new Vector3(size.x / Mathf.Max(.01f, b.size.x), size.y / b.size.y, size.z / Mathf.Max(.01f, b.size.z));
        if (Quaternion.Angle(go.transform.localRotation, rot) > 1f) ls = new Vector3(ls.z, ls.y, ls.x);   // turned: its own x/z axes are swapped
        go.transform.localScale = ls;
        b = Bounds(go);
        go.transform.position += root.TransformPoint(pos) - new Vector3(b.center.x, b.min.y, b.center.z);   // stand it on the floor, centred
        return true;
    }
    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(); var b = new Bounds(go.transform.position, Vector3.zero);
        for (int i = 0; i < rs.Length; i++) if (i == 0) b = rs[i].bounds; else b.Encapsulate(rs[i].bounds);
        return b;
    }

    void Torch(Vector3 wallPos, float sideSign, bool realLight)
    {
        var inward = sideSign == 0f ? Vector3.back : new Vector3(-sideSign, 0, 0);
        var g = NewChild("Torch", wallPos + inward * .25f);
        Child(g.transform, -inward * .15f + Vector3.down * .25f, new Vector3(.12f, .12f, .12f) + new Vector3(Mathf.Abs(inward.z), 0, Mathf.Abs(inward.x)) * .1f, gold);   // bracket
        var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder); stick.transform.SetParent(g.transform, false);
        stick.transform.localPosition = Vector3.down * .1f; stick.transform.localScale = new Vector3(.07f, .22f, .07f);
        stick.transform.localRotation = Quaternion.AngleAxis(15f, Vector3.Cross(Vector3.up, inward)); stick.GetComponent<Renderer>().sharedMaterial = wood;
        Object.DestroyImmediate(stick.GetComponent<Collider>());
        var fire = GameObject.CreatePrimitive(PrimitiveType.Sphere); fire.name = "Flame"; fire.transform.SetParent(g.transform, false);
        fire.transform.localPosition = Vector3.up * .18f + inward * .05f; fire.transform.localScale = new Vector3(.13f, .22f, .13f);
        fire.GetComponent<Renderer>().sharedMaterial = flame; Object.DestroyImmediate(fire.GetComponent<Collider>());
        if (!realLight) return;
        var l = NewChild("Torch Light", wallPos + inward * .55f + Vector3.up * .25f).AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(1f, .62f, .32f); l.range = 7f; l.intensity = look == Look.Ruins ? 1.6f : 2.2f; l.shadows = LightShadows.None;
        if (bakedLights) l.lightmapBakeType = LightmapBakeType.Baked;
        else if (Flicker != null) l.gameObject.AddComponent(Flicker);   // gentle flame breathing, if ShardlightTorchFlicker.cs is in the project
    }
    // found by name, so this tool still works (torches just won't flicker) if the runtime script isn't installed
    static System.Type Flicker
    {
        get { foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies()) { var t = a.GetType("ShardlightTorchFlicker"); if (t != null) return t; } return null; }
    }

    void Rubble(Vector3 around, int n, float spread)
    {
        for (int i = 0; i < n; i++)
        {
            float s = .2f + (float)rnd.NextDouble() * .6f;
            var p = around + new Vector3(((float)rnd.NextDouble() - .5f) * spread * 2f, s * .35f, ((float)rnd.NextDouble() - .5f) * spread * 2f);
            var b = Box("Rubble", p, new Vector3(s, s * .7f, s * (.7f + (float)rnd.NextDouble() * .6f)), rubble, s < .45f);
            b.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 30f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 30f);
        }
    }

    static void Remove()
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t && t.parent == null && t.name == RootName) Undo.DestroyObjectImmediate(t.gameObject);
    }
}