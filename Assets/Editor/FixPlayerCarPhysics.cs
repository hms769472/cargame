using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class FixPlayerCarPhysics
{
    [MenuItem("Tools/Fix Player Car Physics")]
    public static void Execute()
    {
        GameObject car = GameObject.Find("Car");
        if (car != null)
        {
            car.tag = "Player";
            
            if (car.GetComponent<Rigidbody>() == null)
            {
                Rigidbody rb = car.AddComponent<Rigidbody>();
                rb.isKinematic = true; // Kinematic taake physics car ko idhar udhar na kare
            }
            
            if (car.GetComponent<BoxCollider>() == null)
            {
                BoxCollider col = car.AddComponent<BoxCollider>();
                col.size = new Vector3(2f, 2f, 4.5f);
                col.center = new Vector3(0, 1f, 0);
            }
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
    }
}
