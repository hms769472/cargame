using UnityEngine;

/// <summary>
/// Detects contact between the player and traffic in road space.
///
/// Because both sides store (distance along the road, lateral offset), a hit is
/// a simple rectangle overlap that cannot be missed between frames - no
/// tunnelling, no "passed straight through" moments.
///
/// The severity scales the whole event:
///   light touch  -> quiet thud, small shake, a little speed lost, no game over
///   hard hit     -> loud impact, big shake, heavy speed loss, still driving
///   high speed   -> full crash sequence and game over
/// </summary>
[DisallowMultipleComponent]
public class PlayerCrashHandler : MonoBehaviour
{
    [Header("Hit box (road space)")]
    public float hitLength = 4.6f;
    public float hitWidth = 2.15f;
    public float jumpClearance = 1.5f;

    [Header("Severity (relative speed, m/s)")]
    public float bumpRelativeSpeed = 7f;
    public float fatalRelativeSpeed = 13f;
    public float severitySpan = 28f;

    [Header("Feel")]
    public float bumpCooldown = 0.7f;

    CarController car;
    float cooldown;

    void Awake()
    {
        car = GetComponent<CarController>();
    }

    void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.IsCrashed) return;

        if (car == null) car = GetComponent<CarController>();
        if (car == null || !car.PathReady) return;

        if (cooldown > 0f)
        {
            cooldown -= Time.deltaTime;
            return;
        }

        var spawner = TrafficSpawner.Instance;
        if (spawner == null) return;

        var cars = spawner.Cars;
        for (int i = 0; i < cars.Count; i++)
        {
            var traffic = cars[i];
            if (traffic == null || traffic.Crashed) continue;

            float ds = traffic.s - car.DistanceAlongPath;
            float dl = traffic.lateral - car.Lateral;

            if (Mathf.Abs(ds) > hitLength) continue;
            if (Mathf.Abs(dl) > hitWidth) continue;
            if (car.HeightAboveTrack > jumpClearance) continue;

            Hit(gm, traffic, ds, dl);
            return;
        }
    }

    void Hit(GameManager gm, TrafficCar traffic, float ds, float dl)
    {
        float relAlong = Mathf.Abs(car.PathSpeed - traffic.PathSpeed);
        float relLat = Mathf.Abs(car.PathLateralSpeed - traffic.LateralVelocity);
        float rel = Mathf.Sqrt(relAlong * relAlong + relLat * relLat);

        float severity = Mathf.Clamp01(rel / Mathf.Max(1f, severitySpan));
        Vector3 point = (car.transform.position + traffic.transform.position) * 0.5f;

        if (rel >= fatalRelativeSpeed)
        {
            traffic.SetCrashed();
            gm.Crash(point, "TRAFFIC COLLISION", severity);
            cooldown = bumpCooldown;
            return;
        }

        // Non fatal: push the cars apart and lose some speed.
        int pushDir = Mathf.Abs(dl) < 0.25f
            ? (Random.value < 0.5f ? -1 : 1)
            : (dl > 0f ? -1 : 1);

        float lateralPush = pushDir * (1.6f + 4.5f * severity);
        float speedFactor = Mathf.Lerp(0.92f, 0.4f, severity);
        float backPush = -Mathf.Sign(car.PathSpeed) * (0.25f + 0.35f * severity);

        car.ApplyImpact(lateralPush, speedFactor, backPush);
        traffic.Nudge(-pushDir * (0.25f + 0.35f * severity));

        gm.Bump(point, rel >= bumpRelativeSpeed ? "HARD HIT" : "LIGHT BUMP", severity);
        cooldown = bumpCooldown;
    }
}
