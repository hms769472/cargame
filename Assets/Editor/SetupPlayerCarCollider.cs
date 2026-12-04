using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class SetupPlayerCarCollider
{
    [MenuItem("Tools/Setup Player Car For Collision")]
    public static void Execute()
    {
        GameObject car = GameObject.Find("Car");
        if (car != null)
        {
            car.tag = "Player";
            
            // Agar collider nahi hai toh lagayein
            if (car.GetComponent<BoxCollider>() == null)
            {
                BoxCollider col = car.AddComponent<BoxCollider>();
                col.isTrigger = true;
                col.size = new Vector3(2f, 2f, 4f);
                col.center = new Vector3(0, 1f, 0);
            }
            
            Debug.Log("Player Car Collider and Tag setup done!");
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
    }
}
