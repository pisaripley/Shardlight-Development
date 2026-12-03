using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// A tutorial as a list of steps. Each step shows a hint (and voice), adds an objective, highlights its target with a
/// soft gold glow, waits until the player actually does the thing, then chimes and moves on.
/// Steps follow "show, try safely, test": a StayHidden step sends the player back to a reset point if a golem spots
/// them, so failing costs seconds, not progress.
public class TutorialSequence : MonoBehaviour
{
    public enum Goal { ReachPlace, GrabObject, HoldItem, Pray, BreakObject, LookAt, Wait, Signal, StayHidden }

    [Serializable]
    public class Step
    {
        public string id = "grab_torch";
        [TextArea(2, 3)] public string hint = "Reach out and grab the {torch}.";
        public AudioClip voice;
        [Tooltip("Shown at the bottom of the visor until done. Leave empty for none.")] public string objective = "Pick up the torch";
        public Goal goal = Goal.GrabObject;
        [Tooltip("The place / object / thing to look at for this step.")] public Transform target;
        [Tooltip("ReachPlace / StayHidden: how close counts (metres).")] public float radius = 2f;
        [Tooltip("HoldItem: bow, bomb, sword, torch, potion...")] public string itemKind = "bow";
        [Tooltip("Pray / LookAt / Wait: seconds.")] public float seconds = 2f;
        public bool highlight = true;
        [Tooltip("StayHidden: where to send the player when they're spotted.")] public Transform resetPoint;
        public UnityEvent onDone;
    }

    public string sequenceId = "prologue_basics";
    public bool startOnSceneStart = true;
    [Tooltip("Skip the whole tutorial if the player already finished it (e.g. replaying the chapter).")] public bool skipIfDone = false;
    public List<Step> steps = new List<Step> { new Step() };
    public UnityEvent onFinished;
    public StoryBeat thenPlay;

    public int Current { get; private set; } = -1;
    static readonly HashSet<string> signals = new HashSet<string>();
    /// Mark a Signal step as done from any script: TutorialSequence.Signal("lit_brazier").
    public static void Signal(string id) => signals.Add(id);
    /// Same, for UnityEvents (e.g. a lever's On Activated).
    public void SignalStep(string id) => Signal(id);

    Light glow;

    IEnumerator Start()
    {
        if (!startOnSceneStart) yield break;
        yield return null; yield return null;   // let the HUD build first
        Begin();
    }

    public void Begin()
    {
        if (Current >= 0) return;
        if (skipIfDone && Story.Has("tut." + sequenceId)) { Finish(); return; }
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        for (Current = 0; Current < steps.Count; Current++)
        {
            var s = steps[Current];
            signals.Remove(s.id);
            Story.Say(s.hint, s.voice, 8f);
            if (!string.IsNullOrEmpty(s.objective)) ShardlightHUD.AddObjective("tut_" + s.id, s.objective);
            if (s.highlight && s.target && s.goal != Goal.Wait) Highlight(s.target);

            yield return Wait(s);

            ClearHighlight();
            if (!string.IsNullOrEmpty(s.objective)) ShardlightHUD.CompleteObjective("tut_" + s.id);
            else ShardlightHUD.PlayChime(1);
            s.onDone.Invoke();
            yield return new WaitForSeconds(.8f);   // a breath between lessons
        }
        Finish();
    }

    void Finish()
    {
        Current = steps.Count;
        Story.Set("tut." + sequenceId);
        onFinished.Invoke();
        if (thenPlay) thenPlay.Play();
    }

    IEnumerator Wait(Step s)
    {
        Vector3 start = s.target ? s.target.position : Vector3.zero;
        float held = 0f;
        while (true)
        {
            float dt = Time.deltaTime;
            switch (s.goal)
            {
                case Goal.ReachPlace:
                    if (s.target && Near(s.target.position, s.radius)) yield break; break;
                case Goal.GrabObject:      // picked up = moved off its spot
                    if (!s.target || Vector3.Distance(s.target.position, start) > .25f) yield break; break;
                case Goal.HoldItem:
                    if (string.Equals(ShardlightHUD.HeldItem, s.itemKind, StringComparison.OrdinalIgnoreCase)) yield break; break;
                case Goal.Pray:
                    held = ShardlightHUD.Praying ? held + dt : 0f; if (held >= s.seconds) yield break; break;
                case Goal.BreakObject:
                    if (!s.target || !s.target.gameObject.activeInHierarchy) yield break; break;
                case Goal.LookAt:
                    var cam = Camera.main;
                    bool looking = cam && s.target && Vector3.Angle(cam.transform.forward, s.target.position - cam.transform.position) < 12f;
                    held = looking ? held + dt : 0f; if (held >= s.seconds) yield break; break;
                case Goal.Wait:
                    held += dt; if (held >= s.seconds) yield break; break;
                case Goal.Signal:
                    if (signals.Contains(s.id)) yield break; break;
                case Goal.StayHidden:
                    if (Spotted())
                    {
                        Story.Say("Spotted! Back to the start. Stay out of its light.", null, 3f);
                        yield return Story.Fade(1f, .3f);
                        WantedSystem.Clear();
                        if (s.resetPoint) Story.MovePlayer(s.resetPoint.position, s.resetPoint.eulerAngles.y);
                        yield return new WaitForSeconds(.4f);
                        yield return Story.Fade(0f, .4f);
                    }
                    else if (s.target && Near(s.target.position, s.radius)) yield break;
                    break;
            }
            yield return null;
        }
    }

    static bool Near(Vector3 p, float r)
    {
        var me = Story.PlayerPosition();
        return new Vector2(me.x - p.x, me.z - p.z).magnitude < r && Mathf.Abs(me.y - p.y) < 3f;
    }

    static bool Spotted()
    {
        foreach (var g in FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None))
            if (g.isActiveAndEnabled && (g.CurrentState == GolemGuardAI.State.Chase || g.CurrentState == GolemGuardAI.State.Escort)) return true;
        return false;
    }

    // soft gold glow on whatever the step is about (gold = "you can use this")
    void Highlight(Transform t)
    {
        ClearHighlight();
        var go = new GameObject("Tutorial Glow"); go.transform.SetParent(t, false);
        go.transform.position = Damageable.Body(t.gameObject).center + Vector3.up * .3f;
        glow = go.AddComponent<Light>(); glow.type = LightType.Point; glow.color = new Color(1f, .82f, .42f); glow.range = 2.5f; glow.shadows = LightShadows.None;
    }
    void ClearHighlight() { if (glow) Destroy(glow.gameObject); glow = null; }
    void Update() { if (glow) glow.intensity = 1.2f + .8f * Mathf.Sin(Time.time * 2.2f); }   // slow pulse, never a flash
}
