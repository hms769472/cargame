using UnityEngine;
using UnityEditor;
using System.Text;

/// <summary>
/// Re-creates the Kajaman road materials for URP (the pack ships Built-in
/// "Standard" materials, which URP cannot render) and assigns them to the
/// generated road segment prefab.
/// </summary>
public static class FixRoadMaterials
{
    const string Dir = "Assets/KajamansRoads/Generated/Materials";
    const string PrefabPath = "Assets/KajamansRoads/Generated/RoadSegment_Kajaman.prefab";

    public static string Run()
    {
        var sb = new StringBuilder();

        if (!AssetDatabase.IsValidFolder(Dir))
            AssetDatabase.CreateFolder("Assets/KajamansRoads/Generated", "Materials");

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) return "URP lit shader missing";

        var roadTex = Tex("Assets/KajamansRoads/Textures/Road_6lane_dark02.png");
        var railTex = Tex("Assets/KajamansRoads/Textures/Guardrails01.png");
        var railNrm = Tex("Assets/KajamansRoads/Textures/Guardrails01_n.png");
        var grassTex = Tex("Assets/KajamansRoads/Textures/GrassGreenTexture512x512.png");

        var road = MakeLit(lit, "Kajaman_Road6", roadTex, 0.28f, null, false);
        var rail = MakeLit(lit, "Kajaman_GuardRail", railTex, 0.55f, railNrm, false);
        var grass = MakeLit(lit, "Kajaman_Grass", grassTex, 0.09f, null, false);

        var trees = MakeUnlitCutout("Kajaman_Trees", Tex("Assets/KajamansRoads/Textures/WideTreeLine.png"));

        var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
        var mr = contents.GetComponent<MeshRenderer>();
        if (mr == null) { PrefabUtility.UnloadPrefabContents(contents); return "renderer missing"; }

        mr.sharedMaterials = new[] { road, rail, grass, trees };
        PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
        PrefabUtility.UnloadPrefabContents(contents);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        sb.Append("materials assigned: ")
          .Append(road.name).Append(", ")
          .Append(rail.name).Append(", ")
          .Append(grass.name).Append(", ")
          .Append(trees.name);
        return sb.ToString();
    }

    static Texture2D Tex(string path)
    {
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (t == null) Debug.LogWarning("[FixRoadMaterials] Missing texture: " + path);
        return t;
    }

    static Material MakeLit(Shader lit, string name, Texture2D tex, float smooth, Texture2D bump, bool cutout)
    {
        string path = Dir + "/" + name + ".mat";
        AssetDatabase.DeleteAsset(path);

        var m = new Material(lit) { name = name };
        if (tex != null)
        {
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
        }
        if (bump != null)
        {
            m.SetTexture("_BumpMap", bump);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);

        if (cutout)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.4f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f); // double sided
            m.renderQueue = 2450;
        }

        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Material MakeUnlitCutout(string name, Texture2D tex)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");

        string path = Dir + "/" + name + ".mat";
        AssetDatabase.DeleteAsset(path);

        var m = new Material(shader) { name = name };
        if (tex != null)
        {
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
        }
        else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);

        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.4f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Cull", 0f); // double sided billboard treeline
        m.SetFloat("_Surface", 0f);
        m.renderQueue = 2450;

        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
