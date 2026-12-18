// Each level's look: light colours, sky, fog, colour grade and the small living details in the air
// (dust in torchlight, pollen in the sun, fireflies at dusk, embers near the beacon). Runs by itself.
//
// Outdoor levels: ShardlightSky still runs the day/night cycle and weather, but takes its colours from the
// level's look below instead of one grey palette for every scene. Some levels hold a fixed time of day
// for their story moment (the Prologue is "the night the light broke"; the Climax is lit by a dying sunset).
// Indoor levels: no sky, no rain; warm torch-lit ambient with cool shadows, set once here.
// Mountain Pass keeps its own storm system (ShardlightAtmosphere) and is not listed here.
//
// Quest-friendly: no bloom, no vignette, no extra cameras. The colour grade is one lookup table (same cost
// however many settings it uses) and each particle effect is a few hundred particles near the player.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class ShardWorldLook : MonoBehaviour
{
    public class Look
    {
        public bool indoor;
        public float lockTime = -1f, startTime = -1f;          // lockTime: hold this time of day (0 midnight, .25 sunrise, .5 noon, .75 sunset)
        public bool weather = true;                            // random rain / fog allowed
        // daylight palette (outdoor) or the room's light (indoor)
        public Color sunDay = C(255, 241, 220), sunDusk = C(255, 150, 80), moon = C(150, 175, 255);
        public float sunIntensity = 1.15f, moonIntensity = .35f;
        public Color ambSky = C(150, 172, 205), ambEquator = C(150, 150, 140), ambGround = C(80, 70, 58);
        public Color fog = C(190, 205, 215); public float fogDensity = .006f;
        public Color skyTint = C(128, 140, 160), ground = C(90, 85, 75); public float skyExposure = 1.2f, atmosphere = 1.1f;
        // night palette (outdoor)
        public Color nightSky = C(40, 52, 90), nightEquator = C(30, 36, 60), nightGround = C(14, 14, 22), nightFog = C(28, 34, 58);
        // colour grade
        public float saturation = 10f, contrast = 8f, temperature = 4f, tint = 0f, exposure = 0f;
        public Color splitShadows = C(110, 128, 160), splitHighlights = C(255, 220, 180); public float splitBalance = 0f;
        // details in the air
        public int motes, pollen, fireflies, embers;
        public Color moteColor = C(255, 236, 200);
        public float visibility = 1f;                           // indoor: how far golems see (1 = normal)
        static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
    }

    static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

    // ------------------------------------------------------------------------------------------- the looks
    static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
    {
        // Chapter 1: "The night the light broke". Blue hour just after sunset: last orange on the horizon,
        // moonlight on the stone, every torch on the walls glowing.
        ["Prologue Castle"] = new Look
        {
            lockTime = .79f, weather = false,
            moon = C(160, 180, 255), moonIntensity = .45f,
            nightSky = C(52, 66, 112), nightEquator = C(44, 46, 70), nightGround = C(20, 18, 24), nightFog = C(46, 52, 84),
            fogDensity = .007f, skyTint = C(70, 90, 160), ground = C(40, 36, 44), atmosphere = .9f, sunDusk = C(240, 140, 120),
            saturation = 6f, contrast = 12f, temperature = -6f, splitShadows = C(70, 90, 150), splitHighlights = C(255, 190, 130), splitBalance = -20f,
            fireflies = 70, motes = 0,
        },
        // Whispering Wilds. Violet canopy, turquoise mist and warm fireflies.
        ["Forest"] = new Look
        {
            startTime = .34f,
            sunDay = C(235, 195, 255), sunDusk = C(211, 132, 218), sunIntensity = 1.05f,
            ambSky = C(148, 119, 192), ambEquator = C(86, 151, 151), ambGround = C(59, 51, 87),
            fog = C(47, 121, 127), nightFog = C(28, 66, 86), fogDensity = .032f,
            skyTint = C(101, 52, 156), ground = C(49, 55, 85), skyExposure = .87f,
            saturation = 12f, contrast = 9f, temperature = -4f, tint = 4f,
            splitShadows = C(86, 92, 144), splitHighlights = C(242, 196, 175),
            pollen = 90, fireflies = 140, moteColor = C(255, 226, 143),
        },
        // Chapter 4: the Ancient Ruins. Hazy late afternoon: honeyed light on old stone, dust hanging in the air.
        ["Ancient Ruins"] = new Look
        {
            startTime = .6f,
            sunDay = C(255, 222, 176), sunIntensity = 1.3f,
            ambSky = C(160, 172, 200), ambEquator = C(170, 150, 120), ambGround = C(90, 72, 52),
            fog = C(220, 196, 160), fogDensity = .008f, skyTint = C(150, 140, 130), ground = C(110, 90, 70), atmosphere = 1.4f,
            saturation = 10f, contrast = 10f, temperature = 12f, splitShadows = C(100, 110, 150), splitHighlights = C(255, 210, 150),
            motes = 140, fireflies = 40, moteColor = C(255, 225, 170),
        },
        // Chapter 5: the Beacon. A dying sunset, violet sky over burning orange; embers rising from the ruins.
        ["Climax Ancient Ruins"] = new Look
        {
            lockTime = .735f, weather = false,
            sunDusk = C(255, 130, 70), sunIntensity = 1.4f,
            ambSky = C(150, 120, 170), ambEquator = C(190, 120, 100), ambGround = C(70, 45, 45),
            fog = C(200, 120, 110), fogDensity = .011f, skyTint = C(170, 110, 150), ground = C(70, 40, 40), atmosphere = 2.2f, skyExposure = 1.3f,
            saturation = 16f, contrast = 16f, temperature = 10f, tint = 6f, splitShadows = C(90, 70, 150), splitHighlights = C(255, 170, 100), splitBalance = -10f,
            embers = 220, moteColor = C(255, 150, 80),
        },
        // The castle grounds by day: bright, clear, a little warm; dust in the sunlit courtyard.
        ["Castle Keep"] = new Look
        {
            startTime = .38f,
            ambSky = C(160, 180, 210), ambEquator = C(160, 155, 140), ambGround = C(80, 76, 60),
            fog = C(200, 210, 220), fogDensity = .005f, atmosphere = 1.0f,
            saturation = 10f, contrast = 8f, temperature = 5f,
            motes = 80,
        },
        // The ruined castle at night: moonlight through broken walls, cold stone, warm torches.
        ["Ruins Interior"] = new Look
        {
            lockTime = .9f, weather = false,
            moon = C(170, 190, 255), moonIntensity = .5f,
            nightSky = C(56, 70, 116), nightEquator = C(40, 46, 72), nightGround = C(18, 18, 26), nightFog = C(40, 48, 80),
            fogDensity = .012f, skyTint = C(80, 90, 140),
            saturation = 2f, contrast = 14f, temperature = -10f, splitShadows = C(60, 80, 150), splitHighlights = C(255, 200, 140), splitBalance = -25f,
            motes = 90, fireflies = 30, moteColor = C(200, 215, 255),
        },
        // The great hall: firelight on dark wood, cool blue in the corners, dust drifting through the torchlight.
        ["Castle Interior"] = new Look
        {
            indoor = true,
            ambSky = C(70, 74, 92), ambEquator = C(84, 66, 52), ambGround = C(40, 30, 24),
            fog = C(46, 36, 32), fogDensity = .02f,
            saturation = 8f, contrast = 14f, temperature = 10f, splitShadows = C(70, 90, 140), splitHighlights = C(255, 196, 130), splitBalance = -15f,
            motes = 160, moteColor = C(255, 214, 160), visibility = .85f,
        },
        // The ruined hall: moonlight from the broken roof meeting the last torches; heavier dust.
        ["Ruins Castle Interior"] = new Look
        {
            indoor = true,
            ambSky = C(64, 74, 104), ambEquator = C(70, 60, 56), ambGround = C(30, 26, 26),
            fog = C(36, 38, 52), fogDensity = .035f,
            saturation = 2f, contrast = 16f, temperature = -4f, splitShadows = C(60, 80, 150), splitHighlights = C(255, 196, 130), splitBalance = -20f,
            motes = 200, moteColor = C(220, 220, 240), visibility = .75f,
        },
    };

    /// The look of the level being played (null in Mountain Pass, the menu and unlisted scenes).
    public static Look Current { get; private set; }
    public static bool TryGet(string scene, out Look look) => Looks.TryGetValue(scene, out look);

    // ------------------------------------------------------------------------------------------- setup
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Begin(SceneManager.GetActiveScene());
        SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded;
    }
    static void OnLoaded(Scene s, LoadSceneMode m) { if (m == LoadSceneMode.Single) Begin(s); }
    static void Begin(Scene scene)
    {
        Current = null;
        if (!Looks.TryGetValue(scene.name, out var look)) return;
        Current = look;
        var go = new GameObject("World Look"); SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<ShardWorldLook>().look = look;
    }

    Look look;
    Camera cam; Transform view;
    Volume volume;
    ParticleSystem motes, pollen, fireflies, embers;
    static Texture2D dot;

    void Start()
    {
        if (look.indoor)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = look.ambSky; RenderSettings.ambientEquatorColor = look.ambEquator; RenderSettings.ambientGroundColor = look.ambGround;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = look.fog; RenderSettings.fogDensity = look.fogDensity;
        }
        BuildGrade();
        var mat = ParticleMaterial();
        if (look.motes > 0) motes = Drift("Dust", mat, look.motes, look.moteColor, .035f, .2f, new Vector3(9f, 4f, 9f), .06f, 6f);
        if (look.pollen > 0) pollen = Drift("Pollen", mat, look.pollen, look.moteColor, .03f, .35f, new Vector3(14f, 5f, 14f), .18f, 7f);
        if (look.fireflies > 0) fireflies = Fireflies(mat, look.fireflies);
        if (look.embers > 0) embers = Embers(mat, look.embers);
    }

    void OnDestroy()
    {
        if (volume && volume.profile) Destroy(volume.profile);
        if (Current == look) Current = null;
    }

    void Update()
    {
        if (!view)
        {
            cam = Camera.main; view = cam ? cam.transform : null;
            if (cam)
            {
                var d = cam.GetComponent<UniversalAdditionalCameraData>(); if (d) d.renderPostProcessing = true;
                // grass, flowers and ferns (the "Detail" layer) stop drawing beyond 35 m: dense ground cover stays cheap
                int detail = LayerMask.NameToLayer("Detail");
                if (detail >= 0) { var dist = cam.layerCullDistances; dist[detail] = 35f; cam.layerCullDistances = dist; cam.layerCullSpherical = true; }
            }
        }
        if (!view) return;
        Vector3 p = view.position;
        if (motes) motes.transform.position = p;
        if (pollen) pollen.transform.position = p;
        if (embers) embers.transform.position = p + view.forward * 4f;
        if (fireflies)
        {
            fireflies.transform.position = p;
            // fireflies come out as the light goes: none in full day, all of them at dusk and night
            float dark = look.indoor ? 1f : Mathf.Clamp01(1f - ShardlightSky.Daylight * 1.6f);
            var e = fireflies.emission; e.rateOverTimeMultiplier = look.fireflies / 4f * dark;
        }
        if (pollen)
        {
            float day = ShardlightSky.Daylight;
            var e = pollen.emission; e.rateOverTimeMultiplier = look.pollen / 7f * Mathf.Clamp01(day * 1.5f);
        }
    }

    // ------------------------------------------------------------------------------------------- colour grade
    void BuildGrade()
    {
        volume = gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 40f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        var adj = profile.Add<ColorAdjustments>(true);
        adj.saturation.Override(look.saturation); adj.contrast.Override(look.contrast); adj.postExposure.Override(look.exposure);
        var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(look.temperature); wb.tint.Override(look.tint);
        var split = profile.Add<SplitToning>(true);
        split.shadows.Override(look.splitShadows); split.highlights.Override(look.splitHighlights); split.balance.Override(look.splitBalance);
        volume.profile = profile;
    }

    // ------------------------------------------------------------------------------------------- particles
    // Floating specks in a box around the player: dust in torchlight, pollen in the sun.
    ParticleSystem Drift(string name, Material mat, int max, Color colour, float size, float speed, Vector3 box, float alpha, float life)
    {
        var ps = Particles(name, mat, max);
        var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(life * .7f, life * 1.3f); m.startSpeed = 0f;
        m.startSize = new ParticleSystem.MinMaxCurve(size * .5f, size * 1.2f); m.startColor = new Color(colour.r, colour.g, colour.b, alpha);
        var e = ps.emission; e.rateOverTime = max / life;
        var s = ps.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = box; s.position = new Vector3(0f, .5f, 0f);
        var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(-speed, speed); v.y = new ParticleSystem.MinMaxCurve(-speed * .4f, speed * .6f); v.z = new ParticleSystem.MinMaxCurve(-speed, speed);
        var n = ps.noise; n.enabled = true; n.strength = speed * .8f; n.frequency = .25f; n.quality = ParticleSystemNoiseQuality.Low;
        var f = ps.colorOverLifetime; f.enabled = true; f.color = Fade(.75f);
        ps.Play(); return ps;
    }

    // Soft green-gold lights that drift, pulse slowly and wander. Gentle pulse only: no flashing.
    ParticleSystem Fireflies(Material mat, int max)
    {
        var ps = Particles("Fireflies", mat, max);
        var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f); m.startSpeed = 0f;
        m.startSize = new ParticleSystem.MinMaxCurve(.05f, .09f); m.startColor = new Color(.85f, 1f, .45f, .9f);
        var e = ps.emission; e.rateOverTime = 0f;
        var s = ps.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(22f, 3f, 22f); s.position = new Vector3(0f, .2f, 0f);
        var n = ps.noise; n.enabled = true; n.strength = .6f; n.frequency = .3f; n.scrollSpeed = .2f; n.quality = ParticleSystemNoiseQuality.Low;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .2f), new GradientAlphaKey(.35f, .45f), new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f) });
        var f = ps.colorOverLifetime; f.enabled = true; f.color = new ParticleSystem.MinMaxGradient(g);
        ps.Play(); return ps;
    }

    // Embers drifting up and away in front of you.
    ParticleSystem Embers(Material mat, int max)
    {
        var ps = Particles("Embers", mat, max);
        var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(3f, 6f); m.startSpeed = 0f;
        m.startSize = new ParticleSystem.MinMaxCurve(.025f, .06f); m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .55f, .2f, .95f), new Color(1f, .8f, .4f, .95f));
        var e = ps.emission; e.rateOverTime = max / 4.5f;
        var s = ps.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(26f, 1f, 26f); s.position = new Vector3(0f, -2f, 0f);
        var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(.2f, .9f); v.y = new ParticleSystem.MinMaxCurve(.5f, 1.4f); v.z = new ParticleSystem.MinMaxCurve(-.3f, .3f);
        var n = ps.noise; n.enabled = true; n.strength = .5f; n.frequency = .5f; n.quality = ParticleSystemNoiseQuality.Low;
        var f = ps.colorOverLifetime; f.enabled = true; f.color = Fade(.6f);
        ps.Play(); return ps;
    }

    ParticleSystem Particles(string name, Material mat, int max)
    {
        var go = new GameObject(name); go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.maxParticles = max; m.simulationSpace = ParticleSystemSimulationSpace.World; m.playOnAwake = false; m.loop = true;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        return ps;
    }

    static ParticleSystem.MinMaxGradient Fade(float hold)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .2f), new GradientAlphaKey(1f, hold), new GradientAlphaKey(0f, 1f) });
        return new ParticleSystem.MinMaxGradient(g);
    }

    // Additive soft dot: specks glow a little against dark backgrounds without needing bloom.
    static Material ParticleMaterial()
    {
        if (!dot)
        {
            const int n = 32; dot = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            { float u = (x + .5f) / n * 2 - 1, v = (y + .5f) / n * 2 - 1; dot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 2f))); }
            dot.Apply();
        }
        Material mat;
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh)
        {
            mat = new Material(sh);
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 2f);   // additive
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000;
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.One); mat.SetFloat("_ZWrite", 0f);
        }
        else mat = new Material(Shader.Find("Sprites/Default"));
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", dot);
        mat.mainTexture = dot;
        return mat;
    }
}
