// Smooth sound between places: everything fades out before a scene changes (doors, chapters, load/new game, back
// to the menu) and fades back in when the new scene opens, including the very first scene after the game starts.
// Pausing doesn't change scenes, so the pause menu is never faded.
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ShardAudioFade : MonoBehaviour
{
    public static float fadeIn = 1.6f, fadeOut = .8f;
    static ShardAudioFade me; static Coroutine running;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        if (me) return;
        me = new GameObject("Audio Fade").AddComponent<ShardAudioFade>(); DontDestroyOnLoad(me.gameObject);
        AudioListener.volume = 0f;                                    // the first scene fades in too
        SceneManager.sceneLoaded += (s, m) => { if (m == LoadSceneMode.Single) To(1f, fadeIn); };
    }

    /// Fade everything out; yield on it before loading a scene.
    public static IEnumerator Out() { To(0f, fadeOut); yield return new WaitForSecondsRealtime(fadeOut); }

    static void To(float target, float seconds)
    {
        if (!me) return;
        if (running != null) me.StopCoroutine(running);
        running = me.StartCoroutine(me.Ramp(target, seconds));
    }

    IEnumerator Ramp(float target, float seconds)
    {
        float from = AudioListener.volume;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / seconds);
            AudioListener.volume = Mathf.Lerp(from, target, k);
            yield return null;
        }
        AudioListener.volume = target; running = null;
    }
}
