// Distinct sounds for menus, eating/drinking and weapon hits. Each looks for your own recording first
// (Assets/Resources/Audio/<name>, with _1, _2 ... variations) and otherwise uses a sound made in code:
//   UI_Move, UI_Select, UI_Back, UI_Open
//   Eat_Apple, Eat_Fish, Eat_Bread, Eat_Meat, Eat_Potion (the item's name decides which; unknown food = Eat_Food)
//   Hit_Sword_Stone, Hit_Sword_Wood, Hit_Sword_Metal, Hit_Sword_Soft, Hit_Arrow_Stone, Hit_Arrow_Wood, ... Hit_Bomb_*
using UnityEngine;

public static class ShardSfx
{
    static float lastUi;

    public static void UI(string kind)
    {
        if (Time.unscaledTime - lastUi < .04f) return; lastUi = Time.unscaledTime;
        string key = "UI_" + Cap(kind);
        if (ShardAudio.Play(key, null, ShardAudio.Bus.Sfx, .6f, 0f)) return;
        ShardAudio.PlayClip(kind == "move" ? Move : kind == "back" ? Back : kind == "open" ? Open : Select, null, ShardAudio.Bus.Sfx, .55f);
    }

    public static void Eat(string item)
    {
        string n = (item ?? "").ToLowerInvariant();
        string food = n.Contains("apple") || n.Contains("pear") ? "Apple" : n.Contains("fish") ? "Fish" : n.Contains("bread") || n.Contains("loaf") ? "Bread"
                    : n.Contains("meat") || n.Contains("leg") || n.Contains("ham") ? "Meat" : n.Contains("potion") || n.Contains("drink") || n.Contains("water") || n.Contains("wine") ? "Potion" : "Food";
        if (ShardAudio.Play("Eat_" + food, null, ShardAudio.Bus.Sfx, .8f)) return;
        ShardAudio.PlayClip(food == "Apple" ? Crunch : food == "Potion" ? Gulp : food == "Bread" ? SoftChew : Chew, null, ShardAudio.Bus.Sfx, .7f, Random.Range(.95f, 1.05f));
    }

    public static void Hit(string weapon, Collider target, Vector3 at)
    {
        string w = Cap(weapon), m = Material(target);
        if (ShardAudio.Play("Hit_" + w + "_" + m, at, ShardAudio.Bus.Sfx, 1f)) return;
        if (w == "Bomb") return;                                        // the bomb has its own blast
        AudioClip c = w == "Arrow" ? (m == "Stone" ? ArrowStone : m == "Metal" ? ArrowMetal : ArrowWood)
                                   : (m == "Stone" ? SwordStone : m == "Metal" ? SwordMetal : m == "Wood" ? SwordWood : SwordSoft);
        ShardAudio.PlayClip(c, at, ShardAudio.Bus.Sfx, .9f, Random.Range(.93f, 1.07f), 25f);
    }

    static string Material(Collider c)
    {
        if (!c) return "Stone";
        if (c.GetComponentInParent<GolemGuardAI>() || c.GetComponentInParent<IronSoldier>()) return c.GetComponentInParent<IronSoldier>() ? "Metal" : "Stone";
        var r = c.GetComponentInParent<Renderer>(); string n = ((r && r.sharedMaterial ? r.sharedMaterial.name : "") + " " + c.name).ToLowerInvariant();
        if (n.Contains("wood") || n.Contains("crate") || n.Contains("barrel") || n.Contains("plank") || n.Contains("tree") || n.Contains("bark") || n.Contains("door")) return "Wood";
        if (n.Contains("metal") || n.Contains("iron") || n.Contains("steel") || n.Contains("armor") || n.Contains("gold")) return "Metal";
        if (n.Contains("cloth") || n.Contains("banner") || n.Contains("dummy") || n.Contains("hay") || n.Contains("bush") || n.Contains("leaf")) return "Soft";
        return "Stone";
    }

    static string Cap(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();

    // ------------------------------------------------------------------------- made in code
    static float Noise(System.Random r) => (float)r.NextDouble() * 2f - 1f;
    static float Tone(float t, float f) => Mathf.Sin(2f * Mathf.PI * f * t);
    static AudioClip Move => ShardAudio.Synth("ui move", .06f, t => Tone(t, 1900f) * Mathf.Exp(-t * 70f) * .35f);
    static AudioClip Select => ShardAudio.Synth("ui select", .25f, t => (Tone(t, 660f) * Mathf.Exp(-t * 14f) + (t > .07f ? Tone(t, 990f) * Mathf.Exp(-(t - .07f) * 12f) : 0f)) * .35f);
    static AudioClip Back => ShardAudio.Synth("ui back", .25f, t => (Tone(t, 740f) * Mathf.Exp(-t * 16f) + (t > .07f ? Tone(t, 494f) * Mathf.Exp(-(t - .07f) * 12f) : 0f)) * .33f);
    static AudioClip Open => ShardAudio.Synth("ui open", .35f, t => (Tone(t, 440f) + .6f * Tone(t, 660f)) * Mathf.Min(1f, t * 40f) * Mathf.Exp(-t * 7f) * .25f);

    static AudioClip Crunch { get { var r = new System.Random(1); float hp = 0f, prev = 0f; return ShardAudio.Synth("eat apple", .55f, t => { float n = Noise(r); hp = .7f * (hp + n - prev); prev = n; float b = 0f; foreach (var s in new[] { 0f, .16f, .33f }) if (t >= s) b += Mathf.Exp(-(t - s) * 30f); return hp * b * .6f; }); } }
    static AudioClip Chew { get { var r = new System.Random(2); float lp = 0f; return ShardAudio.Synth("eat fish", .7f, t => { lp += (Noise(r) - lp) * .12f; float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 4.5f * t)), 3f); return (lp * 2.2f + Tone(t, 160f) * .15f) * pulse * .55f; }); } }
    static AudioClip SoftChew { get { var r = new System.Random(3); float lp = 0f; return ShardAudio.Synth("eat bread", .6f, t => { lp += (Noise(r) - lp) * .06f; float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 4f * t)), 2f); return lp * 2.5f * pulse * .5f; }); } }
    static AudioClip Gulp => ShardAudio.Synth("drink", .9f, t => { float k = t % .3f; return Tone(k, 220f + 260f * k) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(k / .18f)) * .4f; });

    static AudioClip SwordStone { get { var r = new System.Random(4); return ShardAudio.Synth("sword stone", .7f, t => (Tone(t, 1180f) + .7f * Tone(t, 1770f) + .4f * Tone(t, 2650f)) * Mathf.Exp(-t * 9f) * .22f + Noise(r) * Mathf.Exp(-t * 60f) * .5f); } }
    static AudioClip SwordMetal => ShardAudio.Synth("sword metal", 1f, t => (Tone(t, 1560f) + .8f * Tone(t, 2340f) + .5f * Tone(t, 3900f)) * Mathf.Exp(-t * 5f) * .22f);
    static AudioClip SwordWood { get { var r = new System.Random(5); float lp = 0f; return ShardAudio.Synth("sword wood", .3f, t => { lp += (Noise(r) - lp) * .3f; return (Tone(t, 170f) * .8f + lp) * Mathf.Exp(-t * 22f) * .6f; }); } }
    static AudioClip SwordSoft { get { var r = new System.Random(6); float lp = 0f; return ShardAudio.Synth("sword soft", .25f, t => { lp += (Noise(r) - lp) * .15f; return lp * 2f * Mathf.Exp(-t * 18f) * .5f; }); } }
    static AudioClip ArrowStone { get { var r = new System.Random(7); return ShardAudio.Synth("arrow stone", .2f, t => (Noise(r) * Mathf.Exp(-t * 90f) + Tone(t, 2600f) * Mathf.Exp(-t * 40f) * .3f) * .5f); } }
    static AudioClip ArrowWood => ShardAudio.Synth("arrow wood", .3f, t => (Tone(t, 230f * (1f - t)) * Mathf.Exp(-t * 18f) + Tone(t, 1400f) * Mathf.Exp(-t * 120f) * .3f) * .6f);
    static AudioClip ArrowMetal => ShardAudio.Synth("arrow metal", .5f, t => (Tone(t, 2900f) + .5f * Tone(t, 4300f)) * Mathf.Exp(-t * 12f) * .2f);
}
