using UnityEngine;

/// Saves the player's progress here when they walk within Radius (or into this object's trigger collider).
/// Continue from the main menu, being caught, or "Restart from checkpoint" brings them back to the latest one.
/// The arrow shows which way the player will face.
public class Checkpoint : MonoBehaviour
{
    public float radius = 2.5f;
    public bool showMessage = true;
    bool saved;

    void Update()
    {
        if (saved || (GetComponent<Collider>() && GetComponent<Collider>().isTrigger)) return;
        var p = Story.PlayerPosition();
        if (new Vector2(p.x - transform.position.x, p.z - transform.position.z).magnitude < radius) Save();
    }
    void OnTriggerEnter(Collider c) { if (!saved && Story.IsPlayer(c)) Save(); }

    void Save()
    {
        saved = true;
        Story.SaveCheckpoint(transform);
        if (showMessage) ShardlightHUD.ShowHint("Progress saved.", 2f);
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        Gizmos.color = new Color(.55f, .82f, 1f, .8f);
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 1.5f);
    }
#endif
}
