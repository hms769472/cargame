using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Nitro / boost.
///
/// Hold Left Shift (or set <see cref="uiBoostHeld"/> from a UI button) to drain
/// the nitro tank. While boosting, the car's top speed and acceleration are
/// raised, exhaust particles fire, a boost light glows, the camera FOV widens,
/// and a synthesized whoosh loop plays. The tank refills while not boosting.
///
/// Runs before CarController (execution order -10) so the boost state is applied
/// in the same frame.
/// </summary>
[DefaultExecutionOrder(-10)]
[DisallowMultipleComponent]
public class NitroSystem : MonoBehaviour
{
    [Header("References (auto-found if empty)")]
    public CarController car;
    public ParticleSystem exhaustParticles;
    public Light boostLight;
    public AudioSource boostAudio;
    public Camera targetCamera;

    [Header("Tank")]
    [Range(0f, 1f)] public float nitro = 1f;
    public float drainPerSecond = 0.32f;
    public float regenPerSecond = 0.10f;
    public float minNitroToStart = 0.05f;

    [Header("Effects")]
    public float baseParticleRate = 0f;
    public float boostParticleRate = 120f;
    public float baseLightIntensity = 0f;
    public float boostLightIntensity = 3.5f;
    public float boostFov = 72f;

    [Header("Input")]
    public bool useKeyboard = true;
    [Tooltip("Set this from a UI Button (EventTrigger / code) for touch play.")]
    public bool uiBoostHeld;

    public bool IsBoosting { get; private set; }
    public float Nitro01 => Mathf.Clamp01(nitro);

    bool exhausted;
    float baseFov = 62f;
    AudioClip boostClip;

    void Awake()
    {
        if (car == null) car = GetComponentInParent<CarController>();
        if (car == null) car = FindAnyObjectByType<CarController>();

        if (targetCamera == null) targetCamera = Camera.main;
        if (targetCamera == null) targetCamera = FindAnyObjectByType<Camera>();
        if (targetCamera != null) baseFov = targetCamera.fieldOfView;

        if (boostAudio == null)
        {
            var audioGO = new GameObject("BoostAudio");
            audioGO.transform.SetParent(transform, false);
            boostAudio = audioGO.AddComponent<AudioSource>();
        }
        boostAudio.playOnAwake = false;
        boostAudio.loop = true;
        boostAudio.spatialBlend = 0f;
        boostAudio.volume = 0.35f;

        boostClip = BuildBoostClip();
        boostAudio.clip = boostClip;
    }

    void Start()
    {
        if (exhaustParticles == null) exhaustParticles = BuildExhaustParticles();
        if (boostLight == null) boostLight = BuildBoostLight();
    }

    void Update()
    {
        bool held = (useKeyboard && KeyboardBoostHeld()) || uiBoostHeld;

        // Latch: if the tank runs dry, require the player to release the boost
        // before it can fire again (prevents stutter while holding Shift).
        if (!held) exhausted = false;
        if (nitro <= 0f) exhausted = true;

        IsBoosting = held && !exhausted && nitro > 0f;

        if (IsBoosting)
            nitro = Mathf.Max(0f, nitro - drainPerSecond * Time.deltaTime);
        else
            nitro = Mathf.Min(1f, nitro + regenPerSecond * Time.deltaTime);

        if (car != null)
            car.SetNitro(IsBoosting, Nitro01);

        UpdateEffects();
    }

    void UpdateEffects()
    {
        if (exhaustParticles != null)
        {
            var emission = exhaustParticles.emission;
            // Idle: no trail. The blue squares only appear while boosting.
            emission.rateOverTime = IsBoosting ? boostParticleRate : 0f;
        }

        if (boostLight != null)
        {
            float target = IsBoosting ? boostLightIntensity : baseLightIntensity;
            boostLight.intensity = Mathf.MoveTowards(boostLight.intensity, target, Time.deltaTime * 12f);
        }

        if (targetCamera != null)
        {
            float target = IsBoosting ? boostFov : baseFov;
            targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, target,
                1f - Mathf.Exp(-6f * Time.deltaTime));
        }

        if (boostAudio != null)
        {
            if (IsBoosting && !boostAudio.isPlaying) boostAudio.Play();
            else if (!IsBoosting && boostAudio.isPlaying) boostAudio.Stop();
        }
    }

    bool KeyboardBoostHeld()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return false;
        return kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
#else
        return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
    }

    ParticleSystem BuildExhaustParticles()
    {
        var go = new GameObject("NitroExhaust");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0.45f, -2.2f);
        go.transform.localRotation = Quaternion.identity;

        var ps = go.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = 0.35f;
        main.startSpeed = 9f;
        main.startSize = 0.35f;
        main.startColor = new Color(0.3f, 0.7f, 1f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.12f;
        shape.rotation = new Vector3(0f, 180f, 0f); // emit backwards along -Z

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.4f, 0.8f, 1f), 0f),
                new GradientColorKey(new Color(0.1f, 0.3f, 1f), 0.5f),
                new GradientColorKey(new Color(0f, 0f, 0f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = gradient;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.material = BuildFlameMaterial();

        return ps;
    }

    Material BuildFlameMaterial()
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

        var m = new Material(shader) { name = "NitroFlame" };
        Color c = new Color(0.4f, 0.8f, 1f, 0.9f);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.mainTexture = ParticleTextures.SoftCircle;
        return m;
    }

    Light BuildBoostLight()
    {
        var go = new GameObject("NitroLight");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0.6f, -2.4f);

        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 8f;
        l.color = new Color(0.3f, 0.7f, 1f);
        l.intensity = 0f;
        return l;
    }

    AudioClip BuildBoostClip()
    {
        const int sr = 44100;
        int n = sr * 2;
        var data = new float[n];
        var rng = new System.Random(7);

        float last = 0f;
        for (int i = 0; i < n; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            last = Mathf.Lerp(last, white, 0.15f); // cheap low-pass -> whoosh
            float t = i / (float)sr;
            float wobble = 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 6f * t);
            data[i] = last * 0.5f * wobble;
        }

        var clip = AudioClip.Create("NitroLoop", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}