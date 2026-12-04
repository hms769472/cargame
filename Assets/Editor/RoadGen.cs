using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.Text;
using System.IO;

/// <summary>
/// Builds the straight 120 m road prefabs used by <see cref="RoadSpawner"/>.
///
/// Every road in Kajaman's Roads is a 10-20 km curved mesh, so a clean straight
/// slice is cut out of each one, levelled, re-materialed for URP and saved as a
/// prefab. At runtime the slice is bent into curves and hills, which lets the
/// endless road use all of the pack's road styles.
/// </summary>
public static class RoadGen
{
    const string Highway = "Assets/KajamansRoads/Free/Prefabs/l20km_cc2_sl30_t(401509)_rw28_wh15_n1_RsBTW_MeshV00.prefab";
    const string Country = "Assets/KajamansRoads/Free/Prefabs/l10km_cc4_sl20_t(12123025)_rw10_wh3_n3_RsBTW_MeshV00.prefab";
    const string Rural = "Assets/KajamansRoads/Free/Prefabs/l10km_cc4_sl69_t(1212029)_rw12_wh15_n1_RsBtW_MeshV00.prefab";

    const string OutDir = "Assets/KajamansRoads/Generated/Themes";
    const string MatDir = "Assets/KajamansRoads/Generated/Materials";

    class Source
    {
        public string prefab;
        public string name;
        public float z0, z1;
        public float halfWidth;
        public float laneWidth;
        public int laneCount;
        public int oncomingLanes;
        public int maxCurveIndex;
    }

    static readonly Source[] Sources =
    {
        new Source { prefab = Highway, name = "Highway", z0 = 0f,    z1 = 120f, halfWidth = 14f,  laneWidth = 4.67f, laneCount = 6, oncomingLanes = 3, maxCurveIndex = 6 },
        new Source { prefab = Country, name = "Country", z0 = 1143f, z1 = 1263f, halfWidth = 6.5f, laneWidth = 4.5f,  laneCount = 2, oncomingLanes = 1, maxCurveIndex = 4 },
        new Source { prefab = Rural,   name = "Rural",   z0 = 860f,  z1 = 980f,  halfWidth = 6f,   laneWidth = 5.5f,  laneCount = 2, oncomingLanes = 1, maxCurveIndex = 4 },
    };

    public static string BuildAll()
    {
        var sb = new StringBuilder();

        if (!AssetDatabase.IsValidFolder("Assets/KajamansRoads/Generated"))
            AssetDatabase.CreateFolder("Assets/KajamansRoads", "Generated");
        if (!AssetDatabase.IsValidFolder(OutDir))
            AssetDatabase.CreateFolder("Assets/KajamansRoads/Generated", "Themes");

        foreach (var src in Sources)
        {
            try
            {
                sb.Append(Build(src));
            }
            catch (System.Exception e)
            {
                sb.Append(src.name).Append(" FAILED: ").Append(e.Message).Append('\n');
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return sb.ToString();
    }

    struct Vtx
    {
        public Vector3 p;
        public Vector3 n;
        public Vector2 uv;
        public Vector2 uv2;
    }

    static string Build(Source src)
    {
        var sb = new StringBuilder();
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(src.prefab);
        if (go == null) return src.name + ": source prefab missing\n";

        var mf = go.GetComponentInChildren<MeshFilter>();
        var mesh = mf.sharedMesh;
        var mr = mf.GetComponent<MeshRenderer>();
        if (mesh == null || mr == null) return src.name + ": source mesh missing\n";

        var v = mesh.vertices;
        var nrm = mesh.normals;
        var uv = mesh.uv;
        var uv2 = mesh.uv2;

        float len = src.z1 - src.z0;

        // --- dense centreline / elevation of the road surface (submesh 0) ---
        int steps = Mathf.CeilToInt(len * 2f) + 1;
        var lutX = new float[steps];
        var lutY = new float[steps];
        var lutW = new float[steps];
        BuildProfile(mesh, v, src.z0, src.z1, steps, lutX, lutY, lutW);

        float wMin = float.MaxValue, wMax = 0f, wSum = 0f;
        int wCount = 0;
        for (int i = 0; i < steps; i++)
        {
            if (lutW[i] <= 0.1f) continue;
            wMin = Mathf.Min(wMin, lutW[i]);
            wMax = Mathf.Max(wMax, lutW[i]);
            wSum += lutW[i];
            wCount++;
        }
        float avgW = wCount > 0 ? wSum / wCount : 0f;

        // --- build the straightened slice, clipping triangles at the window ---
        // Triangles are cut into thin z-bands so the mesh has rings every few
        // metres. The runtime bend then follows the road smoothly instead of
        // approximating a curve with 120 m chords.
        const float BandLength = 4f;
        int bands = Mathf.Max(1, Mathf.CeilToInt(len / BandLength));
        float bandLength = len / bands;

        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var uvs2 = new List<Vector2>();
        var trisPerSub = new List<List<int>>();
        var poly = new List<Vtx>();
        var clipped = new List<Vtx>();

        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            var tris = mesh.GetTriangles(sub);
            var idx = new List<int>();
            int subStart = verts.Count;

            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                poly.Clear();
                for (int k = 0; k < 3; k++)
                {
                    int i = tris[t + k];
                    poly.Add(new Vtx
                    {
                        p = v[i],
                        n = i < nrm.Length ? nrm[i] : Vector3.up,
                        uv = i < uv.Length ? uv[i] : Vector2.zero,
                        uv2 = i < uv2.Length ? uv2[i] : Vector2.zero
                    });
                }

                float tzmin = Mathf.Min(poly[0].p.z, Mathf.Min(poly[1].p.z, poly[2].p.z));
                float tzmax = Mathf.Max(poly[0].p.z, Mathf.Max(poly[1].p.z, poly[2].p.z));
                if (tzmax < src.z0 || tzmin > src.z1) continue;

                int b0 = Mathf.Clamp(Mathf.FloorToInt((tzmin - src.z0) / bandLength), 0, bands - 1);
                int b1 = Mathf.Clamp(Mathf.FloorToInt((tzmax - src.z0) / bandLength), 0, bands - 1);

                for (int b = b0; b <= b1; b++)
                {
                    float za = src.z0 + b * bandLength;
                    float zb = za + bandLength;

                    ClipZ(poly, za, zb, clipped);
                    if (clipped.Count < 3) continue;

                    int first = verts.Count;
                    for (int k = 0; k < clipped.Count; k++)
                    {
                        var c = clipped[k];
                        float cx = Sample(lutX, src.z0, src.z1, c.p.z);
                        float cy = Sample(lutY, src.z0, src.z1, c.p.z);
                        verts.Add(new Vector3(c.p.x - cx, c.p.y - cy, Mathf.Clamp(c.p.z - src.z0, 0f, len)));
                        normals.Add(c.n);
                        uvs.Add(c.uv);
                        uvs2.Add(c.uv2);
                    }
                    for (int k = 1; k + 1 < clipped.Count; k++)
                    {
                        idx.Add(first);
                        idx.Add(first + k);
                        idx.Add(first + k + 1);
                    }
                }
            }

            // Snap the road surface V range to whole texture repeats so the
            // asphalt pattern lines up from one segment to the next.
            if (sub == 0 && verts.Count > subStart)
            {
                float minV = float.MaxValue, maxV = float.MinValue;
                for (int i = subStart; i < verts.Count; i++)
                {
                    minV = Mathf.Min(minV, uvs[i].y);
                    maxV = Mathf.Max(maxV, uvs[i].y);
                }
                float span = maxV - minV;
                if (span > 0.001f)
                {
                    float repeats = Mathf.Max(1f, Mathf.Round(span));
                    float scale = repeats / span;
                    for (int i = subStart; i < verts.Count; i++)
                        uvs[i] = new Vector2(uvs[i].x, (uvs[i].y - minV) * scale);
                }
            }

            trisPerSub.Add(idx);
            sb.Append("  sub").Append(sub).Append(" tris=").Append(idx.Count / 3).Append('\n');
        }

        var built = new Mesh { name = "RoadTheme_" + src.name };
        if (verts.Count > 65000) built.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        built.SetVertices(verts);
        built.SetNormals(normals);
        built.SetUVs(0, uvs);
        built.SetUVs(1, uvs2);
        built.subMeshCount = trisPerSub.Count;
        for (int s = 0; s < trisPerSub.Count; s++) built.SetTriangles(trisPerSub[s], s, false);
        built.RecalculateBounds();

        // --- materials ---
        var mats = new Material[mr.sharedMaterials.Length];
        for (int i = 0; i < mats.Length; i++)
            mats[i] = MapMaterial(mr.sharedMaterials[i], sb);

        // --- assets ---
        string meshPath = OutDir + "/RoadTheme_" + src.name + ".asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(built, meshPath);

        var root = new GameObject("RoadTheme_" + src.name);
        var nmf = root.AddComponent<MeshFilter>();
        nmf.sharedMesh = built;
        var nmr = root.AddComponent<MeshRenderer>();
        nmr.sharedMaterials = mats;
        nmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        string prefabPath = OutDir + "/RoadTheme_" + src.name + ".prefab";
        AssetDatabase.DeleteAsset(prefabPath);
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);

        sb.Append("  ").Append(src.name)
          .Append(": len=").Append(len)
          .Append(" verts=").Append(verts.Count)
          .Append(" width=").Append(wMin.ToString("F1")).Append("..").Append(wMax.ToString("F1"))
          .Append(" avgWidth=").Append(avgW.ToString("F1"))
          .Append(" lanes=").Append(src.laneCount)
          .Append(" -> ").Append(prefabPath).Append('\n');

        return sb.ToString();
    }

    static void BuildProfile(Mesh mesh, Vector3[] v, float z0, float z1, int steps,
                             float[] outX, float[] outY, float[] outW)
    {
        var lo = new float[steps];
        var hi = new float[steps];
        var ys = new float[steps];
        var n = new int[steps];
        for (int i = 0; i < steps; i++) { lo[i] = float.MaxValue; hi[i] = float.MinValue; }

        var tris = mesh.GetTriangles(0);
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            var a = v[tris[t]];
            var b = v[tris[t + 1]];
            var c = v[tris[t + 2]];

            float tzmin = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
            float tzmax = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            if (tzmax < z0 - 0.5f || tzmin > z1 + 0.5f) continue;

            int i0 = Mathf.Clamp(Mathf.CeilToInt((tzmin - z0) * (steps - 1) / (z1 - z0)), 0, steps - 1);
            int i1 = Mathf.Clamp(Mathf.FloorToInt((tzmax - z0) * (steps - 1) / (z1 - z0)), 0, steps - 1);

            for (int i = i0; i <= i1; i++)
            {
                float z = z0 + i * (z1 - z0) / (steps - 1);
                float mn = float.MaxValue, mx = float.MinValue, sy = 0f;
                int cnt = 0;
                Edge(a, b, z, ref mn, ref mx, ref sy, ref cnt);
                Edge(b, c, z, ref mn, ref mx, ref sy, ref cnt);
                Edge(c, a, z, ref mn, ref mx, ref sy, ref cnt);
                if (cnt == 0) continue;
                lo[i] = Mathf.Min(lo[i], mn);
                hi[i] = Mathf.Max(hi[i], mx);
                ys[i] += sy / cnt;
                n[i]++;
            }
        }

        for (int i = 0; i < steps; i++)
        {
            if (n[i] == 0) { outX[i] = 0f; outY[i] = 0f; outW[i] = 0f; continue; }
            outX[i] = (lo[i] + hi[i]) * 0.5f;
            outY[i] = ys[i] / n[i];
            outW[i] = hi[i] - lo[i];
        }

        // Fill any empty sample by walking to the nearest filled neighbour.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < steps; i++)
            {
                if (n[i] != 0) continue;
                int a = i - 1, b = i + 1;
                while (a >= 0 && n[a] == 0) a--;
                while (b < steps && n[b] == 0) b++;
                if (a >= 0 && b < steps)
                {
                    float t = (i - a) / (float)(b - a);
                    outX[i] = Mathf.Lerp(outX[a], outX[b], t);
                    outY[i] = Mathf.Lerp(outY[a], outY[b], t);
                }
                else if (a >= 0) { outX[i] = outX[a]; outY[i] = outY[a]; }
                else if (b < steps) { outX[i] = outX[b]; outY[i] = outY[b]; }
            }
        }
    }

    static void Edge(Vector3 a, Vector3 b, float z, ref float mn, ref float mx, ref float sy, ref int c)
    {
        float dz = b.z - a.z;
        if (Mathf.Abs(dz) < 1e-4f) return;
        float t = (z - a.z) / dz;
        if (t < 0f || t > 1f) return;
        float x = Mathf.Lerp(a.x, b.x, t);
        if (x < mn) mn = x;
        if (x > mx) mx = x;
        sy += Mathf.Lerp(a.y, b.y, t);
        c++;
    }

    static float Sample(float[] lut, float z0, float z1, float z)
    {
        int steps = lut.Length;
        float t = Mathf.Clamp01((z - z0) / (z1 - z0)) * (steps - 1);
        int i = Mathf.Clamp(Mathf.FloorToInt(t), 0, steps - 2);
        return Mathf.Lerp(lut[i], lut[i + 1], t - i);
    }

    /// <summary>Sutherland-Hodgman clip against z0 and z1, keeping every attribute.</summary>
    static void ClipZ(List<Vtx> input, float z0, float z1, List<Vtx> output)
    {
        output.Clear();
        ClipPlane(input, output, z0, true);
        if (output.Count == 0) return;
        var second = new List<Vtx>(output);
        ClipPlane(second, output, z1, false);
    }

    static void ClipPlane(List<Vtx> input, List<Vtx> output, float z, bool keepAbove)
    {
        output.Clear();
        for (int i = 0; i < input.Count; i++)
        {
            var a = input[i];
            var b = input[(i + 1) % input.Count];
            bool aIn = keepAbove ? a.p.z >= z : a.p.z <= z;
            bool bIn = keepAbove ? b.p.z >= z : b.p.z <= z;

            if (aIn) output.Add(a);
            if (aIn != bIn)
            {
                float t = (z - a.p.z) / (b.p.z - a.p.z);
                output.Add(Lerp(a, b, t));
            }
        }
    }

    static Vtx Lerp(Vtx a, Vtx b, float t)
    {
        return new Vtx
        {
            p = Vector3.Lerp(a.p, b.p, t),
            n = Vector3.Lerp(a.n, b.n, t),
            uv = Vector2.Lerp(a.uv, b.uv, t),
            uv2 = Vector2.Lerp(a.uv2, b.uv2, t)
        };
    }

    // ---------------------------------------------------------------- materials

    static Material MapMaterial(Material src, StringBuilder log)
    {
        if (src == null) return null;

        switch (src.name)
        {
            case "6RoadMat": return LoadExisting("Kajaman_Road6");
            case "GuardRailMat": return LoadExisting("Kajaman_GuardRail");
            case "GrassMat": return LoadExisting("Kajaman_Grass");
            case "TreesMat": return LoadExisting("Kajaman_Trees");
        }

        string outName = "URP_" + Sanitize(src.name);
        string path = MatDir + "/" + outName + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Texture2D tex = null;
        if (src.HasProperty("_MainTex")) tex = src.mainTexture as Texture2D;
        if (tex == null && src.HasProperty("_BaseMap")) tex = src.GetTexture("_BaseMap") as Texture2D;

        bool cutout = src.IsKeywordEnabled("_ALPHATEST_ON");
        bool unlit = src.shader != null && src.shader.name.Contains("Unlit");
        string shaderName = src.shader != null ? src.shader.name : "";
        if (shaderName.Contains("Cutout") || shaderName.Contains("Transparent")) cutout = true;
        string lower = src.name.ToLowerInvariant();
        if (lower.Contains("corn") || lower.Contains("tree") || lower.Contains("leaf")) cutout = true;

        var shader = unlit || cutout
            ? Shader.Find("Universal Render Pipeline/Unlit")
            : Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");

        var m = new Material(shader) { name = outName };
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
        }

        Color tint = Color.white;
        if (src.HasProperty("_Color")) tint = src.GetColor("_Color");
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);

        if (shader.name.Contains("Lit"))
        {
            if (src.HasProperty("_Glossiness") && m.HasProperty("_Smoothness"))
                m.SetFloat("_Smoothness", src.GetFloat("_Glossiness"));
            m.SetFloat("_Metallic", 0f);
            if (src.HasProperty("_BumpMap") && m.HasProperty("_BumpMap"))
            {
                var bump = src.GetTexture("_BumpMap");
                if (bump != null)
                {
                    m.SetTexture("_BumpMap", bump);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
        }

        if (cutout)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.4f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f);
            m.renderQueue = 2450;
        }

        AssetDatabase.CreateAsset(m, path);
        log.Append("    material ").Append(src.name).Append(" -> ").Append(outName)
           .Append(tex != null ? " (" + tex.name + ")" : " (no texture)").Append('\n');
        return m;
    }

    static Material LoadExisting(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + name + ".mat");
    }

    static string Sanitize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
        return sb.ToString();
    }
}
