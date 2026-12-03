#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// Tools > Shardlight > Optimize
///  Size Report               – lists everything that actually goes into the game (build scenes + Resources folders),
///                              biggest first, and flags what's wasting space or memory on Quest. Writes Shardlight_SizeReport.csv.
///  Apply Quest Import Settings – Android-only overrides (desktop keeps full quality):
///                              textures ASTC + size caps, audio by length (stream music, compress SFX), model compression.
///  Turn Off Read/Write on Models – halves mesh memory. Separate because a script that edits meshes at runtime would need it.
///  Project Settings Checklist – what to set once in Player / Quality / URP settings for Quest.
/// Only assets the game uses are touched; demo/sample assets that nothing references are left alone (they aren't built anyway).
public static class QuestOptimizer
{
    // ---- limits (change here if you want sharper or smaller)
    const int MaxTexture = 2048, MaxNormalOrUI = 1024;
    const float StreamAudioOver = 10f, SfxUnder = 1.5f, MonoUnder = 5f;
    const TextureImporterFormat Astc = TextureImporterFormat.ASTC_6x6;

    // ---------------------------------------------------------------- what goes into the game
    static List<string> UsedAssets(out List<string> scenes)
    {
        scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
        var roots = new List<string>(scenes);
        foreach (var dir in Directory.GetDirectories("Assets", "Resources", SearchOption.AllDirectories))
        {
            var d = dir.Replace('\\', '/');
            if (d.Contains("/Editor/")) continue;
            roots.AddRange(AssetDatabase.FindAssets("", new[] { d }).Select(AssetDatabase.GUIDToAssetPath).Where(p => !AssetDatabase.IsValidFolder(p)));
        }
        return AssetDatabase.GetDependencies(roots.ToArray(), true)
            .Where(p => p.StartsWith("Assets/") && !p.EndsWith(".cs") && !p.EndsWith(".unity")).Distinct().ToList();
    }

    static long Bytes(string p) { try { return new FileInfo(p).Length; } catch { return 0; } }
    static string Mb(long b) => (b / 1048576f).ToString("0.00") + " MB";

    // ---------------------------------------------------------------- report
    [MenuItem("Tools/Shardlight/Optimize/Size Report")]
    static void Report()
    {
        var used = UsedAssets(out var scenes);
        var rows = new List<(string path, long size, string kind, string note)>();
        foreach (var p in used)
        {
            var imp = AssetImporter.GetAtPath(p); string kind = "Other", note = "";
            if (imp is TextureImporter ti)
            {
                kind = "Texture";
                var a = ti.GetPlatformTextureSettings("Android");
                int max = a.overridden ? a.maxTextureSize : ti.maxTextureSize;
                if (max > MaxTexture) note += $"max size {max} (Quest: {MaxTexture} or less); ";
                if (!a.overridden) note += "no Android compression set; ";
                if (ti.isReadable) note += "Read/Write on (doubles memory); ";
            }
            else if (imp is AudioImporter ai)
            {
                kind = "Audio";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p); float len = clip ? clip.length : 0f;
                var s = ai.ContainsSampleSettingsOverride("Android") ? ai.GetOverrideSampleSettings("Android") : ai.defaultSampleSettings;
                if (len > StreamAudioOver && s.loadType != AudioClipLoadType.Streaming) note += $"{len:0}s long, should stream; ";
                if (s.compressionFormat == AudioCompressionFormat.PCM && len > SfxUnder) note += "uncompressed (PCM); ";
            }
            else if (imp is ModelImporter mi)
            {
                kind = "Model";
                if (mi.isReadable) note += "Read/Write on; ";
                if (mi.meshCompression == ModelImporterMeshCompression.Off) note += "mesh compression off; ";
            }
            else if (p.EndsWith(".mat")) kind = "Material";
            else if (p.EndsWith(".shader") || p.EndsWith(".shadergraph")) kind = "Shader";
            else if (p.EndsWith(".anim") || p.EndsWith(".controller")) kind = "Animation";
            rows.Add((p, Bytes(p), kind, note.TrimEnd(' ', ';')));
        }
        rows = rows.OrderByDescending(r => r.size).ToList();

        var csv = new StringBuilder("Size MB,Type,Asset,Suggestion\n");
        foreach (var r in rows) csv.AppendLine($"{r.size / 1048576f:0.000},{r.kind},\"{r.path}\",\"{r.note}\"");
        File.WriteAllText("Shardlight_SizeReport.csv", csv.ToString());

        var sb = new StringBuilder();
        sb.AppendLine($"<b>Shardlight size report</b>: {rows.Count} assets used by {scenes.Count} build scenes + Resources, {Mb(rows.Sum(r => r.size))} on disk (before build compression).");
        foreach (var g in rows.GroupBy(r => r.kind).OrderByDescending(g => g.Sum(r => r.size))) sb.AppendLine($"  {g.Key}: {g.Count()} files, {Mb(g.Sum(r => r.size))}");
        sb.AppendLine($"  Assets with suggestions: {rows.Count(r => r.note.Length > 0)}");
        sb.AppendLine("Biggest 15:");
        foreach (var r in rows.Take(15)) sb.AppendLine($"  {Mb(r.size),9}  {r.path}{(r.note.Length > 0 ? "  ← " + r.note : "")}");
        sb.AppendLine("Build scenes (remove any you don't ship, e.g. sample/test scenes):");
        foreach (var s in scenes) sb.AppendLine("  " + s);
        sb.AppendLine("Full list: Shardlight_SizeReport.csv in the project folder (open in Excel / Sheets).");
        Debug.Log(sb.ToString());
        EditorUtility.DisplayDialog("Size Report", $"{rows.Count} assets, {Mb(rows.Sum(r => r.size))} on disk.\n{rows.Count(r => r.note.Length > 0)} have suggestions.\n\nDetails are in the Console and Shardlight_SizeReport.csv.", "OK");
    }

    // ---------------------------------------------------------------- apply Quest settings
    [MenuItem("Tools/Shardlight/Optimize/Apply Quest Import Settings")]
    static void Apply()
    {
        var used = UsedAssets(out _);
        if (!EditorUtility.DisplayDialog("Apply Quest Import Settings",
            $"This sets Android (Quest) overrides on {used.Count} assets the game uses:\n\n• Textures: ASTC compression, max {MaxTexture} (normal maps and UI {MaxNormalOrUI})\n• Audio: music/ambience over {StreamAudioOver:0}s streams, short sounds load fast, sounds under {MonoUnder:0}s become mono\n• Models: medium mesh compression, optimal animation compression\n\nDesktop builds keep full quality. Reimporting can take a few minutes.\nCommit to git first so you can undo.", "Apply", "Cancel")) return;

        int tex = 0, aud = 0, mod = 0;
        try
        {
            AssetDatabase.StartAssetEditing();
            for (int i = 0; i < used.Count; i++)
            {
                var p = used[i];
                if (i % 20 == 0 && EditorUtility.DisplayCancelableProgressBar("Quest settings", p, (float)i / used.Count)) break;
                var imp = AssetImporter.GetAtPath(p);
                if (imp is TextureImporter ti && !p.EndsWith(".exr") && !p.EndsWith(".hdr") && !Path.GetFileName(p).StartsWith("Lightmap-"))
                {
                    var a = ti.GetPlatformTextureSettings("Android");
                    int cap = ti.textureType == TextureImporterType.NormalMap || ti.textureType == TextureImporterType.Sprite ? MaxNormalOrUI : MaxTexture;
                    a.overridden = true; a.maxTextureSize = Mathf.Min(ti.maxTextureSize, cap); a.format = Astc; a.compressionQuality = 50;
                    ti.SetPlatformTextureSettings(a); ti.mipmapEnabled = ti.textureType != TextureImporterType.Sprite;
                    ti.SaveAndReimport(); tex++;
                }
                else if (imp is AudioImporter ai)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p); float len = clip ? clip.length : 0f;
                    var s = ai.defaultSampleSettings;
                    if (len > StreamAudioOver) { s.loadType = AudioClipLoadType.Streaming; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = .6f; }
                    else if (len < SfxUnder) { s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.ADPCM; }
                    else { s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = .5f; }
                    ai.SetOverrideSampleSettings("Android", s);
                    if (len < MonoUnder) ai.forceToMono = true;   // short sounds are usually 3D: mono is what spatial audio uses anyway
                    ai.SaveAndReimport(); aud++;
                }
                else if (imp is ModelImporter mi)
                {
                    mi.meshCompression = ModelImporterMeshCompression.Medium;
                    mi.animationCompression = ModelImporterAnimationCompression.Optimal;
                    mi.importCameras = false; mi.importLights = false;
                    mi.SaveAndReimport(); mod++;
                }
            }
        }
        finally { AssetDatabase.StopAssetEditing(); EditorUtility.ClearProgressBar(); }
        Debug.Log($"Shardlight: Quest import settings applied to {tex} textures, {aud} audio clips, {mod} models. Run Size Report again to compare.");
    }

    [MenuItem("Tools/Shardlight/Optimize/Turn Off Read-Write on Models")]
    static void NoReadWrite()
    {
        var models = UsedAssets(out _).Where(p => AssetImporter.GetAtPath(p) is ModelImporter mi && mi.isReadable).ToList();
        if (!EditorUtility.DisplayDialog("Turn off Read/Write", $"{models.Count} models used by the game have Read/Write on, which keeps a second copy of each mesh in memory.\n\nTurn it off? (Only keep it on for meshes a script edits or turns into a collider while the game runs.)", "Turn off", "Cancel")) return;
        foreach (var p in models) { var mi = (ModelImporter)AssetImporter.GetAtPath(p); mi.isReadable = false; mi.SaveAndReimport(); }
        Debug.Log($"Shardlight: Read/Write turned off on {models.Count} models.");
    }

    // ---------------------------------------------------------------- one-time project settings
    [MenuItem("Tools/Shardlight/Optimize/Project Settings Checklist")]
    static void Checklist()
    {
        var b = new StringBuilder("<b>Quest build checklist</b> (Android platform):\n");
        System.Action<bool, string> Line = (ok, text) => b.AppendLine((ok ? "  ✓ " : "  ✗ ") + text);
        var android = UnityEditor.Build.NamedBuildTarget.Android;
        Line(PlayerSettings.GetScriptingBackend(android) == ScriptingImplementation.IL2CPP, "Player > Other > Scripting Backend: IL2CPP");
        Line(PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, "Target Architectures: ARM64 only (untick ARMv7)");
        Line(PlayerSettings.GetManagedStrippingLevel(android) >= ManagedStrippingLevel.Medium, "Managed Stripping Level: Medium or High");
        Line(PlayerSettings.stripEngineCode, "Strip Engine Code: on");
        Line(PlayerSettings.stripUnusedMeshComponents, "Optimize Mesh Data / strip unused mesh components: on");
        Line(EditorUserBuildSettings.androidBuildSubtarget == MobileTextureSubtarget.ASTC, "Build Settings > Texture Compression: ASTC");
        Line(!EditorUserBuildSettings.development, "Development Build: off for the final build");
        b.AppendLine("  • URP asset: turn off unused features (HDR, Depth/Opaque Texture, SSAO), MSAA 4x, Render Scale 1.0");
        b.AppendLine("  • Graphics: Shader stripping on (Strip Unused Variants), Lightmap modes you don't use stripped");
        b.AppendLine("  • Remove sample / test scenes from Build Settings (SampleScene, BasicScene, demo scenes)");
        b.AppendLine("  • Bake lighting where possible; keep real-time shadows to the main light");
        Debug.Log(b.ToString());
        EditorUtility.DisplayDialog("Quest checklist", "Results are in the Console. ✗ items are worth fixing before building for Quest.", "OK");
    }
}
#endif
