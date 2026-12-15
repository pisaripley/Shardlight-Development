// A shard floating where it waits: slow turn, gentle bob, a soft breathing glow. Visual only.
using UnityEngine;

public class ShardHover : MonoBehaviour
{
    public float bob = .12f, spin = 30f;
    Vector3 home; Light glow; float baseIntensity;
    void Start() { home = transform.localPosition; glow = GetComponentInChildren<Light>(); if (glow) baseIntensity = glow.intensity; }
    void Update()
    {
        float t = Time.time;
        transform.localPosition = home + Vector3.up * Mathf.Sin(t * 1.3f) * bob;
        transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
        if (glow) glow.intensity = baseIntensity * (.8f + .2f * Mathf.Sin(t * 1.7f));
    }
}
