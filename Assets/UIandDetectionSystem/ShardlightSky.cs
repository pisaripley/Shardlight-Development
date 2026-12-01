using UnityEngine;

/// Day/night cycle + weather for every gameplay scene. Adds itself (no setup); drop it on any object to tune it.
/// Moves the sun, colours light/ambient/fog/sky, and blends between Clear, Cloudy, Rain and Fog.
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

    float t, sunHeight, visibility = 1f, cloud, rain, fog, nextChange;
    Weather current = Weather.Clear;
    Light sun; Material sky; ParticleSystem drops; AudioSource rainSound; float baseSunIntensity = 1f;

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
        t = startTime;
        sun = RenderSettings.sun;
        if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun) baseSunIntensity = sun.intensity;
        if (RenderSettings.skybox) RenderSettings.skybox = sky = new Material(RenderSettings.skybox);   // a copy, so the asset on disk is never changed
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        nextChange = Random.Range(changeEvery.x, changeEvery.y) * 60f;
        BuildRain();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        t = Mathf.Repeat(t + dt / Mathf.Max(.1f, dayMinutes * 60f), 1f);
        if (weather != Weather.Auto) current = weather;
        else if ((nextChange -= dt) <= 0f) { nextChange = Random.Range(changeEvery.x, changeEvery.y) * 60f; current = Pick(); }

        // blend toward the current weather over ~20 s
        float k = dt / 20f;
        cloud = Mathf.MoveTowards(cloud, current == Weather.Cloudy ? .7f : current == Weather.Rain ? .9f : current == Weather.Fog ? .5f : 0f, k);
        rain = Mathf.MoveTowards(rain, current == Weather.Rain ? 1f : 0f, k);
        fog = Mathf.MoveTowards(fog, current == Weather.Fog ? 1f : current == Weather.Rain ? .35f : 0f, k);

        // sun: rises in the east, sets in the west; a dim blue moonlight at night so it's never pitch black
        float angle = t * 360f - 90f; sunHeight = Mathf.Sin(angle * Mathf.Deg2Rad);
        float day = Mathf.Clamp01(sunHeight * 3f + .2f), dusk = 1f - Mathf.Abs(sunHeight) * 3f;
        if (sun)
        {
            sun.transform.rotation = Quaternion.Euler(sunHeight >= 0f ? angle : angle + 180f, 170f, 0f);   // moon takes over below the horizon
            sun.color = sunHeight < 0f ? new Color(.55f, .65f, 1f) : Color.Lerp(new Color(1f, .96f, .9f), new Color(1f, .55f, .3f), Mathf.Clamp01(dusk));
            sun.intensity = baseSunIntensity * (sunHeight < 0f ? .15f : Mathf.Lerp(.15f, 1f, day)) * (1f - cloud * .6f);
        }
        Color amb = Color.Lerp(new Color(.08f, .09f, .15f), new Color(.6f, .64f, .7f), day) * (1f - cloud * .35f);
        RenderSettings.ambientLight = amb;
        RenderSettings.fogColor = Color.Lerp(amb, new Color(.62f, .66f, .7f) * Mathf.Lerp(.25f, 1f, day), .6f);
        RenderSettings.fogDensity = Mathf.Lerp(.002f, .045f, fog);
        if (sky && sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", Mathf.Lerp(.12f, 1.25f, day) * (1f - cloud * .45f));

        // rain follows you (only nearby drops are drawn, cheap enough for Quest)
        var cam = Camera.main;
        if (drops)
        {
            if (cam) drops.transform.position = cam.transform.position + Vector3.up * 12f;
            var em = drops.emission; em.rateOverTime = 700f * rain;
            rainSound.volume = .35f * rain;
        }
        visibility = Mathf.Lerp(.55f, 1f, day) * (1f - fog * .4f) * (1f - rain * .15f);
    }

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
