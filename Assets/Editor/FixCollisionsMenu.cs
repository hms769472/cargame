using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class FixCollisionsMenu
{
    [MenuItem("Tools/FIX COLLISIONS NOW")]
    public static void FixNow()
    {
        // 1. Player Car ko Rigidbody aur Collider dein
        GameObject playerCar = GameObject.Find("Car");
        if (playerCar != null)
        {
            playerCar.tag = "Player";
            
            Rigidbody rb = playerCar.GetComponent<Rigidbody>();
            if (rb == null) rb = playerCar.AddComponent<Rigidbody>();
            rb.isKinematic = true; 
            rb.useGravity = false;
            
            BoxCollider col = playerCar.GetComponent<BoxCollider>();
            if (col == null) col = playerCar.AddComponent<BoxCollider>();
            col.size = new Vector3(2.2f, 2f, 4.5f);
            col.center = new Vector3(0, 1f, 0);
            col.isTrigger = false; // Collider solid hona chahiye
        }

        // 2. TrafficManager ko update karein taake nayi gaadiyan collision ke sath aayen
        GameObject trafficMgr = GameObject.Find("TrafficManager");
        if (trafficMgr != null)
        {
            TrafficSpawner spawner = trafficMgr.GetComponent<TrafficSpawner>();
            if (spawner != null) 
            {
                // Agar spawner script mein reference nahi hai, toh attach karein
                if (spawner.car == null) spawner.car = playerCar.transform;
            }
        }

        // 3. Scene save karein
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        
        Debug.Log("Collisions Fixed! Ab gaadiyan takrayengi aur awaz aayegi.");
    }
}
