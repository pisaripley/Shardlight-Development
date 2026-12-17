using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

// Sample both hands once per rendered frame, including when menus pause game time.
// Middle pinches leave index pinches free for XRI selection, teleport and the bow.
public static class QuestHands
{
    public struct Pose
    {
        public bool tracked, fist, middle, ring;
        public Vector3 palm;
    }
    static readonly List<XRHandSubsystem> systems = new();
    static Pose left, right;
    static int frame = -1;
    static bool select, back, armed, backArmed;
    static float backTime;
    public static bool Select { get { Read(); return select; } }
    public static bool Back { get { Read(); return back; } }
    public static bool Walk { get { Read(); return left.middle; } }
    public static bool Tracked { get { Read(); return left.tracked || right.tracked; } }
    public static bool HoldingSelect { get { Read(); return right.middle; } }
    public static Pose Hand(bool isLeft) { Read(); return isLeft ? left : right; }

    static void Read()
    {
        if (frame == Time.frameCount) return;
        frame = Time.frameCount;
        select = back = false;
        SubsystemManager.GetSubsystems(systems);
        XRHandSubsystem running = null;
        foreach (var s in systems)
            if (s.running && (s.leftHand.isTracked || s.rightHand.isTracked)) { running = s; break; }
        left = running != null ? Sample(running.leftHand, left) : default;
        right = running != null ? Sample(running.rightHand, right) : default;
        if (!right.tracked) { armed = backArmed = false; backTime = 0; return; }
        if (!right.middle && !right.ring && !right.fist) armed = backArmed = true;
        if (right.middle && armed) { select = true; armed = backArmed = false; }
        if (right.ring && backArmed)
        {
            backTime += Time.unscaledDeltaTime;
            if (backTime >= .65f) { back = true; backArmed = armed = false; }
        }
        else backTime = 0;
    }

    static bool Joint(XRHand h, XRHandJointID id, out Vector3 p)
    {
        bool ok = h.GetJoint(id).TryGetPose(out var pose);
        p = pose.position;
        return ok;
    }
    static Pose Sample(XRHand h, Pose old)
    {
        if (!h.isTracked || !Joint(h, XRHandJointID.Palm, out var p) ||
            !Joint(h, XRHandJointID.MiddleTip, out var m) || !Joint(h, XRHandJointID.RingTip, out var r)) return default;
        var result = new Pose { tracked = true, palm = p,
            fist = (Vector3.Distance(m,p) + Vector3.Distance(r,p)) * .5f < (old.fist ? .08f : .06f) };
        if (Joint(h, XRHandJointID.ThumbTip, out var t) && Joint(h, XRHandJointID.IndexTip, out var i))
        {
            float dm = Vector3.Distance(t,m), dr = Vector3.Distance(t,r);
            bool free = Vector3.Distance(i,p) > .065f && Vector3.Distance(t,i) > .038f;
            result.middle = free && dm < (old.middle ? .04f : .025f) && dm < dr;
            result.ring = free && dr < (old.ring ? .04f : .025f) && dr < dm;
            if (result.middle || result.ring) result.fist = false;
        }
        return result;
    }
}
