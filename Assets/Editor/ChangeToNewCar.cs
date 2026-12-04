using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using System.IO;

public class ChangeToNewCar
{
    [MenuItem("Tools/Change To New Car")]
    public static void ChangeCar()
    {
        string carPrefabPath = "C:/Users/TECH SOLUTION/unity_basics/Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Classic Car_9.prefab";
        string folderPath = Path.GetDirectoryName(carPrefabPath);
        
        // 1. URP Shader Fix (Pink color hatane ke liye)
        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { folderPath });
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");

        if (urpLit != null)
        {
            foreach (string matGuid in materialGuids)
            {
                string matPath = AssetDatabase.GUIDToAssetPath(matGuid);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat != null)
                {
                    mat.shader = urpLit;
                    EditorUtility.SetDirty(mat);
                }
            }
        }

        // 2. Purani car ko delete karein (LowPolyCityFree wali)
        GameObject oldCar = GameObject.Find("Car");
        if (oldCar != null)
        {
            for (int i = oldCar.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = oldCar.transform.GetChild(i);
                if (child.name.Contains("SM_LPC_Vehicle") || child.name.Contains("CarSaloon"))
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            // 3. Nayi car lagayein
            GameObject carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(carPrefabPath);
            if (carPrefab != null)
            {
                GameObject newCar = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
                newCar.transform.SetParent(oldCar.transform, false);
                newCar.transform.localPosition = new Vector3(0f, 0f, 0f);
                newCar.transform.localRotation = Quaternion.identity;
                Debug.Log("Nayi car lag gayi: " + carPrefabPath);
            }
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
