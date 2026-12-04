using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class FixLightingAndCamera
{
    [MenuItem("Tools/Fix Lighting & Camera")]
    public static void FixLighting()
    {
        // 1. Fog (Dhund) ko hataayein jo door ki road ko kaala kar raha hai
        RenderSettings.fog = false;
        
        // 2. Main Camera ki settings theek karein
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.clearFlags = CameraClearFlags.SolidColor; // Skybox ki jagah Solid Color
            mainCam.backgroundColor = new Color(0.6f, 0.7f, 0.9f); // Aasman jaisa halka blue rang
            mainCam.farClipPlane = 1000f; // Door tak dekhne ke liye
        }

        // 3. Directional Light (Suraj) ko theek karein
        Light[] lights = Object.FindObjectsByType<Light>();
        foreach (Light l in lights)
        {
            if (l.type == LightType.Directional)
            {
                l.intensity = 1.2f; // Roshni barhayen
            }
        }

        // 4. Road Prefab ki lighting ko fix karein (Agar material issue hai)
        // Hum road ko Ambient Light se roshan karenge
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.5f); 

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("Lighting and Camera Fixed!");
    }
}
