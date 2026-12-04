using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Extracts a drivable centre-line from the imported static track scenes
/// (Forest dirt road / Tahiti dirt track) and stores it as JSON in
/// Assets/Resources/TrackPaths/.  Runtime loads the JSON and feeds the points
/// into RoadPath, so the car drives on the real baked road of the scene.
///
/// Menu: Tools > Extract Track Paths
/// </summary>
public static class TrackPathExtractor
{
    const float Cell = 0.5f;          // grid resolution in metres
    const float SampleStep = 10f;     // metres between saved centre-line points
    const float PreferredHalfWidth = 3f;

    class Spec
    {
        public string name;           // output file name (Resources/TrackPaths/<name>)
        public string displayName;
        public string modelPath;
        public bool colorRule;         // false = material name rule, true = colour rule
        public float keepFraction;     // keep components >= this fraction of the largest
        public int dilate;             // grid dilation passes before path finding
    }

    static readonly Spec[] Specs =
    {
        new Spec
        {
            name = "forest", displayName = "FOREST DIRT ROAD",
            modelPath = "Assets/GameAssets/ForestNight/a_forest_3_with_a_road_at_night_for_game.glb",
            colorRule = true, keepFraction = 0.05f, dilate = 2
        },
        new Spec
        {
            name = "tahiti", displayName = "TAHITI DIRT TRACK",
            modelPath = "Assets/GameAssets/TahitiDirtTrack/source/tahitidirt.glb",
            colorRule = true, keepFraction = 0.10f, dilate = 1
        }
    };

    [MenuItem("Tools/Extract Track Paths")]
    public static void ExtractAll()
    {
        foreach (var spec in Specs)
        {
            try { ExtractOne(spec); }
            catch (System.Exception e) { Debug.LogError("[TrackPath] " + spec.name + " FAILED: " + e); }
        }
        AssetDatabase.Refresh();
    }

    public static void ExtractForestOnly()
    {
        try { ExtractOne(Specs[0]); } catch (System.Exception e) { Debug.LogError("[TrackPath] forest FAILED: " + e); }
        AssetDatabase.Refresh();
    }

    // ------------------------------------------------------------------ grid

    class Grid
    {
        public int w, h;
        public float ox, oz;           // world position of cell (0,0) corner
        public bool[] road;
        public float[] hsum;
        public int[] hcnt;
        public float[] dist;           // EDT, metres

        public int IX(int x, int y) => y * w + x;
        public float H(int i) => hcnt[i] > 0 ? hsum[i] / hcnt[i] : 0f;
        public Vector3 Center(int x, int y) =>
            new Vector3(ox + (x + 0.5f) * Cell, H(IX(x, y)), oz + (y + 0.5f) * Cell);
    }

    static void ExtractOne(Spec spec)
    {
        var model = AssetDatabase.LoadMainAssetAtPath(spec.modelPath) as GameObject;
        if (model == null) { Debug.LogError("[TrackPath] cannot load " + spec.modelPath); return; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.transform.position = Vector3.zero;
        inst.transform.rotation = Quaternion.identity;
        inst.name = spec.name;

        var sb = new StringBuilder();
        sb.AppendLine("[TrackPath] " + spec.name + " from " + spec.modelPath);

        // Bounds ------------------------------------------------------------
        bool any = false;
        Bounds b = default;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any) { Object.DestroyImmediate(inst); Debug.LogError("[TrackPath] no renderers"); return; }

        var grid = new Grid
        {
            w = Mathf.CeilToInt(b.size.x / Cell) + 4,
            h = Mathf.CeilToInt(b.size.z / Cell) + 4,
            ox = b.min.x - 2f * Cell,
            oz = b.min.z - 2f * Cell
        };
        grid.road = new bool[grid.w * grid.h];
        grid.hsum = new float[grid.w * grid.h];
        grid.hcnt = new int[grid.w * grid.h];
        sb.AppendLine("  grid " + grid.w + "x" + grid.h + " cells @ " + Cell + "m");

        // Rasterise road triangles ------------------------------------------
        var texCache = new Dictionary<Texture2D, Color32[]>();
        long marked = 0, considered = 0;

        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mesh = mf.sharedMesh;
            var verts = mesh.vertices;
            var norms = mesh.normals;
            var uvs = mesh.uv;
            var mats = r.sharedMaterials;
            int subCount = Mathf.Min(mesh.subMeshCount, mats.Length);

            for (int s = 0; s < subCount; s++)
            {
                var m = mats[s];
                if (m == null) continue;

                bool isRoadSubmesh;
                Texture2D tex = null;
                Color32 matColor = Color.white;
                if (spec.colorRule)
                {
                    tex = m.GetTexture("baseColorTexture") as Texture2D;
                    if (tex == null) tex = m.GetTexture("_BaseMap") as Texture2D;
                    if (tex == null) tex = m.mainTexture as Texture2D;
                    if (tex == null && m.HasProperty("_BaseColor")) matColor = m.GetColor("_BaseColor");
                    else if (tex == null && m.HasProperty("_Color")) matColor = m.GetColor("_Color");
                    // In colorRule mode we consider all submeshes and decide per-triangle (or per-material when no texture).
                    isRoadSubmesh = true;
                }
                else
                {
                    string n = m.name.ToLowerInvariant();
                    isRoadSubmesh = (n.Contains("road") || n.Contains("asphalt") || n.Contains("track")) && !n.Contains("ground");
                }
                if (!isRoadSubmesh) continue;

                Color32[] px = null;
                if (spec.colorRule && tex != null && !texCache.TryGetValue(tex, out px)) px = ReadPixels(tex, texCache);

                var tris = mesh.GetTriangles(s);
                considered += tris.Length / 3;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];

                    if (spec.colorRule)
                    {
                        Vector3 n0 = norms.Length > i0 ? r.transform.TransformDirection(norms[i0]) : Vector3.up;
                        Vector3 n1 = norms.Length > i1 ? r.transform.TransformDirection(norms[i1]) : Vector3.up;
                        Vector3 n2 = norms.Length > i2 ? r.transform.TransformDirection(norms[i2]) : Vector3.up;
                        if ((n0.y + n1.y + n2.y) / 3f < 0.94f) continue;   // not flat => not a road
                        Color32 sample = matColor;
                        if (tex != null)
                        {
                            Vector2 uv0 = uvs.Length > i0 ? uvs[i0] : Vector2.zero;
                            Vector2 uv1 = uvs.Length > i1 ? uvs[i1] : Vector2.zero;
                            Vector2 uv2 = uvs.Length > i2 ? uvs[i2] : Vector2.zero;
                            Vector2 cuv = (uv0 + uv1 + uv2) / 3f;
                            sample = Sample(px, tex, cuv);
                        }
                        if (!IsRoadColor(sample)) continue;
                    }

                    Vector3 w0 = r.transform.TransformPoint(verts[i0]);
                    Vector3 w1 = r.transform.TransformPoint(verts[i1]);
                    Vector3 w2 = r.transform.TransformPoint(verts[i2]);
                    RasteriseTriangle(grid, w0, w1, w2, ref marked);
                }
            }
        }
        sb.AppendLine("  road triangles considered=" + considered + " cells marked=" + marked);

        // Keep the large components only -------------------------------------
        int kept = KeepComponents(grid, spec.keepFraction);
        sb.AppendLine("  cells after component filter=" + kept);

        // Fill small gaps -----------------------------------------------------
        for (int i = 0; i < spec.dilate; i++) Dilate(grid);
        int afterDilate = CountRoad(grid);
        sb.AppendLine("  cells after dilation=" + afterDilate);

        // Distance transform --------------------------------------------------
        EDT(grid);

        // Seed / end: two BFS passes approximate the longest corridor ---------
        int seed = ArgMaxDist(grid);
        int a = Farthest(grid, seed);
        int end = Farthest(grid, a);
        sb.AppendLine("  ends " + CellOf(grid, a) + " .. " + CellOf(grid, end));

        // Path with width preference -----------------------------------------
        var prevMap = new Dictionary<int, int>();
        var costMap = new Dictionary<int, float>();
        var open = new SortedSet<(float c, int i)>();
        int startIdx = a;
        costMap[startIdx] = 0f;
        open.Add((0f, startIdx));
        while (open.Count > 0)
        {
            var cur = open.Min;
            open.Remove(cur);
            if (cur.i == end) break;
            float baseC = costMap[cur.i];
            foreach (int nb in Neighbours8(grid, cur.i))
            {
                if (!grid.road[nb]) continue;
                float e = grid.dist[nb];
                float penalty = 0.35f * Mathf.Abs(Mathf.Min(e, 8f) - PreferredHalfWidth);
                float step = 1f + penalty;
                float nc = baseC + step;
                float old;
                if (costMap.TryGetValue(nb, out old) && old <= nc) continue;
                if (costMap.ContainsKey(nb)) open.Remove((old, nb));
                costMap[nb] = nc;
                prevMap[nb] = cur.i;
                open.Add((nc, nb));
            }
        }
        if (!prevMap.ContainsKey(end) && end != startIdx)
        {
            Debug.LogError("[TrackPath] " + spec.name + ": no path found");
            Object.DestroyImmediate(inst);
            return;
        }

        var raw = new List<int> { end };
        while (raw[raw.Count - 1] != startIdx)
        {
            int p;
            if (!prevMap.TryGetValue(raw[raw.Count - 1], out p)) break;
            raw.Add(p);
        }
        raw.Reverse();
        sb.AppendLine("  path cells=" + raw.Count + " raw length=" + (raw.Count * Cell).ToString("F1") + "m");

        // Resample + smooth ---------------------------------------------------
        var pts = Resample(grid, raw, SampleStep);
        SmoothY(pts, 9);
        var headings = Headings(pts);
        float halfWidth = MedianWidth(grid, raw);
        PrintPathAscii(grid, raw, sb, spec.name);
        sb.AppendLine("  points=" + pts.Count + " length=" + PathLength(pts).ToString("F1") +
                      "m halfWidth=" + halfWidth.ToString("F2") + "m");

        // Elevation profile ---------------------------------------------------
        float ymin = float.MaxValue, ymax = float.MinValue;
        foreach (var p in pts) { ymin = Mathf.Min(ymin, p.y); ymax = Mathf.Max(ymax, p.y); }
        sb.AppendLine("  elevation " + ymin.ToString("F1") + " .. " + ymax.ToString("F1") +
                      " (rise " + (ymax - ymin).ToString("F1") + "m)");

        // Save ------------------------------------------------------------------
        string dir = "Assets/Resources/TrackPaths";
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(dir))
            AssetDatabase.CreateFolder("Assets/Resources", "TrackPaths");

        var json = new StringBuilder();
        json.Append("{\"name\":\"" + spec.displayName + "\",\"halfWidth\":" +
                    halfWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"points\":[");
        for (int i = 0; i < pts.Count; i++)
        {
            if (i > 0) json.Append(',');
            json.Append('[')
                .Append(pts[i].x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                .Append(pts[i].y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                .Append(pts[i].z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append(']');
        }
        json.Append("]}");
        File.WriteAllText(Path.Combine(dir, spec.name + ".json"), json.ToString());
        sb.AppendLine("  wrote " + dir + "/" + spec.name + ".json");

        Object.DestroyImmediate(inst);
        Debug.Log(sb.ToString());
    }

    // ---------------------------------------------------------------- helpers

    static Color32[] ReadPixels(Texture2D tex, Dictionary<Texture2D, Color32[]> cache)
    {
        Color32[] px;
        if (cache.TryGetValue(tex, out px)) return px;
        var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
        var prev = RenderTexture.active;
        Graphics.Blit(tex, rt);
        RenderTexture.active = rt;
        var tmp = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
        tmp.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tmp.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        px = tmp.GetPixels32();
        Object.DestroyImmediate(tmp);
        cache[tex] = px;
        return px;
    }

    static Color32 Sample(Color32[] px, Texture2D tex, Vector2 uv)
    {
        if (px == null || tex == null) return new Color32(0, 0, 0, 255);
        int x = Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * tex.width) % tex.width;
        int y = Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * tex.height) % tex.height;
        return px[y * tex.width + x];
    }

    /// <summary>Dirt/asphalt road: brown/tan/warm grey and dark asphalt grey. Grass/water excluded.</summary>
    static bool IsRoadColor(Color32 c)
    {
        float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
        float mx = Mathf.Max(r, Mathf.Max(g, b));
        float mn = Mathf.Min(r, Mathf.Min(g, b));
        if (mx < 0.06f) return false;                       // too dark
        float sat = mx <= 0.0001f ? 0f : (mx - mn) / mx;
        float h = 0f;
        if (mx > mn)
        {
            if (mx == r) h = 60f * (Mathf.Repeat((g - b) / (mx - mn), 6f));
            else if (mx == g) h = 60f * (((b - r) / (mx - mn)) + 2f);
            else h = 60f * (((r - g) / (mx - mn)) + 4f);
        }
        if (h < 0f) h += 360f;

        // brown / tan: warm hue, medium saturation
        if (h < 55f && sat >= 0.10f && sat <= 0.75f && mx > 0.22f && mx < 0.92f) return true;
        // warm light grey (compacted dirt)
        if (h >= 20f && h < 70f && sat < 0.10f && mx > 0.30f && mx < 0.85f) return true;
        // asphalt/grey road (including dark night roads)
        if (sat < 0.18f && mx > 0.08f && mx < 0.75f) return true;
        return false;
    }

    static void RasteriseTriangle(Grid g, Vector3 a, Vector3 b, Vector3 c, ref long marked)
    {
        float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
        float maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
        float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
        float maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));

        int x0 = Mathf.Max(0, Mathf.FloorToInt((minX - g.ox) / Cell));
        int x1 = Mathf.Min(g.w - 1, Mathf.FloorToInt((maxX - g.ox) / Cell));
        int y0 = Mathf.Max(0, Mathf.FloorToInt((minZ - g.oz) / Cell));
        int y1 = Mathf.Min(g.h - 1, Mathf.FloorToInt((maxZ - g.oz) / Cell));
        if (x1 < x0 || y1 < y0) return;

        // 2D edge functions (XZ plane)
        float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
        if (Mathf.Abs(d) < 1e-9f) return;

        for (int gy = y0; gy <= y1; gy++)
        {
            float pz = g.oz + (gy + 0.5f) * Cell;
            for (int gx = x0; gx <= x1; gx++)
            {
                float px = g.ox + (gx + 0.5f) * Cell;
                float l1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / d;
                float l2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / d;
                float l3 = 1f - l1 - l2;
                if (l1 < -0.001f || l2 < -0.001f || l3 < -0.001f) continue;
                int i = g.IX(gx, gy);
                if (!g.road[i]) { g.road[i] = true; marked++; }
                float hy = l1 * a.y + l2 * b.y + l3 * c.y;
                g.hsum[i] += hy;
                g.hcnt[i]++;
            }
        }
    }

    static int CountRoad(Grid g)
    {
        int n = 0;
        for (int i = 0; i < g.road.Length; i++) if (g.road[i]) n++;
        return n;
    }

    /// <summary>Keeps components whose size is at least keepFraction of the largest.</summary>
    static int KeepComponents(Grid g, float keepFraction)
    {
        var comp = new int[g.road.Length];
        var sizes = new List<int>();
        int label = 0;
        var queue = new Queue<int>();
        for (int i = 0; i < g.road.Length; i++)
        {
            if (!g.road[i] || comp[i] != 0) continue;
            label++;
            int size = 0;
            queue.Enqueue(i);
            comp[i] = label;
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                size++;
                foreach (int nb in Neighbours8(g, cur))
                    if (g.road[nb] && comp[nb] == 0) { comp[nb] = label; queue.Enqueue(nb); }
            }
            sizes.Add(size);
        }
        int maxSize = 0;
        foreach (int s in sizes) maxSize = Mathf.Max(maxSize, s);
        int threshold = Mathf.CeilToInt(maxSize * keepFraction);
        var keep = new HashSet<int>();
        for (int i = 0; i < sizes.Count; i++) if (sizes[i] >= threshold) keep.Add(i + 1);
        int kept = 0;
        for (int i = 0; i < g.road.Length; i++)
        {
            if (!g.road[i]) continue;
            if (keep.Contains(comp[i])) kept++;
            else g.road[i] = false;
        }
        return kept;
    }

    static void Dilate(Grid g)
    {
        var add = new List<int>();
        for (int y = 0; y < g.h; y++)
            for (int x = 0; x < g.w; x++)
            {
                int i = g.IX(x, y);
                if (g.road[i]) continue;
                bool near = false;
                for (int dy = -1; dy <= 1 && !near; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= g.w || ny >= g.h) continue;
                        if (g.road[g.IX(nx, ny)]) { near = true; break; }
                    }
                if (near) add.Add(i);
            }
        foreach (int i in add) g.road[i] = true;
    }

    /// <summary>Chamfer two-pass distance transform to the nearest non-road cell.</summary>
    static void EDT(Grid g)
    {
        int n = g.road.Length;
        g.dist = new float[n];
        const float BIG = 1e9f;
        for (int i = 0; i < n; i++) g.dist[i] = g.road[i] ? BIG : 0f;
        float diag = Mathf.Sqrt(2f);
        for (int y = 0; y < g.h; y++)
            for (int x = 0; x < g.w; x++)
            {
                int i = g.IX(x, y);
                float d = g.dist[i];
                if (d == 0f) continue;
                if (x > 0) d = Mathf.Min(d, g.dist[i - 1] + 1f);
                if (y > 0) d = Mathf.Min(d, g.dist[i - g.w] + 1f);
                if (x > 0 && y > 0) d = Mathf.Min(d, g.dist[i - g.w - 1] + diag);
                if (x < g.w - 1 && y > 0) d = Mathf.Min(d, g.dist[i - g.w + 1] + diag);
                g.dist[i] = d;
            }
        for (int y = g.h - 1; y >= 0; y--)
            for (int x = g.w - 1; x >= 0; x--)
            {
                int i = g.IX(x, y);
                float d = g.dist[i];
                if (d == 0f) continue;
                if (x < g.w - 1) d = Mathf.Min(d, g.dist[i + 1] + 1f);
                if (y < g.h - 1) d = Mathf.Min(d, g.dist[i + g.w] + 1f);
                if (x < g.w - 1 && y < g.h - 1) d = Mathf.Min(d, g.dist[i + g.w + 1] + diag);
                if (x > 0 && y < g.h - 1) d = Mathf.Min(d, g.dist[i + g.w - 1] + diag);
                g.dist[i] = d;
            }
        for (int i = 0; i < n; i++) g.dist[i] *= Cell;
    }

    static IEnumerable<int> Neighbours8(Grid g, int i)
    {
        int x = i % g.w, y = i / g.w;
        if (x > 0) yield return i - 1;
        if (x < g.w - 1) yield return i + 1;
        if (y > 0) yield return i - g.w;
        if (y < g.h - 1) yield return i + g.w;
        if (x > 0 && y > 0) yield return i - g.w - 1;
        if (x < g.w - 1 && y > 0) yield return i - g.w + 1;
        if (x > 0 && y < g.h - 1) yield return i + g.w - 1;
        if (x < g.w - 1 && y < g.h - 1) yield return i + g.w + 1;
    }

    static int ArgMaxDist(Grid g)
    {
        int best = -1;
        float bd = -1f;
        for (int i = 0; i < g.road.Length; i++)
            if (g.road[i] && g.dist[i] > bd) { bd = g.dist[i]; best = i; }
        return best;
    }

    static int Farthest(Grid g, int from)
    {
        var d = new Dictionary<int, float>();
        var q = new Queue<int>();
        d[from] = 0f;
        q.Enqueue(from);
        int far = from;
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (d[cur] > d[far]) far = cur;
            foreach (int nb in Neighbours8(g, cur))
            {
                if (!g.road[nb]) continue;
                float step = Mathf.Abs(nb % g.w - cur % g.w) == 1 && Mathf.Abs(nb / g.w - cur / g.w) == 1 ? 1.4142f : 1f;
                float nd = d[cur] + step;
                float old;
                if (d.TryGetValue(nb, out old) && old <= nd) continue;
                d[nb] = nd;
                q.Enqueue(nb);
            }
        }
        return far;
    }

    /// <summary>ASCII map of road mask (#) with extracted path overlaid (o = centre-line).</summary>
    static void PrintPathAscii(Grid g, List<int> cells, StringBuilder sb, string tag)
    {
        const int cols = 110, rows = 46;
        var map = new char[rows, cols];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                int gx = Mathf.Clamp(Mathf.FloorToInt((x + 0.5f) / cols * g.w), 0, g.w - 1);
                int gy = Mathf.Clamp(Mathf.FloorToInt((y + 0.5f) / rows * g.h), 0, g.h - 1);
                map[y, x] = g.road[g.IX(gx, gy)] ? '#' : ' ';
            }
        foreach (int i in cells)
        {
            int gx = i % g.w, gy = i / g.w;
            int x = Mathf.Clamp(Mathf.FloorToInt((gx + 0.5f) / g.w * cols), 0, cols - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt((gy + 0.5f) / g.h * rows), 0, rows - 1);
            map[y, x] = 'o';
        }
        sb.AppendLine("ASCII " + tag + " (# road, o path, top = north):");
        for (int y = rows - 1; y >= 0; y--)
        {
            var line = new StringBuilder();
            for (int x = 0; x < cols; x++) line.Append(map[y, x]);
            sb.AppendLine("|" + line + "|");
        }
    }

    static string CellOf(Grid g, int i)
    {
        int x = i % g.w, y = i / g.w;
        var c = g.Center(x, y);
        return "(" + c.x.ToString("F1") + "," + c.z.ToString("F1") + ")";
    }

    static List<Vector3> Resample(Grid g, List<int> cells, float step)
    {
        var pts = new List<Vector3>();
        float carry = 0f;
        Vector3 prev = g.Center(cells[0] % g.w, cells[0] / g.w);
        pts.Add(prev);
        for (int k = 1; k < cells.Count; k++)
        {
            var cur = g.Center(cells[k] % g.w, cells[k] / g.w);
            float d = Vector2.Distance(new Vector2(prev.x, prev.z), new Vector2(cur.x, cur.z));
            if (d < 1e-5f) { prev = cur; continue; }
            carry += d;
            while (carry >= step)
            {
                float t = (carry - step) / d;   // position between prev and cur
                var p = Vector3.Lerp(prev, cur, Mathf.Clamp01(1f - (carry - step) / d));
                p.y = Mathf.Lerp(prev.y, cur.y, Mathf.Clamp01((carry - (carry - step)) / d));
                pts.Add(p);
                carry -= step;
            }
            prev = cur;
        }
        // make sure the last cell is represented
        if (pts.Count == 0) pts.Add(prev);
        else
        {
            var last = g.Center(cells[cells.Count - 1] % g.w, cells[cells.Count - 1] / g.w);
            if (Vector2.Distance(new Vector2(last.x, last.z), new Vector2(pts[pts.Count - 1].x, pts[pts.Count - 1].z)) > step * 0.5f)
                pts.Add(last);
        }
        return pts;
    }

    static void SmoothY(List<Vector3> pts, int window)
    {
        if (pts.Count < window) return;
        var src = pts.ToArray();
        int half = window / 2;
        for (int i = 0; i < src.Length; i++)
        {
            float sum = 0;
            int cnt = 0;
            for (int k = -half; k <= half; k++)
            {
                int j = i + k;
                if (j < 0 || j >= src.Length) continue;
                sum += src[j].y;
                cnt++;
            }
            var p = pts[i];
            p.y = sum / cnt;
            pts[i] = p;
        }
    }

    static List<float> Headings(List<Vector3> pts)
    {
        var hs = new List<float>();
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[Mathf.Max(0, i - 1)];
            var b = pts[Mathf.Min(pts.Count - 1, i + 1)];
            hs.Add(Mathf.Atan2(b.x - a.x, b.z - a.z) * Mathf.Rad2Deg);
        }
        return hs;
    }

    static float PathLength(List<Vector3> pts)
    {
        float s = 0;
        for (int i = 1; i < pts.Count; i++) s += Vector3.Distance(pts[i - 1], pts[i]);
        return s;
    }

    static float MedianWidth(Grid g, List<int> cells)
    {
        var vals = new List<float>();
        for (int i = 0; i < cells.Count; i += Mathf.Max(1, cells.Count / 200)) vals.Add(g.dist[cells[i]]);
        vals.Sort();
        return vals.Count > 0 ? vals[vals.Count / 2] : 3f;
    }

    /// <summary>ASCII map of the road mask + extracted path, for a quick visual check.</summary>
    static void PrintAscii(Grid g, StringBuilder sb, string tag)
    {
        const int cols = 110, rows = 46;
        var map = new char[rows, cols];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                int gx = Mathf.Clamp(Mathf.FloorToInt((x + 0.5f) / cols * g.w), 0, g.w - 1);
                int gy = Mathf.Clamp(Mathf.FloorToInt((y + 0.5f) / rows * g.h), 0, g.h - 1);
                map[y, x] = g.road[g.IX(gx, gy)] ? '#' : ' ';
            }
        sb.AppendLine("ASCII " + tag + " (# = detected road, top = north):");
        for (int y = rows - 1; y >= 0; y--)
        {
            var line = new StringBuilder();
            for (int x = 0; x < cols; x++) line.Append(map[y, x]);
            sb.AppendLine("|" + line + "|");
        }
    }
}
