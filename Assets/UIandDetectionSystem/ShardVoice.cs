// Recorded voice lines. Record a line, drop the file in, done - no wiring needed:
//   NPC dialogue:      Assets/Resources/Voice/<NPC name>/<line number>   e.g. Voice/Tomas/0.wav, Voice/Tomas/1.wav
//   Mission / scenes:  Assets/Resources/Voice/<voice id>                  e.g. Voice/prologue_intro.wav
// (Line numbers start at 0, in the order shown in the NPCDialogue inspector.) A clip dragged straight onto a
// dialogue line's "Voice" field wins over the folder. With no recording, the line is just shown (and narrated
// if Narration is on). While a line plays, the speaker's ShardNPC does its talking animation.
using UnityEngine;

public static class ShardVoice
{
    static AudioSource current;

    public static AudioClip Find(string id) => string.IsNullOrEmpty(id) ? null : Resources.Load<AudioClip>("Voice/" + id);
    public static AudioClip Find(string speaker, int line) => Find(speaker + "/" + line);

    /// Play a line from a speaker (an NPC, or null for the narrator). Stops the previous line. Returns its length.
    public static float Speak(AudioClip clip, Transform speaker)
    {
        Stop();
        if (!clip) return 0f;
        current = ShardAudio.PlayClip(clip, speaker ? speaker.position + Vector3.up * 1.6f : (Vector3?)null, ShardAudio.Bus.Voice, 1f, 1f, 18f);
        if (current && speaker) current.transform.SetParent(speaker, true);
        var npc = speaker ? speaker.GetComponentInParent<ShardNPC>() : null;
        if (npc) npc.TalkFor(clip.length);
        return clip.length;
    }

    public static void Stop() { if (current) Object.Destroy(current.gameObject); current = null; }
    public static bool Speaking => current && current.isPlaying;

    /// Used by the dialogue screen for each NPCDialogue line.
    public static void SpeakLine(NPCDialogue npc, int index)
    {
        var l = npc.lines[index];
        var clip = l.voice ? l.voice : Find(l.voiceId) ?? Find(npc.npcName, index);
        float len = Speak(clip, npc.transform);
        if (len <= 0f) { var n = npc.GetComponentInParent<ShardNPC>(); if (n) n.TalkFor(Mathf.Clamp(l.text.Length * .055f, 1.2f, 6f)); }   // no recording: still animate while the text types out
    }
}
