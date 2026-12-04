using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-shot setup for the new driving options: creates the vehicle catalog
/// asset and wires the runtime components into EndlessDrive.unity.
/// Safe to run repeatedly.
/// </summary>
public static class DrivingFeaturesSetup
{
    const string ScenePath = "Assets/Scenes/EndlessDrive.unity";
    const string CatalogPath = "Assets/Resources/VehicleCatalog.asset";

    const string Awb = "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/";
    const string City = "Assets/LowPolyCityFree/Prefabs/07_Vehicles/";

    [MenuItem("Tools/Setup Driving Features")]
    public static void Setup()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            scene = EditorSceneManager.OpenScene(ScenePath);

        VehicleCatalog catalog = BuildCatalog();
        WireScene(catalog);

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[DrivingFeaturesSetup] Vehicles=" + catalog.Count +
                  " scene wired. Press Play to use TAB / M options.");
    }

    static VehicleCatalog BuildCatalog()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");

        var catalog = AssetDatabase.LoadAssetAtPath<VehicleCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<VehicleCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        var list = new List<VehicleCatalog.Entry>();
        Add(list, "Sport Car", Awb + "Sport Car_39.prefab", 1.2f);
        Add(list, "Classic Car", Awb + "Classic Car_9.prefab", 1.2f);
        Add(list, "Hatchback", Awb + "Hatchback Car_15.prefab", 1.2f);
        Add(list, "Muscle Car", Awb + "N_Muscle Car_10.prefab", 1.2f);
        Add(list, "Police Car", Awb + "Police Car N_4.prefab", 1.2f);
        Add(list, "Military Vehicle", Awb + "Military Vehicle_3.prefab", 1.2f);
        Add(list, "Van", Awb + "N Van_10.prefab", 1.2f);
        Add(list, "Monster Truck", Awb + "Monster Truck_12.prefab", 1.2f);
        Add(list, "Pick Up", Awb + "Pick Up_11.prefab", 1.2f);
        // Excluded: aircraft are not part of the driving game.
        // Add(list, "Air Plane", Awb + "Air Plane_1.prefab", 1.2f);
        Add(list, "City Hatchback", City + "SM_LPC_Vehicle_CarHatchFiveDoor_01.prefab", 1f);
        Add(list, "City Saloon", City + "SM_LPC_Vehicle_CarSaloonBase_01.prefab", 1f);
        Add(list, "City Van", City + "SM_LPC_Vehicle_VanSmallPanel_01.prefab", 1f);
        Add(list, "City Truck", City + "SM_LPC_Vehicle_TruckRigidBox_01.prefab", 1f);
        // Excluded: bicycle is not a drivable vehicle in this game.
        // Add(list, "City Bicycle", City + "SM_LPC_Vehicle_BikeCycleCity_01.prefab", 1f);

        catalog.entries = list.ToArray();
        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    static void Add(List<VehicleCatalog.Entry> list, string display, string path, float scale)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning("[DrivingFeaturesSetup] Missing prefab: " + path);
            return;
        }
        list.Add(new VehicleCatalog.Entry
        {
            displayName = display,
            prefab = prefab,
            scale = new Vector3(scale, scale, scale)
        });
    }

    static void WireScene(VehicleCatalog catalog)
    {
        var car = GameObject.Find("Car");
        var audio = GameObject.Find("Audio");
        var game = GameObject.Find("Game");
        var trafficGO = GameObject.Find("TrafficManager");

        if (car == null)
        {
            Debug.LogError("[DrivingFeaturesSetup] Car object not found.");
            return;
        }

        Transform modelRoot = car.transform.Find("VehicleModel");
        if (modelRoot == null)
        {
            modelRoot = new GameObject("VehicleModel").transform;
            modelRoot.SetParent(car.transform, false);
        }

        // Move the current visual prefab under the swappable model container.
        // Boost particles and beat lights stay on the Car root.
        for (int i = car.transform.childCount - 1; i >= 0; i--)
        {
            var child = car.transform.GetChild(i);
            if (child == modelRoot) continue;

            string n = child.name.ToLowerInvariant();
            bool helper = n.Contains("boost") || n.Contains("particle") ||
                          n.Contains("beatlight") || n.Contains("light");
            if (helper) continue;

            if (child.GetComponentInChildren<MeshRenderer>(true) != null)
            {
                child.SetParent(modelRoot, false);
                child.localPosition = Vector3.zero;
                child.localRotation = Quaternion.identity;
            }
        }

        var customizer = car.GetComponent<VehicleCustomizer>();
        if (customizer == null) customizer = car.AddComponent<VehicleCustomizer>();
        customizer.modelRoot = modelRoot;
        customizer.catalog = catalog;
        customizer.car = car.GetComponent<CarController>();
        customizer.cameraRig = Object.FindAnyObjectByType<ChaseCamera>();
        EditorUtility.SetDirty(customizer);

        if (trafficGO != null)
        {
            var traffic = trafficGO.GetComponent<TrafficSpawner>();
            if (traffic != null)
            {
                traffic.trafficEnabled = true;
                traffic.spawnBothDirections = true;
                EditorUtility.SetDirty(traffic);
            }
        }

        if (audio != null)
        {
            var library = audio.GetComponent<LocalMusicLibrary>();
            if (library == null) library = audio.AddComponent<LocalMusicLibrary>();
            library.beat = Object.FindAnyObjectByType<BeatSync>();
            library.procedural = audio.GetComponent<ProceduralMusic>();
            library.source = audio.GetComponent<AudioSource>();
            EditorUtility.SetDirty(library);
        }
        else Debug.LogWarning("[DrivingFeaturesSetup] Audio object not found.");

        if (game != null)
        {
            if (game.GetComponent<OptionsMenu>() == null) game.AddComponent<OptionsMenu>();
        }
        else Debug.LogWarning("[DrivingFeaturesSetup] Game object not found.");
    }
}
