// Makes a character feel alive: walks a route or wanders, stops and turns to you when you come close, and
// animates while talking. Put it on the NPC (next to NPCDialogue if it talks).
// Animation: if the NPC has an Animator, it sets these parameters when they exist:
//   Speed (float, metres/second), Talking (bool), Talk (trigger, once per line).
// No Animator, or no talking animation? It does a gentle procedural version instead (a slight bob while walking,
// small nods and sways while speaking), so a static model still reads as alive.
// Movement uses a NavMeshAgent if the NPC has one (needs a baked NavMesh), otherwise it walks straight lines.
using UnityEngine;
using UnityEngine.AI;

public class ShardNPC : MonoBehaviour
{
    public enum Mode { Idle, Route, Wander }
    public Mode mode = Mode.Wander;
    [Tooltip("Route: walk these points in order (loops). Wander: ignored.")] public Transform[] route;
    public float wanderRadius = 6f, walkSpeed = 1.2f, pauseMin = 2f, pauseMax = 6f;
    [Tooltip("Stop and face the player within this distance.")] public float noticeDistance = 3.5f;
    [Tooltip("The part that nods while talking (head bone). Empty = the whole body sways.")] public Transform head;

    Animator anim; NavMeshAgent agent; Vector3 home, target; float wait, talkUntil, speed, pace; int routeIndex;
    Quaternion headRest; Vector3 bodyRest; bool hasSpeed, hasTalking, hasTalk;

    void Start()
    {
        anim = GetComponentInChildren<Animator>(); agent = GetComponent<NavMeshAgent>();
        if (agent && !agent.isOnNavMesh) agent = null;
        if (agent) agent.speed = walkSpeed;
        if (anim) foreach (var p in anim.parameters) { hasSpeed |= p.name == "Speed"; hasTalking |= p.name == "Talking"; hasTalk |= p.name == "Talk"; }
        home = target = transform.position; wait = Random.Range(0f, pauseMax);
        if (head) headRest = head.localRotation;
        if (GetComponent<NPCDialogue>()) { var talk = gameObject.AddComponent<SphereCollider>(); talk.isTrigger = true; talk.radius = 1.8f; talk.center = Vector3.up; }   // easy to talk to: aim anywhere near them
        bodyRest = transform.localScale;
    }

    /// Animate talking for this many seconds (ShardVoice calls this for every line).
    public void TalkFor(float seconds) { talkUntil = Time.time + seconds; if (anim && hasTalk) anim.SetTrigger("Talk"); }
    public bool Talking => Time.time < talkUntil || ShardlightMenus.IsOpen && ShardVoice.Speaking;

    void Update()
    {
        var cam = Camera.main; bool near = cam && Vector3.Distance(cam.transform.position, transform.position) < noticeDistance;
        bool talking = Time.time < talkUntil;
        Vector3 before = transform.position;

        if (near || talking) { Stop(); if (cam) Face(cam.transform.position, 4f); }
        else if (mode != Mode.Idle) Walk();

        speed = Mathf.Lerp(speed, (transform.position - before).magnitude / Mathf.Max(Time.deltaTime, 1e-4f) + (agent ? agent.velocity.magnitude : 0f), Time.deltaTime * 8f);
        if (anim) { if (hasSpeed) anim.SetFloat("Speed", speed, .2f, Time.deltaTime); if (hasTalking) anim.SetBool("Talking", talking); }
        Procedural(talking);
    }

    void Walk()
    {
        if ((wait -= Time.deltaTime) > 0f) return;
        Vector3 flat = target - transform.position; flat.y = 0f;
        if (flat.magnitude < .4f) { wait = Random.Range(pauseMin, pauseMax); target = Next(); if (agent) agent.SetDestination(target); return; }
        if (agent) { if (agent.isStopped) agent.isStopped = false; return; }
        // ease in and out: turn toward the target first, speed up gently, slow down on arrival
        Face(target, 2.5f);
        float facing = Mathf.Clamp01(Vector3.Dot(transform.forward, flat.normalized));
        float want = walkSpeed * facing * facing * Mathf.Clamp01(flat.magnitude / 1.2f);
        pace = Mathf.MoveTowards(pace, want, Time.deltaTime * walkSpeed * 1.5f);
        transform.position += transform.forward * pace * Time.deltaTime;
    }

    Vector3 Next()
    {
        if (mode == Mode.Route && route != null && route.Length > 0) { routeIndex = (routeIndex + 1) % route.Length; return route[routeIndex] ? route[routeIndex].position : home; }
        var r = Random.insideUnitCircle * wanderRadius; var p = home + new Vector3(r.x, 0f, r.y);
        if (agent && NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas)) return hit.position;
        if (!agent && Physics.Linecast(transform.position + Vector3.up, p + Vector3.up)) return home;   // a wall in the way: go home instead
        return p;
    }

    void Stop() { pace = Mathf.MoveTowards(pace, 0f, Time.deltaTime * 2f); if (pace > 0f) transform.position += transform.forward * pace * Time.deltaTime; if (agent && !agent.isStopped) agent.isStopped = true; }

    void Face(Vector3 p, float rate)
    {
        var to = p - transform.position; to.y = 0f;
        if (to.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * rate);
    }

    // a light touch of life when there are no animations to do it
    void Procedural(bool talking)
    {
        bool animated = anim && anim.runtimeAnimatorController;
        float t = Time.time;
        if (head)
        {
            var nod = talking ? Quaternion.Euler(Mathf.Sin(t * 7f) * 4f + Mathf.Sin(t * 2.3f) * 3f, Mathf.Sin(t * 1.7f) * 5f, 0f) : Quaternion.identity;
            if (!animated) head.localRotation = Quaternion.Slerp(head.localRotation, headRest * nod, Time.deltaTime * 6f);
            else if (talking) head.localRotation *= nod;   // layered on top of the idle animation
        }
        else if (!animated)
        {
            float bob = talking ? Mathf.Sin(t * 6f) * .012f : speed > .1f ? Mathf.Abs(Mathf.Sin(t * 7f)) * .02f : Mathf.Sin(t * 1.6f) * .006f;   // breathing when idle
            transform.localScale = new Vector3(bodyRest.x, bodyRest.y * (1f + bob), bodyRest.z);
        }
    }
}
