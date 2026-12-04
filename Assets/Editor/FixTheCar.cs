using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class FixTheCar
{
    [MenuItem("Tools/Fix The Car & Road")]
    public static void FixCar()
    {
        GameObject oldCar = GameObject.Find("Car");
        if (oldCar != null)
        {
            // Purane basic shapes delete karein (Body, Cabin, Spoiler, Wheels)
            foreach (Transform child in oldCar.transform)
            {
                if (child.name.Contains("Body") || child.name.Contains("Cabin") || child.name.Contains("Spoiler") || child.name.Contains("Wheel"))
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            // Nayi 3D Car Lagayein
            string carPath = "Assets/LowPolyCityFree/Prefabs/07_Vehicles/SM_LPC_Vehicle_CarSaloonBase_01.prefab";
            GameObject carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(carPath);
            
            if (carPrefab != null)
            {
                GameObject newCar = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
                newCar.transform.SetParent(oldCar.transform, false);
                // Car ki height adjust karein taake zameen ke barabar aaye
                newCar.transform.localPosition = new Vector3(0, -0.2f, 0);
                newCar.transform.localRotation = Quaternion.identity;
                Debug.Log("Asli 3D Car lag gayi!");
            }
        }

        // Scene ko save karein
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
