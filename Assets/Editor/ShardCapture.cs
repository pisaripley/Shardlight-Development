#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// Screenshots of the level as the player sees it (HUD and comfort vignette hidden), plus a high overview.
/// Used for before/after comparisons. Images go to the Captures folder next to Assets (not part of the game).
public static class ShardCapture
{
    public static string Shoot(string label, Vector3? overviewFrom = null, Vector3? overviewAt = null)
    {
        var cam = Camera.main;
        if (!cam) return "no camera";
        var hidden = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
            .Where(r => r.enabled && (r.name == "HUD Visor" || r.name == "TunnelingVignette" || r.gameObject.layer == 5)).ToList();
        foreach (var r in hidden) r.enabled = false;
        Directory.CreateDirectory("Captures");
        Render(cam, "Captures/" + label + ".png");

        var pos = cam.transform.position; var rot = cam.transform.rotation; float far = cam.farClipPlane;
        Vector3 from, at;
        if (overviewFrom.HasValue) { from = overviewFrom.Value; at = overviewAt ?? pos; }
        else
        {
            var b = SceneBounds();
            at = b.center; from = b.center + new Vector3(-b.extents.x * .55f, Mathf.Max(25f, b.size.magnitude * .35f), -b.extents.z * .75f);
        }
        cam.farClipPlane = Mathf.Max(far, 2000f);
        cam.transform.position = from; cam.transform.LookAt(at);
        Render(cam, "Captures/" + label + "_overview.png");
        cam.transform.SetPositionAndRotation(pos, rot); cam.farClipPlane = far;
        foreach (var r in hidden) if (r) r.enabled = true;
        return "saved " + label;
    }

    /// Opens a level, runs its sky and look once in the editor (same code the game runs at load), and renders
    /// from the player's start: forward, two turns, and a high view. The scene is not saved.
    public static string PreviewLevel(string level, string prefix)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/GAME SCENES/" + level + ".unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        typeof(ShardWorldLook).GetMethod("Begin", flags).Invoke(null, new object[] { scene });
        var skyGo = new GameObject("preview sky"); var sky = skyGo.AddComponent<ShardlightSky>();
        typeof(ShardlightSky).GetMethod("Awake", flags).Invoke(sky, null);
        typeof(ShardlightSky).GetMethod("Start", flags).Invoke(sky, null);
        typeof(ShardlightSky).GetMethod("Update", flags).Invoke(sky, null);
        var look = Object.FindFirstObjectByType<ShardWorldLook>();
        if (look) typeof(ShardWorldLook).GetMethod("Start", flags).Invoke(look, null);
        if (!sky.enabled || ShardlightSky.Instance != sky) Debug.LogWarning("sky preview not active");

        var start = GameObject.Find("Player Start") ?? GameObject.Find("Respawnpoint") ?? GameObject.Find("Explorer Player") ?? GameObject.Find("Forest Player (XR + WASD)");
        var go = new GameObject("preview cam"); go.tag = "Untagged";
        var cam = go.AddComponent<Camera>(); cam.farClipPlane = 2000f; cam.fieldOfView = 70f; cam.nearClipPlane = .05f;
        var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
        Vector3 p = (start ? start.transform.position : Vector3.zero) + Vector3.up * 1.7f; float yaw = start ? start.transform.eulerAngles.y : 0f;
        int detail = LayerMask.NameToLayer("Detail");
        if (detail >= 0) { var d = cam.layerCullDistances; d[detail] = 35f; cam.layerCullDistances = d; cam.layerCullSpherical = true; }
        for (int i = 0; i < 3; i++)
        {
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(4f, yaw + i * 120f, 0f));
            Render(cam, "Captures/" + prefix + level + "_" + (char)('a' + i) + ".png", 960, 540);
        }
        go.transform.position = p + Quaternion.Euler(0f, yaw + 180f, 0f) * Vector3.forward * 40f + Vector3.up * 22f;
        go.transform.LookAt(p + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 20f);
        Render(cam, "Captures/" + prefix + level + "_high.png", 960, 540);
        string info = level + ": t=" + ShardlightSky.TimeOfDay.ToString("F2") + " day=" + ShardlightSky.Daylight.ToString("F2") + " ambient=" + RenderSettings.ambientSkyColor + " fog=" + RenderSettings.fogDensity;
        Object.DestroyImmediate(go); Object.DestroyImmediate(skyGo);
        return info;
    }

    public static Bounds SceneBounds()
    {
        var b = new Bounds(); bool init = false;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (r.bounds.size.magnitude > 3000f) continue;
            if (!init) { b = r.bounds; init = true; } else b.Encapsulate(r.bounds);
        }
        foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            var tb = new Bounds(t.transform.position + t.terrainData.size / 2f, t.terrainData.size);
            if (!init) { b = tb; init = true; } else b.Encapsulate(tb);
        }
        return b;
    }

    public static void Render(Camera cam, string path, int w = 1280, int h = 720)
    {
        var rt = new RenderTexture(w, h, 24); var prev = cam.targetTexture;
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
        RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
    }
}
#endif
