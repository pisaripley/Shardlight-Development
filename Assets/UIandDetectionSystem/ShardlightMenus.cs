using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;

/// Shardlight menus for VR + desktop: main menu, pause, settings, inventory, NPC dialogue, and the Interact prompt.
/// One per scene. Tick "Is Main Menu" in your title scene. Esc/P or left Menu button = pause. Desktop Tab/I = quick selector; VR = look at left wrist.
[DefaultExecutionOrder(-40)]
public class ShardlightMenus : MonoBehaviour
{
    enum Screen { None, Main, Pause, Settings, Dialogue, Controls, Keys, Access, Loading, EchoBriefing, Slots }
    enum SlotMode { Load, NewGame, Save }
    SlotMode slotMode;

    [Header("Scenes")]
    public bool isMainMenu;
    public string firstScene = "Forest", mainMenuScene = "MainMenu";
    [Header("Look")]
    public TMP_FontAsset font;
    public Color gold = new Color(.9f, .8f, .6f), panel = new Color(.06f, .07f, .09f, .94f), textColor = new Color(.9f, .91f, .93f);   // muted candle-gold on cool night: calm, serious
    [Header("VR")]
    public float vrDistance = 1.3f, vrScale = .0011f;
    [Tooltip("VR: if you turn away from an open menu, it glides back in front of you after this many seconds.")] public float vrRecenterAfter = .8f;
    [Header("Loading art")]
    [Tooltip("Pictures shown while a scene loads. Also loads every picture in Assets/Resources/LoadingArt automatically.")]
    public Sprite[] loadingArt;
    [Tooltip("Seconds each picture stays up (with a slow drift and a soft crossfade).")] [Range(10f, 15f)] public float artSeconds = 12f;
    [Header("Inventory testing")]
    [Tooltip("Add example inventory items in Editor Play Mode. Ignored in builds.")]
    public bool exampleInventoryInEditor = true;
    [Header("Interact")]
    public float interactRange = 2.5f;

    public static ShardlightMenus Instance { get; private set; }
    public static bool IsOpen => Instance && Instance.screen != Screen.None;
    /// Talking to someone: the world keeps running and you can walk away (which ends the conversation).
    public static bool InDialogue => Instance && Instance.screen == Screen.Dialogue;
    /// A menu that should stop the player moving (anything open except dialogue).
    public static bool BlocksPlayer => IsOpen && !InDialogue;
    [Tooltip("Walking this far (metres) from the person you're talking to ends the conversation.")] public float dialogueLeaveDistance = 3.5f;

    Screen screen, back;
    static Material overlay;   // VR: menus draw over walls, like the HUD
    bool vr;
    Canvas canvas;
    RectTransform root, page;
    TextMeshProUGUI prompt, dlgName, dlgText, footer;   // footer: button prompts, bottom right of menus
    RectTransform dlgChoices;
    InputAction pauseIn, invIn, interactIn, backIn;
    Behaviour desktopPlayer;
    WristInventory wristInventory;
    ShardlightAudio soundscape;   // Echo Trial (audio-only), from the team's update
    IInteractable focus;
    NPCDialogue npc; int line; float typed;
    // theme (shared by main menu, pause and loading): night backdrop, glowing shard emblem, drifting motes of light
    static Sprite diamond, glowDot, facet, ruinsSprite, beamSprite, sideShade, bottomShade;
    // menu items: text only, lit by light (no boxes). Animated in AnimateTheme.
    class Item { public Button b; public TextMeshProUGUI t; public Image line, l, r, bg; public bool lit; public float k; public float baseSpacing; }
    readonly List<Item> items = new List<Item>();
    InputAction navStick, navRight, navSubmit; bool stickHeld; float awayTime;   // VR: thumbstick + A/trigger navigation, menu follows you back
    Image artA, artB; TextMeshProUGUI artTitle; Image loadShard;      // loading slideshow
    class Glass { public RectTransform rt; public Image img, glint; public float speed, spin, tumble, phase, depth; }
    readonly List<Glass> glass = new List<Glass>(); static Sprite[] glassSprites; static Sprite glintSprite;
    readonly List<RectTransform> motes = new List<RectTransform>(); Image emblemHalo;
    string waiting; TextMeshProUGUI waitingLabel;   // controls rebinding
    static bool Sub(Screen x) => x == Screen.Settings || x == Screen.Controls || x == Screen.Keys || x == Screen.Access;
    static readonly string[] Tips =
    {
        "Golems see in a cone. Watch the cones on your radar and stay out of them.",
        "Night, fog and rain shorten how far golems can see.",
        "Pray in a hidden corner: it calms the ruins and shows the way to the nearest shard.",
        "A hurt golem can't grab you for a few seconds.",
        "Arrows and thrown things make noise. Golems will turn toward where they came from.",
        "Climbing uses stamina. Rest before a long climb.",
    };

    // ---------------------------------------------------------------- setup
    void Awake() { if (Instance && Instance != this) { enabled = false; return; } Instance = this; }
    void OnDestroy() { pauseIn?.Dispose(); invIn?.Dispose(); interactIn?.Dispose(); navStick?.Dispose(); navRight?.Dispose(); navSubmit?.Dispose(); if (Instance == this) { Instance = null; Time.timeScale = 1f; } }

    void Start()
    {
        vr = Project.Forest.PlayerRuntimeMode.VRActive;
        pauseIn = Action("<Keyboard>/escape", "<Keyboard>/p", "<Gamepad>/start", "<XRController>{LeftHand}/menuButton");
        invIn = Action("<Gamepad>/select");
        backIn = Action("<Gamepad>/buttonEast");   // Circle / B: back out of menus (still Pray during play)
        interactIn = Action("<Gamepad>/buttonWest", "<XRController>{RightHand}/triggerButton");
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (b.GetType().Name == "DesktopForestPlayer") desktopPlayer = b;

        var events = FindFirstObjectByType<EventSystem>();
        if (!events) events = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
        if (vr)
        {
            foreach (var module in events.GetComponents<InputSystemUIInputModule>()) module.enabled = false;
            if (!events.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>())
                events.gameObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>();
        }
        else if (!events.GetComponent<InputSystemUIInputModule>())
            events.gameObject.AddComponent<InputSystemUIInputModule>();

        var go = new GameObject("Menu Canvas", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        root = (RectTransform)go.transform;
        go.layer = 5;   // UI layer: everything built under it inherits it
        if (vr)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            overlay = new Material(Shader.Find("UI/Default")); overlay.SetFloat("unity_GUIZTestMode", 8f);
            // VR: a wide, room-sized view (about 115 degrees at 2.4 m), not a small screen in front of your face.
            // More canvas = everything spreads out; the farther, larger scale keeps text bigger to the eye than before.
            // About 75 x 50 degrees at 2.4 m: fills the comfortable middle of the view, all of it readable without turning.
            vrDistance = 2.4f; vrScale = .0019f;
            root.sizeDelta = new Vector2(2000, 1150); root.localScale = Vector3.one * vrScale * (Camera.main ? Mathf.Abs(Camera.main.transform.lossyScale.x) : 1f) / Mathf.Max(.001f, Mathf.Abs(transform.lossyScale.x));   // the UI object itself may be scaled (x4 in the Prologue)
            var tracked = Type.GetType("UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster, Unity.XR.Interaction.Toolkit");
            canvas.worldCamera = Camera.main;
            go.AddComponent<GraphicRaycaster>(); // Mouse on the same world-space menu.
            if (tracked != null) go.AddComponent(tracked);          // lets controller rays click the buttons
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 600;
            var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = .5f;
            go.AddComponent<GraphicRaycaster>();
            prompt = Label(root, "", 28, textColor, TextAlignmentOptions.Center, FontStyles.Bold);   // "[E] Talk to Tomas" under the crosshair
            Place(prompt.rectTransform, new Vector2(0, -78), new Vector2(900, 50));
            prompt.outlineWidth = .22f; prompt.outlineColor = new Color32(0, 0, 0, 230);
        }
        if (!isMainMenu)
        {
            wristInventory = GetComponent<WristInventory>();
            if (!wristInventory) wristInventory = gameObject.AddComponent<WristInventory>();
            wristInventory.exampleItemsInEditor = exampleInventoryInEditor;
            if (!FindFirstObjectByType<Project.HandTracking.LeftTeleportAim>())
            {
                var teleport = gameObject.AddComponent<Project.HandTracking.LeftTeleportAim>();
                teleport.controllerTeleport = false; // Existing XRI controller teleport remains in charge.
            }
            if (!GetComponent<VRLocomotion>()) gameObject.AddComponent<VRLocomotion>();   // VR: left stick walks, click it to sprint
        }
        soundscape = gameObject.AddComponent<ShardlightAudio>();
        ApplySettings();
        Show(isMainMenu ? Screen.Main : Screen.None);
    }

    string FooterText()
    {
        string g = "<color=#" + ColorUtility.ToHtmlStringRGB(gold) + ">", e = "</color>", gap = "      ";
        bool atTop = screen == Screen.Main;                                  // nothing to go back to on the title screen
        string backWord = screen == Screen.Pause ? "Resume" : "Back";
        if (vr && QuestHands.Tracked) return "Look at a button  •  Right thumb + middle to select" + (atTop ? "" : "  •  Hold right thumb + ring to go back");
        if (vr) return g + "Trigger" + e + "  Select" + (atTop ? "" : gap + g + "Menu" + e + "  " + backWord);
        if (ShardlightKeys.UsingGamepad)
        {
            bool ps = ShardlightKeys.PlayStation;
            return g + "D-pad" + e + "  Move" + gap + g + (ps ? "Cross" : "A") + e + "  Select" + (atTop ? "" : gap + g + (ps ? "Circle" : "B") + e + "  " + backWord);
        }
        return g + "Click / Enter" + e + "  Select" + (atTop ? "" : gap + g + "Esc" + e + "  " + backWord);
    }

    static InputAction Action(params string[] bindings)
    {
        var a = new InputAction(type: InputActionType.Button);
        foreach (var b in bindings) a.AddBinding(b);
        a.Enable();
        return a;
    }

    // ---------------------------------------------------------------- per frame
    void Update()
    {
        AnimateTheme();
        if (vr && ShardlightHUD.SafetyOpen) return;
        bool handBack = vr && QuestHands.Back;
        bool handSelect = vr && QuestHands.Select;
        if (ShardlightCredits.Playing || ShardlightFail.Showing) return;   // the credits handle their own input (hold Esc / B to skip)
        if (soundscape && soundscape.InTrial)   // Echo Trial running: it handles its own input
        {
            if (soundscape.Tick(handBack || pauseIn.WasPressedThisFrame(), handSelect || interactIn.WasPressedThisFrame() || ShardlightKeys.Down("Interact"))) Show(Screen.Pause);
            return;
        }
        if (footer) footer.text = FooterText();   // follows whichever device you last touched
        if (waiting != null) { CaptureKey(); return; }
        if (vr && screen != Screen.None && VrMenu()) return;
        bool satchelOpen = wristInventory && wristInventory.DesktopOpen;
        bool padBack = backIn.WasPressedThisFrame() && (satchelOpen || (screen != Screen.None && screen != Screen.Main && screen != Screen.Dialogue && screen != Screen.Loading));
        if (screen == Screen.Dialogue && (handBack || pauseIn.WasPressedThisFrame() || backIn.WasPressedThisFrame())) { EndDialogue(); return; }   // Esc / Start / Menu / B: stop talking
        if (handBack || pauseIn.WasPressedThisFrame() || padBack)
        {
            if (satchelOpen) { wristInventory.ToggleDesktop(); return; }
            if (screen == Screen.None) Show(Screen.Pause);
            else if (screen == Screen.Keys) Show(Screen.Controls);
            else if (screen == Screen.Access) Show(Screen.Settings);
            else if (screen == Screen.EchoBriefing) Show(Screen.Pause);
            else if (Sub(screen)) Show(back);
            else if (screen == Screen.Pause) Show(Screen.None);
        }
        else if ((invIn.WasPressedThisFrame() || ShardlightKeys.Down("Inventory")) && wristInventory && screen == Screen.None)
            wristInventory.ToggleDesktop();
        else if (ShardlightKeys.Down("Controls") && (screen == Screen.None || screen == Screen.Controls))
            Show(screen == Screen.Controls ? Screen.None : Screen.Controls);   // H: controls on/off

        if (screen == Screen.Dialogue) { Dialogue(); return; }
        if (screen != Screen.None) return;

        // what's the player looking at / standing next to?
        var cam = Camera.main ? Camera.main.transform : null;
        IInteractable found = null;
        if (cam)
        {
            if (!vr && Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, interactRange, ~0, QueryTriggerInteraction.Collide))
                found = hit.collider.GetComponentInParent<IInteractable>();
            else if (vr)
            {
                float best = float.MaxValue;
                // Let the player see and select all four runes from the objective marker.
                // Other interactions retain their normal range.
                foreach (var c in Physics.OverlapSphere(cam.position, Mathf.Max(4.5f, interactRange), ~0, QueryTriggerInteraction.Collide))
                {
                    var i = c.GetComponentInParent<IInteractable>(); if (i == null) continue;
                    bool rune = i is RuneStone;
                    if (!rune && (c.ClosestPoint(cam.position) - cam.position).sqrMagnitude > interactRange * interactRange) continue;
                    Vector3 to = c.bounds.center - cam.position;
                    float ang = Vector3.Angle(cam.forward, to), score = to.magnitude * (1f + ang / 20f);   // what you're facing wins over what's merely closest
                    if (rune && ang < 10f) score = ang * .01f;
                    if (ang < (rune ? 16f : 50f) && score < best) { best = score; found = i; }
                }
            }
        }
        if (found != focus && found != null) Narrator.Say((vr ? "Pinch right thumb and middle finger or pull the trigger to " : "Press " + ShardlightKeys.Name("Interact") + " to ") + found.Prompt.ToLower());
        focus = found;
        // VR: the prompt floats above the thing itself (ShardlightContextHints draws its own, richer one for ShardlightInteractables)
        if (vr && focus is Component fc && !(focus is ShardlightInteractable)) VRWorldPrompt.Show(fc, (QuestHands.Tracked ? "{Right middle pinch}   " : "{Trigger}   ") + focus.Prompt);
        if (prompt) prompt.text = focus != null ? "<color=#" + ColorUtility.ToHtmlStringRGB(gold) + ">[" + ShardlightKeys.Name("Interact") + "]</color>  " + focus.Prompt : "";
        if (focus != null && (handSelect || interactIn.WasPressedThisFrame() || ShardlightKeys.Down("Interact"))) { ShardlightHUD.PlayChime(7); focus.Interact(); }
    }

    // VR: thumbstick up/down moves between options, A chooses (the laser and trigger work too).
    // If you turn away from an open menu, it glides back in front of you.
    bool keyboardSelection;
    bool VrMenu()
    {
        if (navStick == null)
        {
            navStick = new InputAction("Menu stick", InputActionType.PassThrough, "<XRController>{RightHand}/{Primary2DAxis}"); navStick.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}"); navStick.Enable();
            navSubmit = new InputAction("Menu choose", InputActionType.Button, "<XRController>{RightHand}/{PrimaryButton}"); navSubmit.Enable();
            navRight = new InputAction("Reply stick", InputActionType.PassThrough, "<XRController>{RightHand}/{Primary2DAxis}"); navRight.Enable();   // dialogue: left stick walks, right stick picks a reply
        }
        // (dialogue too: A continues, or picks the highlighted choice; left/right or up/down moves between choices)
        items.RemoveAll(x => !x.b);   // dialogue lines replace their buttons
        if (screen != Screen.Loading && items.Count > 0 && EventSystem.current)
        {
            var s = (screen == Screen.Dialogue ? navRight : navStick).ReadValue<Vector2>();
            float y = screen == Screen.Dialogue && Mathf.Abs(s.x) > Mathf.Abs(s.y) ? -s.x : s.y;   // dialogue choices sit in a row
            int at = items.FindIndex(x => x.b.gameObject == EventSystem.current.currentSelectedGameObject);
            // Gaze targets the actual world-space button. Do not confirm a stale selection.
            int lookedAt = -1;
            if (QuestHands.Select || Mathf.Abs(y) > .7f) keyboardSelection = false;
            if (!keyboardSelection && QuestHands.Tracked && Camera.main)
            {
                var cam = Camera.main.transform;
                var ray = new Ray(cam.position, cam.forward);
                for (int i = 0; i < items.Count; ++i)
                {
                    var button = items[i].b;
                    if (!button.isActiveAndEnabled || !button.IsInteractable()) continue;
                    var rect = (RectTransform)button.transform;
                    if (new Plane(rect.forward, rect.position).Raycast(ray, out var distance) &&
                        rect.rect.Contains(rect.InverseTransformPoint(ray.GetPoint(distance))))
                    {
                        lookedAt = i;
                        if (at != i) EventSystem.current.SetSelectedGameObject(button.gameObject);
                        break;
                    }
                }
            }
            var keys = Keyboard.current;
            if (keys != null)
            {
                bool previous = keys.upArrowKey.wasPressedThisFrame || keys.leftArrowKey.wasPressedThisFrame;
                bool nextKey = keys.downArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame;
                if (previous || nextKey)
                {
                    keyboardSelection = true;
                    int index = at < 0 ? 0 : (at + (previous ? -1 : 1) + items.Count) % items.Count;
                    EventSystem.current.SetSelectedGameObject(items[index].b.gameObject);
                    return true;
                }
                if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
                {
                    var button = items[at < 0 ? 0 : at].b;
                    if (button.isActiveAndEnabled && button.IsInteractable()) button.onClick.Invoke();
                    return true;
                }
            }
            if (Mathf.Abs(y) > .7f && !stickHeld)
            {
                stickHeld = true;
                int next = at < 0 ? 0 : Mathf.Clamp(at + (y < 0 ? 1 : -1), 0, items.Count - 1);
                EventSystem.current.SetSelectedGameObject(items[next].b.gameObject);
            }
            else if (Mathf.Abs(y) < .3f) stickHeld = false;
            // right trigger also continues a line with no choices (with choices, point and pull, or use A)
            bool noChoices = screen == Screen.Dialogue && npc != null && (npc.lines[line].choices == null || npc.lines[line].choices.Length == 0);
            bool press = navSubmit.WasPressedThisFrame() || (noChoices && interactIn.WasPressedThisFrame());
            if (QuestHands.Select && (lookedAt >= 0 || noChoices))
            {
                if (noChoices) Advance(); else items[lookedAt].b.onClick.Invoke();
                return true;
            }
            if (press) { if (at < 0) at = 0; items[at].b.onClick.Invoke(); return true; }
        }
        return false;
    }

    // ---------------------------------------------------------------- screens
    void Show(Screen s)
    {
        if (Sub(s)) back = Sub(screen) ? back : screen;
        keyboardSelection = false;
        screen = s;
        if (s == Screen.Main || s == Screen.Loading) ShardlightMenuMusic.Set(ShardlightMenuMusic.Mode.Main);   // menu music (Resources/Music)
        else if (s == Screen.Pause) ShardlightMenuMusic.Set(ShardlightMenuMusic.Mode.Pause);                    // same tune, softer and muffled
        else if (s == Screen.None || s == Screen.Dialogue || s == Screen.EchoBriefing) ShardlightMenuMusic.Set(ShardlightMenuMusic.Mode.Off);
                                                                                                                 // (Settings/Controls keep whatever was playing)
        if (page) Destroy(page.gameObject);
        motes.Clear(); emblemHalo = null; items.Clear(); glass.Clear(); artA = artB = loadShard = null; artTitle = null;
        bool open = s != Screen.None;
        bool blocks = open && s != Screen.Dialogue;                            // dialogue doesn't pause the world or stop you moving
        Time.timeScale = blocks ? 0f : 1f;                                     // world pauses behind menus
        if (desktopPlayer) desktopPlayer.enabled = !blocks;                    // frees the mouse for clicking
        if (prompt) prompt.gameObject.SetActive(!open);
        if (!open) return;
        if (vr && Camera.main)                                                 // VR: menu appears in front of you and stays put (comfortable)
        {
            var cam = Camera.main.transform;
            var flat = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            if (flat.sqrMagnitude < .01f) flat = Vector3.forward;
            float scale = Mathf.Max(.001f, Mathf.Abs(cam.lossyScale.x));
            root.SetPositionAndRotation(cam.position + flat * vrDistance * scale + Vector3.down * (.1f * scale), Quaternion.LookRotation(flat));
        }

        page = Rect("Page", root);
        page.anchorMin = Vector2.zero; page.anchorMax = Vector2.one; page.offsetMin = page.offsetMax = Vector2.zero;
        if (s == Screen.Main) GlassBackdrop();                                 // night sky with shards of glass slowly falling, catching the light
        else if (s == Screen.Pause) SideBackdrop();                            // dark on the left, the paused world visible on the right
        else if (s != Screen.Dialogue && s != Screen.Loading) Backdrop(vr ? .9f : .8f, false, false);

        footer = null;
        if (s != Screen.Dialogue && s != Screen.Loading && s != Screen.EchoBriefing)
        {   // bottom right: what the buttons do here (switches between keyboard / PlayStation / Xbox / Quest as you use them)
            footer = Label(page, FooterText(), 25, textColor, TextAlignmentOptions.BottomRight, FontStyles.Bold);
            var fr = footer.rectTransform; fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(1f, 0f);
            fr.anchoredPosition = new Vector2(-56f, 44f); fr.sizeDelta = new Vector2(900f, 60f);
            footer.outlineWidth = .2f; footer.outlineColor = new Color32(0, 0, 0, 220); footer.characterSpacing = 2f;
        }

        switch (s)
        {
            case Screen.Main:
                Title(page, "SHARD", "Bring back the light of Veyra", new Vector2(0, 230), 64);
                var m = List(page, new Vector2(0, 130), 520, true);
                if (Story.HasSave) Button(m, "Continue", Story.Continue);   // back to the last-used slot's chapter / checkpoint
                if (Story.AnySave) Button(m, "Load Game", () => { slotMode = SlotMode.Load; Show(Screen.Slots); });
                Button(m, Story.AnySave ? "New Game" : "Begin", () => { if (!Story.AnySave) { Story.Slot = 1; Story.NewGame(); } else { slotMode = SlotMode.NewGame; Show(Screen.Slots); } });
                Button(m, "Settings", () => Show(Screen.Settings));
                Button(m, "Controls", () => Show(Screen.Controls));
                Button(m, "Credits", () => ShardlightCredits.Play(() => Show(Screen.Main), () => Show(Screen.None)));   // menu stays underneath until the credits cover it, and is back before they fade
                Button(m, "Quit", Quit);
                int saved = Story.ShardCount(Story.Slot);
                Sockets(page, new Vector2(0, -455), Mathf.Min(saved, 3), saved + " of 3 shards restored");
                break;
            case Screen.Slots:
            {
                string heading = slotMode == SlotMode.Load ? "LOAD GAME" : slotMode == SlotMode.Save ? "SAVE GAME" : "NEW GAME";
                string sub = slotMode == SlotMode.NewGame ? "Choose a slot. A used slot will be overwritten." : slotMode == SlotMode.Save ? "Saves where you stand, with your shards and story so far." : "Pick up where you left off.";
                Title(page, heading, sub, new Vector2(0, 170), 52);
                var sl = List(page, new Vector2(0, 40), 760, true);
                for (int i = 1; i <= Story.Slots; i++)
                {
                    int slot = i; bool used = Story.SlotUsed(slot);
                    if (slotMode == SlotMode.Load && !used) continue;
                    var row = Button(sl, "Slot " + slot + (slot == Story.Slot && used ? "  \u2022  last played" : ""), () =>
                    {
                        Story.Slot = slot;
                        if (slotMode == SlotMode.Load) Story.Continue();
                        else if (slotMode == SlotMode.NewGame) Story.NewGame();
                        else { bool ok = Story.SaveGame(); Show(Screen.Pause); ShardlightHUD.ShowHint(ok ? "Game saved to slot " + slot + "." : "Can't save here.", 3f); }
                    });
                    SlotDetails((RectTransform)row.transform, slot, used);
                }
                Button(sl, "Back", () => Show(isMainMenu ? Screen.Main : Screen.Pause));
                break;
            }
            case Screen.Pause:
                int ch = Story.Chapter;
                string where = ch >= 0 ? "Chapter " + (ch + 1) + "  \u00b7  " + Story.Titles[Mathf.Min(ch, Story.Titles.Length - 1)].ToLowerInvariant() : SceneManager.GetActiveScene().name;
                float cx = vr ? -380f : -560f;   // the menu runs down the left; the paused world stays visible on the right
                var head = Rect("Heading", page, new Vector2(cx, 330), new Vector2(560, 120));
                var em = Img(Rect("Emblem", head, new Vector2(-240, 0), new Vector2(44, 76)), Color.white); em.sprite = Facet(); em.raycastTarget = false;
                var ph = Label(head, "PAUSED", 46, gold, TextAlignmentOptions.Left, FontStyles.Bold); ph.characterSpacing = 16; Place(ph.rectTransform, new Vector2(40, 18), new Vector2(480, 56));
                var pw = Label(head, Cap(where), 20, textColor * .8f, TextAlignmentOptions.Left); Place(pw.rectTransform, new Vector2(40, -28), new Vector2(480, 30));
                Place(Img(Rect("Rule", page), new Color(gold.r, gold.g, gold.b, .35f)).rectTransform, new Vector2(cx, 258), new Vector2(560, 2));
                var obj = CurrentObjective();
                if (obj != null)
                {
                    var oh = Label(page, "CURRENT OBJECTIVE", 14, textColor * .55f, TextAlignmentOptions.Left); oh.characterSpacing = 6; Place(oh.rectTransform, new Vector2(cx, 225), new Vector2(560, 24));
                    var ot = Label(page, obj, 22, textColor, TextAlignmentOptions.Left); Place(ot.rectTransform, new Vector2(cx, 188), new Vector2(560, 56));
                }
                var p = List(page, new Vector2(cx + 20f, 135), 520, false);
                Button(p, "Resume", () => Show(Screen.None));
                Button(p, "Satchel", () => { Show(Screen.None); if (vr) ShardlightHUD.ShowHint("Your gear is on your body: {bow} over your right shoulder, {sword} left hip, {torch} right hip, {bombs} and {potions} on your belt, {keys} in your chest pouch. Reach and squeeze grip.", 6f); else wristInventory.ToggleDesktop(); });
                Button(p, "Map", () => { Show(Screen.None); ShardMap.Show(true); });
                if (Story.Chapter >= 0) Button(p, "Save Game", () => { slotMode = SlotMode.Save; Show(Screen.Slots); });
                Button(p, "Settings", () => Show(Screen.Settings));
                Button(p, "Controls", () => Show(Screen.Controls));
                Button(p, "Echo Trial", () => Show(Screen.EchoBriefing));
                Button(p, "Restart from Checkpoint", () => { Show(Screen.None); Story.Respawn(); });
                Button(p, "Main Menu", () => Load(mainMenuScene, "LEAVING THE RUINS"));
                Sockets(page, new Vector2(cx - 180f, -372), Mathf.Min(ShardlightHUD.ShardsCollected, 3), "Shards");
                break;
            case Screen.EchoBriefing:
                var trial = Panel(Vector2.zero, new Vector2(760, 690), "ECHO TRIAL", "Tune three relays to restore the light");
                var instructions = Label(trial,
                    "Stand or sit still. Move with the controls and follow the pings.\n" +
                    "Face each sound and approach until you hear two equal notes.\n" +
                    "Interact to tune the relay. Three tuned relays restore sight.\n\n" +
                    (vr ? "Move with the left stick or hold left pinch to move forward.\n" +
                          "Turn your head. Tune with right trigger or right pinch.\n" +
                          "Exit with the pause button or hold both pinches for one second."
                        : "Move with WASD or left stick. Turn with mouse or right stick.\n" +
                          "Tune with " + ShardlightKeys.Name("Interact") + " or gamepad X. Exit with Esc or Start."),
                    26, textColor, TextAlignmentOptions.Center);
                instructions.gameObject.AddComponent<LayoutElement>().preferredHeight = 235;
                var trialStatus = Label(trial, "", 24, gold, TextAlignmentOptions.Center);
                trialStatus.gameObject.AddComponent<LayoutElement>().preferredHeight = 36;
                Button(trial, "Begin Echo Trial", () =>
                {
                    if (!soundscape.Begin(vr)) trialStatus.text = "Turn up Volume in Settings before starting.";
                });
                Button(trial, "Back", () => Show(Screen.Pause));
                break;
            case Screen.Controls:
                var ct = Panel(Vector2.zero, new Vector2(vr ? 1240 : 900, vr ? 820 : 700), "CONTROLS", vr ? "Switches by itself: put the controllers down to use your hands" : "Keyboard and mouse");
                if (vr)
                {
                    var cols = Rect("Columns", ct, Vector2.zero, new Vector2(1140, 560));
                    cols.gameObject.AddComponent<LayoutElement>().preferredHeight = 560;
                    var row = cols.gameObject.AddComponent<HorizontalLayoutGroup>(); row.spacing = 40; row.childControlWidth = row.childControlHeight = true; row.childForceExpandWidth = true;
                    Label(cols, Keys("CONTROLLERS",
                        "Walk", "Left stick (where you look)", "Sprint", "Click left stick (uses stamina)", "Turn", "Right stick left / right", "Teleport", "Push right stick forward, aim, let go",
                        "Climb", "Squeeze grip on a wall and pull", "Items", "Hold " + ShardlightKeys.VRName("Inventory") + ", tilt left stick, let go", "Put away", "Pick the same item again",
                        "Use", "Trigger: shoot, throw a bomb, drink", "Bow", "Or grip the string with your other hand, pull, let go", "Throw / drop", "Squeeze grip, let go mid-swing", "Melee", "Just swing the controller", "Pray", "Hold " + ShardlightKeys.VRName("Pray"), "Interact", "Right trigger", "Menu", "Left menu button"), 19, textColor, TextAlignmentOptions.TopLeft);
                    Label(cols, Keys("HANDS",
                        "Walk", "Hold left thumb to middle, look ahead", "Turn", "Turn your body", "Select", "Look and pinch right thumb + middle",
                        "Items", "Make a fist at a holster", "Put away", "Let go at the same spot", "Bow", "Pinch near it with your other hand, pull back, let go",
                        "Pause", "Hold right thumb + ring", "Start", "Hold right thumb + middle"), 19, textColor, TextAlignmentOptions.TopLeft);
                }
                else if (ShardlightKeys.UsingGamepad)   // playing on a controller: show its buttons
                {
                    bool ps = ShardlightKeys.PlayStation;
                    Label(ct, Keys(null,
                        "Move", "Left stick", "Look", "Right stick", "Sprint", (ps ? "L3" : "LS") + " (press to toggle, uses stamina)", "Jump", ps ? "Cross" : "A",
                        "Items", ps ? "L1 / R1 (Create keeps the bar up)" : "LB / RB (View keeps the bar up)", "Put away", ps ? "Triangle" : "Y",
                        "Use", (ps ? "R2" : "RT") + ": swing, shoot, throw, drink", "Aim", (ps ? "L2" : "LT") + " (bow and bombs)",
                        "Pray", (ps ? "Hold Circle" : "Hold B"), "Interact", ps ? "Square" : "X", "Pause", ps ? "Options" : "Menu", "Menus", "D-pad or stick, " + (ps ? "Cross to choose, Circle back" : "A to choose, B back"),
                        "Controls", ps ? "Touchpad" : "-"), 21, textColor, TextAlignmentOptions.TopLeft);
                }
                else
                    Label(ct, Keys(null,
                        "Move", "W A S D", "Look", "Mouse", "Sprint", ShardlightKeys.Name("Sprint") + " (uses stamina)", "Jump", ShardlightKeys.Name("Jump"),
                        "Climb", "Walk into a wall and hold W; " + ShardlightKeys.Name("Jump") + " leaps, S climbs down",
                        "Items", "1-6 or mouse wheel (" + ShardlightKeys.Name("Inventory") + " keeps the bar up)", "Put away", ShardlightKeys.Name("Hold item") + " or the same number", "Use", "Left click: swing, shoot, throw, drink", "Aim", "Right click (bow and bombs)",
                        "Pray", ShardlightKeys.Name("Pray") + " (move to stand)", "Interact", ShardlightKeys.Name("Interact"), "Pause", "Esc or P" + (UnityEngine.InputSystem.Gamepad.current != null ? (ShardlightKeys.PlayStation ? " (Options on the controller)" : " (Menu on the controller)") : ""), "Controls", ShardlightKeys.Name("Controls")), 21, textColor, TextAlignmentOptions.TopLeft);
                Button(ct, "Customize controls", () => Show(Screen.Keys));
                Button(ct, "Back", () => Show(back));
                break;
            case Screen.Keys:
                var kp = Panel(Vector2.zero, new Vector2(700, vr ? 560 : 820), "CUSTOMIZE", vr ? "Click an action to choose its controller button" : "Click an action, then press its new key");
                if (vr)
                    foreach (var a in ShardlightKeys.VRActions)
                    {
                        string act = a.name; Button vb = null;
                        vb = Button(kp, act.ToUpperInvariant() + "   " + ShardlightKeys.VRName(act), () =>
                        {
                            ShardlightKeys.NextVR(act);
                            vb.GetComponentInChildren<TextMeshProUGUI>().text = act.ToUpperInvariant() + "   " + ShardlightKeys.VRName(act);
                            Narrator.Say(act + ": " + ShardlightKeys.VRName(act));
                        });
                    }
                else
                    foreach (var a in ShardlightKeys.DesktopActions)
                    {
                        string act = a.name; Button kb = null;
                        kb = Button(kp, act.ToUpperInvariant() + "   " + ShardlightKeys.Name(act), () =>
                        {
                            waiting = act; waitingLabel = kb.GetComponentInChildren<TextMeshProUGUI>();
                            waitingLabel.text = act.ToUpperInvariant() + "   press a key  (Esc cancels)";
                            Narrator.Say("Press a new key for " + act);
                        });
                    }
                Button(kp, "Reset to defaults", () => { ShardlightKeys.ResetAll(); Show(Screen.Keys); Narrator.Say("Controls reset"); });
                Button(kp, "Back", () => Show(Screen.Controls));
                break;
            case Screen.Access:
                var ac = Panel(Vector2.zero, new Vector2(620, 560), "ACCESSIBILITY", "Saved automatically");
                Toggle(ac, "Narration", "On", "Off", "narrate", 0);
                Slider(ac, "Narration speed", .6f, 1.6f, PlayerPrefs.GetFloat("narrateRate", 1f), v => PlayerPrefs.SetFloat("narrateRate", v));
                Toggle(ac, "Large text (menus + HUD)", "On", "Off", "bigText", 0);
                Button(ac, "Back", () => Show(Screen.Settings));
                break;
            case Screen.Loading:   // full-bleed art, crossfading every artSeconds; a breathing shard says "still loading" (no bar)
                Img(page, Color.black);
                artA = Img(Rect("Art A", page), Color.clear); artA.raycastTarget = false;
                artB = Img(Rect("Art B", page), Color.clear); artB.raycastTarget = false;
                int pics = Art().Count;
                Debug.Log(pics > 0 ? $"Loading screen: {pics} picture(s) found." : "Loading screen: no pictures found. Put images in Assets/Resources/LoadingArt (or drag them into Loading Art on the menus object). Showing falling glass instead.");
                if (pics == 0) GlassBackdrop();
                var shade = Img(Rect("Shade", page), Color.white); shade.sprite = BottomShade(); shade.raycastTarget = false; Stretch(shade.rectTransform);
                artTitle = Label(page, loadTitle, 34, gold, TextAlignmentOptions.BottomLeft, FontStyles.Bold); artTitle.characterSpacing = 12; Place(artTitle.rectTransform, new Vector2(-150, -330), new Vector2(1000, 50));
                string tip = Tips[UnityEngine.Random.Range(0, Tips.Length)];
                var tl = Label(page, tip, 19, textColor * .75f, TextAlignmentOptions.TopLeft, FontStyles.Italic); Place(tl.rectTransform, new Vector2(-150, -378), new Vector2(1000, 40));
                loadShard = Img(Rect("Loading Shard", page), Color.white); loadShard.sprite = Facet(); loadShard.raycastTarget = false; Place(loadShard.rectTransform, new Vector2(630, -360), new Vector2(26, 46));
                Narrator.Say(loadTitle + ". " + tip);
                break;
            case Screen.Settings:
                var st = Panel(Vector2.zero, new Vector2(620, 950), "SETTINGS", "Saved automatically");
                Slider(st, "Volume", 0f, 1f, PlayerPrefs.GetFloat("vol", 1f), v => { PlayerPrefs.SetFloat("vol", v); ApplySettings(); });
                Slider(st, "Mouse sensitivity", .03f, .3f, PlayerPrefs.GetFloat("sens", .12f), v => { PlayerPrefs.SetFloat("sens", v); ApplySettings(); });
                Toggle(st, "Movement", "Smooth", "Teleport", "smoothMove", 1);
                Toggle(st, "Turning", "Smooth", "Snap", "smoothTurn", 0);
                Cycle(st, "Snap angle", new[] { 30, 45, 90 }, "snapAngle", 45);
                Slider(st, "Comfort vignette (VR)", 0f, 1f, PlayerPrefs.GetFloat("vignette", .6f), v => { PlayerPrefs.SetFloat("vignette", v); ApplySettings(); });
                Toggle(st, "Climbing", "On", "Off", "climb", 1);
                Button(st, "Accessibility", () => Show(Screen.Access));
                Button(st, "Back", () => Show(back));
                break;
            case Screen.Dialogue:
                var d = Rect("Dialogue", page);
                // VR: centred just under eye level (about 10 degrees down) so it reads without looking down; desktop: bottom of the screen
                if (vr) { d.anchorMin = d.anchorMax = d.pivot = new Vector2(.5f, .5f); d.anchoredPosition = new Vector2(0, -110); }
                else { d.anchorMin = d.anchorMax = d.pivot = new Vector2(.5f, 0f); d.anchoredPosition = new Vector2(0, 170); }
                // VR: narrower (about 50 degrees, so a line reads without turning your head), taller and larger text
                float dw = vr ? 800 : 1100, dh = vr ? 340 : 260;
                d.sizeDelta = new Vector2(dw, dh);
                Img(d, panel); Img(Rect("Edge", d, new Vector2(0, dh / 2 - 2), new Vector2(dw, 3)), gold);
                dlgName = Label(d, npc.npcName.ToUpper(), vr ? 26 : 22, gold, TextAlignmentOptions.TopLeft, FontStyles.Bold); Place(dlgName.rectTransform, new Vector2(0, dh / 2 - 30), new Vector2(dw - 60, 36));
                dlgText = Label(d, "", vr ? 30 : 26, textColor, TextAlignmentOptions.TopLeft); Place(dlgText.rectTransform, new Vector2(0, vr ? 15 : 20), new Vector2(dw - 60, vr ? 170 : 110));
                dlgChoices = Rect("Choices", d, new Vector2(0, -dh / 2 + 45), new Vector2(dw - 60, 70));
                var h = dlgChoices.gameObject.AddComponent<HorizontalLayoutGroup>(); h.spacing = 12; h.childForceExpandWidth = true; h.childControlWidth = h.childControlHeight = true;
                ShowLine(line);
                break;
        }
        if (items.Count > 0 && EventSystem.current) EventSystem.current.SetSelectedGameObject(items[0].b.gameObject);   // stick / keys / gamepad start on the first option
        if (s != Screen.Loading) ShardSfx.UI(s == Screen.None ? "back" : "open");
    }

    // ---------------------------------------------------------------- dialogue
    public static void StartDialogue(NPCDialogue who)
    {
        var m = Instance; if (!m || who.lines == null || who.lines.Length == 0) return;
        m.npc = who; m.line = 0; m.Show(Screen.Dialogue);
    }

    void ShowLine(int i)
    {
        for (int hop = 0; hop < 8 && i >= 0 && i < npc.lines.Length && !string.IsNullOrEmpty(npc.lines[i].ifFlag) && Story.Has(npc.lines[i].ifFlag); hop++)
            i = npc.lines[i].ifFlagGoTo;                       // that line no longer applies (e.g. its puzzle is already done)
        if (i < 0 || i >= npc.lines.Length) { var done = npc; ShardVoice.Stop(); ShardMissions.Talked(done.npcName); Show(Screen.None); done.onFinished.Invoke(); return; }
        line = i; typed = 0f;
        var l = npc.lines[i];
        if (!string.IsNullOrEmpty(l.completeObjectiveId)) ShardlightHUD.CompleteObjective(l.completeObjectiveId);
        if (!string.IsNullOrEmpty(l.addObjectiveId)) ShardlightHUD.AddObjective(l.addObjectiveId, l.objectiveText);
        if (!string.IsNullOrEmpty(l.giveItemId)) Inventory.Add(l.giveItemId, l.giveItemName, l.giveItemDescription);
        foreach (Transform c in dlgChoices) Destroy(c.gameObject);
        if (l.choices != null && l.choices.Length > 0)
            for (int c = 0; c < l.choices.Length; c++) { var ch = l.choices[c]; Button(dlgChoices, (c + 1) + ". " + ch.text, () => ShowLine(ch.goTo)); }
        else Button(dlgChoices, vr ? "Continue (right middle pinch / A)" : "[E] Continue", Advance);
        int added = l.choices != null && l.choices.Length > 0 ? l.choices.Length : 1;   // (the old buttons are still children until the frame ends)
        if (vr && EventSystem.current && dlgChoices.childCount >= added) EventSystem.current.SetSelectedGameObject(dlgChoices.GetChild(dlgChoices.childCount - added).gameObject);   // first new one highlighted, so A works straight away
        ShardlightHUD.PlayChime(8);
        Narrator.Say(npc.npcName + ". " + l.text);
        ShardVoice.SpeakLine(npc, i);                         // recorded voice + talking animation
    }

    float lastAdvance = -9f;
    void Advance()
    {
        if (Time.unscaledTime - lastAdvance < .35f) return;   // one press = one step (a trigger press and the laser's click land together)
        lastAdvance = Time.unscaledTime;
        var l = npc.lines[line];
        if (dlgText.maxVisibleCharacters < l.text.Length) { typed = 9999f; return; }   // first press finishes the line
        if (l.choices == null || l.choices.Length == 0) ShowLine(l.next >= 0 ? l.next : l.next == -1 ? -1 : line + 1);
    }

    /// Ends a conversation early (walked away, or pressed Back / Menu). Counts as having spoken to them.
    void EndDialogue()
    {
        var done = npc; ShardVoice.Stop(); if (done) ShardMissions.Talked(done.npcName);
        Show(Screen.None);
    }

    void Dialogue()
    {
        if (!npc) { Show(Screen.None); return; }
        var cam = Camera.main;
        if (cam)
        {
            Vector3 a = cam.transform.position, b = npc.transform.position; a.y = b.y = 0f;
            if (Vector3.Distance(a, b) > dialogueLeaveDistance) { EndDialogue(); return; }   // walked away
        }
        var l = npc.lines[line];
        dlgText.text = l.text;
        typed += Time.unscaledDeltaTime * 45f;                                 // typewriter
        dlgText.maxVisibleCharacters = Mathf.Min(l.text.Length, (int)typed);
        bool hasChoices = l.choices != null && l.choices.Length > 0;
        if (((!vr && interactIn.WasPressedThisFrame()) || ShardlightKeys.Down("Interact")) && (!hasChoices || dlgText.maxVisibleCharacters < l.text.Length)) Advance();
        var kb = Keyboard.current;
        if (hasChoices && kb != null)
            for (int c = 0; c < l.choices.Length && c < 3; c++)
                if (kb[(Key)((int)Key.Digit1 + c)].wasPressedThisFrame) { ShowLine(l.choices[c].goTo); return; }
    }

    // ---------------------------------------------------------------- settings
    void ApplySettings()
    {
        AudioListener.volume = PlayerPrefs.GetFloat("vol", 1f);
        if (desktopPlayer)
        {
            Set(desktopPlayer, "mouseSensitivity", PlayerPrefs.GetFloat("sens", .12f));
            Set(desktopPlayer, "vrVignette", PlayerPrefs.GetFloat("vignette", .6f));        // darkens view edges while moving (VR)
            Set(desktopPlayer, "climbing", PlayerPrefs.GetInt("climb", 1) == 1);
        }
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (b.GetType().Name == "ControllerInputActionManager")              // XRI comfort options
            {
                b.GetType().GetProperty("smoothMotionEnabled")?.SetValue(b, PlayerPrefs.GetInt("smoothMove", 1) == 1);
                b.GetType().GetProperty("smoothTurnEnabled")?.SetValue(b, PlayerPrefs.GetInt("smoothTurn", 0) == 1);
            }
            else if (b.GetType().Name == "SnapTurnProvider") Set(b, "turnAmount", (float)PlayerPrefs.GetInt("snapAngle", 45));
    }

    static void Set(object o, string name, object value)   // property or field, if the component has it
    {
        var t = o.GetType(); var p = t.GetProperty(name);
        if (p != null && p.CanWrite) p.SetValue(o, value); else t.GetField(name)?.SetValue(o, value);
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // "ACTION   what to do" rows, the action in gold
    string Keys(string heading, params string[] pairs)
    {
        var g = ColorUtility.ToHtmlStringRGB(gold);
        var sb = new System.Text.StringBuilder(heading != null ? "<b><color=#" + g + ">" + heading + "</color></b>\n\n" : "");
        for (int i = 0; i + 1 < pairs.Length; i += 2) sb.Append("<color=#" + g + ">" + pairs[i].ToUpperInvariant() + "</color><pos=28%>" + pairs[i + 1] + "\n");
        return sb.ToString();
    }

    // ---------------------------------------------------------------- theme: night sky, shard emblem, motes of light
    void Backdrop(float darkness, bool emblem, bool ruins)
    {
        Stretch(Img(Rect("Night", page), new Color(.02f, .028f, .05f, darkness)).rectTransform);
        var glow = Img(Rect("Glow", page), new Color(.62f, .72f, .95f, .07f));   // moonlight, not firelight glow.sprite = Glow(); glow.raycastTarget = false; Place(glow.rectTransform, new Vector2(0, 230), new Vector2(1300, 1000));
        if (ruins)   // broken towers and arches on the horizon, only their tops catching the light
        {
            var r = Img(Rect("Ruins", page), Color.white); r.sprite = Ruins(); r.raycastTarget = false;
            var rt = r.rectTransform; rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 0); rt.pivot = new Vector2(.5f, 0); rt.anchoredPosition = Vector2.zero; rt.sizeDelta = new Vector2(0, 330);
        }
        Motes(14, 720f, 470f);   // fewer, quieter
        if (!emblem) return;
        var beam = Img(Rect("Beam", page), new Color(.85f, .82f, .75f, .32f)); beam.sprite = Beam(); beam.raycastTarget = false; Place(beam.rectTransform, new Vector2(0, 390), new Vector2(120, 340));
        var halo = Img(Rect("Halo", page), new Color(.85f, .82f, .72f, .3f)); halo.sprite = Glow(); halo.raycastTarget = false; Place(halo.rectTransform, new Vector2(0, 280), new Vector2(300, 300)); emblemHalo = halo;
        var shard = Img(Rect("Emblem", page), Color.white); shard.sprite = Facet(); shard.raycastTarget = false; Place(shard.rectTransform, new Vector2(0, 280), new Vector2(64, 132));
    }
    // Shards of glass falling slowly through the dark. Each one tumbles, so it catches the light as it turns toward you:
    // a soft brighten and a small warm glint, never a flash. Three depths: far ones small, dim and slow.
    void GlassBackdrop()
    {
        Stretch(Img(Rect("Night", page), new Color(.02f, .022f, .04f, 1f)).rectTransform);
        var glow = Img(Rect("Glow", page), new Color(.75f, .82f, 1f, .06f)); glow.sprite = Glow(); glow.raycastTarget = false; Place(glow.rectTransform, new Vector2(0, 120), new Vector2(1500, 1100));
        var sprites = GlassSprites();
        for (int i = 0; i < 30; i++)
        {
            float depth = i < 12 ? .35f : i < 24 ? .65f : 1f;                  // far, middle, near
            var rt = Rect("Glass", page); rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            float size = UnityEngine.Random.Range(28f, 62f) * (.45f + depth);
            rt.sizeDelta = new Vector2(size, size * UnityEngine.Random.Range(1.1f, 1.8f));
            rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(-720f, 720f), UnityEngine.Random.Range(-520f, 520f));
            rt.localRotation = Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f));
            var img = Img(rt, Color.white); img.sprite = sprites[i % sprites.Length]; img.raycastTarget = false;
            var gl = Img(Rect("Glint", rt), Color.clear); gl.sprite = Glint(); gl.raycastTarget = false; Place(gl.rectTransform, new Vector2(size * .15f, size * .25f), Vector2.one * size * .9f);
            glass.Add(new Glass { rt = rt, img = img, glint = gl, depth = depth, speed = UnityEngine.Random.Range(14f, 30f) * (.4f + depth), spin = UnityEngine.Random.Range(-14f, 14f), tumble = UnityEngine.Random.Range(.25f, .6f), phase = UnityEngine.Random.Range(0f, 6.3f) });
        }
        foreach (var g in glass) if (g.depth >= 1f) g.rt.SetAsLastSibling();   // near shards in front
    }
    static Sprite[] GlassSprites()
    {
        if (glassSprites != null) return glassSprites;
        var rnd = new System.Random(11); glassSprites = new Sprite[5];
        for (int k = 0; k < glassSprites.Length; k++)
        {
            int n = 3 + k % 3; var pts = new Vector2[n];                      // a jagged 3-5 sided shard
            for (int i = 0; i < n; i++) { float a = (i + (float)rnd.NextDouble() * .6f) / n * Mathf.PI * 2f; float r = .55f + (float)rnd.NextDouble() * .4f; pts[i] = new Vector2(Mathf.Cos(a) * r * .7f, Mathf.Sin(a) * r); }
            const int sz = 96; var tex = new Texture2D(sz, sz) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < sz; y++) for (int x = 0; x < sz; x++)
            {
                var p = new Vector2((x + .5f) / sz * 2f - 1f, (y + .5f) / sz * 2f - 1f);
                float edge = 9f; bool inside = true;
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = pts[i], b = pts[(i + 1) % n], ab = b - a; float cross = ab.x * (p.y - a.y) - ab.y * (p.x - a.x);
                    if (cross < 0f) inside = false;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude); edge = Mathf.Min(edge, (a + ab * t - p).magnitude);
                }
                float body = inside ? .10f + .16f * Mathf.Clamp01(.5f + .5f * (p.y - p.x)) : 0f;          // clear glass, a faint sheen across it
                float rim = inside ? Mathf.Clamp01(1f - edge * 26f) * .85f : 0f;                          // bright edges, like cut glass
                float streak = inside ? Mathf.Clamp01(1f - Mathf.Abs(p.x + p.y * .6f - .15f) * 9f) * .35f : 0f;   // one reflected streak
                tex.SetPixel(x, y, new Color(.86f, .93f, 1f, Mathf.Clamp01(body + rim + streak)));
            }
            tex.Apply(); glassSprites[k] = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(.5f, .5f));
        }
        return glassSprites;
    }
    static Sprite Glint() => glintSprite ? glintSprite : glintSprite = Shape((u, v) =>   // a soft four-point sparkle
        Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 4f) + Mathf.Clamp01(1f - Mathf.Abs(u) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(v)) * .5f + Mathf.Clamp01(1f - Mathf.Abs(v) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(u)) * .5f));

    void SideBackdrop()   // pause: a dark veil over the whole view, darkest down the left where the menu is
    {
        var veil = Img(Rect("Pause Veil", page), new Color(.012f, .014f, .024f, vr ? .86f : .78f)); Stretch(veil.rectTransform);   // the frozen world stays faintly visible
        if (vr) { veil.rectTransform.offsetMin = new Vector2(-900, -600); veil.rectTransform.offsetMax = new Vector2(900, 600); }   // VR: reach well past the menu's edges
        var shade = Img(Rect("Side Shade", page), Color.white); shade.sprite = SideShade(); Stretch(shade.rectTransform);
        Motes(14, 600f, 470f, vr ? -380f : -560f);
    }
    void Motes(int n, float w, float h, float x0 = 0f)   // drifting motes of shard light
    {
        for (int i = 0; i < n; i++)
        {
            var m = Rect("Mote", page); var im = Img(m, Color.clear); im.sprite = Diamond(); im.raycastTarget = false;
            float sz = UnityEngine.Random.Range(4f, 9f); Place(m, new Vector2(x0 + UnityEngine.Random.Range(-w, w) * (x0 != 0f ? .45f : 1f), UnityEngine.Random.Range(-h, h)), new Vector2(sz, sz * 1.6f));
            motes.Add(m);
        }
    }
    void Title(Transform parent, string title, string subtitle, Vector2 pos, float size)
    {
        var t = Label(parent, title, size, gold, TextAlignmentOptions.Center, FontStyles.Bold); t.characterSpacing = 10; Place(t.rectTransform, pos, new Vector2(1200, size * 1.3f));
        var st = Label(parent, subtitle, 24, textColor * .9f, TextAlignmentOptions.Center); Place(st.rectTransform, pos + new Vector2(0, -size * .85f), new Vector2(1100, 36));
        Narrator.Say(title + ". " + subtitle);
    }
    RectTransform List(Transform parent, Vector2 pos, float width, bool centred)   // a column of text options
    {
        var l = Rect("Options", parent, pos, new Vector2(width, 420));
        var panelBg = l.gameObject.AddComponent<Image>(); panelBg.color = new Color(.03f, .04f, .06f, .78f); panelBg.raycastTarget = false;   // dark backing: text stays readable over any background
        var v = l.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = vr ? 14 : 6; v.childControlWidth = v.childControlHeight = true; v.childForceExpandHeight = false;
        v.padding = new RectOffset(28, 28, 20, 20);
        var fit = l.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize; l.pivot = new Vector2(.5f, 1f);   // list grows down from its position, under the heading
        v.childAlignment = centred ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
        if (!centred)   // a thin line of light down the left, with a notch per option
        {
            var line = Img(Rect("Light Line", l), new Color(gold.r, gold.g, gold.b, .22f)); line.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var lr = line.rectTransform; lr.anchorMin = new Vector2(0, 0); lr.anchorMax = new Vector2(0, 1); lr.pivot = new Vector2(.5f, 1); lr.anchoredPosition = new Vector2(-26, 10); lr.sizeDelta = new Vector2(2, -20);
        }
        l.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        l.pivot = new Vector2(.5f, 1f);
        return l;
    }
    void Sockets(Transform parent, Vector2 pos, int filled, string caption)   // Sight, Warmth, Echo: lit once restored
    {
        string[] names = { "SIGHT", "WARMTH", "ECHO" };
        for (int i = 0; i < 3; i++)
        {
            var at = pos + new Vector2((i - 1) * 78f, 0);
            bool on = i < filled;
            if (on) { var h = Img(Rect("Socket Glow", parent), new Color(1f, .75f, .35f, .35f)); h.sprite = Glow(); h.raycastTarget = false; Place(h.rectTransform, at, new Vector2(80, 80)); }
            var sh = Img(Rect("Socket", parent), on ? Color.white : new Color(.6f, .55f, .45f, .55f)); sh.sprite = on ? Facet() : ShardOutline(); sh.raycastTarget = false; Place(sh.rectTransform, at, new Vector2(22, 40));
            var nl = Label(parent, names[i], 13, on ? gold : textColor * .45f, TextAlignmentOptions.Center); nl.characterSpacing = 4; Place(nl.rectTransform, at + new Vector2(0, -38), new Vector2(90, 20));
        }
        var cl = Label(parent, caption, 15, textColor * .5f, TextAlignmentOptions.Center); Place(cl.rectTransform, pos + new Vector2(0, -62), new Vector2(300, 22));
    }
    static string Cap(string s) { var w = s.Split(' '); for (int i = 0; i < w.Length; i++) if (w[i].Length > 2 || i == 0) w[i] = char.ToUpper(w[i][0]) + w[i].Substring(1); return string.Join(" ", w); }
    static string CurrentObjective()
    {
        var h = ShardlightHUD.Instance; if (!h) return null;
        var o = h.objectives.Find(x => !x.done && !x.optional) ?? h.objectives.Find(x => !x.done);
        return o == null ? null : o.text.Replace("{", "").Replace("}", "");
    }
    void AnimateTheme()
    {
        float t = Time.unscaledTime, dt = Time.unscaledDeltaTime;
        for (int i = 0; i < motes.Count; i++)
        {
            var m = motes[i]; if (!m) continue;
            var p = m.anchoredPosition; p.y += (14f + i % 5 * 6f) * dt; p.x += Mathf.Sin(t * .6f + i) * 6f * dt;
            if (p.y > 500f) p.y = -500f;
            m.anchoredPosition = p;
            m.GetComponent<Image>().color = new Color(gold.r, gold.g, gold.b, .25f + .25f * Mathf.Sin(t * 1.3f + i * 1.7f));
        }
        if (emblemHalo) emblemHalo.rectTransform.localScale = Vector3.one * (1f + .08f * Mathf.Sin(t * 1.6f));   // the shard breathes
        foreach (var g in glass)   // falling, turning, catching the light
        {
            if (!g.rt) continue;
            var pos = g.rt.anchoredPosition; pos.y -= g.speed * dt; pos.x += Mathf.Sin(t * .3f + g.phase) * 4f * dt;
            if (pos.y < -560f) { pos.y = 560f; pos.x = UnityEngine.Random.Range(-720f, 720f); }
            g.rt.anchoredPosition = pos;
            g.rt.localRotation = Quaternion.Euler(0, 0, g.rt.localEulerAngles.z + g.spin * dt);
            float face = Mathf.Cos(t * g.tumble + g.phase);                    // turning in depth: edge-on (0) to facing you (1)
            g.rt.localScale = new Vector3(Mathf.Max(.08f, Mathf.Abs(face)), 1f, 1f);
            float catchLight = Mathf.Pow(Mathf.Abs(face), 6f);                 // only near face-on does it reflect
            float a = (.35f + .45f * g.depth) * (.55f + .45f * Mathf.Abs(face));
            g.img.color = Color.Lerp(new Color(.8f, .88f, 1f, a), new Color(1f, .93f, .78f, Mathf.Min(1f, a + .3f)), catchLight);
            g.glint.color = new Color(1f, .9f, .7f, catchLight * .7f * g.depth);
        }
        foreach (var it in items)   // options light up smoothly (no flashing)
        {
            if (!it.t) continue;
            it.k = Mathf.MoveTowards(it.k, it.lit ? 1f : 0f, dt * 7f);
            float k = Mathf.SmoothStep(0f, 1f, it.k);
            it.t.color = Color.Lerp(textColor * .85f, Color.white, k); it.t.characterSpacing = it.baseSpacing;
            if (it.bg) it.bg.color = new Color(1f, 1f, 1f, .1f * k);   // the selected row gets a soft bar behind it
            bool left = it.t.alignment == TextAlignmentOptions.Left;
            float w = Mathf.Min(it.t.preferredWidth, it.t.rectTransform.rect.width);
            it.line.color = new Color(gold.r, gold.g, gold.b, .95f * k); it.line.rectTransform.sizeDelta = new Vector2((w + 24f) * k, 3f);
            if (left) it.line.rectTransform.anchoredPosition = new Vector2(-12f, it.line.rectTransform.anchoredPosition.y);
            if (it.l) { it.l.color = Color.clear; it.l.rectTransform.anchoredPosition = new Vector2(left ? -26f : -(w * .5f + 34f), 0); }
            if (it.r) { it.r.color = Color.clear; it.r.rectTransform.anchoredPosition = new Vector2(w * .5f + 34f, 0); }
        }
    }
    static Sprite Diamond() => diamond ? diamond : diamond = Shape((u, v) => Mathf.Clamp01((1f - Mathf.Abs(u) - Mathf.Abs(v)) * 12f));
    static Sprite Glow() => glowDot ? glowDot : glowDot = Shape((u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 2f));
    static Sprite ShardOutline() => Shape((u, v) => { float d = Mathf.Abs(u) * 1.8f + Mathf.Abs(v); return Mathf.Clamp01(1f - Mathf.Abs(d - .86f) * 14f); });
    // the Shardlight crystal: four lit facets (light from the upper left) and a bright core
    static Sprite Facet()
    {
        if (facet) return facet;
        const int w = 64, h = 128; var tex = new Texture2D(w, h) { wrapMode = TextureWrapMode.Clamp };
        Color lt = new Color(1f, .89f, .6f), mid = new Color(.93f, .71f, .33f), dk = new Color(.84f, .59f, .24f), dd = new Color(.67f, .44f, .16f), core = new Color(1f, .97f, .87f);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float u = (x + .5f) / w * 2f - 1f, v = (y + .5f) / h * 2f - 1f;   // v: -1 bottom, 1 top
            float waist = .16f, halfW = v > waist ? (1f - v) / (1f - waist) : (v + 1f) / (1f + waist);
            float inside = Mathf.Clamp01((halfW - Mathf.Abs(u)) * 40f);
            Color c = v > waist ? (u < 0 ? lt : mid) : (u < 0 ? dk : dd);
            if (Mathf.Abs(u) < .045f && v > -.4f) c = Color.Lerp(c, core, .8f);
            c.a = inside; tex.SetPixel(x, y, c);
        }
        tex.Apply(); return facet = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f));
    }
    // ruins on the horizon: towers with battlements and broken arches, dark with lit tops
    static Sprite Ruins()
    {
        if (ruinsSprite) return ruinsSprite;
        const int w = 1024, h = 220; var tex = new Texture2D(w, h) { wrapMode = TextureWrapMode.Clamp };
        var height = new float[w]; var rnd = new System.Random(5);
        for (int x = 0; x < w; x++) height[x] = 20f;
        int[][] towers = { new[] { 40, 70, 120, 1 }, new[] { 125, 60, 70, 0 }, new[] { 175, 80, 180, 1 }, new[] { 285, 70, 90, 0 }, new[] { 340, 60, 150, 1 }, new[] { 430, 50, 50, 0 },
                           new[] { 600, 60, 60, 0 }, new[] { 680, 75, 170, 1 }, new[] { 770, 70, 100, 0 }, new[] { 840, 80, 200, 1 }, new[] { 945, 70, 80, 0 }, new[] { 985, 39, 140, 1 } };
        foreach (var t in towers) for (int x = t[0]; x < Mathf.Min(w, t[0] + t[1]); x++) height[x] = Mathf.Max(height[x], t[2] + (t[3] == 1 && ((x - t[0]) / 9) % 2 == 0 ? 12f : 0f));
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            bool solid = y < height[x];
            foreach (var ax in new[] { 230, 725 }) { float dx = (x - ax) / 46f, dy = (y - 70f) / 60f; if (dx * dx + dy * dy < 1f && y > 20 || (Mathf.Abs(x - ax) < 46 && y > 20 && y < 70)) solid = false; }   // arch openings
            bool top = solid && y + 1 >= height[x] - 1;
            tex.SetPixel(x, y, solid ? (top ? new Color(1f, .78f, .45f, .55f) : new Color(.065f, .066f, .09f, 1f)) : Color.clear);
        }
        tex.Apply(); return ruinsSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, 0f));
    }
    static Sprite Beam() => beamSprite ? beamSprite : beamSprite = Shape((u, v) => Mathf.Clamp01(1f - Mathf.Abs(u) * (2.2f - v)) * Mathf.Clamp01((v + 1f) * .5f) * .5f);
    static Sprite SideShade() => sideShade ? sideShade : sideShade = GradientSprite((u, v) => new Color(.02f, .022f, .035f, Mathf.Lerp(.94f, .35f, Mathf.SmoothStep(.25f, 1f, u))));
    static Sprite BottomShade() => bottomShade ? bottomShade : bottomShade = GradientSprite((u, v) => new Color(0f, 0f, 0f, Mathf.Lerp(.85f, 0f, Mathf.SmoothStep(0f, .45f, v))));
    static Sprite GradientSprite(Func<float, float, Color> c)   // u, v in 0..1
    {
        const int n = 64; var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) tex.SetPixel(x, y, c((x + .5f) / n, (y + .5f) / n));
        tex.Apply(); return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }
    static Sprite Shape(Func<float, float, float> alpha)
    {
        const int n = 64; var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) tex.SetPixel(x, y, new Color(1, 1, 1, alpha((x + .5f) / n * 2f - 1f, (y + .5f) / n * 2f - 1f)));
        tex.Apply(); return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
    }

    /// Load a scene through the themed loading screen (used by Story). Falls back to a plain load without menus.
    public static void LoadScene(string scene, string title)
    {
        if (Instance) Instance.Load(scene, title);
        else SceneManager.LoadScene(scene);
    }

    // loading screen: same night sky and shard, a gold progress line, and a tip
    string loadTitle = "LOADING";
    void Load(string scene, string title)
    {
        loadTitle = title; Show(Screen.Loading);
        StartCoroutine(Loading(scene));
    }
    System.Collections.IEnumerator Loading(string scene)
    {
        if (!Application.CanStreamedLevelBeLoaded(scene))   // not in Build Settings (or misspelled): say so instead of freezing
        {
            Debug.LogError("Shardlight: can't load the scene \"" + scene + "\". Add it in File > Build Profiles > Scene List, and check the name matches exactly (Story.cs lists the chapter names).");
            loadTitle = "MISSING SCENE: " + scene.ToUpperInvariant(); Show(Screen.Loading);
            yield return new WaitForSecondsRealtime(3f);
            Time.timeScale = 1f;
            Show(SceneManager.GetActiveScene().name == mainMenuScene || isMainMenu ? Screen.Main : Screen.Pause);
            yield break;
        }
        yield return ShardAudioFade.Out();                     // sound fades out before the scene changes (fades back in when it opens)
        if (vr && Camera.main)   // VR: only the loading pictures, floating in darkness (no frozen world around them)
        {
            var c = Camera.main; c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = Color.black; c.cullingMask = 1 << 5;
        }
        var art = Art(); for (int i = art.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); var tmp = art[i]; art[i] = art[j]; art[j] = tmp; }   // shuffled
        var op = SceneManager.LoadSceneAsync(scene); op.allowSceneActivation = false;
        int shown = -1; float since = 0f, total = 0f; bool useA = true;
        const float fade = 1.5f, minFirst = 4f;   // always show the first picture for a few seconds, even on a fast load
        while (true)
        {
            float dt = Time.unscaledDeltaTime; since += dt; total += dt;
            if (art.Count > 0 && (shown < 0 || since >= artSeconds))
            {
                shown = (shown + 1) % art.Count; since = 0f; useA = !useA;
                var nf = useA ? artA : artB; Cover(nf, art[shown]); nf.transform.SetSiblingIndex(1); (useA ? artB : artA).transform.SetSiblingIndex(0);   // new picture fades in on top
            }
            if (art.Count > 0)
            {
                var front = useA ? artA : artB; var behind = useA ? artB : artA;
                float k = Mathf.Clamp01(since / fade);
                if (front) { front.color = new Color(1, 1, 1, k); front.rectTransform.localScale = Vector3.one * (1f + .05f * (since / artSeconds)); }   // slow drift in (gentle in VR)
                if (behind) behind.color = new Color(1, 1, 1, 1f - k);
            }
            if (loadShard) loadShard.color = new Color(1, 1, 1, .45f + .45f * Mathf.Sin(total * 2.2f));   // gentle breathing: still loading
            if (op.progress >= .9f && total >= minFirst) break;
            yield return null;
        }
        if (loadShard) loadShard.color = Color.white;
        for (float f = 0f; f < .6f; f += Time.unscaledDeltaTime)   // soft fade to black, then into the scene
        {
            foreach (var g in page.GetComponentsInChildren<Graphic>()) if (g.name != "Page") g.canvasRenderer.SetAlpha(1f - f / .6f);
            yield return null;
        }
        Time.timeScale = 1f; op.allowSceneActivation = true;
    }

    // pictures for the loading slideshow: the Inspector list + everything in Assets/Resources/LoadingArt
    List<Sprite> Art()
    {
        var list = new List<Sprite>();
        if (loadingArt != null) foreach (var a in loadingArt) if (a) list.Add(a);
        foreach (var sp in Resources.LoadAll<Sprite>("LoadingArt")) if (!list.Contains(sp)) list.Add(sp);
        foreach (var tx in Resources.LoadAll<Texture2D>("LoadingArt"))
        {
            bool have = false; foreach (var sp in list) have |= sp.texture == tx;
            if (!have) list.Add(Sprite.Create(tx, new Rect(0, 0, tx.width, tx.height), new Vector2(.5f, .5f)));
        }
        return list;
    }
    void Cover(Image img, Sprite sp)   // fill the whole screen, keeping the picture's shape (crop the overflow)
    {
        if (!img) return;
        img.sprite = sp; var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        var area = root.rect.size; float aspect = sp.rect.width / Mathf.Max(1f, sp.rect.height);
        rt.sizeDelta = area.x / area.y > aspect ? new Vector2(area.x, area.x / aspect) : new Vector2(area.y * aspect, area.y);
        rt.anchoredPosition = Vector2.zero; rt.localScale = Vector3.one;
    }

    // rebinding: the next key pressed becomes the action's key
    void CaptureKey()
    {
        var kb = Keyboard.current; if (kb == null) return;
        if (kb.escapeKey.wasPressedThisFrame) { waiting = null; Show(Screen.Keys); return; }
        foreach (var k in kb.allKeys)
            if (k != null && k.wasPressedThisFrame && k.keyCode != Key.Escape)
            {
                ShardlightKeys.Set(waiting, k.keyCode); Narrator.Say(waiting + ": " + ShardlightKeys.Name(waiting));
                waiting = null; Show(Screen.Keys); return;
            }
    }


    // ---------------------------------------------------------------- UI builders
    RectTransform Panel(Vector2 pos, Vector2 size, string title, string subtitle)   // no box: a soft pool of shadow, title, a line-shard-line divider
    {
        var pool = Img(Rect("Shadow", page), new Color(0f, 0f, 0f, .55f)); pool.sprite = Glow(); pool.raycastTarget = false; Place(pool.rectTransform, pos, size * 1.5f);
        var p = Rect(title, page, pos, size);
        var v = p.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(40, 40, 30, 30); v.spacing = 10; v.childControlWidth = v.childControlHeight = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.UpperCenter;
        Label(p, title, 42, gold, TextAlignmentOptions.Center, FontStyles.Bold).characterSpacing = 16;
        Label(p, subtitle, 18, textColor * .7f, TextAlignmentOptions.Center);
        var div = Rect("Divider", p, Vector2.zero, new Vector2(300, 18)); div.gameObject.AddComponent<LayoutElement>().preferredHeight = 18;
        Place(Img(Rect("L", div), new Color(gold.r, gold.g, gold.b, .45f)).rectTransform, new Vector2(-88, 0), new Vector2(150, 1.5f));
        Place(Img(Rect("R", div), new Color(gold.r, gold.g, gold.b, .45f)).rectTransform, new Vector2(88, 0), new Vector2(150, 1.5f));
        var dm = Img(Rect("Shard", div), Color.white); dm.sprite = Facet(); Place(dm.rectTransform, Vector2.zero, new Vector2(9, 18));
        Narrator.Say(title + ". " + subtitle);
        return p;
    }

    // An option is just its words. Pointing at it (laser, mouse, stick, keys) lights it: brighter letters, a thin gold
    // underline and a shard either side. Each option is a tall, full-width target so it's easy to hit with a VR laser.
    // A slot row: name on top, a short summary under it, and a bar for how much of the story is done.
    void SlotDetails(RectTransform r, int slot, bool used)
    {
        const float h = 104f;
        r.GetComponent<LayoutElement>().preferredHeight = h; r.sizeDelta = new Vector2(r.sizeDelta.x, h);
        var name = r.GetComponentInChildren<TextMeshProUGUI>(); name.rectTransform.offsetMin = new Vector2(0, 52); name.rectTransform.offsetMax = Vector2.zero;
        var info = Label(r, Story.SlotShort(slot), 18, textColor * (used ? .75f : .45f), TextAlignmentOptions.Center);
        Place(info.rectTransform, new Vector2(0, -2), new Vector2(700, 26)); info.raycastTarget = false;
        if (!used) return;
        float p = Story.SlotProgress(slot);
        var track = Img(Rect("Progress", r), new Color(1f, 1f, 1f, .12f)); track.raycastTarget = false; Place(track.rectTransform, new Vector2(0, -30), new Vector2(420, 6));
        var fill = Img(Rect("Done", track.rectTransform), gold); fill.raycastTarget = false;
        var fr = fill.rectTransform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(Mathf.Clamp01(p), 1f); fr.offsetMin = fr.offsetMax = Vector2.zero;
        var pct = Label(r, Mathf.RoundToInt(p * 100f) + "%", 16, gold, TextAlignmentOptions.Left); pct.raycastTarget = false;
        Place(pct.rectTransform, new Vector2(250, -30), new Vector2(60, 22));
    }

    Button Button(Transform parent, string text, UnityAction onClick)
    {
        bool left = parent.GetComponent<VerticalLayoutGroup>() && parent.GetComponent<VerticalLayoutGroup>().childAlignment == TextAnchor.UpperLeft;
        float hgt = vr ? 70f : 62f;
        var r = Rect(text, parent, Vector2.zero, new Vector2(300, hgt));
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = hgt;
        var hit = Img(r, new Color(1, 1, 1, 0f));                              // invisible, but catches the laser / mouse across the whole row
        var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = hit; b.transition = Selectable.Transition.None;
        b.onClick.AddListener(() => ShardSfx.UI(text == "Back" || text == "Resume" ? "back" : "select"));
        b.onClick.AddListener(onClick);
        var t = Label(r, text, 30, textColor * .85f, left ? TextAlignmentOptions.Left : TextAlignmentOptions.Center); Stretch(t.rectTransform);   // big, plain, high contrast: easy to read in a headset
        t.characterSpacing = 1;
        var it = new Item { b = b, t = t, baseSpacing = 1, bg = hit };
        it.line = Img(Rect("Underline", r), new Color(gold.r, gold.g, gold.b, 0f)); it.line.raycastTarget = false;
        var lr = it.line.rectTransform; lr.anchorMin = lr.anchorMax = new Vector2(left ? 0f : .5f, .5f); lr.pivot = new Vector2(left ? 0f : .5f, .5f); lr.anchoredPosition = new Vector2(0, -hgt * .3f);
        for (int i = 0; i < 2; i++)
        {
            if (left && i == 1) break;
            var mk = Img(Rect("Mark", r), new Color(1, 1, 1, 0f)); mk.sprite = Facet(); mk.raycastTarget = false;
            var mr = mk.rectTransform; mr.anchorMin = mr.anchorMax = new Vector2(left ? 0f : .5f, .5f); mr.sizeDelta = new Vector2(10, 20);
            if (i == 0) it.l = mk; else it.r = mk;
        }
        items.Add(it);
        var et = r.gameObject.AddComponent<EventTrigger>();
        Action<EventTriggerType, bool> On = (type, lit) =>
        {
            var e = new EventTrigger.Entry { eventID = type };
            e.callback.AddListener(_ =>
            {
                if (lit && type == EventTriggerType.PointerEnter && EventSystem.current) EventSystem.current.SetSelectedGameObject(r.gameObject);   // pointing = selecting, so only one option is ever lit
                if (lit && !it.lit) { Narrator.Say(text); ShardSfx.UI("move"); }
                it.lit = lit;
            });
            et.triggers.Add(e);
        };
        On(EventTriggerType.PointerEnter, true); On(EventTriggerType.Select, true); On(EventTriggerType.Deselect, false);
        return b;
    }

    void Slider(Transform parent, string label, float min, float max, float value, UnityAction<float> onChange)
    {
        Label(parent, label, 20, textColor * .85f, TextAlignmentOptions.Left);
        var r = Rect(label + " Slider", parent, Vector2.zero, new Vector2(400, 34));
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = 34;
        var bg = Img(Rect("Track", r, Vector2.zero, new Vector2(0, 8)), new Color(1, 1, 1, .15f)); bg.rectTransform.anchorMin = new Vector2(0, .5f); bg.rectTransform.anchorMax = new Vector2(1, .5f);
        var fillArea = Rect("Fill Area", r); fillArea.anchorMin = new Vector2(0, .5f); fillArea.anchorMax = new Vector2(1, .5f); fillArea.sizeDelta = new Vector2(0, 8);
        var fill = Img(Rect("Fill", fillArea), gold); fill.rectTransform.sizeDelta = Vector2.zero;
        var handleArea = Rect("Handle Area", r); handleArea.anchorMin = Vector2.zero; handleArea.anchorMax = Vector2.one; handleArea.sizeDelta = new Vector2(-28, 0);
        var handle = Img(Rect("Handle", handleArea, Vector2.zero, new Vector2(28, 28)), textColor);
        var s = r.gameObject.AddComponent<Slider>();
        s.fillRect = fill.rectTransform; s.handleRect = handle.rectTransform; s.targetGraphic = handle;
        s.minValue = min; s.maxValue = max; s.value = value;
        s.onValueChanged.AddListener(onChange);
    }

    void Toggle(Transform parent, string label, string on, string off, string key, int def)
    {
        Button b = null;
        b = Button(parent, label + ":  " + (PlayerPrefs.GetInt(key, def) == 1 ? on : off), () =>
        {
            PlayerPrefs.SetInt(key, 1 - PlayerPrefs.GetInt(key, def)); ApplySettings();
            b.GetComponentInChildren<TextMeshProUGUI>().text = (label + ":  " + (PlayerPrefs.GetInt(key, def) == 1 ? on : off)).ToUpperInvariant();
        });
    }

    void Cycle(Transform parent, string label, int[] values, string key, int def)   // click to step through the values
    {
        Button b = null;
        b = Button(parent, label + ":  " + PlayerPrefs.GetInt(key, def) + "Â°", () =>
        {
            int i = (Array.IndexOf(values, PlayerPrefs.GetInt(key, def)) + 1) % values.Length;
            PlayerPrefs.SetInt(key, values[i]); ApplySettings();
            b.GetComponentInChildren<TextMeshProUGUI>().text = (label + ":  " + values[i] + "Â°").ToUpperInvariant();
        });
    }

    static RectTransform Rect(string name, Transform parent, Vector2 pos = default, Vector2 size = default)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false); r.gameObject.layer = parent.gameObject.layer; r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }
    static void Place(RectTransform r, Vector2 pos, Vector2 size) { r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = pos; r.sizeDelta = size; }
    static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
    static Image Img(Component on, Color c)
    {
        var i = on.GetComponent<Image>(); if (!i) i = on.gameObject.AddComponent<Image>();   // reuse: an object can only have one Image
        i.color = c; if (overlay) i.material = overlay; return i;
    }
    TextMeshProUGUI Label(Transform parent, string s, float size, Color c, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
    {
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(parent, false); t.gameObject.layer = parent.gameObject.layer; if (font) t.font = font;
        t.text = s; t.fontSize = size * (vr ? 1.15f : 1f) * (PlayerPrefs.GetInt("bigText", 0) == 1 ? 1.2f : 1f); t.color = c; t.alignment = align; t.fontStyle = style; t.raycastTarget = false;
        if (overlay) t.fontMaterial.SetFloat("unity_GUIZTestMode", 8f);
        return t;
    }
}