using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

/// Shardlight inventory. (Still called WristInventory so existing scenes and setup tools keep working.)
///
/// VR controllers: hold Y (left controller, rebindable as "Inventory") to open the item wheel in front of you,
///   tilt the left stick to an item and let go of Y to take it into your right hand. Pick the same item again to put it away.
///   Trigger shoots the bow, throws a bomb or drinks a potion; swing swords and torches for real; squeeze and let go of grip to throw/drop.
/// VR hand tracking (no buttons) - your gear lives on your body:
///   bow over your right shoulder, sword on your left hip, torch on your right hip,
///   bombs on the front-left of your belt, potions on the front-right, keys and runes in a chest pouch.
///   Reach there and squeeze GRIP (hand tracking: make a fist) to draw it. Pinch is left free for teleporting and menus.
///   Let go near the same spot to put it back. Let go anywhere else to drop or throw it (a thrown bomb lights).
///   Dropped things go back to their holster by themselves after a few seconds.
///   Bow: hold it in one hand, grip near it with the other hand, pull back, let go to fire.
///   A soft marker shows each holster when your hand gets close (and the belt ones when you look down).
/// Desktop: number keys 1-6 (or the mouse wheel) pick from the hotbar at the bottom. F puts it away, click uses it,
/// hold right mouse to aim the bow or a bomb. Tab keeps the hotbar on screen.
public sealed class WristInventory : MonoBehaviour
{
    [Serializable] public class Holster
    {
        [Tooltip("Item kind kept here: sword, bow, bomb, torch, potion, key, rune. Leave empty for the pouch that holds everything else.")] public string kind = "";
        public string label = "";
        [Tooltip("Used in hints: \"{Bow} is over your right shoulder.\"")] public string where = "";
        [Tooltip("Measured from your hips (on) or your head (off).")] public bool atHip;
        [Tooltip("Metres: x = right, y = up, z = forward of your body.")] public Vector3 offset;
    }
    [Header("VR holsters")]
    public List<Holster> holsters = new List<Holster>
    {
        new Holster { kind = "bow",    label = "Bow",          where = "over your right shoulder",  atHip = false, offset = new Vector3( .20f, -.16f, -.02f) },   // beside the shoulder, not behind it: headsets can't see a hand behind your head
        new Holster { kind = "sword",  label = "Sword",        where = "on your left hip",          atHip = true,  offset = new Vector3(-.22f,  .00f,  .02f) },
        new Holster { kind = "torch",  label = "Torch",        where = "on your right hip",         atHip = true,  offset = new Vector3( .22f,  .00f,  .02f) },
        new Holster { kind = "bomb",   label = "Bombs",        where = "on the left of your belt",  atHip = true,  offset = new Vector3(-.13f,  .06f,  .17f) },
        new Holster { kind = "potion", label = "Potions",      where = "on the right of your belt", atHip = true,  offset = new Vector3( .13f,  .06f,  .17f) },
        new Holster { kind = "",       label = "Keys & runes", where = "in your chest pouch",       atHip = false, offset = new Vector3( .00f, -.34f,  .16f) },
    };
    [Tooltip("How close (metres) your hand has to be to draw from a holster.")] public float reach = .18f;
    [Tooltip("A holster's marker fades in when a hand is this close (metres).")] public float showWithin = .4f;
    [Tooltip("Dropped items go back to their holster after this many seconds.")] public float returnAfter = 8f;
    [Tooltip("How an item sits in a controller hand (degrees).")] public Vector3 controllerGrip = new Vector3(90f, 0f, 0f);
    [Tooltip("Hand tracking: thumb-to-finger gap (metres) that counts as a pinch, and the gap that lets go. (Pinch only pulls the bow string; holsters use a fist.)")] public float pinchStart = .025f, pinchRelease = .045f;
    [Tooltip("How hard throws and drops fly, compared with your real hand speed.")] public float throwBoost = 1.6f;

    [Header("Item models")]
    [Tooltip("Optional real models (item id -> prefab). Items without one get a simple placeholder.")]
    public List<ItemModel> itemModels = new List<ItemModel>();
    [Serializable] public class ItemModel { public string id; public GameObject prefab; }

    [Header("Ammo")]
    public int maxArrows = 12, maxBombs = 3;
    [Tooltip("Seconds to get one bomb back.")] public float bombRecharge = 20f;
    static int arrows = -1, bombs = -1; static float bombTimer;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetAmmo() { arrows = bombs = -1; bombTimer = 0f; }
    /// Picked an arrow back up (or any arrow pickup you make).
    public static void AddArrows(int n) => arrows = Mathf.Min(arrows + n, Instance ? Instance.maxArrows : 99);
    static readonly Queue<GameObject> fired = new Queue<GameObject>();

    [Header("Aiming (desktop: hold right mouse with the bow or bombs)")] public float aimDrain = .2f;   // stamina per second
    [Tooltip("Editor Play Mode only; controlled by ShardlightMenus.")] public bool exampleItemsInEditor = true;

    public static WristInventory Instance { get; private set; }
    /// What you're holding right now ("sword", "bow", "bomb", "potion"...), or null. Used by the HUD reticle.
    public static string HeldKind => Instance && Instance.held ? Instance.heldKind : null;
    /// True while the desktop hotbar is pinned open, or while you're pulling the bow string in VR (pauses teleport aiming).
    public bool DesktopOpen => desktopOpen;
    public bool IsOpen => desktopOpen || drawing || wheelOpen;
    /// True while the VR controller item wheel is up (the left stick picks items instead of walking).
    public bool WheelOpen => wheelOpen;
    public bool IsDragging => drawing;
    public string TrackingStatus { get; private set; } = "Reach to a holster and squeeze grip";

    // held item
    GameObject held; string heldId, heldKind; int heldSide = -1, heldSlot = -1;   // side: 0 left hand, 1 right hand, -1 desktop
    bool busy, wasLocked, aiming; float aimBlend;
    class Loose { public GameObject go; public string id; public float since; public UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grab; }
    readonly List<Loose> loose = new List<Loose>();

    // body + hands (VR)
    Camera view; XROrigin origin; bool vr, reaching;
    float bodyYaw, scale = 1f; Quaternion bodyRot = Quaternion.identity; Vector3 head, hip;
    readonly bool[] hasHand = new bool[2], gripping = new bool[2], inReach = new bool[2], pinching = new bool[2], isHand = new bool[2];
    readonly Vector3[,] trail = new Vector3[2, 8]; readonly float[,] trailT = new float[2, 8]; readonly int[] trailAt = new int[2];
    readonly Vector3[] handPos = new Vector3[2], bowAim = new Vector3[2];
    readonly Quaternion[] handRot = new Quaternion[2];
    readonly List<XRHandSubsystem> handSystems = new List<XRHandSubsystem>();
    InputAction gripL, gripR, trigL, trigR, wheel, wheelButton, wheelStick;

    // VR controller item wheel
    bool wheelOpen; int wheelPick = -1;
    RectTransform wheelRoot; TextMeshProUGUI wheelName;
    readonly List<Image> wheelRings = new List<Image>(), wheelIcons = new List<Image>();
    bool UsingControllers => !isHand[0] && !isHand[1];
    float TrackingScale => origin && origin.CameraFloorOffsetObject ? Mathf.Max(.001f, Mathf.Abs(origin.CameraFloorOffsetObject.transform.lossyScale.x)) : 1f;

    // visuals
    RectTransform ui; Material overlay;
    readonly List<RectTransform> markers = new List<RectTransform>(); readonly List<Image> rings = new List<Image>(), marks = new List<Image>(); readonly List<TextMeshProUGUI> labels = new List<TextMeshProUGUI>();
    CanvasGroup barFade; TextMeshProUGUI barName; readonly List<Image> cells = new List<Image>();
    bool desktopOpen; float showUntil; int queuedScroll;
    readonly HashSet<string> known = new HashSet<string>();
    readonly Color gold = new Color(1f, .82f, .42f);
    readonly Color dark = new Color(.055f, .075f, .105f, .9f);
    static Sprite ringSprite;

    void Start()
    {
        if (arrows < 0) arrows = maxArrows;
        if (bombs < 0) bombs = maxBombs;
        Instance = this;
#if UNITY_EDITOR
        if (exampleItemsInEditor) AddExampleItems();
#endif
        view = Camera.main;
        origin = view ? view.GetComponentInParent<XROrigin>() : null;
        vr = Project.Forest.PlayerRuntimeMode.VRActive;
        if (view) bodyYaw = view.transform.eulerAngles.y;
        foreach (var it in Inventory.Items) known.Add(it.id);
        Build();
        wheel = new InputAction("Inventory wheel", InputActionType.PassThrough, "<Mouse>/scroll/y");
        wheel.performed += c => { float d = c.ReadValue<float>(); if (!ShardlightMenus.IsOpen && Mathf.Abs(d) > .01f) queuedScroll += d > 0 ? -1 : 1; };
        wheel.Enable();
        gripL = Button("<XRController>{LeftHand}/{GripButton}", "<XRController>{LeftHand}/gripPressed");
        gripR = Button("<XRController>{RightHand}/{GripButton}", "<XRController>{RightHand}/gripPressed");
        trigL = Button("<XRController>{LeftHand}/{TriggerButton}", "<XRController>{LeftHand}/triggerPressed");
        trigR = Button("<XRController>{RightHand}/{TriggerButton}", "<XRController>{RightHand}/triggerPressed");
        wheelButton = Button(ShardlightKeys.VRPath("Inventory"), ShardlightKeys.VRPath("Inventory"));
        wheelStick = new InputAction("Inventory wheel stick", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}"); wheelStick.Enable();
        if (vr && Inventory.Items.Count > 0 && PlayerPrefs.GetInt("wheelHint", 0) == 0)
        {
            PlayerPrefs.SetInt("wheelHint", 1);
            ShardlightHUD.ShowHint("Hold {" + ShardlightKeys.VRName("Inventory") + "} to open your inventory, tilt the {left stick} to an item, let go to take it. (Hand tracking: reach to a holster on your body and make a fist.)", 7f);
        }
    }
    static InputAction Button(string a, string b) { var x = new InputAction(type: InputActionType.Button); x.AddBinding(a); x.AddBinding(b); x.Enable(); return x; }

#if UNITY_EDITOR
    static void AddExampleItems()
    {
        Inventory.Add("example_sword", "Sword", "Example weapon.", false);
        Inventory.Add("example_bow", "Bow", "Example bow.", false);
        Inventory.Add("example_bomb", "Bomb", "Example bomb.", false);
        Inventory.Add("example_torch", "Torch", "Example torch.", false);
        Inventory.Add("example_key", "Ancient Key", "Example key. Does not unlock any real doors.", false);
        Inventory.Add("example_potion", "Health Potion", "Example potion.", false);
    }
#endif

    public void ToggleDesktop()
    {
        if (ShardlightMenus.IsOpen) return;
        desktopOpen = !desktopOpen;
    }

    // ---------------------------------------------------------------- which item lives where
    public static string KindOf(string id, string name)
    {
        string k = (id + " " + name).ToLowerInvariant();
        foreach (var w in new[] { "sword", "bow", "bomb", "torch", "key", "potion" }) if (k.Contains(w)) return w;
        return "rune";
    }
    int SlotOf(string kind)
    {
        int pouch = -1;
        for (int i = 0; i < holsters.Count; i++) { if (holsters[i].kind == kind) return i; if (string.IsNullOrEmpty(holsters[i].kind)) pouch = i; }
        return pouch;
    }
    Inventory.Item ItemFor(int slot)   // the item kept in a holster (the newest one, if several share it)
    {
        Inventory.Item found = null;
        foreach (var it in Inventory.Items) if (SlotOf(KindOf(it.id, it.name)) == slot) found = it;
        return found;
    }

    // ---------------------------------------------------------------- every frame
    void Update()
    {
        if (!ui) return;
        if (bombs < maxBombs) { if ((bombTimer += Time.deltaTime) >= bombRecharge) { bombTimer = 0f; bombs++; } } else bombTimer = 0f;   // bombs come back over time
        if (!view || !view.isActiveAndEnabled) { view = Camera.main; origin = view ? view.GetComponentInParent<XROrigin>() : null; }
        if (vr != Project.Forest.PlayerRuntimeMode.VRActive)   // switched between VR and desktop
        {
            PutAway(); Destroy(ui.gameObject); vr = Project.Forest.PlayerRuntimeMode.VRActive; desktopOpen = false; Build(); return;
        }
        if (ShardlightMenus.IsOpen || !view) { wasLocked = false; ShardlightHUD.Aiming = false; desktopOpen = false; CloseWheel(); reaching = false; ShowMarkers(false); if (barFade) barFade.alpha = 0f; return; }

        AnnounceNewItems();
        ReturnLooseItems();
        if (vr) UpdateVR();
        if (!vr || (!wheelOpen && !drawing && !ShardlightHUD.SafetyOpen && !ShardlightFail.Showing))
            UpdateDesktop();

        ShardlightHUD.HeldItem = held ? heldKind : null;
        string ammo = held && (heldKind == "bow" || heldKind == "bomb") ? heldKind : null;   // ammo counter, top right
        ShardlightHUD.AmmoKind = ammo;
        ShardlightHUD.AmmoCount = ammo == "bow" ? arrows : bombs;
        ShardlightHUD.AmmoMax = ammo == "bow" ? maxArrows : maxBombs;
        ShardlightHUD.AmmoRefill = ammo == "bomb" && bombs < maxBombs ? bombTimer / bombRecharge : -1f;
    }

    void LateUpdate()
    {
        if (!vr || !held || heldSide < 0 || !hasHand[heldSide] || ShardlightMenus.IsOpen) { bladeReady = false; return; }
        // the held item follows your hand
        if (heldKind == "bow")
        {
            var fwd = bowAim[heldSide]; var up = Vector3.ProjectOnPlane(Vector3.up, fwd).normalized;
            held.transform.SetPositionAndRotation(handPos[heldSide], Quaternion.LookRotation(fwd, up) * Quaternion.Euler(0f, -90f, 0f));   // bow upright, arrow side forward
        }
        else held.transform.SetPositionAndRotation(handPos[heldSide], handRot[heldSide]);
        if (heldKind == "sword") TrackBlade();
        if (heldKind == "potion" && Vector3.Distance(held.transform.position, view.transform.position) < .18f * scale) DrinkNow();   // raise it to your mouth
    }

    // Local Y matches the guard and tip of Model's sword. Sample after the tracked pose is applied.
    const float Guard = .09f, Tip = .75f;
    Vector3 previousGuard, previousTip, previousHead;
    bool bladeReady;
    float nextCut;

    void TrackBlade()
    {
        var guard = held.transform.TransformPoint(Vector3.up * Guard);
        var tip = held.transform.TransformPoint(Vector3.up * Tip);
        var eye = view.transform.position;
        var translation = eye - previousHead;
        float travel = Mathf.Max((guard - previousGuard - translation).magnitude,
                                 (tip - previousTip - translation).magnitude);
        // Reject locomotion, teleports, tracking jumps and snap turns.
        if (bladeReady && Time.deltaTime > 0 && Time.time >= nextCut &&
            translation.magnitude < .4f && travel < .55f && travel > 1.35f * scale * Time.deltaTime &&
            Vector3.Angle(previousTip - previousGuard, tip - guard) < 40f)
        {
            foreach (var soldier in IronSoldier.Active)
            {
                if (!SweptBlade(soldier.Body, previousGuard, previousTip, guard, tip, out var contact)) continue;
                nextCut = Time.time + .38f;
                Damageable.Hit(soldier.Body, DamageOf("sword"));
                ShardSfx.Hit("sword", soldier.Body, contact);
                if (!isHand[heldSide]) Buzz(heldSide, .55f, .065f);
                break;
            }
        }
        previousGuard = guard;
        previousTip = tip;
        previousHead = eye;
        bladeReady = true;
    }

    internal static bool SweptBlade(Collider body, Vector3 oldBase, Vector3 oldTip,
                                    Vector3 guard, Vector3 tip, out Vector3 contact)
    {
        // Sweep five points so a wrist rotation can connect even with a stationary grip.
        for (int i = 4; i >= 0; --i)
        {
            var a = Vector3.Lerp(oldBase, oldTip, i * .25f);
            var b = Vector3.Lerp(guard, tip, i * .25f);
            if ((body.ClosestPoint(b) - b).sqrMagnitude <= .025f * .025f)
            { contact = b; return true; }
            if (body.Raycast(new Ray(a, b - a), out var hit, Vector3.Distance(a, b)))
            { contact = hit.point; return true; }
        }
        contact = default;
        return false;
    }

    // Intercept the incoming blow with a blade held across the attacker's line to the chest.
    public static bool BlockIronStrike(IronSoldier attacker)
    {
        var inv = Instance;
        if (ShardlightMenus.IsOpen || !inv || !inv.vr || !inv.held || inv.heldKind != "sword" || !inv.bladeReady ||
            inv.heldSide < 0 || !inv.hasHand[inv.heldSide] || !inv.view) return false;
        var eye = inv.view.transform.position;
        var direction = Vector3.ProjectOnPlane(attacker.transform.position - eye, Vector3.up).normalized;
        var sword = inv.held.transform;
        if (!GuardsAgainst(eye, direction, sword.TransformPoint(Vector3.up * Guard),
                           sword.TransformPoint(Vector3.up * Tip), inv.scale, out var point)) return false;
        if (!inv.isHand[inv.heldSide]) Buzz(inv.heldSide, .85f, .12f);
        ShardSfx.Hit("sword", attacker.Body, point);
        return true;
    }

    internal static bool GuardsAgainst(Vector3 eye, Vector3 direction, Vector3 guard, Vector3 tip,
                                        float trackingScale, out Vector3 point)
    {
        point = default;
        if (Mathf.Abs(Vector3.Dot((tip - guard).normalized, direction)) > .7f) return false;
        for (int i = 0; i <= 6; i++)
        {
            point = Vector3.Lerp(guard, tip, i / 6f);
            var offset = (point - eye) / trackingScale;
            float depth = Vector3.Dot(offset, direction);
            if (depth > .2f && depth < 1.15f && offset.y > -.52f && offset.y < .15f &&
                Mathf.Abs(Vector3.Dot(offset, Vector3.Cross(Vector3.up, direction))) < .23f) return true;
        }
        return false;
    }

    void AnnounceNewItems()   // VR: tell the player where a new item went
    {
        foreach (var it in Inventory.Items)
        {
            if (!known.Add(it.id) || !vr) continue;
            int s = SlotOf(KindOf(it.id, it.name)); if (s < 0) continue;
            ShardlightHUD.ShowHint(UsingControllers ? "{" + it.name + "} added. Hold " + ShardlightKeys.VRName("Inventory") + " to take it out."
                                                    : "{" + it.name + "} is " + holsters[s].where + ". Reach there and make a fist.", 4f);
        }
    }

    // ---------------------------------------------------------------- VR
    readonly float[] drawHold = new float[2];
    bool handSword, explainedSword;
    float lostSwordTime, openTime;

    internal static bool InDrawZone(Vector3 palmFromHead)
    {
        return palmFromHead.z > .27f && palmFromHead.z < .8f &&
               palmFromHead.y > -.55f && palmFromHead.y < .08f && Mathf.Abs(palmFromHead.x) < .55f;
    }

    void UpdateVR()
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        Body(dt);
        for (int side = 0; side < 2; side++)
        {
            hasHand[side] = HandNow(side, out var p, out var rot, out var aim, out bool grip, out bool pinch);
            // Never substitute a stale controller pose or throw a sword when the Quest loses a fist.
            if (handSword && held && heldSide == side && (!hasHand[side] || !isHand[side]))
            {
                hasHand[side] = false;
                bladeReady = false;
                openTime = 0;
                lostSwordTime += dt;
                if (lostSwordTime >= .45f) PutAway();
                continue;
            }
            if (!hasHand[side]) { drawHold[side] = 0; gripping[side] = inReach[side] = pinching[side] = false; if (heldSide == side) Release(side); continue; }
            if (isHand[side] && (side == 0 ? QuestHands.Walk : QuestHands.HoldingSelect))
                grip = false; // middle-finger pinches are never a holster grab
            int k = trailAt[side] = (trailAt[side] + 1) % 8; trail[side, k] = p; trailT[side, k] = Time.time;   // recent hand positions, for throws
            bool pinchDown = pinch && !pinching[side], pinchUp = !pinch && pinching[side]; pinching[side] = pinch;
            handPos[side] = p; handRot[side] = rot; bowAim[side] = aim;
            bool down = grip && !gripping[side], up = !grip && gripping[side]; gripping[side] = grip;

            int slot = Nearest(p, out float dist);
            bool close = isHand[side] && slot >= 0 && dist < reach * scale;   // body holsters are for hand tracking; controllers use the item wheel
            if (close && !inReach[side]) Buzz(side, .2f, .03f);   // a small tick when your hand finds a holster
            inReach[side] = close;

            if (ShardArmy.Running && isHand[side] && !explainedSword && !held)
            {
                explainedSword = true;
                ShardlightHUD.ShowHint("Hold a fist in front to draw. Swing to hit. Hold the blade across your chest to block.", 6f);
            }
            if (heldSide == side && handSword && held)
            {
                lostSwordTime = 0;
                openTime = grip ? 0 : openTime + dt;
                if (openTime >= .18f) PutAway();
                continue;
            }
            // Leave the hip holsters and pinch gestures alone. Either tracked hand can draw in view.
            bool summon = ShardArmy.Running && !held && isHand[side] && grip && !close &&
                          InDrawZone(Quaternion.Inverse(bodyRot) * (p - head) / scale);
            drawHold[side] = summon ? drawHold[side] + dt : 0;
            if (drawHold[side] >= .3f)
            {
                drawHold[side] = 0;
                int swordSlot = SlotOf("sword");
                if (swordSlot >= 0 && holsters[swordSlot].kind == "sword") Draw(swordSlot, side);
                continue;
            }
            if (heldSide == side) { if (up) Release(side); else if (heldKind == "potion" || heldKind == "bow" || heldKind == "bomb") TriggerUse(side); continue; }
            if (drawing && drawSide == side) { if (drawPinch ? pinchUp : up) FireDraw(); else PullString(p); continue; }
            bool nearBow = held && heldSide >= 0 && heldKind == "bow" && Vector3.Distance(p, held.transform.position) < .25f * scale;
            if (nearBow && (down || pinchDown)) { StartDraw(side, !down); continue; }   // the other hand grabs the string (grip, fist or pinch)
            if (!down) continue;
            if (close) Draw(slot, side);
        }
        reaching = inReach[0] || inReach[1];
        ItemWheel();
        TrackingStatus = UsingControllers ? "Hold " + ShardlightKeys.VRName("Inventory") + " for your items"
                       : held ? "Let go at the holster to put it back" : "Reach to a holster and make a fist";
        if (UsingControllers) ShowMarkers(false); else Markers();
    }

    // ---- controllers: hold the inventory button (Y), tilt the left stick to an item, let go to take it
    void ItemWheel()
    {
        if (!wheelRoot) return;
        bool controller = UsingControllers && (hasHand[0] || hasHand[1]);
        if (!wheelOpen)
        {
            if (!controller || drawing || !wheelButton.WasPressedThisFrame()) return;
            if (Inventory.Items.Count == 0) { ShardlightHUD.ShowHint("Your inventory is empty.", 1.5f); return; }
            wheelOpen = true; wheelPick = -1;
            var flat = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up); if (flat.sqrMagnitude < .01f) flat = bodyRot * Vector3.forward;
            wheelRoot.position = head + flat.normalized * (.5f * scale) + Vector3.down * (.12f * scale);   // in front of you, a little low
            wheelRoot.rotation = Quaternion.LookRotation(wheelRoot.position - head);
            wheelRoot.localScale = Vector3.one * scale;
            wheelRoot.gameObject.SetActive(true);
            Buzz(0, .25f, .04f); ShardSfx.UI("open");
        }
        if (!controller) { CloseWheel(); return; }

        // which item the stick points at (the nearest filled slot by angle)
        var s = wheelStick.ReadValue<Vector2>();
        int pick = -1;
        if (s.magnitude > .5f)
        {
            float a = Mathf.Atan2(s.x, s.y) * Mathf.Rad2Deg, best = float.MaxValue;
            for (int i = 0; i < wheelIcons.Count; i++)
            {
                if (ItemFor(i) == null) continue;
                float d = Mathf.Abs(Mathf.DeltaAngle(a, i * 360f / wheelIcons.Count));
                if (d < best && d < 60f) { best = d; pick = i; }
            }
        }
        if (pick != wheelPick && pick >= 0) Buzz(0, .15f, .02f);   // tick as you move between items
        wheelPick = pick;

        for (int i = 0; i < wheelIcons.Count; i++)
        {
            var item = ItemFor(i);
            wheelIcons[i].sprite = item == null ? null : item.icon ? item.icon : Inventory.IconFor(item.id, item.name);
            wheelIcons[i].enabled = wheelIcons[i].sprite;
            bool on = i == wheelPick, home = held && heldSlot == i;
            wheelRings[i].color = on ? gold : item == null ? new Color(.85f, .92f, 1f, .2f) : home ? new Color(gold.r, gold.g, gold.b, .55f) : new Color(.85f, .92f, 1f, .8f);
            wheelRings[i].rectTransform.localScale = Vector3.one * (on ? 1.2f : 1f);
        }
        var chosen = wheelPick >= 0 ? ItemFor(wheelPick) : null;
        wheelName.text = chosen == null ? "TILT LEFT STICK" : held && heldSlot == wheelPick ? "PUT AWAY " + chosen.name.ToUpperInvariant() : chosen.name.ToUpperInvariant();

        if (wheelButton.IsPressed()) return;
        // let go: take the chosen item into the right hand (or the left, if only that controller is tracked)
        int slot = wheelPick; CloseWheel();
        if (slot < 0) return;
        if (held && heldSlot == slot) { PutAway(); Buzz(1, .3f, .05f); ShardlightHUD.PlayChime(7); return; }
        int side = hasHand[1] ? 1 : 0;
        gripping[side] = false;   // the item stays in your hand; squeeze and let go of grip to throw or drop it
        Draw(slot, side);
    }
    void CloseWheel()
    {
        if (!wheelOpen) return;
        wheelOpen = false; wheelPick = -1;
        if (wheelRoot) wheelRoot.gameObject.SetActive(false);
    }

    void Body(float dt)   // where your shoulders and hips are: follows your head, turns when you turn
    {
        scale = TrackingScale; head = view.transform.position;
        var f = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
        if (f.sqrMagnitude < .02f) f = Vector3.ProjectOnPlane(view.transform.up, Vector3.up);   // looking straight down
        float target = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, off = Mathf.Abs(Mathf.DeltaAngle(bodyYaw, target));
        bodyYaw = Mathf.LerpAngle(bodyYaw, target, 1f - Mathf.Exp(-dt * (off > 50f ? 8f : 1.5f)));   // glancing around barely moves it; turning does
        bodyRot = Quaternion.Euler(0f, bodyYaw, 0f);
        float floor = origin ? origin.transform.position.y : head.y - 1.6f * scale;
        float drop = Mathf.Clamp((head.y - floor) * .4f, .3f * scale, .7f * scale);   // works standing or sitting
        hip = head + Vector3.down * drop - bodyRot * Vector3.forward * (.05f * scale);
    }
    Vector3 SlotPos(int i) { var h = holsters[i]; return (h.atHip ? hip : head) + bodyRot * (h.offset * scale); }
    int Nearest(Vector3 p, out float dist)
    {
        int best = -1; dist = float.MaxValue;
        for (int i = 0; i < holsters.Count; i++)
        {
            if (ItemFor(i) == null) continue;
            float d = Vector3.Distance(p, SlotPos(i)); if (d < dist) { dist = d; best = i; }
        }
        return best;
    }

    // A hand's position, how an item sits in it, which way a bow in it would point, and whether it's gripping.
    bool HandNow(int side, out Vector3 pos, out Quaternion itemRot, out Vector3 aim, out bool grip, out bool pinch)
    {
        pos = default; itemRot = Quaternion.identity; aim = Vector3.forward; grip = pinch = false; isHand[side] = false;
        if (!origin || !origin.CameraFloorOffsetObject) return false;
        var space = origin.CameraFloorOffsetObject.transform;
        SubsystemManager.GetSubsystems(handSystems);
        foreach (var sys in handSystems)   // hand tracking
        {
            var h = side == 0 ? sys.leftHand : sys.rightHand;
            if (!sys.running || !h.isTracked) continue;
            if (!J(h, XRHandJointID.Palm, out var palm) || !J(h, XRHandJointID.Wrist, out var w) || !J(h, XRHandJointID.MiddleProximal, out var mp) ||
                !J(h, XRHandJointID.IndexProximal, out var ip) || !J(h, XRHandJointID.LittleProximal, out var lp) ||
                !J(h, XRHandJointID.MiddleTip, out var mt) || !J(h, XRHandJointID.RingTip, out var rt)) continue;
            pos = space.TransformPoint(palm);
            Vector3 along = space.TransformDirection(mp - w).normalized, thumbSide = space.TransformDirection(ip - lp).normalized;
            itemRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(along, thumbSide), thumbSide);   // held things stick out of the thumb side of your fist
            aim = side == 0 ? Vector3.Cross(along, Vector3.up) : Vector3.Cross(Vector3.up, along);
            if (aim.sqrMagnitude < .01f) aim = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
            aim.Normalize();
            float fist = (Vector3.Distance(mt, palm) + Vector3.Distance(rt, palm)) * .5f;
            pinch = J(h, XRHandJointID.ThumbTip, out var tt) && J(h, XRHandJointID.IndexTip, out var it) &&
                    Vector3.Distance(tt, it) < (pinching[side] ? pinchRelease : pinchStart);
            grip = fist < (gripping[side] ? .08f : .06f);                                       // make a fist to grab from a holster
            isHand[side] = true;
            return true;
        }
        var c = Controller(side);   // controllers (from the rig if it has them, otherwise straight from the headset)
        var dev = InputDevices.GetDeviceAtXRNode(side == 0 ? XRNode.LeftHand : XRNode.RightHand);
        bool gripButton = (side == 0 ? gripL : gripR).IsPressed() || dev.isValid && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool g) && g;
        if (c) { pos = c.position; itemRot = c.rotation; }
        else if (dev.isValid && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out var lp2) && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out var lr))
        { pos = space.TransformPoint(lp2); itemRot = space.rotation * lr; }
        else return false;
        aim = itemRot * Vector3.forward; itemRot *= Quaternion.Euler(controllerGrip);
        grip = gripButton;
        return true;
    }
    static bool J(XRHand h, XRHandJointID id, out Vector3 p) { p = default; if (!h.GetJoint(id).TryGetPose(out var pose)) return false; p = pose.position; return true; }
    Transform Controller(int side)
    {
        var m = origin ? origin.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager>(true) : null;
        var c = m ? (side == 0 ? m.leftController : m.rightController) : null;
        return c && c.activeInHierarchy ? c.transform : null;
    }
    static void Buzz(int side, float amp, float secs)
    {
        var d = InputDevices.GetDeviceAtXRNode(side == 0 ? XRNode.LeftHand : XRNode.RightHand);
        if (d.isValid) d.SendHapticImpulse(0, amp, secs);
    }

    void Draw(int slot, int side)   // take an item out of a holster into this hand
    {
        var item = ItemFor(slot); if (item == null) return;
        string kind = KindOf(item.id, item.name);
        if (kind == "bomb" && bombs <= 0) { Empty("bomb"); return; }
        PutAway();                                     // one thing out at a time: the other one goes back
        foreach (var l in loose) if (l.go && l.id == item.id) Destroy(l.go);
        loose.RemoveAll(l => !l.go || l.id == item.id);
        GiveGolemsBodies();
        held = Model(item.id, item.name); heldId = item.id; heldKind = kind; heldSide = side; heldSlot = slot;
        var rb = held.AddComponent<Rigidbody>(); rb.isKinematic = true;
        foreach (var c in held.GetComponentsInChildren<Collider>()) { c.isTrigger = false; IgnorePlayer(c); }
        handSword = kind == "sword" && isHand[side] && ShardArmy.Running;
        openTime = lostSwordTime = 0;
        bladeReady = false;
        if (kind == "sword" || kind == "torch")
        {
            var hit = held.AddComponent<ItemHit>();
            hit.damage = DamageOf(kind);
            hit.trackedSword = kind == "sword";
        }
        if (kind == "bow") bowString = held.transform.Find("String");
        Inventory.Select(Inventory.Items.IndexOf(item));
        Buzz(side, .6f, .08f); ShardlightHUD.PlayChime(7);
    }

    void Release(int side)   // let go: back in the holster if you're at it, otherwise it drops (or flies, if you threw it)
    {
        if (!held) { heldSide = -1; return; }
        EndDraw();
        var go = held; string id = heldId, kind = heldKind; int slot = heldSlot;
        held = null; heldId = heldKind = null; heldSide = heldSlot = -1;
        if (isHand[side] && AtHolster(go, slot)) { Destroy(go); Buzz(side, .4f, .05f); ShardlightHUD.PlayChime(7); return; }
        if (go.TryGetComponent<ItemHit>(out var hit)) hit.trackedSword = false;
        var rb = go.GetComponent<Rigidbody>(); rb.isKinematic = false; rb.linearVelocity = ThrowVelocity(side) * throwBoost;
        if (kind == "bomb") { bombs = Mathf.Max(0, bombs - 1); StartCoroutine(Fuse(go)); return; }   // thrown: the fuse is lit
        var grab = go.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();   // pick it back up like any object...
        grab.selectExited.AddListener(_ => { if (AtHolster(go, slot)) { Destroy(go); ShardlightHUD.PlayChime(7); } });   // ...or drop it at its holster
        loose.Add(new Loose { go = go, id = id, since = Time.time, grab = grab });
    }
    Vector3 ThrowVelocity(int side)   // the fastest the hand moved over the last ~0.1 s (you usually let go as the hand slows down)
    {
        Vector3 best = Vector3.zero; int now = trailAt[side];
        for (int i = 1; i < 7; i++)
        {
            int a = (now - i + 8) % 8, b = (now - i - 1 + 8) % 8;
            float dt = trailT[side, a] - trailT[side, b];
            if (dt <= 0f || Time.time - trailT[side, a] > .12f) continue;
            var v = (trail[side, a] - trail[side, b]) / dt;
            if (v.sqrMagnitude > best.sqrMagnitude) best = v;
        }
        return best;
    }
    bool AtHolster(GameObject go, int slot) => go && slot >= 0 && slot < holsters.Count && Vector3.Distance(go.transform.position, SlotPos(slot)) < reach * 1.4f * scale;
    void ReturnLooseItems()   // anything left lying around goes home after a while
    {
        for (int i = loose.Count - 1; i >= 0; i--)
        {
            var l = loose[i];
            if (!l.go) { loose.RemoveAt(i); continue; }
            if (l.grab && l.grab.isSelected) { l.since = Time.time; continue; }
            if (Time.time - l.since > returnAfter || l.go.transform.position.y < -50f) { Destroy(l.go); loose.RemoveAt(i); }
        }
    }
    void TriggerUse(int side)   // controllers: trigger also fires the bow / drinks a potion
    {
        var t = side == 0 ? trigL : trigR; if (!t.WasPressedThisFrame() || isHand[side]) return;
        if (heldKind == "potion") DrinkNow();
        else if (heldKind == "bow" && !drawing) Shoot(held.transform.position + bowAim[side] * .3f, bowAim[side]);
        else if (heldKind == "bomb")   // throw a lit bomb where the controller points; you keep the bomb bag
        {
            if (bombs <= 0) { Empty("bomb"); return; }
            bombs--;
            var b = Model(heldId, "bomb"); b.transform.SetPositionAndRotation(held.transform.position, held.transform.rotation);
            foreach (var c in b.GetComponentsInChildren<Collider>()) IgnorePlayer(c);
            b.AddComponent<Rigidbody>().linearVelocity = bowAim[side] * (12f * scale) + Vector3.up * (3f * scale);
            StartCoroutine(Fuse(b));
            Buzz(side, .5f, .08f);
        }
    }

    // ---- bow: grip near it with your free hand, pull back, let go. Further = faster. A short tug doesn't fire.
    bool drawing, drawPinch; int drawSide; float draw; Vector3 drawPoint; Transform bowString, drawRig, strA, strB, nocked;
    void StartDraw(int side, bool byPinch)
    {
        if (arrows <= 0) { Empty("bow"); return; }
        drawing = true; drawSide = side; drawPinch = byPinch;
        drawRig = new GameObject("Bow draw").transform;
        strA = Bit(new Color(.9f, .9f, .85f)); strB = Bit(new Color(.9f, .9f, .85f)); nocked = Bit(new Color(.42f, .28f, .16f));
        if (bowString) bowString.gameObject.SetActive(false);
        Buzz(side, .3f, .05f);
    }
    void PullString(Vector3 p)
    {
        if (!held) { EndDraw(); return; }
        Vector3 grip = held.transform.position;
        drawPoint = p;
        float before = draw;
        draw = Mathf.Clamp01((Vector3.Distance(p, grip) / scale - .1f) / .5f);
        if (Mathf.Floor(draw * 5f) > Mathf.Floor(before * 5f)) Buzz(drawSide, .1f + .3f * draw, .02f);   // the string creaks as it tightens
        Vector3 up = held.transform.up * .33f;
        Stretch(strA, grip + up, p, .004f); Stretch(strB, grip - up, p, .004f);
        Stretch(nocked, p, p + (grip - p).normalized * .65f, .015f);
    }
    void FireDraw()
    {
        if (held && draw > .15f) { var grip = held.transform.position; var dir = (grip - drawPoint).normalized; Shoot(grip + dir * .35f, dir, 12f + 30f * draw); Buzz(heldSide, .7f, .1f); }
        EndDraw();
    }
    Transform Bit(Color c) { var t = Part(drawRig.gameObject, PrimitiveType.Cube, Vector3.zero, Vector3.one * .01f, c); Destroy(t.GetComponent<Collider>()); return t; }
    static void Stretch(Transform t, Vector3 a, Vector3 b, float thick)
    {
        t.SetPositionAndRotation((a + b) * .5f, Quaternion.LookRotation(b - a + Vector3.forward * 1e-5f));
        t.localScale = new Vector3(thick, thick, Vector3.Distance(a, b));
    }
    void EndDraw()
    {
        if (drawRig) Destroy(drawRig.gameObject);
        if (bowString) bowString.gameObject.SetActive(true);
        drawing = false; draw = 0f;
    }

    // ---- the soft holster markers
    void Markers()
    {
        bool lookingDown = view.transform.forward.y < -.45f;
        for (int i = 0; i < markers.Count; i++)
        {
            var item = ItemFor(i);
            bool home = held && heldSlot == i;   // where the thing in your hand goes back
            float a = 0f; bool close = false;
            if (item != null)
            {
                Vector3 at = SlotPos(i);
                for (int s = 0; s < 2; s++)
                {
                    if (!hasHand[s] || s == heldSide && !home) continue;
                    float d = Vector3.Distance(handPos[s], at);
                    a = Mathf.Max(a, Mathf.InverseLerp(showWithin * scale, reach * scale, d));
                    close |= d < reach * scale * (home ? 1.4f : 1f);
                }
                if (lookingDown && holsters[i].atHip) a = Mathf.Max(a, .35f);
                if (held && heldSlot != i) a *= .5f;
                markers[i].position = SlotPos(i);
                markers[i].rotation = Quaternion.LookRotation(markers[i].position - head);
                marks[i].sprite = item.icon ? item.icon : Inventory.IconFor(item.id, item.name);
                labels[i].text = home ? "PUT BACK" : holsters[i].label.ToUpperInvariant();
            }
            var g = markers[i].GetComponent<CanvasGroup>(); g.alpha = Mathf.MoveTowards(g.alpha, a, Time.deltaTime * 6f);
            rings[i].color = close ? gold : new Color(.85f, .92f, 1f, .8f);
            markers[i].localScale = Vector3.one * Mathf.MoveTowards(markers[i].localScale.x, close ? 1.15f : 1f, Time.deltaTime * 3f);
        }
    }
    void ShowMarkers(bool on) { if (!on) foreach (var m in markers) if (m) m.GetComponent<CanvasGroup>().alpha = 0f; }

    // ---------------------------------------------------------------- desktop
    void UpdateDesktop()
    {
        var kb = Keyboard.current;
        if (desktopOpen && kb != null && kb.escapeKey.wasPressedThisFrame) desktopOpen = false;
        for (int i = 0; i < holsters.Count && i < 9; i++)
            if (kb != null && kb[Key.Digit1 + i].wasPressedThisFrame) Pick(i);
        var pad = Gamepad.current;
        if (pad != null) { if (pad.leftShoulder.wasPressedThisFrame) queuedScroll--; if (pad.rightShoulder.wasPressedThisFrame) queuedScroll++; }   // L1 / R1: previous / next
        if (queuedScroll != 0)   // wheel: next / previous filled slot
        {
            int dir = Math.Sign(queuedScroll); queuedScroll = 0;
            int from = held ? heldSlot : -1;
            for (int k = 1; k <= holsters.Count; k++)
            {
                int i = ((from + dir * k) % holsters.Count + holsters.Count) % holsters.Count;
                if (ItemFor(i) != null) { Pick(i, true); break; }
            }
        }
        if (ShardlightKeys.Down("Hold item")) { if (held) PutAway(); else TakeOut(); showUntil = Time.unscaledTime + 2f; }   // F / Triangle
        if (vr && heldSide >= 0)
        {
            // A tracked weapon belongs to the hand until released or replaced via a hotkey.
            aiming = ShardlightHUD.Aiming = false;
            Hotbar();
            return;
        }
        bool locked = Cursor.lockState == CursorLockMode.Locked;               // (the click that locks the cursor isn't a use)
        if ((locked && wasLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) || (pad != null && pad.rightTrigger.wasPressedThisFrame)) Use();   // click / R2
        bool aimHeld = (locked && Mouse.current != null && Mouse.current.rightButton.isPressed) || (pad != null && pad.leftTrigger.isPressed);                           // right mouse / L2
        bool wantAim = held && !busy && (heldKind == "bow" || heldKind == "bomb") && aimHeld;
        aiming = wantAim && ShardlightHUD.UseStamina(aimDrain * Time.deltaTime);   // drops when stamina runs out
        ShardlightHUD.Aiming = aiming;
        if (held && !busy) Pose();
        wasLocked = locked;
        Hotbar();
    }
    void Pick(int slot, bool keepOut = false)
    {
        showUntil = Time.unscaledTime + 2.5f;
        var item = ItemFor(slot);
        if (item == null) { ShardlightHUD.ShowHint("Nothing in slot " + (slot + 1) + " yet.", 1.5f); return; }
        if (held && heldId == item.id && !keepOut) { PutAway(); return; }   // same key again: put it away
        Inventory.Select(Inventory.Items.IndexOf(item)); TakeOut();
    }
    void TakeOut()   // desktop: held in view at your right hip
    {
        PutAway();
        var item = Inventory.SelectedItem;
        if (item == null || !view) return;
        GiveGolemsBodies();
        held = Model(item.id, item.name); heldId = item.id; heldKind = KindOf(item.id, item.name); heldSlot = SlotOf(heldKind); heldSide = -1;
        foreach (var c in held.GetComponentsInChildren<Collider>()) Destroy(c);
        held.transform.SetParent(view.transform, false);
        held.transform.localPosition = new Vector3(.28f, -.3f, .55f);
        held.transform.localRotation = Quaternion.Euler(60f, -15f, 0f);
        ShardlightHUD.PlayChime(7);
    }
    void PutAway() { handSword = bladeReady = false; EndDraw(); if (held) Destroy(held); held = null; heldId = heldKind = null; heldSide = heldSlot = -1; busy = false; }
    void Hotbar()
    {
        if (!barFade) return;
        if (vr)
        {
            if (!desktopOpen && Time.unscaledTime >= showUntil && barFade.alpha <= 0f) return;
            var bar = barFade.transform;
            bar.SetPositionAndRotation(view.transform.TransformPoint(0, -.32f, .85f), view.transform.rotation);
            bar.localScale = Vector3.one * (.00085f * scale / Mathf.Max(.0001f, ui.lossyScale.x));
        }
        barFade.alpha = Mathf.MoveTowards(barFade.alpha, desktopOpen || Time.unscaledTime < showUntil ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        for (int i = 0; i < cells.Count; i++)
        {
            var item = ItemFor(i);
            var icon = cells[i].transform.Find("Icon").GetComponent<Image>();
            icon.sprite = item == null ? null : item.icon ? item.icon : Inventory.IconFor(item.id, item.name);
            icon.enabled = icon.sprite; icon.color = new Color(1, 1, 1, item != null ? 1f : .2f);
            bool on = held && heldSlot == i;
            cells[i].color = on ? gold : item != null ? dark : new Color(dark.r, dark.g, dark.b, .45f);
            cells[i].rectTransform.localScale = Vector3.one * Mathf.MoveTowards(cells[i].rectTransform.localScale.x, on ? 1.1f : 1f, Time.unscaledDeltaTime * 2f);
        }
        var sel = held ? Inventory.Items.Find(x => x.id == heldId) : null;
        string hint = !ShardlightKeys.UsingGamepad ? "1-" + Mathf.Min(9, cells.Count) + "  CHOOSE     F  PUT AWAY     CLICK  USE"
                    : ShardlightKeys.PlayStation ? "L1 / R1  CHOOSE     TRIANGLE  PUT AWAY     R2  USE     L2  AIM" : "LB / RB  CHOOSE     Y  PUT AWAY     RT  USE     LT  AIM";
        barName.text = sel != null ? sel.name.ToUpperInvariant() : hint;
    }

    // ---------------------------------------------------------------- building the visuals
    void Build()
    {
        ui = Rect("Inventory UI", transform, Vector2.zero, new Vector2(10, 10));
        var canvas = ui.gameObject.AddComponent<Canvas>(); canvas.sortingOrder = 650;
        markers.Clear(); rings.Clear(); marks.Clear(); labels.Clear(); cells.Clear(); barFade = null;
        if (vr)   // small markers that appear at each holster
        {
            if (!overlay) { overlay = new Material(Shader.Find("UI/Default")); overlay.SetFloat("unity_GUIZTestMode", 8f); }   // visible even through your own hand
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = view;
            ui.localScale = Vector3.one * .001f;
            for (int i = 0; i < holsters.Count; i++)
            {
                var m = Rect("Holster " + holsters[i].label, ui, Vector2.zero, new Vector2(110, 110));
                m.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
                var ring = Image(m, Color.white); ring.sprite = Ring();
                var icon = Image(Rect("Icon", m, Vector2.zero, new Vector2(62, 62)), Color.white); icon.preserveAspect = true;
                var label = Text(m, new Vector2(0, -78), new Vector2(240, 30), 20, gold); label.characterSpacing = 4;
                markers.Add(m); rings.Add(ring); marks.Add(icon); labels.Add(label);
            }
            // controller item wheel: one circle per holster, clockwise from the top
            wheelRings.Clear(); wheelIcons.Clear(); wheelOpen = false;
            wheelRoot = Rect("Item Wheel", ui, Vector2.zero, new Vector2(460, 460));
            var back = Image(Rect("Backdrop", wheelRoot, Vector2.zero, new Vector2(460, 460)), new Color(dark.r, dark.g, dark.b, .7f)); back.sprite = Ring();
            for (int i = 0; i < holsters.Count; i++)
            {
                float a = i * 2f * Mathf.PI / holsters.Count;
                var cell = Rect("Slot " + holsters[i].label, wheelRoot, new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 160f, new Vector2(100, 100));
                var ring = Image(cell, Color.white); ring.sprite = Ring();
                var icon = Image(Rect("Icon", cell, Vector2.zero, new Vector2(60, 60)), Color.white); icon.preserveAspect = true;
                var label = Text(cell, new Vector2(0, -64), new Vector2(200, 26), 16, gold); label.characterSpacing = 3; label.text = holsters[i].label.ToUpperInvariant();
                wheelRings.Add(ring); wheelIcons.Add(icon);
            }
            wheelName = Text(wheelRoot, Vector2.zero, new Vector2(180, 60), 18, gold); wheelName.characterSpacing = 3;
            wheelRoot.gameObject.SetActive(false);
        }
        // Keep desktop shortcuts available while the XR hand UI remains active.
        {
            RectTransform bar = ui;
            if (vr)
            {
                bar = Rect("Keyboard hotbar", ui, Vector2.zero, new Vector2(900, 120));
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var sc = ui.gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            }
            barFade = bar.gameObject.AddComponent<CanvasGroup>(); barFade.alpha = 0f;
            if (vr) barFade.blocksRaycasts = false;
            int n = Mathf.Min(9, holsters.Count);
            for (int i = 0; i < n; i++)
            {
                var cell = Rect("Slot " + (i + 1), bar, new Vector2((i - (n - 1) / 2f) * 96f, vr ? 0 : -470), new Vector2(84, 84));
                cells.Add(Image(cell, dark));
                var icon = Image(Rect("Icon", cell, new Vector2(0, 2), new Vector2(60, 60)), Color.white); icon.preserveAspect = true;
                var num = Text(cell, new Vector2(-30, 30), new Vector2(24, 24), 16, gold); num.text = (i + 1).ToString();
            }
            barName = Text(bar, new Vector2(0, vr ? 68 : -402), new Vector2(900, 30), 18, gold); barName.characterSpacing = 4;
        }
    }
    static Sprite Ring()   // a thin soft circle
    {
        if (ringSprite) return ringSprite;
        const int n = 96; var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = (x + .5f) / n * 2 - 1, v = (y + .5f) / n * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - .88f) * 22f), fill = r < .88f ? .18f : 0f;
            tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Max(ring, fill)));
        }
        tex.Apply(); return ringSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }

    void OnDisable() { wheel?.Disable(); desktopOpen = false; reaching = false; CloseWheel(); }
    void OnEnable() { wheel?.Enable(); }
    void OnDestroy()
    {
        PutAway();
        foreach (var l in loose) if (l.go) Destroy(l.go);
        wheel?.Dispose(); wheelButton?.Dispose(); wheelStick?.Dispose(); gripL?.Dispose(); gripR?.Dispose(); trigL?.Dispose(); trigR?.Dispose();
        if (overlay) Destroy(overlay);
        if (Instance == this) Instance = null;
    }

    // ---------------------------------------------------------------- using items
    // Desktop: left click. VR: swing or throw it for real, drink by raising it to your mouth, pull the bow string.
    // Anything hit gets OnItemHit("sword"/"bomb"/...) so crates, levers etc. can react.
    void Use()
    {
        if (!held || busy) return;
        if (heldKind == "potion") StartCoroutine(Drink());
        else if (heldKind == "bomb")   // throw a copy; you keep the bomb bag
        {
            if (bombs <= 0) { Empty(); return; }
            bombs--;
            var b = Model(heldId, "bomb"); b.transform.SetPositionAndRotation(held.transform.position, held.transform.rotation);
            foreach (var c in b.GetComponentsInChildren<Collider>()) IgnorePlayer(c);
            b.AddComponent<Rigidbody>().linearVelocity = view.transform.forward * (aiming ? 16f : 12f) + Vector3.up * 3f;   // aimed throws go further
            StartCoroutine(Fuse(b));
        }
        else if (heldKind == "bow") Shoot(view.transform.position + view.transform.forward * .5f, Quaternion.Euler(UnityEngine.Random.insideUnitCircle * (aiming ? 0f : 4f)) * view.transform.forward);   // aimed = dead on, hip-fire = a little spread
        else if (ShardlightHUD.UseStamina(.12f)) StartCoroutine(Swing());   // swings cost stamina
    }
    IEnumerator Swing()
    {
        busy = true; var t = held.transform; var r0 = t.localRotation; bool hit = false;
        for (float u = 0; u < 1f && t; u += Time.deltaTime / .3f)
        {
            float s = Mathf.Sin(u * Mathf.PI);
            t.localRotation = r0 * Quaternion.Euler(50f * s, 0f, 70f * s);
            if (u > .4f && !hit) { hit = true; Blast(view.transform.position, view.transform.position + view.transform.forward * 1.2f, .8f, 3f, heldKind); }
            yield return null;
        }
        if (t) t.localRotation = r0;
        busy = false;
    }
    IEnumerator Drink()
    {
        busy = true; var t = held.transform; Vector3 p0 = t.localPosition; Quaternion r0 = t.localRotation;
        for (float u = 0; u < 1f && t; u += Time.deltaTime / .8f)
        {
            float s = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(u * 2f, 1f));
            t.localPosition = Vector3.Lerp(p0, new Vector3(0f, -.1f, .22f), s); t.localRotation = Quaternion.Slerp(r0, Quaternion.Euler(150f, 0f, 0f), s);
            yield return null;
        }
        if (t) DrinkNow();
        busy = false;
    }
    void DrinkNow() { ShardSfx.Eat(heldId ?? "potion"); string id = heldId; PutAway(); Consume(id); ShardlightHUD.Heal(.4f); ShardlightHUD.ShowHint("You feel {restored}.", 2f); }
    void Shoot(Vector3 pos, Vector3 dir, float speed = 35f) { if (arrows <= 0) { Empty(); return; } arrows--; Arrow(pos, dir, speed); Noise(pos, 5f); }   // the bow's twang
    /// Golems within radius of this spot hear it and turn toward the player (who made it), sharper for a while.
    public static void Noise(Vector3 at, float radius)
    {
        var cam = Camera.main; if (!cam) return;
        foreach (var g in FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None))
            if (g.isActiveAndEnabled && Vector3.Distance(g.transform.position, at) <= radius) g.SendMessage("HearNoise", cam.transform.position, SendMessageOptions.DontRequireReceiver);
    }
    void Empty(string kind = null)
    {
        ShardlightHUD.ShowHint((kind ?? heldKind) == "bow" ? "Out of {arrows}. Walk over your arrows to pick them back up."
            : "No {bombs} left. One comes back every " + Mathf.RoundToInt(bombRecharge) + "s.", 2.5f);
    }
    IEnumerator Fuse(GameObject b)
    {
        yield return new WaitForSeconds(2.5f);
        if (!b) yield break;
        Vector3 pos = b.transform.position; Destroy(b);
        Blast(pos, pos, 4f, 10f, "bomb");
        Noise(pos, 25f);   // everyone nearby hears that
        if (view)   // too close? it hurts you too
        {
            float d = Vector3.Distance(view.transform.position - Vector3.up * .8f, pos);
            if (d < 4f) ShardlightHUD.Damage(.4f * (1f - d / 4f * .7f));
        }
        AudioSource.PlayClipAtPoint(Boom(), pos);
        var fx = Part(new GameObject("Explosion"), PrimitiveType.Sphere, Vector3.zero, Vector3.zero, new Color(1f, .6f, .2f), true);
        fx.parent.position = pos; Destroy(fx.GetComponent<Collider>()); fx.gameObject.AddComponent<Light>().color = new Color(1f, .6f, .2f);
        for (float u = 0; u < 1f; u += Time.deltaTime / .35f) { fx.localScale = Vector3.one * 4f * u; yield return null; }
        Destroy(fx.parent.gameObject);
    }
    // Desktop held pose: at the hip, or raised to aim (bow up in front of you, bomb pulled back by the shoulder).
    void Pose()
    {
        aimBlend = Mathf.MoveTowards(aimBlend, aiming ? 1f : 0f, Time.deltaTime * 6f);
        float a = Mathf.SmoothStep(0f, 1f, aimBlend), t = Time.time;
        Vector3 hipPos = new Vector3(.28f, -.3f, .55f), aimPos = heldKind == "bow" ? new Vector3(.02f, -.1f, .45f) : new Vector3(.24f, -.06f, .32f);
        Quaternion hipRot = Quaternion.Euler(60f, -15f, 0f), aimRot = heldKind == "bow" ? Quaternion.Euler(0f, -90f, -8f) : Quaternion.Euler(20f, 0f, 0f);
        var sway = new Vector3(Mathf.Sin(t * 1.3f) * .004f, Mathf.Sin(t * 2.1f) * .003f, 0f) * a;   // breathing while you hold the aim
        held.transform.localPosition = Vector3.Lerp(hipPos, aimPos, a) + sway;
        held.transform.localRotation = Quaternion.Slerp(hipRot, aimRot, a);
    }

    void Arrow(Vector3 pos, Vector3 dir, float speed = 35f)
    {
        var a = Part(new GameObject("Arrow"), PrimitiveType.Cube, Vector3.zero, new Vector3(.02f, .02f, .6f), new Color(.42f, .28f, .16f)).parent;
        a.SetPositionAndRotation(pos, Quaternion.LookRotation(dir)); IgnorePlayer(a.GetComponentInChildren<Collider>());
        var rb = a.gameObject.AddComponent<Rigidbody>(); rb.mass = .1f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; rb.linearVelocity = dir * speed;
        var hit = a.gameObject.AddComponent<ItemHit>(); hit.damage = DamageOf("bow"); hit.minSpeed = 0f; hit.arrow = true;
        fired.Enqueue(a.gameObject); while (fired.Count > 30) { var old = fired.Dequeue(); if (old) Destroy(old); }   // keep at most 30 lying around
        ShardlightHUD.PlayChime(7);
    }
    void Blast(Vector3 from, Vector3 at, float radius, float force, string kind)   // push loose objects away and tell them they were hit
    {
        var seen = new HashSet<GameObject>(); bool sounded = false;
        foreach (var c in Physics.OverlapSphere(at, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (ShardlightHUD.IsPlayer(c) || !seen.Add(Damageable.Root(c))) continue;
            if (!sounded && !c.isTrigger) { sounded = true; ShardSfx.Hit(kind, c, c.ClosestPoint(at)); }   // sword vs arrow, stone vs wood vs metal
            if (c.attachedRigidbody && !c.attachedRigidbody.isKinematic) c.attachedRigidbody.AddExplosionForce(force, from, radius + 2f, .3f, ForceMode.Impulse);
            float falloff = kind == "bomb" ? 1f - Mathf.Clamp01(Vector3.Distance(c.ClosestPoint(at), at) / radius) * .7f : 1f;
            Damageable.Hit(c, DamageOf(kind) * falloff);
            c.SendMessageUpwards("OnItemHit", kind, SendMessageOptions.DontRequireReceiver);
        }
        foreach (var g in FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None))   // golems: by body shape, collider or not
        {
            if (!g.isActiveAndEnabled || seen.Contains(g.gameObject)) continue;
            var b = Damageable.Body(g.gameObject);
            float d = Vector3.Distance(b.ClosestPoint(at), at);
            if (d <= radius) { if (!sounded) { sounded = true; ShardSfx.Hit(kind, g.GetComponentInChildren<Collider>(), b.ClosestPoint(at)); } Damageable.HitObject(g.gameObject, DamageOf(kind) * (kind == "bomb" ? 1f - d / radius * .7f : 1f)); }
        }
    }
    // Golems often have no collider (the NavMeshAgent isn't one), so arrows and swings went straight through.
    // Give each one a capsule around its model; the player still walks through it.
    void GiveGolemsBodies()
    {
        var cc = view ? view.GetComponentInParent<CharacterController>() : null;
        foreach (var g in FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None))
        {
            bool solid = false; foreach (var c in g.GetComponentsInChildren<Collider>()) solid |= !c.isTrigger;   // trigger zones don't stop arrows
            if (solid) continue;
            var b = new Bounds(g.transform.position + Vector3.up, Vector3.one);
            foreach (var r in g.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            var cap = g.gameObject.AddComponent<CapsuleCollider>(); var s = g.transform.lossyScale;
            cap.center = g.transform.InverseTransformPoint(b.center);
            cap.height = b.size.y / Mathf.Max(.01f, s.y);
            cap.radius = Mathf.Min(b.extents.x, b.extents.z) * .7f / Mathf.Max(.01f, s.x);
            if (cc) Physics.IgnoreCollision(cap, cc);
        }
    }
    void IgnorePlayer(Collider c) { var cc = view.GetComponentInParent<CharacterController>(); if (c && cc) Physics.IgnoreCollision(c, cc); }
    static void Consume(string id)   // used up: remove from the satchel
    {
        int i = Inventory.SelectedIndex;
        Inventory.Items.RemoveAll(x => x.id == id);
        if (Inventory.Items.Count > 0) Inventory.Select(Mathf.Clamp(i, 0, Inventory.Items.Count - 1));
    }
    static AudioClip boom;
    static AudioClip Boom()   // short generated explosion thud
    {
        if (boom) return boom;
        const int rate = 22050; var d = new float[rate]; float y = 0f; var r = new System.Random(1);
        for (int i = 0; i < d.Length; i++) { y += ((float)r.NextDouble() * 2f - 1f - y) * .06f; d[i] = y * 3f * Mathf.Exp(-i / (rate * .18f)); }
        boom = AudioClip.Create("boom", d.Length, 1, rate, false); boom.SetData(d, 0); return boom;
    }
    static float DamageOf(string kind) => kind == "sword" ? 25f : kind == "bow" ? 35f : kind == "bomb" ? 60f : kind == "torch" ? 15f : 10f;

    // Real prefab if you assigned one, else a quick placeholder built from shapes (long axis = up, grip at 0).
    GameObject Model(string id, string name)
    {
        foreach (var m in itemModels) if (m.prefab && m.id == id) return Instantiate(m.prefab);
        var g = new GameObject(name);
        string k = KindOf(id, name);
        Color metal = new Color(.78f, .8f, .85f), wood = new Color(.42f, .28f, .16f), glow = new Color(.45f, .85f, 1f);
        if (k == "sword") { Part(g, PrimitiveType.Cube, new Vector3(0, .42f, 0), new Vector3(.05f, .66f, .012f), metal); Part(g, PrimitiveType.Cube, new Vector3(0, .08f, 0), new Vector3(.2f, .03f, .04f), gold); Part(g, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.035f, .07f, .035f), wood); }
        else if (k == "bow") { for (int i = -4; i <= 4; i++) { float y = i * .08f; Part(g, PrimitiveType.Cube, new Vector3(.12f * (1 - y * y / .1f), y, 0), new Vector3(.025f, .09f, .025f), wood).localRotation = Quaternion.Euler(0, 0, y * 120f); } Part(g, PrimitiveType.Cube, Vector3.zero, new Vector3(.004f, .66f, .004f), Color.white).name = "String"; }
        else if (k == "bomb") { Part(g, PrimitiveType.Sphere, Vector3.zero, Vector3.one * .16f, new Color(.12f, .12f, .14f)); Part(g, PrimitiveType.Cylinder, new Vector3(0, .1f, 0), new Vector3(.015f, .03f, .015f), wood); }
        else if (k == "torch") { Part(g, PrimitiveType.Cylinder, new Vector3(0, .1f, 0), new Vector3(.04f, .22f, .04f), wood); Part(g, PrimitiveType.Sphere, new Vector3(0, .36f, 0), Vector3.one * .09f, new Color(1f, .6f, .2f), true); g.transform.GetChild(1).gameObject.AddComponent<Light>().range = 4f; }
        else if (k == "key") { Part(g, PrimitiveType.Cube, new Vector3(0, .08f, 0), new Vector3(.015f, .16f, .015f), gold); Part(g, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.06f, .005f, .06f), gold).localRotation = Quaternion.Euler(90, 0, 0); Part(g, PrimitiveType.Cube, new Vector3(.02f, .15f, 0), new Vector3(.03f, .02f, .01f), gold); }
        else if (k == "potion") { Part(g, PrimitiveType.Sphere, Vector3.zero, Vector3.one * .1f, new Color(.85f, .15f, .2f), true); Part(g, PrimitiveType.Cylinder, new Vector3(0, .07f, 0), new Vector3(.03f, .025f, .03f), new Color(.8f, .9f, 1f)); }
        else Part(g, PrimitiveType.Cube, Vector3.zero, Vector3.one * .1f, glow, true).localRotation = Quaternion.Euler(45, 0, 45);   // rune / shard / anything else
        return g;
    }
    static Transform Part(GameObject parent, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, bool glow = false)
    {
        var t = GameObject.CreatePrimitive(type).transform;
        t.SetParent(parent.transform, false); t.localPosition = pos; t.localScale = scale;
        var shader = Shader.Find(glow ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        t.GetComponent<Renderer>().sharedMaterial = new Material(shader) { color = color };
        return t;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        return rect;
    }
    Image Image(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        if (vr && overlay) image.material = overlay;
        image.raycastTarget = false;
        return image;
    }
    TextMeshProUGUI Text(Transform parent, Vector2 pos, Vector2 size, float fontSize, Color color)
    {
        var label = Rect("Label", parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        if (ShardlightMenus.Instance && ShardlightMenus.Instance.font) label.font = ShardlightMenus.Instance.font;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.richText = false;
        if (vr) label.fontMaterial.SetFloat("unity_GUIZTestMode", 8f);
        return label;
    }
}