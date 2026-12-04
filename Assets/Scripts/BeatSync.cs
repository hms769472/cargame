using UnityEngine;

/// <summary>
/// Derives beat phase, beat index and a 0..1 pulse envelope from the music
/// AudioSource. Other systems (lights, particles, scoring) read these.
/// </summary>
public class BeatSync : MonoBehaviour
{
    public AudioSource source;
    public ProceduralMusic music;
    public double bpm = 120.0;
    [Tooltip("Mirror ProceduralMusic.BPM only while the built-in beat is playing.")]
    public bool useMusicBpm = true;
    [Tooltip("Options menu master switch for the beat/music audio and reactive effects.")]
    public bool beatEnabled = true;

    public double Bpm => bpm;
    public double BeatLength => 60.0 / bpm;
    public double SongTime { get; private set; }
    public float BeatPhase { get; private set; }   // 0..1 within the current beat
    public int BeatIndex { get; private set; }
    public float Pulse { get; private set; }        // 1 on the beat, decays to 0
    public bool IsBeat { get; private set; }

    int lastIndex = -1;

    void Update()
    {
        if (!beatEnabled || source == null)
        {
            Pulse = 0f;
            IsBeat = false;
            return;
        }

        if (music != null && useMusicBpm && music.IsProceduralActive) bpm = music.Bpm;

        SongTime = source.isPlaying ? source.time : 0.0;
        double beats = SongTime / (60.0 / bpm);

        int idx = (int)System.Math.Floor(beats);
        IsBeat = idx != lastIndex;
        lastIndex = idx;

        BeatIndex = idx;
        BeatPhase = (float)(beats - System.Math.Floor(beats));
        Pulse = Mathf.Pow(1f - BeatPhase, 4f);
    }
}