using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

/// VR controller movement: left stick walks, right stick turns, click the left stick to sprint.
/// The rig's move and turn providers were saved switched off, so VR players could not walk at all;
/// this switches them on at runtime (Settings > Movement / Turning still choose smooth, teleport or snap).
/// Sprint toggles on a left-stick click, turns off when you stop moving, and uses the same stamina as desktop.
/// Added by ShardlightMenus in gameplay scenes. Does nothing on desktop (DesktopForestPlayer handles that).
public sealed class VRLocomotion : MonoBehaviour
{
    [Tooltip("Walking speed with the left stick (metres per second).")] public float walkSpeed = 2.5f;
    [Tooltip("Sprinting speed (metres per second).")] public float sprintSpeed = 4.5f;
    [Header("Stamina (full bar = 1)")] public float sprintDrain = .2f, staminaRegen = .25f;

    public static bool Sprinting { get; private set; }

    XROrigin rig;
    ContinuousMoveProvider move;
    SnapTurnProvider snap;
    ContinuousTurnProvider smooth;
    InputAction stick, sprintClick;
    bool sprintOn;
    CharacterController body;
    float handWalkTime;

    void Start()
    {
        stick = new InputAction("VR move stick", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}"); stick.Enable();
        sprintClick = new InputAction("VR sprint", InputActionType.Button, "<XRController>{LeftHand}/{Primary2DAxisClick}"); sprintClick.Enable();
    }

    void Find()
    {
        var cam = Camera.main;
        rig = cam ? cam.GetComponentInParent<XROrigin>() : null;
        body = rig ? rig.GetComponent<CharacterController>() : null;
        move = null; snap = null; smooth = null;
        if (!rig) return;
        foreach (var m in rig.GetComponentsInChildren<ContinuousMoveProvider>(true))
            if (m.gameObject.name == "Move" || !move) move = m;   // the main "Move" provider, not the old assignment one
        snap = rig.GetComponentInChildren<SnapTurnProvider>(true);
        smooth = rig.GetComponentInChildren<ContinuousTurnProvider>(true);
    }

    void Update()
    {
        if (!Project.Forest.PlayerRuntimeMode.VRActive || Project.HandTracking.AssignmentHub.Active) { Sprinting = sprintOn = false; return; }
        if (!rig || !move) { Find(); if (!move) return; }

        // Stick input is paused while a menu or the inventory wheel uses the left stick.
        // Talking doesn't stop you walking (walk away to end it); only turning pauses, as the right stick picks replies.
        bool talking = ShardlightMenus.InDialogue;
        if (Story.MovementLocked) { handWalkTime = 0; Sprinting = false; return; }
        bool busy = ShardlightHUD.SafetyOpen || ShardlightFail.Showing || (ShardlightMenus.IsOpen && !talking) || (WristInventory.Instance && WristInventory.Instance.WheelOpen);
        if (move.enabled == busy) move.enabled = !busy;
        if (snap && snap.enabled == talking) snap.enabled = !talking;
        if (smooth && smooth.enabled == talking) smooth.enabled = !talking;

        Vector2 s = busy ? Vector2.zero : stick.ReadValue<Vector2>();
        bool moving = s.sqrMagnitude > .04f;
        // The move provider still supplies gravity. Use the rig's capsule for collisions and slopes.
        bool walking = !busy && !moving && body && body.enabled && rig.Camera && QuestHands.Walk &&
                       !(WristInventory.Instance && WristInventory.Instance.IsOpen);
        handWalkTime = walking ? handWalkTime + Time.deltaTime : 0f;
        if (handWalkTime > .12f)
        {
            var forward = Vector3.ProjectOnPlane(rig.Camera.transform.forward, Vector3.up);
            if (forward.sqrMagnitude > .02f)
                body.Move(forward.normalized * (Mathf.Min(2f, walkSpeed) * Time.deltaTime));
        }
        if (!busy && sprintClick.WasPressedThisFrame()) sprintOn = !sprintOn;
        if (!moving) sprintOn = false;                                     // stopping ends the sprint, like L3 on a gamepad
        Sprinting = sprintOn && moving && !ShardlightHUD.Exhausted;
        if (sprintOn && ShardlightHUD.Exhausted) { sprintOn = false; ShardlightHUD.ShowHint("Out of {stamina}. Catch your breath.", 1.5f); }
        move.moveSpeed = Sprinting ? sprintSpeed : walkSpeed;

        ShardlightHUD.Stamina = Mathf.Clamp01(ShardlightHUD.Stamina + (Sprinting ? -sprintDrain : staminaRegen) * Time.deltaTime);
        if (ShardlightHUD.Stamina <= 0f) ShardlightHUD.Exhausted = true; else if (ShardlightHUD.Stamina > .3f) ShardlightHUD.Exhausted = false;
    }

    void OnDisable() { Sprinting = sprintOn = false; if (move) move.moveSpeed = walkSpeed; }
    void OnDestroy() { stick?.Dispose(); sprintClick?.Dispose(); }
}
