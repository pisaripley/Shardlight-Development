using UnityEngine;

/// Day/night cycle + weather for every gameplay scene. Adds itself (no setup); drop it on any object to tune it.
/// Moves the sun, colours light/ambient/fog/sky, and blends between Clear, Cloudy, Rain and Fog.
/// Colours come from the level's look (ShardWorldLook): each level has its own daylight, haze and sky,
/// and some hold a fixed time of day. Indoor levels and Mountain Pass (its own storm) only use the clock.
/// Darkness, fog and rain make golems see less: GolemGuardAI reads ShardlightSky.Visibility.
public class ShardlightSky : MonoBehaviour
{
    public enum Weather { Auto, Clear, Cloudy, Rain, Fog }
    [Header("Day / night")]
    [Tooltip("Real minutes for one full day.")] public float dayMinutes = 12f;
    [Range(0, 1)] [Tooltip("0 = midnight, .25 = sunrise, .5 = noon, .75 = sunset.")] public float startTime = .3f;
    [Header("Weather")]
    public Weather weather = Weather.Auto;
    [Tooltip("Minutes between automatic weather changes (random in this range).")] public Vector2 changeEvery = new Vector2(3f, 6f);

    public static ShardlightSky Instance { get; private set; }
    public static float TimeOfDay => Instance ? Instance.t : .5f;                // 0-1
    public static bool IsNight => Instance && Instance.sunHeight < 0f;
    /// 1 = clear day. Lower at night, in fog and in rain; golems' sight range is multiplied by this.
    public static float Visibility => Instance ? Instance.visibility : 1f;
    /// 0 at night .. 1 in full daylight (1 when there is no sky).
    public static float Daylight => Instance ? Instance.day : 1f;

    float t, sunHeight, day = 1f, visibility = 1f, cloud, rain, fog, nextChange;
    Weather current = Weather.Clear;
    Light sun; Material sky; ParticleSystem drops; AudioSource rainSound; float sunYaw = 170f;
    ShardWorldLook.Look look; bool lightsOwned = true, indoor;
    static readonly ShardWorldLook.Look Default = new ShardWorldLook.Look();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnScene;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnScene;
        OnScene(default, default);
    }
    static void OnScene(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        if (FindFirstObjectByType<ShardlightSky>() || (ShardlightMenus.Instance && ShardlightMenus.Instance.isMainMenu)) return;
        new GameObject("ShardlightSky (auto)").AddComponent<ShardlightSky>();
    }

    void Awake() { if (Instance && Instance != this) { Destroy(this); return; } Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        string scene = gameObject.scene.name;
        if (!ShardWorldLook.TryGet(scene, out look)) look = Default;
        indoor = look.indoor;
        lightsOwned = !indoor && scene != "Mountain Pass";              // Mountain Pass: ShardlightAtmosphere lights the storm
        t = look.lockTime >= 0f ? look.lockTime : look.startTime >= 0f ? look.startTime : startTime;
        sun = RenderSettings.sun;
        if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun) sunYaw = sun.transform.eulerAngles.y;
        nextChange = Random.Range(changeEvery.x, changeEvery.y) * 60f;
        if (!lightsOwned) { if (indoor) { day = 1f; visibility = look.visibility; } return; }
        if (RenderSettings.skybox) RenderSettings.skybox = sky = new Material(RenderSettings.skybox);   // a copy, so the asset on disk is never changed
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        if (look.weather) BuildRain();
    }

    void Update()
    {
        if (indoor) return;
        float dt = Time.deltaTime;
        if (look.lockTime >= 0f) t = look.lockTime;
        else t = Mathf.Repeat(t + dt / Mathf.Max(.1f, dayMinutes * 60f), 1f);
        if (!look.weather) current = Weather.Clear;
        else if (weather != Weather.Auto) current = weather;
        else if ((nextChange -= dt) <= 0f) { nextChange = Random.Range(changeEvery.x, changeEvery.y) * 60f; current = Pick(); }

        // blend toward the current weather over ~20 s
        float k = dt / 20f;
        cloud = Mathf.MoveTowards(cloud, current == Weather.Cloudy ? .7f : current == Weather.Rain ? .9f : current == Weather.Fog ? .5f : 0f, k);
        rain = Mathf.MoveTowards(rain, current == Weather.Rain ? 1f : 0f, k);
        fog = Mathf.MoveTowards(fog, current == Weather.Fog ? 1f : current == Weather.Rain ? .35f : 0f, k);

        float angle = t * 360f - 90f; sunHeight = Mathf.Sin(angle * Mathf.Deg2Rad);
        day = Mathf.Clamp01(sunHeight * 3f + .2f);
        float dusk = Mathf.Clamp01(1f - Mathf.Abs(sunHeight) * 3f);            // 1 at the horizon
        visibility = Mathf.Lerp(.55f, 1f, day) * (1f - fog * .4f) * (1f - rain * .15f);
        if (!lightsOwned) return;

        // sun by day (warmer and lower toward dusk), moon by night so it's never pitch black
        if (sun)
        {
            // the sun climbs from the east and sets in the west, but never drops below 6 degrees while it is up
            // (a grazing angle still throws long shadows); the moon rides higher, opposite the sun
            float altitude = Mathf.Asin(Mathf.Clamp(sunHeight, -1f, 1f)) * Mathf.Rad2Deg;
            float elevation = sunHeight >= 0f ? Mathf.Max(altitude, 6f) : Mathf.Lerp(28f, 55f, Mathf.Clamp01(-sunHeight * 2f));
            float yaw = sunYaw + (t - .5f) * 160f + (sunHeight >= 0f ? 0f : 180f);
            sun.transform.rotation = Quaternion.Euler(elevation, yaw, 0f);
            Color dayCol = Color.Lerp(look.sunDay, look.sunDusk, dusk * dusk);
            sun.color = sunHeight < 0f ? look.moon : dayCol;
            sun.intensity = (sunHeight < 0f ? look.moonIntensity * Mathf.Clamp01(-sunHeight * 4f + .3f) : look.sunIntensity * Mathf.Lerp(.25f, 1f, day)) * (1f - cloud * .6f);
        }

        // ambient: sky-coloured from above, warm bounce at the horizon, dark earth below
        float grey = cloud * .35f;
        Color duskWarm = look.sunDusk * .55f;
        Color aSky = Color.Lerp(look.nightSky, look.ambSky, day), aEq = Color.Lerp(look.nightEquator, look.ambEquator, day), aGr = Color.Lerp(look.nightGround, look.ambGround, day);
        aEq = Color.Lerp(aEq, duskWarm, dusk * .45f * day + dusk * .25f);
        RenderSettings.ambientSkyColor = Desat(aSky, grey); RenderSettings.ambientEquatorColor = Desat(aEq, grey); RenderSettings.ambientGroundColor = Desat(aGr, grey);

        Color fogCol = Color.Lerp(look.nightFog, look.fog, day);
        fogCol = Color.Lerp(fogCol, look.sunDusk * .8f, dusk * .3f);
        RenderSettings.fogColor = Desat(fogCol, cloud * .5f);
        RenderSettings.fogDensity = Mathf.Max(look.fogDensity, Mathf.Lerp(.002f, .045f, fog));

        if (sky)
        {
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", Mathf.Lerp(.18f, look.skyExposure, day) * (1f - cloud * .45f));
            if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", Color.Lerp(look.skyTint, new Color(.5f, .5f, .5f), cloud * .6f));
            if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", Color.Lerp(look.nightFog, look.ground, day));
            if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", look.atmosphere + dusk * .6f + cloud * .4f);
        }

        // rain follows you (only nearby drops are drawn, cheap enough for Quest)
        var cam = Camera.main;
        if (drops)
        {
            if (cam) drops.transform.position = cam.transform.position + Vector3.up * 12f;
            var em = drops.emission; em.rateOverTime = 700f * rain;
            rainSound.volume = .35f * rain;
        }
    }

    static Color Desat(Color c, float amount) { float g = c.grayscale; return Color.Lerp(c, new Color(g, g, g, c.a), amount); }

    Weather Pick() { float r = Random.value; return r < .45f ? Weather.Clear : r < .7f ? Weather.Cloudy : r < .9f ? Weather.Rain : Weather.Fog; }

    void BuildRain()
    {
        var go = new GameObject("Rain"); go.transform.SetParent(transform, false);
        drops = go.AddComponent<ParticleSystem>();
        var main = drops.main; main.startLifetime = 1.2f; main.startSpeed = 18f; main.startSize = .03f; main.maxParticles = 1500;
        main.startColor = new Color(.8f, .85f, .95f, .35f); main.simulationSpace = ParticleSystemSimulationSpace.World;
        var shape = drops.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(30f, 30f, 1f);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);                          // emit straight down
        var col = drops.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World; col.lifetimeLoss = 1f; col.quality = ParticleSystemCollisionQuality.Low;   // drops stop at roofs and the ground
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .04f; r.lengthScale = 2f;
        r.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        var em = drops.emission; em.rateOverTime = 0f;
        drops.Play();

        rainSound = go.AddComponent<AudioSource>(); rainSound.loop = true; rainSound.volume = 0f; rainSound.spatialBlend = 0f;
        const int rate = 22050; var d = new float[rate * 2]; float y = 0f; var rnd = new System.Random(7);
        for (int i = 0; i < d.Length; i++) { y += ((float)rnd.NextDouble() * 2f - 1f - y) * .35f; d[i] = y * .5f; }   // soft hiss
        var clip = AudioClip.Create("rain", d.Length, 1, rate, false); clip.SetData(d, 0);
        rainSound.clip = clip; rainSound.Play();
    }
}
