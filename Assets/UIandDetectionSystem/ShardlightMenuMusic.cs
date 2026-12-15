// Menu music for the main menu, the pause menu and the loading screen.
//
// Files (drop-in, no setup):   Assets/Resources/Music/MenuMusic_Intro   - plays once when the main menu opens
//                              Assets/Resources/Music/MenuMusic_Loop    - then repeats seamlessly
// Or drag your own clips onto the "Menu Music" object's fields (it is created by ShardlightMenus automatically).
//
// Main menu + loading screen: full music (keeps playing straight through into the loading art).
// Pause menu: the same loop, quieter and muffled, picking up where it left off.
// Back in game: fades out. While it plays, the game's own "Score" music is faded down, then restored.
using UnityEngine;

public class ShardlightMenuMusic : MonoBehaviour
{
    public enum Mode { Off, Main, Pause }

    [Tooltip("Plays once at the start of the main menu (optional).")] public AudioClip intro;
    [Tooltip("Repeats forever. Leave both empty to use Resources/Music/MenuMusic_Intro and MenuMusic_Loop.")] public AudioClip loop;
    [Range(0f, 1f)] public float mainVolume = .45f, pauseVolume = .28f;
    [Tooltip("Pause menu muffling (Hz). Lower = more muffled; 22000 = off.")] public float pauseMuffle = 1600f;
    [Tooltip("Seconds to fade in and out.")] public float fade = .8f;

    static ShardlightMenuMusic inst;
    AudioSource a, b;                  // a: intro (then idle), b: loop
    AudioLowPassFilter muffleA, muffleB;
    Mode mode = Mode.Off; float level, target, cutoff = 22000f, duckCheck; bool started, introPlaying;
    double loopStart;
    readonly System.Collections.Generic.List<(AudioSource src, float vol)> ducked = new System.Collections.Generic.List<(AudioSource, float)>();

    /// Called by ShardlightMenus whenever a screen opens or closes.
    public static void Set(Mode m)
    {
        if (!inst)
        {
            if (m == Mode.Off) return;
            var go = new GameObject("Menu Music"); DontDestroyOnLoad(go);   // keeps playing through the loading screen
            inst = go.AddComponent<ShardlightMenuMusic>();
        }
        inst.Switch(m);
    }

    void Awake()
    {
        if (!intro && !loop) loop = Resources.Load<AudioClip>("Music/MenuCalm_Loop");   // the calm theme first (no intro needed)
        if (!intro && !loop) { intro = Resources.Load<AudioClip>("Music/MenuMusic_Intro"); loop = Resources.Load<AudioClip>("Music/MenuMusic_Loop"); }
        if (!loop) Debug.Log("Menu music: no clip found. Put MenuMusic_Loop (and optionally MenuMusic_Intro) in Assets/Resources/Music.");
        a = Source(out muffleA); b = Source(out muffleB);
    }
    AudioSource Source(out AudioLowPassFilter f)
    {
        var s = new GameObject("Track").AddComponent<AudioSource>(); s.transform.SetParent(transform, false);
        s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f; s.ignoreListenerPause = true; s.priority = 0;
        f = s.gameObject.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = 22000f;
        return s;
    }

    void Switch(Mode m)
    {
        if (!loop) return;
        mode = m;
        target = m == Mode.Main ? mainVolume : m == Mode.Pause ? pauseVolume : 0f;
        if (m == Mode.Off) return;                     // fade out in Update, then pause (keeps its place)
        if (!started) { if (!StudioIntro.Playing) Begin(); }   // waits for the studio intro to finish
        else Resume();
        Duck(true);
    }

    void Begin()
    {
        {
            started = true;
            double now = AudioSettings.dspTime + .1;
            b.clip = loop; b.loop = true;
            if (intro && mode == Mode.Main)               // main menu: the build-up once, then the loop, sample-exact
            {
                a.clip = intro; a.loop = false; a.PlayScheduled(now);
                loopStart = now + (double)intro.samples / intro.frequency;
                b.PlayScheduled(loopStart); introPlaying = true;
            }
            else b.PlayScheduled(now);                 // first heard in the pause menu: straight into the loop
        }
    }

    void Resume()
    {
        if (introPlaying && !a.isPlaying && a.time > 0f && a.time < a.clip.length - .05f)   // was paused during the intro: carry on from there
        {
            a.UnPause();
            loopStart = AudioSettings.dspTime + (a.clip.length - a.time);
            b.Stop(); b.PlayScheduled(loopStart);
            return;
        }
        if (introPlaying && a.clip && a.time >= a.clip.length - .05f) introPlaying = false;
        if (!b.isPlaying) { if (b.time > 0f) b.UnPause(); else if (!introPlaying) b.Play(); }
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;                                      // menus run at timeScale 0
        if (!started && mode != Mode.Off && !StudioIntro.Playing) { Begin(); Duck(true); }
        if (!started) return;
        if (mode != Mode.Off && (duckCheck -= dt) <= 0f) { duckCheck = 1f; Duck(true); }   // catch music that starts a little later
        level = Mathf.MoveTowards(level, target, dt / Mathf.Max(.05f, fade) * Mathf.Max(mainVolume, .01f));
        cutoff = Mathf.Lerp(cutoff, mode == Mode.Pause ? pauseMuffle : 22000f, 1f - Mathf.Exp(-dt * 4f));
        a.volume = b.volume = level;
        muffleA.cutoffFrequency = muffleB.cutoffFrequency = cutoff;
        if (introPlaying && AudioSettings.dspTime > loopStart + .5) introPlaying = false;
        if (mode == Mode.Off && level <= 0f && (a.isPlaying || b.isPlaying))
        {
            if (a.isPlaying) a.Pause();
            if (b.isPlaying) b.Pause();
            Duck(false);
        }
    }

    // Fade the game's own score down while the menu music plays, and put it back after.
    void Duck(bool down)
    {
        if (down)
        {
            foreach (var s in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                if (s && s.gameObject.name == "Score" && s.isPlaying && !ducked.Exists(d => d.src == s)) { ducked.Add((s, s.volume)); s.volume = 0f; }
        }
        else
        {
            foreach (var d in ducked) if (d.src) d.src.volume = d.vol;
            ducked.Clear();
        }
    }
    void OnDestroy() { Duck(false); if (inst == this) inst = null; }
}
