#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Validates the imported vehicle/aircraft assets and the VehicleCatalog.
/// Run via  Tools > Validate Imported Assets.
/// Reports missing models, materials, meshes, colliders, scripts and catalog issues.
/// </summary>
public static class ValidateImportedAssets
{
    static readonly string[] GroundVehicleFolders =
    {
        "Assets/GameAssets/Vehicles/Ford_F150_Raptor",
        "Assets/GameAssets/Vehicles/Toyota_Hiace",
        "Assets/GameAssets/Vehicles/Toyota_Aeroace",
        "Assets/GameAssets/Vehicles/Scania_Touring",
        "Assets/GameAssets/Vehicles/Brisbane_Scania_Bus",
    };
    static readonly string AircraftFolder = "Assets/GameAssets/Aircraft/FA18E_SuperHornet";

    [MenuItem("Tools/Validate Imported Assets")]
    public static void Run()
    {
        int errors = 0, warnings = 0;

        // 1. Folder existence
        foreach (var f in GroundVehicleFolders.Concat(new[] { AircraftFolder }))
        {
            if (!AssetDatabase.IsValidFolder(f))
            {
                Debug.LogError("[Validate] Missing folder: " + f);
                errors++;
            }
        }

        // 2. Model files present
        string[] expectedModels =
        {
            "Assets/GameAssets/Vehicles/Ford_F150_Raptor/2024-ford-f-150-raptor-r.glb",
            "Assets/GameAssets/Vehicles/Toyota_Hiace/2005-toyota-hiace.glb",
            "Assets/GameAssets/Vehicles/Toyota_Aeroace/toyota-aeroace.glb",
            "Assets/GameAssets/Vehicles/Scania_Touring/scania-touring-2026.glb",
            "Assets/GameAssets/Vehicles/Brisbane_Scania_Bus/brisbane_city_scania_l94ub_bus_rhd_free.glb",
            "Assets/GameAssets/Aircraft/FA18E_SuperHornet/FA-18E AGM-65E.obj",
        };
        foreach (var m in expectedModels)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(m);
            if (go == null)
            {
                if (m.EndsWith(".blend"))
                    Debug.LogWarning("[Validate] Brisbane .blend not imported (Blender missing or not converted): " + m);
                else
                    Debug.LogWarning("[Validate] Model not imported yet: " + m);
                warnings++;
            }
            else
            {
                var mfs = go.GetComponentsInChildren<MeshFilter>(true);
                var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var rrs = go.GetComponentsInChildren<Renderer>(true);
                if (mfs.Length == 0 && smrs.Length == 0) { Debug.LogError("[Validate] " + m + " has no meshes."); errors++; }
                if (rrs.Any(r => r.sharedMaterials.Any(mat => mat == null))) { Debug.LogWarning("[Validate] " + m + " has missing material slots."); warnings++; }

                // Wheel detection
                var wheels = go.GetComponentsInChildren<Transform>(true)
                    .Where(t => { var n = t.name.ToLowerInvariant(); return n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre"); })
                    .Count();
                Debug.Log("[Validate] " + Path.GetFileName(m) + ": meshes=" + (mfs.Length + smrs.Length) + " renderers=" + rrs.Length + " wheels=" + wheels);
            }
        }

        // 3. Prefabs
        string[] expectedPrefabs =
        {
            "Assets/GameAssets/Prefabs/Ford_F-150_Raptor_R.prefab",
            "Assets/GameAssets/Prefabs/Toyota_Hiace_2005.prefab",
            "Assets/GameAssets/Prefabs/Toyota_Aeroace.prefab",
            "Assets/GameAssets/Prefabs/Scania_Touring_2026.prefab",
            "Assets/GameAssets/Prefabs/Brisbane_Scania_L94UB.prefab",
        };
        foreach (var p in expectedPrefabs)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (pf == null)
            {
                Debug.LogWarning("[Validate] Prefab not generated yet: " + p);
                warnings++;
                continue;
            }
            // Check colliders / rigidbody (visual models don't need them, but report)
            var cols = pf.GetComponentsInChildren<Collider>(true);
            var rbs = pf.GetComponentsInChildren<Rigidbody>(true);
            Debug.Log("[Validate] " + Path.GetFileName(p) + ": colliders=" + cols.Length + " rigidbodies=" + rbs.Length);
        }

        // 4. VehicleCatalog
        var catalog = AssetDatabase.LoadAssetAtPath<VehicleCatalog>("Assets/Resources/VehicleCatalog.asset");
        if (catalog == null)
        {
            Debug.LogError("[Validate] VehicleCatalog not found.");
            errors++;
        }
        else
        {
            Debug.Log("[Validate] VehicleCatalog entries=" + catalog.Count);
            foreach (var e in catalog.entries)
            {
                if (e == null || e.prefab == null)
                {
                    Debug.LogError("[Validate] VehicleCatalog has a null/missing prefab entry: " + (e != null ? e.displayName : "<null>"));
                    errors++;
                }
            }
        }

        // 5. AircraftController script
        var ac = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Scripts/AircraftController.cs");
        if (ac == null) { Debug.LogWarning("[Validate] AircraftController.cs not found."); warnings++; }

        // 6. glTFast package
        string manifest = File.ReadAllText("Packages/manifest.json");
        if (!manifest.Contains("com.unity.cloud.gltfast"))
        {
            Debug.LogError("[Validate] glTFast package missing from manifest.json.");
            errors++;
        }
        else
        {
            Debug.Log("[Validate] glTFast package present.");
        }

        Debug.Log("[Validate] Finished: errors=" + errors + " warnings=" + warnings);
    }
}
#endif