// One component for everything the player can use in the world. Add and edit them with Tools > Shardlight > Interactables.
//
//   Item   - a pickup that goes to the player's gear (weapons go to their holster: sword, bow, bombs, torch, potion, key...)
//   Food   - eat it: heals and restores stamina. VR: grab it and bring it to your mouth (or point + trigger). Desktop: E.
//   Plant  - pick from it (berries, herbs, mushrooms): eat on the spot or keep as an item; it grows back after a while.
//   Chest  - open it to find items, weapons, arrows. Can be locked (needs a key). Remembers being opened.
// Works with the game's Interact button (E / gamepad X / right trigger), so the prompt shows up by itself.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class ShardlightInteractable : MonoBehaviour, IInteractable
{
    public enum Kind { Item, Food, Plant, Chest }
    public Kind kind = Kind.Food;
    public string displayName = "Apple";

    [Tooltip("Item: what goes into the player's gear. Plant: what they keep if 'Keep As Item' is on. A name containing sword, bow, bomb, torch, potion or key goes to that holster.")]
    public string itemId = "";
    [TextArea(1, 3)] public string description = "";
    public Sprite icon;

    [Tooltip("Food / Plant: health restored (0.1 = a tenth of the bar).")] [Range(0f, 1f)] public float heal = .1f;
    [Tooltip("Food / Plant: stamina restored.")] [Range(0f, 1f)] public float stamina = .2f;
    [Tooltip("Food / Plant: shown when eaten (leave empty for none).")] public string eatMessage = "";
    [Tooltip("Food: VR players can grab it and bring it to their mouth.")] public bool eatByMouth = true;
    [Tooltip("Plant: seconds until it can be picked again.")] public float regrowSeconds = 90f;
    [Tooltip("Plant: the part that disappears when picked (berries, flowers). Empty = the whole thing hides.")] public GameObject produce;
    [Tooltip("Plant: keep it (goes to the pouch) instead of eating it on the spot.")] public bool keepAsItem;

    [Serializable] public class Loot
    {
        public string itemId = "health_potion", name = "Health Potion";
        [TextArea(1, 2)] public string description = "";
        [Range(0f, 1f)] public float chance = 1f;
        [Tooltip("Extra arrows found (0 = none).")] public int arrows;
    }
    [Tooltip("Chest: what can be inside. Each line rolls its own chance.")] public List<Loot> loot = new List<Loot>();
    [Tooltip("Chest: item id of the key needed (empty = not locked).")] public string needsKey = "";
    [Tooltip("Chest: the lid that swings open (a child named 'Lid' is found by itself).")] public Transform lid;
    public float lidOpenAngle = -105f;
    [Tooltip("Chest: stays open/empty after saving and reloading.")] public bool remember = true;
    [HideInInspector] public string saveId = "";

    [Tooltip("When the game starts: food and items fall with physics; chests and plants snap straight down onto the ground.")] public bool dropToGround = true;
    [Tooltip("Optional: a HUD objective this completes.")] public string completesObjective = "";
    public UnityEvent onUsed;

    bool opened, growing; float regrowAt; Behaviour grab;

    /// Every interactable in the loaded scenes (for the info card that shows what something does when you're near it).
    public static readonly List<ShardlightInteractable> All = new List<ShardlightInteractable>();
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    /// What using it does, for the info card: "+10% health  ·  +25% stamina", "Locked: needs Ancient Key"...
    public string EffectText
    {
        get
        {
            switch (kind)
            {
                case Kind.Food: return Restores() + (heal < .05f && stamina <= 0f && !string.IsNullOrEmpty(eatMessage) ? "\n<size=80%>" + eatMessage + "</size>" : "");
                case Kind.Plant:
                    if (growing) return $"Growing back ({Mathf.CeilToInt(regrowAt - Time.time)} s)";
                    return (keepAsItem ? "Keep it: goes to your gear" : Restores()) + (regrowSeconds > 0f ? $"\n<size=80%>Grows back in {regrowSeconds:0} s</size>" : "");
                case Kind.Item: return (string.IsNullOrEmpty(description) ? "" : description + "\n") + "<size=80%>Goes to " + Where(itemId + " " + displayName) + "</size>";
                default:
                    if (opened) return "Already opened";
                    if (Locked) return "Locked: needs " + KeyName;
                    return "Open it to see what's inside";
            }
        }
    }
    string Restores() { var p = new List<string>(); if (heal > 0f) p.Add($"+{heal * 100f:0}% health"); if (stamina > 0f) p.Add($"+{stamina * 100f:0}% stamina"); return p.Count > 0 ? string.Join("   ·   ", p) : "No effect"; }
    /// The verb for the button hint: Eat, Pick, Pick up, Open...
    public string Verb => kind == Kind.Item ? "Pick up" : kind == Kind.Food ? "Eat" : kind == Kind.Plant ? (keepAsItem ? "Pick" : "Eat") : (opened || Locked ? "" : "Open");
    public bool Usable => !(kind == Kind.Plant && growing) && !(kind == Kind.Chest && (opened || Locked));
    static string Where(string s)
    {
        s = s.ToLowerInvariant();
        if (!Project.Forest.PlayerRuntimeMode.VRActive) return "your hotbar";
        return s.Contains("bow") ? "beside your right shoulder" : s.Contains("sword") ? "your left hip" : s.Contains("torch") ? "your right hip"
             : s.Contains("bomb") ? "the left of your belt" : s.Contains("potion") ? "the right of your belt" : "your chest pouch";
    }

    public string Prompt
    {
        get
        {
            switch (kind)
            {
                case Kind.Item: return "Pick up " + displayName;
                case Kind.Food: return "Eat " + displayName;
                case Kind.Plant: return growing ? displayName + " (growing back)" : (keepAsItem ? "Pick " : "Eat ") + displayName;
                default: return opened ? "Empty " + displayName.ToLowerInvariant() : Locked ? "Locked: needs " + KeyName : "Open " + displayName.ToLowerInvariant();
            }
        }
    }
    bool Locked => !string.IsNullOrEmpty(needsKey) && !Inventory.Has(needsKey);
    string KeyName { get { foreach (var i in Inventory.Items) if (i.id == needsKey) return i.name; return needsKey.Replace('_', ' '); } }
    string Flag => "chest." + (string.IsNullOrEmpty(saveId) ? gameObject.scene.name + "." + name : saveId);

    void Awake()
    {
        if (!GetComponentInChildren<Collider>()) { var b = Bounds(); var bc = gameObject.AddComponent<BoxCollider>(); bc.center = transform.InverseTransformPoint(b.center); bc.size = Vector3.Scale(b.size, Inv(transform.lossyScale)); }
        if (kind == Kind.Item && !string.IsNullOrEmpty(itemId) && Inventory.Has(itemId)) gameObject.SetActive(false);   // already collected
        if (kind == Kind.Chest)
        {
            if (!lid) lid = transform.Find("Lid");
            if (remember && Story.Has(Flag)) { opened = true; if (lid) lid.localRotation = Quaternion.Euler(lidOpenAngle, 0, 0) * lid.localRotation; }
        }
    }

    void Start()
    {
        if (dropToGround && gameObject.activeInHierarchy)
        {
            if (kind == Kind.Food || kind == Kind.Item) Fall();
            else SnapToGround(this);
        }
        if (kind == Kind.Food && eatByMouth && Project.Forest.PlayerRuntimeMode.VRActive)   // VR: pick it up like any object
        {
            Fall();
            grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            if (!grab) grab = gameObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        }
    }

    void Update()
    {
        if (growing && Time.time >= regrowAt) { growing = false; Show(true); }
        if (grab && ((UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable)grab).isSelected && Camera.main
            && Vector3.Distance(transform.position, Camera.main.transform.position) < .2f)
            Interact();   // brought to the mouth
    }

    public void Interact()
    {
        switch (kind)
        {
            case Kind.Item:
                if (string.IsNullOrEmpty(itemId)) return;
                Inventory.Add(itemId, displayName, description, !Project.Forest.PlayerRuntimeMode.VRActive, icon);   // (VR: the holster tells you where it went)
                ShardlightHUD.PlayChime(2); Done(); gameObject.SetActive(false); break;
            case Kind.Food:
                Eat(); Done(); gameObject.SetActive(false); break;
            case Kind.Plant:
                if (growing) return;
                if (keepAsItem && !string.IsNullOrEmpty(itemId)) { Inventory.Add(itemId, displayName, description, true, icon); ShardlightHUD.PlayChime(2); }
                else Eat();
                growing = regrowSeconds > 0f; regrowAt = Time.time + regrowSeconds; Show(false); Done();
                if (regrowSeconds <= 0f) gameObject.SetActive(false);
                break;
            case Kind.Chest:
                if (opened) return;
                if (Locked) { ShardlightHUD.ShowHint("It's locked. You need the {" + KeyName + "}.", 3f); return; }
                opened = true; if (remember) Story.Set(Flag);
                StartCoroutine(Open()); break;
        }
    }

    void Eat()
    {
        ShardSfx.Eat(name);
        ShardlightHUD.Heal(heal);
        ShardlightHUD.Stamina = Mathf.Clamp01(ShardlightHUD.Stamina + stamina);
        ShardlightHUD.PlayChime(5);
        if (!string.IsNullOrEmpty(eatMessage)) ShardlightHUD.ShowHint(eatMessage, 2.5f);
    }

    IEnumerator Open()
    {
        if (lid)   // the lid swings up
        {
            var from = lid.localRotation; var to = Quaternion.Euler(lidOpenAngle, 0, 0) * from;
            for (float t = 0f; t < 1f; t += Time.deltaTime / .6f) { lid.localRotation = Quaternion.Slerp(from, to, 1f - (1f - t) * (1f - t)); yield return null; }
            lid.localRotation = to;
        }
        var found = new List<string>(); int arrows = 0;
        foreach (var l in loot)
        {
            if (UnityEngine.Random.value > l.chance) continue;
            if (!string.IsNullOrEmpty(l.itemId) && !Inventory.Has(l.itemId)) { Inventory.Add(l.itemId, l.name, l.description, false); found.Add(l.name); }
            arrows += l.arrows;
        }
        if (arrows > 0) { WristInventory.AddArrows(arrows); found.Add(arrows + " arrows"); }
        ShardlightHUD.PlayChime(found.Count > 0 ? 4 : 1);
        ShardlightHUD.ShowHint(found.Count > 0 ? "Found: {" + string.Join("}, {", found) + "}" : "It's empty.", 3.5f);
        Done();
    }

    void Done()
    {
        if (!string.IsNullOrEmpty(completesObjective)) ShardlightHUD.CompleteObjective(completesObjective);
        onUsed.Invoke();
    }

    void Show(bool on)
    {
        if (produce) { produce.SetActive(on); return; }
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = on;
    }

    void Fall()   // real physics: drops and settles on whatever is below
    {
        foreach (var mc in GetComponentsInChildren<MeshCollider>()) mc.convex = true;   // moving objects need convex colliders
        foreach (var c in GetComponentsInChildren<Collider>()) c.isTrigger = false;
        var rb = GetComponent<Rigidbody>(); if (!rb) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false; rb.useGravity = true; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // small things don't slip through the floor
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    /// Moves something straight down until its bottom rests on the ground (no physics). Used for chests and plants,
    /// and by the editor tool's "Drop selected to ground". Returns false if there's no ground below.
    public static bool SnapToGround(Component c)
    {
        var t = c.transform; var own = c.GetComponentsInChildren<Collider>();
        var rs = c.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return false;
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        var from = new Vector3(b.center.x, b.max.y + .05f, b.center.z);
        float best = float.MaxValue; Vector3 point = default;
        foreach (var h in Physics.RaycastAll(from, Vector3.down, 1000f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (System.Array.IndexOf(own, h.collider) >= 0) continue;                 // not ourselves
            if (h.distance < best) { best = h.distance; point = h.point; }
        }
        if (best == float.MaxValue) return false;
        t.position += Vector3.up * (point.y - b.min.y);
        return true;
    }

    Bounds Bounds()
    {
        var rs = GetComponentsInChildren<Renderer>(); var b = new Bounds(transform.position, Vector3.one * .2f);
        for (int i = 0; i < rs.Length; i++) if (i == 0) b = rs[i].bounds; else b.Encapsulate(rs[i].bounds);
        return b;
    }
    static Vector3 Inv(Vector3 v) => new Vector3(1f / Mathf.Max(1e-4f, v.x), 1f / Mathf.Max(1e-4f, v.y), 1f / Mathf.Max(1e-4f, v.z));

    // ---------------------------------------------------------------- ready-made types (used by the editor tool)
    public class Preset
    {
        public Kind kind; public string name, id, description, message; public float heal, stamina, regrow; public bool keep; public string key;
        public Color colour; public PrimitiveType shape; public Vector3 size; public Loot[] loot;
    }
    static Loot L(string id, string name, float chance, int arrows = 0) => new Loot { itemId = id, name = name, chance = chance, arrows = arrows };
    public static readonly Preset[] Presets =
    {
        // food
        new Preset { kind = Kind.Food, name = "Apple",       heal = .10f, stamina = .25f, colour = new Color(.75f, .12f, .1f), shape = PrimitiveType.Sphere,  size = new Vector3(.08f, .08f, .08f) },
        new Preset { kind = Kind.Food, name = "Bread",       heal = .20f, stamina = .30f, colour = new Color(.78f, .55f, .28f), shape = PrimitiveType.Capsule, size = new Vector3(.12f, .08f, .12f) },
        new Preset { kind = Kind.Food, name = "Cheese",      heal = .15f, stamina = .15f, colour = new Color(.95f, .80f, .30f), shape = PrimitiveType.Cylinder, size = new Vector3(.14f, .04f, .14f) },
        new Preset { kind = Kind.Food, name = "Cooked Meat", heal = .35f, stamina = .20f, colour = new Color(.45f, .22f, .10f), shape = PrimitiveType.Capsule, size = new Vector3(.09f, .11f, .09f), message = "Warm and filling." },
        new Preset { kind = Kind.Food, name = "Raw Meat",    heal = .04f, stamina = 0f,   colour = new Color(.80f, .30f, .32f), shape = PrimitiveType.Capsule, size = new Vector3(.09f, .11f, .09f), message = "Raw... your stomach turns. Cook it next time." },
        new Preset { kind = Kind.Food, name = "Fish",        heal = .20f, stamina = .10f, colour = new Color(.55f, .62f, .70f), shape = PrimitiveType.Capsule, size = new Vector3(.06f, .14f, .06f) },
        new Preset { kind = Kind.Food, name = "Honey Jar",   heal = .10f, stamina = .40f, colour = new Color(.95f, .62f, .10f), shape = PrimitiveType.Cylinder, size = new Vector3(.08f, .06f, .08f), message = "Sweet. You feel lighter on your feet." },
        // plants
        new Preset { kind = Kind.Plant, name = "Berry Bush",      heal = .06f, stamina = .15f, regrow = 90f,  colour = new Color(.20f, .45f, .18f), shape = PrimitiveType.Sphere, size = new Vector3(.7f, .5f, .7f) },
        new Preset { kind = Kind.Plant, name = "Healing Herb",    heal = .20f, stamina = 0f,   regrow = 120f, colour = new Color(.35f, .70f, .35f), shape = PrimitiveType.Capsule, size = new Vector3(.12f, .15f, .12f) },
        new Preset { kind = Kind.Plant, name = "Glowcap Mushroom",heal = .05f, stamina = .30f, regrow = 60f,  colour = new Color(.55f, .75f, 1f),  shape = PrimitiveType.Capsule, size = new Vector3(.1f, .07f, .1f) },
        new Preset { kind = Kind.Plant, name = "Moonpetal",       keep = true, id = "moonpetal", description = "A pale flower that only opens in the dark.", regrow = 0f, colour = new Color(.85f, .85f, 1f), shape = PrimitiveType.Sphere, size = new Vector3(.08f, .08f, .08f) },
        // items and weapons
        new Preset { kind = Kind.Item, name = "Iron Sword",    id = "sword_iron",    description = "A plain, sharp blade.", colour = new Color(.75f, .76f, .80f), shape = PrimitiveType.Cube, size = new Vector3(.05f, .9f, .02f) },
        new Preset { kind = Kind.Item, name = "Hunting Bow",   id = "bow_hunting",   description = "Draw it from beside your right shoulder.", colour = new Color(.45f, .30f, .16f), shape = PrimitiveType.Cylinder, size = new Vector3(.04f, .55f, .04f) },
        new Preset { kind = Kind.Item, name = "Bombs",         id = "bomb_pouch",    description = "Light, throw, step back.", colour = new Color(.15f, .15f, .17f), shape = PrimitiveType.Sphere, size = new Vector3(.12f, .12f, .12f) },
        new Preset { kind = Kind.Item, name = "Torch",         id = "torch",         description = "Lights the dark and scares nothing.", colour = new Color(.5f, .33f, .18f), shape = PrimitiveType.Cylinder, size = new Vector3(.05f, .3f, .05f) },
        new Preset { kind = Kind.Item, name = "Health Potion", id = "health_potion", description = "Drink it: raise it to your mouth.", colour = new Color(.85f, .15f, .2f), shape = PrimitiveType.Capsule, size = new Vector3(.07f, .08f, .07f) },
        new Preset { kind = Kind.Item, name = "Ancient Key",   id = "ancient_key",   description = "Heavy and cold. It opens something old.", colour = new Color(.85f, .66f, .25f), shape = PrimitiveType.Cube, size = new Vector3(.03f, .15f, .02f) },
        new Preset { kind = Kind.Item, name = "Rune Stone",    id = "rune_stone",    description = "Warm to the touch, faintly glowing.", colour = new Color(.4f, .7f, 1f), shape = PrimitiveType.Sphere, size = new Vector3(.1f, .1f, .1f) },
        // chests
        new Preset { kind = Kind.Chest, name = "Chest",        colour = new Color(.42f, .27f, .14f), loot = new[] { L("health_potion", "Health Potion", .6f), L("", "Arrows", 1f, 6), L("bomb_pouch", "Bombs", .3f) } },
        new Preset { kind = Kind.Chest, name = "Weapon Chest", colour = new Color(.32f, .22f, .14f), loot = new[] { L("sword_iron", "Iron Sword", .7f), L("bow_hunting", "Hunting Bow", .5f), L("", "Arrows", 1f, 10) } },
        new Preset { kind = Kind.Chest, name = "Rare Chest",   colour = new Color(.20f, .25f, .40f), loot = new[] { L("rune_stone", "Rune Stone", 1f), L("health_potion", "Health Potion", 1f), L("", "Arrows", 1f, 12) } },
        new Preset { kind = Kind.Chest, name = "Locked Chest", colour = new Color(.30f, .18f, .10f), key = "ancient_key", loot = new[] { L("sword_iron", "Iron Sword", 1f), L("health_potion", "Health Potion", 1f), L("", "Arrows", 1f, 15) } },
    };

    /// Set this component up from a ready-made type (the editor tool calls this).
    public void Apply(Preset p)
    {
        kind = p.kind; displayName = p.name; itemId = p.id ?? ""; description = p.description ?? ""; eatMessage = p.message ?? "";
        heal = p.heal; stamina = p.stamina; regrowSeconds = p.regrow; keepAsItem = p.keep; needsKey = p.key ?? "";
        loot = new List<Loot>();
        if (p.loot != null) foreach (var l in p.loot) loot.Add(new Loot { itemId = l.itemId, name = l.name, description = l.description, chance = l.chance, arrows = l.arrows });
    }
}