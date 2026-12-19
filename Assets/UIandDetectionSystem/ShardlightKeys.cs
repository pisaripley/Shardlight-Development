using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

/// Rebindable controls, saved per player. Desktop actions use a key; VR actions use a controller button.
/// Other scripts ask here instead of reading keys directly: ShardlightKeys.Down("Jump"), Held("Sprint"), VRPath("Pray").
/// Gamepads (DualSense, DualShock, Xbox...) work alongside the keys: Cross/A jump, Circle/B pray (hold), Triangle/Y put away,
/// Square/X interact, L3 sprint, Create/View inventory bar, touchpad controls. Prompts show the right button names
/// for whichever the player touched last (keyboard or controller).
public static class ShardlightKeys
{
    public static readonly (string name, Key key)[] DesktopActions =
        { ("Jump", Key.Space), ("Sprint", Key.LeftShift), ("Pray", Key.R), ("Hold item", Key.F), ("Inventory", Key.Tab), ("Interact", Key.E), ("Controls", Key.H) };
    public static readonly (string name, string button)[] VRActions = { ("Pray", "B"), ("Inventory", "Y") };   // hold Inventory to open the item wheel (hand tracking uses body holsters)
    static readonly (string label, string path)[] buttons =
    {
        ("A", "<XRController>{RightHand}/primaryButton"), ("B", "<XRController>{RightHand}/secondaryButton"),
        ("X", "<XRController>{LeftHand}/primaryButton"), ("Y", "<XRController>{LeftHand}/secondaryButton"),
        ("Right stick click", "<XRController>{RightHand}/{Primary2DAxisClick}"), ("Left stick click", "<XRController>{LeftHand}/{Primary2DAxisClick}"),
    };
    // ---- gamepad
    static ButtonControl Pad(string action)
    {
        var g = Gamepad.current; if (g == null) return null;
        switch (action)
        {
            case "Jump": return g.buttonSouth;
            case "Sprint": return g.leftStickButton;
            case "Pray": return g.buttonEast;
            case "Hold item": return g.buttonNorth;
            case "Inventory": return g.selectButton;
            case "Interact": return g.buttonWest;
            case "Controls": return g is DualShockGamepad ps ? ps.touchpadButton : null;
            default: return null;
        }
    }
    static string PadName(string action)
    {
        bool ps = Gamepad.current is DualShockGamepad;
        switch (action)
        {
            case "Jump": return ps ? "Cross" : "A";
            case "Sprint": return ps ? "L3" : "LS";
            case "Pray": return ps ? "Circle" : "B";
            case "Hold item": return ps ? "Triangle" : "Y";
            case "Inventory": return ps ? "Create" : "View";
            case "Interact": return ps ? "Square" : "X";
            case "Controls": return ps ? "Touchpad" : "";
            default: return "";
        }
    }
    /// True when the player last used a controller (so prompts show controller buttons).
    public static bool UsingGamepad { get { Track(); return usingPad; } }
    /// True when the connected controller is a PlayStation one (DualSense / DualShock).
    public static bool PlayStation => Gamepad.current is DualShockGamepad;
    static bool usingPad, padStarted; static int trackedFrame = -1;
    static void Track()
    {
        if (trackedFrame == Time.frameCount) return; trackedFrame = Time.frameCount;
        if (!padStarted)
        {   // a controller already connected (USB or Bluetooth) starts the game in controller mode
            padStarted = true; usingPad = Gamepad.current != null;
            InputSystem.onDeviceChange += (d, c) => { if (d is Gamepad && (c == InputDeviceChange.Added || c == InputDeviceChange.Reconnected)) usingPad = true; };
        }
        var g = Gamepad.current; var kb = Keyboard.current; var m = Mouse.current;
        if (g != null && (g.buttonSouth.wasPressedThisFrame || g.buttonEast.wasPressedThisFrame || g.buttonWest.wasPressedThisFrame || g.buttonNorth.wasPressedThisFrame
            || g.leftShoulder.wasPressedThisFrame || g.rightShoulder.wasPressedThisFrame || g.leftTrigger.wasPressedThisFrame || g.rightTrigger.wasPressedThisFrame
            || g.startButton.wasPressedThisFrame || g.dpad.ReadValue().sqrMagnitude > .25f || g.leftStick.ReadValue().sqrMagnitude > .25f || g.rightStick.ReadValue().sqrMagnitude > .25f))
            usingPad = true;
        else if ((kb != null && kb.anyKey.wasPressedThisFrame) || (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame || m.delta.ReadValue().sqrMagnitude > 900f)))   // only a real mouse sweep or click, not a bumped desk
            usingPad = false;
    }

    static readonly Dictionary<string, Key> keyCache = new Dictionary<string, Key>();
    static readonly Dictionary<string, string> vrCache = new Dictionary<string, string>();

    public static Key Get(string action)
    {
        if (keyCache.TryGetValue(action, out var k)) return k;
        var def = Array.Find(DesktopActions, a => a.name == action).key;
        return keyCache[action] = (Key)PlayerPrefs.GetInt("key_" + action, (int)def);
    }
    public static void Set(string action, Key key) { PlayerPrefs.SetInt("key_" + action, (int)key); keyCache[action] = key; }
    public static bool Down(string action) { var kb = Keyboard.current; var k = Get(action); var p = Pad(action); return (kb != null && k != Key.None && kb[k].wasPressedThisFrame) || (p != null && p.wasPressedThisFrame); }
    public static bool Held(string action) { var kb = Keyboard.current; var k = Get(action); var p = Pad(action); return (kb != null && k != Key.None && kb[k].isPressed) || (p != null && p.isPressed); }
    public static string Name(string action)
    {
        if (UsingGamepad && PadName(action) != "") return PadName(action);
        var k = Get(action); var kb = Keyboard.current; return kb != null && k != Key.None ? kb[k].displayName : k.ToString();
    }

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