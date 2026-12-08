using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// Rebindable controls, saved per player. Desktop actions use a key; VR actions use a controller button.
/// Other scripts ask here instead of reading keys directly: ShardlightKeys.Down("Jump"), Held("Sprint"), VRPath("Pray").
public static class ShardlightKeys
{
    public static readonly (string name, Key key)[] DesktopActions =
        { ("Jump", Key.Space), ("Sprint", Key.LeftShift), ("Pray", Key.R), ("Hold item", Key.F), ("Inventory", Key.Tab), ("Interact", Key.E), ("Controls", Key.H) };
    public static readonly (string name, string button)[] VRActions = { ("Pray", "B") };   // items now come from holsters on your body (no buttons needed)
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