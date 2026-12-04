using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class UltimateCarFix
{
    public static void Execute()
    {
        GameObject carRoot = GameObject.Find("Car");
        if (carRoot == null) { Debug.LogError("Car object missing!"); return; }

        // Purane saare visual parts delete karein
        for (int i = carRoot.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = carRoot.transform.GetChild(i);
            if (child.name != "BoostParticles" && child.name != "BeatLight")
            {
                Object.DestroyImmediate(child.gameObject);
            }
        }

        // Aapki nayi Sport Car ka exact path
        string carPath = "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Sport Car_39.prefab";
        GameObject carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(carPath);

        if (carPrefab != null)
        {
            // Nayi car lagayein
            GameObject newCar = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            newCar.transform.SetParent(carRoot.transform, false);
            
            // Position, Rotation aur Scale perfect set karein
            newCar.transform.localPosition = new Vector3(0f, 0f, 0f);
            newCar.transform.localRotation = Quaternion.identity;
            newCar.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f); 
            
            Debug.Log("Nayi Sport Car successfully lag gayi!");
        }
        else
        {
            Debug.LogError("Car path par nahi mili: " + carPath);
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
