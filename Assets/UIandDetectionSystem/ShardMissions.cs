// Missions: every chapter is a chain of named missions, each a short list of objectives shown one at a time.
// A mission opens with a letterboxed title card and closes with MISSION PASSED once you have actually done its
// objectives. When a chapter's last mission is passed, the chapter ends and the story moves on:
//   Prologue Castle (grounds + great hall) -> cast out into the Mountain Pass -> the Forest -> back where it all
//   started, now the Ancient Ruins (grounds + ruined hall) -> the Beacon.
// A location's outside and inside share its missions: walking through a LocationDoor keeps the mission going.
// Finished missions are saved per slot (story flags "mission:<id>").
//
// Objective kinds (the "how" text):
//   explore:<m>              walk <m> metres (any direction; counts while this objective is shown)
//   visit:<Scene>            go through the door into that scene
//   reach:<Object>:<m>       get within <m> metres of the object with that name
//   at:<Scene>:<x>:<z>:<m>   get within <m> metres of that spot in that scene
//   survive:<seconds>        stay free (not captured) that long
//   army:<waves>:<per wave>  defeat the Iron Army (ShardArmy) wave by wave
//   shard:<Name> / talk:<NPC> / id:<objective id> / flag:<story flag>
// If a reach/shard/talk target isn't in the level, that objective becomes "explore 30 m" instead, so the story
// never stalls and nothing is ever passed without being played.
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
    public class Mission { public string id, chapter, name, tagline, voice, outro; public Step[] steps; }

    public static readonly Mission[] All =
    {
        // ---- Chapter 1: Prologue Castle (grounds + great hall)
        new Mission { id = "p1", chapter = "Prologue Castle", name = "THE NIGHT THE LIGHT BROKE", tagline = "The Lightstone is silent. Something is wrong.", voice = "mission_p1",
            steps = new[] { new Step("Speak with {Maren} on the grounds", "talk:Maren"),
                            new Step("Carry the {light orb} to the empty bowl by the gate", "id:ball_gate"),
                            new Step("Go into the {castle} through the gate", "visit:Castle Interior") } },
        new Mission { id = "p2", chapter = "Prologue Castle", name = "ASHES IN THE GREAT HALL", tagline = "The hall is empty. The light is gone.", voice = "mission_p2",
            outro = "Vane's guardians seize you and cast you out into the mountains.",
            steps = new[] { new Step("Speak with {Brother Aldric}", "talk:Aldric"),
                            new Step("Wake the {throne}: touch the sigil stones in order", "id:throne_sigils"),
                            new Step("Step into the {blue light} before the throne", "at:Castle Interior:0:9.8:2") } },
        // ---- Chapter 2: Mountain Pass
        new Mission { id = "m1", chapter = "Mountain Pass", name = "CAST OUT", tagline = "The Watchers move only when you look away.", voice = "mission_m1",
            steps = new[] { new Step("Listen to {Kell}, the scout", "talk:Kell"),
                            new Step("Walk up the valley past the [Watchers]. Keep your eyes on them", "at:Mountain Pass:0:-24:6") } },
        new Mission { id = "m2", chapter = "Mountain Pass", name = "THROUGH THE IRON ARMY", tagline = "Vane's army holds the pass. Get through it.", voice = "mission_m2",
            outro = "Beyond the summit, the trees close in around you.",
            steps = new[] { new Step("Fight your way through the [Iron Army]", "army:3:4"),
                            new Step("Claim the {Shard of Warmth} at the head of the valley", "shard:Warmth"),
                            new Step("Step into the {blue light} to leave the mountains", "at:Mountain Pass:6:-13:2") } },
        // ---- Chapter 3: Forest
        new Mission { id = "f1", chapter = "Forest", name = "WHERE THE CRYSTALS SING", tagline = "Follow the song through the trees.", voice = "mission_f1",
            steps = new[] {
                            new Step("Recover five {forest crystals} and place them at the Ancient Tree", "chimes"),
                            new Step("Claim the {Shard of Sight}", "shard:Sight") } },
        // ---- Chapter 4: Ancient Ruins (ruined grounds + ruined hall)
        new Mission { id = "r1", chapter = "Ancient Ruins", name = "WHERE IT ALL STARTED", tagline = "The castle you left is ruins now. How long were you gone?", voice = "mission_r1",
            steps = new[] { new Step("Speak to {Tomas} at the old castle", "flag:echoes:tomas"),
                            new Step("Restore the {three monuments} in the castle grounds", "flag:echoes:gate"),
                            new Step("Go into the ruined {hall}", "visit:Ruins Castle Interior") } },
        new Mission { id = "r2", chapter = "Ancient Ruins", name = "STONE THAT REMEMBERS", tagline = "The hall remembers the night the light broke.", voice = "mission_r2",
            outro = "Three shards. One light. The beacon waits.",
            steps = new[] { new Step("Answer the {mirrored bells} in the hall", "flag:echoes:throne"),
                            new Step("Take the {Shard of Echo} from the broken throne", "shard:Echo") } },
        // ---- Chapter 5: The Beacon
        new Mission { id = "c1", chapter = "Climax Ancient Ruins", name = "THE BEACON", tagline = "Bring the light home.", voice = "mission_c1",
            steps = new[] { new Step("Climb to the {beacon}", "reach:Castle:22"),
                            new Step("Restore the light of Veyra", "survive:20") } },
    };

    public static Mission Active { get; private set; }
    public static int StepIndex { get; private set; }
    static readonly HashSet<string> doneIds = new HashSet<string>(); static readonly HashSet<string> talked = new HashSet<string>();
    static float explored, freeTime; static Vector3 lastPos; static bool hasLast;

    public static bool IsDone(string missionId) => Story.Has("mission:" + missionId);
    public static void ObjectiveDone(string id) { if (!string.IsNullOrEmpty(id)) doneIds.Add(id); }
    public static void Talked(string npc) => talked.Add(npc ?? "");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    static void Loaded(Scene s, LoadSceneMode m)
    {
        if (m != LoadSceneMode.Single) return;
        hasLast = false; ShardArmy.ResetArmy();
        string chapter = Story.Home(s.name);
        if (Active != null && Active.chapter != chapter) Active = null;     // left the location (new game, menu, next chapter)
        if (!All.Any(x => x.chapter == chapter)) return;
        var go = new GameObject("Missions"); SceneManager.MoveGameObjectToScene(go, s);
        var runner = go.AddComponent<ShardMissions>();
        if (chapter == "Ancient Ruins") EchoRuins.Build(s.name);
        if (s.name == "Forest")
        {
            foreach (var pickup in FindObjectsByType<ShardPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (pickup.shardName != "Sight") continue;
                ForestChimes.Lock(pickup);
                pickup.onCollected.AddListener(runner.FinishForest);
                break;
            }
        }
    }

    bool leavingForest;
    void FinishForest()
    {
        if (leavingForest) return;
        leavingForest = true;
        ShardObjectiveMarker.Target = null;
        ShardlightHUD.CompleteObjective("mission.f1.1");
        Story.Set("mission:f1");
        Story.Set("chapter:Forest");
        ResetRun();
        Story.NextChapter();
    }

#if UNITY_EDITOR
    // One-shot playtest from the open Mountain Pass scene. No story flags or saved progress changed to skip m1.
    const string TestArmyKey = "Shardlight.TestIronArmy";
    [UnityEditor.MenuItem("Tools/Shardlight/Test Iron Army %&F8")]
    static void TestArmy()
    {
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode ||
            SceneManager.GetActiveScene().name != "Mountain Pass")
        {
            Debug.LogWarning("Open Mountain Pass in Edit mode first.");
            return;
        }
        UnityEditor.SessionState.SetBool(TestArmyKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    IEnumerator PauseAtWave()
    {
        yield return new WaitUntil(() => IronSoldier.Active.Count > 0);
        yield return new WaitForSeconds(4f);
        UnityEditor.EditorApplication.isPaused = true;
    }
#endif

    IEnumerator Start()
    {
        yield return new WaitForSeconds(2f);                       // let the HUD build and the level fade in
        string chapter = Story.Home(gameObject.scene.name);
#if UNITY_EDITOR
        if (chapter == "Mountain Pass" && UnityEditor.SessionState.GetBool(TestArmyKey, false))
        {
            UnityEditor.SessionState.EraseBool(TestArmyKey);
            Active = All.First(x => x.id == "m2");
            StepIndex = 0;
            StartCoroutine(PauseAtWave());
        }
#endif
        // Older checkpoints may already have Sight but still expect the old exit quest.
        if (chapter == "Forest" && ShardlightHUD.HasShard("Sight")) { FinishForest(); yield break; }
        if (Active != null) { yield return Run(Active, StepIndex, false); }
        while (!leavingForest)
        {
            var next = All.FirstOrDefault(x => x.chapter == chapter && !IsDone(x.id));
            if (next == null) break;
            yield return Run(next, 0, true);
            if (Active != null) yield break;                       // mission continues in another scene of this location
        }
        if (leavingForest) yield break;
        // chapter over: everything here is done
        var last = All.LastOrDefault(x => x.chapter == chapter);
        if (last != null && IsDone(last.id) && !Story.Has("chapter:" + chapter))
        {
            Story.Set("chapter:" + chapter);
            if (!string.IsNullOrEmpty(last.outro)) { Story.LockMovement(true); yield return Card("CHAPTER COMPLETE", last.outro, 5f); }
            Story.NextChapter();
        }
    }


    IEnumerator Run(Mission m, int from, bool intro)
    {
        Active = m; StepIndex = from;
        if (intro) { float v = ShardVoice.Speak(ShardVoice.Find(m.voice), null); yield return Card(m.name, m.tagline, Mathf.Max(4f, v)); }
        if (leavingForest) yield break;
        for (StepIndex = from; StepIndex < m.steps.Length; StepIndex++)
        {
            var s = Resolve(m.steps[StepIndex]); string oid = "mission." + m.id + "." + StepIndex;
            if (s.how.StartsWith("id:") && Story.Has("puzzle:" + s.how.Substring(3))) continue;   // puzzle already solved (and gone): never mention it
            explored = 0f; freeTime = 0f;
            ShardlightHUD.AddObjective(oid, s.text);
            ShardObjectiveMarker.Ensure();
            while (!leavingForest && !Done(s)) { ShardObjectiveMarker.Target = TargetOf(s); yield return null; }
            if (leavingForest) yield break;
            ShardObjectiveMarker.Target = null;                    // a door into another scene ends this runner; the next one resumes here
            ShardlightHUD.CompleteObjective(oid);
            if (m.id != "f1") yield return new WaitForSeconds(1.2f);
        }
        Story.Set("mission:" + m.id); Active = null;
        ShardlightHUD.PlayChime(1);
        yield return Card("MISSION PASSED", m.name, 3.5f);
    }
    /// New game / load: forget any mission that was mid-way (its progress is in the save, not here).
    public static void ResetRun() { Active = null; StepIndex = 0; }

    // a target that isn't in this level becomes plain exploring, so nothing is skipped or passed for free
    Step Resolve(Step s)
    {
        var p = s.how.Split(':');
        bool missing = p[0] == "reach" && !GameObject.Find(p[1])
                    || p[0] == "shard" && FindObjectsByType<ShardPickup>(FindObjectsSortMode.None).Length == 0 && !ShardlightHUD.HasShard(p[1])
                    || p[0] == "talk" && !FindObjectsByType<NPCDialogue>(FindObjectsSortMode.None).Any(n => p[1] == "*" || n.npcName == p[1]);
        if (!missing) return s;
        Debug.Log("Missions: \"" + s.text + "\" (" + s.how + ") has no target in this level; using explore:30.");
        return new Step(s.text, "explore:30");
    }

    bool Done(Step s)
    {
        var p = s.how.Split(':'); var cam = Camera.main; var ci = System.Globalization.CultureInfo.InvariantCulture;
        // distance walked and time free are counted here every frame
        if (cam)
        {
            var pos = cam.transform.position; pos.y = 0f;
            if (hasLast) { float d = Vector3.Distance(pos, lastPos); if (d < 2f || (Project.Forest.PlayerRuntimeMode.VRActive && d <= 12f && !ShardlightFail.Showing && !ShardlightMenus.IsOpen)) explored += d; }
            lastPos = pos; hasLast = true;
        }
        if (!ShardlightFail.Showing && !ShardlightMenus.IsOpen) freeTime += Time.deltaTime;
        switch (p[0])
        {
            case "explore": return explored >= float.Parse(p[1], ci);
            case "army": if (!ShardArmy.Running && !ShardArmy.Cleared) ShardArmy.Begin(int.Parse(p[1]), int.Parse(p[2])); return ShardArmy.Cleared;
            case "survive": return freeTime >= float.Parse(p[1], ci);
            case "visit": return gameObject.scene.name == p[1];
            case "chimes": return ForestChimes.Solved;
            case "shard": return ShardlightHUD.HasShard(p[1]);
            case "talk": return p[1] == "*" ? talked.Count > 0 : talked.Contains(p[1]);
            case "id": return doneIds.Contains(p[1]);
            case "flag": return Story.Has(s.how.Substring("flag:".Length));
            case "reach":
            {
                var go = GameObject.Find(p[1]); float r = p.Length > 2 ? float.Parse(p[2], ci) : 5f;
                return go && cam && Flat(cam.transform.position, go.transform.position) < r;
            }
            case "at":
                return gameObject.scene.name == p[1] && cam && Flat(cam.transform.position, new Vector3(float.Parse(p[2], ci), 0f, float.Parse(p[3], ci))) < float.Parse(p[4], ci);
        }
        return false;
    }
    // where this objective is, for the yellow marker and the map (null = no single place)
    Vector3? TargetOf(Step s)
    {
        var p = s.how.Split(':'); var ci = System.Globalization.CultureInfo.InvariantCulture;
        switch (p[0])
        {
            case "reach": { var g = GameObject.Find(p[1]); return g ? g.transform.position : (Vector3?)null; }
            case "at": return gameObject.scene.name == p[1] ? new Vector3(float.Parse(p[2], ci), 0f, float.Parse(p[3], ci)) : (Vector3?)null;
            case "chimes": return null; // Explore the forest without a waypoint.
            case "shard": foreach (var sp in FindObjectsByType<ShardPickup>(FindObjectsSortMode.None)) if (sp.shardName == p[1]) return sp.transform.position + Vector3.down * 1.1f; return null;
            case "talk": foreach (var n in FindObjectsByType<NPCDialogue>(FindObjectsSortMode.None)) if (p[1] == "*" || n.npcName == p[1]) return n.transform.position; return null;
            case "visit": foreach (var d in FindObjectsByType<LocationDoor>(FindObjectsSortMode.None)) if (d.leadsTo == p[1]) return d.transform.position; return null;
            case "army": foreach (var sp in FindObjectsByType<ShardPickup>(FindObjectsSortMode.None)) return sp.transform.position + Vector3.down * 1.1f; return null;   // keep pointing the way on (the shard) while you fight
            case "id":
                foreach (var z in FindObjectsByType<ShardRunePuzzle>(FindObjectsSortMode.None)) if (z.puzzleId == p[1]) return z.transform.position - z.transform.forward * 2f;   // stand in front of the stones
                foreach (var z in FindObjectsByType<ShardCarryPuzzle>(FindObjectsSortMode.None)) if (z.puzzleId == p[1]) return z.MarkerPosition;                             // the orb, then the bowl
                return null;
        }
        return null;
    }
    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    // ------------------------------------------------------------------------- title cards (letterboxed)
    /// True while a title card is up: golems don't notice you then.
    public static bool Grace { get; private set; }
    public static IEnumerator Card(string title, string subtitle, float seconds)
    {
        Grace = true;
        var cam = Camera.main; bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
        var go = new GameObject("Mission Card", typeof(RectTransform)); var canvas = go.AddComponent<Canvas>();
        if (vr && cam)
        {
            canvas.renderMode = RenderMode.WorldSpace; var rt = (RectTransform)go.transform; rt.sizeDelta = new Vector2(1600, 900); rt.localScale = Vector3.one * .0016f;
            var f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized; go.transform.SetPositionAndRotation(cam.transform.position + f * 2.4f, Quaternion.LookRotation(f));
        }
        else { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 500; var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); }
        DontDestroyOnLoad(go);
        var group = go.AddComponent<CanvasGroup>(); group.alpha = 0f;
        Bar(go.transform, 1f); Bar(go.transform, 0f);
        var t = Label(go.transform, title, 72, new Vector2(0, 40), FontStyles.Bold); t.characterSpacing = 12; t.color = new Color(.9f, .8f, .6f);
        Label(go.transform, subtitle, 30, new Vector2(0, -40), FontStyles.Italic);
        Narrator.Say(title + ". " + subtitle);
        for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / .6f) { group.alpha = k; yield return null; }
        group.alpha = 1f; yield return new WaitForSecondsRealtime(seconds);
        Grace = false;
        for (float k = 1; k > 0f; k -= Time.unscaledDeltaTime / .8f) { if (!go) yield break; group.alpha = k; yield return null; }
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
