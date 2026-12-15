// Missions: each chapter is a chain of named missions, each with its own objectives, shown one step at a time.
// A mission opens with a title card (name + tagline) and closes with MISSION PASSED; the next one starts by itself.
// Finished missions are remembered (story flags "mission:<id>"), so a reload carries on where you left off.
//
// Objective kinds (the "how" column):
//   shard:<Name>        pick up that shard (Sight, Warmth, Echo)
//   reach:<Object>:<m>  get within <m> metres of the object with that name
//   talk:<NPC name>     finish a conversation with that NPC ("talk:*" = anyone)
//   id:<objective id>   completed by an ObjectiveTrigger, StoryBeat, NPC line or MissionZone using that id
//   flag:<story flag>   that story flag is set
//   scene:<Scene>       arrive in that scene (the mission carries over the transition)
// A reach/talk step whose object or NPC isn't in the level is skipped, so a missing prop never blocks the story.
// Add or edit missions in the table below; ids must be unique.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class ShardMissions : MonoBehaviour
{
    public class Step { public string text, how; public Step(string text, string how) { this.text = text; this.how = how; } }
    public class Mission { public string id, scene, name, tagline, voice; public Step[] steps; }

    public static readonly Mission[] All =
    {
        // ---- Chapter 1: Prologue Castle
        new Mission { id = "p1", scene = "Prologue Castle", name = "THE NIGHT THE LIGHT BROKE", tagline = "Something shattered the Lightstone. Find out what.", voice = "mission_p1",
            steps = new[] { new Step("Look out over the grounds from the {north pillar}", "reach:Pillar North:7"),
                            new Step("Find anyone who survived the night", "talk:*"),
                            new Step("Check the ward-stone at the {west pillar}", "reach:Pillar West:7") } },
        new Mission { id = "p2", scene = "Prologue Castle", name = "KEEPERS' ROAD", tagline = "The old road leads out of Veyra. Take it.", voice = "mission_p2",
            steps = new[] { new Step("Take the southern road past the {southwest pillar}", "reach:Pillar Southwest:8"),
                            new Step("Leave the castle for the {Forest of Echoes}", "scene:Forest") } },
        // ---- Chapter 2: Forest
        new Mission { id = "f1", scene = "Forest", name = "WHERE THE CRYSTALS SING", tagline = "Follow the song through the trees.", voice = "mission_f1",
            steps = new[] { new Step("Follow the crystal song into the trees", "reach:Crystalsv02:9"),
                            new Step("Claim the {Shard of Sight}", "shard:Sight") } },
        new Mission { id = "f2", scene = "Forest", name = "LANTERN-BEARERS", tagline = "Someone in these woods knows the way north.", voice = "mission_f2",
            steps = new[] { new Step("Find someone who knows the way north", "talk:*"),
                            new Step("Head for the {Mountain Pass}", "scene:Mountain Pass") } },
        // ---- Chapter 3: Mountain Pass
        new Mission { id = "m1", scene = "Mountain Pass", name = "WHITE SILENCE", tagline = "The storm takes the careless. Move between the gusts.", voice = "mission_m1",
            steps = new[] { new Step("Find the {Shard of Warmth} before the storm takes you", "shard:Warmth") } },
        new Mission { id = "m2", scene = "Mountain Pass", name = "OVER THE TOP", tagline = "The sky is clearing. Cross the summit.", voice = "mission_m2",
            steps = new[] { new Step("Cross the summit to the {Ancient Ruins}", "scene:Ancient Ruins") } },
        // ---- Chapter 4: Ancient Ruins
        new Mission { id = "r1", scene = "Ancient Ruins", name = "THE SCHOLAR'S WARNING", tagline = "Tomas has watched the golem for years. Listen to him.", voice = "mission_r1",
            steps = new[] { new Step("Find the scholar among the ruins", "talk:Tomas") } },
        new Mission { id = "r2", scene = "Ancient Ruins", name = "STONE THAT REMEMBERS", tagline = "The golem puts everything back where it belongs. Don't be found.", voice = "mission_r2",
            steps = new[] { new Step("Sneak past the [Golem] into the {Keep}", "id:keep"),
                            new Step("Take the {Shard of Echo}", "shard:Echo") } },
        // ---- Chapter 5: Climax
        new Mission { id = "c1", scene = "Climax Ancient Ruins", name = "THE BEACON", tagline = "Three shards. One light. Bring it home.", voice = "mission_c1",
            steps = new[] { new Step("Climb to the {beacon}", "reach:Castle:22"),
                            new Step("Restore the light of Veyra", "id:beacon") } },
    };

    public static Mission Active { get; private set; }
    public static int StepIndex { get; private set; }
    static readonly HashSet<string> doneIds = new HashSet<string>(); static readonly HashSet<string> talked = new HashSet<string>();
    static ShardMissions runner;

    public static bool IsDone(string missionId) => Story.Has("mission:" + missionId);
    /// Hooks for other systems (HUD objectives, dialogue, zones).
    public static void ObjectiveDone(string id) { if (!string.IsNullOrEmpty(id)) doneIds.Add(id); }
    public static void Talked(string npc) => talked.Add(npc ?? "");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    static void Loaded(Scene s, LoadSceneMode m)
    {
        if (m != LoadSceneMode.Single) return;
        // a mission whose current step is "arrive here" finishes on arrival
        if (Active != null && Active.steps[StepIndex].how == "scene:" + s.name) { Story.Set("mission:" + Active.id); Active = null; }
        doneIds.Clear(); talked.Clear();
        if (!All.Any(x => x.scene == s.name)) return;
        runner = new GameObject("Missions").AddComponent<ShardMissions>();
        SceneManager.MoveGameObjectToScene(runner.gameObject, s);
    }

    IEnumerator Start()
    {
        yield return new WaitForSeconds(2.5f);                     // let the HUD build and the level fade in
        string scene = gameObject.scene.name;
        while (true)
        {
            var next = All.FirstOrDefault(x => x.scene == scene && !IsDone(x.id));
            if (next == null) yield break;
            yield return Run(next);
        }
    }

    IEnumerator Run(Mission m)
    {
        Active = m; StepIndex = 0;
        float voiceLen = ShardVoice.Speak(ShardVoice.Find(m.voice), null);
        yield return Card(m.name, m.tagline, Mathf.Max(4f, voiceLen));
        for (StepIndex = 0; StepIndex < m.steps.Length; StepIndex++)
        {
            var s = m.steps[StepIndex]; string oid = "mission." + m.id + "." + StepIndex;
            if (Skip(s)) continue;
            ShardlightHUD.AddObjective(oid, s.text);
            while (!Done(s)) yield return null;
            if (s.how.StartsWith("scene:")) yield break;          // finishes in the next level
            ShardlightHUD.CompleteObjective(oid);
            yield return new WaitForSeconds(1f);
        }
        Story.Set("mission:" + m.id); Active = null;
        ShardlightHUD.PlayChime(1);
        yield return Card("MISSION PASSED", m.name, 3.5f);
    }

    static string[] Parts(Step s) => s.how.Split(':');
    static bool Skip(Step s)
    {
        var p = Parts(s);
        bool missing = p[0] == "reach" && !GameObject.Find(p[1]) || p[0] == "talk" && p[1] != "*" && !FindObjectsByType<NPCDialogue>(FindObjectsSortMode.None).Any(n => n.npcName == p[1])
                       || p[0] == "talk" && p[1] == "*" && FindObjectsByType<NPCDialogue>(FindObjectsSortMode.None).Length == 0;
        if (missing) Debug.Log("Missions: skipped \"" + s.text + "\" (" + s.how + " is not in this level).");
        return missing;
    }
    static bool Done(Step s)
    {
        var p = Parts(s);
        switch (p[0])
        {
            case "shard": return ShardlightHUD.HasShard(p[1]);
            case "reach":
                var go = GameObject.Find(p[1]); var cam = Camera.main;
                float r = p.Length > 2 && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 5f;
                if (!go || !cam) return !go;
                var a = cam.transform.position; var b = go.transform.position; a.y = b.y = 0f;
                return Vector3.Distance(a, b) < r;
            case "talk": return p[1] == "*" ? talked.Count > 0 : talked.Contains(p[1]);
            case "id": return doneIds.Contains(p[1]);
            case "flag": return Story.Has(p[1]);
            default: return false;                                 // scene: completes on load
        }
    }

    // ------------------------------------------------------------------------- title cards (letterboxed, GTA style)
    public static IEnumerator Card(string title, string subtitle, float seconds)
    {
        var cam = Camera.main; bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
        var go = new GameObject("Mission Card", typeof(RectTransform)); var canvas = go.AddComponent<Canvas>();
        if (vr && cam)
        {
            canvas.renderMode = RenderMode.WorldSpace; var rt = (RectTransform)go.transform; rt.sizeDelta = new Vector2(1600, 900); rt.localScale = Vector3.one * .0016f;
            var f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized; go.transform.SetPositionAndRotation(cam.transform.position + f * 2.4f, Quaternion.LookRotation(f));
        }
        else { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 500; var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); }
        var group = go.AddComponent<CanvasGroup>(); group.alpha = 0f;
        Bar(go.transform, 1f); Bar(go.transform, 0f);
        var t = Label(go.transform, title, 78, new Vector2(0, 40), FontStyles.Bold); t.characterSpacing = 12; t.color = new Color(1f, .82f, .4f);
        Label(go.transform, subtitle, 32, new Vector2(0, -40), FontStyles.Italic);
        Narrator.Say(title + ". " + subtitle);
        for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / .6f) { group.alpha = k; yield return null; }
        group.alpha = 1f; yield return new WaitForSecondsRealtime(seconds);
        for (float k = 1; k > 0f; k -= Time.unscaledDeltaTime / .8f) { group.alpha = k; yield return null; }
        Destroy(go);
    }
    static void Bar(Transform parent, float y)
    {
        var rt = new GameObject("Bar", typeof(RectTransform)).GetComponent<RectTransform>(); rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0, y); rt.anchorMax = new Vector2(1, y); rt.pivot = new Vector2(.5f, y); rt.sizeDelta = new Vector2(0, 130);
        rt.gameObject.AddComponent<Image>().color = Color.black;
    }
    static TextMeshProUGUI Label(Transform parent, string s, float size, Vector2 pos, FontStyles style)
    {
        var rt = new GameObject("Text", typeof(RectTransform)).GetComponent<RectTransform>(); rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f); rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(1500, 100);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>(); t.text = s; t.fontSize = size; t.fontStyle = style; t.alignment = TextAlignmentOptions.Center; t.color = Color.white; t.raycastTarget = false;
        return t;
    }
}
