using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

/// <summary>
/// One-time Editor setup for the crash / traffic / game-over systems.
///
/// Runs automatically after the project compiles (and whenever EndlessDrive is
/// opened) and can also be run from Tools > Setup Gameplay Systems.
/// It is idempotent: existing objects are reused, only missing pieces are added.
/// </summary>
[InitializeOnLoad]
public static class AutoSetupGameplay
{
    const string DoneKey = "AutoSetupGameplay.v1.Done";

    static AutoSetupGameplay()
    {
        EditorApplication.delayCall += TryAutoSetup;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        TryAutoSetup();
    }

    static void TryAutoSetup()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Setup(false);
    }

    [MenuItem("Tools/Setup Gameplay Systems")]
    public static void SetupFromMenu()
    {
        Setup(true);
    }

    public static void Setup(bool force)
    {
        if (!force && EditorPrefs.GetBool(DoneKey, false)) return;

        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid()) return;

        var game = GameObject.Find("Game");
        if (game == null)
        {
            Debug.LogWarning("[AutoSetupGameplay] No 'Game' object in the active scene. Open EndlessDrive.unity.");
            return;
        }

        // ---- GameManager ----
        var gm = Object.FindAnyObjectByType<GameManager>();
        if (gm == null)
        {
            var gmGO = new GameObject("GameManager");
            gmGO.transform.SetParent(game.transform, false);
            gm = gmGO.AddComponent<GameManager>();
        }

        // ---- GameOverUI ----
        if (Object.FindAnyObjectByType<GameOverUI>() == null)
        {
            var uiGO = new GameObject("GameOverUI");
            uiGO.transform.SetParent(game.transform, false);
            uiGO.AddComponent<GameOverUI>();
        }

        // ---- CrashFX ----
        if (Object.FindAnyObjectByType<CrashFX>() == null)
        {
            var fxGO = new GameObject("CrashFX");
            fxGO.transform.SetParent(game.transform, false);
            fxGO.AddComponent<CrashFX>();
        }

        // ---- Player physics + crash handler ----
        var car = Object.FindAnyObjectByType<CarController>();
        if (car != null)
        {
            if (car.GetComponent<PlayerCrashHandler>() == null)
                car.gameObject.AddComponent<PlayerCrashHandler>();

            var rb = car.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }

            var box = car.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.isTrigger = false;
                box.center = new Vector3(0f, 1f, 0f);
                box.size = new Vector3(2.2f, 2f, 4.5f);
            }

            // Keep a single, predictable collider on the root.
            foreach (var extra in car.GetComponentsInChildren<BoxCollider>())
            {
                if (extra != null && extra.gameObject != car.gameObject)
                    extra.enabled = false;
            }
        }

        // ---- Traffic prefabs ----
        var traffic = Object.FindAnyObjectByType<TrafficSpawner>();
        if (traffic != null)
        {
            var prefabs = LoadTrafficPrefabs();
            if (prefabs.Length > 0) traffic.trafficPrefabs = prefabs;
            if (traffic.car == null && car != null) traffic.car = car.transform;
        }

        // ---- Road themes (every road style from the pack) ----
        var road = Object.FindAnyObjectByType<RoadSpawner>();
        if (road != null)
        {
            if (road.themes == null || road.themes.Length == 0)
                road.themes = LoadRoadThemes();

            road.aheadCount = 7;
            road.behindCount = 4;
            road.retainBehind = 6;
            road.retainAhead = 9;
            road.car = car != null ? car.transform : road.car;
        }

        // ---- Wire GameManager ----
        gm.car = car;
        gm.traffic = traffic;
        gm.stunts = Object.FindAnyObjectByType<StuntTracker>();
        gm.coins = Object.FindAnyObjectByType<CoinSpawner>();
        gm.crashFX = Object.FindAnyObjectByType<CrashFX>();
        gm.gameOverUI = Object.FindAnyObjectByType<GameOverUI>();

        // ---- Build settings ----
        bool inBuild = false;
        foreach (var s in EditorBuildSettings.scenes)
        {
            if (s.path == scene.path) { inBuild = true; break; }
        }
        if (!inBuild)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.Insert(0, new EditorBuildSettingsScene(scene.path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorPrefs.SetBool(DoneKey, true);

        Debug.Log("[AutoSetupGameplay] Gameplay systems ready (crash, game over, traffic).");
    }

    static RoadTheme[] LoadRoadThemes()
    {
        const string dir = "Assets/KajamansRoads/Generated/Themes";

        var list = new List<RoadTheme>();
        AddTheme(list, dir + "/RoadTheme_Highway.prefab", "Highway", 14f, 4.67f, 6, 3, 6);
        AddTheme(list, dir + "/RoadTheme_Country.prefab", "Country", 6.5f, 4.5f, 2, 1, 4);
        AddTheme(list, dir + "/RoadTheme_Rural.prefab", "Rural", 6f, 5.5f, 2, 1, 4);

        if (list.Count == 0)
            Debug.LogWarning("[AutoSetupGameplay] No road themes found. Run Tools/Kajaman Roads/Rebuild All Road Themes.");

        return list.ToArray();
    }

    static void AddTheme(List<RoadTheme> list, string path, string name, float halfWidth,
                         float laneWidth, int laneCount, int oncoming, int maxCurve)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning("[AutoSetupGameplay] Missing road theme: " + path);
            return;
        }

        list.Add(new RoadTheme
        {
            name = name,
            prefab = prefab,
            length = 120f,
            halfWidth = halfWidth,
            laneWidth = laneWidth,
            laneCount = laneCount,
            oncomingLanes = oncoming,
            maxCurveIndex = maxCurve
        });
    }

    static GameObject[] LoadTrafficPrefabs()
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
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go != null) list.Add(go);
            else Debug.LogWarning("[AutoSetupGameplay] Missing traffic prefab: " + p);
        }
        return list.ToArray();
    }
}