#if UNITY_EDITOR
// Tools > Shard > Audio > Compose Calm Themes
// Writes two original pieces in D minor, slow and quiet: warm strings under a sparse piano.
//   Resources/Credits/CreditsCalm.wav   (~2.5 min) + CreditsCalmBeats.txt, so the credit cards land on its notes
//   Resources/Music/MenuCalm_Loop.wav   (48 s, loops seamlessly) for the main menu and pause screen
// The credits and menu music prefer these files; delete them (or drop in your own recordings with the same
// names) to change the music. Re-running gives the same result.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class ShardComposer
{
    const int Rate = 32000;
    // D minor, four seconds a chord (60 bpm): i - VI - III - VII - iv - VI - i/5 - V
    static int[][] Chords;
    static bool Epic;                                              // level music: low drone + horn-like strings (Nordic, solemn)
    static float ChordLen = 4f;
    static readonly int[][] ChordsA =
    {
        new[] { 50, 57, 62, 65 }, new[] { 46, 53, 58, 62 }, new[] { 41, 53, 57, 60 }, new[] { 48, 55, 60, 64 },
        new[] { 43, 55, 58, 62 }, new[] { 46, 53, 58, 65 }, new[] { 45, 57, 62, 65 }, new[] { 45, 52, 57, 61 },
    };
    // i - iv - VI - V, heavier and more searching
    static readonly int[][] ChordsB =
    {
        new[] { 38, 50, 57, 62, 65 }, new[] { 43, 50, 55, 58 }, new[] { 46, 53, 58, 62 }, new[] { 45, 52, 57, 61 },
        new[] { 38, 50, 57, 62, 65 }, new[] { 41, 53, 57, 60 }, new[] { 43, 55, 58, 62 }, new[] { 45, 52, 57, 61, 64 },
    };
    static void Use(int[][] set, int transpose, float chordLen)
    {
        Chords = new int[set.Length][];
        for (int i = 0; i < set.Length; i++) { Chords[i] = new int[set[i].Length]; for (int j = 0; j < set[i].Length; j++) Chords[i][j] = set[i][j] + transpose; }
        ChordLen = chordLen;
    }

    // Each level's music: slow, minor, no drums. (scene, chords, transpose, seconds per chord, piano density, swell)
    static readonly (string scene, bool b, int tr, float len, float piano, bool swell)[] Scenes =
    {
        ("Prologue Castle", false, 0, 7f, .18f, false), ("Castle Interior", true, -2, 8f, .12f, false),
        ("Mountain Pass", true, -5, 7f, .1f, true),     ("Forest", false, 2, 7f, .22f, false),
        ("Ancient Ruins", true, -1, 8f, .15f, false),   ("Ruins Castle Interior", true, -3, 8f, .1f, false),
        ("Climax Ancient Ruins", false, 0, 6f, .25f, true), ("Castle Keep", false, 0, 7f, .18f, false), ("Ruins Interior", true, -1, 8f, .15f, false),
    };

    [MenuItem("Tools/Shard/Audio/Compose Level Music")]
    public static void SceneThemes()
    {
        int seed = 31; Epic = true;
        foreach (var t in Scenes)
        {
            Use(t.b ? ChordsB : ChordsA, t.tr, t.len);
            float loop = t.len * 8f, tail = 4f;                    // one pass through the chords
            var piano = new List<Note>(); Melody(piano, t.len, loop - 1f, seed++, t.piano);
            var buf = Render(loop + tail, piano, x => t.swell ? .5f + .2f * Mathf.Sin(Mathf.PI * x / loop) : .5f, x => t.swell && x > loop * .4f);
            int n = (int)(loop * Rate), m = (int)(tail * Rate); var o = new float[n];
            for (int i = 0; i < n; i++) o[i] = buf[i];
            for (int i = 0; i < m; i++) { float k = i / (float)m; o[i] = buf[n + i] * (1f - k) + buf[i] * k; }
            Write("Assets/Resources/Music/" + t.scene + ".wav", o);
        }
        Use(ChordsA, 0, 4f); Epic = false;
        AssetDatabase.Refresh();
    }

    [MenuItem("Tools/Shard/Audio/Compose Calm Themes")]
    public static void ComposeAll() { Use(ChordsA, 0, 4f); Debug.Log(Credits()); Debug.Log(Menu()); AssetDatabase.Refresh(); }

    static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

    class Note { public float at, len, vol; public int midi; }

    public static string Credits()
    {
        if (Chords == null) Use(ChordsA, 0, 4f);
        const float length = 150f, hook = 108f, hookEnd = 132f;
        var piano = new List<Note>();
        // opening: a slow falling line, then an answer (the credits drop one name per note)
        int[] run1 = { 86, 84, 81, 79, 77, 76, 74, 69 }, run2 = { 81, 79, 77, 74, 72, 69 };
        for (int i = 0; i < run1.Length; i++) piano.Add(new Note { at = 1f + i * .5f, len = 2.5f, vol = .5f, midi = run1[i] });
        for (int i = 0; i < run2.Length; i++) piano.Add(new Note { at = 12f + i * .5f, len = 2.5f, vol = .45f, midi = run2[i] });
        Melody(piano, 16f, length - 12f, 17);
        var buf = Render(length, piano, t => t < 104f ? .55f : t < hookEnd ? Mathf.Lerp(.55f, 1f, Mathf.Clamp01((t - 104f) / 8f)) : Mathf.Lerp(1f, .5f, Mathf.Clamp01((t - hookEnd) / 6f)), t => t >= hook - 4f && t < hookEnd + 4f);
        Fade(buf, 0f, 1.5f, length - 12f, length);
        Write("Assets/Resources/Credits/CreditsCalm.wav", buf);

        var sb = new StringBuilder("# Beat map for CreditsCalm.wav (written by Tools > Shard > Audio > Compose Calm Themes).\n");
        sb.Append("length ").Append(length.ToString("0.00", Inv)).Append("\nbpm 60\nrun1");
        for (int i = 0; i < run1.Length; i++) sb.Append(' ').Append((1f + i * .5f).ToString("0.00", Inv));
        sb.Append("\nrun2"); for (int i = 0; i < run2.Length; i++) sb.Append(' ').Append((12f + i * .5f).ToString("0.00", Inv));
        sb.Append("\nbeats"); for (float b = 16f; b < length; b += 1f) sb.Append(' ').Append(b.ToString("0.00", Inv));
        sb.Append("\nhook ").Append(hook.ToString("0.00", Inv)).Append("\nhookEnd ").Append(hookEnd.ToString("0.00", Inv)).Append('\n');
        File.WriteAllText("Assets/Resources/Credits/CreditsCalmBeats.txt", sb.ToString());
        return "Composed credits theme (" + length + " s)";
    }

    public static string Menu()
    {
        if (Chords == null) Use(ChordsA, 0, 4f);
        const float loop = 48f, tail = 4f;
        var piano = new List<Note>(); Melody(piano, 4f, loop - 2f, 5, .6f);
        var buf = Render(loop + tail, piano, t => .5f, t => false);
        // seamless loop: fold the tail back over the start
        int n = (int)(loop * Rate), m = (int)(tail * Rate);
        var outBuf = new float[n];
        for (int i = 0; i < n; i++) outBuf[i] = buf[i];
        for (int i = 0; i < m; i++) { float k = i / (float)m; outBuf[i] = buf[n + i] * (1f - k) + buf[i] * k; }
        if (!AssetDatabase.IsValidFolder("Assets/Resources/Music")) AssetDatabase.CreateFolder("Assets/Resources", "Music");
        Write("Assets/Resources/Music/MenuCalm_Loop.wav", outBuf);
        return "Composed menu loop (" + loop + " s)";
    }

    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    // a sparse melody: mostly chord tones, moving by small steps, with breathing rests
    static void Melody(List<Note> notes, float from, float to, int seed, float density = .7f)
    {
        var r = new System.Random(seed); int prev = 74;
        for (float t = from; t < to; t += 1f)
        {
            int beat = Mathf.RoundToInt(t) % Mathf.Max(1, Mathf.RoundToInt(ChordLen));
            if (beat == 3 || r.NextDouble() > density) continue;
            var ch = Chords[(int)(t / ChordLen) % Chords.Length];
            int best = prev, bestD = 99;
            foreach (var c in ch) for (int o = 12; o <= 24; o += 12) { int cand = c + o; if (cand < 67 || cand > 84) continue; int d = Mathf.Abs(cand - prev) + r.Next(0, 4); if (d < bestD && cand != prev) { bestD = d; best = cand; } }
            prev = best;
            notes.Add(new Note { at = t + (float)r.NextDouble() * .04f, len = beat == 0 ? 3f : 1.8f, vol = beat == 0 ? .42f : .3f, midi = best });
        }
    }

    // strings (soft, slowly breathing chords) + piano + a gentle room
    static float[] Render(float seconds, List<Note> piano, System.Func<float, float> padLevel, System.Func<float, bool> high)
    {
        int n = (int)(seconds * Rate); var o = new float[n];
        float chordLen = ChordLen, overlap = 1.6f;
        int chords = Mathf.CeilToInt(seconds / chordLen) + 1;
        for (int c = 0; c < chords; c++)
        {
            var ch = Chords[c % Chords.Length]; float start = c * chordLen - overlap * .5f, end = start + chordLen + overlap;
            int s0 = Mathf.Max(0, (int)(start * Rate)), s1 = Mathf.Min(n, (int)(end * Rate));
            for (int v = 0; v < ch.Length + 1; v++)
            {
                int midi = v < ch.Length ? ch[v] : ch[ch.Length - 1] + 12;          // extra voice an octave up, only in the swell
                bool extra = v == ch.Length;
                float f = Hz(midi), gain = (v == 0 ? .16f : .1f) * (extra ? .7f : 1f);
                for (int detune = -1; detune <= 1; detune += 2)
                {
                    float fd = f * (1f + detune * .0018f), ph = (float)(c * 1.7 + v);
                    for (int i = s0; i < s1; i++)
                    {
                        float t = i / (float)Rate;
                        if (extra && !high(t)) continue;
                        float k = (t - start) / (end - start);
                        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k));                  // raised arch: chords melt into each other
                        float x = ph + 2f * Mathf.PI * fd * t;
                        float tone = Mathf.Sin(x) + .3f * Mathf.Sin(2f * x) + .12f * Mathf.Sin(3f * x);
                        if (Epic) tone += .2f * Mathf.Sin(4f * x) + .12f * Mathf.Sin(5f * x) + .06f * Mathf.Sin(6f * x);   // brassy, like low horns
                        float breath = 1f + .08f * Mathf.Sin(2f * Mathf.PI * .13f * t + v);
                        o[i] += tone * env * env * gain * .5f * breath * padLevel(t);
                    }
                }
            }
        }
        if (Epic)   // a low drone on the key's root and fifth, slowly swelling, under everything
        {
            float r = Hz(Chords[0][0] - 12), fifth = r * 1.5f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, sw = .6f + .4f * Mathf.Sin(2f * Mathf.PI * t / 23f), fade = Mathf.Clamp01(t / 3f);
                o[i] += (Mathf.Sin(2f * Mathf.PI * r * t) + .35f * Mathf.Sin(4f * Mathf.PI * r * t) + .5f * Mathf.Sin(2f * Mathf.PI * fifth * t)) * .07f * sw * fade;
            }
        }
        foreach (var nt in piano)
        {
            float f = Hz(nt.midi); int s0 = (int)(nt.at * Rate), s1 = Mathf.Min(n, s0 + (int)((nt.len + 1.5f) * Rate));
            for (int i = s0; i < s1; i++)
            {
                float t = (i - s0) / (float)Rate, x = 2f * Mathf.PI * f * t;
                float env = Mathf.Min(1f, t / .006f) * Mathf.Exp(-t * (2.2f + f / 900f)) * (t > nt.len ? Mathf.Exp(-(t - nt.len) * 6f) : 1f);
                float tone = Mathf.Sin(x) + .45f * Mathf.Sin(2.001f * x) * Mathf.Exp(-t * 3f) + .2f * Mathf.Sin(3.003f * x) * Mathf.Exp(-t * 5f) + .08f * Mathf.Sin(4.01f * x) * Mathf.Exp(-t * 8f);
                o[i] += tone * env * nt.vol * .32f;
            }
        }
        return Room(o);
    }

    // a soft hall: a few feedback echoes, blended low
    static float[] Room(float[] x)
    {
        int[] d = { (int)(.0297f * Rate), (int)(.0371f * Rate), (int)(.0411f * Rate), (int)(.0437f * Rate) };
        var y = new float[x.Length]; var bufs = new float[4][]; var idx = new int[4]; float lp = 0f;
        for (int k = 0; k < 4; k++) bufs[k] = new float[d[k]];
        float peak = 0f;
        for (int i = 0; i < x.Length; i++)
        {
            float wet = 0f;
            for (int k = 0; k < 4; k++) { float o = bufs[k][idx[k]]; bufs[k][idx[k]] = x[i] + o * .78f; idx[k] = (idx[k] + 1) % d[k]; wet += o; }
            lp += (wet * .25f - lp) * .35f;                                            // darker tail
            y[i] = x[i] * .8f + lp * .45f; peak = Mathf.Max(peak, Mathf.Abs(y[i]));
        }
        float g = peak > 0f ? .85f / peak : 1f; for (int i = 0; i < y.Length; i++) y[i] *= g;
        return y;
    }

    static void Fade(float[] b, float inFrom, float inTo, float outFrom, float outTo)
    {
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float g = Mathf.Clamp01((t - inFrom) / (inTo - inFrom)) * (1f - Mathf.Clamp01((t - outFrom) / (outTo - outFrom)));
            b[i] *= g * g;
        }
    }

    static void Write(string path, float[] s)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + s.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(s.Length * 2);
            foreach (var v in s) w.Write((short)(Mathf.Clamp(v, -1f, 1f) * 32000f));
        }
    }
}
#endif
