// Scene atmosphere: fog, sky, sun, ambient light, colour, weather. Runs by itself (nothing to add to scenes).
// Each scene can have its own look below; scenes without one are left exactly as they are.
//
// MOUNTAIN PASS - "a snowy climb ... reaching the summit as the blizzard clears"
//   Storm:   cold blue-white haze, pale sun, snow blowing sideways past you, your breath misting.
//            Every 20-40 s a gust rolls through: the air thickens, snow streaks harder, the wind rises.
//            (ShardlightAtmosphere.Gust is 0..1, so stealth code can let the wind cover your noise.)
//   Clear:   when you pick up the Warmth shard (or anything calls ShardlightAtmosphere.ClearSky()),
//            the storm breaks over ~8 s into low golden light: warm sun, thin fog, a few slow flakes.
// Colour returns as shards come back: the whole game starts a little muted and gains colour with each shard.
//
// Quest-friendly: no bloom, no extra cameras; one light colour grade, a few hundred particles near you.
// Turn the colour grade off with colourGrade = false if a scene needs the frame time.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class ShardlightAtmosphere : MonoBehaviour
{
    public static bool colourGrade = true;
    /// 0..1 while a gust is blowing (Mountain Pass). Use it to let wind mask the player's sounds.
    public static float Gust { get; private set; }
    static ShardlightAtmosphere live;
    /// Clear the storm now (e.g. from a StoryBeat or cutscene).
    public static void ClearSky() { if (live) live.clearing = true; }

    // ---------------------------------------------------------------- looks
    class Look
    {
        public Color fog, ambSky, ambEquator, ambGround, sun, skyTint;
        public float fogDensity, sunIntensity, sunElevation, skyExposure, temperature, wind, snow;
    }
    static readonly Look Storm = new Look
    {
        fog = new Color(.70f, .77f, .87f), fogDensity = .02f,
        ambSky = new Color(.50f, .60f, .80f), ambEquator = new Color(.60f, .66f, .78f), ambGround = new Color(.66f, .72f, .82f),   // snow bounces cold light up
        sun = new Color(.80f, .87f, 1f), sunIntensity = .85f, sunElevation = 38f,
        skyTint = new Color(.40f, .45f, .52f), skyExposure = .85f, temperature = -14f, wind = 1f, snow = 1f,
    };
    static readonly Look Clear = new Look
    {
        fog = new Color(.96f, .84f, .72f), fogDensity = .005f,
        ambSky = new Color(.70f, .68f, .78f), ambEquator = new Color(.96f, .80f, .64f), ambGround = new Color(.92f, .86f, .80f),
        sun = new Color(1f, .78f, .52f), sunIntensity = 1.7f, sunElevation = 16f,                                                   // low golden sun, long shadows
        skyTint = new Color(.56f, .48f, .42f), skyExposure = 1.15f, temperature = 16f, wind = .15f, snow = .08f,
    };

    // ---------------------------------------------------------------- state
    bool clearing; float clear;                       // 0 storm .. 1 clear
    float gustTimer = 12f, gustLength, gustAge = -1f;
    Light sun; float sunYaw; Material sky;
    Camera cam; Transform view;
    ParticleSystem spindrift, breath; float nextBreath = 2f;
    readonly List<(ParticleSystem ps, float rate)> sceneSnow = new List<(ParticleSystem, float)>();
    AudioSource windAudio;
    Volume volume; ColorAdjustments grade; WhiteBalance balance;
    static Texture2D dot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Begin(SceneManager.GetActiveScene());
        SceneManager.sceneLoaded += (s, m) => { if (m == LoadSceneMode.Single) Begin(s); };
    }
    static void Begin(Scene scene)
    {
        if (scene.name != "Mountain Pass") return;    // only scenes with a look (more to come)
        var go = new GameObject("Atmosphere"); SceneManager.MoveGameObjectToScene(go, scene);
        live = go.AddComponent<ShardlightAtmosphere>();
    }

    void Start()
    {
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        if (!sun && RenderSettings.sun) sun = RenderSettings.sun;
        if (sun) sunYaw = sun.transform.eulerAngles.y;
        if (RenderSettings.skybox) { sky = new Material(RenderSettings.skybox); RenderSettings.skybox = sky; }   // our own copy: the asset on disk is untouched
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))   // the scene's own snowfall
            sceneSnow.Add((ps, ps.emission.rateOverTimeMultiplier));
        if (ShardlightHUD.HasShard("Warmth")) clear = 1f;   // already done (came back via a checkpoint)
        BuildWeather(); BuildWind();
        if (colourGrade) BuildGrade();
        Apply(1f);
    }
    void OnDestroy()
    {
        if (live == this) live = null;
        if (sky) Destroy(sky);
        if (volume && volume.profile) Destroy(volume.profile);
        Gust = 0f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (!view) { cam = Camera.main; view = cam ? cam.transform : null; if (view) { FollowView(); if (colourGrade) EnablePost(); } }
        if (!clearing && ShardlightHUD.HasShard("Warmth")) clearing = true;
        if (clearing) clear = Mathf.MoveTowards(clear, 1f, dt / 8f);

        // gusts come and go (not after the storm has cleared)
        if (gustAge < 0f && (gustTimer -= dt) <= 0f && clear < .5f) { gustAge = 0f; gustLength = Random.Range(6f, 10f); }
        float g = 0f;
        if (gustAge >= 0f)
        {
            gustAge += dt; float u = gustAge / gustLength;
            g = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI); g *= g;                   // swells and dies away smoothly
            if (u >= 1f) { gustAge = -1f; gustTimer = Random.Range(20f, 40f); }
        }
        Gust = g * (1f - clear);
        Apply(dt);
    }

    void Apply(float dt)
    {
        float c = Mathf.SmoothStep(0f, 1f, clear);
        RenderSettings.fogColor = Color.Lerp(Storm.fog, Clear.fog, c) * (1f - .08f * Gust);
        RenderSettings.fogDensity = Mathf.Lerp(Storm.fogDensity, Clear.fogDensity, c) + .012f * Gust;   // gusts thicken the air but golems stay visible up close
        RenderSettings.ambientSkyColor = Color.Lerp(Storm.ambSky, Clear.ambSky, c);
        RenderSettings.ambientEquatorColor = Color.Lerp(Storm.ambEquator, Clear.ambEquator, c);
        RenderSettings.ambientGroundColor = Color.Lerp(Storm.ambGround, Clear.ambGround, c);
        if (sun)
        {
            sun.color = Color.Lerp(Storm.sun, Clear.sun, c);
            sun.intensity = Mathf.Lerp(Storm.sunIntensity, Clear.sunIntensity, c) * (1f - .3f * Gust);
            sun.transform.rotation = Quaternion.Euler(Mathf.Lerp(Storm.sunElevation, Clear.sunElevation, c), sunYaw, 0f);
        }
        if (sky)
        {
            if (sky.HasProperty("_Tint")) sky.SetColor("_Tint", Color.Lerp(Storm.skyTint, Clear.skyTint, c));
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", Mathf.Lerp(Storm.skyExposure, Clear.skyExposure, c) * (1f - .25f * Gust));
        }
        float snow = Mathf.Lerp(Storm.snow, Clear.snow, c), wind = Mathf.Lerp(Storm.wind, Clear.wind, c);
        foreach (var s in sceneSnow) if (s.ps) { var e = s.ps.emission; e.rateOverTimeMultiplier = s.rate * Mathf.Max(.1f, snow); }
        if (spindrift)
        {
            var e = spindrift.emission; e.rateOverTimeMultiplier = 260f * snow + 520f * Gust;
            var v = spindrift.velocityOverLifetime; v.x = new ParticleSystem.MinMaxCurve(5f * wind + 7f * Gust, 9f * wind + 9f * Gust);
            FollowView();
        }
        if (breath && view && Time.time > nextBreath && clear < .9f)   // misty breath every few seconds while it's cold
        {
            nextBreath = Time.time + Random.Range(3.2f, 4.5f);
            breath.transform.SetPositionAndRotation(view.position + view.forward * .14f - view.up * .09f, view.rotation);
            breath.Emit(Random.Range(5, 8));
        }
        if (windAudio) windAudio.volume = (Mathf.Lerp(.05f, .01f, c) + .3f * Gust) * (ShardlightMenus.IsOpen ? .3f : 1f);
        if (grade)
        {
            grade.saturation.value = Saturation() + Mathf.Lerp(0f, 8f, c);
            grade.postExposure.value = Mathf.Lerp(-.05f, .1f, c);
            balance.temperature.value = Mathf.Lerp(Storm.temperature, Clear.temperature, c);
        }
    }

    // Colour returns as shards are restored: muted with none, full colour with all three.
    static float Saturation()
    {
        int n = 0; foreach (var s in new[] { "Sight", "Warmth", "Echo" }) if (ShardlightHUD.HasShard(s)) n++;
        return -36f + 13f * n;
    }

    // ---------------------------------------------------------------- weather particles
    void BuildWeather()
    {
        var mat = ParticleMaterial();
        // snow blowing sideways in a box around you (only close by, so it's cheap)
        spindrift = Particles("Spindrift", mat, 900);
        var main = spindrift.main; main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f); main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(.018f, .045f); main.startColor = new Color(1f, 1f, 1f, .75f);
        var shape = spindrift.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(14f, 7f, 14f); shape.position = new Vector3(-6f, 1f, 0f);
        var v = spindrift.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(5f, 9f); v.y = new ParticleSystem.MinMaxCurve(-1.6f, -.4f); v.z = new ParticleSystem.MinMaxCurve(-1.2f, 1.2f);
        var noise = spindrift.noise; noise.enabled = true; noise.strength = .8f; noise.frequency = .6f; noise.quality = ParticleSystemNoiseQuality.Low;
        var fade = spindrift.colorOverLifetime; fade.enabled = true; fade.color = Fade(.8f);
        var r = spindrift.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .035f; r.lengthScale = 1f;
        spindrift.Play();

        // your breath, misting in the cold
        breath = Particles("Breath", mat, 40);
        var bm = breath.main; bm.startLifetime = new ParticleSystem.MinMaxCurve(1f, 1.5f); bm.startSpeed = new ParticleSystem.MinMaxCurve(.12f, .25f);
        bm.startSize = new ParticleSystem.MinMaxCurve(.06f, .12f); bm.startColor = new Color(.92f, .95f, 1f, .16f); bm.simulationSpace = ParticleSystemSimulationSpace.World;
        var bs = breath.shape; bs.shapeType = ParticleSystemShapeType.Cone; bs.angle = 14f; bs.radius = .01f;
        var grow = breath.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .6f, 1f, 2.4f));
        var bf = breath.colorOverLifetime; bf.enabled = true; bf.color = Fade(.25f);
        var be = breath.emission; be.enabled = false;
        breath.Play();
    }
    ParticleSystem Particles(string name, Material mat, int max)
    {
        var go = new GameObject(name); go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.maxParticles = max; m.simulationSpace = ParticleSystemSimulationSpace.World; m.playOnAwake = false; m.loop = true;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return ps;
    }
    static ParticleSystem.MinMaxGradient Fade(float hold)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .15f), new GradientAlphaKey(1f, hold), new GradientAlphaKey(0f, 1f) });
        return new ParticleSystem.MinMaxGradient(g);
    }
    void FollowView() { if (view && spindrift) spindrift.transform.position = view.position; }

    Material ParticleMaterial()
    {
        if (!dot)
        {
            const int n = 32; dot = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            { float u = (x + .5f) / n * 2 - 1, v = (y + .5f) / n * 2 - 1; dot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 1.6f))); }
            dot.Apply();
        }
        Material mat = null;
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh) { mat = new Material(sh); mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000;
                  mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite", 0f); }
        else foreach (var s in sceneSnow) if (s.ps) { var pr = s.ps.GetComponent<ParticleSystemRenderer>(); if (pr && pr.sharedMaterial) { mat = new Material(pr.sharedMaterial); break; } }   // borrow the scene's snow material
        if (!mat) mat = new Material(Shader.Find("Sprites/Default"));
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", dot);
        mat.mainTexture = dot;
        return mat;
    }

    // ---------------------------------------------------------------- wind you can hear (made in code: soft filtered noise)
    void BuildWind()
    {
        const int rate = 22050, len = rate * 4; var data = new float[len];
        var rnd = new System.Random(7); float a = 0f, b = 0f;
        for (int i = 0; i < len; i++)
        {
            float w = (float)rnd.NextDouble() * 2f - 1f;
            a += (w - a) * .02f; b += (a - b) * .05f;                               // two gentle low-pass stages: a hollow rush, no hiss
            float swell = .7f + .3f * Mathf.Sin(i / (float)len * Mathf.PI * 2f);     // loops cleanly (4 s)
            data[i] = b * 6f * swell;
        }
        int x = rate / 4; for (int i = 0; i < x; i++) { float k = i / (float)x; data[i] = data[i] * k + data[len - x + i] * (1f - k); }   // crossfade the loop seam
        var clip = AudioClip.Create("Wind", len - x, 1, rate, false); var trimmed = new float[len - x]; System.Array.Copy(data, trimmed, len - x); clip.SetData(trimmed, 0);
        windAudio = gameObject.AddComponent<AudioSource>(); windAudio.clip = clip; windAudio.loop = true; windAudio.spatialBlend = 0f; windAudio.volume = 0f; windAudio.Play();
    }

    // ---------------------------------------------------------------- colour grade (URP volume made in code)
    void BuildGrade()
    {
        volume = gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 50f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        grade = profile.Add<ColorAdjustments>(true); grade.saturation.overrideState = true; grade.postExposure.overrideState = true; grade.contrast.Override(8f);
        balance = profile.Add<WhiteBalance>(true); balance.temperature.overrideState = true;
        volume.profile = profile;
    }
    void EnablePost()
    {
        var data = cam ? cam.GetComponent<UniversalAdditionalCameraData>() : null;
        if (data) data.renderPostProcessing = true;   // the colour grade needs post-processing switched on for the player camera
    }
}
