using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class FinalTrafficSetup
{
    public static void Execute()
    {
        GameObject carObj = GameObject.Find("Car");
        GameObject gameRoot = GameObject.Find("Game");

        if (carObj == null || gameRoot == null) return;

        // --- 1. SOUND SETUP ---
        AudioSource audio = carObj.GetComponent<AudioSource>();
        if (audio == null) audio = carObj.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;

        CarSound soundScript = carObj.GetComponent<CarSound>();
        if (soundScript == null) soundScript = carObj.AddComponent<CarSound>();
        soundScript.carController = carObj.GetComponent<CarController>();

        // --- 2. TRAFFIC SETUP ---
        GameObject trafficObj = GameObject.Find("TrafficManager");
        if (trafficObj == null)
        {
            trafficObj = new GameObject("TrafficManager");
            trafficObj.transform.SetParent(gameRoot.transform);
        }

        TrafficSpawner spawner = trafficObj.GetComponent<TrafficSpawner>();
        if (spawner == null) spawner = trafficObj.AddComponent<TrafficSpawner>();
        
        spawner.car = carObj.transform;

        // Scene save karein
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log("Final Setup Done!");
    }
}
