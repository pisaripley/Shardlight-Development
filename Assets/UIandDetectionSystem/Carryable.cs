using UnityEngine;
using UnityEngine.XR;

/// A physics object you can pick up, carry and drop/throw on desktop (press Interact; press again to drop).
/// In VR, add an XR Grab Interactable instead - this script then stays out of the way.
[RequireComponent(typeof(Rigidbody))]
public class Carryable : MonoBehaviour, IInteractable
{
    public float holdDistance = 1.2f, followStrength = 15f, throwSpeed = 3f;

    public string Prompt => held ? "Drop" : "Pick up " + name;

    Rigidbody rb; bool held;
    public bool allowHandCarry;
    UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grab;
    public bool Held => held;

    void Awake() => rb = GetComponent<Rigidbody>();

    public void Interact()
    {
        if (Project.Forest.PlayerRuntimeMode.VRActive)
        {
            if (!allowHandCarry || !(QuestHands.Select || ShardlightKeys.Down("Interact"))) return;
            grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            if (grab && grab.isSelected) return;
            if (grab) grab.enabled = held;
        }
        held = !held;
        rb.useGravity = !held;
        if (!held && Camera.main && !Project.Forest.PlayerRuntimeMode.VRActive) rb.linearVelocity = Camera.main.transform.forward * throwSpeed;   // a gentle toss
    }

    void FixedUpdate()
    {
        if (!held || !Camera.main) return;
        var cam = Camera.main.transform;
        Vector3 target = cam.position + cam.forward * holdDistance;
        if (allowHandCarry)
        {
            // Keep the orb below the sight line so the player can see the bowl while walking.
            target = cam.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * .85f + Vector3.down * .35f;
        }
        rb.linearVelocity = (target - rb.position) * followStrength;            // physics follow: bumps into walls, feels weighty
        rb.angularVelocity *= .9f;
        if ((target - rb.position).sqrMagnitude > 9f) { held = false; rb.useGravity = true; if (grab) grab.enabled = true; }   // snagged on something: let go
    }
}
