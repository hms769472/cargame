using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class FixCarAlignment
{
    [MenuItem("Tools/Fix Car Alignment")]
    public static void FixAlignment()
    {
        // Car ko center mein set karein
        GameObject oldCar = GameObject.Find("Car");
        if (oldCar != null)
        {
            // Car ke andar jo nayi 3D car hai, usko center mein lagayein
            foreach (Transform child in oldCar.transform)
            {
                if (child.name.Contains("SM_LPC_Vehicle") || child.name.Contains("CarSaloon") || child.name.Contains("Vehicle"))
                {
                    // Position aur Rotation ko reset karein
                    child.localPosition = new Vector3(0f, 0f, 0f);
                    child.localRotation = Quaternion.identity; 
                    // Scale ko adjust karein taake tyre bahar na niklen
                    child.localScale = new Vector3(1f, 1f, 1f); 
                    Debug.Log("Car model reset to center!");
                }
            }
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
