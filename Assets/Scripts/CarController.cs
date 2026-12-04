using UnityEngine;

/// <summary>
/// Arcade car that drives along the endless <see cref="RoadPath"/>.
///
/// The player is never forced forward: W accelerates, S brakes and then
/// reverses, A/D turn the actual heading (not just slide sideways), and
/// releasing everything lets the car coast to a stop. Position is stored as
/// (distance along the path, lateral offset), while <see cref="Heading"/> is the
/// car's yaw relative to the road tangent, so a full U-turn is possible and
/// curves/hills still come for free.
/// </summary>
[DisallowMultipleComponent]
public class CarController : MonoBehaviour
{
    [Header("Speed")]
    public float maxSpeed = 42f;              // ~150 km/h forward
    public float maxReverseSpeed = 11f;       // ~40 km/h backwards
    public float acceleration = 16f;
    public float brakeDeceleration = 34f;
    public float reverseAcceleration = 11f;
    public float coastDeceleration = 4.5f;

    [Header("Steering")]
    public float steerRate = 6f;
    [Tooltip("Degrees per second at full steering lock.")]
    public float turnRate = 85f;
    [Tooltip("Below this speed the wheels cannot turn the car.")]
    public float minTurnSpeed = 1.2f;
    public float maxLateral = 24f;
    public float startLateral = 7f;
    [Tooltip("How much turning authority is lost at top speed (1 = none).")]
    public float highSpeedSteerFactor = 0.72f;

    [Header("Drift")]
    public float driftSpeedThreshold = 18f;
    public float driftSteerThreshold = 0.6f;
    public float driftLateralBonus = 1.1f;
    public float maxYaw = 24f;
    public float driftYawBonus = 18f;

    [Header("Jump")]
    public float gravity = 30f;
    public float jumpVelocity = 9f;

    [Header("Off-road")]
    public float offRoadDrag = 14f;
    [Tooltip("How far past the road edge the car is considered off track.")]
    public float offTrackMargin = 2f;
    [Tooltip("Seconds pinned at the forest edge before the car is rescued to the road.")]
    public float offRoadRecoveryDelay = 2f;
    [Tooltip("Lateral offset used when the car is rescued back onto the road.")]
    public float recoveryLateral = 6f;

    [Header("Nitro")]
    [Tooltip("Fractional increase to top speed while boosting (0.5 = +50%).")]
    public float nitroTopSpeedBonus = 0.5f;
    [Tooltip("Multiplier applied to acceleration while boosting.")]
    public float nitroAccelerationMultiplier = 2.2f;

    // ---- public state -------------------------------------------------------

    public float Speed { get; private set; }              // signed, along the car's heading
    public float TargetSpeed { get; private set; }
    public float Steer { get; private set; }

    /// <summary>Car yaw relative to the road tangent, in degrees.</summary>
    public float Heading { get; private set; }

    /// <summary>Speed component along the road (used by traffic/crash logic).</summary>
    public float PathSpeed => Speed * Mathf.Cos(Heading * Mathf.Deg2Rad);

    /// <summary>Speed component across the road (right = positive).</summary>
    public float PathLateralSpeed => Speed * Mathf.Sin(Heading * Mathf.Deg2Rad);
    public float DistanceAlongPath { get; private set; }
    public float Lateral { get; private set; }
    public float LateralVelocity { get; private set; }
    public float HeightAboveTrack { get; private set; }
    public bool PathReady => pathReady;
    public bool IsReversing => Speed < -0.4f;
    public bool IsGrounded => HeightAboveTrack <= 0.03f;
    public bool IsAirborne => !IsGrounded;
    public bool IsDrifting { get; private set; }
    public float DriftIntensity { get; private set; }
    public float AirTime { get; private set; }
    public bool IsOffTrack { get; private set; }
    public bool IsPinnedAtEdge => pinnedAtEdge;

    /// <summary>Raised when the car is automatically placed back on the road.</summary>
    public event System.Action<string> Recovered;

    public bool IsNitroActive => nitroActive;
    public float NitroIntensity => nitroIntensity;
    public float EffectiveMaxSpeed => maxSpeed * (nitroActive ? 1f + nitroTopSpeedBonus : 1f);
    public float EffectiveAcceleration => acceleration * (nitroActive ? nitroAccelerationMultiplier : 1f);

    public bool ControlEnabled { get; private set; } = true;
    public float MaxSpeedReached { get; private set; }
    public float Distance => DistanceAlongPath - startS;

    public float Kmh => Speed * 3.6f;

    [Header("Front wheels")]
    [Tooltip("Maximum visual steering angle of the front tires, in degrees.")]
    public float frontWheelSteerAngle = 32f;

    public enum HeadlightMode { Off, Low, High }

    /// <summary>-1 = left indicator, 0 = off, 1 = right indicator.</summary>
    public int Indicator { get; private set; }

    /// <summary>Front lights: OFF, LOW or HIGH. LOW is the default at night.</summary>
    public HeadlightMode Headlights { get; private set; } = HeadlightMode.Low;
    public bool HeadlightsOn => Headlights != HeadlightMode.Off;

    /// <summary>True while S is slowing the car; drives the red rear lamps.</summary>
    public bool IsBraking { get; private set; }

    // ---- internals ----------------------------------------------------------

    RoadPath path;
    bool pathReady;
    float startS;

    bool nitroActive;
    float nitroIntensity;

    float steerInput;
    float verticalVel;
    float airAccum;
    float startLateralValue;
    float impactCooldown;
    float offRoadTimer;
    bool pinnedAtEdge;
    float lastGroundY;
    float lastPitch;
    bool hasLastGround;

    Transform[] wheels;
    bool[] frontWheels;
    Quaternion[] wheelBaseRotation;
    Vector3[] wheelSpinAxisLocal; // rolling axle, in each wheel's rest-local space
    Vector3[] wheelYawAxisParent; // car up-axis, in each wheel's parent space
    float wheelSpin;
    Transform body;

    Renderer[] indicatorLamps;
    Material[] indicatorLampMaterials;
    Renderer[] headlightLamps;
    Light[] headlightBeams;
    Renderer[] brakeLamps;
    Renderer[] reverseLamps;
    Material indicatorMaterial;
    Material headlightMaterial;
    Material brakeMaterial;
    Material reverseMaterial;
    HeadlightMode lastHeadlightMode = HeadlightMode.Low;
    DayNightController.Mode modeWhenHeadlightsDisabled = DayNightController.Mode.Day;

    /// <summary>Called by NitroSystem every frame.</summary>
    public void SetNitro(bool active, float intensity)
    {
        nitroActive = active;
        nitroIntensity = Mathf.Clamp01(intensity);
    }

    /// <summary>Called by GameManager on crash to cut player input.</summary>
    public void SetControlEnabled(bool enabled)
    {
        ControlEnabled = enabled;
        if (!enabled)
        {
            steerInput = 0f;
            throttleInput = 0f;
            IsBraking = false;
            nitroActive = false;
            nitroIntensity = 0f;
        }
    }

    /// <summary>Used by the editor setup scripts.</summary>
    public void SetBody(Transform b) => body = b;
    public void SetWheels(Transform[] w) => wheels = w;

    /// <summary>Call after swapping the vehicle model so wheel spin keeps working.</summary>
    public void RefreshWheels()
    {
        FindWheels();
        BuildCarLights();
        UpdateCarLights();
    }

    public void SetIndicator(int state)
    {
        Indicator = Mathf.Clamp(state, -1, 1);
        UpdateCarLights();
    }

    /// <summary>L cycles OFF -&gt; LOW -&gt; HIGH -&gt; OFF.</summary>
    public void CycleHeadlights()
    {
        SetHeadlightMode((HeadlightMode)(((int)Headlights + 1) % 3));
    }

    public void SetHeadlightMode(HeadlightMode mode)
    {
        if (mode == HeadlightMode.Off && Headlights != HeadlightMode.Off && DayNightController.Instance != null)
            modeWhenHeadlightsDisabled = DayNightController.Instance.CurrentMode;

        Headlights = mode;
        if (mode != HeadlightMode.Off) lastHeadlightMode = mode;
        UpdateCarLights();
    }

    /// <summary>
    /// Night/evening should never start dark just because the lights were
    /// switched off earlier in daylight. An explicit night-time OFF stays off.
    /// </summary>
    public void ApplyNightDefault()
    {
        if (Headlights != HeadlightMode.Off) return;
        if (DayNightController.Instance == null || DayNightController.Instance.CurrentMode == DayNightController.Mode.Day) return;
        if (modeWhenHeadlightsDisabled != DayNightController.Mode.Day) return;
        SetHeadlightMode(HeadlightMode.Low);
    }

    public void SetHeadlightMode(int mode)
    {
        SetHeadlightMode((HeadlightMode)Mathf.Clamp(mode, 0, 2));
    }

    /// <summary>Kept for older callers: ON restores LOW/HIGH, OFF remembers it.</summary>
    public void SetHeadlights(bool on)
    {
        if (on) SetHeadlightMode(lastHeadlightMode == HeadlightMode.Off ? HeadlightMode.Low : lastHeadlightMode);
        else SetHeadlightMode(HeadlightMode.Off);
    }

    /// <summary>
    /// Non fatal hit: lose some speed and get pushed sideways, so a light touch
    /// feels like a scrape instead of a full crash.
    /// </summary>
    public void ApplyImpact(float lateralPush, float speedFactor, float backPush)
    {
        LateralVelocity += lateralPush;
        Speed *= Mathf.Clamp01(speedFactor);
        if (Mathf.Abs(Speed) < 0.4f) Speed = 0f;
        DistanceAlongPath += backPush;
        impactCooldown = 0.35f;
    }

    void Awake()
    {
        startLateralValue = startLateral;
        FindWheels();
        BuildCarLights();
    }

    void FindWheels()
    {
        var raw = new System.Collections.Generic.List<Transform>();

        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t == transform) continue;
            string n = t.name.ToLowerInvariant();
            // The rubber itself always counts, even when the name also hits an
            // exclusion (e.g. Ford's Ani_Disc_Scale_FR7_tire_0).
            bool tire = n.Contains("tire") || n.Contains("tyre");
            if (!tire)
            {
                // Skip non-wheel parts whose names happen to contain "wheel".
                if (n.Contains("arch") || n.Contains("caliper") || n.Contains("hub") ||
                    n.Contains("rim") || n.Contains("disc") || n.Contains("brake") ||
                    n.Contains("suspension") || n.Contains("steering") || n.Contains("steer") ||
                    n.Contains("axle"))
                    continue;
                if (!n.Contains("wheel"))
                    continue;
            }
            raw.Add(t);
        }

        // Wheels baked straight into a body mesh (city vehicles): lift them out.
        if (raw.Count == 0)
            ExtractFromBodies(raw);
        if (raw.Count == 0) return;

        // Promote a bare tire to its disc/rim/hub parent so the sibling parts
        // (hub, rim) spin together with it (Ford F-150 front-right wheel).
        for (int i = 0; i < raw.Count; i++)
        {
            var p = raw[i].parent;
            if (p == null || p == transform || raw.Contains(p)) continue;
            string pn = p.name.ToLowerInvariant();
            if (pn.Contains("disc") || pn.Contains("rim") || pn.Contains("hub"))
                raw[i] = p;
        }
        raw = Dedupe(raw);

        // Drop containers that hold several spatially separated wheels
        // (e.g. hiace_wheel_ARM holds all four wheel meshes at once).
        for (int i = raw.Count - 1; i >= 0; i--)
        {
            var t = raw[i];
            if (t == null) { raw.RemoveAt(i); continue; }
            var desc = new System.Collections.Generic.List<Transform>();
            foreach (var d in raw)
                if (d != t && d.IsChildOf(t)) desc.Add(d);
            if (desc.Count >= 2 && DistinctCenters(desc) >= 2)
                raw.Remove(t);
        }

        var found = TopOnly(raw);

        // Split combined multi-wheel meshes (all four wheels baked into one
        // node, e.g. Brisbane's "Wheels") into per-wheel children.
        for (int i = found.Count - 1; i >= 0; i--)
        {
            var node = found[i];
            if (node == null) { found.RemoveAt(i); continue; }
            var kids = ExtractWheelGroupsFromSubtree(node);
            if (kids != null && kids.Count >= 2)
            {
                found.RemoveAt(i);
                found.AddRange(kids);
            }
        }

        if (found.Count == 0) return;

        // Recenter each wheel onto its own transform origin (bakes identity-
        // skinned wheels to static meshes first) so it spins in place.
        foreach (var t in found)
            if (t != null) RecenterWheel(t);

        // If detected wheel nodes overlap (broken imports where all wheels sit at origin),
        // skip wheel animation to avoid weird spinning blobs.
        int distinct = DistinctCenters(found);
        if (found.Count > 1 && distinct < 2)
        {
            wheels = null;
            frontWheels = null;
            wheelBaseRotation = null;
            wheelSpinAxisLocal = null;
            wheelYawAxisParent = null;
            return;
        }

        // Front/rear detection in CAR space: the car may be rotated in the
        // world on a curved road, so world z is unreliable.
        float maxZ = float.MinValue;
        for (int i = 0; i < found.Count; i++)
            if (found[i] != null)
                maxZ = Mathf.Max(maxZ, transform.InverseTransformPoint(found[i].position).z);

        wheels = found.ToArray();
        frontWheels = new bool[wheels.Length];
        wheelBaseRotation = new Quaternion[wheels.Length];
        wheelSpinAxisLocal = new Vector3[wheels.Length];
        wheelYawAxisParent = new Vector3[wheels.Length];
        Vector3 axleWorld = transform.right; // wheels roll about the car's lateral axis
        Vector3 upWorld = transform.up;      // steering yaws about the car's up axis
        for (int i = 0; i < wheels.Length; i++)
        {
            var t = wheels[i];
            if (t == null) continue;
            string n = t.name.ToLowerInvariant();
            float cz = transform.InverseTransformPoint(t.position).z;
            frontWheels[i] = n.Contains("front") || cz >= maxZ - 0.1f;
            wheelBaseRotation[i] = t.localRotation;
            // Axle direction expressed in the wheel's rest-local space, so the
            // spin is correct no matter how the model's nodes are rotated.
            wheelSpinAxisLocal[i] = Quaternion.Inverse(t.rotation) * axleWorld;
            wheelYawAxisParent[i] = t.parent != null
                ? Quaternion.Inverse(t.parent.rotation) * upWorld
                : upWorld;
        }
        wheelSpin = 0f;
    }

    static System.Collections.Generic.List<Transform> TopOnly(
        System.Collections.Generic.List<Transform> list)
    {
        var res = new System.Collections.Generic.List<Transform>();
        foreach (var t in list)
        {
            if (t == null) continue;
            bool hasAncestor = false;
            for (var p = t.parent; p != null; p = p.parent)
                if (list.Contains(p)) { hasAncestor = true; break; }
            if (!hasAncestor) res.Add(t);
        }
        return res.Count > 0 ? res : list;
    }

    static System.Collections.Generic.List<Transform> Dedupe(
        System.Collections.Generic.List<Transform> list)
    {
        var res = new System.Collections.Generic.List<Transform>();
        foreach (var t in list) if (t != null && !res.Contains(t)) res.Add(t);
        return res;
    }

    // Number of spatially separated clusters among the nodes' renderer bounds.
    // Concentric parts (tire + brake disc) count as ONE centre; four wheels
    // placed around the car count as FOUR.
    static int DistinctCenters(System.Collections.Generic.List<Transform> nodes)
    {
        var centers = new System.Collections.Generic.List<Vector3>();
        var diams = new System.Collections.Generic.List<float>();
        foreach (var n in nodes)
        {
            if (n == null) continue;
            bool any = false;
            Bounds b = new Bounds();
            foreach (var r in n.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!any) continue;
            centers.Add(b.center);
            diams.Add(Mathf.Max(0.05f, b.size.magnitude));
        }
        int groups = 0;
        var groupIdx = new int[centers.Count];
        for (int i = 0; i < centers.Count; i++) groupIdx[i] = -1;
        for (int i = 0; i < centers.Count; i++)
        {
            if (groupIdx[i] >= 0) continue;
            groupIdx[i] = groups;
            for (int j = i + 1; j < centers.Count; j++)
            {
                if (groupIdx[j] >= 0) continue;
                float thr = 0.6f * Mathf.Min(diams[i], diams[j]);
                if ((centers[i] - centers[j]).magnitude < thr) groupIdx[j] = groups;
            }
            groups++;
        }
        return groups;
    }

    // Case A: no wheel nodes at all - wheels are baked into a body mesh
    // (LowPolyCityFree vehicles). Lift each wheel island into its own child.
    void ExtractFromBodies(System.Collections.Generic.List<Transform> found)
    {
        foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled || mf.sharedMesh == null) continue;
            var kids = ExtractWheelGroups(mf, 3);
            if (kids == null) continue;
            foreach (var k in kids) if (!found.Contains(k)) found.Add(k);
        }
    }

    // Case B: a wheel-named node whose mesh holds 2+ separate wheels
    // (Brisbane "Wheels_0", Scania's front axle node). Split it; returns null
    // when the node is a normal single wheel and must be kept as-is.
    System.Collections.Generic.List<Transform> ExtractWheelGroupsFromSubtree(Transform node)
    {
        var kids = new System.Collections.Generic.List<Transform>();
        foreach (var mf in node.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled || mf.sharedMesh == null) continue;
            var k = ExtractWheelGroups(mf, 2);
            if (k != null) kids.AddRange(k);
        }
        return kids.Count >= 2 ? kids : null;
    }

    class MeshIsland
    {
        public System.Collections.Generic.List<int> verts = new System.Collections.Generic.List<int>();
        public System.Collections.Generic.List<int>[] tris; // per submesh
        public Vector3 min, max;
        public Vector3 center;
        public float diam;
    }

    // 1 mm quantised position key (21 bits/axis with a 2^20 offset) used to
    // weld split vertices together.
    static long WeldKey(Vector3 p)
    {
        long x = (long)System.Math.Round(p.x * 1000.0) + 1048576L;
        long y = (long)System.Math.Round(p.y * 1000.0) + 1048576L;
        long z = (long)System.Math.Round(p.z * 1000.0) + 1048576L;
        return ((x & 0x1FFFFF) << 42) | ((y & 0x1FFFFF) << 21) | (z & 0x1FFFFF);
    }

    static System.Collections.Generic.List<MeshIsland> BuildIslands(Mesh mesh)
    {
        var islands = new System.Collections.Generic.List<MeshIsland>();
        int vc = mesh.vertexCount;
        if (vc < 3 || !mesh.isReadable) return islands; // read/write must be enabled to inspect
        var verts = mesh.vertices;

        // Low-poly city meshes store one vertex per face (split vertices), so
        // plain triangle connectivity shatters a wheel into hundreds of tiny
        // islands. Weld vertices sharing a position first, then union faces
        // through the welded ids so geometric contact counts as connection.
        var weldId = new int[vc];
        var weldMap = new System.Collections.Generic.Dictionary<long, int>();
        for (int v = 0; v < vc; v++)
        {
            long k = WeldKey(verts[v]);
            if (!weldMap.TryGetValue(k, out int id)) { id = weldMap.Count; weldMap[k] = id; }
            weldId[v] = id;
        }
        int wc = weldMap.Count;
        var parent = new int[wc];
        for (int i = 0; i < wc; i++) parent[i] = i;
        System.Func<int, int> find = null;
        find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
        var allTris = new System.Collections.Generic.List<int>[mesh.subMeshCount];
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            allTris[s] = new System.Collections.Generic.List<int>(mesh.GetTriangles(s));
            var tris = allTris[s];
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int a = find(weldId[tris[i]]), b = find(weldId[tris[i + 1]]), c = find(weldId[tris[i + 2]]);
                if (a != b) parent[a] = b;
                if (find(weldId[tris[i]]) != c) parent[find(weldId[tris[i]])] = c;
            }
        }
        var map = new System.Collections.Generic.Dictionary<int, MeshIsland>();
        for (int v = 0; v < vc; v++)
        {
            int r = find(weldId[v]);
            if (!map.TryGetValue(r, out var isl))
            {
                isl = new MeshIsland { tris = new System.Collections.Generic.List<int>[mesh.subMeshCount] };
                for (int s = 0; s < mesh.subMeshCount; s++) isl.tris[s] = new System.Collections.Generic.List<int>();
                map[r] = isl;
                islands.Add(isl);
            }
            isl.verts.Add(v);
        }
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var tris = allTris[s];
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int r = find(weldId[tris[i]]);
                var isl = map[r];
                isl.tris[s].Add(tris[i]);
                isl.tris[s].Add(tris[i + 1]);
                isl.tris[s].Add(tris[i + 2]);
            }
        }
        foreach (var isl in islands)
        {
            if (isl.verts.Count < 3) continue;
            Vector3 mn = verts[isl.verts[0]], mx = verts[isl.verts[0]];
            foreach (var v in isl.verts) { mn = Vector3.Min(mn, verts[v]); mx = Vector3.Max(mx, verts[v]); }
            isl.min = mn; isl.max = mx;
            isl.center = (mn + mx) * 0.5f;
            Vector3 sz = mx - mn;
            isl.diam = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
        }
        islands.RemoveAll(i => i.verts.Count < 3 || i.diam <= 0f);
        return islands;
    }

    // Splits a renderer whose mesh contains 3+ wheel-shaped groups into one
    // child transform per wheel, and removes those islands from the source
    // mesh (so no ghost wheels stay behind). Returns null when the mesh does
    // not clearly contain a full set of wheels.
    System.Collections.Generic.List<Transform> ExtractWheelGroups(MeshFilter mf, int minGroups)
    {
        var mesh = mf.sharedMesh;
        if (mesh == null || mesh.vertexCount < 12 || mesh.subMeshCount < 1) return null;

        var islands = BuildIslands(mesh);
        if (islands.Count < minGroups) return null;

        // Merge islands that sit on top of each other (tire + rim + hub = one wheel).
        int n = islands.Count;
        var ip = new int[n];
        for (int i = 0; i < n; i++) ip[i] = i;
        System.Func<int, int> find = null;
        find = x => { while (ip[x] != x) { ip[x] = ip[ip[x]]; x = ip[x]; } return x; };
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                float thr = 0.6f * Mathf.Min(islands[i].diam, islands[j].diam);
                if ((islands[i].center - islands[j].center).magnitude < thr)
                {
                    int a = find(i), b = find(j);
                    if (a != b) ip[a] = b;
                }
            }

        // Build merged groups.
        var groupMap = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>();
        for (int i = 0; i < n; i++)
        {
            int r = find(i);
            if (!groupMap.TryGetValue(r, out var l)) groupMap[r] = l = new System.Collections.Generic.List<int>();
            l.Add(i);
        }
        var groupBounds = new System.Collections.Generic.Dictionary<int, Bounds>();
        foreach (var kv in groupMap)
        {
            Bounds b = new Bounds(islands[kv.Value[0]].center, Vector3.zero);
            foreach (var ii in kv.Value)
            {
                var isl = islands[ii];
                b.Encapsulate(isl.min);
                b.Encapsulate(isl.max);
            }
            groupBounds[kv.Key] = b;
        }

        // Classify wheel-shaped groups: round, wheel-sized and with enough
        // geometry. Wheels also have to sit at the same height as the lowest
        // such group (measured along world-up, mapped into the mesh's own
        // axes), which keeps headlights, mirrors and roof boxes out even when
        // the mesh's local frame is rotated.
        var upLocal = mf.transform.InverseTransformDirection(Vector3.up);
        System.Func<Bounds, float> minAlongUp = b =>
        {
            float d = Vector3.Dot(b.center, upLocal);
            Vector3 e = b.size * 0.5f;
            float r = Mathf.Abs(e.x * upLocal.x) + Mathf.Abs(e.y * upLocal.y) + Mathf.Abs(e.z * upLocal.z);
            return d - r;
        };
        var wheelKeys = new System.Collections.Generic.List<int>();
        float refUp = float.MaxValue;
        float maxD = 0f;
        foreach (var kv in groupBounds)
        {
            Vector3 sz = kv.Value.size;
            float d0 = Mathf.Min(sz.x, Mathf.Min(sz.y, sz.z));
            float d2 = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            float d1 = sz.x + sz.y + sz.z - d0 - d2;
            bool round = d1 >= 0.5f * d2 && d0 <= 0.7f * d1;
            bool wheelSized = d2 >= 0.25f && d2 <= 1.3f;
            int vcount = 0;
            foreach (var ii in groupMap[kv.Key]) vcount += islands[ii].verts.Count;
            if (round && wheelSized && vcount >= 6)
            {
                wheelKeys.Add(kv.Key);
                refUp = Mathf.Min(refUp, minAlongUp(kv.Value));
                maxD = Mathf.Max(maxD, d2);
            }
        }
        if (wheelKeys.Count < minGroups || maxD <= 0f || float.IsInfinity(refUp)) return null;
        wheelKeys.RemoveAll(k =>
        {
            Vector3 sz = groupBounds[k].size;
            float d2 = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            // Smaller than half the biggest wheel, or not at wheel height.
            return d2 < 0.55f * maxD || minAlongUp(groupBounds[k]) > refUp + 0.6f * d2;
        });
        if (wheelKeys.Count < minGroups) return null;

        // The selected wheels must be spread out: one axle's worth of wheels,
        // not a tyre split into concentric shells.
        float spread = 0f;
        for (int i = 0; i < wheelKeys.Count; i++)
            for (int j = i + 1; j < wheelKeys.Count; j++)
                spread = Mathf.Max(spread, (groupBounds[wheelKeys[i]].center - groupBounds[wheelKeys[j]].center).magnitude);
        if (spread < 1.2f * maxD) return null;

        // Pull stray islands that belong to a wheel (lug nuts, hub caps)
        // into the nearest selected group so they are moved, not left behind.
        for (int iIsland = 0; iIsland < islands.Count; iIsland++)
        {
            bool claimed = false;
            foreach (var key in wheelKeys) if (groupMap[key].Contains(iIsland)) { claimed = true; break; }
            if (claimed) continue;
            var isl = islands[iIsland];
            for (int i = 0; i < wheelKeys.Count; i++)
            {
                float d2 = Mathf.Max(groupBounds[wheelKeys[i]].size.x, Mathf.Max(groupBounds[wheelKeys[i]].size.y, groupBounds[wheelKeys[i]].size.z));
                if ((isl.center - groupBounds[wheelKeys[i]].center).magnitude <= 0.8f * d2)
                {
                    groupMap[wheelKeys[i]].Add(iIsland);
                    break;
                }
            }
        }

        // Build one child per wheel group.
        var children = new System.Collections.Generic.List<Transform>();
        var usedIslands = new System.Collections.Generic.HashSet<int>();
        var srcTris = new int[mesh.subMeshCount][];
        for (int s = 0; s < mesh.subMeshCount; s++) srcTris[s] = mesh.GetTriangles(s);
        var srcVerts = mesh.vertices;
        var srcNorms = mesh.normals;
        var srcUv = mesh.uv;
        var srcTangents = mesh.tangents;
        var srcColors = mesh.colors;

        foreach (var key in wheelKeys)
        {
            var member = groupMap[key];
            foreach (var ii in member) usedIslands.Add(ii);

            // Wheel centre in the source mesh's local space; the new child
            // sits there and the geometry is shifted by -cLocal so the wheel
            // pivots around its own centre.
            Vector3 cLocal = groupBounds[key].center;

            // Compact vertex remap for this group.
            var remap = new System.Collections.Generic.Dictionary<int, int>();
            var gVerts = new System.Collections.Generic.List<Vector3>();
            var gNorms = new System.Collections.Generic.List<Vector3>();
            var gUv = new System.Collections.Generic.List<Vector2>();
            var gTangents = new System.Collections.Generic.List<Vector4>();
            var gColors = new System.Collections.Generic.List<Color>();
            bool hasN = srcNorms != null && srcNorms.Length == srcVerts.Length;
            bool hasUv = srcUv != null && srcUv.Length == srcVerts.Length;
            bool hasT = srcTangents != null && srcTangents.Length == srcVerts.Length;
            bool hasC = srcColors != null && srcColors.Length == srcVerts.Length;
            foreach (var ii in member)
                foreach (var v in islands[ii].verts)
                {
                    if (remap.ContainsKey(v)) continue;
                    int ni = gVerts.Count;
                    remap[v] = ni;
                    gVerts.Add(srcVerts[v] - cLocal);
                    if (hasN) gNorms.Add(srcNorms[v]);
                    if (hasUv) gUv.Add(srcUv[v]);
                    if (hasT) gTangents.Add(srcTangents[v]);
                    if (hasC) gColors.Add(srcColors[v]);
                }

            var wm = new Mesh();
            wm.name = mesh.name + "_wheel";
            wm.indexFormat = mesh.indexFormat;
            wm.SetVertices(gVerts);
            if (hasN) wm.SetNormals(gNorms);
            if (hasUv) wm.SetUVs(0, gUv);
            if (hasT) wm.SetTangents(gTangents);
            if (hasC) wm.SetColors(gColors);
            wm.subMeshCount = mesh.subMeshCount;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = new System.Collections.Generic.List<int>();
                foreach (var ii in member)
                    foreach (var t in islands[ii].tris[s])
                        tris.Add(remap[t]);
                wm.SetTriangles(tris, s, false);
            }
            wm.RecalculateBounds();

            // Child is parented to the source renderer itself and parked on
            // the wheel centre, so its rotation/scale chain is exactly the
            // source's and the wheel pivots in place.
            var c = new GameObject("Wheel");
            c.transform.SetParent(mf.transform, false);
            c.transform.localPosition = cLocal;
            c.transform.localRotation = Quaternion.identity;
            c.transform.localScale = Vector3.one;
            Vector3 cs = transform.InverseTransformPoint(c.transform.position);
            c.name = (cs.z >= 0f ? "Wheel_Front_" : "Wheel_Rear_") + (cs.x >= 0f ? "R" : "L");
            var cmf = c.AddComponent<MeshFilter>();
            cmf.sharedMesh = wm;
            var cmr = c.AddComponent<MeshRenderer>();
            var srcMr = mf.GetComponent<MeshRenderer>();
            if (srcMr != null)
            {
                cmr.sharedMaterials = srcMr.sharedMaterials;
                cmr.shadowCastingMode = srcMr.shadowCastingMode;
                cmr.receiveShadows = srcMr.receiveShadows;
            }
            children.Add(c.transform);
        }

        // Strip the wheel islands out of the source mesh (copy - never mutate
        // the shared imported asset).
        var vertIsland = new int[srcVerts.Length];
        for (int i = 0; i < islands.Count; i++)
            foreach (var v in islands[i].verts) vertIsland[v] = i;
        var body = new Mesh();
        body.name = mesh.name + "_body";
        body.indexFormat = mesh.indexFormat;
        body.subMeshCount = mesh.subMeshCount;
        body.vertices = srcVerts;
        if (srcNorms != null && srcNorms.Length == srcVerts.Length) body.normals = srcNorms;
        if (srcUv != null && srcUv.Length == srcVerts.Length) body.uv = srcUv;
        if (srcTangents != null && srcTangents.Length == srcVerts.Length) body.tangents = srcTangents;
        if (srcColors != null && srcColors.Length == srcVerts.Length) body.colors = srcColors;
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var tris = new System.Collections.Generic.List<int>();
            var st = srcTris[s];
            for (int i = 0; i + 2 < st.Length; i += 3)
            {
                if (!usedIslands.Contains(vertIsland[st[i]]))
                { tris.Add(st[i]); tris.Add(st[i + 1]); tris.Add(st[i + 2]); }
            }
            body.SetTriangles(tris, s, false);
        }
        body.RecalculateBounds();
        mf.sharedMesh = body;

        return children;
    }

    // Moves a wheel's geometry onto its transform origin so spin/steer pivot
    // correctly. Identity-skinned wheels are baked to static meshes first
    // (SMR transforms do not drive skinning, so they could never spin).
    void RecenterWheel(Transform t)
    {
        if (t.localPosition.sqrMagnitude >= 0.01f)
            return; // authored in place already

        var smrs = t.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var s in smrs)
            if (s.enabled) BakeSkinnedIfRestIdentity(s);

        // Any skinned renderer we could not bake would not follow the
        // transform anyway - leave the whole wheel untouched in that case.
        smrs = t.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var s in smrs)
            if (s.enabled) return;

        var mfs = t.GetComponentsInChildren<MeshFilter>(true);
        Vector3 c = Vector3.zero;
        int count = 0;
        foreach (var mf in mfs)
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled || mf.sharedMesh == null) continue;
            c += r.bounds.center;
            count++;
        }
        if (count == 0) return;
        c /= count;

        Vector3 delta = c - t.position;
        if (delta.sqrMagnitude < 1e-8f) return;

        // Meshes with Read/Write disabled cannot be copied - leave as authored.
        foreach (var mf in mfs)
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled || mf.sharedMesh == null) continue;
            if (!mf.sharedMesh.isReadable) return;
        }

        foreach (var mf in mfs)
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled || mf.sharedMesh == null) continue;
            Vector3 localShift = mf.transform.InverseTransformVector(delta);
            var copy = CloneMesh(mf.sharedMesh);
            if (copy == null) return;
            var verts = copy.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] -= localShift;
            copy.vertices = verts;
            copy.RecalculateBounds();
            mf.sharedMesh = copy;
        }
        t.position = c;
    }

    static void BakeSkinnedIfRestIdentity(SkinnedMeshRenderer s)
    {
        if (s.sharedMesh == null || !s.sharedMesh.isReadable) return;
        if (!IsRestIdentity(s)) return;
        var copy = CloneMesh(s.sharedMesh);
        if (copy == null) return;
        var mf = s.GetComponent<MeshFilter>();
        if (mf == null) mf = s.gameObject.AddComponent<MeshFilter>();
        var mr = s.GetComponent<MeshRenderer>();
        if (mr == null) mr = s.gameObject.AddComponent<MeshRenderer>();
        mf.sharedMesh = copy;
        mr.sharedMaterials = s.sharedMaterials;
        mr.shadowCastingMode = s.shadowCastingMode;
        mr.receiveShadows = s.receiveShadows;
        s.enabled = false;
    }

    // True when skinning at rest reproduces the raw mesh vertices, i.e. the
    // mesh can be rendered as a plain static mesh without visual change.
    static bool IsRestIdentity(SkinnedMeshRenderer s)
    {
        var mesh = s.sharedMesh;
        if (mesh == null || !mesh.isReadable) return false;
        var binds = mesh.bindposes;
        var bones = s.bones;
        if (binds == null || bones == null || binds.Length == 0 || bones.Length == 0)
            return true; // no skin data at all - already static
        var bw = mesh.boneWeights;
        if (bw == null || bw.Length == 0) return true;
        var verts = mesh.vertices;
        if (verts.Length == 0) return true;
        var toLocal = s.transform.worldToLocalMatrix;
        int step = Mathf.Max(1, verts.Length / 24);
        float maxDiff = 0f;
        for (int i = 0; i < verts.Length; i += step)
        {
            var w = bw[i];
            Vector3 sk = Vector3.zero;
            float wsum = 0f;
            for (int b = 0; b < 4; b++)
            {
                int idx = b == 0 ? w.boneIndex0 : b == 1 ? w.boneIndex1 : b == 2 ? w.boneIndex2 : w.boneIndex3;
                float wt = b == 0 ? w.weight0 : b == 1 ? w.weight1 : b == 2 ? w.weight2 : w.weight3;
                if (wt <= 0f || idx < 0 || idx >= bones.Length || bones[idx] == null) continue;
                var m = toLocal * bones[idx].localToWorldMatrix * binds[idx];
                sk += wt * m.MultiplyPoint3x4(verts[i]);
                wsum += wt;
            }
            if (wsum <= 0f) continue;
            sk /= wsum;
            maxDiff = Mathf.Max(maxDiff, (sk - verts[i]).magnitude);
            if (maxDiff > 0.01f) return false;
        }
        return true;
    }

    static Mesh CloneMesh(Mesh src)
    {
        if (src == null || !src.isReadable) return null;
        var m = new Mesh();
        m.name = src.name + "_copy";
        m.indexFormat = src.indexFormat;
        m.vertices = src.vertices;
        m.subMeshCount = src.subMeshCount;
        for (int s = 0; s < src.subMeshCount; s++)
            m.SetTriangles(src.GetTriangles(s), s, false);
        if (src.normals != null && src.normals.Length == src.vertexCount) m.normals = src.normals;
        if (src.uv != null && src.uv.Length == src.vertexCount) m.uv = src.uv;
        if (src.tangents != null && src.tangents.Length == src.vertexCount) m.tangents = src.tangents;
        if (src.colors != null && src.colors.Length == src.vertexCount) m.colors = src.colors;
        m.RecalculateBounds();
        return m;
    }

    bool TryAttachToPath()
    {
        var spawner = RoadSpawner.Instance;
        if (spawner == null || !spawner.Ready || !spawner.Path.HasSegments) return false;

        path = spawner.Path;
        DistanceAlongPath = spawner.PlayerStartS;
        startS = DistanceAlongPath;

        if (spawner.StaticTrack)
        {
            // Narrow baked road: start on the centre-line, and keep the car
            // inside the corridor around it (the baked terrain has no grass
            // shoulder to drive on safely).
            Lateral = 0f;
            maxLateral = Mathf.Max(6f, spawner.TrackData.halfWidth + 5f);
            recoveryLateral = 0f;
        }
        else
        {
            Lateral = startLateralValue;
        }
        // No hidden auto-throttle: the car stays still until the player drives.
        Speed = 0f;
        Heading = 0f;
        Steer = 0f;
        steerInput = 0f;
        throttleInput = 0f;
        LateralVelocity = 0f;
        offRoadTimer = 0f;
        pinnedAtEdge = false;
        IsOffTrack = false;
        pathReady = true;
        hasLastGround = false;
        PlaceOnPath(0f);
        return true;
    }

    void Update()
    {
        ReadLightInput();
        UpdateCarLights();

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (!pathReady && !TryAttachToPath()) return;

        if (impactCooldown > 0f) impactCooldown -= dt;

        MaxSpeedReached = Mathf.Max(MaxSpeedReached, Mathf.Abs(Speed));

        if (!ControlEnabled)
        {
            DriveCrashed(dt);
            return;
        }

        ReadInput(dt);
        StepLongitudinal(dt);
        StepSteering(dt);
        StepJump(dt);

        PlaceOnPath(dt);
        CheckOffRoadRecovery(dt);
        AnimateWheels(dt);
    }

    void DriveCrashed(float dt)
    {
        Speed = Mathf.MoveTowards(Speed, 0f, (brakeDeceleration * 0.8f) * dt);
        LateralVelocity = Mathf.MoveTowards(LateralVelocity, 0f, 12f * dt);
        Steer = Mathf.MoveTowards(Steer, 0f, steerRate * dt);

        IsDrifting = false;
        DriftIntensity = 0f;
        VerticalStep(dt, false);

        PlaceOnPath(dt);
        AnimateWheels(dt);
    }

    // ------------------------------------------------------------------ input

    void ReadInput(float dt)
    {
        float throttle = 0f;
        float steer = 0f;
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
        }
#else
        throttle = Input.GetAxisRaw("Vertical");
        steer = Input.GetAxisRaw("Horizontal");
#endif
        steerInput = Mathf.Clamp(steer, -1f, 1f);
        throttleInput = Mathf.Clamp(throttle, -1f, 1f);
        IsBraking = throttleInput < -0.01f && Speed > 0.5f;
    }

    float throttleInput;

    // ----------------------------------------------------------- longitudinal

    void StepLongitudinal(float dt)
    {
        float maxForward = EffectiveMaxSpeed;
        float throttle = throttleInput;

        if (throttle > 0.01f)
        {
            if (Speed < -0.5f)
            {
                // Braking out of reverse.
                Speed = Mathf.MoveTowards(Speed, 0f, brakeDeceleration * dt);
            }
            else
            {
                Speed = Mathf.MoveTowards(Speed, maxForward, EffectiveAcceleration * dt);
            }
        }
        else if (throttle < -0.01f)
        {
            if (Speed > 0.5f)
            {
                // Brake first, only reverse once almost stopped.
                Speed = Mathf.MoveTowards(Speed, 0f, brakeDeceleration * dt);
            }
            else
            {
                Speed = Mathf.MoveTowards(Speed, -maxReverseSpeed, reverseAcceleration * dt);
            }
        }
        else
        {
            // Coast to a stop: no hidden auto-throttle.
            Speed = Mathf.MoveTowards(Speed, 0f, coastDeceleration * dt);
        }

        // Grass / shoulder slows the car down. At the hard forest edge the drag
        // is released so the player can still build enough speed to steer back.
        float themeHalf = CurrentHalfWidth();
        float over = Mathf.Abs(Lateral) - themeHalf;
        if (over > 0f && Mathf.Abs(Speed) > 0.5f)
        {
            float drag = pinnedAtEdge ? 1.5f : 2f + offRoadDrag * Mathf.Clamp01(over);
            Speed = Mathf.MoveTowards(Speed, 0f, drag * dt);
        }

        TargetSpeed = Speed;
    }

    float CurrentHalfWidth()
    {
        var spawner = RoadSpawner.Instance;
        if (spawner == null) return 14f;
        var theme = spawner.ThemeForS(DistanceAlongPath);
        return theme != null ? theme.halfWidth : 14f;
    }

    // ---------------------------------------------------------------- lateral

    void StepSteering(float dt)
    {
        float speedAbs = Mathf.Abs(Speed);
        Steer = Mathf.MoveTowards(Steer, steerInput, steerRate * dt);

        bool wantsDrift = Mathf.Abs(Steer) > driftSteerThreshold
                          && speedAbs >= driftSpeedThreshold
                          && IsGrounded;

        IsDrifting = wantsDrift && Mathf.Abs(Steer) > 0.2f;
        DriftIntensity = IsDrifting
            ? Mathf.InverseLerp(driftSteerThreshold, 1f, Mathf.Abs(Steer))
            : Mathf.MoveTowards(DriftIntensity, 0f, dt * 4f);

        // Steering turns the car itself. It only works while rolling, and a
        // reversing car turns the opposite way, just like a real steering wheel.
        bool canTurn = speedAbs > minTurnSpeed || (IsOffTrack && speedAbs > 0.25f);
        if (canTurn && Mathf.Abs(Steer) > 0.001f)
        {
            float authority = Mathf.Clamp01((speedAbs - minTurnSpeed) / 4f);
            if (IsOffTrack) authority = Mathf.Max(authority, 0.4f);
            float highScale = Mathf.Lerp(1f, highSpeedSteerFactor,
                Mathf.Clamp01(speedAbs / Mathf.Max(1f, EffectiveMaxSpeed)));

            float turn = Steer * turnRate * authority * highScale * dt;
            if (Speed < 0f) turn = -turn;
            // Drifting adds a little rotation authority, not the huge lateral
            // multiplier used for the old slide model.
            if (IsDrifting) turn *= 1f + 0.35f * DriftIntensity;

            Heading = WrapAngle(Heading + turn);
        }

        // LateralVelocity is now only used for impact shoves, not normal steering.
        LateralVelocity = Mathf.MoveTowards(LateralVelocity, 0f,
            (impactCooldown > 0f ? 18f : 12f) * dt);
    }

    static float WrapAngle(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
    }

    // ------------------------------------------------------------------- jump

    void StepJump(float dt)
    {
        bool groundedBefore = IsGrounded;
        VerticalStep(dt, groundedBefore && JumpPressed());

        if (IsAirborne) airAccum += dt;
        else airAccum = 0f;
        AirTime = airAccum;
    }

    void VerticalStep(float dt, bool jump)
    {
        if (jump && HeightAboveTrack <= 0.001f && verticalVel <= 0f)
            verticalVel = jumpVelocity;

        if (HeightAboveTrack > 0f || verticalVel > 0f)
        {
            verticalVel -= gravity * dt;
            HeightAboveTrack += verticalVel * dt;
            if (HeightAboveTrack <= 0f)
            {
                HeightAboveTrack = 0f;
                verticalVel = 0f;
            }
        }
    }

    // ---------------------------------------------------------------- placing

    void PlaceOnPath(float dt)
    {
        // Move along the car's actual heading, expressed in road space.
        // Heading 0 = along the road, 90 = straight across it, 180 = U-turn.
        float rad = Heading * Mathf.Deg2Rad;
        DistanceAlongPath += Speed * Mathf.Cos(rad) * dt;
        Lateral += (Speed * Mathf.Sin(rad) + LateralVelocity) * dt;

        // Soft outer limit: slide along it instead of snapping, but remember that
        // the car is pinned so the recovery timer can bring it back to the road.
        pinnedAtEdge = false;
        if (Lateral > maxLateral)
        {
            Lateral = maxLateral;
            pinnedAtEdge = true;
            if (LateralVelocity > 0f) LateralVelocity = 0f;
        }
        else if (Lateral < -maxLateral)
        {
            Lateral = -maxLateral;
            pinnedAtEdge = true;
            if (LateralVelocity < 0f) LateralVelocity = 0f;
        }

        IsOffTrack = Mathf.Abs(Lateral) > CurrentHalfWidth() + offTrackMargin;

        // Keep the car on the generated part of the road even if the streamer
        // is a frame behind.
        DistanceAlongPath = Mathf.Clamp(DistanceAlongPath, path.StartS, path.EndS);

        if (!path.Evaluate(DistanceAlongPath,
                out Vector3 trackPos, out float yaw, out float pitch, out _, out _))
            return;

        Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        Vector3 pos = trackPos + right * Lateral;

        // Crest/jump: if road drops away under a fast car, launch into air.
        if (dt > 0f && hasLastGround)
        {
            float groundDelta = trackPos.y - lastGroundY;
            float groundVel = groundDelta / Mathf.Max(dt, 0.0001f);
            if (IsGrounded && Speed > 8f && groundVel < -5f)
            {
                verticalVel = Mathf.Clamp(-groundVel * 0.35f, 2f, 10f);
                HeightAboveTrack = Mathf.Max(HeightAboveTrack, 0.05f);
                // integrate once for this frame since StepJump already ran
                verticalVel -= gravity * dt;
                HeightAboveTrack += verticalVel * dt;
                if (HeightAboveTrack < 0f) { HeightAboveTrack = 0f; verticalVel = 0f; }
            }
            else if (!IsGrounded)
            {
                // Ground can rise to meet the car (landing on uphill)
                // HeightAboveTrack is already integrated by StepJump; just clamp to ground.
                if (HeightAboveTrack < 0f) { HeightAboveTrack = 0f; verticalVel = 0f; }
            }
        }

        pos.y = trackPos.y + Mathf.Max(0f, HeightAboveTrack);
        lastGroundY = trackPos.y;
        lastPitch = pitch;
        hasLastGround = true;
        transform.position = pos;

        // Heading is the real rotation; these small extras only sell drift/roll.
        float slip = Steer * maxYaw * 0.25f * Mathf.Clamp01(Mathf.Abs(Speed) / 12f);
        if (IsDrifting) slip += Mathf.Sign(Steer) * driftYawBonus * DriftIntensity * 0.35f;
        if (Speed < 0f) slip = -slip;

        float roll = -Steer * 5f;
        Quaternion target = Quaternion.Euler(pitch, yaw + Heading + slip, roll);
        transform.rotation = dt > 0f
            ? Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-12f * dt))
            : target;

        if (body != null)
        {
            body.localRotation = Quaternion.Slerp(body.localRotation,
                Quaternion.Euler(0f, 0f, roll), 1f - Mathf.Exp(-8f * Mathf.Max(dt, 0.0001f)));
        }
    }

    // ------------------------------------------------------- off-road recovery

    void CheckOffRoadRecovery(float dt)
    {
        // Any stopped off-track car is stuck from the player's point of view,
        // not just one that is sideways or touching the hard forest edge.
        bool stuck = IsOffTrack && Mathf.Abs(Speed) < 1.5f;
        bool pinned = pinnedAtEdge || stuck;

        if (pinned)
            offRoadTimer += dt;
        else
            offRoadTimer = Mathf.MoveTowards(offRoadTimer, 0f, dt * 2f);

        if (offRoadTimer >= Mathf.Max(0.25f, offRoadRecoveryDelay))
            RecoverToRoad();
    }

    /// <summary>Put the car back on the nearest safe lane without restarting the run.</summary>
    public void RecoverToRoad()
    {
        if (!pathReady) return;

        float half = Mathf.Max(2f, CurrentHalfWidth() - 1.5f);
        float side = Mathf.Abs(Lateral) > 0.01f ? Mathf.Sign(Lateral) : 1f;
        Lateral = Mathf.Clamp(recoveryLateral * side, -half, half);

        Heading = 0f;
        Speed = Mathf.Clamp(Mathf.Abs(Speed), 0f, 6f) * 0.4f;
        LateralVelocity = 0f;
        HeightAboveTrack = 0f;
        verticalVel = 0f;
        offRoadTimer = 0f;
        pinnedAtEdge = false;
        IsOffTrack = false;
        hasLastGround = false;
        PlaceOnPath(0f);

        Recovered?.Invoke(side > 0f ? "BACK ON ROAD  •  RIGHT LANE" : "BACK ON ROAD  •  LEFT LANE");
    }

    void AnimateWheels(float dt)
    {
        if (wheels == null) return;

        // Tire meshes are thin on local X, so X is the rolling axle. Steering is
        // a yaw around the car's up axis applied BEFORE the axle spin.
        wheelSpin += Speed * dt * 140f;
        float yaw = Steer * frontWheelSteerAngle;

        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null) continue;
            float steerYaw = frontWheels != null && i < frontWheels.Length && frontWheels[i] ? yaw : 0f;
            Quaternion baseRot = wheelBaseRotation != null && i < wheelBaseRotation.Length
                ? wheelBaseRotation[i]
                : Quaternion.identity;
            Quaternion spin = wheelSpinAxisLocal != null && i < wheelSpinAxisLocal.Length
                ? Quaternion.AngleAxis(wheelSpin, wheelSpinAxisLocal[i])
                : Quaternion.Euler(wheelSpin, 0f, 0f);
            Quaternion steer = Mathf.Abs(steerYaw) > 0.001f &&
                               wheelYawAxisParent != null && i < wheelYawAxisParent.Length
                ? Quaternion.AngleAxis(steerYaw, wheelYawAxisParent[i])
                : Quaternion.Euler(0f, steerYaw, 0f);
            wheels[i].localRotation = steer *
                                      baseRot *
                                      spin;
        }
    }

    void ReadLightInput()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return;
        if (kb.zKey.wasPressedThisFrame)
            SetIndicator(Indicator == -1 ? 0 : -1);
        if (kb.xKey.wasPressedThisFrame)
            SetIndicator(Indicator == 1 ? 0 : 1);
        if (kb.lKey.wasPressedThisFrame)
            CycleHeadlights();
#else
        if (Input.GetKeyDown(KeyCode.Z)) SetIndicator(Indicator == -1 ? 0 : -1);
        if (Input.GetKeyDown(KeyCode.X)) SetIndicator(Indicator == 1 ? 0 : 1);
        if (Input.GetKeyDown(KeyCode.L)) CycleHeadlights();
#endif
    }

    Material MakeLightMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");
        var mat = new Material(shader);
        SetMaterialColor(mat, color);
        return mat;
    }

    static void SetMaterialColor(Material mat, Color color)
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

    void BuildCarLights()
    {
        // Remove EVERY previous lamp group, not just the first: Destroy() is
        // deferred, so a second rebuild in the same frame finds the same old
        // root again, skips the others, and leaks a stale group per swap.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var ch = transform.GetChild(i);
            if (ch.name == "CarLights") Destroy(ch.gameObject);
        }

        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        // Use each mesh's LOCAL bounds. Renderer.bounds is an axis-aligned world
        // box; inverse-transforming its corners while the car is rotated inflates
        // the local box and pushed the lamps ~0.8 m ahead of the body.
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            // Destroy() is deferred, so the previous CarLights root is still in
            // the hierarchy here. Skip our own lamps or the bounds grow every
            // rebuild and the lights walk further away from the car.
            bool ownLamp = false;
            for (var p = r.transform; p != null && p != transform; p = p.parent)
                if (p.name == "CarLights") { ownLamp = true; break; }
            if (ownLamp) continue;

            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var b = mf.sharedMesh.bounds;
            for (int c = 0; c < 8; c++)
            {
                var corner = new Vector3(
                    (c & 1) == 0 ? b.min.x : b.max.x,
                    (c & 2) == 0 ? b.min.y : b.max.y,
                    (c & 4) == 0 ? b.min.z : b.max.z);
                var local = transform.InverseTransformPoint(r.transform.TransformPoint(corner));
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }
        }
        if (min.x == float.MaxValue)
        {
            min = new Vector3(-1f, 0f, -2f);
            max = new Vector3(1f, 2f, 2f);
        }

        var root = new GameObject("CarLights").transform;
        root.SetParent(transform, false);

        float width = Mathf.Max(1.4f, max.x - min.x);
        float height = Mathf.Max(1f, max.y - min.y);
        float lampY = min.y + height * 0.5f;
        float leftX = min.x - 0.1f;
        float rightX = max.x + 0.1f;
        float frontZ = max.z - 0.2f;
        float rearZ = min.z + 0.2f;

        if (indicatorMaterial == null) indicatorMaterial = MakeLightMaterial(new Color(1f, 0.52f, 0.06f));
        indicatorLamps = new Renderer[4];
        indicatorLampMaterials = new Material[4];
        // Small lenses flush with the body sides. They are only rendered during
        // the lit half of a blink, so there are no dark circles when idle.
        float sideX = max.x + 0.02f;
        Vector3[] spots =
        {
            new Vector3(-sideX, lampY, frontZ),
            new Vector3(-sideX, lampY, rearZ),
            new Vector3(sideX, lampY, frontZ),
            new Vector3(sideX, lampY, rearZ)
        };
        for (int i = 0; i < spots.Length; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = i < 2 ? "Indicator_Left_" + i : "Indicator_Right_" + i;
            go.transform.SetParent(root, false);
            go.transform.localPosition = spots[i];
            go.transform.localScale = Vector3.one * 0.16f;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var r = go.GetComponent<Renderer>();
            indicatorLampMaterials[i] = new Material(indicatorMaterial);
            r.sharedMaterial = indicatorLampMaterials[i];
            r.enabled = false;
            indicatorLamps[i] = r;
        }

        // The car body has no dedicated headlight mesh to light up, and drawing
        // emissive spheres here reads as two white circles floating in front of
        // the car. Only the spot beams are real: they light the road, not the air.
        headlightLamps = new Renderer[0];
        headlightBeams = new Light[2];
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? min.x + width * 0.22f : max.x - width * 0.22f;
            var beamGO = new GameObject("HeadlightBeam_" + side);
            beamGO.transform.SetParent(root, false);
            beamGO.transform.localPosition = new Vector3(x, lampY + height * 0.12f, max.z + 0.05f);
            beamGO.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            var beam = beamGO.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.color = new Color(1f, 0.94f, 0.78f);
            beam.range = 46f;
            beam.spotAngle = 48f;
            beam.intensity = 0f;
            beam.shadows = LightShadows.None;
            headlightBeams[side] = beam;
        }

        // Rear lamps: red for braking, white for reverse. They are independent
        // from the indicators so all four signals can be shown together.
        if (brakeMaterial == null) brakeMaterial = MakeLightMaterial(new Color(0.18f, 0.02f, 0.02f));
        brakeLamps = new Renderer[2];
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? min.x + width * 0.16f : max.x - width * 0.16f;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "BrakeLight_" + side;
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(x, min.y + height * 0.36f, rearZ + 0.04f);
            go.transform.localScale = new Vector3(Mathf.Max(0.24f, width * 0.15f), 0.16f, 0.08f);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = brakeMaterial;
            brakeLamps[side] = r;
        }

        if (reverseMaterial == null) reverseMaterial = MakeLightMaterial(new Color(0.10f, 0.10f, 0.10f));
        reverseLamps = new Renderer[2];
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? min.x + width * 0.38f : max.x - width * 0.38f;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "ReverseLight_" + side;
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(x, min.y + height * 0.22f, rearZ + 0.09f);
            go.transform.localScale = new Vector3(Mathf.Max(0.18f, width * 0.10f), 0.13f, 0.08f);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = reverseMaterial;
            reverseLamps[side] = r;
        }

        UpdateCarLights();
    }

    void UpdateCarLights()
    {
        if (indicatorLamps == null) return;

        bool blinkOn = Mathf.FloorToInt(Time.unscaledTime * 2.5f) % 2 == 0;
        for (int i = 0; i < indicatorLamps.Length; i++)
        {
            if (indicatorLamps[i] == null) continue;
            bool active = (i < 2 && Indicator == -1) || (i >= 2 && Indicator == 1);
            // Hide the lens entirely when idle/off: no dark circles on the car.
            indicatorLamps[i].enabled = active && blinkOn;
        }

        if (headlightLamps != null)
        {
            Color lit = Headlights == HeadlightMode.High
                ? new Color(1.45f, 1.38f, 1.18f)
                : new Color(1f, 0.96f, 0.82f);
            Color off = new Color(0.10f, 0.10f, 0.09f);
            for (int i = 0; i < headlightLamps.Length; i++)
                if (headlightLamps[i] != null)
                    SetMaterialColor(headlightLamps[i].sharedMaterial, HeadlightsOn ? lit : off);
        }

        if (headlightBeams != null)
        {
            // One global time setting: the same night factor is used everywhere.
            float night = DayNightController.Instance != null ? DayNightController.Instance.NightFactor : 0f;
            float boost = Mathf.Lerp(1f, 1.7f, night);
            float power;
            float range;
            float angle;
            switch (Headlights)
            {
                case HeadlightMode.High:
                    power = 8.5f * boost;
                    range = 72f;
                    angle = 30f;
                    break;
                case HeadlightMode.Low:
                    power = 3.6f * boost;
                    range = 40f;
                    angle = 48f;
                    break;
                default:
                    power = 0f;
                    range = 20f;
                    angle = 48f;
                    break;
            }
            for (int i = 0; i < headlightBeams.Length; i++)
            {
                if (headlightBeams[i] == null) continue;
                headlightBeams[i].intensity = power;
                headlightBeams[i].range = range;
                headlightBeams[i].spotAngle = angle;
            }
        }

        if (brakeMaterial != null)
            SetMaterialColor(brakeMaterial, IsBraking
                ? new Color(1.5f, 0.08f, 0.04f)
                : new Color(0.18f, 0.02f, 0.02f));
        if (reverseMaterial != null)
            SetMaterialColor(reverseMaterial, IsReversing
                ? new Color(1.4f, 1.45f, 1.5f)
                : new Color(0.10f, 0.10f, 0.10f));
    }

    bool JumpPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && kb.spaceKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Space);
#endif
    }
}
