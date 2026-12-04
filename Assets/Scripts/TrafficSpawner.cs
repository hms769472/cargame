using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Streams traffic along the <see cref="RoadPath"/> on both sides of the
/// player, so reversing never shows an empty road. All traffic is kinematic:
/// it follows the road exactly and <see cref="PlayerCrashHandler"/> measures
/// contacts in road space, so a car can never slip between frames without
/// registering a hit.
/// </summary>
[DisallowMultipleComponent]
public class TrafficSpawner : MonoBehaviour
{
    public static TrafficSpawner Instance { get; private set; }

    [Header("References")]
    public Transform car;
    public GameObject[] trafficPrefabs;

    [Header("Streaming")]
    public float spawnDistance = 230f;
    public float extraSpawnRange = 140f;
    public float despawnAhead = 430f;
    public float despawnBehind = 150f;
    public float spawnRate = 0.75f;

    [Header("Traffic")]
    public bool trafficEnabled = true;
    [Tooltip("Spawn traffic behind the player too, so reversing never looks empty.")]
    public bool spawnBothDirections = true;
    public float minSpeed = 10f;
    public float maxSpeed = 24f;
    [Range(0f, 1f)] public float oncomingChance = 0.35f;

    public readonly List<TrafficCar> Cars = new List<TrafficCar>();

    float nextSpawnTime;
    bool stopped;
    CarController carController;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
#if UNITY_EDITOR
        if (trafficPrefabs == null || trafficPrefabs.Length == 0) LoadPrefabsInEditor();
#endif
        if (car == null)
        {
            carController = FindAnyObjectByType<CarController>();
            if (carController != null) car = carController.transform;
        }
        if (carController == null && car != null) carController = car.GetComponent<CarController>();

        if (trafficPrefabs == null || trafficPrefabs.Length == 0)
            Debug.LogWarning("[TrafficSpawner] No traffic prefabs assigned.");
    }

    void Update()
    {
        if (stopped || !trafficEnabled) return;

        var road = RoadSpawner.Instance;
        if (road == null || !road.Ready) return;

        if (carController == null)
        {
            carController = FindAnyObjectByType<CarController>();
            if (carController == null) return;
        }

        float carS = carController.PathReady ? carController.DistanceAlongPath : road.PlayerStartS;

        if (Time.time >= nextSpawnTime)
        {
            nextSpawnTime = Time.time + spawnRate;
            SpawnTraffic(road, carS, true);
            if (spawnBothDirections) SpawnTraffic(road, carS, false);
        }

        for (int i = Cars.Count - 1; i >= 0; i--)
        {
            var t = Cars[i];
            if (t == null) { Cars.RemoveAt(i); continue; }

            if (t.s < carS - despawnBehind || t.s > carS + despawnAhead)
            {
                Destroy(t.gameObject);
                Cars.RemoveAt(i);
            }
        }
    }

    void SpawnTraffic(RoadSpawner road, float carS, bool ahead)
    {
        if (trafficPrefabs == null || trafficPrefabs.Length == 0) return;

        var prefab = trafficPrefabs[Random.Range(0, trafficPrefabs.Length)];
        if (prefab == null) return;

        float distance = spawnDistance + Random.Range(0f, extraSpawnRange);
        float s = ahead ? carS + distance : carS - distance;
        s = Mathf.Clamp(s, road.Path.StartS + 6f, road.Path.EndS - 6f);
        if (Mathf.Abs(s - carS) < 40f) return; // never pop traffic on top of the player

        var theme = road.ThemeForS(s);
        if (theme == null || theme.laneCount <= 0) return;

        bool oncoming = Random.value < oncomingChance && theme.oncomingLanes > 0;
        int lane = oncoming
            ? Random.Range(0, theme.oncomingLanes)
            : Random.Range(theme.oncomingLanes, theme.laneCount);

        float lateral = theme.LaneOffset(lane);
        if (IsOccupied(s, lateral, 18f)) return;

        var go = Instantiate(prefab, transform);
        go.name = prefab.name + "_Traffic";
        go.transform.rotation = Quaternion.identity;

        // No physics: traffic is moved in road space, and contacts are checked
        // analytically in PlayerCrashHandler.
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        float speed = Random.Range(minSpeed, maxSpeed);
        var traffic = go.AddComponent<TrafficCar>();
        traffic.Init(road.Path, s, lane, oncoming, speed, carController, theme);
        Cars.Add(traffic);
    }

    bool IsOccupied(float s, float lateral, float radius)
    {
        for (int i = 0; i < Cars.Count; i++)
        {
            var c = Cars[i];
            if (c == null) continue;
            if (Mathf.Abs(c.s - s) < radius && Mathf.Abs(c.lateral - lateral) < 3f) return true;
        }
        return false;
    }

    /// <summary>Options menu toggle. Turning traffic off clears every live car.</summary>
    public void SetTrafficEnabled(bool enabled)
    {
        trafficEnabled = enabled;
        if (!enabled) ClearTraffic();
        else nextSpawnTime = Time.time; // repopulate immediately
    }

    public void ClearTraffic()
    {
        for (int i = 0; i < Cars.Count; i++)
            if (Cars[i] != null) Destroy(Cars[i].gameObject);
        Cars.Clear();
    }

    public void OnPlayerCrashed()
    {
        stopped = true;
        for (int i = 0; i < Cars.Count; i++)
            if (Cars[i] != null) Cars[i].SetCrashed();
    }

#if UNITY_EDITOR
    void LoadPrefabsInEditor()
    {
        string[] paths =
        {
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Classic Car_9.prefab",
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Hatchback Car_15.prefab",
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/N_Muscle Car_10.prefab",
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Police Car N_4.prefab",
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Military Vehicle_3.prefab",
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/N Van_10.prefab"
        };

        var list = new List<GameObject>();
        foreach (var p in paths)
        {
            var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go != null) list.Add(go);
            else Debug.LogWarning("[TrafficSpawner] Missing prefab: " + p);
        }

        trafficPrefabs = list.ToArray();
    }
#endif
}
