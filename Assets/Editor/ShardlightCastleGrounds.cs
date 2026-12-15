// Tools > Shardlight > Castle Grounds (fit scene to full-size castle)
// For Prologue Castle / Ancient Ruins / Climax Ancient Ruins, which were built in miniature (player shrunk to 0.25).
// One click, on the open scene:
//   1. the player goes back to normal size (1), the same as Mountain Pass and the Castle Keep scene
//   2. the small castle is switched off (not deleted) and the full-size keep goes where it stood, gate facing the player,
//      with everything inside: cells, visitors' floor, royal floor, sentry floor, roof, towers, sky-bridges
//   3. trees, rocks, pillars etc. are enlarged by the same factor so they look the same size to the player as before;
//      anything that would end up inside the new castle walls is switched off
//   4. grounds: grass, a path to the gate with two guard posts, and the scene's golems moved to guard them
//   5. NavMesh baked; player + respawn point put on the path, facing the gate
// "Ruined" (on by default for ruins scenes): torn banners, toppled furniture, rubble, broken battlements, cold light.
// Restore Original puts every object back exactly as it was (positions, sizes, on/off).
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class ShardlightCastleGrounds : EditorWindow
{
    const string KeepName = "Castle Keep (Shardlight)", BackupFolder = "Assets/Shardlight Generated/Castle Grounds";
    const float HD = 28f, HW = 18f;
    bool ruined, bakedLights;
    string lastScene;

    [MenuItem("Tools/Shardlight/Castle Grounds (fit scene to full-size castle)")]
    static void Open() => GetWindow<ShardlightCastleGrounds>("Castle Grounds");

    void OnGUI()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.name != lastScene) { lastScene = scene.name; ruined = scene.name.ToLower().Contains("ruin") || scene.name.ToLower().Contains("climax"); }
        var player = FindPlayer(); var castle = FindOldCastle();
        EditorGUILayout.HelpBox("Scene: " + scene.name + "\n"
            + "Player: " + (player ? player.name + " at size " + player.localScale.x.ToString("0.##") : "not found") + "\n"
            + "Old castle: " + (castle ? "\"" + castle.name + "\"" : "none found (the keep goes in front of the player)") + "\n"
            + (File.Exists(BackupPath(scene.name)) ? "Already upgraded (backup saved). Running again just rebuilds the keep." : "Not upgraded yet."), MessageType.None);
        ruined = EditorGUILayout.Toggle(new GUIContent("Ruined look", "Torn banners, toppled furniture, rubble, broken battlements, colder light."), ruined);
        bakedLights = EditorGUILayout.Toggle(new GUIContent("Baked lights (Quest)", "Press Generate Lighting afterwards (Window > Rendering > Lighting)."), bakedLights);
        EditorGUILayout.Space();
        if (GUILayout.Button("Upgrade this scene", GUILayout.Height(34))) Upgrade();
        GUI.enabled = File.Exists(BackupPath(scene.name));
        if (GUILayout.Button("Restore original", GUILayout.Height(26))) Restore();
        GUI.enabled = true;
        EditorGUILayout.HelpBox("Save the scene afterwards (Ctrl+S). Restore original works any time, even after saving.", MessageType.Info);
    }

    // ------------------------------------------------------------------------------------------- finding things
    static Transform FindPlayer()
    {
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name.StartsWith("Explorer Player") || go.GetComponentInChildren<Unity.XR.CoreUtils.XROrigin>(true)) return go.transform;
        return null;
    }
    static Transform FindOldCastle()
    {
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name == "Castle" || (go.name.Contains("Castle") && go.name != KeepName && !go.name.Contains("Grounds"))) return go.transform;
        return null;
    }
    static bool IsGolem(GameObject go) { foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb && mb.GetType().Name == "GolemGuardAI") return true; return false; }
    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true); var b = new Bounds(go.transform.position, Vector3.zero); bool any = false;
        foreach (var r in rs) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        return b;
    }

    // ------------------------------------------------------------------------------------------- backup
    [System.Serializable] class Entry { public string id; public Vector3 pos, scale; public Quaternion rot; public bool active, enabled; public bool isComponent; }
    [System.Serializable] class Route { public string guard; public List<string> points = new List<string>(); }
    [System.Serializable] class Backup { public List<Entry> items = new List<Entry>(); public List<Route> routes = new List<Route>(); public RenderSettingsData render = new RenderSettingsData(); }
    [System.Serializable] class RenderSettingsData { public bool fog; public Color fogColor, sky, equator, ground; public float fogDensity; public int fogMode, ambientMode; public string sun; public Color sunColor; public float sunIntensity; }
    static string BackupPath(string scene) => BackupFolder + "/" + scene + " (original).json";
    Backup backup; readonly HashSet<string> saved = new HashSet<string>();

    void Remember(GameObject go)
    {
        string id = GlobalObjectId.GetGlobalObjectIdSlow(go).ToString(); if (!saved.Add(id)) return;
        var t = go.transform;
        backup.items.Add(new Entry { id = id, pos = t.localPosition, rot = t.localRotation, scale = t.localScale, active = go.activeSelf });
    }
    void Remember(Behaviour c)
    {
        string id = GlobalObjectId.GetGlobalObjectIdSlow(c).ToString(); if (!saved.Add(id)) return;
        backup.items.Add(new Entry { id = id, enabled = c.enabled, isComponent = true });
    }

    // ------------------------------------------------------------------------------------------- upgrade
    void Upgrade()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path)) { EditorUtility.DisplayDialog("Save the scene first", "This scene hasn't been saved yet, so there's nowhere to keep the backup. Save it, then try again.", "OK"); return; }
        var player = FindPlayer();
        if (!player) { EditorUtility.DisplayDialog("No player", "Couldn't find the Explorer Player (or an XR Origin) at the top of the Hierarchy.", "OK"); return; }

        bool firstTime = !File.Exists(BackupPath(scene.name));
        backup = firstTime ? new Backup() : JsonUtility.FromJson<Backup>(File.ReadAllText(BackupPath(scene.name)));
        saved.Clear(); foreach (var e in backup.items) saved.Add(e.id);
        if (firstTime)
        {
            backup.render = new RenderSettingsData { fog = RenderSettings.fog, fogColor = RenderSettings.fogColor, fogDensity = RenderSettings.fogDensity, fogMode = (int)RenderSettings.fogMode,
                ambientMode = (int)RenderSettings.ambientMode, sky = RenderSettings.ambientSkyColor, equator = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor };
        }
        Undo.IncrementCurrentGroup(); int undoGroup = Undo.GetCurrentGroup();

        try
        {
            EditorUtility.DisplayProgressBar("Castle Grounds", "Measuring the scene...", .1f);
            float k = player.localScale.x > .001f && player.localScale.x < .99f ? 1f / player.localScale.x : 1f;   // 0.25 > x4
            var old = FindOldCastle();
            Vector3 p = player.position; p.y = 0f;
            Vector3 center = old ? BoundsOf(old.gameObject).center : p + player.forward * 40f; center.y = old ? old.position.y : 0f;
            Vector3 toCastle = center - p; toCastle.y = 0f; if (toCastle.sqrMagnitude < 1f) toCastle = Vector3.forward;
            toCastle.Normalize();
            float yaw = Mathf.Atan2(toCastle.x, toCastle.z) * Mathf.Rad2Deg;          // the keep's gate (its -Z side) faces the player
            Vector3 keepPos = center;                                                  // the keep stands where the old castle stood
            Vector3 pivot = center;                                                    // the old world is enlarged around this point

            // ground size: cover everything the old floor plane covered
            float extent = 90f;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Plane" || go.name.StartsWith("Ground") || go.name.StartsWith("Floor"))
                { var b = BoundsOf(go); foreach (var c in new[] { b.min, b.max }) extent = Mathf.Max(extent, Mathf.Abs(c.x - pivot.x) * k + 10f, Mathf.Abs(c.z - pivot.z) * k + 10f); }
            extent = Mathf.Min(extent, 400f);

            foreach (var go in scene.GetRootGameObjects()) if (go.name.StartsWith("Roof Sentry")) Undo.DestroyObjectImmediate(go);   // from an earlier run

            // 1. switch off the old castle, old floor plane, old castle lights; old NavMesh surfaces off
            EditorUtility.DisplayProgressBar("Castle Grounds", "Putting the small castle away...", .2f);
            var golems = new List<GameObject>();
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == KeepName || go.transform == player) continue;
                if (IsGolem(go)) { golems.Add(go); continue; }
                bool isOldCastle = old && go.transform == old;
                bool isFloor = go.name == "Plane";
                bool isOldLight = go.GetComponent<Light>() && go.GetComponent<Light>().type != LightType.Directional;
                if (isOldCastle || isFloor || isOldLight) { Remember(go); Undo.RecordObject(go, "Castle Grounds"); go.SetActive(false); }
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb && mb.GetType().Name == "NavMeshSurface") { Remember(mb); Undo.RecordObject(mb, "Castle Grounds"); mb.enabled = false; }
            }

            // 2. the full-size keep
            EditorUtility.DisplayProgressBar("Castle Grounds", "Building the full-size castle...", .35f);
            var keep = ShardlightCastleKeep.BuildForScene(keepPos, yaw, true, extent, ruined, bakedLights);
            Undo.RegisterCreatedObjectUndo(keep.gameObject, "Castle Grounds");

            // 3. props back to the size the player saw them at; switch off anything inside the new walls or on the approach
            EditorUtility.DisplayProgressBar("Castle Grounds", "Resizing trees, rocks and props...", .55f);
            int resized = 0, hidden = 0;
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.transform == keep || go.transform == player || golems.Contains(go)) continue;
                if (go.GetComponent<Light>() || go.GetComponentInChildren<Canvas>(true) || go.name == "HUD" || go.name.StartsWith("NavMesh (castle)")) continue;
                if (k != 1f)
                {   // the whole old world grows around the castle spot: sizes AND spacing, so it looks the same to a normal-size player
                    Remember(go); Undo.RecordObject(go.transform, "Castle Grounds");
                    var t = go.transform; t.position = pivot + (t.position - pivot) * k; t.localScale *= k;
                    if (go.GetComponentsInChildren<Renderer>(true).Length > 0) resized++;
                }
                if (!go.activeSelf || go.GetComponentsInChildren<Renderer>(true).Length == 0) continue;   // spawn points, triggers, managers stay on
                if (Inside(keep, BoundsOf(go), 3f) || OnApproach(keep, BoundsOf(go))) { Remember(go); Undo.RecordObject(go, "Castle Grounds"); go.SetActive(false); hidden++; }
            }

            // 4. the player (normal size) and respawn point on the path, facing the gate
            Remember(player.gameObject); Undo.RecordObject(player, "Castle Grounds");
            player.localScale = Vector3.one;
            ShardlightCastleKeep.FixNearClip(player);
            player.SetPositionAndRotation(keep.TransformPoint(new Vector3(0, 0, -HD - 26f)), keep.rotation);
            foreach (var go in scene.GetRootGameObjects())
                if (go.name.ToLower().Contains("respawn") || go.name == "Spawn") { Remember(go); Undo.RecordObject(go.transform, "Castle Grounds"); go.transform.SetPositionAndRotation(player.position, player.rotation); }

            // 5. NavMesh (golems and player off while baking, so they don't punch holes in it)
            EditorUtility.DisplayProgressBar("Castle Grounds", "Baking the NavMesh...", .7f);
            foreach (var g in golems) g.SetActive(false);
            player.gameObject.SetActive(false);
            bool baked = ShardlightCastleKeep.BakeNavMesh(Path.GetDirectoryName(scene.path).Replace('\\', '/'), scene.name + " Castle");
            var nav = GameObject.Find("NavMesh (castle)"); if (nav) { nav.transform.SetParent(keep, true); }
            player.gameObject.SetActive(true);
            foreach (var g in golems) g.SetActive(true);

            // 6. golems guard the gate posts (normal size relative to the player now)
            var posts = new[] { new Vector3(-6.5f, 0, -HD - 9f), new Vector3(6.5f, 0, -HD - 9f), new Vector3(0, 0, -HD - 4f) };
            for (int i = 0; i < golems.Count; i++)
            {
                var gg = golems[i]; Remember(gg); Undo.RecordObject(gg.transform, "Castle Grounds");
                var route = new GameObject("Gate Guard Route " + (i + 1)).transform; route.SetParent(keep, false);
                var pts = new Transform[posts.Length];
                for (int j = 0; j < posts.Length; j++) { pts[j] = new GameObject("Point " + (j + 1)).transform; pts[j].SetParent(route, false); pts[j].localPosition = posts[(j + i) % posts.Length] + Vector3.right * (i * 1.5f); }
                gg.transform.SetPositionAndRotation(pts[0].position, keep.rotation * Quaternion.Euler(0, 180, 0));
                foreach (var mb in gg.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb && mb.GetType().Name == "GolemGuardAI")
                    {
                        var so = new SerializedObject(mb); var arr = so.FindProperty("guardPoints");
                        string gid = GlobalObjectId.GetGlobalObjectIdSlow(mb).ToString();
                        if (arr != null && !backup.routes.Exists(r => r.guard == gid))
                        {
                            var route0 = new Route { guard = gid };
                            for (int j = 0; j < arr.arraySize; j++) { var o = arr.GetArrayElementAtIndex(j).objectReferenceValue; route0.points.Add(o ? GlobalObjectId.GetGlobalObjectIdSlow(o).ToString() : ""); }
                            backup.routes.Add(route0);
                        }
                        if (arr != null) { arr.arraySize = pts.Length; for (int j = 0; j < pts.Length; j++) arr.GetArrayElementAtIndex(j).objectReferenceValue = pts[j]; so.ApplyModifiedProperties(); }
                    }
            }
            ShardlightCastleKeep.PlaceRoofSentries(scene, keep);

            // 7. mood
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            if (ruined)
            {
                RenderSettings.ambientSkyColor = new Color(.32f, .36f, .46f); RenderSettings.ambientEquatorColor = new Color(.24f, .25f, .29f); RenderSettings.ambientGroundColor = new Color(.1f, .1f, .12f);
                RenderSettings.fogColor = new Color(.42f, .46f, .54f); RenderSettings.fogDensity = .011f;
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(.5f, .52f, .6f); RenderSettings.ambientEquatorColor = new Color(.42f, .38f, .34f); RenderSettings.ambientGroundColor = new Color(.2f, .18f, .16f);
                RenderSettings.fogColor = new Color(.6f, .64f, .7f); RenderSettings.fogDensity = .005f;
            }
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && !l.transform.IsChildOf(keep))
                {
                    Remember(l.gameObject); Undo.RecordObject(l, "Castle Grounds");
                    if (string.IsNullOrEmpty(backup.render.sun)) { backup.render.sun = GlobalObjectId.GetGlobalObjectIdSlow(l).ToString(); backup.render.sunColor = l.color; backup.render.sunIntensity = l.intensity; }
                    if (ruined) { l.color = new Color(.75f, .82f, 1f); l.intensity = .7f; } else { l.color = new Color(1f, .93f, .82f); l.intensity = 1.1f; }
                }

            Directory.CreateDirectory(BackupFolder);
            File.WriteAllText(BackupPath(scene.name), JsonUtility.ToJson(backup, true));
            AssetDatabase.Refresh();
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorUtility.ClearProgressBar();
            Selection.activeTransform = player;
            EditorUtility.DisplayDialog("Castle grounds ready",
                "Player is back to normal size (was " + (1f / k).ToString("0.##") + ")" + (k != 1f ? ", and " + resized + " trees / rocks / props were enlarged x" + k.ToString("0.#") + " to match" : "") + ".\n"
                + (old ? "The small castle is switched off; " : "") + "the full-size keep stands where it was" + (ruined ? ", in ruins" : "") + ".\n"
                + (hidden > 0 ? hidden + " objects inside the new walls or on the path were switched off.\n" : "")
                + golems.Count + " golem(s) now guard the gate posts; 2 sentries patrol the roof.\n"
                + (baked ? "NavMesh baked.\n" : "NavMesh: select \"NavMesh (castle)\" and press Bake.\n")
                + (bakedLights ? "Lights are baked: Window > Rendering > Lighting > Generate Lighting.\n" : "")
                + "\nSave the scene (Ctrl+S). \"Restore original\" undoes all of this.", "OK");
        }
        finally { EditorUtility.ClearProgressBar(); }
    }

    static bool Inside(Transform keep, Bounds b, float margin)   // does this overlap the keep's footprint (+ margin)?
    {
        var c = keep.InverseTransformPoint(b.center); float r = Mathf.Max(b.extents.x, b.extents.z) * .6f;
        return Mathf.Abs(c.x) < HW + 4.5f + margin + r && Mathf.Abs(c.z) < HD + 4.5f + margin + r;   // (+4.5 for the corner towers)
    }
    static bool OnApproach(Transform keep, Bounds b)   // keep the path from the player to the gate clear
    {
        var c = keep.InverseTransformPoint(b.center); float r = Mathf.Max(b.extents.x, b.extents.z) * .6f;
        return Mathf.Abs(c.x) < 3.5f + r && c.z < -HD && c.z > -HD - 32f;
    }

    // ------------------------------------------------------------------------------------------- restore
    void Restore()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var b = JsonUtility.FromJson<Backup>(File.ReadAllText(BackupPath(scene.name)));
        int missing = 0;
        foreach (var e in b.items)
        {
            GlobalObjectId gid; if (!GlobalObjectId.TryParse(e.id, out gid)) { missing++; continue; }
            var o = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid);
            if (!o) { missing++; continue; }
            if (e.isComponent) { var c = o as Behaviour; if (c) { Undo.RecordObject(c, "Restore"); c.enabled = e.enabled; } continue; }
            var go = o as GameObject; if (!go) continue;
            Undo.RecordObject(go.transform, "Restore"); Undo.RecordObject(go, "Restore");
            go.transform.localPosition = e.pos; go.transform.localRotation = e.rot; go.transform.localScale = e.scale; go.SetActive(e.active);
        }
        foreach (var r in b.routes)   // golems' original patrol routes
        {
            GlobalObjectId gid; if (!GlobalObjectId.TryParse(r.guard, out gid)) continue;
            var ai = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid); if (!ai) continue;
            var so = new SerializedObject(ai); var arr = so.FindProperty("guardPoints"); if (arr == null) continue;
            arr.arraySize = r.points.Count;
            for (int j = 0; j < r.points.Count; j++) { GlobalObjectId pid; arr.GetArrayElementAtIndex(j).objectReferenceValue = GlobalObjectId.TryParse(r.points[j], out pid) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(pid) : null; }
            so.ApplyModifiedProperties();
        }
        GlobalObjectId sid;
        if (!string.IsNullOrEmpty(b.render.sun) && GlobalObjectId.TryParse(b.render.sun, out sid)) { var sun = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(sid) as Light; if (sun) { Undo.RecordObject(sun, "Restore"); sun.color = b.render.sunColor; sun.intensity = b.render.sunIntensity; } }
        RenderSettings.fog = b.render.fog; RenderSettings.fogColor = b.render.fogColor; RenderSettings.fogDensity = b.render.fogDensity; RenderSettings.fogMode = (FogMode)b.render.fogMode;
        RenderSettings.ambientMode = (UnityEngine.Rendering.AmbientMode)b.render.ambientMode;
        RenderSettings.ambientSkyColor = b.render.sky; RenderSettings.ambientEquatorColor = b.render.equator; RenderSettings.ambientGroundColor = b.render.ground;
        foreach (var go in scene.GetRootGameObjects()) if (go.name == KeepName || go.name.StartsWith("Roof Sentry")) Undo.DestroyObjectImmediate(go);
        AssetDatabase.DeleteAsset(BackupPath(scene.name));
        EditorSceneManager.MarkSceneDirty(scene);
        EditorUtility.DisplayDialog("Restored", "Everything is back the way it was" + (missing > 0 ? " (" + missing + " objects couldn't be found; they may have been deleted since)" : "") + ".\nSave the scene to keep this.", "OK");
    }
}