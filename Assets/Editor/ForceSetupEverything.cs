using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class ForceSetupEverything
{
    public static void Execute()
    {
        GameObject carObj = GameObject.Find("Car");
        GameObject gameRoot = GameObject.Find("Game");

        if (carObj == null || gameRoot == null)
        {
            Debug.LogError("Car ya Game object nahi mila!");
            return;
        }

        // --- 1. SOUND SETUP ---
        AudioSource audio = carObj.GetComponent<AudioSource>();
        if (audio == null) audio = carObj.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;

        CarSound soundScript = carObj.GetComponent<CarSound>();
        if (soundScript == null) soundScript = carObj.AddComponent<CarSound>();
        soundScript.carController = carObj.GetComponent<CarController>();

        // --- 2. TRAFFIC SETUP ---
        GameObject trafficManager = GameObject.Find("TrafficManager");
        if (trafficManager == null)
        {
            trafficManager = new GameObject("TrafficManager");
            trafficManager.transform.SetParent(gameRoot.transform);
        }
        
        TrafficSpawner spawner = trafficManager.GetComponent<TrafficSpawner>();
        if (spawner == null) spawner = trafficManager.AddComponent<TrafficSpawner>();
        
        spawner.car = carObj.transform; // Car ka reference set karein
        
        // Traffic gaadiyon ke paths check karein
        string[] paths = {
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Classic Car_9.prefab",
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Hatchback Car_1.prefab",
            "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/N_Muscle Car_10.prefab"
        };

        // Agar TrafficSpawner script mein paths hardcoded hain, toh woh chalega. 
        // Agar nahi, toh hum check karte hain ke prefab mojood hai ya nahi.
        bool foundAny = false;
        foreach (string p in paths)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(p) != null) foundAny = true;
        }
        
        if (!foundAny) Debug.LogWarning("Traffic ke prefabs nahi mile! Path check karein.");

        // Scene save karein
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        
        Debug.Log("Force Setup Complete! Sound aur Traffic attach ho gaye.");
    }
}
