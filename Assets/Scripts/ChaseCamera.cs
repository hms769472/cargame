using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Multiple in-game camera views for the car:
///  - Chase: follows behind, swings to the front while reversing.
///  - Cockpit: driver's eye, turns with the steering.
///  - Hood: low bonnet camera.
///  - Side: side tracking shot.
///  - Top: elevated tactical view.
///  - Orbit: slow cinematic orbit.
///
/// C / E = next view, V / Q = previous view, 1-6 = pick a view directly.
/// </summary>
[DisallowMultipleComponent]
public class ChaseCamera : MonoBehaviour
{
    public enum ViewMode { Chase, Cockpit, Hood, Side, Top, Orbit }

    [Header("Target")]
    public Transform target;

    [Header("Views")]
    public ViewMode startMode = ViewMode.Chase;
    [Tooltip("Legacy option: start in cockpit even if startMode says otherwise.")]
    public bool startInCockpit;

    [Header("Chase")]
    public Vector3 offset = new Vector3(0f, 4.6f, -9.5f);
    public float smooth = 0.12f;
    public float lookAhead = 7f;
    public float lookHeight = 1.2f;

    [Header("Reverse")]
    [Tooltip("How quickly the chase camera swings to the front when reversing.")]
    public float reverseBlendSpeed = 2.4f;
    [Tooltip("Distance in front of the car when reversing, relative to the chase distance.")]
    public float reverseDistanceScale = 0.95f;

    [Header("Cockpit")]
    [Tooltip("Driver eye position in the car's local space.")]
    public Vector3 cockpitOffset = new Vector3(-0.32f, 1.25f, 0.15f);
    [Tooltip("Higher = more rigidly attached to the steering.")]
    public float cockpitSharpness = 22f;

    [Header("Auto-fit")]
    [Tooltip("Scale view distances to the current vehicle so buses/trucks stay in frame and the camera never ends up inside the body. Off values reproduce the original authored framing for normal cars.")]
    public bool autoFitToVehicle = true;

    [Header("Shake")]
    public float shakeAmount;
    public float shakeDuration;
    float shakeTime;

    // Model bounds of the current vehicle in target-local space (fallback
    // values reproduce the original authored framing for a normal car).
    bool haveBounds;
    Vector3 bMin = new Vector3(-1.2f, 0f, -2.4f);
    Vector3 bMax = new Vector3(1.2f, 1.7f, 2.4f);

    float Len => Mathf.Max(0.5f, bMax.z - bMin.z);
    float Top => Mathf.Max(0.5f, bMax.y);
    float Rear => Mathf.Max(0f, -bMin.z);
    float Front => Mathf.Max(0f, bMax.z);
    float CenterZ => (bMin.z + bMax.z) * 0.5f;
    float Wid => Mathf.Max(0.5f, bMax.x - bMin.x);
    // 0 for normal cars (authored values), 1 for long buses/coaches.
    float FrontBias => Mathf.Clamp01((Len - 6f) / 6f);

    /// <summary>Re-measure the vehicle; call after the model is swapped.</summary>
    public void RefreshVehicleBounds()
    {
        haveBounds = false;
        if (!autoFitToVehicle || target == null) return;

        bool any = false;
        Bounds w = default;
        // Prefer the vehicle model subtree: the Car root also holds derived
        // decorations (CarLights lamp spheres, effects) whose stale copies
        // would otherwise stretch the box.
        Transform scope = target.Find("VehicleModel");
        if (scope == null) scope = target;
        foreach (var r in scope.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || r is ParticleSystemRenderer) continue;
            if (!any) { w = r.bounds; any = true; } else w.Encapsulate(r.bounds);
        }
        if (!any) return;

        // World bounds -> target-local space (conservative: transform all 8
        // corners so rotation/scale of the model cannot shrink the box).
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        Vector3 c = w.center, e = w.extents;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                c.x + ((i & 1) == 0 ? -e.x : e.x),
                c.y + ((i & 2) == 0 ? -e.y : e.y),
                c.z + ((i & 4) == 0 ? -e.z : e.z));
            var local = target.InverseTransformPoint(corner);
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }
        bMin = min;
        bMax = max;
        haveBounds = true;
    }

    Vector3 velocity;
    Vector3 basePosition;
    bool initialized;
    float reverseBlend;
    CarController car;

    bool cKeyHeld;
    bool vKeyHeld;
    bool qKeyHeld;
    bool eKeyHeld;
    int numberKeyHeld;

    Renderer[] carRenderers;
    bool[] carRendererStates;

    public ViewMode Mode { get; private set; } = ViewMode.Chase;
    public int ModeIndex => (int)Mode;
    public int ModeCount => System.Enum.GetValues(typeof(ViewMode)).Length;
    public bool IsCockpit => Mode == ViewMode.Cockpit;

    public string ModeName
    {
        get
        {
            switch (Mode)
            {
                case ViewMode.Cockpit: return "COCKPIT";
                case ViewMode.Hood: return "HOOD";
                case ViewMode.Side: return "SIDE";
                case ViewMode.Top: return "TOP";
                case ViewMode.Orbit: return "ORBIT";
                default: return "CHASE";
            }
        }
    }

    bool HidesCar => Mode == ViewMode.Cockpit;
    static bool HidesCarIn(ViewMode mode) => mode == ViewMode.Cockpit;

    public void Shake(float amount, float duration)
    {
        shakeAmount = Mathf.Max(shakeAmount, amount);
        shakeDuration = Mathf.Max(shakeDuration, duration);
        shakeTime = Mathf.Max(shakeTime, duration);
    }

    void Awake()
    {
        Mode = startInCockpit ? ViewMode.Cockpit : startMode;
        CacheCarRenderers();
        ApplyCarVisibility();
    }

    void Start()
    {
        if (target != null) car = target.GetComponent<CarController>();

        // Some car effects are created in other components' Start, so refresh
        // the renderer list after all Awake calls are done. Never re-cache while
        // the car is hidden for cockpit: those flags are overridden, not real.
        if (!HidesCar)
        {
            CacheCarRenderers();
            ApplyCarVisibility();
        }
        RefreshVehicleBounds();

        basePosition = transform.position;
        initialized = true;
    }

    void CacheCarRenderers()
    {
        if (target == null)
        {
            carRenderers = null;
            carRendererStates = null;
            return;
        }

        var found = target.GetComponentsInChildren<Renderer>(true);
        carRenderers = new Renderer[found.Length];
        carRendererStates = new bool[found.Length];
        for (int i = 0; i < found.Length; i++)
        {
            carRenderers[i] = found[i];
            carRendererStates[i] = found[i] != null && found[i].enabled;
        }
    }

    void ApplyCarVisibility()
    {
        if (carRenderers == null) return;

        for (int i = 0; i < carRenderers.Length; i++)
            if (carRenderers[i] != null)
                carRenderers[i].enabled = !HidesCar && carRendererStates[i];
    }

    // ------------------------------------------------------------- public API

    public void SetMode(ViewMode next)
    {
        if (Mode == next) return;

        bool wasHidden = HidesCar;
        if (!wasHidden && HidesCarIn(next)) CacheCarRenderers();

        Mode = next;
        ApplyCarVisibility();

        if (wasHidden && !HidesCar)
        {
            // Renderers created while hidden may be missing from the cached list.
            CacheCarRenderers();
            ApplyCarVisibility();
        }

        velocity = Vector3.zero;
        basePosition = transform.position;
        reverseBlend = 0f;
        initialized = true;
    }

    public void SetMode(int index)
    {
        int count = Mathf.Max(1, ModeCount);
        int i = ((index % count) + count) % count;
        SetMode((ViewMode)i);
    }

    public void CycleView(int direction = 1) => SetMode(ModeIndex + (direction < 0 ? -1 : 1));

    public void ToggleView() => CycleView(1);

    public void SetCockpit(bool value) => SetMode(value ? ViewMode.Cockpit : ViewMode.Chase);

    /// <summary>Call after the vehicle model is swapped or recoloured.</summary>
    public void RefreshCarRenderers()
    {
        CacheCarRenderers();
        ApplyCarVisibility();
        RefreshVehicleBounds();
    }

    // ------------------------------------------------------------------ input

    void Update()
    {
        bool c = false, v = false, q = false, e = false;
        int number = 0;

#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            c = kb.cKey.isPressed;
            v = kb.vKey.isPressed;
            q = kb.qKey.isPressed;
            e = kb.eKey.isPressed;

            if (kb.digit1Key.isPressed) number = 1;
            else if (kb.digit2Key.isPressed) number = 2;
            else if (kb.digit3Key.isPressed) number = 3;
            else if (kb.digit4Key.isPressed) number = 4;
            else if (kb.digit5Key.isPressed) number = 5;
            else if (kb.digit6Key.isPressed) number = 6;
        }
#else
        c = Input.GetKey(KeyCode.C);
        v = Input.GetKey(KeyCode.V);
        q = Input.GetKey(KeyCode.Q);
        e = Input.GetKey(KeyCode.E);

        if (Input.GetKey(KeyCode.Alpha1)) number = 1;
        else if (Input.GetKey(KeyCode.Alpha2)) number = 2;
        else if (Input.GetKey(KeyCode.Alpha3)) number = 3;
        else if (Input.GetKey(KeyCode.Alpha4)) number = 4;
        else if (Input.GetKey(KeyCode.Alpha5)) number = 5;
        else if (Input.GetKey(KeyCode.Alpha6)) number = 6;
#endif

        // Latch isPressed so a short simulated/real tap is never missed.
        if (c && !cKeyHeld) CycleView(1);
        if (e && !eKeyHeld) CycleView(1);
        if (v && !vKeyHeld) CycleView(-1);
        if (q && !qKeyHeld) CycleView(-1);
        if (number > 0 && number != numberKeyHeld) SetMode(number - 1);

        cKeyHeld = c;
        eKeyHeld = e;
        vKeyHeld = v;
        qKeyHeld = q;
        numberKeyHeld = number;
    }

    // ---------------------------------------------------------------- camera

    void LateUpdate()
    {
        if (target == null) return;

        if (car == null) car = target.GetComponent<CarController>();
        if (!haveBounds) RefreshVehicleBounds();
        if (!initialized)
        {
            basePosition = transform.position;
            initialized = true;
        }

        switch (Mode)
        {
            case ViewMode.Cockpit: UpdateCockpit(); return;
            case ViewMode.Hood: UpdateHood(); return;
            case ViewMode.Side: UpdateSide(); return;
            case ViewMode.Top: UpdateTop(); return;
            case ViewMode.Orbit: UpdateOrbit(); return;
            default: UpdateChase(); return;
        }
    }

    void UpdateChase()
    {
        float wantReverse = car != null && car.IsReversing ? 1f : 0f;
        reverseBlend = Mathf.MoveTowards(reverseBlend, wantReverse,
            Time.unscaledDeltaTime * reverseBlendSpeed);

        Quaternion yawRot = Quaternion.Euler(0f, target.eulerAngles.y, 0f);

        // Stay at least clear of the rear bumper and roof: authored values for
        // normal cars, pushed back/up for buses and trucks.
        float back = Mathf.Max(Mathf.Abs(offset.z), Rear + 4f);
        float z = Mathf.Lerp(-back, back * reverseDistanceScale, reverseBlend);
        float y = Mathf.Max(offset.y, Top + 2.2f) * Mathf.Lerp(1f, 0.8f, reverseBlend);
        Vector3 off = new Vector3(offset.x, y, z);

        Vector3 desired = target.position + yawRot * off;
        float fwd = Mathf.Max(lookAhead, Len * 0.5f);
        float ahead = Mathf.Lerp(fwd, -fwd * 0.8f, reverseBlend);
        float lookY = Mathf.Max(lookHeight, Top * 0.55f);
        Vector3 lookAt = target.position + yawRot * Vector3.forward * ahead + Vector3.up * lookY;

        MoveTo(desired, lookAt, smooth, 8f);
    }

    void UpdateCockpit()
    {
        // Driver eye: authored for normal cars; for buses/coaches the driver
        // sits up high and near the front, not in the middle of the body.
        Vector3 eye = cockpitOffset;
        eye.x = cockpitOffset.x * Mathf.Clamp(Wid / 2.4f, 0.85f, 2f);
        eye.y = Mathf.Max(cockpitOffset.y, Top * 0.72f);
        eye.z = Mathf.Lerp(cockpitOffset.z, Front - 0.5f, FrontBias);

        Vector3 pos = target.TransformPoint(eye);
        transform.position = pos + ShakeOffset(0.25f);

        Quaternion look = Quaternion.LookRotation(target.forward, target.up);
        float t = 1f - Mathf.Exp(-Mathf.Max(1f, cockpitSharpness) * Time.unscaledDeltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, t);
    }

    void UpdateHood()
    {
        // Place camera near the front/windshield area based on actual bounds.
        float bias = FrontBias > 0.05f ? FrontBias : 0f;
        float z = bias > 0f
            ? Mathf.Clamp(Front - Mathf.Lerp(0.6f, 1.4f, bias), 1.8f, Front + 0.2f)
            : 2.05f;
        float y = Mathf.Max(1.32f, Mathf.Lerp(1.32f, Top * 0.78f, bias));
        float x = -0.12f * Mathf.Clamp(Wid / 2.4f, 0.85f, 2f);

        Vector3 eye = target.TransformPoint(new Vector3(x, y, z));
        Vector3 lookAt = target.position + target.forward * 22f + Vector3.up * Mathf.Max(1.2f, Top * 0.35f);
        MoveTo(eye, lookAt, 0.035f, 16f);
    }

    void UpdateSide()
    {
        Quaternion yawRot = Quaternion.Euler(0f, target.eulerAngles.y, 0f);

        // Far enough away that the whole vehicle fits horizontally.
        float dist = Mathf.Max(8.5f, Len * 0.78f);
        float y = Mathf.Max(3.4f, Top + 1f);
        // Look at the vehicle's centre for long vehicles, ahead of it for cars.
        float lookZ = Mathf.Lerp(2f, CenterZ, FrontBias);
        float lookY = Mathf.Max(1.2f, Top * 0.5f);

        Vector3 desired = target.position + yawRot * new Vector3(dist, y, 0f);
        Vector3 lookAt = target.position + yawRot * Vector3.forward * lookZ + Vector3.up * lookY;
        MoveTo(desired, lookAt, 0.22f, 7f);
    }

    void UpdateTop()
    {
        Quaternion yawRot = Quaternion.Euler(0f, target.eulerAngles.y, 0f);

        float y = Mathf.Max(18f, Rear + Front + 6f);
        float camZ = -Mathf.Max(6f, Rear * 0.6f);
        // Aim near the vehicle, not 10 m past it: at the original aim point the
        // car's rear half fell below the bottom of the frustum on car-sized
        // vehicles. Long vehicles look at their own centre instead.
        float lookZ = Mathf.Lerp(2f, CenterZ, FrontBias);
        float lookY = Mathf.Max(0.5f, Top * 0.35f);

        Vector3 desired = target.position + yawRot * new Vector3(0f, y, camZ);
        Vector3 lookAt = target.position + yawRot * Vector3.forward * lookZ + Vector3.up * lookY;
        MoveTo(desired, lookAt, 0.3f, 6f);
    }

    void UpdateOrbit()
    {
        Quaternion yawRot = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
        float angle = Time.unscaledTime * 18f * Mathf.Deg2Rad;
        float size = Mathf.Max(Rear + Front, 4f);

        float baseRadius = Mathf.Clamp(size * 0.75f, 6.5f, 12f);
        float y = Mathf.Max(5.5f, Top + 2.5f);
        float lookY = Mathf.Max(1.0f, Top * 0.45f);
        float lookZ = Mathf.Lerp(0.5f, CenterZ * 0.4f, FrontBias);
        Vector3 lookAt = target.position + yawRot * Vector3.forward * lookZ + Vector3.up * lookY;

        // Adapt to narrow roads/forests: probe clearance in the desired direction.
        Vector3 dir = (yawRot * new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle))).normalized;
        float clearance = Clearance(lookAt + Vector3.up * 0.5f, dir, baseRadius + 1f);
        float radius = Mathf.Clamp(clearance * 0.82f, Mathf.Max(3.8f, size * 0.45f), baseRadius);

        // On very tight clearance, go higher so the car stays visible over obstacles.
        float tight = Mathf.InverseLerp(baseRadius, 4.5f, radius);
        float camY = Mathf.Lerp(y, Mathf.Max(y, Top + 5.5f), tight * 0.7f);

        Vector3 desired = lookAt + dir * radius + Vector3.up * (camY - lookY);
        MoveTo(desired, lookAt, 0.14f, 8f);
    }

    float Clearance(Vector3 origin, Vector3 dir, float maxDist)
    {
        if (dir.sqrMagnitude < 0.0001f) return maxDist;
        dir.Normalize();
        float min = maxDist;
        // a few rays at different heights to catch trees/walls
        Vector3[] origins = {
            origin,
            origin + Vector3.up * 1.2f,
            origin + Vector3.up * 2.2f
        };
        for (int i = 0; i < origins.Length; i++)
        {
            if (Physics.SphereCast(origins[i], 0.35f, dir, out var hit, maxDist, ~0, QueryTriggerInteraction.Ignore))
            {
                if (target != null && hit.transform.IsChildOf(target)) continue;
                // ignore road/ground-ish hits below look point
                if (hit.normal.y > 0.8f && hit.point.y < origin.y - 0.5f) continue;
                min = Mathf.Min(min, hit.distance);
            }
        }
        return min;
    }

    void MoveTo(Vector3 desired, Vector3 lookAt, float smoothTime, float turnSharpness)
    {
        desired = PullIn(lookAt, desired, 0.35f);

        // Snap when first initializing or when teleported far away (e.g. track start).
        if (!initialized || (basePosition - desired).sqrMagnitude > 2500f)
        {
            basePosition = desired;
            velocity = Vector3.zero;
            initialized = true;
        }
        else
        {
            basePosition = Vector3.SmoothDamp(basePosition, desired, ref velocity,
                Mathf.Max(0.001f, smoothTime));
        }

        Vector3 finalPos = basePosition + ShakeOffset(1f);
        // Safety: if something ended up between car and camera, pull camera in front of it.
        finalPos = PullIn(lookAt, finalPos, 0.25f);
        transform.position = finalPos;

        Vector3 lookDir = lookAt - transform.position;
        if (lookDir.sqrMagnitude < 0.0001f) lookDir = target != null ? target.forward : Vector3.forward;
        Quaternion rot = Quaternion.LookRotation(lookDir, Vector3.up);
        float t = 1f - Mathf.Exp(-Mathf.Max(1f, turnSharpness) * Time.unscaledDeltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, rot, t);
    }

    Vector3 PullIn(Vector3 from, Vector3 desired, float radius)
    {
        Vector3 dir = desired - from;
        float dist = dir.magnitude;
        if (dist < 0.05f) return desired;
        dir /= dist;
        if (Physics.SphereCast(from, radius, dir, out var hit, dist, ~0, QueryTriggerInteraction.Ignore))
        {
            // Don't pull in because of the target vehicle itself
            if (target != null && hit.transform.IsChildOf(target)) return desired;
            return from + dir * Mathf.Max(0.5f, hit.distance - 0.15f);
        }
        return desired;
    }

    Vector3 ShakeOffset(float scale)
    {
        if (shakeTime <= 0f) return Vector3.zero;

        shakeTime -= Time.unscaledDeltaTime;
        float falloff = Mathf.Clamp01(shakeTime / Mathf.Max(0.01f, shakeDuration));
        float a = shakeAmount * falloff * scale;

        return new Vector3(
            (Mathf.PerlinNoise(Time.unscaledTime * 38f, 0f) - 0.5f) * 2f * a,
            (Mathf.PerlinNoise(0f, Time.unscaledTime * 38f) - 0.5f) * 2f * a,
            0f);
    }
}
