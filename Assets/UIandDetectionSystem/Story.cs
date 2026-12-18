using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Shardlight's story spine. Static, so any script (or a UnityEvent through StoryBeat) can use it.
///  - Chapter order + titles, New Game / Continue / next chapter (with the menu's loading screen)
///  - Saving: current chapter, shards carried between chapters, checkpoints, one-time story flags
///  - Scripted moments: fade to/from black (VR + desktop) and pausing the player's movement
/// Scene names below must match your scenes in Build Settings.
public static class Story
{
    public static string[] Chapters = { "Prologue Castle", "Mountain Pass", "Forest", "Ancient Ruins", "Climax Ancient Ruins" };
    public static string[] Titles = { "THE NIGHT THE LIGHT BROKE", "CAST OUT", "THE FOREST OF ECHOES", "WHERE IT ALL STARTED", "THE BEACON" };
    /// Interiors belong to their location's chapter (entered through a LocationDoor, never walked into).
    public static readonly System.Collections.Generic.Dictionary<string, string> Interiors = new System.Collections.Generic.Dictionary<string, string>
    { ["Castle Interior"] = "Prologue Castle", ["Ruins Castle Interior"] = "Ancient Ruins" };
    public static string Home(string scene) => Interiors.TryGetValue(scene, out var h) ? h : scene;
    public static string MainMenuScene = "MainMenu";

    // ---------------------------------------------------------------- save slots
    // Three saves. Slot 1 uses the original keys, so progress from before slots existed is Slot 1.
    // Everything below (chapter, shards, story flags incl. finished missions, checkpoint) is per slot.
    public const int Slots = 3;
    public static int Slot { get => Mathf.Clamp(PlayerPrefs.GetInt("story.slot", 1), 1, Slots); set { PlayerPrefs.SetInt("story.slot", Mathf.Clamp(value, 1, Slots)); PlayerPrefs.Save(); } }
    static string Prefix(int slot) => slot <= 1 ? "story." : "story.s" + slot + ".";
#if UNITY_EDITOR
    // Direct Forest and Ancient Ruins playtests get a separate scratch save. A scene reload during
    // the same run keeps it, while returning to the menu restores normal slots.
    const string PuzzlePreview = "editor.forestPreview.";
    static bool preview;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void BeginPreview()
    {
        SceneManager.sceneLoaded -= EndPreviewAtMenu;
        string scene = SceneManager.GetActiveScene().name;
        preview = scene == "Forest" || scene == "Ancient Ruins";
        if (!preview) return;
        SceneManager.sceneLoaded += EndPreviewAtMenu;
        ClearKeys(PuzzlePreview);
        ShardMissions.ResetRun();
    }

    static void EndPreviewAtMenu(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != MainMenuScene) return;
        preview = false;
        SceneManager.sceneLoaded -= EndPreviewAtMenu;
    }
    static string K => preview ? PuzzlePreview : Prefix(Slot);
#else
    static string K => Prefix(Slot);
#endif
    public static bool SlotUsed(int slot) => PlayerPrefs.HasKey(Prefix(slot) + "chapter");
    public static bool AnySave { get { for (int i = 1; i <= Slots; i++) if (SlotUsed(i)) return true; return false; } }
    public static int ShardCount(int slot) { int n = 0; foreach (var s in PlayerPrefs.GetString(Prefix(slot) + "shards", "").Split(',')) if (s.Length > 0) n++; return n; }
    /// "Chapter 2 · The Forest of Echoes · 1 shard · 15 Dec 21:40", or "Empty".
    public static string SlotInfo(int slot)
    {
        if (!SlotUsed(slot)) return "Empty";
        string ch = PlayerPrefs.GetString(Prefix(slot) + "chapter", Chapters[0]); int i = System.Array.IndexOf(Chapters, ch);
        string title = i >= 0 && i < Titles.Length ? "Chapter " + (i + 1) + " · " + System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Titles[i].ToLowerInvariant()) : ch;
        int n = ShardCount(slot); string when = PlayerPrefs.GetString(Prefix(slot) + "time", "");
        return title + " · " + n + (n == 1 ? " shard" : " shards") + (when.Length > 0 ? " · " + when : "");
    }
    /// 0..1: how much of the story this slot has finished (missions passed out of all missions).
    public static float SlotProgress(int slot)
    {
        if (!SlotUsed(slot)) return 0f;
        string flags = PlayerPrefs.GetString(Prefix(slot) + "flags", "|"); int done = 0;
        foreach (var m in ShardMissions.All) if (flags.Contains("|mission:" + m.id + "|")) done++;
        return ShardMissions.All.Length > 0 ? done / (float)ShardMissions.All.Length : 0f;
    }
    /// Short line for the slot screen: "Ch. 2 · Cast Out · 1/3 shards · 15 Dec 21:40".
    public static string SlotShort(int slot)
    {
        if (!SlotUsed(slot)) return "Empty";
        string ch = PlayerPrefs.GetString(Prefix(slot) + "chapter", Chapters[0]); int i = System.Array.IndexOf(Chapters, Home(ch));
        string title = i >= 0 && i < Titles.Length ? "Ch. " + (i + 1) + " \u00b7 " + System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Titles[i].ToLowerInvariant()) : ch;
        string when = PlayerPrefs.GetString(Prefix(slot) + "time", "");
        return title + " \u00b7 " + ShardCount(slot) + "/3 shards" + (when.Length > 0 ? " \u00b7 " + when : "");
    }
    static void Stamp() { PlayerPrefs.SetString(K + "time", System.DateTime.Now.ToString("d MMM HH:mm")); }
    /// Save now, here (Pause > Save Game): your spot in this chapter, shards and story progress.
    public static bool SaveGame()
    {
        var p = Player(); if (Chapter < 0 || !p) return false;
        var cam = Camera.main; var at = new GameObject("save point").transform;
        at.SetPositionAndRotation(p.position, Quaternion.Euler(0f, cam ? cam.transform.eulerAngles.y : p.eulerAngles.y, 0f));
        SaveCheckpoint(at); Object.Destroy(at.gameObject);
        return true;
    }
    public static void DeleteSlot(int slot) => ClearKeys(Prefix(slot));
    static void ClearKeys(string prefix)
    {
        foreach (var k in new[] { "chapter", "shards", "flags", "cp.scene", "cp.x", "cp.y", "cp.z", "cp.yaw", "time", "inv" }) PlayerPrefs.DeleteKey(prefix + k);
        PlayerPrefs.Save();
    }

    // ---------------------------------------------------------------- chapters
    /// Index of the chapter that's playing (-1 = not a story scene, e.g. the menu).
    public static int Chapter => System.Array.IndexOf(Chapters, Home(SceneManager.GetActiveScene().name));
    public static bool HasSave => PlayerPrefs.HasKey(K + "chapter");
    public static string SavedChapter => PlayerPrefs.GetString(K + "chapter", Chapters[0]);

    public static void NewGame()
    {
        DeleteSlot(Slot); ShardMissions.ResetRun();
        Inventory.Clear(); ShardlightHUD.ResetProgress(); WantedSystem.Clear();
        PlayerPrefs.SetString(K + "chapter", Chapters[0]); Stamp(); PlayerPrefs.Save();
        Load(Chapters[0]);
    }

    public static void Continue()
    {
        RestoreShards(); RestoreInventory(); ShardMissions.ResetRun();
        Load(SavedChapter);
    }

    /// Finish this chapter: save, then load the next one (or the main menu after the last).
    public static void NextChapter()
    {
        SaveShards(); ClearCheckpoint();
        int i = Chapter;
        if (i < 0 || i + 1 >= Chapters.Length) { PlayerPrefs.DeleteKey(K + "chapter"); Load(MainMenuScene, "THE LIGHT RETURNS"); return; }
        PlayerPrefs.SetString(K + "chapter", Chapters[i + 1]); Stamp(); PlayerPrefs.Save();
        Load(Chapters[i + 1]);
    }

    public static void Load(string scene, string title = null)
    {
        int i = System.Array.IndexOf(Chapters, scene);
        if (title == null) title = i >= 0 && i < Titles.Length ? Titles[i] : scene.ToUpperInvariant();
        LockMovement(false);
        ShardlightMenus.LoadScene(scene, title);
    }

    // ---------------------------------------------------------------- flags (things that should only happen once)
    public static bool Has(string flag) => PlayerPrefs.GetString(K + "flags", "|").Contains("|" + flag + "|");
    public static void Set(string flag)
    {
        if (string.IsNullOrEmpty(flag) || Has(flag)) return;
        PlayerPrefs.SetString(K + "flags", PlayerPrefs.GetString(K + "flags", "|") + flag + "|"); PlayerPrefs.Save();
    }

    public static void Unset(string flag)
    {
        if (string.IsNullOrEmpty(flag) || !Has(flag)) return;
        PlayerPrefs.SetString(K + "flags", PlayerPrefs.GetString(K + "flags", "|").Replace("|" + flag + "|", "|")); PlayerPrefs.Save();
    }

    // ---------------------------------------------------------------- shards between chapters
    static List<string> HudShards()
    {
        var f = typeof(ShardlightHUD).GetField("shards", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return f != null ? f.GetValue(null) as List<string> : null;
    }
    public static void SaveShards() { var s = HudShards(); if (s != null) PlayerPrefs.SetString(K + "shards", string.Join(",", s)); SaveInventory(); PlayerPrefs.Save(); }

    // ---------------------------------------------------------------- satchel (saved with the shards)
    const char Field = '\u001f', Entry = '\u001e';
    static void SaveInventory()
    {
        var parts = new List<string>();
        foreach (var i in Inventory.Items) parts.Add(i.id + Field + i.name + Field + i.description);
        PlayerPrefs.SetString(K + "inv", string.Join(Entry.ToString(), parts));
    }
    public static void RestoreInventory()
    {
        Inventory.Clear();
        foreach (var e in PlayerPrefs.GetString(K + "inv", "").Split(Entry))
        {
            var f = e.Split(Field); if (f.Length < 3 || f[0].Length == 0) continue;
            Inventory.Add(f[0], f[1], f[2], false);           // quietly, no pickup message
        }
    }
    public static void RestoreShards()
    {
        var s = HudShards(); if (s == null) return;
        foreach (var n in PlayerPrefs.GetString(K + "shards", "").Split(','))
            if (n.Length > 0 && !s.Contains(n)) s.Add(n);   // silently, no chime
    }

    // ---------------------------------------------------------------- checkpoints
    public static void SaveCheckpoint(Transform at)
    {
        PlayerPrefs.SetString(K + "cp.scene", SceneManager.GetActiveScene().name);
        PlayerPrefs.SetFloat(K + "cp.x", at.position.x); PlayerPrefs.SetFloat(K + "cp.y", at.position.y); PlayerPrefs.SetFloat(K + "cp.z", at.position.z);
        PlayerPrefs.SetFloat(K + "cp.yaw", at.eulerAngles.y);
        PlayerPrefs.SetString(K + "chapter", SceneManager.GetActiveScene().name);
        SaveShards(); Stamp(); PlayerPrefs.Save();
    }
    public static void ClearCheckpoint() { PlayerPrefs.DeleteKey(K + "cp.scene"); }
    static bool CheckpointHere => PlayerPrefs.GetString(K + "cp.scene", "") == SceneManager.GetActiveScene().name;

    /// Back to the last checkpoint in this chapter (or the chapter start), with a quick fade.
    public static void Respawn() => Runner.Go(RespawnRoutine());
    static IEnumerator RespawnRoutine()
    {
        yield return Fade(1f, .35f);
        WantedSystem.Clear();
        if (CheckpointHere) MovePlayer(new Vector3(PlayerPrefs.GetFloat(K + "cp.x"), PlayerPrefs.GetFloat(K + "cp.y"), PlayerPrefs.GetFloat(K + "cp.z")), PlayerPrefs.GetFloat(K + "cp.yaw"));
        else { Load(SceneManager.GetActiveScene().name, "RETURNING"); yield break; }
        yield return new WaitForSeconds(.2f);
        yield return Fade(0f, .5f);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook() { SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded; OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    static void OnLoaded(Scene s, LoadSceneMode m)
    {
        fadeAlpha = 0f; LockMovement(false);
        if (Chapter >= 0 && CheckpointHere) Runner.Go(PlaceAtCheckpoint());   // continuing mid-chapter
    }
    static IEnumerator PlaceAtCheckpoint()
    {
        yield return null; yield return null;   // let the player rig set itself up first
        MovePlayer(new Vector3(PlayerPrefs.GetFloat(K + "cp.x"), PlayerPrefs.GetFloat(K + "cp.y"), PlayerPrefs.GetFloat(K + "cp.z")), PlayerPrefs.GetFloat(K + "cp.yaw"));
    }

    // ---------------------------------------------------------------- the player
    public static Transform Player()
    {
        var camera = Camera.main;
        var rig = camera ? camera.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() : null;
        if (rig) return rig.transform;
        var tagged = GameObject.FindGameObjectWithTag("Player");
        if (tagged) { var cc = tagged.GetComponentInParent<CharacterController>(); return cc ? cc.transform : tagged.transform.root; }
        var any = Object.FindAnyObjectByType<CharacterController>();
        return any ? any.transform : (Camera.main ? Camera.main.transform.root : null);
    }
    public static Vector3 PlayerPosition() { var c = Camera.main; return c ? c.transform.position : Player() ? Player().position : Vector3.zero; }
    public static bool IsPlayer(Collider c)
    {
        if (!c) return false;
        if (ShardlightHUD.IsPlayer(c)) return true;
        var p = Player(); return p && c.transform.IsChildOf(p);
    }

    public static void MovePlayer(Vector3 pos, float yaw)
    {
        var p = Player(); if (!p) return;
        var cc = p.GetComponent<CharacterController>(); if (cc) cc.enabled = false;
        p.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (cc) cc.enabled = true;
    }

    // ---------------------------------------------------------------- scripted moments
    static readonly List<Behaviour> locked = new List<Behaviour>();
    /// Pause walking/turning (head look always stays free in VR).
    public static bool MovementLocked => locked.Count != 0;
    public static void LockMovement(bool on)
    {
        if (!on) { foreach (var b in locked) if (b) b.enabled = true; locked.Clear(); return; }
        foreach (var b in Object.FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
        {
            if (!b.enabled) continue;
            var t = b.GetType();
            bool mover = t.Name == "DesktopForestPlayer";
            for (var bt = t; bt != null && !mover; bt = bt.BaseType) if (bt.Name == "LocomotionProvider") mover = true;   // XR move / turn / teleport
            if (mover) { b.enabled = false; locked.Add(b); }
        }
    }

    static float fadeAlpha; static Material fadeMat; static Transform fadeQuad;
    /// Fade the view to black (1) or back (0). Works in the headset and on desktop. Use with yield return.
    public static IEnumerator Fade(float to, float seconds)
    {
        EnsureFade();
        float from = fadeAlpha;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) { SetFade(Mathf.Lerp(from, to, t / seconds)); yield return null; }
        SetFade(to);
    }
    static void SetFade(float a)
    {
        fadeAlpha = a; EnsureFade();
        if (!fadeQuad) return;
        fadeMat.color = new Color(0f, 0f, 0f, a); fadeQuad.gameObject.SetActive(a > .001f);
    }
    static void EnsureFade()
    {
        var cam = Camera.main; if (!cam) return;
        if (fadeQuad && fadeQuad.parent == cam.transform) return;
        if (!fadeMat) { fadeMat = new Material(Shader.Find("UI/Default")); fadeMat.SetFloat("unity_GUIZTestMode", 8f); fadeMat.renderQueue = 5000; }
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(q.GetComponent<Collider>());
        q.name = "Story Fade"; q.GetComponent<MeshRenderer>().sharedMaterial = fadeMat;
        q.transform.SetParent(cam.transform, false);
        q.transform.localPosition = Vector3.forward * Mathf.Max(cam.nearClipPlane + .02f, .05f); q.transform.localScale = Vector3.one * 3f;
        fadeQuad = q.transform; q.SetActive(fadeAlpha > .001f);
    }

    /// Show a story line: subtitle in the visor (also read aloud if narration is on) + an optional recorded voice.
    public static void Say(string line, AudioClip voice = null, float seconds = 5f)
    {
        if (!string.IsNullOrWhiteSpace(line)) ShardlightHUD.ShowHint(line, voice ? Mathf.Max(seconds, voice.length + .5f) : seconds);
        if (voice) Runner.Voice.PlayOneShot(voice);
    }

    /// Hidden helper object that runs coroutines and plays voice lines for the static code.
    public class Runner : MonoBehaviour
    {
        static Runner inst; AudioSource voice;
        static Runner I { get { if (!inst) { var g = new GameObject("Story Runner"); DontDestroyOnLoad(g); inst = g.AddComponent<Runner>(); inst.voice = g.AddComponent<AudioSource>(); inst.voice.ignoreListenerPause = true; } return inst; } }
        public static Coroutine Go(IEnumerator r) => I.StartCoroutine(r);
        public static AudioSource Voice => I.voice;
    }
}
