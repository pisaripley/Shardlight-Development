// Damage from items, split out of WristInventory.cs so the inventory file is only about the inventory.
// (Same code as before, plus the two golem-invincibility hooks used by InvincibleGolems.cs.)
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// Damage from items. Hits a golem or any loose physics prop (anything with a Rigidbody); this is added to it automatically.
/// Props break into rubble. Golems crumble, then reform at home after reformTime. Static scenery is never damaged.
public class Damageable : MonoBehaviour
{
    /// Set by InvincibleGolems (e.g. the Mountain Pass): golems take no damage; InvincibleHit fires instead.
    public static bool Invincible;
    public static System.Action<GolemGuardAI> InvincibleHit;
    public float maxHealth = -1f, reformTime = 30f;
    float health, flash, top, ghost = 1f, ghostWait; GolemGuardAI golem; Renderer[] rends; MaterialPropertyBlock mpb;
    bool soldier;
    Transform bar; RectTransform fill, ghostFill; CanvasGroup barFade;

    public static GameObject Root(Collider c)
    {
        var g = c.GetComponentInParent<GolemGuardAI>(); if (g) return g.gameObject;
        var d = c.GetComponentInParent<Damageable>(); if (d) return d.gameObject;
        return c.attachedRigidbody ? c.attachedRigidbody.gameObject : c.gameObject;
    }
    public static void Hit(Collider c, float amount)
    {
        var root = Root(c);
        if (root.GetComponent<GolemGuardAI>() || root.GetComponent<Damageable>() || (c.attachedRigidbody && !c.attachedRigidbody.isKinematic)) HitObject(root, amount);
    }
    public static void HitObject(GameObject root, float amount)
    {
        if (!root || amount <= 0f || root.name == "Rubble" || root.GetComponent<ItemHit>()) return;   // not rubble, arrows or held items
        var d = root.GetComponent<Damageable>(); if (!d) d = root.AddComponent<Damageable>();
        d.Take(amount);
    }
    /// The space a model takes up (from its visible meshes).
    public static Bounds Body(GameObject g)
    {
        var b = new Bounds(g.transform.position + Vector3.up, Vector3.one * .5f);
        foreach (var r in g.GetComponentsInChildren<Renderer>()) if (r.enabled && !(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
        return b;
    }
    void Awake()
    {
        soldier = TryGetComponent<IronSoldier>(out _);
        golem = GetComponent<GolemGuardAI>(); rends = GetComponentsInChildren<Renderer>(); mpb = new MaterialPropertyBlock();
        var rb = GetComponent<Rigidbody>();
        if (maxHealth <= 0f) maxHealth = golem ? 100f : Mathf.Clamp(40f * (rb ? rb.mass : 1f), 20f, 150f);   // heavier props take more
        health = maxHealth;
        var b = new Bounds(transform.position, Vector3.zero);
        foreach (var r in rends) if (r) b.Encapsulate(r.bounds);
        top = b.max.y - transform.position.y + (golem ? .4f : .25f);
        BuildBar();
    }

    // Health bar floating over it: shows once damaged, red drains instantly, a pale trail catches up behind it.
    void BuildBar()
    {
        var go = new GameObject(name + " Health Bar", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        bar = go.transform; ((RectTransform)bar).sizeDelta = new Vector2(100f, 12f); bar.localScale = Vector3.one * (golem ? .012f : soldier ? .009f : .006f);
        barFade = go.GetComponent<CanvasGroup>(); barFade.alpha = soldier ? 1f : 0f;
        Box(new Color(0f, 0f, 0f, .65f), -2f, 104f, 16f);
        ghostFill = Box(new Color(1f, .9f, .75f, .85f), 0f, 100f, 10f);
        fill = Box(new Color(.9f, .22f, .2f), 0f, 100f, 10f);
    }
    RectTransform Box(Color c, float x, float w, float h)
    {
        var r = new GameObject("Bar", typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<RectTransform>();
        r.SetParent(bar, false); r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, .5f);
        r.anchoredPosition = new Vector2(x - 50f, 0f); r.sizeDelta = new Vector2(w, h);
        var i = r.GetComponent<UnityEngine.UI.Image>(); i.color = c; i.raycastTarget = false;
        return r;
    }
    void LateUpdate()
    {
        if (!bar) return;
        float dt = Time.deltaTime, v = Mathf.Clamp01(health / maxHealth);
        bar.position = transform.position + Vector3.up * top;
        if (Camera.main) bar.rotation = Quaternion.LookRotation(bar.position - Camera.main.transform.position);   // always faces you
        ghost = v > ghost ? v : Time.time > ghostWait ? Mathf.MoveTowards(ghost, v, dt * .6f) : ghost;
        fill.sizeDelta = new Vector2(100f * v, 10f); ghostFill.sizeDelta = new Vector2(100f * ghost, 10f);
        barFade.alpha = Mathf.MoveTowards(barFade.alpha, health > 0f && (soldier || health < maxHealth) ? 1f : 0f, dt * 4f);
    }
    void OnDestroy() { if (bar) Destroy(bar.gameObject); }
    public void Take(float amount)
    {
        if (Invincible && golem) { InvincibleHit?.Invoke(golem); return; }
        if (health <= 0f) return;
        health -= amount; flash = 1f; ghostWait = Time.time + .4f;
        Debug.Log($"[Damage] {name} took {amount:0} ({Mathf.Max(0, health):0}/{maxHealth:0} left)", this);
        ShardlightHUD.HitMarker(health <= 0f);
        if (golem) { golem.SendMessage("BlockGrab", 6f, SendMessageOptions.DontRequireReceiver); golem.SendMessage("Alarm", SendMessageOptions.DontRequireReceiver); }   // hurt golems come straight for you, but can't grab you for a while
        if (health <= 0f) StartCoroutine(Break());
        else if (golem) StartCoroutine(Flinch());
    }
    IEnumerator Flinch()   // golem rocks back from the blow (procedural, no clip needed) and stops for a moment
    {
        var react = GetComponent<GolemHitReaction>(); if (!react) react = gameObject.AddComponent<GolemHitReaction>();
        var cam = Camera.main; react.Play(cam ? cam.transform.position : transform.position - transform.forward);
        var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (!agent || !agent.enabled || agent.speed <= 0f) yield break;
        float speed = agent.speed; agent.speed = 0f; agent.velocity = Vector3.zero;
        yield return new WaitForSeconds(GolemHitReaction.Duration * .8f);   // a beat to recover, then it comes for you
        if (agent && agent.speed == 0f) agent.speed = speed;
    }
    void Update()   // quick red flash when hit
    {
        if (flash <= 0f) return;
        flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 6f);
        foreach (var r in rends)
        {
            if (!r) continue;
            if (flash <= 0f) { r.SetPropertyBlock(null); continue; }
            var c = Color.Lerp(Color.white, new Color(1f, .25f, .2f), flash);
            mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c); r.SetPropertyBlock(mpb);
        }
    }
    IEnumerator Break()
    {
        var b = new Bounds(transform.position, Vector3.one * .5f);
        foreach (var r in rends) if (r && r.enabled) b.Encapsulate(r.bounds);
        var m = rends.Length > 0 && rends[0] ? rends[0].sharedMaterial : null;
        Color col = m && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m && m.HasProperty("_Color") ? m.color : Color.grey;
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { color = col };
        float size = Mathf.Clamp(b.size.magnitude * .12f, .05f, .5f);
        for (int i = 0; i < 10; i++)   // rubble
        {
            var t = GameObject.CreatePrimitive(PrimitiveType.Cube).transform; t.name = "Rubble";
            t.position = b.center + Vector3.Scale(UnityEngine.Random.insideUnitSphere, b.extents * .8f); t.rotation = UnityEngine.Random.rotation; t.localScale = Vector3.one * size * UnityEngine.Random.Range(.6f, 1.3f);
            t.GetComponent<Renderer>().sharedMaterial = mat;
            t.gameObject.AddComponent<Rigidbody>().linearVelocity = UnityEngine.Random.insideUnitSphere * 3f + Vector3.up * 2f;
            Destroy(t.gameObject, 5f);
        }
        if (!golem) { Destroy(gameObject); yield break; }
        // golem crumbles, then pulls itself back together at home
        var agent = GetComponent<UnityEngine.AI.NavMeshAgent>(); var cols = GetComponentsInChildren<Collider>();
        foreach (var a in GetComponentsInChildren<ItemHit>()) { a.transform.SetParent(null, true); var rb = a.GetComponent<Rigidbody>(); if (rb) rb.isKinematic = false; }   // arrows drop out
        golem.enabled = false; if (agent) agent.enabled = false;
        foreach (var r in rends) if (r) r.enabled = false;
        foreach (var c in cols) if (c) c.enabled = false;
        yield return new WaitForSeconds(reformTime);
        if (agent) agent.enabled = true;
        foreach (var r in rends) if (r) r.enabled = true;
        foreach (var c in cols) if (c) c.enabled = true;
        golem.enabled = true; golem.ResetToHome(); health = maxHealth;
    }
}

/// Makes an arrow, or a held item swung in VR, deal damage when it hits something.
public class ItemHit : MonoBehaviour
{
    public float damage = 25f, minSpeed = 2.5f; public bool arrow;
    [System.NonSerialized] public bool trackedSword; // VR blade sweep owns soldier hits while held
    float next, speed, born = -1f; Vector3 last; bool started;
    // Checked every frame against golem bodies, so it works without colliders and while a VR hand holds it
    // (held items move kinematically, which gives no collision events or speed).
    void Update()
    {
        if (arrow)   // walk over a spent arrow to take it back
        {
            if (born < 0f) born = Time.time;
            var cam = Camera.main;
            Vector3 d = cam ? transform.position - cam.transform.position : Vector3.one * 99f; d.y *= .5f;
            if (transform.position.y < -50f || (Time.time - born > 1f && !transform.parent && d.magnitude < 1.6f))
            {
                WristInventory.AddArrows(1); if (transform.position.y >= -50f) ShardlightHUD.PlayChime(7);
                Destroy(gameObject); return;
            }
        }
        if (!started) { started = true; last = transform.position; return; }
        Vector3 now = transform.position;
        speed = Time.deltaTime > 0f ? Vector3.Distance(now, last) / Time.deltaTime : 0f;
        if (next > Time.time || (!arrow && speed < minSpeed)) { last = now; return; }
        // Kinematic VR swings may never receive a physics contact. Sweep the
        // whole segment against the nearest soldier before checking Watchers.
        var travel = now - last;
        float distance = travel.magnitude;
        var ray = new Ray(last, travel);
        IronSoldier target = null;
        if (!trackedSword) foreach (var soldier in IronSoldier.Active)
        {
            var body = soldier.Body;
            if (body.ClosestPoint(last) == last) { target = soldier; distance = 0; break; }
            if (distance > 0 && body.Raycast(ray, out var hit, distance))
            { target = soldier; distance = hit.distance; }
        }
        if (target)
        {
            next = arrow ? float.MaxValue : Time.time + .5f;
            if (arrow)
            {
                if (TryGetComponent<Rigidbody>(out var rb)) rb.isKinematic = true;
                transform.position = ray.GetPoint(distance);
                transform.SetParent(target.transform, true);
            }
            last = now;
            Damageable.HitObject(target.gameObject, damage);
            return;
        }
        foreach (var g in FindObjectsByType<GolemGuardAI>(FindObjectsSortMode.None))
        {
            if (!g.isActiveAndEnabled) continue;
            var b = Damageable.Body(g.gameObject); b.Expand(.1f);
            for (int k = 0; k <= 4; k++)
            {
                if (!b.Contains(Vector3.Lerp(last, now, k / 4f))) continue;
                if (arrow)   // hit once, stick in place
                {
                    next = float.MaxValue; transform.position = Vector3.Lerp(last, now, k / 4f); transform.SetParent(g.transform, true);   // rides along with the golem
                    var rb = GetComponent<Rigidbody>(); if (rb) rb.isKinematic = true;
                }
                else next = Time.time + .5f;   // VR swing: one hit per swing
                last = now;
                Damageable.HitObject(g.gameObject, damage);
                Debug.Log((arrow ? "[Arrow] hit " : "[Swing] hit ") + g.name, g);
                return;
            }
        }
        last = now;
    }
    void OnCollisionEnter(Collision c)
    {
        if (trackedSword && c.collider.GetComponentInParent<IronSoldier>()) return;
        if (arrow && Time.time >= next) Debug.Log($"[Arrow] hit {c.collider.name}", c.collider);
        if (Time.time < next || Mathf.Max(c.relativeVelocity.magnitude, speed) < minSpeed || ShardlightHUD.IsPlayer(c.collider) || c.collider.GetComponentInParent<GolemGuardAI>()) return;   // golems are handled in Update
        next = arrow ? float.MaxValue : Time.time + .3f;   // arrows hit once, then stick
        Damageable.Hit(c.collider, damage);
        WristInventory.Noise(c.GetContact(0).point, 10f);   // arrows thunking in, thrown things landing
        c.collider.SendMessageUpwards("OnItemHit", arrow ? "bow" : "melee", SendMessageOptions.DontRequireReceiver);
        if (arrow) GetComponent<Rigidbody>().isKinematic = true;
    }
}
/// Traditional hit reaction for the golem, done in code on top of whatever it's animating: the upper body
/// snaps back away from the blow, the head jerks, then it recovers. Works on any humanoid rig, costs nothing on Quest.
public class GolemHitReaction : MonoBehaviour
{
    public const float Duration = .7f;
    Animator anim; Transform spine, chest, neck, model;
    float t = Duration; Vector3 axis; float side;
    Quaternion modelBase;

    public void Play(Vector3 from)
    {
        if (!anim) Find();
        Vector3 dir = Vector3.ProjectOnPlane(transform.position - from, Vector3.up);   // the way the blow pushes
        if (dir.sqrMagnitude < .001f) dir = -transform.forward;
        dir.Normalize();
        axis = Vector3.Cross(Vector3.up, dir);                                              // tip away from the hit
        side = Vector3.Dot(dir, transform.right);                                           // a little twist if hit from the side
        t = 0f;
    }
    void Find()
    {
        anim = GetComponentInChildren<Animator>();
        if (anim && anim.isHuman) { spine = anim.GetBoneTransform(HumanBodyBones.Spine); chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.UpperChest); neck = anim.GetBoneTransform(HumanBodyBones.Neck) ?? anim.GetBoneTransform(HumanBodyBones.Head); }
        if (!spine && !chest) { model = anim ? anim.transform : (transform.childCount > 0 ? transform.GetChild(0) : null); if (model) modelBase = model.localRotation; }
    }
    void LateUpdate()   // after the Animator, so the flinch layers on top of walking / idling
    {
        if (t >= Duration) return;
        t += Time.deltaTime;
        float k = t / Duration;
        float w = k < .12f ? Mathf.SmoothStep(0f, 1f, k / .12f) : Mathf.Pow(1f - (k - .12f) / .88f, 2f) * (1f + .25f * Mathf.Sin((k - .12f) * 14f) * (1f - k));   // sharp snap, heavy settle
        if (spine || chest)
        {
            if (spine) spine.rotation = Quaternion.AngleAxis(10f * w, axis) * Quaternion.AngleAxis(-8f * side * w, Vector3.up) * spine.rotation;
            if (chest) chest.rotation = Quaternion.AngleAxis(12f * w, axis) * chest.rotation;
            if (neck) neck.rotation = Quaternion.AngleAxis(14f * w, axis) * neck.rotation;
        }
        else if (model) model.localRotation = (t >= Duration ? modelBase : Quaternion.AngleAxis(8f * w, transform.InverseTransformDirection(axis)) * modelBase);
    }
}