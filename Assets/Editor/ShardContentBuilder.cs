#if UNITY_EDITOR
// Tools > Shard > Story > Place NPCs and Shards
// Puts the story's people and shards into the levels (under "Story Content (Shard)"; running again rebuilds it):
//   Maren the steward (castle grounds), Brother Aldric (great hall), Kell the scout (Mountain Pass),
//   Ysolde the lantern-bearer (Forest), Tomas the scholar (Ancient Ruins);
//   Shard of Sight (Forest, by the singing crystals), Shard of Warmth (far end of the Mountain Pass),
//   Shard of Echo (on the ruined throne). Missions point at these names.
// People are the dummy characters with arms lowered from the T-pose, a talk collider, NPCDialogue and ShardNPC.
// Edit their lines in the inspector afterwards; recorded voices go in Resources/Voice/<name>/<line number>.
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public static class ShardContentBuilder
{
    const string Root = "Story Content (Shard)";
    const string Dummy = "Assets/Kevin Iglesias/Human Character Dummy/Prefabs/HumanDummy_";
    static NPCDialogue.Line L(string t) => new NPCDialogue.Line { text = t };

    [MenuItem("Tools/Shard/Story/Place NPCs and Shards")]
    public static void PlaceAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene("Prologue Castle", root => Npc(root, "Maren", "F Blue", Near("Player Start", 5f, 2.5f), new[] {
            L("You felt it too, didn't you? The Lightstone went quiet just after dusk."),
            L("Not dark. Quiet. Like a held breath."),
            L("The steward's orders were to keep everyone out of the great hall. But there is no steward any more. Just me."),
            L("Go in through the gate. Whatever happened, it happened in there.") }));

        Scene("Castle Interior", root => Npc(root, "Aldric", "M White", new Vector3(2.6f, 0f, 9f), new[] {
            L("Stay by the door, child. The glass is still settling."),
            L("I saw it break. Not shatter... break. Like something reached in and took the light out of it."),
            L("Vane's guardians came in after. They are looking for whoever was here."),
            L("If they find you, they will not ask questions. Go to the throne. See what is left.") }));

        Scene("Mountain Pass", root => Npc(root, "Kell", "M Green", Near("Spawn", 5f, -2.5f), new[] {
            L("They threw you out too. The mountains are where Vane sends the ones he can't use."),
            L("Listen to me. The stone ones up there are Watchers. They don't move while you look at them."),
            L("Look away, even to blink, and they're closer. Keep your eyes on them and back away."),
            L("And past the ridge, his iron army holds the pass. You'll have to break through."),
            L("There's warmth at the top. A shard, they say. It's why the storm never ends.") }));
        Scene("Mountain Pass", root => Shard(root, "Warmth", FarthestFrom("Spawn"), new Color(1f, .6f, .3f)), keep: true);

        Scene("Forest", root =>
        {
            var crystals = GameObject.Find("Crystalsv02");
            Vector3 c = crystals ? crystals.transform.position : Near("Forest Player (XR + WASD)", 12f, 0f);
            Npc(root, "Ysolde", "F Yellow", Ground(c + new Vector3(3f, 0f, -2.5f)), new[] {
                L("You followed the song. Most people only hear wind."),
                L("These crystals remember the light. The Shard of Sight sleeps beside them."),
                L("Take it. Then follow the path the trees open for you. It leads home, though you won't like what home has become.") });
            Shard(root, "Sight", Ground(c + new Vector3(-2.5f, 0f, 2f)), new Color(.55f, .8f, 1f));
        });

        Scene("Ancient Ruins", root => Npc(root, "Tomas", "M Blue", Near("Player Start", 6f, -2.5f), new[] {
            L("Careful, traveller. The golem has walked these halls since before the Keepers fell."),
            L("You look at this place as if you know it. As if you were here yesterday."),
            L("Stay out of its sight and keep low near the pillars. Your radar shows where it looks."),
            L("The last shard rests in the ruined hall, on what is left of the throne. Go carefully.") }));

        Scene("Ruins Castle Interior", root => Shard(root, "Echo", new Vector3(0f, 0f, 10.5f), new Color(.85f, .7f, 1f)));
    }

    static void Scene(string name, System.Action<Transform> build, bool keep = false)
    {
        var s = EditorSceneManager.OpenScene("Assets/GAME SCENES/" + name + ".unity", OpenSceneMode.Single);
        var old = GameObject.Find(Root);
        if (old && !keep) Object.DestroyImmediate(old);
        var root = GameObject.Find(Root)?.transform ?? new GameObject(Root).transform;
        Physics.SyncTransforms();
        build(root);
        EditorSceneManager.SaveScene(s);
        Debug.Log("Story content placed: " + name);
    }

    // ------------------------------------------------------------------------- people
    static void Npc(Transform root, string name, string look, Vector3 at, NPCDialogue.Line[] lines)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Dummy + look + ".prefab");
        var go = prefab ? (GameObject)PrefabUtility.InstantiatePrefab(prefab, root) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
        go.transform.SetParent(root, true);
        go.name = name; go.transform.position = at;
        var face = GameObject.Find("Player Start") ?? GameObject.Find("Spawn");
        var to = (face ? face.transform.position : at + Vector3.back) - at; to.y = 0f;
        if (to.sqrMagnitude > .01f) go.transform.rotation = Quaternion.LookRotation(to);
        var anim = go.GetComponentInChildren<Animator>();
        if (anim && anim.isHuman) { ArmDown(anim, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -1f); ArmDown(anim, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 1f); }
        var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/NPCController.controller");
        if (anim && ctrl) { anim.runtimeAnimatorController = ctrl; anim.applyRootMotion = false; }   // idle + walk, blended by speed
        if (!go.GetComponent<Collider>()) { var c = go.AddComponent<CapsuleCollider>(); c.height = 1.9f; c.radius = .35f; c.center = new Vector3(0f, .95f, 0f); }
        var d = go.AddComponent<NPCDialogue>(); d.npcName = name; d.lines = lines;
        var n = go.AddComponent<ShardNPC>(); n.mode = ShardNPC.Mode.Wander; n.wanderRadius = 5f; n.walkSpeed = .9f; n.noticeDistance = 3.5f;
        if (anim && anim.isHuman) n.head = anim.GetBoneTransform(HumanBodyBones.Head);
    }

    // lower an arm from the T-pose to hang at the side, slightly forward
    static void ArmDown(Animator a, HumanBodyBones upper, HumanBodyBones lower, float side)
    {
        var u = a.GetBoneTransform(upper); var l = a.GetBoneTransform(lower); if (!u || !l) return;
        var t = a.transform;
        Vector3 now = (l.position - u.position).normalized;
        Vector3 want = (-t.up + t.right * side * .18f + t.forward * .08f).normalized;
        u.rotation = Quaternion.FromToRotation(now, want) * u.rotation;
    }

    // ------------------------------------------------------------------------- shards
    static void Shard(Transform root, string name, Vector3 at, Color colour)
    {
        var go = new GameObject("Shard of " + name); go.transform.SetParent(root, false); go.transform.position = at + Vector3.up * 1.1f;
        var col = go.AddComponent<SphereCollider>(); col.isTrigger = true; col.radius = .9f;
        var p = go.AddComponent<ShardPickup>(); p.shardName = name; p.description = "The Shard of " + name + ". It hums with old light.";
        var visual = new GameObject("Crystal"); visual.transform.SetParent(go.transform, false);
        var crystal = AssetDatabase.FindAssets("Crystal t:Prefab", new[] { "Assets/SineVFX" }).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>).FirstOrDefault(g => g && g.GetComponentInChildren<Renderer>());
        if (crystal)
        {
            var c = (GameObject)PrefabUtility.InstantiatePrefab(crystal, visual.transform);
            foreach (var cc in c.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(cc);
            var b = c.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
            c.transform.localScale *= .55f / Mathf.Max(.01f, b.size.y);
            c.transform.localPosition = -Vector3.up * .25f;
        }
        else
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(visual.transform, false); c.transform.localScale = new Vector3(.18f, .45f, .18f); c.transform.localRotation = Quaternion.Euler(0f, 45f, 20f);
        }
        visual.AddComponent<ShardHover>();
        var lg = new GameObject("Glow"); lg.transform.SetParent(visual.transform, false);
        var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = colour; l.range = 5f; l.intensity = 2f; l.shadows = LightShadows.None;
    }

    // ------------------------------------------------------------------------- places
    static Vector3 Near(string anchor, float ahead, float side)
    {
        var a = GameObject.Find(anchor); if (!a) return Vector3.zero;
        var f = a.transform.forward; f.y = 0f; f.Normalize(); var r = Vector3.Cross(Vector3.up, f);
        return Ground(a.transform.position + f * ahead + r * side);
    }
    static Vector3 Ground(Vector3 p)
    {
        var t = Terrain.activeTerrain; if (t) return new Vector3(p.x, t.SampleHeight(p) + t.transform.position.y, p.z);
        if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var h, 80f, ~0, QueryTriggerInteraction.Ignore)) return h.point;
        return p;
    }
    // the walkable point farthest from the start: the summit, the end of the pass
    static Vector3 FarthestFrom(string anchor)
    {
        var a = GameObject.Find(anchor); var start = a ? a.transform.position : Vector3.zero;
        var tri = NavMesh.CalculateTriangulation(); Vector3 best = start; float bestD = 0f;
        if (NavMesh.SamplePosition(start, out var s0, 5f, NavMesh.AllAreas)) start = s0.position;
        foreach (var v in tri.vertices.OrderByDescending(v => Vector3.Distance(v, start)).Take(400))   // farthest first: the first one you can walk to wins
        {
            var path = new NavMeshPath();
            if (NavMesh.CalculatePath(start, v, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) { bestD = Vector3.Distance(v, start); best = v; break; }
        }
        if (bestD == 0f) { var b = new Bounds(start, Vector3.zero); foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) b.Encapsulate(r.bounds); best = Ground(new Vector3(b.center.x, b.max.y, b.max.z - 10f)); }
        return best;
    }
}
#endif
