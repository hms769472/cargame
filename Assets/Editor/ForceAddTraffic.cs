using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class ForceAddTraffic
{
    public static void Execute()
    {
        GameObject car = GameObject.Find("Car");
        GameObject game = GameObject.Find("Game");

        // 1. TRAFFIC MANAGER BANAYEIN
        GameObject trafficMgr = GameObject.Find("TrafficManager");
        if (trafficMgr == null)
        {
            trafficMgr = new GameObject("TrafficManager");
            trafficMgr.transform.SetParent(game.transform);
        }

        TrafficSpawner spawner = trafficMgr.GetComponent<TrafficSpawner>();
        if (spawner == null) spawner = trafficMgr.AddComponent<TrafficSpawner>();
        spawner.car = car.transform;
        
        // 2. CAR SOUND ATTACH KAREIN
        if (car != null)
        {
            if (car.GetComponent<AudioSource>() == null)
            {
                AudioSource audio = car.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.spatialBlend = 0f;
            }
            if (car.GetComponent<CarSound>() == null)
            {
                car.AddComponent<CarSound>();
            }
        }

        // 3. SCENE SAVE KAREIN (Sab se zaroori step)
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        
        Debug.Log("Traffic aur Sound add ho gaye aur scene save bhi ho gaya!");
    }
}
