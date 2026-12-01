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

/// Anything the player can use with the Interact button (E / gamepad X / right trigger).
public interface IInteractable { string Prompt { get; } void Interact(); }

/// Items the player is carrying (shards, scrolls, keys...). Shown in the inventory screen.
public static class Inventory
{
    public class Item { public string id, name, description; public Sprite icon; }
    public static readonly List<Item> Items = new List<Item>();
    static string selectedId;
    public static event Action<Item> SelectionChanged;
    public static int SelectedIndex
    {
        get
        {
            if (Items.Count == 0) return -1;
            int index = Items.FindIndex(i => i.id == selectedId);
            return index >= 0 ? index : 0;
        }
    }
    public static Item SelectedItem => SelectedIndex < 0 ? null : Items[SelectedIndex];
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset0() { Items.Clear(); selectedId = null; SelectionChanged = null; iconCache.Clear(); }
    public static void Clear() { Items.Clear(); selectedId = null; SelectionChanged?.Invoke(null); }
    public static bool Has(string id) => Items.Exists(i => i.id == id);
    public static void Select(int index)
    {
        if (index < 0 || index >= Items.Count || selectedId == Items[index].id) return;
        selectedId = Items[index].id;
        SelectionChanged?.Invoke(Items[index]);
    }
    public static void Cycle(int direction)
    {
        if (Items.Count == 0) return;
        Select(((SelectedIndex + direction) % Items.Count + Items.Count) % Items.Count);
    }
    static readonly Dictionary<string, Sprite> iconCache = new Dictionary<string, Sprite>();
    public static Sprite IconFor(string id, string name)
    {
        string text = ((id ?? "") + " " + (name ?? "")).ToLowerInvariant();
        string key = "rune";
        foreach (var candidate in new[] { "sword", "bow", "bomb", "torch", "key", "potion" })
            if (text.Contains(candidate)) { key = candidate; break; }
        if (!iconCache.TryGetValue(key, out var sprite) || !sprite)
        {
            sprite = Resources.Load<Sprite>("InventoryIcons/" + key);
            iconCache[key] = sprite;
        }
        return sprite;
    }
    public static void Add(string id, string name, string description, bool announce = true, Sprite icon = null)
    {
        if (string.IsNullOrWhiteSpace(id) || Has(id)) return;
        Items.Add(new Item { id = id, name = string.IsNullOrWhiteSpace(name) ? id : name, description = description ?? "", icon = icon ? icon : IconFor(id, name) });
        if (Items.Count == 1) Select(0);
        if (announce) ShardlightHUD.ShowHint("{" + name + "} added to your satchel", 3f);
    }
}
/// Shardlight menus for VR + desktop: main menu, pause, settings, inventory, NPC dialogue, and the Interact prompt.
/// One per scene. Tick "Is Main Menu" in your title scene. Esc/P or left Menu button = pause. Desktop Tab/I = quick selector; VR = look at left wrist.
[DefaultExecutionOrder(-40)]
public class ShardlightMenus : MonoBehaviour
{
    enum Screen { None, Main, Pause, Settings, Dialogue, Controls, Keys, Access, Loading, EchoBriefing }

    [Header("Scenes")]
    public bool isMainMenu;
    public string firstScene = "Forest", mainMenuScene = "MainMenu";
    [Header("Look")]
    public TMP_FontAsset font;
    public Color gold = new Color(1f, .82f, .42f), panel = new Color(.08f, .07f, .09f, .94f), textColor = new Color(.97f, .94f, .87f);
    [Header("VR")]
    public float vrDistance = 1.3f, vrScale = .0011f;
    [Header("Inventory testing")]
    [Tooltip("Add example inventory items in Editor Play Mode. Ignored in builds.")]
    public bool exampleInventoryInEditor = true;
    [Header("Interact")]
    public float interactRange = 2.5f;

    public static ShardlightMenus Instance { get; private set; }
    public static bool IsOpen => Instance && Instance.screen != Screen.None;

    Screen screen, back;
    static Material overlay;   // VR: menus draw over walls, like the HUD
    bool vr;
    Canvas canvas;
    RectTransform root, page;
    TextMeshProUGUI prompt, dlgName, dlgText;
    RectTransform dlgChoices;
    InputAction pauseIn, invIn, interactIn;
    Behaviour desktopPlayer;
    WristInventory wristInventory;
    ShardlightAudio soundscape;   // Echo Trial (audio-only), from the team's update
    IInteractable focus;
    NPCDialogue npc; int line; float typed;
    // theme (shared by main menu, pause and loading): night backdrop, glowing shard emblem, drifting motes of light
    static Sprite diamond, glowDot;
    readonly List<RectTransform> motes = new List<RectTransform>(); Image emblemHalo, loadFill;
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
    void OnDestroy() { pauseIn?.Dispose(); invIn?.Dispose(); interactIn?.Dispose(); if (Instance == this) { Instance = null; Time.timeScale = 1f; } }

    void Start()
    {
        vr = Project.Forest.PlayerRuntimeMode.VRActive;
        pauseIn = Action("<Keyboard>/escape", "<Keyboard>/p", "<Gamepad>/start", "<XRController>{LeftHand}/menuButton");
        invIn = Action("<Gamepad>/select");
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
        if (vr)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            overlay = new Material(Shader.Find("UI/Default")); overlay.SetFloat("unity_GUIZTestMode", 8f);
            root.sizeDelta = new Vector2(1400, 900); root.localScale = Vector3.one * vrScale * (Camera.main ? Mathf.Abs(Camera.main.transform.lossyScale.x) : 1f);
            var tracked = Type.GetType("UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster, Unity.XR.Interaction.Toolkit");
            if (tracked != null) go.AddComponent(tracked);          // lets controller rays click the buttons
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 600;
            var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = .5f;
            go.AddComponent<GraphicRaycaster>();
            prompt = Label(root, "", 22, textColor, TextAlignmentOptions.Center);   // "[E] Talk to Tomas" under the crosshair
            Place(prompt.rectTransform, new Vector2(0, -70), new Vector2(700, 40));
            prompt.outlineWidth = .2f;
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
        }
        soundscape = gameObject.AddComponent<ShardlightAudio>();
        ApplySettings();
        Show(isMainMenu ? Screen.Main : Screen.None);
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
        if (soundscape && soundscape.InTrial)   // Echo Trial running: it handles its own input
        {
            if (soundscape.Tick(pauseIn.WasPressedThisFrame(), interactIn.WasPressedThisFrame() || ShardlightKeys.Down("Interact"))) Show(Screen.Pause);
            return;
        }
        if (waiting != null) { CaptureKey(); return; }
        if (pauseIn.WasPressedThisFrame())
        {
            if (!vr && wristInventory && wristInventory.IsOpen) { wristInventory.ToggleDesktop(); return; }
            if (screen == Screen.None) Show(Screen.Pause);
            else if (screen == Screen.Keys) Show(Screen.Controls);
            else if (screen == Screen.Access) Show(Screen.Settings);
            else if (screen == Screen.EchoBriefing) Show(Screen.Pause);
            else if (Sub(screen)) Show(back);
            else if (screen == Screen.Pause) Show(Screen.None);
        }
        else if ((invIn.WasPressedThisFrame() || ShardlightKeys.Down("Inventory")) && !vr && wristInventory && screen == Screen.None)
            wristInventory.ToggleDesktop();
        else if (!vr && ShardlightKeys.Down("Controls") && (screen == Screen.None || screen == Screen.Controls))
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
                foreach (var c in Physics.OverlapSphere(cam.position, interactRange, ~0, QueryTriggerInteraction.Collide))
                {
                    var i = c.GetComponentInParent<IInteractable>(); if (i == null) continue;
                    Vector3 to = c.transform.position - cam.position;
                    if (Vector3.Angle(cam.forward, to) < 50f && to.sqrMagnitude < best) { best = to.sqrMagnitude; found = i; }
                }
            }
        }
        if (found != focus && found != null) { if (vr) ShardlightHUD.ShowHint("Pull the {trigger} to " + found.Prompt.ToLower(), 2.5f); else Narrator.Say("Press " + ShardlightKeys.Name("Interact") + " to " + found.Prompt.ToLower()); }
        focus = found;
        if (prompt) prompt.text = focus != null ? "<color=#" + ColorUtility.ToHtmlStringRGB(gold) + ">[" + ShardlightKeys.Name("Interact") + "]</color>  " + focus.Prompt : "";
        if (focus != null && (interactIn.WasPressedThisFrame() || ShardlightKeys.Down("Interact"))) { ShardlightHUD.PlayChime(7); focus.Interact(); }
    }

    // ---------------------------------------------------------------- screens
    void Show(Screen s)
    {
        if (Sub(s)) back = Sub(screen) ? back : screen;
        screen = s;
        if (page) Destroy(page.gameObject);
        motes.Clear(); emblemHalo = null;
        bool open = s != Screen.None;
        Time.timeScale = open ? 0f : 1f;                                       // world pauses behind menus and dialogue
        if (desktopPlayer) desktopPlayer.enabled = !open;                      // frees the mouse for clicking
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
        if (s == Screen.Main || s == Screen.Loading) Backdrop(1f, true);       // the same night sky + shard ties every menu together
        else if (s != Screen.Dialogue) Backdrop(vr ? .85f : .7f, s == Screen.Pause);

        switch (s)
        {
            case Screen.Main:
                var m = Panel(new Vector2(0, -60), new Vector2(560, 590), "SHARDLIGHT", "Bring back the light of Veyra");
                Button(m, "Begin", () => { Inventory.Clear(); ShardlightHUD.ResetProgress(); WantedSystem.Clear(); Load(firstScene, "ENTERING THE RUINS"); });   // fresh game
                Button(m, "Settings", () => Show(Screen.Settings));
                Button(m, "Controls", () => Show(Screen.Controls));
                Button(m, "Quit", Quit);
                break;
            case Screen.Pause:
                var p = Panel(new Vector2(0, -50), new Vector2(580, 750), "PAUSED", "The ruins wait for you");
                Button(p, "Resume", () => Show(Screen.None));
                Button(p, "Satchel (Inventory)", () => { Show(Screen.None); if (vr) ShardlightHUD.ShowHint("Hold your {left wrist} steady and look at the watch. Touch it with your right fingertip and slide to browse."); else wristInventory.ToggleDesktop(); });
                Button(p, "Settings", () => Show(Screen.Settings));
                Button(p, "Controls", () => Show(Screen.Controls));
                Button(p, "Echo Trial (Audio Only)", () => Show(Screen.EchoBriefing));
                Button(p, "Restart Area", () => Load(SceneManager.GetActiveScene().name, "RETURNING"));
                Button(p, "Main Menu", () => Load(mainMenuScene, "LEAVING THE RUINS"));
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
                        "Walk", "Left stick (where you look)", "Turn", "Right stick", "Teleport", "Aim left controller at the floor, click left stick",
                        "Climb", "Squeeze grip on a wall and pull", "Inventory", "Y opens; right stick chooses", "Take out", "A (again to put away)",
                        "Use", "Right trigger: shoot, throw, drink", "Melee", "Just swing the controller", "Pray", "Hold B", "Interact", "Right trigger", "Menu", "Left menu button"), 19, textColor, TextAlignmentOptions.TopLeft);
                    Label(cols, Keys("HANDS",
                        "Walk", "Right pinch, then drag like a joystick", "Turn", "Turn your body", "Climb", "Make a fist on a wall and pull",
                        "Items", "Look at your left wrist, right pinch + slide", "Take out", "Pinch the item and pull it away", "Bow", "Pinch the string, pull back, let go",
                        "Pray", "Press your palms together at your chest", "Start", "Raise one fist up, the other down"), 19, textColor, TextAlignmentOptions.TopLeft);
                }
                else
                    Label(ct, Keys(null,
                        "Move", "W A S D", "Look", "Mouse", "Sprint", ShardlightKeys.Name("Sprint") + " (uses stamina)", "Jump", ShardlightKeys.Name("Jump"),
                        "Climb", "Walk into a wall and hold W; " + ShardlightKeys.Name("Jump") + " leaps, S climbs down",
                        "Inventory", ShardlightKeys.Name("Inventory") + ", then mouse wheel to choose", "Hold item", ShardlightKeys.Name("Hold item"), "Use", "Left click: swing, shoot, throw, drink", "Aim", "Right click (bow and bombs)",
                        "Pray", ShardlightKeys.Name("Pray") + " (move to stand)", "Interact", ShardlightKeys.Name("Interact"), "Pause", "Esc or P", "Controls", ShardlightKeys.Name("Controls")), 21, textColor, TextAlignmentOptions.TopLeft);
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
                Toggle(ac, "Large menu text", "On", "Off", "bigText", 0);
                Button(ac, "Back", () => Show(Screen.Settings));
                break;
            case Screen.Loading:
                var lt = Label(page, loadTitle, 46, gold, TextAlignmentOptions.Center, FontStyles.Bold); lt.characterSpacing = 14; Place(lt.rectTransform, new Vector2(0, 60), new Vector2(1100, 70));
                var track = Img(Rect("Track", page), new Color(1, 1, 1, .12f)); Place(track.rectTransform, new Vector2(0, -10), new Vector2(620, 6));
                loadFill = Img(Rect("Fill", track.transform), gold); var fr = loadFill.rectTransform; fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0, .5f); fr.anchoredPosition = Vector2.zero; fr.sizeDelta = new Vector2(0, 6);
                string tip = Tips[UnityEngine.Random.Range(0, Tips.Length)];
                var tl = Label(page, tip, 22, textColor * .8f, TextAlignmentOptions.Center, FontStyles.Italic); Place(tl.rectTransform, new Vector2(0, -90), new Vector2(1000, 80));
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
                d.anchorMin = d.anchorMax = d.pivot = new Vector2(.5f, 0f); d.anchoredPosition = new Vector2(0, vr ? 140 : 170); d.sizeDelta = new Vector2(1100, 260);
                Img(d, panel); Img(Rect("Edge", d, new Vector2(0, 128), new Vector2(1100, 3)), gold);
                dlgName = Label(d, npc.npcName.ToUpper(), 22, gold, TextAlignmentOptions.TopLeft, FontStyles.Bold); Place(dlgName.rectTransform, new Vector2(0, 100), new Vector2(1040, 36));
                dlgText = Label(d, "", 26, textColor, TextAlignmentOptions.TopLeft); Place(dlgText.rectTransform, new Vector2(0, 20), new Vector2(1040, 110));
                dlgChoices = Rect("Choices", d, new Vector2(0, -85), new Vector2(1040, 70));
                var h = dlgChoices.gameObject.AddComponent<HorizontalLayoutGroup>(); h.spacing = 12; h.childForceExpandWidth = true; h.childControlWidth = h.childControlHeight = true;
                ShowLine(line);
                break;
        }
        ShardlightHUD.PlayChime(7);
    }

    // ---------------------------------------------------------------- dialogue
    public static void StartDialogue(NPCDialogue who)
    {
        var m = Instance; if (!m || who.lines == null || who.lines.Length == 0) return;
        m.npc = who; m.line = 0; m.Show(Screen.Dialogue);
    }

    void ShowLine(int i)
    {
        if (i < 0 || i >= npc.lines.Length) { var done = npc; Show(Screen.None); done.onFinished.Invoke(); return; }
        line = i; typed = 0f;
        var l = npc.lines[i];
        if (!string.IsNullOrEmpty(l.completeObjectiveId)) ShardlightHUD.CompleteObjective(l.completeObjectiveId);
        if (!string.IsNullOrEmpty(l.addObjectiveId)) ShardlightHUD.AddObjective(l.addObjectiveId, l.objectiveText);
        if (!string.IsNullOrEmpty(l.giveItemId)) Inventory.Add(l.giveItemId, l.giveItemName, l.giveItemDescription);
        foreach (Transform c in dlgChoices) Destroy(c.gameObject);
        if (l.choices != null && l.choices.Length > 0)
            for (int c = 0; c < l.choices.Length; c++) { var ch = l.choices[c]; Button(dlgChoices, (c + 1) + ". " + ch.text, () => ShowLine(ch.goTo)); }
        else Button(dlgChoices, vr ? "Continue" : "[E] Continue", Advance);
        ShardlightHUD.PlayChime(8);
        Narrator.Say(npc.npcName + ". " + l.text);
    }

    void Advance()
    {
        var l = npc.lines[line];
        if (dlgText.maxVisibleCharacters < l.text.Length) { typed = 9999f; return; }   // first press finishes the line
        if (l.choices == null || l.choices.Length == 0) ShowLine(l.next >= 0 ? l.next : l.next == -1 ? -1 : line + 1);
    }

    void Dialogue()
    {
        var l = npc.lines[line];
        dlgText.text = l.text;
        typed += Time.unscaledDeltaTime * 45f;                                 // typewriter
        dlgText.maxVisibleCharacters = Mathf.Min(l.text.Length, (int)typed);
        bool hasChoices = l.choices != null && l.choices.Length > 0;
        if (!vr && (interactIn.WasPressedThisFrame() || ShardlightKeys.Down("Interact")) && (!hasChoices || dlgText.maxVisibleCharacters < l.text.Length)) Advance();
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
    void Backdrop(float darkness, bool emblem)
    {
        Img(page, new Color(.03f, .03f, .06f, darkness));
        var glow = Img(Rect("Glow", page), new Color(gold.r, gold.g, gold.b, .12f)); glow.sprite = Glow(); glow.raycastTarget = false; Place(glow.rectTransform, new Vector2(0, 120), new Vector2(1500, 1100));
        for (int i = 0; i < 18; i++)   // drifting motes of shard light
        {
            var m = Rect("Mote", page); var im = Img(m, Color.clear); im.sprite = Diamond(); im.raycastTarget = false;
            float sz = UnityEngine.Random.Range(5f, 12f); Place(m, new Vector2(UnityEngine.Random.Range(-680f, 680f), UnityEngine.Random.Range(-480f, 480f)), new Vector2(sz, sz * 1.5f));
            motes.Add(m);
        }
        if (!emblem) return;
        var halo = Img(Rect("Halo", page), new Color(1f, .9f, .6f, .35f)); halo.sprite = Glow(); halo.raycastTarget = false; Place(halo.rectTransform, new Vector2(0, 345), new Vector2(320, 320)); emblemHalo = halo;
        var shard = Img(Rect("Emblem", page), gold); shard.sprite = Diamond(); shard.raycastTarget = false; Place(shard.rectTransform, new Vector2(0, 345), new Vector2(62, 110));
        var core = Img(Rect("Core", page), new Color(1f, .97f, .85f)); core.sprite = Diamond(); core.raycastTarget = false; Place(core.rectTransform, new Vector2(0, 345), new Vector2(24, 50));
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
    }
    static Sprite Diamond() => diamond ? diamond : diamond = Shape((u, v) => Mathf.Clamp01((1f - Mathf.Abs(u) - Mathf.Abs(v)) * 12f));
    static Sprite Glow() => glowDot ? glowDot : glowDot = Shape((u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 2f));
    static Sprite Shape(Func<float, float, float> alpha)
    {
        const int n = 64; var tex = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) tex.SetPixel(x, y, new Color(1, 1, 1, alpha((x + .5f) / n * 2f - 1f, (y + .5f) / n * 2f - 1f)));
        tex.Apply(); return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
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
        var op = SceneManager.LoadSceneAsync(scene); op.allowSceneActivation = false;
        for (float shown = 0f; op.progress < .9f || shown < 1.5f; shown += Time.unscaledDeltaTime)   // at least 1.5 s so the tip can be read
        {
            if (loadFill) loadFill.rectTransform.sizeDelta = new Vector2(620f * Mathf.Min(op.progress / .9f, shown / 1.5f), 6);
            yield return null;
        }
        Time.timeScale = 1f; op.allowSceneActivation = true;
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
    RectTransform Panel(Vector2 pos, Vector2 size, string title, string subtitle)
    {
        var p = Rect(title, page, pos, size);
        Img(p, panel); Img(Rect("Edge", p, new Vector2(0, size.y / 2f - 2f), new Vector2(size.x, 3)), gold);
        var v = p.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(48, 48, 36, 36); v.spacing = 14; v.childControlWidth = v.childControlHeight = true; v.childForceExpandHeight = false;
        Label(p, title, 44, gold, TextAlignmentOptions.Center, FontStyles.Bold).characterSpacing = 12;
        Label(p, subtitle, 18, textColor * .7f, TextAlignmentOptions.Center, FontStyles.Italic);
        // ornament: thin gold frame, a shard at each corner, and a line-shard-line divider
        var frame = p.gameObject.AddComponent<Outline>(); frame.effectColor = new Color(gold.r, gold.g, gold.b, .35f); frame.effectDistance = new Vector2(2, -2);
        foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
        {
            var d = Rect("Corner", p, Vector2.zero, new Vector2(18, 28)); d.anchorMin = d.anchorMax = c; d.anchoredPosition = Vector2.zero;
            d.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; Img(d, gold).sprite = Diamond();
        }
        var div = Rect("Divider", p, Vector2.zero, new Vector2(300, 14)); div.gameObject.AddComponent<LayoutElement>().preferredHeight = 14;
        Place(Img(Rect("L", div), new Color(gold.r, gold.g, gold.b, .5f)).rectTransform, new Vector2(-80, 0), new Vector2(140, 2));
        Place(Img(Rect("R", div), new Color(gold.r, gold.g, gold.b, .5f)).rectTransform, new Vector2(80, 0), new Vector2(140, 2));
        var dm = Img(Rect("Shard", div), gold); dm.sprite = Diamond(); Place(dm.rectTransform, Vector2.zero, new Vector2(10, 14));
        Narrator.Say(title + ". " + subtitle);
        return p;
    }

    Button Button(Transform parent, string text, UnityAction onClick)
    {
        var r = Rect(text, parent, Vector2.zero, new Vector2(300, 60));
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = 60;
        var img = Img(r, Color.white);
        var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = img;
        var cb = b.colors;                                                     // hover/press glow gold = visual feedback
        cb.normalColor = new Color(1, 1, 1, .07f); cb.highlightedColor = cb.selectedColor = new Color(gold.r, gold.g, gold.b, .35f);
        cb.pressedColor = new Color(gold.r, gold.g, gold.b, .65f); cb.fadeDuration = .08f; b.colors = cb;
        b.onClick.AddListener(() => ShardlightHUD.PlayChime(7));               // click sound = feedback
        b.onClick.AddListener(onClick);
        var t = Label(r, text, 24, textColor, TextAlignmentOptions.Center); Stretch(t.rectTransform);
        // hover / controller focus: small shards light up either side, and the narrator reads the label
        var marks = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            var mk = Rect("Mark", r, Vector2.zero, new Vector2(10, 16)); mk.anchorMin = mk.anchorMax = new Vector2(i, .5f); mk.anchoredPosition = new Vector2(i == 0 ? 16 : -16, 0);
            marks[i] = Img(mk, Color.clear); marks[i].sprite = Diamond(); marks[i].raycastTarget = false;
        }
        var et = r.gameObject.AddComponent<EventTrigger>();
        Action<EventTriggerType, bool> On = (type, lit) => { var e = new EventTrigger.Entry { eventID = type }; e.callback.AddListener(_ => { foreach (var mk in marks) mk.color = lit ? gold : Color.clear; if (lit) Narrator.Say(t.text); }); et.triggers.Add(e); };
        On(EventTriggerType.PointerEnter, true); On(EventTriggerType.Select, true); On(EventTriggerType.PointerExit, false); On(EventTriggerType.Deselect, false);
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
            b.GetComponentInChildren<TextMeshProUGUI>().text = label + ":  " + (PlayerPrefs.GetInt(key, def) == 1 ? on : off);
        });
    }

    void Cycle(Transform parent, string label, int[] values, string key, int def)   // click to step through the values
    {
        Button b = null;
        b = Button(parent, label + ":  " + PlayerPrefs.GetInt(key, def) + "°", () =>
        {
            int i = (Array.IndexOf(values, PlayerPrefs.GetInt(key, def)) + 1) % values.Length;
            PlayerPrefs.SetInt(key, values[i]); ApplySettings();
            b.GetComponentInChildren<TextMeshProUGUI>().text = label + ":  " + values[i] + "°";
        });
    }

    static RectTransform Rect(string name, Transform parent, Vector2 pos = default, Vector2 size = default)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false); r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }
    static void Place(RectTransform r, Vector2 pos, Vector2 size) { r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = pos; r.sizeDelta = size; }
    static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
    static Image Img(Component on, Color c) { var i = on.gameObject.AddComponent<Image>(); i.color = c; if (overlay) i.material = overlay; return i; }
    TextMeshProUGUI Label(Transform parent, string s, float size, Color c, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
    {
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(parent, false); if (font) t.font = font;
        t.text = s; t.fontSize = size * (vr ? 1.15f : 1f) * (PlayerPrefs.GetInt("bigText", 0) == 1 ? 1.2f : 1f); t.color = c; t.alignment = align; t.fontStyle = style; t.raycastTarget = false;
        if (overlay) t.fontMaterial.SetFloat("unity_GUIZTestMode", 8f);
        return t;
    }
}

/// Rebindable controls, saved per player. Desktop actions use a key; VR actions use a controller button.
/// Other scripts ask here instead of reading keys directly: ShardlightKeys.Down("Jump"), Held("Sprint"), VRPath("Pray").
public static class ShardlightKeys
{
    public static readonly (string name, Key key)[] DesktopActions =
        { ("Jump", Key.Space), ("Sprint", Key.LeftShift), ("Pray", Key.R), ("Hold item", Key.F), ("Inventory", Key.Tab), ("Interact", Key.E), ("Controls", Key.H) };
    public static readonly (string name, string button)[] VRActions = { ("Inventory", "Y"), ("Take out", "A"), ("Pray", "B") };
    static readonly (string label, string path)[] buttons =
    {
        ("A", "<XRController>{RightHand}/primaryButton"), ("B", "<XRController>{RightHand}/secondaryButton"),
        ("X", "<XRController>{LeftHand}/primaryButton"), ("Y", "<XRController>{LeftHand}/secondaryButton"),
        ("Right stick click", "<XRController>{RightHand}/{Primary2DAxisClick}"), ("Left stick click", "<XRController>{LeftHand}/{Primary2DAxisClick}"),
    };
    static readonly Dictionary<string, Key> keyCache = new Dictionary<string, Key>();
    static readonly Dictionary<string, string> vrCache = new Dictionary<string, string>();

    public static Key Get(string action)
    {
        if (keyCache.TryGetValue(action, out var k)) return k;
        var def = Array.Find(DesktopActions, a => a.name == action).key;
        return keyCache[action] = (Key)PlayerPrefs.GetInt("key_" + action, (int)def);
    }
    public static void Set(string action, Key key) { PlayerPrefs.SetInt("key_" + action, (int)key); keyCache[action] = key; }
    public static bool Down(string action) { var kb = Keyboard.current; var k = Get(action); return kb != null && k != Key.None && kb[k].wasPressedThisFrame; }
    public static bool Held(string action) { var kb = Keyboard.current; var k = Get(action); return kb != null && k != Key.None && kb[k].isPressed; }
    public static string Name(string action) { var k = Get(action); var kb = Keyboard.current; return kb != null && k != Key.None ? kb[k].displayName : k.ToString(); }

    public static string VRName(string action)
    {
        if (vrCache.TryGetValue(action, out var n)) return n;
        return vrCache[action] = PlayerPrefs.GetString("vr_" + action, Array.Find(VRActions, a => a.name == action).button);
    }
    /// The Input System path for a VR action's button, e.g. new InputAction("Pray", InputActionType.Button, ShardlightKeys.VRPath("Pray")).
    public static string VRPath(string action) { var n = VRName(action); return Array.Find(buttons, b => b.label == n).path ?? buttons[0].path; }
    public static void NextVR(string action)
    {
        int i = (Array.FindIndex(buttons, b => b.label == VRName(action)) + 1) % buttons.Length;
        PlayerPrefs.SetString("vr_" + action, buttons[i].label); vrCache[action] = buttons[i].label;
    }
    public static void ResetAll()
    {
        foreach (var a in DesktopActions) PlayerPrefs.DeleteKey("key_" + a.name);
        foreach (var a in VRActions) PlayerPrefs.DeleteKey("vr_" + a.name);
        keyCache.Clear(); vrCache.Clear();
    }
}

/// Screen narration (text to speech): reads menus, hints, objectives, dialogue and alerts aloud when it's turned on
/// in Settings > Accessibility. Uses the system's own voice on Windows (editor + PC), macOS and Android/Quest.
public static class Narrator
{
    public static bool On => PlayerPrefs.GetInt("narrate", 0) == 1;
    static float Rate => PlayerPrefs.GetFloat("narrateRate", 1f);
    static string last; static float lastTime;
    public static void Say(string text)
    {
        if (!On || string.IsNullOrWhiteSpace(text)) return;
        text = System.Text.RegularExpressions.Regex.Replace(text, @"<[^>]+>|[\{\}\[\]]", "").Replace("\n", ". ").Trim();
        if (text == last && Time.unscaledTime - lastTime < 1.5f) return;   // don't repeat the same line
        last = text; lastTime = Time.unscaledTime;
#if UNITY_ANDROID && !UNITY_EDITOR
        Android(text);
#elif UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        Run("powershell", "-NoProfile -WindowStyle Hidden -Command \"Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; $s.Rate = " + Mathf.RoundToInt((Rate - 1f) * 6f) + "; $s.Speak('" + text.Replace("'", "''").Replace("\"", "") + "')\"");
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        Run("say", "-r " + Mathf.RoundToInt(185f * Rate) + " \"" + text.Replace("\"", "") + "\"");
#endif
    }
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
    static System.Diagnostics.Process speaking;
    static void Run(string exe, string args)
    {
        try
        {
            if (speaking != null && !speaking.HasExited) speaking.Kill();   // the newest line interrupts the old one
            speaking = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Exception e) { Debug.LogWarning("[Narrator] " + e.Message); }
    }
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject tts; static volatile bool ready;
    class Init : AndroidJavaProxy { public Init() : base("android.speech.tts.TextToSpeech$OnInitListener") { } void onInit(int status) { ready = status == 0; } }
    static void Android(string text)
    {
        if (tts == null)
        {
            var activity = new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
            tts = new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, new Init());
        }
        if (!ready) return;   // the voice takes a moment to start the first time
        tts.Call<int>("setSpeechRate", Rate);
        tts.Call<int>("speak", text, 0, new AndroidJavaObject("java.util.HashMap"));   // 0 = interrupt what's being said
    }
#endif
}