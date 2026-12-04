#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class ImportedAssetsTests
{
    [Test]
    public void GameAssetsFolders_Exist()
    {
        string[] folders =
        {
            "Assets/GameAssets/Vehicles/Ford_F150_Raptor",
            "Assets/GameAssets/Vehicles/Toyota_Hiace",
            "Assets/GameAssets/Vehicles/Toyota_Aeroace",
            "Assets/GameAssets/Vehicles/Scania_Touring",
            "Assets/GameAssets/Vehicles/Brisbane_Scania_Bus",
            "Assets/GameAssets/Aircraft/FA18E_SuperHornet",
            "Assets/GameAssets/Prefabs",
        };
        foreach (var f in folders)
            Assert.IsTrue(AssetDatabase.IsValidFolder(f), "Missing folder: " + f);
    }

    [Test]
    public void VehicleCatalog_Exists()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<VehicleCatalog>("Assets/Resources/VehicleCatalog.asset");
        Assert.IsNotNull(catalog, "VehicleCatalog not found");
    }

    [Test]
    public void VehicleCatalog_HasNoNullEntries()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<VehicleCatalog>("Assets/Resources/VehicleCatalog.asset");
        if (catalog == null) { Assert.Ignore("Catalog missing"); return; }
        foreach (var e in catalog.entries)
        {
            if (e == null) continue;
            Assert.IsNotNull(e.prefab, "Catalog entry '" + e.displayName + "' has a null prefab reference");
        }
    }

    [Test]
    public void AircraftController_ScriptExists()
    {
        var ms = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Scripts/AircraftController.cs");
        Assert.IsNotNull(ms, "AircraftController.cs missing");
    }

    [Test]
    public void SetupImportedVehicles_ScriptExists()
    {
        var ms = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Editor/SetupImportedVehicles.cs");
        Assert.IsNotNull(ms, "SetupImportedVehicles.cs missing");
    }

    [Test]
    public void ValidateImportedAssets_ScriptExists()
    {
        var ms = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Editor/ValidateImportedAssets.cs");
        Assert.IsNotNull(ms, "ValidateImportedAssets.cs missing");
    }

    [Test]
    public void GlTFast_PackageConfigured()
    {
        string manifest = System.IO.File.ReadAllText("Packages/manifest.json");
        Assert.IsTrue(manifest.Contains("com.unity.cloud.gltfast"), "glTFast not in manifest.json");
    }

    [Test]
    public void TestFramework_PackageConfigured()
    {
        string manifest = System.IO.File.ReadAllText("Packages/manifest.json");
        Assert.IsTrue(manifest.Contains("com.unity.test-framework"), "test-framework not in manifest.json");
    }
}
#endif