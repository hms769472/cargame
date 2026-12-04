using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the endless road out of the Kajaman's Roads slices.
///
/// The road is a <see cref="RoadPath"/>: a chain of 120 m pieces that can curve
/// and rise. Every piece is a bent copy of a theme prefab (six lane highway,
/// country road, rural road), so the drivable geometry, the visible asphalt and
/// all the gameplay systems share the exact same path.
///
/// The chain grows at whichever end the player drives towards, so reversing is
/// never blocked.
/// </summary>
[DisallowMultipleComponent]
public class RoadSpawner : MonoBehaviour
{
    public static RoadSpawner Instance { get; private set; }

    [Header("References")]
    public Transform car;
    public Transform ground;

    [Header("Road themes (auto-filled in the Editor if empty)")]
    public RoadTheme[] themes;

    [Header("Streaming")]
    [Tooltip("Pieces kept in front of the player.")]
    public int aheadCount = 7;
    [Tooltip("Pieces generated behind the player so they can reverse.")]
    public int behindCount = 4;
    [Tooltip("Extra pieces kept behind before they are recycled.")]
    public int retainBehind = 6;
    [Tooltip("Extra pieces kept ahead before they are recycled.")]
    public int retainAhead = 9;

    [Header("Shape")]
    [Tooltip("Signed curvatures (1 / radius). Positive turns right.")]
    public float[] curveValues = { 0f, 1f / 420f, -1f / 420f, 1f / 260f, -1f / 260f, 1f / 170f, -1f / 170f };
    public float[] hillValues = { 0f, 4f, -4f, 8f, -8f };

    [Header("Zones")]
    public int minZonePieces = 4;
    public int maxZonePieces = 7;

    [Header("Off-road grass")]
    [Tooltip("Width of the grass surface on each side of the road. Must cover maxLateral.")]
    public float grassHalfWidth = 60f;
    [Tooltip("Height of the grass surface, just below the asphalt so it never draws on top of the road.")]
    public float grassSurfaceY = -0.05f;

    [Header("Night roadside lights")]
    [Tooltip("How far apart lamp posts are placed along each side of a road piece.")]
    public float lampSpacing = 30f;
    [Tooltip("Small pool of real lights moved to the nearest lamp posts; keeps URP light counts low.")]
    public int lampLightPool = 8;

    public RoadPath Path { get; } = new RoadPath();
    public float PlayerStartS => 3f;

    /// <summary>True when a static imported track (Forest / Tahiti) is the world.</summary>
    public bool StaticTrack { get; private set; }
    /// <summary>Extracted centre-line of the static track (null for endless road).</summary>
    public TrackSelect.Data TrackData { get; private set; }
    GameObject trackWorld;

    const float NominalSegmentLength = 120f;
    const float TransitionLength = 60f;

    readonly Dictionary<int, Mesh> meshCache = new Dictionary<int, Mesh>();
    readonly Dictionary<long, Mesh> grassMeshCache = new Dictionary<long, Mesh>();
    readonly Dictionary<int, Mesh> baseMeshes = new Dictionary<int, Mesh>();
    readonly Dictionary<long, int> transitionThemeIndices = new Dictionary<long, int>();
    readonly List<GameObject> runtimePrefabs = new List<GameObject>();
    readonly List<Transform> lampBulbs = new List<Transform>();
    Light[] lampLights;
    Material lampPostMaterial;
    Material lampBulbMaterial;
    float nightFactor;
    float lampRefreshTimer;

    int baseThemeCount;
    int pendingTransitionTheme = -1;
    int forcedCurveIndex = -1;
    float pendingTransitionCurve;

    CarController carController;
    int zoneTheme;
    int zoneLeft;
    float recentTurn;
    float lastHill;
    bool ready;

    public bool Ready => ready;
    public RoadTheme ThemeAt(int index)
    {
        if (themes == null || themes.Length == 0) return null;
        return themes[Mathf.Clamp(index, 0, themes.Length - 1)];
    }
    public RoadTheme ThemeForS(float s) => ThemeAt(Path.ThemeAt(s));

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        if (car == null)
        {
            carController = FindAnyObjectByType<CarController>();
            if (carController != null) car = carController.transform;
        }
        if (carController == null && car != null) carController = car.GetComponent<CarController>();

#if UNITY_EDITOR
        if (themes == null || themes.Length == 0) LoadThemesInEditor();
#endif

        if (themes == null || themes.Length == 0)
        {
            Debug.LogError("[RoadSpawner] No road themes assigned.");
            return;
        }

        // Static track mode: the imported scene IS the world and the road
        // centre-line comes from the extracted JSON (Tools > Extract Track Paths).
        int trackIndex = TrackSelect.Index;
        if (TrackSelect.IsStatic(trackIndex))
        {
            var data = TrackSelect.Load(trackIndex);
            if (data != null && data.points.Count >= 2)
            {
                StaticTrack = true;
                TrackData = data;
            }
            else
            {
                Debug.LogError("[RoadSpawner] Track data missing - falling back to the endless road.");
            }
        }

        baseThemeCount = themes.Length;
        foreach (var t in themes)
        {
            if (t == null || t.prefab == null)
            {
                Debug.LogError("[RoadSpawner] A road theme has no prefab.");
                return;
            }
            t.length = NominalSegmentLength;
        }

        if (StaticTrack)
        {
            BuildStaticTrack();
            ready = true;
            return;
        }

        BuildTransitionThemes();
        BuildLampLightPool();
        SetNightFactor(DayNightController.Instance != null ? DayNightController.Instance.NightFactor : 0f);
        BuildInitialPath();
        ready = true;
    }

    /// <summary>
    /// Static track: clone the imported scene at the origin and turn the
    /// extracted centre-line into RoadPath segments (no procedural visuals,
    /// shoulders, lamps, streaming or ground plane).
    /// </summary>
    void BuildStaticTrack()
    {
        var data = TrackData;

        // The scene prefab.
        var prefab = Resources.Load<GameObject>(TrackSelect.PrefabPath(TrackSelect.Index));
        if (prefab != null)
        {
            var world = Instantiate(prefab, transform);
            world.name = "TrackWorld";
            world.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            trackWorld = world;

            // Fix only truly broken imported materials (no usable texture/color props).
            var worldRends = world.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < worldRends.Length; i++)
            {
                var r = worldRends[i];
                var ms = r.sharedMaterials;
                if (ms == null) continue;
                var newMats = new Material[ms.Length];
                bool changed = false;
                for (int k = 0; k < ms.Length; k++)
                {
                    var m = ms[k];
                    if (m == null) { newMats[k] = null; continue; }

                    Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                    if (tex == null && m.HasProperty("_BaseColorTexture")) tex = m.GetTexture("_BaseColorTexture");
                    if (tex == null) tex = m.mainTexture;
                    Color col = Color.white;
                    if (m.HasProperty("_BaseColor")) col = m.GetColor("_BaseColor");
                    else if (m.HasProperty("_Color")) col = m.color;

                    bool hasTex = tex != null;
                    bool hasColor = col.a > 0.01f;
                    // If material already renders with a texture, keep it.
                    if (hasTex)
                    {
                        newMats[k] = m;
                        continue;
                    }

                    // Broken/pink material: rebind onto a simple unlit shader, preserving any color.
                    var shader = Shader.Find("Universal Render Pipeline/Unlit");
                    if (shader == null) shader = Shader.Find("Unlit/Color");
                    if (shader == null) { newMats[k] = m; continue; }
                    var mat2 = new Material(shader);
                    mat2.name = m.name + "_Fixed";
                    if (mat2.HasProperty("_BaseColor")) mat2.SetColor("_BaseColor", hasColor ? col : new Color(0.45f, 0.45f, 0.45f, 1f));
                    if (mat2.HasProperty("_Color")) mat2.SetColor("_Color", hasColor ? col : new Color(0.45f, 0.45f, 0.45f, 1f));
                    newMats[k] = mat2;
                    changed = true;
                }
                if (changed) r.sharedMaterials = newMats;
            }
        }
        else
        {
            Debug.LogError("[RoadSpawner] Track prefab missing from Resources/TrackPrefabs.");
        }

        // The endless road's grass plane would poke through the baked terrain.
        if (ground != null) ground.gameObject.SetActive(false);

        // Theme 0 is the only theme used here: width/lanes come from the extraction.
        var theme = ThemeAt(0);
        theme.name = TrackSelect.Names[TrackSelect.Index];
        theme.halfWidth = Mathf.Max(2.5f, data.halfWidth);
        theme.laneWidth = 3.2f;
        theme.laneCount = 2;
        theme.oncomingLanes = 1;
        theme.maxCurveIndex = 0;

        // Centre-line -> segments (10 m pieces, curvature from heading change,
        // ramp = elevation change so the car climbs with the baked road).
        var pts = data.points;
        float lift = 0.08f; // keep car/road slightly above baked terrain mesh
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Vector3 a = pts[i] + Vector3.up * lift;
            Vector3 b = pts[i + 1] + Vector3.up * lift;
            float dx = b.x - a.x, dz = b.z - a.z;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 0.01f) continue;

            float yaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            float nextYaw = yaw;
            if (i + 2 < pts.Count)
            {
                Vector3 c = pts[i + 2] + Vector3.up * lift;
                float ex = c.x - b.x, ez = c.z - b.z;
                if (ex * ex + ez * ez > 0.0001f)
                    nextYaw = Mathf.Atan2(ex, ez) * Mathf.Rad2Deg;
            }

            float k = Mathf.DeltaAngle(yaw, nextYaw) * Mathf.Deg2Rad / len;
            Path.AppendAt(a, yaw, len, k, 0f, 0, b.y - a.y);
        }

        BuildTrackRoad(trackWorld);

        Debug.Log("[RoadSpawner] static track '" + theme.name + "': " + Path.Count +
                  " pieces, " + Path.EndS.ToString("F0") + " m, halfWidth " +
                  theme.halfWidth.ToString("F1") + " m");
    }

    /// <summary>
    /// Some baked scenes (Tahiti) ship without a drivable road surface, so a dirt
    /// ribbon is generated from the extracted centre-line to guarantee the road.
    /// Scenes that already contain a big road/terrain mesh keep using it.
    /// </summary>
    void BuildTrackRoad(GameObject world)
    {
        if (world == null) return;

        bool hasRoad = false;
        var rends0 = world.GetComponentsInChildren<Renderer>();
        for (int i = 0; i < rends0.Length; i++)
        {
            var r = rends0[i];
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            if (r.bounds.size.x > 500f || r.bounds.size.z > 500f) { hasRoad = true; break; }
            var ms = r.sharedMaterials;
            if (ms != null)
            {
                for (int k = 0; k < ms.Length; k++)
                {
                    if (ms[k] != null && ms[k].name.ToLowerInvariant().Contains("road")) { hasRoad = true; break; }
                }
            }
            if (hasRoad) break;
        }
        if (hasRoad) { Debug.Log("[RoadSpawner] baked road surface present - using it."); return; }

        float hw = Mathf.Max(ThemeAt(0).halfWidth, 3.2f);

        var mesh = new Mesh { name = "TrackRoad_" + TrackSelect.Names[TrackSelect.Index] };
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();
        for (int i = 0; i < Path.Count; i++)
        {
            var seg = Path[i];
            Vector3 l0 = seg.startPos + Quaternion.Euler(0f, seg.startYaw, 0f) * seg.LocalPoint(0f, -hw);
            Vector3 l1 = seg.startPos + Quaternion.Euler(0f, seg.startYaw, 0f) * seg.LocalPoint(seg.length, -hw);
            Vector3 r0 = seg.startPos + Quaternion.Euler(0f, seg.startYaw, 0f) * seg.LocalPoint(0f, hw);
            Vector3 r1 = seg.startPos + Quaternion.Euler(0f, seg.startYaw, 0f) * seg.LocalPoint(seg.length, hw);
            // Small extra lift above terrain to avoid z-fighting.
            const float lift = 0.02f;
            l0.y += lift; l1.y += lift; r0.y += lift; r1.y += lift;

            int baseIdx = verts.Count;
            verts.Add(l0); verts.Add(l1); verts.Add(r1); verts.Add(r0);
            uvs.Add(new Vector2(0f, 1f)); uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0f, 0f));
            tris.Add(baseIdx); tris.Add(baseIdx + 2); tris.Add(baseIdx + 1);
            tris.Add(baseIdx); tris.Add(baseIdx + 3); tris.Add(baseIdx + 2);
        }

        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0, false);
        mesh.SetUVs(0, uvs);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.UploadMeshData(false);

        var go = new GameObject("TrackRoad", typeof(MeshFilter), typeof(MeshRenderer));
        var mfr = go.GetComponent<MeshFilter>();
        mfr.sharedMesh = mesh;
        var mrr = go.GetComponent<MeshRenderer>();
        Material dirtMat = null;
        var r2 = world.GetComponentsInChildren<Renderer>();
        for (int i = 0; i < r2.Length; i++)
        {
            var m = r2[i].sharedMaterials;
            if (m == null || m.Length == 0) continue;
            for (int k = 0; k < m.Length; k++) { dirtMat = m[k]; break; }
            break;
        }
        if (dirtMat == null)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            dirtMat = new Material(sh);
            if (dirtMat.HasProperty("_BaseColor")) dirtMat.SetColor("_BaseColor", new Color(0.38f, 0.28f, 0.18f, 1f));
            if (dirtMat.HasProperty("_Color")) dirtMat.SetColor("_Color", new Color(0.38f, 0.28f, 0.18f, 1f));
        }
        mrr.sharedMaterial = dirtMat;
        mrr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.transform.SetParent(world.transform, false);
        runtimePrefabs.Add(go);
    }

    void BuildInitialPath()
    {
        float len = ThemeAt(0).length;

        // The first piece starts at the origin, heading +Z, so the world is
        // aligned with the scene.
        Path.AddFirst(new Vector3(0f, 0f, 0f), 0f, len, 0f, 0f, 0);

        // Straight runway behind the start so the player can reverse right away.
        for (int i = 0; i < behindCount; i++)
        {
            var seg = Path.Prepend(len, 0f, 0f, 0);
            CreateVisual(0, seg, 0);
        }

        // A calm opening: two straight, flat highway pieces.
        zoneTheme = 0;
        zoneLeft = 2;
        for (int i = 0; i < aheadCount; i++) AddForward(true);

        CreateVisual(Path.IndexAt(0f), Path[Path.IndexAt(0f)], 0);
    }

    void AddForward(bool calm = false)
    {
        if (zoneLeft <= 0) PickZone();

        // A neutral 60 m connector eases the jump between two road styles:
        // width interpolate, side props stop/start in an open area, no hard cut.
        if (pendingTransitionTheme >= 0)
        {
            int transitionIndex = pendingTransitionTheme;
            pendingTransitionTheme = -1;

            var connector = ThemeAt(transitionIndex);
            var transitionSeg = Path.Append(connector.length, pendingTransitionCurve, 0f, transitionIndex);
            CreateVisual(Path.Count - 1, transitionSeg, transitionIndex);

            // Keep the first real piece of the new zone tangent-continuous.
            forcedCurveIndex = CurveIndexOf(pendingTransitionCurve);
            return;
        }

        var theme = ThemeAt(zoneTheme);
        int curveIndex;
        if (calm) curveIndex = 0;
        else if (forcedCurveIndex >= 0)
        {
            curveIndex = forcedCurveIndex;
            forcedCurveIndex = -1;
        }
        else curveIndex = PickCurve(theme.maxCurveIndex);

        int hillIndex = calm ? 0 : PickHill();

        var seg = Path.Append(theme.length, curveValues[curveIndex], hillValues[hillIndex], zoneTheme);
        CreateVisual(Path.Count - 1, seg, zoneTheme);
        zoneLeft--;

        if (!calm)
        {
            recentTurn += curveValues[curveIndex] * theme.length * Mathf.Rad2Deg;
            lastHill = hillValues[hillIndex];
        }
    }

    void AddBackward()
    {
        var theme = ThemeAt(0);
        var seg = Path.Prepend(theme.length, 0f, 0f, 0);
        CreateVisual(0, seg, 0);
    }

    void PickZone()
    {
        if (baseThemeCount <= 1) { zoneLeft = maxZonePieces; return; }

        // Never repeat the same style twice in a row.
        int previous = zoneTheme;
        int next = zoneTheme;
        for (int i = 0; i < 8 && next == zoneTheme; i++)
            next = Random.Range(0, baseThemeCount);

        zoneTheme = next;
        zoneLeft = Random.Range(minZonePieces, maxZonePieces + 1);
        recentTurn = 0f;

        // Leave the curve of the outgoing zone into the connector so the road
        // does not kink at the style change.
        pendingTransitionCurve = Path.Count > 0 ? Path[Path.Count - 1].curvature : 0f;
        long key = Key(previous, next);
        pendingTransitionTheme = transitionThemeIndices.TryGetValue(key, out int idx) ? idx : -1;
    }

    static long Key(int from, int to) => (long)from * 64 + to;

    int PickCurve(int maxIndex)
    {
        maxIndex = Mathf.Clamp(maxIndex, 0, curveValues.Length - 1);

        // Mostly straight, otherwise a curve. Prefer the direction that unwinds
        // the road so the world does not spiral into a loop.
        if (Random.value < 0.34f) return 0;

        int magnitude = Random.Range(1, (maxIndex / 2) + 1) * 2; // 2, 4, 6...
        bool positive = Random.value < 0.5f;
        if (Mathf.Abs(recentTurn) > 26f)
            positive = recentTurn < 0f;
        else if (Mathf.Abs(recentTurn) > 10f && Random.value < 0.35f)
            positive = recentTurn < 0f;

        int index = positive ? magnitude - 1 : magnitude;
        return Mathf.Clamp(index, 1, maxIndex);
    }

    int PickHill()
    {
        if (Random.value < 0.5f) return 0;

        // Avoid stacking two big bumps of the same sign.
        int i = Random.Range(1, hillValues.Length);
        float h = hillValues[i];
        if (Mathf.Abs(lastHill) > 4f && Mathf.Sign(h) == Mathf.Sign(lastHill) && Random.value < 0.7f)
            return 0;
        return i;
    }

    void CreateVisual(int index, RoadSegment seg, int themeIndex)
    {
        var theme = ThemeAt(themeIndex);
        if (theme == null || theme.prefab == null) return;

        var go = Instantiate(theme.prefab, transform);
        go.name = "Road_" + theme.name;
        go.SetActive(true); // connector templates are stored inactive
        go.transform.position = seg.startPos;
        go.transform.rotation = Quaternion.Euler(0f, seg.startYaw, 0f);

        var mf = go.GetComponentInChildren<MeshFilter>(true);
        int curveIndex = CurveIndexOf(seg.curvature);
        int hillIndex = HillIndexOf(seg.hill);
        if (mf != null)
            mf.sharedMesh = GetBentMesh(themeIndex, curveIndex, hillIndex);

        // Bent roads (especially transitions and rural pieces) end up with a
        // near-zero Y extent in their bounds, which makes Unity's frustum
        // culler drop them at grazing camera angles. Give every road a sane
        // minimum vertical thickness so they stay visible.
        var mr = go.GetComponentInChildren<MeshRenderer>(true);
        if (mr != null)
        {
            var b = mr.localBounds;
            if (b.size.y < 8f)
            {
                b.min = new Vector3(b.min.x, Mathf.Min(b.min.y, -4f), b.min.z);
                b.max = new Vector3(b.max.x, Mathf.Max(b.max.y, 12f), b.max.z);
                mr.localBounds = b;
            }
        }

        AddGrassShoulders(go, theme, theme.length, curveIndex, hillIndex);
        AddRoadsideLamps(go, theme, theme.length, curveIndex, hillIndex);

        Path.SetVisual(index, go);
    }

    int CurveIndexOf(float k)
    {
        int best = 0;
        for (int i = 0; i < curveValues.Length; i++)
            if (Mathf.Abs(curveValues[i] - k) < Mathf.Abs(curveValues[best] - k)) best = i;
        return best;
    }

    int HillIndexOf(float h)
    {
        int best = 0;
        for (int i = 0; i < hillValues.Length; i++)
            if (Mathf.Abs(hillValues[i] - h) < Mathf.Abs(hillValues[best] - h)) best = i;
        return best;
    }

    Mesh GetBentMesh(int themeIndex, int curveIndex, int hillIndex)
    {
        int key = (themeIndex * 64 + curveIndex) * 16 + hillIndex;
        if (meshCache.TryGetValue(key, out var cached) && cached != null) return cached;

        if (!baseMeshes.TryGetValue(themeIndex, out var baseMesh) || baseMesh == null)
        {
            var theme = ThemeAt(themeIndex);
            var mf = theme != null && theme.prefab != null
                ? theme.prefab.GetComponentInChildren<MeshFilter>(true)
                : null;
            baseMesh = FlattenGroundLayers(mf != null ? mf.sharedMesh : null, theme);
            baseMeshes[themeIndex] = baseMesh;
        }
        if (baseMesh == null) return null;

        var bent = Bend(baseMesh, ThemeAt(themeIndex).length, curveValues[curveIndex], hillValues[hillIndex]);
        meshCache[key] = bent;
        return bent;
    }

    /// <summary>
    /// Theme prefabs carry their own grass (sometimes two overlapping layers,
    /// sometimes raised 1-2 m above the road). Letting them render together with
    /// our replacement ribbon causes z-fighting and buries the car. Strip the
    /// prefab grass triangles entirely, keep the trees/corn and plant them on
    /// the single grass surface. Asphalt and guardrails are untouched.
    /// </summary>
    Mesh FlattenGroundLayers(Mesh source, RoadTheme theme)
    {
        if (source == null) return null;

        var renderer = theme != null && theme.prefab != null
            ? theme.prefab.GetComponentInChildren<MeshRenderer>(true)
            : null;
        var materials = renderer != null ? renderer.sharedMaterials : null;
        if (materials == null || materials.Length == 0) return source;

        int subCount = Mathf.Min(source.subMeshCount, materials.Length);
        var subTris = new int[subCount][];
        bool needsChange = false;
        for (int s = 0; s < subCount; s++)
        {
            var mat = materials[s];
            if (mat == null) continue;
            bool grass = mat.name.ToLowerInvariant().Contains("grass");
            bool prop = IsGroundLayer(mat);
            if (!grass && !prop) continue;
            needsChange = true;
            subTris[s] = source.GetTriangles(s);
        }
        if (!needsChange) return source;

        var mesh = Object.Instantiate(source);
        mesh.name = source.name + "_singleGrass";
        var verts = mesh.vertices;

        for (int s = 0; s < subCount; s++)
        {
            var mat = materials[s];
            if (mat == null || subTris[s] == null) continue;
            if (mat.name.ToLowerInvariant().Contains("grass")) continue; // removed below
            if (!IsGroundLayer(mat)) continue;

            var tris = subTris[s];
            if (tris.Length == 0) continue;

            // A vertex is referenced by several triangles; process it only once.
            var used = new bool[verts.Length];
            var indices = new List<int>();
            for (int i = 0; i < tris.Length; i++)
            {
                int idx = tris[i];
                if (used[idx]) continue;
                used[idx] = true;
                indices.Add(idx);
            }

            float minY = float.MaxValue;
            for (int i = 0; i < indices.Count; i++) minY = Mathf.Min(minY, verts[indices[i]].y);
            if (minY == float.MaxValue) continue;
            float shift = grassSurfaceY - minY;
            for (int i = 0; i < indices.Count; i++) verts[indices[i]].y += shift;
        }

        mesh.vertices = verts;

        // One surface only: our shoulder ribbon. Remove every prefab grass layer.
        for (int s = 0; s < subCount; s++)
        {
            if (materials[s] != null && materials[s].name.ToLowerInvariant().Contains("grass"))
                mesh.SetTriangles(new int[0], s, false);
        }

        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static bool IsGroundLayer(Material mat)
    {
        if (mat == null) return false;
        string name = mat.name.ToLowerInvariant();
        return name.Contains("tree") || name.Contains("corn") || name.Contains("bush") ||
               name.Contains("plant") || name.Contains("flower");
    }

    /// <summary>
    /// Two grass shoulder strips that use the exact same bend as the road. They
    /// start at the asphalt edge and sit just below it, so they can never paint
    /// grass over the road surface.
    /// </summary>
    void AddGrassShoulders(GameObject roadVisual, RoadTheme theme, float length,
                           int curveIndex, int hillIndex)
    {
        var srcRenderer = theme.prefab != null
            ? theme.prefab.GetComponentInChildren<MeshRenderer>(true)
            : null;
        Material grassMat = FindMaterial(srcRenderer != null ? srcRenderer.sharedMaterials : null, "grass");
        if (grassMat == null) return;

        var go = new GameObject("GrassShoulders", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(roadVisual.transform, false);
        go.GetComponent<MeshFilter>().sharedMesh =
            GetBentGrassMesh(length, curveIndex, hillIndex,
                             theme != null ? theme.halfWidth : 0f);

        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = grassMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;
        // Grass ribbon is flat; give it thickness so frustum culling doesn't drop it.
        var gb = mr.localBounds;
        if (gb.size.y < 4f)
        {
            gb.min = new Vector3(gb.min.x, -2f, gb.min.z);
            gb.max = new Vector3(gb.max.x, gb.max.y + 2f, gb.max.z);
            mr.localBounds = gb;
        }
    }

    Mesh GetBentGrassMesh(float length, int curveIndex, int hillIndex, float innerHalf)
    {
        // Slight overlap under the asphalt hides the seam without drawing on it.
        innerHalf = Mathf.Max(0f, innerHalf - 0.25f);
        long key = (((long)Mathf.RoundToInt(length) * 64 + curveIndex) * 16 + hillIndex) * 4096
                   + Mathf.RoundToInt(innerHalf * 8f);
        if (grassMeshCache.TryGetValue(key, out var cached) && cached != null) return cached;

        int bands = Mathf.Max(8, Mathf.RoundToInt(length / 4f));
        var source = new Mesh { name = "GrassShouldersSource" };
        var verts = new Vector3[(bands + 1) * 4];
        var tris = new List<int>(bands * 12);

        for (int b = 0; b <= bands; b++)
        {
            float z = b * length / bands;
            int i = b * 4;
            // Left shoulder: outer -> inner.
            verts[i] = new Vector3(-grassHalfWidth, grassSurfaceY, z);
            verts[i + 1] = new Vector3(-innerHalf, grassSurfaceY, z);
            // Right shoulder: inner -> outer.
            verts[i + 2] = new Vector3(innerHalf, grassSurfaceY, z);
            verts[i + 3] = new Vector3(grassHalfWidth, grassSurfaceY, z);
        }

        for (int b = 0; b < bands; b++)
        {
            int a = b * 4;
            int c = a + 4;

            // Left strip (winding gives an upward normal).
            tris.Add(a); tris.Add(c); tris.Add(a + 1);
            tris.Add(a + 1); tris.Add(c); tris.Add(c + 1);

            // Right strip.
            tris.Add(a + 2); tris.Add(c + 2); tris.Add(a + 3);
            tris.Add(a + 3); tris.Add(c + 2); tris.Add(c + 3);
        }

        // The grass material is textured; without UVs the whole ribbon samples
        // texel (0,0) and renders as one flat colour. Tile in world space so it
        // matches the textured ground of the road asset (~4 m per repeat).
        var uvs = new Vector2[verts.Length];
        for (int b = 0; b <= bands; b++)
        {
            float v = b * length / bands * 0.25f;
            int i = b * 4;
            uvs[i] = new Vector2(verts[i].x * 0.25f, v);
            uvs[i + 1] = new Vector2(verts[i + 1].x * 0.25f, v);
            uvs[i + 2] = new Vector2(verts[i + 2].x * 0.25f, v);
            uvs[i + 3] = new Vector2(verts[i + 3].x * 0.25f, v);
        }
        source.vertices = verts;
        source.uv = uvs; // assign AFTER vertices: changing vertex count clears UVs
        source.triangles = tris.ToArray();
        source.RecalculateNormals();
        source.RecalculateBounds();

        var bent = Bend(source, length, curveValues[curveIndex], hillValues[hillIndex]);
        Destroy(source);
        grassMeshCache[key] = bent;
        return bent;
    }

    void EnsureLampMaterials()
    {
        if (lampPostMaterial != null && lampBulbMaterial != null) return;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");

        lampPostMaterial = new Material(shader);
        SetUnlitColor(lampPostMaterial, new Color(0.10f, 0.12f, 0.16f));
        lampBulbMaterial = new Material(shader);
        SetUnlitColor(lampBulbMaterial, new Color(0.10f, 0.08f, 0.05f));
    }

    static void SetUnlitColor(Material mat, Color color)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 2f);
        }
    }

    void BuildLampLightPool()
    {
        EnsureLampMaterials();
        int count = Mathf.Clamp(lampLightPool, 1, 16);
        lampLights = new Light[count];
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("RoadLampLight_" + i);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.38f);
            l.range = 16f;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            lampLights[i] = l;
        }
    }

    /// <summary>Set by DayNightController: 0 = day, 1 = night.</summary>
    public void SetNightFactor(float factor)
    {
        nightFactor = Mathf.Clamp01(factor);
        EnsureLampMaterials();
        SetUnlitColor(lampBulbMaterial,
            Color.Lerp(new Color(0.10f, 0.08f, 0.05f), new Color(1f, 0.74f, 0.36f), nightFactor));
        RefreshLampLights(true);
    }

    void AddRoadsideLamps(GameObject roadVisual, RoadTheme theme, float length,
                          int curveIndex, int hillIndex)
    {
        if (theme == null || theme.prefab == null) return;
        EnsureLampMaterials();

        float k = curveValues[curveIndex];
        float hill = hillValues[hillIndex];
        float sideX = theme.halfWidth + 2.4f;
        int count = Mathf.Max(2, Mathf.RoundToInt(length / Mathf.Max(8f, lampSpacing)));

        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < count; i++)
            {
                float z = (i + 0.5f) * length / count;
                Vector3 p = BendPoint(side * sideX, grassSurfaceY, z, length, k, hill);

                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "LampPost";
                post.transform.SetParent(roadVisual.transform, false);
                post.transform.localPosition = p + new Vector3(0f, 1.6f, 0f);
                post.transform.localScale = new Vector3(0.07f, 1.6f, 0.07f);
                var postCollider = post.GetComponent<Collider>();
                if (postCollider != null) Destroy(postCollider);
                post.GetComponent<Renderer>().sharedMaterial = lampPostMaterial;

                var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.name = "LampBulb";
                bulb.transform.SetParent(roadVisual.transform, false);
                bulb.transform.localPosition = p + new Vector3(0f, 3.25f, 0f);
                bulb.transform.localScale = Vector3.one * 0.26f;
                var bulbCollider = bulb.GetComponent<Collider>();
                if (bulbCollider != null) Destroy(bulbCollider);
                bulb.GetComponent<Renderer>().sharedMaterial = lampBulbMaterial;

                lampBulbs.Add(bulb.transform);
            }
        }
    }

    void RefreshLampLights(bool force)
    {
        if (lampLights == null) return;

        if (nightFactor <= 0.01f || car == null)
        {
            for (int i = 0; i < lampLights.Length; i++)
                if (lampLights[i] != null) lampLights[i].enabled = false;
            return;
        }

        lampRefreshTimer -= Time.deltaTime;
        if (!force && lampRefreshTimer > 0f) return;
        lampRefreshTimer = 0.12f;

        lampBulbs.RemoveAll(b => b == null);
        var nearest = new System.Collections.Generic.List<Transform>(lampBulbs);
        Vector3 carPos = car.position;
        nearest.Sort((a, b) => (a.position - carPos).sqrMagnitude.CompareTo((b.position - carPos).sqrMagnitude));

        for (int i = 0; i < lampLights.Length; i++)
        {
            var l = lampLights[i];
            if (l == null) continue;
            bool used = i < nearest.Count;
            l.enabled = used;
            if (!used) continue;
            l.transform.position = nearest[i].position;
            l.intensity = nightFactor * 1.8f;
        }
    }

    static Vector3 BendPoint(float x, float y, float z, float length, float k, float hill)
    {
        float a = z * k;
        float cos = Mathf.Cos(a);
        float sin = Mathf.Sin(a);

        float cx, cz;
        if (Mathf.Abs(k) < 1e-6f)
        {
            cx = 0f;
            cz = z;
        }
        else
        {
            float r = 1f / k;
            cx = r * (1f - cos);
            cz = r * sin;
        }

        float bx = cx + x * cos;
        float bz = cz - x * sin;
        float t = Mathf.Clamp01(z / Mathf.Max(0.01f, length));
        float lift = Mathf.Sin(Mathf.PI * t);
        float by = y + hill * lift * lift;
        return new Vector3(bx, by, bz);
    }

    /// <summary>Bends a straight slice into a curve and/or a sine hill.</summary>
    static Mesh Bend(Mesh source, float length, float k, float hill)
    {
        var mesh = Object.Instantiate(source);
        mesh.name = source.name + "_bent";

        var v = mesh.vertices;
        var n = mesh.normals;

        for (int i = 0; i < v.Length; i++)
        {
            float a = v[i].z * k;
            float cos = Mathf.Cos(a);
            float sin = Mathf.Sin(a);

            float cx, cz;
            if (Mathf.Abs(k) < 1e-6f)
            {
                cx = 0f;
                cz = v[i].z;
            }
            else
            {
                float r = 1f / k;
                cx = r * (1f - cos);
                cz = r * sin;
            }

            float x = cx + v[i].x * cos;
            float z = cz - v[i].x * sin;
            float t = Mathf.Clamp01(v[i].z / Mathf.Max(0.01f, length));
            float lift = Mathf.Sin(Mathf.PI * t);
            float y = v[i].y + hill * lift * lift;

            v[i] = new Vector3(x, y, z);

            if (i < n.Length)
            {
                n[i] = new Vector3(
                    n[i].x * cos + n[i].z * sin,
                    n[i].y,
                    -n[i].x * sin + n[i].z * cos);
            }
        }

        mesh.vertices = v;
        if (n.Length == v.Length) mesh.normals = n;
        mesh.RecalculateBounds();
        return mesh;
    }

    float PlayerS
    {
        get
        {
            if (carController == null) carController = car != null ? car.GetComponent<CarController>() : null;
            if (carController != null && carController.PathReady) return carController.DistanceAlongPath;
            return PlayerStartS;
        }
    }

    void Update()
    {
        if (!ready) return;

        // Static track: the path is complete and the baked terrain is the world,
        // so no streaming, pruning, ground dragging or lamp pooling happens.
        if (StaticTrack) return;

        float s = PlayerS;
        // Connectors are shorter than normal pieces; use the nominal length for
        // streaming counts so the visible distance stays stable.
        float len = NominalSegmentLength;

        int guard = 0;
        while (Path.EndS < s + aheadCount * len && guard++ < 24) AddForward();
        guard = 0;
        while (Path.StartS > s - behindCount * len && guard++ < 24) AddBackward();

        Path.PruneBefore(s - retainBehind * len);
        Path.PruneAfter(s + retainAhead * len);

        if (ground != null && car != null)
        {
            float yaw = 0f;
            Path.Evaluate(s, out _, out yaw, out _);

            // Keep the terrain far below every hill. Following car.y made
            // downhill sections disappear into the ground from a distance.
            ground.position = new Vector3(car.position.x, -30f, car.position.z);
            ground.rotation = Quaternion.Euler(0f, yaw, 0f);

            // 10x10 plane -> 6000x6000 m, so its edge is never inside the view.
            if (!Mathf.Approximately(ground.localScale.x, 600f))
                ground.localScale = new Vector3(600f, 1f, 600f);
        }

        RefreshLampLights(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;

        foreach (var pair in meshCache)
            if (pair.Value != null) Destroy(pair.Value);
        meshCache.Clear();

        foreach (var pair in grassMeshCache)
            if (pair.Value != null) Destroy(pair.Value);
        grassMeshCache.Clear();

        foreach (var prefab in runtimePrefabs)
        {
            if (prefab == null) continue;
            var mf = prefab.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            Destroy(prefab);
        }
        runtimePrefabs.Clear();

        if (lampPostMaterial != null) Destroy(lampPostMaterial);
        if (lampBulbMaterial != null) Destroy(lampBulbMaterial);
    }

    // ------------------------------------------------------- theme transitions

    void BuildTransitionThemes()
    {
        for (int a = 0; a < baseThemeCount; a++)
        {
            for (int b = 0; b < baseThemeCount; b++)
            {
                if (a == b) continue;

                var from = ThemeAt(a);
                var to = ThemeAt(b);
                var prefab = BuildConnectorPrefab(from, to);
                if (prefab == null) continue;

                var theme = new RoadTheme
                {
                    name = "Transition_" + from.name + "_" + to.name,
                    prefab = prefab,
                    length = TransitionLength,
                    halfWidth = to.halfWidth,
                    laneWidth = to.laneWidth,
                    laneCount = to.laneCount,
                    oncomingLanes = to.oncomingLanes,
                    maxCurveIndex = Mathf.Min(from.maxCurveIndex, to.maxCurveIndex)
                };

                var list = new List<RoadTheme>(themes) { theme };
                themes = list.ToArray();
                transitionThemeIndices[Key(a, b)] = themes.Length - 1;
            }
        }
    }

    /// <summary>
    /// Short open road that morphs from one theme's width to the next. It only
    /// carries asphalt; grass is supplied by the single shared shoulder ribbon,
    /// so no second grass plane can z-fight with it here.
    /// </summary>
    GameObject BuildConnectorPrefab(RoadTheme from, RoadTheme to)
    {
        var srcRenderer = to.prefab != null ? to.prefab.GetComponentInChildren<MeshRenderer>() : null;
        if (srcRenderer == null) return null;

        Material roadMat = FindMaterial(srcRenderer.sharedMaterials, "road");
        if (roadMat == null) return null;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var roadTris = new List<int>();

        int bands = Mathf.Max(2, Mathf.RoundToInt(TransitionLength / 4f));
        float step = TransitionLength / bands;

        // Road: three vertices per ring (left edge, crown, right edge).
        for (int b = 0; b <= bands; b++)
        {
            float z = b * step;
            float t = z / TransitionLength;
            float smooth = t * t * (3f - 2f * t);
            float w = Mathf.Lerp(from.halfWidth, to.halfWidth, smooth);

            int i = verts.Count;
            verts.Add(new Vector3(-w, 0f, z));
            verts.Add(new Vector3(0f, 0.02f, z));
            verts.Add(new Vector3(w, 0f, z));

            uvs.Add(new Vector2(0f, z / 4f));
            uvs.Add(new Vector2(w / 4f, z / 4f));
            uvs.Add(new Vector2(w * 2f / 4f, z / 4f));
        }

        for (int b = 0; b < bands; b++)
        {
            int a = b * 3;
            int c = (b + 1) * 3;

            roadTris.Add(a); roadTris.Add(c); roadTris.Add(a + 1);
            roadTris.Add(a + 1); roadTris.Add(c); roadTris.Add(c + 1);

            roadTris.Add(a + 1); roadTris.Add(c + 1); roadTris.Add(a + 2);
            roadTris.Add(a + 2); roadTris.Add(c + 1); roadTris.Add(c + 2);
        }

        var mesh = new Mesh { name = "Connector_" + from.name + "_" + to.name };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 1;
        mesh.SetTriangles(roadTris, 0, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject(mesh.name);
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { roadMat };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // These are templates only. Leaving them active would render a stray
        // 60 m road at world origin. CreateVisual activates each real clone.
        go.SetActive(false);
        runtimePrefabs.Add(go);
        return go;
    }

    static Material FindMaterial(Material[] materials, string token)
    {
        if (materials == null) return null;
        for (int i = 0; i < materials.Length; i++)
        {
            var m = materials[i];
            if (m != null && m.name.ToLowerInvariant().Contains(token)) return m;
        }
        return null;
    }

#if UNITY_EDITOR
    void LoadThemesInEditor()
    {
        string dir = "Assets/KajamansRoads/Generated/Themes";
        var list = new List<RoadTheme>();

        AddTheme(list, dir + "/RoadTheme_Highway.prefab", "Highway", 14f, 4.67f, 6, 3, 6);
        AddTheme(list, dir + "/RoadTheme_Country.prefab", "Country", 6.5f, 4.5f, 2, 1, 4);
        AddTheme(list, dir + "/RoadTheme_Rural.prefab", "Rural", 6f, 5.5f, 2, 1, 4);

        themes = list.ToArray();
    }

    static void AddTheme(List<RoadTheme> list, string path, string name, float halfWidth,
                         float laneWidth, int laneCount, int oncoming, int maxCurve)
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning("[RoadSpawner] Missing road theme prefab: " + path);
            return;
        }

        list.Add(new RoadTheme
        {
            name = name,
            prefab = prefab,
            length = 120f,
            halfWidth = halfWidth,
            laneWidth = laneWidth,
            laneCount = laneCount,
            oncomingLanes = oncoming,
            maxCurveIndex = maxCurve
        });
    }
#endif
}
