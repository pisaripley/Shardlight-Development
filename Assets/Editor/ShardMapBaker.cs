#if UNITY_EDITOR
// Tools > Shard > Beautify > Bake Level Maps
// Paints each level's map for the in-game minimap and world map (ShardMap): a top-down picture of the level in
// even daylight, warmed and faded toward parchment at the edges. Saved to Assets/Resources/Maps/<level>.png with
// <level>.txt holding the area it covers (centre x, centre z, size in metres). Re-bake after changing a level.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ShardMapBaker
{
    const string Folder = "Assets/Resources/Maps";
    const int Res = 1024;

    // area each map covers: centre (x, z) and width in metres; ceiling = render from just under this height (halls)
    struct Area { public float x, z, size, ceiling; }
    static readonly Dictionary<string, Area> Areas = new Dictionary<string, Area>
    {
        ["Prologue Castle"] = new Area { x = -5f, z = -18f, size = 230f },
        ["Forest"] = new Area { x = 0f, z = 0f, size = 124f },
        ["Mountain Pass"] = new Area { x = -3f, z = -46f, size = 195f },
        ["Ancient Ruins"] = new Area { x = -3f, z = -13f, size = 230f },
        ["Climax Ancient Ruins"] = new Area { x = -2f, z = 8f, size = 170f },
        ["Castle Keep"] = new Area { x = 0f, z = 0f, size = 195f },
        ["Ruins Interior"] = new Area { x = 10f, z = 5f, size = 195f },
        ["Castle Interior"] = new Area { x = 0f, z = 0f, size = 34f, ceiling = 7.4f },
        ["Ruins Castle Interior"] = new Area { x = 0f, z = 0f, size = 34f, ceiling = 7.4f },
    };

    [MenuItem("Tools/Shard/Beautify/Bake Level Maps")]
    static void BakeAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        foreach (var l in Areas.Keys) Debug.Log(Bake(l));
    }

    public static IEnumerable<string> Levels => Areas.Keys;

    public static string Bake(string level)
    {
        var a = Areas[level];
        EditorSceneManager.OpenScene("Assets/GAME SCENES/" + level + ".unity", OpenSceneMode.Single);
        // even, bright daylight from above so the map reads clearly whatever the level's mood
        bool fog = RenderSettings.fog; RenderSettings.fog = false;
        var amb = RenderSettings.ambientMode; RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        var ambCol = RenderSettings.ambientLight; RenderSettings.ambientLight = new Color(.62f, .62f, .6f);
        var hide = new List<GameObject>();
        foreach (var n in new[] { "Mountains", "HUD", "UI" }) { var g = GameObject.Find(n); if (g && g.activeSelf) { g.SetActive(false); hide.Add(g); } }
        var lightGo = new GameObject("map sun"); var sun = lightGo.AddComponent<Light>(); sun.type = LightType.Directional;
        sun.intensity = 1f; sun.color = new Color(1f, .97f, .9f); sun.shadows = LightShadows.Soft; lightGo.transform.rotation = Quaternion.Euler(60f, 135f, 0f);
        var dirs = new List<Light>();
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l != sun && l.type == LightType.Directional && l.enabled) { l.enabled = false; dirs.Add(l); }

        var go = new GameObject("map cam"); var cam = go.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = a.size / 2f; cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.86f, .78f, .62f);
        float top = a.ceiling > 0f ? a.ceiling : 400f;
        go.transform.SetPositionAndRotation(new Vector3(a.x, top, a.z), Quaternion.Euler(90f, 0f, 0f));
        cam.nearClipPlane = .05f; cam.farClipPlane = top + 50f;
        cam.cullingMask = ~(1 << 5);

        float lodBias = QualitySettings.lodBias; QualitySettings.lodBias = 1000f;   // trees and plants at full detail, not culled for being "far"
        var rt = new RenderTexture(Res, Res, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
        QualitySettings.lodBias = lodBias;
        RenderTexture.active = rt; var tex = new Texture2D(Res, Res, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, Res, Res), 0, 0); RenderTexture.active = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(go); Object.DestroyImmediate(lightGo);
        foreach (var l in dirs) l.enabled = true;
        foreach (var g in hide) g.SetActive(true);
        RenderSettings.fog = fog; RenderSettings.ambientMode = amb; RenderSettings.ambientLight = ambCol;

        Paint(tex);
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "Maps");
        string png = Folder + "/" + level + ".png";
        File.WriteAllBytes(png, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        File.WriteAllText(Folder + "/" + level + ".txt", a.x.ToString(ci) + " " + a.z.ToString(ci) + " " + a.size.ToString(ci));
        AssetDatabase.ImportAsset(png); AssetDatabase.ImportAsset(Folder + "/" + level + ".txt");
        var imp = (TextureImporter)AssetImporter.GetAtPath(png);
        imp.textureType = TextureImporterType.Default; imp.mipmapEnabled = false; imp.wrapMode = TextureWrapMode.Clamp;
        imp.maxTextureSize = 1024; imp.textureCompression = TextureImporterCompression.Compressed; imp.SaveAndReimport();
        return "map baked: " + level;
    }

    // Warm, softened, slightly posterized colours, fading into parchment at the edges.
    static void Paint(Texture2D t)
    {
        var paper = new Color(.86f, .78f, .62f);
        var px = t.GetPixels();
        for (int y = 0; y < Res; y++) for (int x = 0; x < Res; x++)
        {
            var c = px[y * Res + x];
            float g = c.grayscale;
            var sepia = new Color(g * 1.07f, g * .95f, g * .78f);
            c = Color.Lerp(c, sepia, .3f);
            c = new Color(Mathf.Round(c.r * 14f) / 14f, Mathf.Round(c.g * 14f) / 14f, Mathf.Round(c.b * 14f) / 14f);
            c = Color.Lerp(c, c * paper * 1.25f, .35f);
            float u = x / (float)Res * 2f - 1f, v = y / (float)Res * 2f - 1f;
            float edge = Mathf.Clamp01((Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) - .82f) / .18f);
            px[y * Res + x] = Color.Lerp(c, paper, edge * edge);
        }
        t.SetPixels(px); t.Apply();
    }
}
#endif
