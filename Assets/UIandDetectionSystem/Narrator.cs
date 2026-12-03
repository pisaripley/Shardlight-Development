using System;
using System.Collections.Generic;
using UnityEngine;

/// Screen narration (text to speech): reads menus, hints, objectives, dialogue and alerts aloud when it's turned on
/// in Settings > Accessibility. Uses the system's own voice on Windows (editor + PC), macOS and Android/Quest.
public static class Narrator
{
    public static bool On => PlayerPrefs.GetInt("narrate", 0) == 1;
    static float Rate => PlayerPrefs.GetFloat("narrateRate", 1f);
    static string last; static float lastTime;
    public static void Say(string text)
    {
        if (!On || string.IsNullOrWhiteSpace(text)) return;
        text = System.Text.RegularExpressions.Regex.Replace(text, @"<[^>]+>|[\{\}\[\]]", "").Replace("\n", ". ").Trim();
        if (text == last && Time.unscaledTime - lastTime < 1.5f) return;   // don't repeat the same line
        last = text; lastTime = Time.unscaledTime;
#if UNITY_ANDROID && !UNITY_EDITOR
        Android(text);
#elif UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        Run("powershell", "-NoProfile -WindowStyle Hidden -Command \"Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; $s.Rate = " + Mathf.RoundToInt((Rate - 1f) * 6f) + "; $s.Speak('" + text.Replace("'", "''").Replace("\"", "") + "')\"");
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        Run("say", "-r " + Mathf.RoundToInt(185f * Rate) + " \"" + text.Replace("\"", "") + "\"");
#endif
    }
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
    static System.Diagnostics.Process speaking;
    static void Run(string exe, string args)
    {
        try
        {
            if (speaking != null && !speaking.HasExited) speaking.Kill();   // the newest line interrupts the old one
            speaking = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Exception e) { Debug.LogWarning("[Narrator] " + e.Message); }
    }
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject tts; static volatile bool ready;
    class Init : AndroidJavaProxy { public Init() : base("android.speech.tts.TextToSpeech$OnInitListener") { } void onInit(int status) { ready = status == 0; } }
    static void Android(string text)
    {
        if (tts == null)
        {
            var activity = new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
            tts = new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, new Init());
        }
        if (!ready) return;   // the voice takes a moment to start the first time
        tts.Call<int>("setSpeechRate", Rate);
        tts.Call<int>("speak", text, 0, new AndroidJavaObject("java.util.HashMap"));   // 0 = interrupt what's being said
    }
#endif
}