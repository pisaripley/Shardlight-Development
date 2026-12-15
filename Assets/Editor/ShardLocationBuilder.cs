#if UNITY_EDITOR
// Tools > Shard > Story > Build Location Doors
// Joins each location's outside and inside: a LocationDoor marker at the castle gate (outside) and at the hall's
// double door (inside), plus invisible seals so the castle can't be walked into and the halls can't be walked out of
// (gate, door gap, and a lid over the hall). Moves the outside player start to the grounds in front of the gate.
// Everything goes under "Location Doors (Shard)"; running it again rebuilds it.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ShardLocationBuilder
{
    const string Root = "Location Doors (Shard)";

    [MenuItem("Tools/Shard/Story/Build Location Doors")]
    public static void BuildAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(Outside("Prologue Castle", -2.4f, -20.6f, "Castle Interior", "Enter the castle"));
        Debug.Log(Inside("Castle Interior", "Prologue Castle", "Leave the hall"));
        Debug.Log(Outside("Ancient Ruins", -1.95f, -20.4f, "Ruins Castle Interior", "Enter the ruined castle"));
        Debug.Log(Inside("Ruins Castle Interior", "Ancient Ruins", "Leave the ruined hall"));
    }

    // castle grounds: seal the gate, marker just outside it, start the player on the grounds
    static string Outside(string scene, float gateX, float gateZ, string interior, string label)
    {
        var s = Open(scene, out var root);
        Seal(root, "Gate Seal", new Vector3(gateX, 2.5f, gateZ - .4f), new Vector3(6.5f, 5f, .6f));
        Door(root, new Vector3(gateX, 0f, gateZ - 2.8f), Vector3.back, interior, label);
        var start = new Vector3(gateX, 0f, gateZ - 7.5f);
        foreach (var n in new[] { "Player Start", "Explorer Player" })
        {
            var g = GameObject.Find(n); if (!g) continue;
            Undo.RecordObject(g.transform, "Move start"); g.transform.position = start; g.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        }
        EditorSceneManager.SaveScene(s);
        return scene + ": gate sealed, door to " + interior + ", start moved to " + start;
    }

    // the hall: seal the door gap and the roof, marker just inside the door
    static string Inside(string scene, string outside, string label)
    {
        var s = Open(scene, out var root);
        Seal(root, "Door Seal", new Vector3(0f, 2.5f, -15.3f), new Vector3(4.4f, 5f, .6f));
        Seal(root, "Roof Seal", new Vector3(0f, 8.6f, 0f), new Vector3(17f, .4f, 33f));
        Door(root, new Vector3(0f, 0f, -14.3f), Vector3.forward, outside, label);
        EditorSceneManager.SaveScene(s);
        return scene + ": door and roof sealed, door to " + outside;
    }

    static UnityEngine.SceneManagement.Scene Open(string scene, out Transform root)
    {
        var s = EditorSceneManager.OpenScene("Assets/GAME SCENES/" + scene + ".unity", OpenSceneMode.Single);
        var old = GameObject.Find(Root); if (old) Object.DestroyImmediate(old);
        root = new GameObject(Root).transform;
        return s;
    }

    static void Seal(Transform root, string name, Vector3 pos, Vector3 size)
    {
        var g = new GameObject(name); g.transform.SetParent(root, false); g.transform.position = pos;
        g.AddComponent<BoxCollider>().size = size;
        GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.NavigationStatic);
    }

    static void Door(Transform root, Vector3 pos, Vector3 forward, string to, string label)
    {
        var g = new GameObject("Door to " + to); g.transform.SetParent(root, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(forward));
        var b = g.AddComponent<BoxCollider>(); b.isTrigger = true; b.size = new Vector3(3.6f, 3f, 1f); b.center = new Vector3(0f, 1.5f, 0f);
        var d = g.AddComponent<LocationDoor>(); d.leadsTo = to; d.label = label;
    }
}
#endif
