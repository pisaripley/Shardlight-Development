// Makes throwing feel stronger for everything you can pick up (rocks, props, dropped items).
// Runs by itself in every scene; nothing to add. Change the numbers below to taste.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ShardlightThrowTuning : MonoBehaviour
{
    public static float velocityScale = 2.2f;      // XR toolkit default is 1.5: how much of your hand's speed the object keeps
    public static float spinScale = 1f;            // default 1
    public static float smoothing = .1f;           // default .25 s: shorter = the throw follows your last flick, not the wind-up

    readonly HashSet<int> done = new HashSet<int>();
    float next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("Throw Tuning"); DontDestroyOnLoad(go);
        go.AddComponent<ShardlightThrowTuning>();
    }

    void Update()   // checks twice a second, so objects that appear later (dropped items, spawned rocks) are covered too
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + .5f;
        foreach (var g in FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None))
        {
            if (!done.Add(g.GetInstanceID())) continue;
            g.throwOnDetach = true;
            g.throwVelocityScale = velocityScale;
            g.throwAngularVelocityScale = spinScale;
            g.throwSmoothingDuration = smoothing;
        }
        if (done.Count > 5000) done.Clear();
    }
}
