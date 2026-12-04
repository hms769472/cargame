using UnityEngine;

/// <summary>
/// Generates a looping electronic track at a known BPM and plays it through an
/// AudioSource. Because the beat is synthesized at an exact tempo, BeatSync can
/// derive perfect beat timing from AudioSource.time.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class ProceduralMusic : MonoBehaviour
{
    public int bpm = 120;
    public int bars = 8;
    [Range(0f, 1f)] public float volume = 0.6f;
    public bool playOnStart = true;

    AudioSource src;
    AudioClip clip;

    public AudioSource Source => src;
    public AudioClip Clip => clip;
    public int Bpm => bpm;

    /// <summary>False while a user-selected local song owns the AudioSource.</summary>
    public bool IsProceduralActive { get; private set; } = true;

    void Awake()
    {
        src = GetComponent<AudioSource>();
        clip = BuildClip();
        clip.name = "ProceduralBeat";
        src.clip = clip;
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.volume = volume;
    }

    void Start()
    {
        IsProceduralActive = playOnStart;
        if (playOnStart && src != null) src.Play();
    }

    /// <summary>Stops this track without destroying it, for an external song.</summary>
    public void SetExternalMode(bool external)
    {
        IsProceduralActive = !external;
        if (external && src != null) src.Stop();
    }

    public void PlayProcedural()
    {
        if (src == null || clip == null) return;
        IsProceduralActive = true;
        src.Stop();
        src.clip = clip;
        src.loop = true;
        src.volume = volume;
        src.Play();
    }

    public void PlayExternal(AudioClip external, bool loop = true)
    {
        if (src == null || external == null) return;
        IsProceduralActive = false;
        src.Stop();
        src.clip = external;
        src.loop = loop;
        src.Play();
    }

    AudioClip BuildClip()
    {
        const int sr = 44100;
        double spb = 60.0 / bpm;
        int beats = bars * 4;
        int n = Mathf.CeilToInt((float)(spb * beats * sr));
        float[] data = new float[n];
        var rng = new System.Random(12345);

        // Drums
        for (int b = 0; b < beats; b++)
        {
            double t = b * spb;
            AddKick(data, sr, t, 0.9f);
            AddHat(data, sr, t + spb * 0.5, 0.18f, rng);
            if (b % 2 == 0) AddHat(data, sr, t + spb * 0.25, 0.07f, rng);
        }

        // Bass: one note per bar (A minor pentatonic)
        int[] scale = { 0, 3, 5, 7, 10, 7, 5, 3 };
        for (int bar = 0; bar < bars; bar++)
        {
            double t0 = bar * 4 * spb;
            int semi = scale[bar % scale.Length];
            double freq = 55.0 * System.Math.Pow(2.0, semi / 12.0);
            AddBass(data, sr, t0, spb * 3.4, freq, 0.30f);
        }

        // Pad: a chord every two bars
        for (int bar = 0; bar < bars; bar += 2)
        {
            double t0 = bar * 4 * spb;
            double root = 220.0 * System.Math.Pow(2.0, scale[bar % scale.Length] / 12.0);
            AddPad(data, sr, t0, spb * 8.0, root, 0.05f);
        }

        // Normalize
        float max = 0.0001f;
        for (int i = 0; i < n; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
        float gain = 0.85f / max;

        // Short edge fades so the loop does not click
        int fade = sr / 200;
        for (int i = 0; i < n; i++)
        {
            float g = gain;
            if (i < fade) g *= i / (float)fade;
            if (i > n - fade) g *= (n - i) / (float)fade;
            data[i] *= g;
        }

        var c = AudioClip.Create("ProceduralBeat", n, 1, sr, false);
        c.SetData(data, 0);
        return c;
    }

    static void AddKick(float[] d, int sr, double t0, float amp)
    {
        int s0 = (int)(t0 * sr);
        int len = (int)(0.35 * sr);
        double phase = 0.0;
        for (int i = 0; i < len; i++)
        {
            int idx = s0 + i;
            if (idx < 0 || idx >= d.Length) continue;
            double t = (double)i / sr;
            double f = 45.0 + 130.0 * System.Math.Exp(-t * 22.0);
            phase += 2.0 * System.Math.PI * f / sr;
            double env = System.Math.Exp(-t * 9.0);
            d[idx] += (float)(System.Math.Sin(phase) * env * amp);
        }
    }

    static void AddHat(float[] d, int sr, double t0, float amp, System.Random rng)
    {
        int s0 = (int)(t0 * sr);
        int len = (int)(0.06 * sr);
        double prev = 0.0;
        for (int i = 0; i < len; i++)
        {
            int idx = s0 + i;
            if (idx < 0 || idx >= d.Length) continue;
            double t = (double)i / sr;
            double noise = rng.NextDouble() * 2.0 - 1.0;
            double hp = noise - prev; // crude high-pass
            prev = noise;
            double env = System.Math.Exp(-t * 55.0);
            d[idx] += (float)(hp * env * amp * 0.5);
        }
    }

    static void AddBass(float[] d, int sr, double t0, double dur, double freq, float amp)
    {
        int s0 = (int)(t0 * sr);
        int len = (int)(dur * sr);
        double phase = 0.0;
        for (int i = 0; i < len; i++)
        {
            int idx = s0 + i;
            if (idx < 0 || idx >= d.Length) continue;
            double t = (double)i / sr;
            phase += 2.0 * System.Math.PI * freq / sr;
            double cycle = phase / (2.0 * System.Math.PI);
            double saw = 2.0 * (cycle - System.Math.Floor(0.5 + cycle));
            double env = System.Math.Min(1.0, t * 40.0) * System.Math.Exp(-t * 1.2);
            d[idx] += (float)(saw * env * amp * 0.5);
        }
    }

    static void AddPad(float[] d, int sr, double t0, double dur, double root, float amp)
    {
        int s0 = (int)(t0 * sr);
        int len = (int)(dur * sr);
        double[] ratios = { 1.0, 1.5, 2.0 };
        for (int i = 0; i < len; i++)
        {
            int idx = s0 + i;
            if (idx < 0 || idx >= d.Length) continue;
            double t = (double)i / sr;
            double env = System.Math.Min(1.0, t * 2.0) * System.Math.Min(1.0, (dur - t) * 2.0);
            double s = 0.0;
            for (int r = 0; r < ratios.Length; r++)
                s += System.Math.Sin(2.0 * System.Math.PI * root * ratios[r] * t);
            d[idx] += (float)(s / ratios.Length * env * amp);
        }
    }
}