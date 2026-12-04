using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class MenuCarFix
{
    [MenuItem("Tools/Add Sport Car NOW")]
    public static void AddCar()
    {
        // 1. Hierarchy mein Car dhundhein
        GameObject carRoot = GameObject.Find("Car");
        if (carRoot == null) return;

        // 2. Project se car load karein
        string carPath = "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Sport Car_39.prefab";
        GameObject carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(carPath);

        if (carPrefab != null)
        {
            // Purane parts delete karein
            for (int i = carRoot.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = carRoot.transform.GetChild(i);
                if (child.name != "BoostParticles" && child.name != "BeatLight")
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            // Nayi car lagayein
            GameObject newCar = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            newCar.transform.SetParent(carRoot.transform, false);
            newCar.transform.localPosition = Vector3.zero;
            newCar.transform.localRotation = Quaternion.identity;
            newCar.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f); 
            
            Debug.Log("Sport Car lag gayi!");
        }
        else
        {
            Debug.LogError("Car ka prefab is path par nahi mila!");
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
