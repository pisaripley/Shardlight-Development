using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// A barred gate (portcullis / grate) that needs a key from the player's gear.
/// Interact (E / Square / X on Xbox / VR trigger) while you carry the key: it rumbles up and stays open.
/// Without the key you get "Locked: needs the Dungeon Key". Remembers being opened across saves.
/// Put it on the gate object (with its collider); "Bars" is the part that slides (the gate itself if empty).
public class ShardlightLockedGate : MonoBehaviour, IInteractable
{
    [Tooltip("Item id of the key in the player's gear (the same id you gave the key's Shardlight Interactable).")]
    public string keyId = "dungeon_key";
    public string keyName = "Dungeon Key";
    [Tooltip("What the prompt calls this gate.")] public string gateName = "grate";
    [Tooltip("The part that slides up. Empty = this object.")] public Transform bars;
    public float openHeight = 3.2f, openSeconds = 2.2f;
    [Tooltip("Keep the key after unlocking (off = it's used up).")] public bool keepKey = true;
    [Tooltip("Stays open after saving and reloading.")] public bool remember = true;
    public UnityEvent onOpened;

    bool open, moving;
    string Flag => "gate." + gameObject.scene.name + "." + name;
    bool HasKey => string.IsNullOrEmpty(keyId) || Inventory.Has(keyId);

    public string Prompt => open || moving ? "" : HasKey ? "Unlock the " + gateName : "Locked: needs the " + keyName;

    void Start()
    {
        if (!bars) bars = transform;
        if (remember && Story.Has(Flag)) { bars.position += Vector3.up * openHeight; SetBlocking(false); open = true; }
    }

    public void Interact()
    {
        if (open || moving) return;
        if (!HasKey) { ShardlightHUD.ShowHint("The " + gateName + " is locked. Find the {" + keyName + "}.", 4f); return; }
        StartCoroutine(Raise());
    }

    /// Opens it without a key (for story events).
    public void Open() { if (!open && !moving) StartCoroutine(Raise()); }

    IEnumerator Raise()
    {
        moving = true;
        ShardlightHUD.PlayChime(2);
        ShardlightHUD.ShowHint("The " + gateName + " grinds open.", 3f);
        if (!keepKey && !string.IsNullOrEmpty(keyId)) Inventory.Items.RemoveAll(i => i.id == keyId);
        Vector3 from = bars.position, to = from + Vector3.up * openHeight;
        for (float t = 0f; t < openSeconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / openSeconds);
            bars.position = Vector3.Lerp(from, to, k) + Vector3.right * Mathf.Sin(t * 40f) * .004f * (1f - k);   // heavy iron: a slight judder as it lifts
            yield return null;
        }
        bars.position = to;
        SetBlocking(false);
        open = true; moving = false;
        if (remember) Story.Set(Flag);
        onOpened?.Invoke();
    }

    void SetBlocking(bool on)
    {
        foreach (var c in GetComponentsInChildren<Collider>()) if (!c.isTrigger) c.enabled = on;
        // keep one trigger so it can still be found (prompt goes blank once open)
    }
}
