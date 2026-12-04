using UnityEngine;

/// <summary>
/// A traffic vehicle that lives in road space: it owns an arc length along the
/// <see cref="RoadPath"/> and a lateral offset, so it always follows the curves
/// and hills with the player.
///
/// It changes lanes, slows down or moves over for the player, and awards a
/// near-miss bonus for a close pass.
/// </summary>
[DisallowMultipleComponent]
public class TrafficCar : MonoBehaviour
{
    public float speed = 12f;
    public float baseSpeed = 12f;

    public float s;          // distance along the road
    public float lateral;    // metres right of the centreline
    public int laneIndex;
    public bool oncoming;

    public float PathSpeed => oncoming ? -speed : speed;
    public float LateralVelocity { get; private set; }
    public bool Crashed => crashed;

    RoadPath path;
    CarController player;
    float laneWidth = 4.67f;
    int laneCount = 6;
    int oncomingLanes = 3;

    float targetLateral;
    float laneTimer;
    bool crashed;
    bool nearMissAwarded;
    float lastDs = 999f;

    public void Init(RoadPath roadPath, float startS, int lane, bool isOncoming,
                     float speedValue, CarController playerCar, RoadTheme theme)
    {
        path = roadPath;
        s = startS;
        laneIndex = lane;
        oncoming = isOncoming;
        speed = speedValue;
        baseSpeed = speedValue;
        player = playerCar;

        ApplyTheme(theme, true);
        Place();
    }

    void ApplyTheme(RoadTheme theme, bool snap)
    {
        if (theme == null) return;

        laneWidth = theme.laneWidth;
        laneCount = theme.laneCount;
        oncomingLanes = theme.oncomingLanes;

        int min = oncoming ? 0 : oncomingLanes;
        int max = oncoming ? Mathf.Max(0, oncomingLanes - 1) : laneCount - 1;
        laneIndex = Mathf.Clamp(laneIndex, min, max);

        targetLateral = theme.LaneOffset(laneIndex);
        if (snap) lateral = targetLateral;
    }

    void Start()
    {
        if (player == null) player = FindAnyObjectByType<CarController>();
        laneTimer = Random.Range(3f, 6.5f);
    }

    void Update()
    {
        if (path == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        var spawner = RoadSpawner.Instance;
        if (spawner != null)
        {
            var theme = spawner.ThemeForS(s);
            if (theme != null && theme.laneCount != laneCount) ApplyTheme(theme, false);
        }

        if (crashed)
        {
            speed = Mathf.MoveTowards(speed, 0f, 45f * dt);
            s += PathSpeed * dt;
            Place();
            return;
        }

        s += PathSpeed * dt;

        laneTimer -= dt;
        if (laneTimer <= 0f)
        {
            laneTimer = Random.Range(3.5f, 7f);
            TryChangeLane();
        }

        AvoidPlayer(dt);

        float before = lateral;
        lateral = Mathf.MoveTowards(lateral, targetLateral, 3.4f * dt);
        LateralVelocity = (lateral - before) / dt;

        Place();
        TrackNearMiss();
    }

    void Place()
    {
        if (!path.Evaluate(s, out Vector3 pos, out float yaw, out float pitch)) return;

        Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        pos += right * lateral;
        pos.y += 0.02f;
        transform.position = pos;

        float carYaw = yaw + (oncoming ? 180f : 0f);
        float carPitch = oncoming ? -pitch : pitch;
        transform.rotation = Quaternion.Euler(carPitch, carYaw, 0f);
    }

    void TryChangeLane()
    {
        if (Random.value > 0.4f) return;
        if (Random.value < 0.35f) return;

        int min = oncoming ? 0 : oncomingLanes;
        int max = oncoming ? Mathf.Max(0, oncomingLanes - 1) : laneCount - 1;
        if (min == max) return;

        int dir = Random.value > 0.5f ? 1 : -1;
        int newLane = Mathf.Clamp(laneIndex + dir, min, max);
        if (newLane == laneIndex) return;
        if (IsLaneBlocked(newLane)) return;

        laneIndex = newLane;
        targetLateral = laneWidth * (laneIndex - (laneCount - 1) * 0.5f);
    }

    bool IsLaneBlocked(int lane)
    {
        var spawner = TrafficSpawner.Instance;
        if (spawner == null) return false;

        float laneOffset = laneWidth * (lane - (laneCount - 1) * 0.5f);

        for (int i = 0; i < spawner.Cars.Count; i++)
        {
            var c = spawner.Cars[i];
            if (c == null || c == this) continue;
            if (Mathf.Abs(c.s - s) > 16f) continue;
            if (Mathf.Abs(c.lateral - laneOffset) < 2.6f) return true;
        }

        if (player != null && player.PathReady)
        {
            float playerOffset = player.Lateral - laneOffset;
            if (Mathf.Abs(playerOffset) < 3.2f &&
                Mathf.Abs(player.DistanceAlongPath - s) < 20f)
                return true;
        }

        return false;
    }

    void AvoidPlayer(float dt)
    {
        if (player == null || !player.PathReady) return;

        // Positive when the player is ahead in this car's travel direction.
        float ds = (player.DistanceAlongPath - s) * (oncoming ? -1f : 1f);
        float dx = Mathf.Abs(player.Lateral - lateral);

        if (ds > 0f && ds < 34f && dx < 2.6f)
        {
            int dir = player.Lateral > lateral ? -1 : 1;
            int min = oncoming ? 0 : oncomingLanes;
            int max = oncoming ? Mathf.Max(0, oncomingLanes - 1) : laneCount - 1;
            int newLane = Mathf.Clamp(laneIndex + dir, min, max);

            if (newLane != laneIndex && !IsLaneBlocked(newLane))
            {
                laneIndex = newLane;
                targetLateral = laneWidth * (laneIndex - (laneCount - 1) * 0.5f);
            }
            else
            {
                speed = Mathf.MoveTowards(speed, baseSpeed * 0.45f, 14f * dt);
            }
        }
        else
        {
            speed = Mathf.MoveTowards(speed, baseSpeed, 4f * dt);
        }
    }

    void TrackNearMiss()
    {
        if (player == null || !player.PathReady || nearMissAwarded) return;

        float ds = player.DistanceAlongPath - s;
        float dx = Mathf.Abs(player.Lateral - lateral);

        // The frame the player passes this car, in either travel direction.
        bool passedForward = lastDs < 0f && ds >= 0f;
        bool passedBackward = lastDs > 0f && ds <= 0f;
        if ((passedForward || passedBackward) && dx > 1.9f && dx < 3.9f)
        {
            nearMissAwarded = true;
            if (GameManager.Instance != null) GameManager.Instance.NearMiss();
        }

        lastDs = ds;
    }

    public void SetCrashed()
    {
        crashed = true;
        speed = 0f;
    }

    /// <summary>Light contact: nudge the car in its lane.</summary>
    public void Nudge(float amount)
    {
        targetLateral += amount;
        lateral += amount * 0.35f;
    }
}
