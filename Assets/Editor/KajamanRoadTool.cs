using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Tools menu entry points for the Kajaman's Roads themes.
///
/// "Rebuild All Road Themes" cuts a straight 120 m slice out of each road in the
/// pack (6-lane highway, country road, rural road) and rebuilds the URP
/// materials. "Apply To Scene" points the RoadSpawner at those slices so the
/// endless road uses every style.
/// </summary>
public static class KajamanRoadTool
{
    const string ThemeDir = "Assets/KajamansRoads/Generated/Themes";

    [MenuItem("Tools/Kajaman Roads/Rebuild All Road Themes")]
    public static void Rebuild()
    {
        Debug.Log("[KajamanRoad] Building road themes...\n" + RoadGen.BuildAll());
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[KajamanRoad] Road themes rebuilt.");
    }

    [MenuItem("Tools/Kajaman Roads/Apply To Scene")]
    public static void ApplyToScene()
    {
        var road = Object.FindAnyObjectByType<RoadSpawner>();
        var traffic = Object.FindAnyObjectByType<TrafficSpawner>();
        var coins = Object.FindAnyObjectByType<CoinSpawner>();
        var car = Object.FindAnyObjectByType<CarController>();
        var ground = GameObject.Find("Ground");

        if (road == null)
        {
            Debug.LogError("[KajamanRoad] No RoadSpawner in the active scene.");
            return;
        }

        var themes = new[]
        {
            MakeTheme("Highway", 14f, 4.67f, 6, 3, 6),
            MakeTheme("Country", 6.5f, 4.5f, 2, 1, 4),
            MakeTheme("Rural", 6f, 5.5f, 2, 1, 4)
        };

        if (themes[0] == null)
        {
            Debug.LogError("[KajamanRoad] Road theme prefabs missing. Run Tools/Kajaman Roads/Rebuild All Road Themes first.");
            return;
        }

        var list = new System.Collections.Generic.List<RoadTheme>();
        foreach (var t in themes)
            if (t != null && t.prefab != null) list.Add(t);

        road.themes = list.ToArray();
        road.aheadCount = 7;
        road.behindCount = 4;
        road.retainBehind = 6;
        road.retainAhead = 9;
        road.car = car != null ? car.transform : road.car;
        road.ground = ground != null ? ground.transform : road.ground;

        if (traffic != null && car != null) traffic.car = car.transform;

        if (coins != null)
        {
            if (car != null) coins.car = car.transform;
            if (Object.FindAnyObjectByType<StuntTracker>() != null)
                coins.stunts = Object.FindAnyObjectByType<StuntTracker>();
        }

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[KajamanRoad] Applied " + list.Count + " road themes to " + scene.path);
    }

    static RoadTheme MakeTheme(string name, float halfWidth, float laneWidth,
                               int laneCount, int oncoming, int maxCurve)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            ThemeDir + "/RoadTheme_" + name + ".prefab");

        if (prefab == null)
        {
            Debug.LogWarning("[KajamanRoad] Missing theme prefab: " + name);
            return null;
        }

        return new RoadTheme
        {
            name = name,
            prefab = prefab,
            length = 120f,
            halfWidth = halfWidth,
            laneWidth = laneWidth,
            laneCount = laneCount,
            oncomingLanes = oncoming,
            maxCurveIndex = maxCurve
        };
    }
}
