using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using System.IO;

public class ReplaceWithNewCar
{
    [MenuItem("Tools/Replace With New Car")]
    public static void ReplaceCar()
    {
        string carPath = "C:/Users/TECH SOLUTION/unity_basics/Assets/Awbmecreations/Mobile Optimize-Free Low Poly Cars/Prefabs/Air Plane_1.prefab";
        string folderPath = Path.GetDirectoryName(carPath);

        // 1. Pink material fix karein (URP)
        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { folderPath });
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit != null)
        {
            foreach (string matGuid in materialGuids)
            {
                string matPath = AssetDatabase.GUIDToAssetPath(matGuid);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat != null) { mat.shader = urpLit; EditorUtility.SetDirty(mat); }
            }
        }

        // 2. Purani car ke saare visual parts (Cabin, Wheels, Body, purani model) delete karein
        GameObject oldCar = GameObject.Find("Car");
        if (oldCar != null)
        {
            for (int i = oldCar.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = oldCar.transform.GetChild(i);
                if (child.name != "BoostParticles" && child.name != "BeatLight")
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            // 3. Nayi car lagayein
            GameObject carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(carPath);
            if (carPrefab != null)
            {
                GameObject newCar = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
                newCar.transform.SetParent(oldCar.transform, false);
                // Position aur rotation reset taake center mein aaye
                newCar.transform.localPosition = new Vector3(0f, 0f, 0f);
                newCar.transform.localRotation = Quaternion.identity;
                Debug.Log("Nayi car lag gayi!");
            }
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
