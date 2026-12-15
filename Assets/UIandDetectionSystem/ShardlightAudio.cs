using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>A seated, audio-only trial. Movement is in the acoustic map; the game rig stays put.</summary>
public sealed class ShardlightAudio : MonoBehaviour
{
    static readonly Vector2[] Relays = { new(2.4f, 3.8f), new(-2.5f, 6.5f), new(1.5f, 9.1f) };
    readonly List<Canvas> hiddenCanvases = new();
    readonly List<Camera> hiddenCameras = new();
    readonly List<LocomotionProvider> stoppedLocomotion = new();
    readonly List<AudioSource> pausedSources = new();
    readonly List<AudioClip> clips = new();
    AudioSource music, ambience, beacon, feedback, footsteps;
    AudioClip ping, ready, refused, secured, complete, boundary;
    AudioClip step;
    CharacterController walker;
    Vector3 lastPosition;
    float stride;
    bool alternateFoot;
    InputAction move, turn;
    Camera view;
    UniversalAdditionalCameraData cameraData;
    CameraClearFlags clearFlags;
    Color background;
    CursorLockMode cursorLock;
    bool cursorVisible;
    int mask;
    bool post, vr, rightPinched, atRelay, atEdge;
    Vector2 position;
    Vector3 north;
    float yaw, nextPing, bothHeld;
    int relay;
    public bool InTrial => view != null;

    void Awake()
    {
        music = Source("Score", 0);
        ambience = Source("Local ambience", 1);
        beacon = Source("Echo relay", 1);
        feedback = Source("Trial feedback", 0);
        string area = SceneManager.GetActiveScene().name;
        int biome = area == "Mountain Pass" ? 1 : area == "Ancient Ruins" ? 2 : 0;
        music.clip = Score(biome);
        music.loop = true;
        music.volume = .18f;
        /* music.Play(); old generated score removed: level music comes from Resources/Music */
        if (area != "MainMenu")
        {
            footsteps = Source("Footsteps", 1);
            footsteps.rolloffMode = AudioRolloffMode.Linear;
            footsteps.maxDistance = 7f;
            step = BootStep(biome);
            ambience.clip = Air(biome);
            ambience.loop = true;
            ambience.volume = .085f;
            ambience.minDistance = 4f;
            var camera = Camera.main;
            ambience.transform.position = camera ? camera.transform.position + new Vector3(-3, 1, 4) : transform.position;
            ambience.Play();
        }
        ping = Notes("Relay ping", .15f, 740, 980);
        ready = Notes("Aligned", .11f, 650, 650);
        refused = Notes("Out of range", .12f, 260, 180);
        secured = Notes("Relay secured", .12f, 392, 494, 659);
        complete = Notes("Trial complete", .18f, 392, 494, 659, 784);
        boundary = Notes("Boundary", .075f, 155, 155);
        move = new InputAction("Trial move", InputActionType.Value, expectedControlType: "Vector2");
        move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        move.AddBinding("<Gamepad>/leftStick");
        move.AddBinding("<XRController>{LeftHand}/primary2DAxis");
        turn = new InputAction("Trial turn", InputActionType.Value, "<Gamepad>/rightStick", expectedControlType: "Vector2");
    }

    void LateUpdate()
    {
        if (!footsteps) return;
        if (!walker)
        {
            var camera = Camera.main;
            if (camera) walker = camera.GetComponentInParent<CharacterController>();
            if (!walker) return;
            lastPosition = walker.transform.position;
        }

        Vector3 current = walker.transform.position;
        Vector3 travel = current - lastPosition;
        lastPosition = current;
        travel.y = 0;
        float distance = travel.magnitude;
        if (ShardlightMenus.IsOpen || !walker.isGrounded || distance > .65f)
        {
            stride = 0;
            return;
        }
        if (distance < .002f) return;
        stride += distance;
        if (stride < .82f) return;

        stride -= .82f;
        alternateFoot = !alternateFoot;
        footsteps.transform.position = walker.bounds.center - Vector3.up * (walker.bounds.extents.y - .08f)
            + walker.transform.right * (alternateFoot ? .13f : -.13f);
        footsteps.pitch = alternateFoot ? 1.04f : .96f;
        footsteps.PlayOneShot(step, .65f);
    }

    public bool Begin(bool headset)
    {
        var camera = Camera.main;
        if (!camera || AudioListener.volume < .05f) return false;

        vr = headset;
        view = camera;
        mask = view.cullingMask;
        clearFlags = view.clearFlags;
        background = view.backgroundColor;
        cameraData = view.GetUniversalAdditionalCameraData();
        post = cameraData.renderPostProcessing;
        view.cullingMask = 0;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = Color.black;
        cameraData.renderPostProcessing = false;
        foreach (var other in Camera.allCameras)
        {
            if (other == view) continue;
            hiddenCameras.Add(other);
            other.enabled = false;
        }
        foreach (var provider in FindObjectsByType<LocomotionProvider>(FindObjectsSortMode.None))
        {
            if (!provider.enabled) continue;
            stoppedLocomotion.Add(provider);
            provider.enabled = false;
        }
        cursorLock = Cursor.lockState;
        cursorVisible = Cursor.visible;
        if (!vr)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!canvas.enabled) continue;
            hiddenCanvases.Add(canvas);
            canvas.enabled = false;
        }
        foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (source == beacon || source == feedback || !source.isPlaying) continue;
            pausedSources.Add(source);
            source.Pause();
        }

        north = Flat(view.transform.forward, Vector3.forward);
        position = Vector2.zero;
        yaw = 0;
        relay = 0;
        nextPing = Time.unscaledTime + .25f;
        bothHeld = 0;
        atRelay = atEdge = rightPinched = false;
        move.Enable();
        turn.Enable();
        return true;
    }

    // Returns true when the trial is complete or the player exits.
    public bool Tick(bool exit, bool interact)
    {
        if (!view || exit) { End(); return true; }
        bool left = vr && Pinched(MetaAimHand.left);
        bool right = vr && Pinched(MetaAimHand.right);
        bool handAction = right && !rightPinched && !left;
        rightPinched = right;
        float dt = Time.unscaledDeltaTime;
        bothHeld = left && right ? bothHeld + dt : 0;
        if (bothHeld >= 1f) { End(); return true; }

        Vector3 east = Vector3.Cross(Vector3.up, north);
        if (!vr)
        {
            float mouse = Mouse.current != null ? Mouse.current.delta.ReadValue().x : 0;
            yaw += mouse * .14f + turn.ReadValue<Vector2>().x * 100f * dt;
        }
        Vector3 facing = vr ? Flat(view.transform.forward, north) : Quaternion.Euler(0, yaw, 0) * north;
        Vector3 sideways = Vector3.Cross(Vector3.up, facing);
        Vector2 input = move.ReadValue<Vector2>();
        if (left) input = right ? Vector2.zero : Vector2.up;
        Vector3 step = (facing * input.y + sideways * input.x) * (1.45f * dt);
        Vector2 next = position + new Vector2(Vector3.Dot(step, east), Vector3.Dot(step, north));
        position = new Vector2(Mathf.Clamp(next.x, -4.5f, 4.5f), Mathf.Clamp(next.y, -1f, 10.5f));
        bool edge = next != position;
        if (edge && !atEdge) feedback.PlayOneShot(boundary, .45f);
        atEdge = edge;

        Vector2 offset = Relays[relay] - position;
        Vector3 direction = east * offset.x + north * offset.y;
        Vector3 audibleDirection = vr ? direction : Quaternion.Euler(0, -yaw, 0) * direction;
        float distance = offset.magnitude;
        beacon.transform.position = view.transform.position + audibleDirection;
        bool aligned = distance < .2f || Vector3.Dot(facing, direction.normalized) > .65f;
        bool locked = distance < .95f && aligned;
        if (locked && !atRelay) feedback.PlayOneShot(ready, .55f);
        atRelay = locked;
        if (Time.unscaledTime >= nextPing)
        {
            beacon.pitch = 1f + relay * .13f;
            beacon.PlayOneShot(ping, .75f);
            nextPing = Time.unscaledTime + Mathf.Lerp(.35f, 1.15f, Mathf.Clamp01(distance / 7f));
        }

        if (!interact && !handAction) return false;
        if (!locked) { feedback.PlayOneShot(refused, .65f); return false; }

        beacon.Stop();
        if (++relay == Relays.Length)
        {
            End();
            feedback.PlayOneShot(complete, .8f);
            return true;
        }
        feedback.PlayOneShot(secured, .72f);
        atRelay = false;
        nextPing = Time.unscaledTime + .6f;
        return false;
    }

    void End()
    {
        if (view)
        {
            view.cullingMask = mask;
            view.clearFlags = clearFlags;
            view.backgroundColor = background;
            cameraData.renderPostProcessing = post;
            Cursor.lockState = cursorLock;
            Cursor.visible = cursorVisible;
        }
        view = null;
        foreach (var canvas in hiddenCanvases) if (canvas) canvas.enabled = true;
        hiddenCanvases.Clear();
        foreach (var camera in hiddenCameras) if (camera) camera.enabled = true;
        hiddenCameras.Clear();
        foreach (var provider in stoppedLocomotion) if (provider) provider.enabled = true;
        stoppedLocomotion.Clear();
        foreach (var source in pausedSources) if (source) source.UnPause();
        pausedSources.Clear();
        if (beacon) beacon.Stop();
        if (feedback) feedback.Stop();
        move?.Disable();
        turn?.Disable();
    }

    void OnDestroy()
    {
        End();
        move?.Dispose();
        turn?.Dispose();
        foreach (var clip in clips) Destroy(clip);
    }

    static bool Pinched(MetaAimHand hand)
    {
        if (hand == null || !hand.added || !hand.isTracked.isPressed) return false;
        var flags = (MetaAimFlags)hand.aimFlags.ReadValue();
        return (flags & (MetaAimFlags.Valid | MetaAimFlags.SystemGesture | MetaAimFlags.MenuPressed)) == MetaAimFlags.Valid
            && hand.indexPressed.isPressed;
    }

    static Vector3 Flat(Vector3 vector, Vector3 fallback)
    {
        vector.y = 0;
        return vector.sqrMagnitude > .01f ? vector.normalized : fallback;
    }

    AudioSource Source(string label, float spatial)
    {
        var node = new GameObject(label);
        node.transform.SetParent(transform, false);
        var source = node.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = spatial;
        source.dopplerLevel = 0;
        source.minDistance = 1.15f;
        source.maxDistance = 28f;
        return source;
    }

    const int Rate = 24000;

    AudioClip Clip(string label, float[] samples)
    {
        var clip = AudioClip.Create(label, samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        clips.Add(clip);
        return clip;
    }

    AudioClip Notes(string label, float length, params float[] frequencies)
    {
        int span = Mathf.RoundToInt(length * Rate);
        var samples = new float[span * frequencies.Length];
        for (int note = 0; note < frequencies.Length; note++)
        {
            for (int index = 0; index < span; index++)
            {
                float time = index / (float)Rate;
                float phase = 2f * Mathf.PI * frequencies[note] * time;
                float envelope = Mathf.Sin(Mathf.PI * index / (span - 1));
                samples[note * span + index] = envelope * (.54f * Mathf.Sin(phase) + .17f * Mathf.Sin(2 * phase));
            }
        }
        return Clip(label, samples);
    }

    AudioClip Score(int biome)
    {
        const int duration = 16;
        var samples = new float[duration * Rate];
        int[,] chords = { { 45, 52, 57 }, { 41, 48, 57 }, { 48, 55, 60 }, { 43, 50, 55 } };
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)Rate;
            int chord = (int)t / 4;
            float local = t % 4f;
            float envelope = Mathf.Pow(Mathf.Sin(Mathf.PI * local / 4f), .7f);
            for (int note = 0; note < 3; note++)
            {
                float frequency = 440f * Mathf.Pow(2, (chords[chord, note] + biome * 2 - 69) / 12f);
                float phase = Mathf.PI * 2f * frequency * local;
                samples[i] += envelope * (.17f * Mathf.Sin(phase) + .035f * Mathf.Sin(2 * phase)) *
                    (.8f + .2f * Mathf.Cos(Mathf.PI * local + note));
            }
        }
        return Clip("Veyra score", samples);
    }

    AudioClip Air(int biome)
    {
        const int duration = 10;
        var samples = new float[duration * Rate];
        var random = new System.Random(721 + biome);
        float low = 0, slow = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)random.NextDouble() * 2f - 1f;
            low = Mathf.Lerp(low, noise, .12f);
            slow = Mathf.Lerp(slow, low, .025f);
            float fade = Mathf.Clamp01(Mathf.Min(t, duration - t) * 3f);
            float gust = .72f + .16f * Mathf.Sin(t * (.83f + .12f * biome));
            float bed = biome == 0 ? (low - slow) * .75f : biome == 1 ? slow * 2.2f : slow * 1.2f;
            float chirpPhase = t % 3.15f;
            float birds = biome == 0 && chirpPhase < .19f
                ? .085f * Mathf.Sin(Mathf.PI * chirpPhase / .19f) *
                  Mathf.Sin(2f * Mathf.PI * (1550f + 1200f * chirpPhase) * chirpPhase)
                : 0;
            samples[i] = fade * (gust * bed + birds);
        }
        return Clip("Veyra ambience", samples);
    }

    AudioClip BootStep(int biome)
    {
        var samples = new float[Rate / 5];
        var random = new System.Random(451 + biome);
        float low = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)random.NextDouble() * 2f - 1f;
            low = Mathf.Lerp(low, noise, biome == 1 ? .29f : .13f);
            float attack = Mathf.Clamp01(t * 240f);
            float thud = .42f * Mathf.Sin(2f * Mathf.PI * (68f - 90f * t) * t) * Mathf.Exp(-39f * t);
            float scuff = (.46f * low + .09f * noise) * Mathf.Exp(-(biome == 2 ? 24f : 16f) * t);
            samples[i] = attack * (thud + scuff) * Mathf.Clamp01((.2f - t) * 50f);
        }
        return Clip("Bootstep", samples);
    }
}