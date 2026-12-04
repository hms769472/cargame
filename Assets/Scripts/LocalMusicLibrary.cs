using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Local song browser. Drop .mp3/.ogg/.wav files into StreamingAssets/Music,
/// then search and play them from the options menu. BPM is remembered per song
/// (or auto-estimated once) so BeatSync can still drive lights and scoring.
/// </summary>
[DisallowMultipleComponent]
public class LocalMusicLibrary : MonoBehaviour
{
    [System.Serializable]
    public class Track
    {
        public string name;
        public string path;
        public string extension;
    }

    [Header("References")]
    public BeatSync beat;
    public ProceduralMusic procedural;
    public AudioSource source;

    readonly List<Track> tracks = new List<Track>();
    int requestId;

    public IReadOnlyList<Track> Tracks => tracks;
    public string CurrentName { get; private set; } = "Procedural Beat";
    public bool IsPlayingLocal { get; private set; }
    public double CurrentBpm => beat != null ? beat.Bpm : 0.0;
    public System.Action Changed;

    void Awake()
    {
        if (beat == null) beat = FindAnyObjectByType<BeatSync>();
        if (procedural == null) procedural = FindAnyObjectByType<ProceduralMusic>();
        if (source == null) source = beat != null ? beat.source : null;
        if (source == null && procedural != null) source = procedural.Source;
        if (source == null) source = GetComponent<AudioSource>();

        Scan();
    }

    public void Scan()
    {
        tracks.Clear();

        string dir = Path.Combine(Application.streamingAssetsPath, "Music");
        if (dir.StartsWith("http", System.StringComparison.OrdinalIgnoreCase) ||
            dir.StartsWith("jar:", System.StringComparison.OrdinalIgnoreCase))
            return; // mobile archives are scanned by the platform loader instead

        if (!Directory.Exists(dir)) return;

        string[] files = Directory.GetFiles(dir);
        for (int i = 0; i < files.Length; i++)
        {
            string ext = Path.GetExtension(files[i]).ToLowerInvariant();
            if (!IsSupported(ext)) continue;

            tracks.Add(new Track
            {
                name = Path.GetFileNameWithoutExtension(files[i]),
                path = files[i],
                extension = ext
            });
        }

        tracks.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
    }

    public List<Track> Search(string query)
    {
        var result = new List<Track>();
        if (string.IsNullOrWhiteSpace(query))
        {
            result.AddRange(tracks);
            return result;
        }

        string q = query.Trim().ToLowerInvariant();
        for (int i = 0; i < tracks.Count; i++)
            if (tracks[i].name.ToLowerInvariant().Contains(q)) result.Add(tracks[i]);
        return result;
    }

    public void PlayTrack(Track track, int bpmOverride = 0)
    {
        if (track == null || source == null) return;
        int id = ++requestId;
        StartCoroutine(LoadAndPlay(track, bpmOverride, id));
    }

    IEnumerator LoadAndPlay(Track track, int bpmOverride, int id)
    {
        AudioType type = AudioTypeOf(track.extension);
        string url = ToUrl(track.path);

        using (var request = UnityWebRequestMultimedia.GetAudioClip(url, type))
        {
            yield return request.SendWebRequest();

            if (id != requestId) yield break;
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("[LocalMusicLibrary] Could not load " + track.name + ": " + request.error);
                yield break;
            }

            AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
            if (clip == null) yield break;
            clip.name = track.name;

            if (procedural != null) procedural.SetExternalMode(true);
            source.Stop();
            source.clip = clip;
            source.loop = true;
            source.Play();

            int bpm = bpmOverride;
            if (bpm <= 0) bpm = PlayerPrefs.GetInt(BpmKey(track), 0);
            if (bpm <= 0) bpm = EstimateBpm(clip);
            if (bpm < 60 || bpm > 220) bpm = 120;

            PlayerPrefs.SetInt(BpmKey(track), bpm);
            PlayerPrefs.Save();

            if (beat != null)
            {
                beat.useMusicBpm = false;
                beat.bpm = bpm;
            }

            CurrentName = track.name;
            IsPlayingLocal = true;
            Changed?.Invoke();
        }
    }

    public void PlayProcedural()
    {
        ++requestId;

        if (procedural != null) procedural.PlayProcedural();
        else if (source != null && source.clip != null) { source.Stop(); source.Play(); }

        if (beat != null) beat.useMusicBpm = true;
        CurrentName = "Procedural Beat";
        IsPlayingLocal = false;
        Changed?.Invoke();
    }

    // ------------------------------------------------------------- BPM estimate

    static int EstimateBpm(AudioClip clip)
    {
        if (clip == null || clip.frequency <= 0 || clip.samples <= 0) return 120;

        int frames = Mathf.Min(clip.samples, clip.frequency * 60);
        float[] raw = new float[frames * clip.channels];
        if (!clip.GetData(raw, 0)) return 120;

        float[] mono = new float[frames];
        for (int i = 0; i < frames; i++) mono[i] = raw[i * clip.channels];

        const int window = 1024;
        const int hop = 512;
        int count = (mono.Length - window) / hop;
        if (count < 16) return 120;

        float[] onset = new float[count];
        float prev = 0f;
        for (int w = 0; w < count; w++)
        {
            float sum = 0f;
            int start = w * hop;
            for (int j = 0; j < window; j += 4)
                sum += mono[start + j] * mono[start + j];
            float rms = Mathf.Sqrt(sum / (window / 4));

            onset[w] = Mathf.Max(0f, rms - prev);
            prev = rms;
        }

        float fps = clip.frequency / (float)hop;
        int minLag = Mathf.Max(2, Mathf.RoundToInt(fps * 60f / 180f));
        int maxLag = Mathf.Min(count - 1, Mathf.RoundToInt(fps * 60f / 60f));
        if (maxLag <= minLag) return 120;

        float best = 0f;
        int bestLag = minLag;
        for (int lag = minLag; lag <= maxLag; lag++)
        {
            float sum = 0f;
            int n = 0;
            for (int i = lag; i < count; i++)
            {
                sum += onset[i] * onset[i - lag];
                n++;
            }
            float corr = n > 0 ? sum / n : 0f;
            if (corr > best)
            {
                best = corr;
                bestLag = lag;
            }
        }

        if (best < 1e-6f) return 120;

        float bpm = 60f * fps / bestLag;
        while (bpm < 70f) bpm *= 2f;
        while (bpm > 180f) bpm /= 2f;
        return Mathf.Clamp(Mathf.RoundToInt(bpm), 60, 200);
    }

    // ------------------------------------------------------------------ helpers

    static string BpmKey(Track track) => "drive.music.bpm." + track.name.ToLowerInvariant();

    static bool IsSupported(string ext) =>
        ext == ".mp3" || ext == ".ogg" || ext == ".wav" || ext == ".aif" ||
        ext == ".aiff" || ext == ".mp2" || ext == ".mod" || ext == ".xm" || ext == ".s3m";

    static AudioType AudioTypeOf(string ext)
    {
        switch (ext)
        {
            case ".ogg": return AudioType.OGGVORBIS;
            case ".wav": return AudioType.WAV;
            case ".aif":
            case ".aiff": return AudioType.AIFF;
            case ".mp2": return AudioType.MPEG;
            case ".mod": return AudioType.MOD;
            case ".xm": return AudioType.XM;
            case ".s3m": return AudioType.S3M;
            default: return AudioType.MPEG;
        }
    }

    static string ToUrl(string path)
    {
        if (path.StartsWith("http", System.StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("file:", System.StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("jar:", System.StringComparison.OrdinalIgnoreCase))
            return path;
        return new System.Uri(path).AbsoluteUri;
    }
}
