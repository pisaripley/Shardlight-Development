// Gameplay music you choose, per scene. Runs by itself; nothing to add to scenes.
//
//   Assets/Resources/Music/<Scene Name>.ogg          plays (looping) in that scene, e.g. "Forest.ogg", "Mountain Pass.ogg"
//   Assets/Resources/Music/<Scene Name> Danger.ogg   optional: crossfades in while golems are hunting you, and back out after
//
// When a scene has its own track, the game's generated "Score" is silenced there. Scenes without a track keep it.
// Pause/menus fade the scene music out (the menu music takes over) and back in when you resume.
using UnityEngine;
using UnityEngine.SceneManagement;

public class ShardlightSceneMusic : MonoBehaviour
{
    public static float volume = .32f, dangerVolume = .4f, crossfade = 2.5f;   // music sits under footsteps, golems and voices

    AudioSource calm, danger; float mix, level; float nextMute;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Begin(SceneManager.GetActiveScene());
        SceneManager.sceneLoaded += (s, m) => { if (m == LoadSceneMode.Single) Begin(s); };
    }

    static void Begin(Scene scene)
    {
        if (scene.name == "MainMenu") return;                                      // the menu has its own music
        var calmClip = Resources.Load<AudioClip>("Music/" + scene.name);
        if (!calmClip) return;                                                     // no track for this scene: leave the default score alone
        var go = new GameObject("Scene Music");                                    // lives and dies with the scene
        SceneManager.MoveGameObjectToScene(go, scene);
        var m = go.AddComponent<ShardlightSceneMusic>();
        m.calm = m.Source(calmClip);
        var dangerClip = Resources.Load<AudioClip>("Music/" + scene.name + " Danger");
        if (dangerClip) m.danger = m.Source(dangerClip);
    }

    AudioSource Source(AudioClip clip)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f; s.priority = 8;
        s.Play();
        return s;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (Time.unscaledTime > nextMute) { nextMute = Time.unscaledTime + 1f; MuteGeneratedScore(); }
        bool hunted = WantedSystem.IsActive || WantedSystem.SearchActive;
        mix = Mathf.MoveTowards(mix, danger && hunted ? 1f : 0f, dt / crossfade);
        level = Mathf.MoveTowards(level, ShardlightMenus.IsOpen ? 0f : 1f, dt / .8f);   // menus: fade out, the menu music plays instead
        calm.volume = volume * level * Mathf.Cos(mix * Mathf.PI * .5f);                  // equal-power crossfade
        if (danger) danger.volume = dangerVolume * level * Mathf.Sin(mix * Mathf.PI * .5f);
    }

    static void MuteGeneratedScore()
    {
        foreach (var s in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (s && (s.gameObject.name == "Score" || (s.clip && (s.clip.name.EndsWith("_Explore") || s.clip.name.EndsWith("_Tension"))))) s.volume = 0f;   // old drum-led tracks
    }
}
