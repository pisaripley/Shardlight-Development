// A torch light that breathes gently, like a real flame. Slow and soft: no flashing (photosensitivity-safe).
// Added automatically by Tools > Shardlight > Build Castle Interior; works on any Light.
using UnityEngine;

[RequireComponent(typeof(Light))]
public class ShardlightTorchFlicker : MonoBehaviour
{
    [Range(0f, .3f)] public float amount = .12f;   // how much the brightness varies (12%)
    public float speed = 1.6f;
    Light l; float baseIntensity, seed;

    void Awake() { l = GetComponent<Light>(); baseIntensity = l.intensity; seed = Random.value * 100f; }
    void Update()
    {
        float n = Mathf.PerlinNoise(seed, Time.time * speed) * .7f + Mathf.PerlinNoise(seed + 10f, Time.time * speed * 2.3f) * .3f;
        l.intensity = baseIntensity * (1f + (n - .5f) * 2f * amount);
    }
}
