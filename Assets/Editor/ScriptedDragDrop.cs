using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public class ScriptedDragDrop
{
    public static void Execute()
    {
        // 1. Hierarchy mein Car dhundhein
        GameObject carRoot = GameObject.Find("Car");
        if (carRoot == null)
        {
            Debug.LogError("Hierarchy mein 'Car' object nahi mila!");
            return;
        }

        // 2. Project se car load karein (Exact Path)
        string carPath = "Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Sport Car_39.prefab";
        GameObject carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(carPath);

        if (carPrefab != null)
        {
            // 3. Purane bekaar parts delete karein (agar bache hain)
            for (int i = carRoot.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = carRoot.transform.GetChild(i);
                if (child.name != "BoostParticles" && child.name != "BeatLight")
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            // 4. Nayi car ko "Car" ke andar daalein (Drag & Drop jaisa)
            GameObject newCar = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            newCar.transform.SetParent(carRoot.transform, false);
            
            // 5. Transform ko exactly 0 karein taake center mein aaye
            newCar.transform.localPosition = Vector3.zero;
            newCar.transform.localRotation = Quaternion.identity;
            newCar.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f); 
            
            Debug.Log("Scripted Drag & Drop kamyab! Car lag gayi.");
        }
        else
        {
            Debug.LogError("Car ka prefab load nahi hua. Path check karein.");
        }

        // 6. Scene save karein taake changes permanent hon
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
    }
}
