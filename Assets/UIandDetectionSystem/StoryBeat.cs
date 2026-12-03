using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;

/// One story moment. Put it on an empty object in the scene and fill in only what you need:
///  - a narrator line (subtitle + optional recorded voice)
///  - objectives to finish / start
///  - a Timeline scene to play (movement pauses, the head stays free in VR, optional fade)
///  - save a checkpoint, end the chapter, or start another beat afterwards
/// Starts when the player walks within Radius, when the scene starts, or when another script / beat calls Play().
public class StoryBeat : MonoBehaviour
{
    public enum Start { PlayerEnters, SceneStart, Called }
    public Start startWhen = Start.PlayerEnters;
    [Tooltip("PlayerEnters: how close the player must get (metres). Ignored if this object has a trigger collider.")]
    public float radius = 2.5f;
    [Tooltip("Only ever happens once, even after reloading the save.")] public bool onlyOnce = true;
    [Tooltip("Only plays if this story flag was set earlier (leave empty for always).")] public string requiresFlag = "";
    public float delay = 0f;

    [Header("Narrator")]
    [TextArea(2, 4)] public string line = "";
    public AudioClip voice;
    public float lineSeconds = 5f;

    [Header("Objectives")]
    public string completeObjective = "";
    public string newObjectiveId = "";
    [TextArea(1, 3)] public string newObjectiveText = "";

    [Header("Scripted scene (Timeline)")]
    public PlayableDirector timeline;
    public bool pauseMovement = true, fadeOutBefore = false, fadeInAfter = false;

    [Header("Afterwards")]
    public bool saveCheckpointHere = false;
    [Tooltip("Load the next chapter when this beat finishes.")] public bool endChapter = false;
    public string setFlag = "";
    public StoryBeat next;
    public UnityEvent onPlay, onFinished;

    bool played;
    string Key => "beat." + gameObject.scene.name + "." + name;

    void OnEnable() { if (startWhen == Start.SceneStart) StartCoroutine(StartSoon()); }
    IEnumerator StartSoon() { yield return null; yield return null; Play(); }   // let the HUD build first

    void Update()
    {
        if (startWhen != Start.PlayerEnters || played || HasTrigger()) return;
        if (Vector3.Distance(Flat(Story.PlayerPosition()), Flat(transform.position)) < radius) Play();
    }
    void OnTriggerEnter(Collider c) { if (startWhen == Start.PlayerEnters && Story.IsPlayer(c)) Play(); }
    bool HasTrigger() { var c = GetComponent<Collider>(); return c && c.isTrigger; }
    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// Start this beat (UnityEvents can call it too).
    public void Play()
    {
        if (played) return;
        if (onlyOnce && Story.Has(Key)) { played = true; return; }
        if (!string.IsNullOrEmpty(requiresFlag) && !Story.Has(requiresFlag)) return;
        played = true;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        onPlay.Invoke();
        if (timeline && pauseMovement) Story.LockMovement(true);
        if (timeline && fadeOutBefore) yield return Story.Fade(1f, .5f);
        if (timeline) { timeline.Play(); if (fadeOutBefore) yield return Story.Fade(0f, .6f); }

        Story.Say(line, voice, lineSeconds);
        if (!string.IsNullOrEmpty(completeObjective)) ShardlightHUD.CompleteObjective(completeObjective);
        if (!string.IsNullOrEmpty(newObjectiveId)) ShardlightHUD.AddObjective(newObjectiveId, newObjectiveText);

        if (timeline)
        {
            while (timeline && timeline.state == PlayState.Playing && timeline.time < timeline.duration - .02f) yield return null;
            if (fadeInAfter) { yield return Story.Fade(1f, .4f); yield return Story.Fade(0f, .6f); }
            if (pauseMovement) Story.LockMovement(false);
        }
        else if (voice) yield return new WaitForSeconds(voice.length);

        if (onlyOnce) Story.Set(Key);
        Story.Set(setFlag);
        if (saveCheckpointHere) Story.SaveCheckpoint(transform);
        onFinished.Invoke();
        if (next) next.Play();
        if (endChapter) { yield return Story.Fade(1f, .8f); Story.NextChapter(); }
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        Gizmos.color = endChapter ? new Color(1f, .4f, .3f, .8f) : new Color(1f, .82f, .42f, .8f);
        if (startWhen == Start.PlayerEnters && !HasTrigger()) Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawIcon(transform.position + Vector3.up * .5f, "d_UnityEditor.Timeline.TimelineWindow", true);
    }
#endif
}
