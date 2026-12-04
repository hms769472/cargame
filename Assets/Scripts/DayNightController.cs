using UnityEngine;

/// <summary>
/// Player-controlled time of day: DAY, EVENING or NIGHT. Press T to cycle, or
/// use the DRIVE tab in the menu. Roadside lamps and headlights follow the
/// chosen lighting level.
/// </summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public class DayNightController : MonoBehaviour
{
    public enum Mode { Day, Evening, Night }

    const string PrefKey = "drive.timeofday";
    public static DayNightController Instance { get; private set; }

    public Mode CurrentMode { get; private set; } = Mode.Day;

    /// <summary>0 in daylight, ~0.55 in the evening, 1 at night.</summary>
    public float NightFactor => CurrentMode == Mode.Night ? 1f :
                                CurrentMode == Mode.Evening ? 0.55f : 0f;

    public event System.Action<Mode> ModeChanged;

    Light sun;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance == null)
            new GameObject("DayNightController").AddComponent<DayNightController>();
    }

    void Awake()
    {
        Instance = this;
        DontDestroyOnLoad(gameObject);
        // Read before RoadSpawner.Start so the very first road segment already
        // uses the chosen global mode instead of flashing a daylight frame.
        CurrentMode = (Mode)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, 2);
    }

    void Start()
    {
        Apply();
    }

    void Update()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.tKey.wasPressedThisFrame) Cycle();
#else
        if (Input.GetKeyDown(KeyCode.T)) Cycle();
#endif
    }

    public void Cycle() => SetMode((Mode)(((int)CurrentMode + 1) % 3));

    public void SetMode(Mode mode)
    {
        CurrentMode = mode;
        PlayerPrefs.SetInt(PrefKey, (int)mode);
        PlayerPrefs.Save();
        Apply();
        ModeChanged?.Invoke(mode);
    }

    void Apply()
    {
        if (sun == null)
        {
            foreach (var l in FindObjectsByType<Light>())
            {
                if (l.type == LightType.Directional) { sun = l; break; }
            }
        }

        Color sunColor, ambient, fog;
        float intensity, fogDensity;
        Vector3 sunEuler;

        switch (CurrentMode)
        {
            case Mode.Evening:
                sunColor = new Color(1f, 0.58f, 0.30f);
                sunEuler = new Vector3(8f, -35f, 0f);
                intensity = 0.85f;
                ambient = new Color(0.22f, 0.18f, 0.20f);
                fog = new Color(0.52f, 0.32f, 0.30f);
                fogDensity = 0.006f;
                break;
            case Mode.Night:
                sunColor = new Color(0.36f, 0.46f, 0.72f);
                sunEuler = new Vector3(25f, -35f, 0f);
                intensity = 0.12f;
                ambient = new Color(0.045f, 0.06f, 0.11f);
                fog = new Color(0.025f, 0.04f, 0.08f);
                fogDensity = 0.008f;
                break;
            default:
                sunColor = new Color(1f, 0.96f, 0.86f);
                sunEuler = new Vector3(45f, -30f, 0f);
                intensity = 1.5f;
                ambient = new Color(0.42f, 0.50f, 0.60f);
                fog = new Color(0.62f, 0.72f, 0.82f);
                fogDensity = 0.004f;
                break;
        }

        if (sun != null)
        {
            sun.color = sunColor;
            sun.intensity = intensity;
            sun.transform.rotation = Quaternion.Euler(sunEuler);
            sun.shadows = LightShadows.Soft;
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = fogDensity;
        RenderSettings.fogColor = fog;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = ambient;

        var spawner = RoadSpawner.Instance;
        if (spawner != null) spawner.SetNightFactor(NightFactor);

        var car = FindAnyObjectByType<CarController>();
        if (car != null) car.ApplyNightDefault();
    }
}
