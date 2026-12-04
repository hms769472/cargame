using UnityEngine;

/// <summary>
/// One style of road taken from the Kajaman's Roads pack (six lane highway,
/// country road, rural road...). Each theme is a straight 120 m prefab whose
/// mesh is bent at runtime to follow the endless path.
/// </summary>
[System.Serializable]
public class RoadTheme
{
    public string name = "Highway";
    public GameObject prefab;

    [Header("Geometry")]
    public float length = 120f;

    [Tooltip("Half width of the asphalt, in metres.")]
    public float halfWidth = 14f;

    [Header("Lanes")]
    public float laneWidth = 4.67f;
    public int laneCount = 6;

    [Tooltip("How many lanes on the left half carry oncoming traffic.")]
    public int oncomingLanes = 3;

    [Header("Curves")]
    [Tooltip("Highest entry in RoadSpawner.curveValues this road is allowed to use.")]
    public int maxCurveIndex = 6;

    /// <summary>Lateral offset (metres, right = positive) of a lane centre.</summary>
    public float LaneOffset(int lane) => laneWidth * (lane - (laneCount - 1) * 0.5f);

    public bool IsOncoming(int lane) => lane < oncomingLanes;

    public int ClampLane(int lane) => Mathf.Clamp(lane, 0, Mathf.Max(0, laneCount - 1));
}
