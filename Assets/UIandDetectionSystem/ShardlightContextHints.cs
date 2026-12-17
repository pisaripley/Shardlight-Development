// Fills the HUD hint panel's second line with what's around you. Runs by itself; nothing to add to scenes.
//   Near something you can use (and facing it):  "Apple   E Eat"  /  "+10% health · +25% stamina"
//   Holding an item (desktop):                    "R2 Shoot   L2 Aim   Triangle Put away"
// Button names follow what the player last touched: keyboard, PlayStation (Cross/Square...) or Xbox (A/X...). VR says trigger.
using UnityEngine;

public class ShardlightContextHints : MonoBehaviour
{
    public static float range = 2.6f;   // metres

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { var go = new GameObject("Context Hints"); DontDestroyOnLoad(go); go.AddComponent<ShardlightContextHints>(); }

    void Update()
    {
        if (ShardlightMenus.IsOpen || !Camera.main) return;
        bool vr = Project.Forest.PlayerRuntimeMode.VRActive;
        var cam = Camera.main.transform;

        // 1) the thing you're next to and facing
        ShardlightInteractable best = null; float bestScore = float.MaxValue;
        foreach (var i in ShardlightInteractable.All)
        {
            if (!i || !i.isActiveAndEnabled) continue;
            Vector3 to = i.transform.position - cam.position;
            float d = to.magnitude; if (d > range) continue;
            float angle = Vector3.Angle(cam.forward, to); if (angle > (vr ? 50f : 35f)) continue;
            float score = d + angle * .03f;                       // closest, then most in front
            if (score < bestScore) { bestScore = score; best = i; }
        }
        if (best)
        {
            string act = best.Usable && best.Verb != "" ? "   " + Button("Interact", vr) + " " + best.Verb : "";
            if (vr && best.Usable && best.kind == ShardlightInteractable.Kind.Food && best.eatByMouth) act += "  <size=85%>(or bring it to your mouth)</size>";
            string line = "{" + best.displayName + "}" + act + (string.IsNullOrEmpty(best.EffectText) ? "" : "\n<size=85%><alpha=#DD>" + best.EffectText + "</size>");
            if (vr) VRWorldPrompt.Show(best, line);   // VR: floats above the thing itself, not in the HUD corner
            else ShardlightHUD.SetContext(line);
            return;
        }

        // 2) desktop: what your buttons do with what you're holding
        if (vr) return;
        string held = WristInventory.HeldKind;
        bool pad = ShardlightKeys.UsingGamepad, ps = ShardlightKeys.PlayStation;
        string use = pad ? (ps ? "R2" : "RT") : "Click", aim = pad ? (ps ? "L2" : "LT") : "Right click", away = "{" + ShardlightKeys.Name("Hold item") + "} Put away";
        switch (held)
        {
            case "bow":    ShardlightHUD.SetContext("{" + use + "} Shoot" + "   {" + aim + "} Aim   " + away); break;
            case "bomb":   ShardlightHUD.SetContext("{" + use + "} Throw" + "   {" + aim + "} Aim   " + away); break;
            case "sword":  ShardlightHUD.SetContext("{" + use + "} Swing" + "   " + away); break;
            case "torch":  ShardlightHUD.SetContext("{" + use + "} Swing" + "   " + away); break;
            case "potion": ShardlightHUD.SetContext("{" + use + "} Drink" + "   " + away); break;
            case null: break;
            default:       ShardlightHUD.SetContext(away); break;
        }
    }

    static string Button(string action, bool vr) => vr ? (QuestHands.Tracked ? "{Right middle pinch}" : "{Trigger}") : "{" + ShardlightKeys.Name(action) + "}";
}