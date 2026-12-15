// One place for every sound. Call ShardAudio.Play("Golem_Grind", position) and it finds the clip by name:
//   Assets/Resources/Audio/<name>        or random variations <name>_1, <name>_2, ... (add as many as you like)
// Each sound belongs to a bus (Sfx, Ambience, Voice, Footsteps, Music) with its own volume (saved), so the
// mix is easy to balance. Optional: put an AudioMixer at Resources/Audio/ShardMixer with groups named like the
// buses and every sound is routed through it automatically. No clip? Systems fall back to sounds made in code.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public static class ShardAudio
{
    public enum Bus { Sfx, Ambience, Voice, Footsteps, Music }

    static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();
    static AudioMixer mixer; static bool mixerLooked;

    /// All variations of a sound ("Bird" finds Bird, Bird_1, Bird_2 ...). Empty if none exist.
    public static AudioClip[] Clips(string name)
    {
        if (cache.TryGetValue(name, out var list)) return list;
        var found = new List<AudioClip>();
        var one = Resources.Load<AudioClip>("Audio/" + name); if (one) found.Add(one);
        for (int i = 1; i < 32; i++) { var c = Resources.Load<AudioClip>("Audio/" + name + "_" + i); if (!c) break; found.Add(c); }
        // a whole folder also works: Resources/Audio/<name>/ any files
        if (found.Count == 0) found.AddRange(Resources.LoadAll<AudioClip>("Audio/" + name));
        return cache[name] = found.ToArray();
    }
    public static AudioClip Pick(string name) { var c = Clips(name); return c.Length > 0 ? c[Random.Range(0, c.Length)] : null; }

    public static float Volume(Bus b) => PlayerPrefs.GetFloat("vol." + b, 1f);
    public static void SetVolume(Bus b, float v) { PlayerPrefs.SetFloat("vol." + b, Mathf.Clamp01(v)); PlayerPrefs.Save(); }

    public static AudioMixerGroup Group(Bus b)
    {
        if (!mixerLooked) { mixerLooked = true; mixer = Resources.Load<AudioMixer>("Audio/ShardMixer"); }
        if (!mixer) return null;
        var g = mixer.FindMatchingGroups(b.ToString()); return g.Length > 0 ? g[0] : null;
    }

    /// Play a named sound at a point (3D) or, with no position, in your head (2D). Returns false if no clip exists.
    public static bool Play(string name, Vector3? at = null, Bus bus = Bus.Sfx, float volume = 1f, float pitchJitter = .06f)
    {
        var clip = Pick(name); if (!clip) return false;
        PlayClip(clip, at, bus, volume, 1f + Random.Range(-pitchJitter, pitchJitter));
        return true;
    }

    public static AudioSource PlayClip(AudioClip clip, Vector3? at, Bus bus, float volume = 1f, float pitch = 1f, float maxDistance = 30f)
    {
        if (!clip) return null;
        var go = new GameObject("Sound " + clip.name);
        if (at.HasValue) go.transform.position = at.Value;
        var s = Configure(go.AddComponent<AudioSource>(), bus, at.HasValue, maxDistance);
        s.clip = clip; s.volume = volume * Volume(bus); s.pitch = pitch; s.Play();
        Object.Destroy(go, clip.length / Mathf.Max(.1f, pitch) + .1f);
        return s;
    }

    /// Set up an AudioSource for a bus: 3D falloff, mixer group.
    public static AudioSource Configure(AudioSource s, Bus bus, bool spatial = true, float maxDistance = 30f)
    {
        s.playOnAwake = false; s.spatialBlend = spatial ? 1f : 0f; s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = 1f; s.maxDistance = maxDistance; s.dopplerLevel = 0f; s.outputAudioMixerGroup = Group(bus);
        return s;
    }

    // ------------------------------------------------------------------------------- sounds made in code
    /// Build a clip from a function of time (seconds) -> sample. Cached by name.
    public static AudioClip Synth(string name, float seconds, System.Func<float, float> f, int rate = 22050)
    {
        if (cache.TryGetValue("~" + name, out var c) && c.Length > 0) return c[0];
        int n = Mathf.Max(1, (int)(seconds * rate)); var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)rate), -1f, 1f);
        var clip = AudioClip.Create(name, n, 1, rate, false); clip.SetData(d, 0);
        cache["~" + name] = new[] { clip };
        return clip;
    }
}
