using UnityEngine;

/// Inspector: fail the mission when the player leaves this area, walks into it, or when a story event calls Fail().
/// Needs a trigger collider (box/sphere with Is Trigger ticked) on the same object for the area modes.
public class ShardlightMissionFail : MonoBehaviour
{
    public enum When { PlayerLeavesArea, PlayerEntersArea, OnlyWhenCalled }
    [Tooltip("Leaves Area: the mission zone (wander out = fail). Enters Area: a forbidden zone. Only When Called: hook Fail() up to an event.")]
    public When when = When.PlayerLeavesArea;
    [Tooltip("Shown under MISSION FAILED.")] public string reason = "You strayed from the mission.";
    [Tooltip("Only active while this Story flag is NOT set yet (e.g. 'echo.found'). Empty = always active.")] public string onlyUntilFlag = "";
    [Tooltip("Seconds of warning before it fails (0 = instantly). Walk back in time and it's cancelled.")] public float graceSeconds = 3f;

    float leftAt = -1f;

    bool Active => string.IsNullOrEmpty(onlyUntilFlag) || !Story.Has(onlyUntilFlag);
    static bool IsPlayer(Collider c) => c.GetComponentInParent<CharacterController>() || c.CompareTag("Player") || (Camera.main && c.transform.IsChildOf(Camera.main.transform.root));

    public void Fail() { if (Active) ShardlightFail.MissionFailed(reason); }

    void OnTriggerExit(Collider c)
    {
        if (!IsPlayer(c)) return;
        if (when == When.PlayerLeavesArea && Active) Warn();
        else if (when == When.PlayerEntersArea) leftAt = -1f;   // got out in time
    }
    void OnTriggerEnter(Collider c)
    {
        if (!IsPlayer(c)) return;
        if (when == When.PlayerEntersArea && Active) Warn();
        else if (when == When.PlayerLeavesArea) leftAt = -1f;   // came back in time
    }

    void Warn()
    {
        if (when == When.OnlyWhenCalled || leftAt >= 0f) return;
        if (graceSeconds <= 0f) { Fail(); return; }
        leftAt = Time.time;
        ShardlightHUD.ShowHint(when == When.PlayerLeavesArea ? "Turn back. You're leaving the mission area." : "Get out. You shouldn't be here.", graceSeconds);
    }
    void Update()
    {
        if (leftAt >= 0f && !ShardlightFail.Showing && Time.time - leftAt >= graceSeconds) { leftAt = -1f; Fail(); }
    }
}
