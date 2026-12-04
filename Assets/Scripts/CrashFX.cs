using UnityEngine;

/// <summary>
/// Impact presentation: synthesized sounds, spark bursts, point-light flashes
/// and camera shake, all scaled by the severity of the hit.
///
/// A slow scrape gets a quiet thud and a small shake; a high speed crash gets
/// the full noise + sparks + flash + heavy shake.
/// </summary>
[DisallowMultipleComponent]
public class CrashFX : MonoBehaviour
{
    public AudioSource audioSource;
    public ParticleSystem sparks;
    public Light flash;
    public ChaseCamera chaseCamera;

    AudioClip crashClip;
    AudioClip thudClip;

    void Awake()
    {
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            audioSource.volume = 1f;
        }

        if (chaseCamera == null) chaseCamera = FindAnyObjectByType<ChaseCamera>();

        if (flash == null)
        {
            var flashGO = new GameObject("CrashFlash");
            flashGO.transform.SetParent(transform, false);
            flash = flashGO.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 22f;
            flash.color = new Color(1f, 0.55f, 0.15f);
            flash.intensity = 0f;
        }

        if (sparks == null) sparks = BuildSparks();

        crashClip = BuildCrashClip();
        thudClip = BuildThudClip();
    }

    /// <summary>Full crash (game over).</summary>
    public void Play(Vector3 point, float severity = 1f)
    {
        severity = Mathf.Clamp01(severity);

        if (audioSource != null && crashClip != null)
            audioSource.PlayOneShot(crashClip, Mathf.Lerp(0.5f, 1f, severity));

        if (sparks != null)
        {
            sparks.transform.position = point;
            sparks.Play();
            sparks.Emit(Mathf.RoundToInt(30 + 130 * severity));
        }

        if (chaseCamera != null)
            chaseCamera.Shake(0.25f + 0.55f * severity, 0.35f + 0.3f * severity);

        if (flash != null)
            flash.intensity = 3f + 8f * severity;
    }

    /// <summary>Non fatal contact: a short, quiet bump.</summary>
    public void Bump(Vector3 point, float severity)
    {
        severity = Mathf.Clamp01(severity);

        if (audioSource != null && thudClip != null)
            audioSource.PlayOneShot(thudClip, Mathf.Lerp(0.1f, 0.4f, severity));

        if (sparks != null)
        {
            sparks.transform.position = point;
            sparks.Play();
            sparks.Emit(Mathf.RoundToInt(3 + 16 * severity));
        }

        if (chaseCamera != null)
            chaseCamera.Shake(0.05f + 0.16f * severity, 0.18f);

        if (flash != null)
            flash.intensity = Mathf.Max(flash.intensity, 0.3f + 1.2f * severity);
    }

    void Update()
    {
        if (flash != null)
            flash.intensity = Mathf.MoveTowards(flash.intensity, 0f, Time.unscaledDeltaTime * 22f);
    }

    ParticleSystem BuildSparks()
    {
        var go = new GameObject("CrashSparks");
        go.transform.SetParent(transform, false);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 13f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.18f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.85f, 0.25f),
            new Color(1f, 0.25f, 0.03f));
        main.gravityModifier = 1.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 250;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.35f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.95f, 0.5f), 0f),
                new GradientColorKey(new Color(1f, 0.25f, 0.02f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = gradient;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.material = BuildSparkMaterial();

        return ps;
    }

    Material BuildSparkMaterial()
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

        var m = new Material(shader) { name = "CrashSparks" };
        Color c = new Color(1f, 0.7f, 0.2f, 1f);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.mainTexture = ParticleTextures.SoftCircle;
        return m;
    }

    AudioClip BuildCrashClip()
    {
        const int sr = 44100;
        int n = Mathf.RoundToInt(sr * 0.8f);
        var data = new float[n];
        var rng = new System.Random(99);

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Exp(-t * 4.5f);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float thump = Mathf.Sin(2f * Mathf.PI * (70f - 35f * t) * t) * Mathf.Exp(-t * 5.5f);
            data[i] = (noise * 0.55f + thump * 0.85f) * env * 0.9f;
        }

        var clip = AudioClip.Create("Crash", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    AudioClip BuildThudClip()
    {
        const int sr = 44100;
        int n = Mathf.RoundToInt(sr * 0.22f);
        var data = new float[n];
        var rng = new System.Random(7);

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Exp(-t * 22f);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float thump = Mathf.Sin(2f * Mathf.PI * 88f * t) * Mathf.Exp(-t * 16f);
            data[i] = (noise * 0.18f + thump * 0.55f) * env;
        }

        var clip = AudioClip.Create("Bump", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}
