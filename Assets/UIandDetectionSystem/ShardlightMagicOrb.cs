using UnityEngine;

/// The royal ballroom's floating orb: a slowly turning crystal that casts beams and pools of coloured light
/// around the room, like a magical mirror ball. Built by Tools > Shardlight > Build Castle (3 Floors).
/// Comfort / photosensitivity: everything moves slowly and smoothly; brightness never pulses or strobes,
/// only the colours drift. Cheap on Quest: a few spot lights without shadows, the beams are unlit meshes.
public class ShardlightMagicOrb : MonoBehaviour
{
    [Tooltip("Turns with the orb: the beams and spot lights hang under this.")] public Transform spinner;
    public Transform orb;
    public Transform[] rings;
    public Light[] lights;
    public Renderer[] beams;

    [Tooltip("Degrees per second the light sweeps around the room (18 = one slow lap every 20 s).")] [Range(0f, 40f)] public float sweepSpeed = 18f;
    [Tooltip("How fast the colours drift (0 = fixed colours).")] [Range(0f, .2f)] public float colourDrift = .03f;
    [Range(0f, .5f)] public float bob = .18f;
    [Range(0f, 1f)] public float beamStrength = .35f;
    public Color[] palette = { new Color(.62f, .38f, 1f), new Color(.30f, .85f, 1f), new Color(1f, .78f, .36f), new Color(1f, .45f, .78f) };

    MaterialPropertyBlock mpb; Vector3 orbHome; static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Color_ = Shader.PropertyToID("_Color");

    void Awake() { mpb = new MaterialPropertyBlock(); if (orb) orbHome = orb.localPosition; }

    void Update()
    {
        float t = Time.time, dt = Time.deltaTime;
        if (spinner) spinner.Rotate(0f, sweepSpeed * dt, 0f, Space.Self);
        if (orb) { orb.localPosition = orbHome + Vector3.up * Mathf.Sin(t * .6f) * bob; orb.Rotate(0f, -sweepSpeed * .5f * dt, 0f, Space.Self); }
        if (rings != null) for (int i = 0; i < rings.Length; i++) if (rings[i]) rings[i].Rotate(i % 2 == 0 ? 11f * dt : 0f, 0f, i % 2 == 0 ? 0f : -14f * dt, Space.Self);

        int n = Mathf.Max(1, palette.Length);
        if (lights != null) for (int i = 0; i < lights.Length; i++) if (lights[i]) lights[i].color = Colour(t, i, lights.Length);
        if (beams != null)
            for (int i = 0; i < beams.Length; i++)
            {
                if (!beams[i]) continue;
                var c = Colour(t, i, beams.Length) * beamStrength; c.a = beamStrength;
                beams[i].GetPropertyBlock(mpb); mpb.SetColor(BaseColor, c); mpb.SetColor(Color_, c); beams[i].SetPropertyBlock(mpb);
            }
    }

    Color Colour(float t, int i, int count)   // smooth drift around the palette, each beam a different place in it
    {
        int n = palette.Length; if (n == 0) return Color.white;
        float p = Mathf.Repeat(t * colourDrift + (float)i / Mathf.Max(1, count), 1f) * n;
        int a = Mathf.FloorToInt(p) % n, b = (a + 1) % n;
        return Color.Lerp(palette[a], palette[b], Mathf.SmoothStep(0f, 1f, p - Mathf.Floor(p)));
    }
}
