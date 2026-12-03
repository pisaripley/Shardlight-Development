using System;
using System.Collections.Generic;
using UnityEngine;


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
