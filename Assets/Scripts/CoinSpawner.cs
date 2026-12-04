using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Spawns coin trails along the <see cref="RoadPath"/> ahead of the player and
/// recycles them behind. Coins sit in the right-hand (player's) lanes and follow
/// the road's curves and hills.
/// </summary>
[DisallowMultipleComponent]
public class CoinSpawner : MonoBehaviour
{
    [Header("References (auto-found if empty)")]
    public Transform car;
    public StuntTracker stunts;

    [Header("Spawning")]
    public float spawnAhead = 260f;
    public float despawnBehind = 45f;
    public float spawnInterval = 14f;
    public int minGroupSize = 1;
    public int maxGroupSize = 4;
    public float groupSpacing = 3.4f;
    public float coinHeight = 1.15f;
    public int coinValue = 10;

    [Header("Audio")]
    public AudioSource audioSource;
    [Range(0f, 1f)] public float volume = 0.8f;

    public int CoinsCollected { get; private set; }
    public int CoinsSpawned { get; private set; }

    /// <summary>Player pref behind the menu's COIN SOUND toggle.</summary>
    public const string PrefCoinSound = "drive.coinsound.enabled";
    static bool coinSoundEnabled;
    static bool coinSoundLoaded;

    /// <summary>Play the coin "ding"? Saved between sessions (default ON).</summary>
    public static bool CoinSoundEnabled
    {
        get
        {
            if (!coinSoundLoaded)
            {
                coinSoundEnabled = PlayerPrefs.GetInt(PrefCoinSound, 1) == 1;
                coinSoundLoaded = true;
            }
            return coinSoundEnabled;
        }
        set
        {
            coinSoundEnabled = value;
            coinSoundLoaded = true;
            PlayerPrefs.SetInt(PrefCoinSound, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    readonly List<Coin> active = new List<Coin>();

    Transform coinRoot;
    CarController carController;
    RoadSpawner road;
    float nextS;
    bool started;
    AudioClip dingClip;
    Material coinMaterial;

    void Start()
    {
        if (car == null)
        {
            carController = FindAnyObjectByType<CarController>();
            if (carController != null) car = carController.transform;
        }
        if (carController == null && car != null) carController = car.GetComponent<CarController>();
        if (stunts == null) stunts = FindAnyObjectByType<StuntTracker>();

        var rootGO = new GameObject("Coins");
        rootGO.transform.SetParent(transform, false);
        coinRoot = rootGO.transform;

        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        dingClip = BuildDingClip();
        coinMaterial = BuildCoinMaterial();
    }

    void Update()
    {
        if (coinRoot == null) return;

        if (!started)
        {
            road = RoadSpawner.Instance;
            if (road == null || !road.Ready) return;
            if (carController == null) carController = FindAnyObjectByType<CarController>();
            if (carController == null || !carController.PathReady) return;

            nextS = carController.DistanceAlongPath + 30f;
            started = true;
        }

        float carS = carController.DistanceAlongPath;

        int guard = 0;
        while (nextS < carS + spawnAhead && guard++ < 40)
        {
            SpawnGroup(nextS);
            nextS += spawnInterval;
        }

        for (int i = active.Count - 1; i >= 0; i--)
        {
            var coin = active[i];
            if (coin == null) { active.RemoveAt(i); continue; }
            if (coin.pathS < carS - despawnBehind || coin.pathS > carS + spawnAhead + 90f)
            {
                Destroy(coin.gameObject);
                active.RemoveAt(i);
            }
        }
    }

    void SpawnGroup(float s)
    {
        var theme = road.ThemeForS(s);
        if (theme == null || theme.laneCount <= 0) return;

        int count = Random.Range(minGroupSize, maxGroupSize + 1);

        int firstLane = Mathf.Min(theme.oncomingLanes, theme.laneCount - 1);
        int lane = Random.Range(firstLane, theme.laneCount);
        float lateral = theme.LaneOffset(lane);

        for (int i = 0; i < count; i++)
            SpawnCoin(s + i * groupSpacing, lateral);
    }

    void SpawnCoin(float s, float lateral)
    {
        if (!road.Path.Evaluate(s, out Vector3 pos, out float yaw, out _, out _, out _)) return;

        Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        pos += right * lateral;
        pos.y += coinHeight;

        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Coin";
        go.transform.SetParent(coinRoot, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(0.75f, 0.07f, 0.75f);

        var renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = coinMaterial;

        var existing = go.GetComponent<Collider>();
        if (existing != null) Destroy(existing);
        var trigger = go.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 0.6f;

        var coin = go.AddComponent<Coin>();
        coin.value = coinValue;
        coin.car = car;
        coin.pathS = s;
        coin.onCollected = HandleCollected;
        active.Add(coin);

        CoinsSpawned++;
    }

    void HandleCollected(Coin coin)
    {
        CoinsCollected++;

        if (stunts != null)
            stunts.AddScore(coin != null ? coin.value : coinValue);

        if (CoinSoundEnabled && audioSource != null && dingClip != null)
            audioSource.PlayOneShot(dingClip, volume);
    }

    Material BuildCoinMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        var m = new Material(shader) { name = "Coin_Gold" };
        Color gold = new Color(1f, 0.72f, 0.08f);

        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", gold);
        if (m.HasProperty("_Color")) m.SetColor("_Color", gold);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.75f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.85f);

        m.EnableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionColor"))
            m.SetColor("_EmissionColor", new Color(1f, 0.55f, 0.05f) * 2.2f);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

        return m;
    }

    AudioClip BuildDingClip()
    {
        const int sr = 44100;
        int n = Mathf.RoundToInt(sr * 0.35f);
        var data = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Exp(-t * 10f);
            float s = Mathf.Sin(2f * Mathf.PI * 1318.5f * t) * 0.6f   // E6
                    + Mathf.Sin(2f * Mathf.PI * 1975.5f * t) * 0.4f;  // B6
            data[i] = s * env * 0.5f;
        }

        var clip = AudioClip.Create("CoinDing", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}
