using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One 120 m piece of road in "path space".
///
/// The visual mesh is bent by exactly the same maths as <see cref="LocalPoint"/>,
/// so the car, the traffic and the visible asphalt always agree, even on curves
/// and hills.
/// </summary>
public struct RoadSegment
{
    public float startS;       // arc length at the start of this piece
    public float length;       // metres
    public float curvature;    // 1 / radius, positive turns right (+X)
    public float hill;         // peak height of a sine bump, metres
    public float ramp;         // net elevation change across this piece, metres
                               // (0 = endless road; static tracks climb/descend)

    public Vector3 startPos;   // world position of the centreline at u = 0
    public float startYaw;     // degrees around +Y at u = 0

    public int theme;          // index into RoadSpawner.themes
    public GameObject visual;

    public float EndS => startS + length;

    public float YawAt(float u) => startYaw + curvature * u * Mathf.Rad2Deg;

    /// <summary>Road pitch at u (negative = climbing, Unity X rotation).</summary>
    public float PitchAt(float u)
    {
        float t = Mathf.Clamp01(u / Mathf.Max(0.01f, length));
        float slope = ramp / Mathf.Max(0.01f, length);   // constant grade
        if (Mathf.Abs(hill) >= 0.0001f)
            // sin^2 has zero slope at both ends, so adjacent pieces meet smoothly.
            slope += hill * Mathf.PI / length * Mathf.Sin(2f * Mathf.PI * t);
        return -Mathf.Atan(slope) * Mathf.Rad2Deg;
    }

    /// <summary>Point in the segment's local frame (before startPos / startYaw).</summary>
    public Vector3 LocalPoint(float u, float lateral)
    {
        float a = u * curvature;
        float cos = Mathf.Cos(a);
        float sin = Mathf.Sin(a);

        float cx, cz;
        if (Mathf.Abs(curvature) < 1e-6f)
        {
            cx = 0f;
            cz = u;
        }
        else
        {
            float r = 1f / curvature;
            cx = r * (1f - cos);
            cz = r * sin;
        }

        float t = Mathf.Clamp01(u / Mathf.Max(0.01f, length));
        float lift = Mathf.Sin(Mathf.PI * t);
        float ly = hill * lift * lift + ramp * t;   // ramp = steady climb/descend
        return new Vector3(cx + lateral * cos, ly, cz - lateral * sin);
    }

    public Vector3 WorldPosAt(float u) => startPos + Quaternion.Euler(0f, startYaw, 0f) * LocalPoint(u, 0f);

    public Vector3 WorldPoint(float u, float lateral)
        => startPos + Quaternion.Euler(0f, startYaw, 0f) * LocalPoint(u, lateral);

    public Vector3 RightAt(float u)
    {
        float a = YawAt(u) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
    }
}

/// <summary>
/// The endless road: a list of <see cref="RoadSegment"/> pieces joined end to end.
///
/// Pieces can be appended at the far end as the player drives forward, and
/// prepended at the near end if they reverse, so driving backwards is never
/// blocked by an invisible wall.
/// </summary>
public class RoadPath
{
    readonly List<RoadSegment> segments = new List<RoadSegment>();

    public int Count => segments.Count;
    public bool HasSegments => segments.Count > 0;
    public RoadSegment this[int i] => segments[i];

    public float StartS => segments.Count > 0 ? segments[0].startS : 0f;
    public float EndS => segments.Count > 0 ? segments[segments.Count - 1].EndS : 0f;

    public void Clear()
    {
        for (int i = 0; i < segments.Count; i++)
            if (segments[i].visual != null) Object.Destroy(segments[i].visual);
        segments.Clear();
    }

    /// <summary>Seeds the path with its first piece.</summary>
    public RoadSegment AddFirst(Vector3 startPos, float startYaw, float length, float curvature, float hill, int theme, float ramp = 0f)
    {
        var seg = new RoadSegment
        {
            startS = 0f,
            length = length,
            curvature = curvature,
            hill = hill,
            ramp = ramp,
            startPos = startPos,
            startYaw = startYaw,
            theme = theme
        };
        segments.Add(seg);
        return seg;
    }

    /// <summary>Adds a new piece after the current end of the road.</summary>
    public RoadSegment Append(float length, float curvature, float hill, int theme, float ramp = 0f)
    {
        var last = segments[segments.Count - 1];
        var seg = new RoadSegment
        {
            startS = last.EndS,
            length = length,
            curvature = curvature,
            hill = hill,
            ramp = ramp,
            startPos = last.WorldPosAt(last.length),
            startYaw = last.YawAt(last.length),
            theme = theme
        };
        segments.Add(seg);
        return seg;
    }

    /// <summary>
    /// Appends a piece at an explicit pose (used by static tracks, where the
    /// centre-line is known in world space rather than generated).
    /// </summary>
    public RoadSegment AppendAt(Vector3 startPos, float startYaw, float length, float curvature, float hill, int theme, float ramp = 0f)
    {
        float startS = segments.Count > 0 ? segments[segments.Count - 1].EndS : 0f;
        var seg = new RoadSegment
        {
            startS = startS,
            length = length,
            curvature = curvature,
            hill = hill,
            ramp = ramp,
            startPos = startPos,
            startYaw = startYaw,
            theme = theme
        };
        segments.Add(seg);
        return seg;
    }

    /// <summary>Adds a new piece before the current start, matching its heading.</summary>
    public RoadSegment Prepend(float length, float curvature, float hill, int theme, float ramp = 0f)
    {
        var first = segments[0];
        var seg = new RoadSegment
        {
            startS = first.startS - length,
            length = length,
            curvature = curvature,
            hill = hill,
            ramp = ramp,
            startYaw = first.startYaw - curvature * length * Mathf.Rad2Deg,
            theme = theme
        };
        // Place it so that its end lands exactly on the old first start.
        seg.startPos = first.startPos
                     - Quaternion.Euler(0f, seg.startYaw, 0f) * seg.LocalPoint(length, 0f);
        segments.Insert(0, seg);
        return seg;
    }

    public void SetVisual(int index, GameObject visual)
    {
        var seg = segments[index];
        seg.visual = visual;
        segments[index] = seg;
    }

    public int IndexAt(float s)
    {
        if (segments.Count == 0) return -1;
        if (s <= segments[0].startS) return 0;

        int lo = 0, hi = segments.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (segments[mid].startS <= s) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    public bool Evaluate(float s, out Vector3 pos, out float yaw, out float pitch)
        => Evaluate(s, out pos, out yaw, out pitch, out _, out _);

    public bool Evaluate(float s, out Vector3 pos, out float yaw, out float pitch, out int theme, out int index)
    {
        pos = Vector3.zero;
        yaw = pitch = 0f;
        theme = 0;
        index = IndexAt(s);
        if (index < 0) return false;

        var seg = segments[index];
        float u = Mathf.Clamp(s - seg.startS, 0f, seg.length);
        pos = seg.WorldPosAt(u);
        yaw = seg.YawAt(u);
        pitch = seg.PitchAt(u);
        theme = seg.theme;
        return true;
    }

    public Vector3 RightAt(float s)
    {
        int i = IndexAt(s);
        if (i < 0) return Vector3.right;
        var seg = segments[i];
        return seg.RightAt(Mathf.Clamp(s - seg.startS, 0f, seg.length));
    }

    public float PitchAt(float s)
    {
        int i = IndexAt(s);
        if (i < 0) return 0f;
        var seg = segments[i];
        return seg.PitchAt(Mathf.Clamp(s - seg.startS, 0f, seg.length));
    }

    public int ThemeAt(float s)
    {
        int i = IndexAt(s);
        return i < 0 ? 0 : segments[i].theme;
    }

    /// <summary>Removes pieces that are completely before <paramref name="minS"/>.</summary>
    public void PruneBefore(float minS)
    {
        while (segments.Count > 1 && segments[0].EndS < minS)
        {
            if (segments[0].visual != null) Object.Destroy(segments[0].visual);
            segments.RemoveAt(0);
        }
    }

    /// <summary>Removes pieces that are completely after <paramref name="maxS"/>.</summary>
    public void PruneAfter(float maxS)
    {
        while (segments.Count > 1 && segments[segments.Count - 1].startS > maxS)
        {
            var last = segments[segments.Count - 1];
            if (last.visual != null) Object.Destroy(last.visual);
            segments.RemoveAt(segments.Count - 1);
        }
    }
}
