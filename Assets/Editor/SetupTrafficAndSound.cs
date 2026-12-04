using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class SetupTrafficAndSound
{
    [MenuItem("Tools/Setup Traffic & Sound")]
    public static void Setup()
    {
        GameObject carObj = GameObject.Find("Car");
        GameObject gameRoot = GameObject.Find("Game");

        if (carObj != null && gameRoot != null)
        {
            // 1. Car Sound lagayein
            if (carObj.GetComponent<AudioSource>() == null)
            {
                AudioSource audio = carObj.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.spatialBlend = 0f;
            }
            if (carObj.GetComponent<CarSound>() == null)
            {
                carObj.AddComponent<CarSound>();
            }

            // 2. Traffic Spawner banayein (Agar pehle se nahi hai)
            if (gameRoot.GetComponentInChildren<TrafficSpawner>() == null)
            {
                GameObject trafficObj = new GameObject("TrafficManager");
                trafficObj.transform.SetParent(gameRoot.transform);
                TrafficSpawner spawner = trafficObj.AddComponent<TrafficSpawner>();
                spawner.car = carObj.transform;
                Debug.Log("Traffic aur Sound setup ho gaya!");
            }
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
