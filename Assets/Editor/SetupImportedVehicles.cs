#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click setup for the imported ground vehicles.
/// Run via  Tools > Setup Imported Vehicles  after Unity has imported the models.
/// Creates prefabs under Assets/GameAssets/Prefabs and registers the five
/// ground vehicles in VehicleCatalog (aircraft is intentionally excluded).
/// Safe to run repeatedly: existing prefab references are preserved.
/// </summary>
public static class SetupImportedVehicles
{
    static readonly (string folder, string modelFile, string displayName)[] Specs =
    {
        ("Vehicles/Ford_F150_Raptor", "2024-ford-f-150-raptor-r.glb", "Ford F-150 Raptor R"),
        ("Vehicles/Toyota_Hiace", "2005-toyota-hiace.glb", "Toyota Hiace 2005"),
        ("Vehicles/Toyota_Aeroace", "toyota-aeroace.glb", "Toyota Aeroace"),
        ("Vehicles/Scania_Touring", "scania-touring-2026.glb", "Scania Touring 2026"),
        ("Vehicles/Brisbane_Scania_Bus", "brisbane_city_scania_l94ub_bus_rhd_free.glb", "Brisbane Scania L94UB"),
    };

    const string Root = "Assets/GameAssets";
    const string PrefabDir = "Assets/GameAssets/Prefabs";
    const string CatalogPath = "Assets/Resources/VehicleCatalog.asset";

    [MenuItem("Tools/Setup Imported Vehicles")]
    public static void Run()
    {
        if (!AssetDatabase.IsValidFolder(PrefabDir))
        {
            if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets", "GameAssets");
            AssetDatabase.CreateFolder(Root, "Prefabs");
        }

        var catalog = AssetDatabase.LoadAssetAtPath<VehicleCatalog>(CatalogPath);
        if (catalog == null)
        {
            Debug.LogError("[SetupImportedVehicles] VehicleCatalog not found at " + CatalogPath);
            return;
        }

        var entries = new System.Collections.Generic.List<VehicleCatalog.Entry>(catalog.entries ?? new VehicleCatalog.Entry[0]);

        int created = 0, skipped = 0, missing = 0;
        foreach (var spec in Specs)
        {
            string modelPath = Root + "/" + spec.folder + "/" + spec.modelFile;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                if (spec.modelFile.EndsWith(".blend"))
                    Debug.LogWarning("[SetupImportedVehicles] Brisbane .blend not imported (Blender missing?). Convert to FBX/GLB first: " + modelPath);
                else
                    Debug.LogWarning("[SetupImportedVehicles] Model not found (not imported yet?): " + modelPath);
                missing++;
                continue;
            }

            // Detect missing meshes/materials on the model.
            var meshFilters = model.GetComponentsInChildren<MeshFilter>(true);
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (meshFilters.Length == 0)
                Debug.LogWarning("[SetupImportedVehicles] " + spec.displayName + ": no MeshFilter found.");
            if (renderers.Length == 0)
                Debug.LogWarning("[SetupImportedVehicles] " + spec.displayName + ": no Renderer found.");
            else if (renderers.Any(r => r.sharedMaterials.Any(m => m == null)))
                Debug.LogWarning("[SetupImportedVehicles] " + spec.displayName + ": missing material slots detected.");

            // Wheel reference validation (CarController.FindWheels looks for names containing wheel/tire/tyre).
            var wheelNodes = model.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.ToLowerInvariant().Contains("wheel") ||
                            t.name.ToLowerInvariant().Contains("tire") ||
                            t.name.ToLowerInvariant().Contains("tyre"))
                .ToArray();
            if (wheelNodes.Length == 0)
                Debug.LogWarning("[SetupImportedVehicles] " + spec.displayName + ": no wheel transforms detected; wheels will not spin.");
            else
                Debug.Log("[SetupImportedVehicles] " + spec.displayName + ": detected " + wheelNodes.Length + " wheel transforms.");

            string prefabPath = PrefabDir + "/" + spec.displayName.Replace(" ", "_") + ".prefab";

            // Preserve existing prefab reference if it already exists and is valid.
            var existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            GameObject prefab;
            if (existingPrefab != null)
            {
                prefab = existingPrefab;
                skipped++;
                Debug.Log("[SetupImportedVehicles] Prefab already exists, preserving: " + prefabPath);
            }
            else
            {
                prefab = PrefabUtility.SaveAsPrefabAsset(model, prefabPath);
                if (prefab == null)
                {
                    Debug.LogWarning("[SetupImportedVehicles] Could not create prefab: " + prefabPath);
                    missing++;
                    continue;
                }
                created++;
                Debug.Log("[SetupImportedVehicles] Created prefab: " + prefabPath);
            }

            // Register in catalog (avoid duplicates by prefab reference).
            bool exists = entries.Any(e => e != null && e.prefab == prefab);
            if (!exists)
            {
                entries.Add(new VehicleCatalog.Entry
                {
                    displayName = spec.displayName,
                    prefab = prefab,
                    scale = Vector3.one
                });
            }
        }

        catalog.entries = entries.ToArray();
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[SetupImportedVehicles] Done. Created=" + created + " reused=" + skipped + " missing=" + missing + " catalog=" + catalog.Count);
    }
}
#endif