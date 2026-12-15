// Tools > Shardlight > Interactables
// Add, find, edit and delete everything the player can use: food, plants, items and weapons, chests.
//   ADD:   pick a type (Food / Plant / Item / Chest) and a ready-made kind (Apple, Raw Meat, Berry Bush, Iron Sword, Weapon Chest...),
//          optionally drop in your own model, then "Place in front of the Scene view" (lands on the ground) or
//          "Make selected objects into this" (turns your own models into it).
//   FIND / EDIT: every interactable in the open scene is listed by type, with a search box. Click one to select it;
//          its settings show in the Inspector (only the ones that matter for its type). x deletes it. Ctrl+Z works.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class ShardlightInteractablesWindow : EditorWindow
{
    ShardlightInteractable.Kind addKind = ShardlightInteractable.Kind.Food;
    int preset; GameObject model; string search = ""; Vector2 scroll;
    readonly Dictionary<ShardlightInteractable.Kind, bool> open = new Dictionary<ShardlightInteractable.Kind, bool>();
    const string MatFolder = "Assets/Shardlight Generated/Interactables";

    [MenuItem("Tools/Shardlight/Interactables")]
    static void Open() => GetWindow<ShardlightInteractablesWindow>("Interactables");
    void OnHierarchyChange() => Repaint();

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Add", EditorStyles.boldLabel);
        var kinds = new[] { "Food", "Plant", "Item / weapon", "Chest" };
        var order = new[] { ShardlightInteractable.Kind.Food, ShardlightInteractable.Kind.Plant, ShardlightInteractable.Kind.Item, ShardlightInteractable.Kind.Chest };
        int k = GUILayout.Toolbar(System.Array.IndexOf(order, addKind), kinds);
        if (order[k] != addKind) { addKind = order[k]; preset = 0; }
        var list = ShardlightInteractable.Presets.Where(p => p.kind == addKind).ToArray();
        preset = Mathf.Clamp(EditorGUILayout.Popup("Kind", preset, list.Select(p => p.name).ToArray()), 0, list.Length - 1);
        var chosen = list[preset];
        EditorGUILayout.HelpBox(Describe(chosen), MessageType.None);
        model = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Your model (optional)", "Leave empty for a simple placeholder shape you can swap later."), model, typeof(GameObject), false);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Place in front of the Scene view", GUILayout.Height(26))) Place(chosen);
            using (new EditorGUI.DisabledScope(Selection.gameObjects.Length == 0))
                if (GUILayout.Button("Make selected objects into this", GUILayout.Height(26))) Convert(chosen);
        }

        using (new EditorGUI.DisabledScope(Selection.gameObjects.Length == 0))
            if (GUILayout.Button(new GUIContent("Drop selected to ground", "Moves the selected objects straight down onto whatever is below them."))) DropSelected();
        if (GUILayout.Button(new GUIContent("Drop all interactables to ground", "Every interactable in this scene settles onto the ground below it."))) DropAll();

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("In this scene", EditorStyles.boldLabel);
        search = EditorGUILayout.TextField("Search", search);
        var all = FindObjectsByType<ShardlightInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(i => string.IsNullOrEmpty(search) || i.displayName.ToLowerInvariant().Contains(search.ToLowerInvariant()) || i.name.ToLowerInvariant().Contains(search.ToLowerInvariant()))
            .OrderBy(i => i.displayName).ToList();
        if (all.Count == 0) EditorGUILayout.HelpBox("None yet. Add one above.", MessageType.Info);
        for (int g = 0; g < order.Length; g++)
        {
            var group = all.Where(i => i.kind == order[g]).ToList(); if (group.Count == 0) continue;
            if (!open.ContainsKey(order[g])) open[order[g]] = true;
            open[order[g]] = EditorGUILayout.Foldout(open[order[g]], $"{kinds[g]}  ({group.Count})", true);
            if (!open[order[g]]) continue;
            foreach (var i in group)
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(i.displayName, EditorStyles.label, GUILayout.Width(170))) { Selection.activeGameObject = i.gameObject; SceneView.FrameLastActiveSceneView(); }
                    GUILayout.Label(Detail(i), EditorStyles.miniLabel);
                    if (GUILayout.Button("x", GUILayout.Width(22))) { Undo.DestroyObjectImmediate(i.gameObject); GUIUtility.ExitGUI(); }
                }
        }
        EditorGUILayout.EndScrollView();
    }

    static string Describe(ShardlightInteractable.Preset p)
    {
        switch (p.kind)
        {
            case ShardlightInteractable.Kind.Food: return $"Eat: +{p.heal * 100:0}% health, +{p.stamina * 100:0}% stamina." + (string.IsNullOrEmpty(p.message) ? "" : $" \"{p.message}\"");
            case ShardlightInteractable.Kind.Plant: return p.keep ? $"Pick and keep (goes to the pouch). " + (p.regrow > 0 ? $"Grows back in {p.regrow:0} s." : "One only.")
                                                                  : $"Pick and eat: +{p.heal * 100:0}% health, +{p.stamina * 100:0}% stamina. Grows back in {p.regrow:0} s.";
            case ShardlightInteractable.Kind.Item: return $"Goes into the player's gear as \"{p.id}\". {p.description}";
            default: return (string.IsNullOrEmpty(p.key) ? "" : $"Locked: needs \"{p.key}\". ") + "Inside: " + string.Join(", ", p.loot.Select(l => (l.arrows > 0 ? l.arrows + " arrows" : l.name) + (l.chance < 1f ? $" ({l.chance * 100:0}%)" : "")));
        }
    }
    static string Detail(ShardlightInteractable i)
    {
        switch (i.kind)
        {
            case ShardlightInteractable.Kind.Food: return $"+{i.heal * 100:0}% hp  +{i.stamina * 100:0}% stamina";
            case ShardlightInteractable.Kind.Plant: return i.keepAsItem ? $"keeps \"{i.itemId}\"" : $"+{i.heal * 100:0}% hp, regrows {i.regrowSeconds:0}s";
            case ShardlightInteractable.Kind.Item: return string.IsNullOrEmpty(i.itemId) ? "no item id!" : i.itemId;
            default: return $"{i.loot.Count} loot" + (string.IsNullOrEmpty(i.needsKey) ? "" : $", locked ({i.needsKey})");
        }
    }

    static void DropSelected()
    {
        int n = 0;
        foreach (var go in Selection.gameObjects) { Undo.RecordObject(go.transform, "Drop to ground"); if (ShardlightInteractable.SnapToGround(go.transform)) n++; }
        Debug.Log($"Interactables: dropped {n} of {Selection.gameObjects.Length} to the ground" + (n < Selection.gameObjects.Length ? " (the rest had no ground with a collider below them)." : "."));
    }
    static void DropAll()
    {
        int n = 0, all = 0;
        foreach (var i in FindObjectsByType<ShardlightInteractable>(FindObjectsSortMode.None)) { all++; Undo.RecordObject(i.transform, "Drop to ground"); if (ShardlightInteractable.SnapToGround(i)) n++; }
        Debug.Log($"Interactables: dropped {n} of {all} to the ground.");
    }

    // ---------------------------------------------------------------- adding
    void Place(ShardlightInteractable.Preset p)
    {
        var view = SceneView.lastActiveSceneView;
        Vector3 at = view ? view.pivot : Vector3.zero;
        if (view && Physics.Raycast(view.camera.transform.position, view.camera.transform.forward, out var hit, 500f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point;   // where you're looking
        else if (Physics.Raycast(at + Vector3.up * 50f, Vector3.down, out hit, 200f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point;
        var go = model ? (GameObject)PrefabUtility.InstantiatePrefab(model) : Placeholder(p);
        Undo.RegisterCreatedObjectUndo(go, "Add interactable");
        go.name = p.name;
        var b = BoundsOf(go);
        go.transform.position = at + Vector3.up * (go.transform.position.y - b.min.y + .01f);   // sit on the ground
        if (view) go.transform.rotation = Quaternion.Euler(0, view.camera.transform.eulerAngles.y + 180f, 0);   // facing you
        Setup(go, p);
        Selection.activeGameObject = go;
    }
    void Convert(ShardlightInteractable.Preset p)
    {
        foreach (var go in Selection.gameObjects)
        {
            Undo.RegisterFullObjectHierarchyUndo(go, "Make interactable");
            Setup(go, p);
        }
    }
    static void Setup(GameObject go, ShardlightInteractable.Preset p)
    {
        var it = go.GetComponent<ShardlightInteractable>();
        if (!it) it = Undo.AddComponent<ShardlightInteractable>(go);
        it.Apply(p);
        if (p.kind == ShardlightInteractable.Kind.Chest) { it.saveId = System.Guid.NewGuid().ToString("N").Substring(0, 10); it.lid = go.transform.Find("Lid"); }
        if (p.kind == ShardlightInteractable.Kind.Plant) { var pr = go.transform.Find("Produce"); if (pr) it.produce = pr.gameObject; }
        if (!go.GetComponentInChildren<Collider>())
        {
            var b = BoundsOf(go); var bc = Undo.AddComponent<BoxCollider>(go);
            bc.center = go.transform.InverseTransformPoint(b.center);
            var s = go.transform.lossyScale; bc.size = new Vector3(b.size.x / Mathf.Max(1e-4f, s.x), b.size.y / Mathf.Max(1e-4f, s.y), b.size.z / Mathf.Max(1e-4f, s.z));
        }
        if (p.kind == ShardlightInteractable.Kind.Item && string.IsNullOrEmpty(it.itemId)) it.itemId = p.name.ToLowerInvariant().Replace(' ', '_');
        EditorUtility.SetDirty(it);
    }

    // ---------------------------------------------------------------- placeholder shapes (swap for real models any time)
    static GameObject Placeholder(ShardlightInteractable.Preset p)
    {
        var mat = Mat(p.name, p.colour);
        if (p.kind == ShardlightInteractable.Kind.Chest)
        {
            var root = new GameObject(p.name);
            Prim(PrimitiveType.Cube, root.transform, new Vector3(0, .25f, 0), new Vector3(.9f, .5f, .55f), mat);
            var lid = new GameObject("Lid").transform; lid.SetParent(root.transform, false); lid.localPosition = new Vector3(0, .5f, -.275f);   // hinge at the back edge
            Prim(PrimitiveType.Cube, lid, new Vector3(0, .09f, .275f), new Vector3(.92f, .18f, .57f), mat);
            var trim = Mat("Chest Trim", new Color(.80f, .62f, .25f));
            Prim(PrimitiveType.Cube, root.transform, new Vector3(0, .25f, .28f), new Vector3(.94f, .06f, .02f), trim);
            Prim(PrimitiveType.Cube, lid, new Vector3(0, .02f, .565f), new Vector3(.12f, .12f, .03f), trim);   // clasp
            return root;
        }
        if (p.kind == ShardlightInteractable.Kind.Plant)
        {
            var root = new GameObject(p.name);
            Prim(p.shape, root.transform, new Vector3(0, p.size.y / 2f, 0), p.size, Mat(p.name + " Leaves", p.colour));
            var produce = new GameObject("Produce").transform; produce.SetParent(root.transform, false);
            var fruit = Mat(p.name + " Fruit", p.name.Contains("Berry") ? new Color(.55f, .1f, .35f) : p.name.Contains("Glowcap") ? new Color(.6f, .85f, 1f) : new Color(.95f, .95f, 1f));
            var rnd = new System.Random(p.name.GetHashCode());
            int n = p.name.Contains("Berry") ? 9 : 3;
            for (int i = 0; i < n; i++)
            {
                float a = (float)rnd.NextDouble() * 6.28f, r = p.size.x * .42f;
                Prim(PrimitiveType.Sphere, produce, new Vector3(Mathf.Cos(a) * r, p.size.y * (.35f + (float)rnd.NextDouble() * .4f), Mathf.Sin(a) * r), Vector3.one * Mathf.Max(.035f, p.size.x * .09f), fruit);
            }
            return root;
        }
        var go = GameObject.CreatePrimitive(p.shape); go.name = p.name;
        go.transform.localScale = p.size; go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }
    static void Prim(PrimitiveType t, Transform parent, Vector3 pos, Vector3 size, Material m)
    {
        var g = GameObject.CreatePrimitive(t); g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m; Object.DestroyImmediate(g.GetComponent<Collider>());
    }
    static Material Mat(string name, Color c)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Shardlight Generated")) AssetDatabase.CreateFolder("Assets", "Shardlight Generated");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/Shardlight Generated", "Interactables");
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); m.SetColor("_BaseColor", c); m.color = c; AssetDatabase.CreateAsset(m, path); }
        return m;
    }
    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(); var b = new Bounds(go.transform.position, Vector3.zero);
        for (int i = 0; i < rs.Length; i++) if (i == 0) b = rs[i].bounds; else b.Encapsulate(rs[i].bounds);
        return b;
    }
}

// Inspector: shows only the settings that matter for the chosen type.
[CustomEditor(typeof(ShardlightInteractable)), CanEditMultipleObjects]
public class ShardlightInteractableEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var kind = serializedObject.FindProperty("kind");
        EditorGUILayout.PropertyField(kind);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("displayName"));
        var k = (ShardlightInteractable.Kind)kind.enumValueIndex;
        EditorGUILayout.Space();
        switch (k)
        {
            case ShardlightInteractable.Kind.Item:
                P("itemId"); P("description"); P("icon");
                EditorGUILayout.HelpBox("A name or id containing sword, bow, bomb, torch, potion or key goes to that holster on the player's body. Anything else goes to the chest pouch.", MessageType.None);
                break;
            case ShardlightInteractable.Kind.Food:
                P("heal"); P("stamina"); P("eatMessage"); P("eatByMouth"); break;
            case ShardlightInteractable.Kind.Plant:
                P("keepAsItem");
                if (serializedObject.FindProperty("keepAsItem").boolValue) { P("itemId"); P("description"); P("icon"); } else { P("heal"); P("stamina"); P("eatMessage"); }
                P("regrowSeconds"); P("produce"); break;
            case ShardlightInteractable.Kind.Chest:
                P("loot"); P("needsKey"); P("lid"); P("lidOpenAngle"); P("remember");
                EditorGUILayout.HelpBox("Each loot line rolls its own chance. Arrows lines add arrows; item lines go into the player's gear (already-owned items are skipped).", MessageType.None);
                break;
        }
        EditorGUILayout.Space();
        P("completesObjective"); P("onUsed");
        serializedObject.ApplyModifiedProperties();
    }
    void P(string n) => EditorGUILayout.PropertyField(serializedObject.FindProperty(n), true);
}