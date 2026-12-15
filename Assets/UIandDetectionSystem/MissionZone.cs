// A place where the story takes over for a moment, GTA style: walk in and the screen letterboxes, the player is
// held still, a title and spoken lines play, then the game either carries on, starts the next mission step, or
// moves you to another level (a doorway into the keep, a cave mouth, the beacon stair).
// Set-up: add to an empty object, size the box (it becomes a trigger), fill in the fields. Voice: drag clips onto
// the lines, or drop files at Resources/Voice/<voiceId>_<line number> (e.g. keep_door_0.wav).
using System.Collections;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class MissionZone : MonoBehaviour
{
    [System.Serializable] public class Line { public string speaker; [TextArea(1, 3)] public string text; public AudioClip voice; }

    [Tooltip("Only works while this mission is running (empty = always).")] public string onlyDuringMission = "";
    [Tooltip("Title shown in the letterbox (empty = none).")] public string title = "";
    [TextArea(1, 2)] public string subtitle = "";
    public Line[] lines;
    public string voiceId = "";
    [Tooltip("Completes this objective id (mission steps \"id:...\").")] public string completeObjective = "";
    [Tooltip("Sets this story flag.")] public string setFlag = "";
    [Tooltip("Load this level afterwards (empty = stay).")] public string loadScene = "";
    [Tooltip("Chapter-card title while loading.")] public string loadTitle = "";
    public bool onlyOnce = true;

    bool busy;

    void Reset() { var b = GetComponent<BoxCollider>(); b.isTrigger = true; b.size = new Vector3(3f, 3f, 3f); }
    void Awake() { GetComponent<BoxCollider>().isTrigger = true; if (onlyOnce && Story.Has("zone:" + Key)) enabled = false; }
    string Key => gameObject.scene.name + "/" + name;

    void OnTriggerEnter(Collider other)
    {
        if (!enabled || busy || !Story.IsPlayer(other)) return;
        if (!string.IsNullOrEmpty(onlyDuringMission) && (ShardMissions.Active == null || ShardMissions.Active.id != onlyDuringMission)) return;
        StartCoroutine(Play());
    }

    IEnumerator Play()
    {
        busy = true; Story.LockMovement(true);
        if (!string.IsNullOrEmpty(title)) StartCoroutine(ShardMissions.Card(title, subtitle, 3f));
        if (lines != null)
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i]; var clip = l.voice ? l.voice : ShardVoice.Find(voiceId + "_" + i);
                float len = ShardVoice.Speak(clip, null);
                Story.Say((string.IsNullOrEmpty(l.speaker) ? "" : l.speaker + ": ") + l.text, null, Mathf.Max(len, 2.5f + l.text.Length * .04f));
                yield return new WaitForSeconds(Mathf.Max(len, 2.5f + l.text.Length * .04f) + .3f);
            }
        if (!string.IsNullOrEmpty(completeObjective)) { ShardMissions.ObjectiveDone(completeObjective); ShardlightHUD.CompleteObjective(completeObjective); }
        if (!string.IsNullOrEmpty(setFlag)) Story.Set(setFlag);
        if (onlyOnce) { Story.Set("zone:" + Key); enabled = false; }
        if (!string.IsNullOrEmpty(loadScene)) { Story.Load(loadScene, string.IsNullOrEmpty(loadTitle) ? null : loadTitle); yield break; }
        Story.LockMovement(false); busy = false;
    }

    void OnDrawGizmos() { Gizmos.color = new Color(1f, .75f, .2f, .35f); Gizmos.matrix = transform.localToWorldMatrix; var b = GetComponent<BoxCollider>(); if (b) Gizmos.DrawCube(b.center, b.size); }
}
