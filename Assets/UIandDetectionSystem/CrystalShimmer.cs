using UnityEngine;

[DisallowMultipleComponent]
public sealed class CrystalShimmer : MonoBehaviour
{
    const float Range = 11f;
    AudioSource source;
    AudioClip shimmer;
    float nextChime;

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 3f;
        source.maxDistance = Range;
        shimmer = CreateChime();
    }

    void Update()
    {
        if (Time.timeScale == 0f || Time.time < nextChime) return;
        var view = Camera.main;
        if (!view) return;
        float distance = Vector3.Distance(view.transform.position, transform.position);
        if (distance >= Range) return;

        source.PlayOneShot(shimmer, .85f);
        nextChime = Time.time + Mathf.Lerp(1.45f, 2.6f, distance / Range);
    }

    void OnDestroy()
    {
        if (shimmer) Destroy(shimmer);
    }

    static AudioClip CreateChime()
    {
        const int rate = 24000;
        var samples = new float[rate * 5 / 4];
        float[] tones = { 659.25f, 987.77f, 1318.51f };
        for (int note = 0; note < tones.Length; note++)
        {
            int onset = note * rate * 9 / 100;
            for (int sample = onset; sample < samples.Length; sample++)
            {
                float t = (sample - onset) / (float)rate;
                float envelope = Mathf.Clamp01(t / .025f) * Mathf.Exp(-4.5f * t)
                    * Mathf.Clamp01((samples.Length - 1 - sample) / (rate * .07f));
                float phase = 2f * Mathf.PI * tones[note] * t;
                samples[sample] += envelope * (.25f * Mathf.Sin(phase) +
                    .07f * Mathf.Exp(-5f * t) * Mathf.Sin(2.71f * phase));
            }
        }

        var clip = AudioClip.Create("Crystal shimmer", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
