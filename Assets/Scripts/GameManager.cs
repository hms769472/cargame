using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Owns the game state (Playing / Crashed), the crash sequence (slow motion,
/// effects, game-over UI) and restart. Also exposes run stats for the HUD and
/// the game-over screen.
/// </summary>
[DisallowMultipleComponent]
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public enum State { Playing, Crashed }
    public State CurrentState { get; private set; } = State.Playing;
    public bool IsCrashed => CurrentState == State.Crashed;

    [Header("References (auto-found / auto-created)")]
    public CarController car;
    public TrafficSpawner traffic;
    public StuntTracker stunts;
    public CoinSpawner coins;
    public CrashFX crashFX;
    public GameOverUI gameOverUI;

    [Header("Crash sequence")]
    public float slowMotionScale = 0.35f;
    public float slowMotionSeconds = 1.1f;

    bool restarting;
    float topSpeed;

    public float Distance => car != null ? Mathf.Max(0f, car.Distance) : 0f;
    public float TopSpeedKmh => topSpeed * 3.6f;
    public int Score => stunts != null ? stunts.Score : 0;
    public int Coins => coins != null ? coins.CoinsCollected : 0;
    public string LastCrashCause { get; private set; } = "";
    public string LastBumpCause { get; private set; } = "";
    public float LastBumpTime { get; private set; } = -99f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Time.timeScale = 1f;
    }

    void Start()
    {
        if (car == null) car = FindAnyObjectByType<CarController>();
        if (traffic == null) traffic = FindAnyObjectByType<TrafficSpawner>();
        if (stunts == null) stunts = FindAnyObjectByType<StuntTracker>();
        if (coins == null) coins = FindAnyObjectByType<CoinSpawner>();

        if (crashFX == null) crashFX = FindAnyObjectByType<CrashFX>();
        if (crashFX == null)
        {
            var fxGO = new GameObject("CrashFX");
            fxGO.transform.SetParent(transform, false);
            crashFX = fxGO.AddComponent<CrashFX>();
        }

        if (gameOverUI == null) gameOverUI = FindAnyObjectByType<GameOverUI>();
        if (gameOverUI == null)
        {
            var uiGO = new GameObject("GameOverUI");
            uiGO.transform.SetParent(transform, false);
            gameOverUI = uiGO.AddComponent<GameOverUI>();
        }

        if (car != null)
        {
            if (car.GetComponent<PlayerCrashHandler>() == null)
                car.gameObject.AddComponent<PlayerCrashHandler>();
        }
    }

    void Update()
    {
        if (car != null)
            topSpeed = Mathf.Max(topSpeed, Mathf.Abs(car.Speed));

        if (IsCrashed && !restarting && RestartPressed())
            Restart();
    }

    public void Crash(Vector3 point, string cause) => Crash(point, cause, 1f);

    public void Crash(Vector3 point, string cause, float severity)
    {
        if (IsCrashed) return;
        CurrentState = State.Crashed;
        LastCrashCause = cause;
        Debug.Log("[GameManager] Crash: " + cause + " severity=" + severity.ToString("F2"));

        if (car != null)
        {
            car.SetControlEnabled(false);
            car.SetNitro(false, 0f);

            var nitro = car.GetComponent<NitroSystem>();
            if (nitro != null) nitro.enabled = false;
        }

        if (traffic != null) traffic.OnPlayerCrashed();

        if (crashFX != null) crashFX.Play(point, severity);
        else Debug.Log("[GameManager] Crash: " + cause);

        if (gameOverUI != null)
            gameOverUI.Show(GameOverData.From(this, cause));

        StartCoroutine(CrashRoutine());
    }

    /// <summary>A light / hard contact that does not end the run.</summary>
    public void Bump(Vector3 point, string cause, float severity)
    {
        if (IsCrashed) return;
        LastBumpCause = cause;
        LastBumpTime = Time.time;

        if (crashFX != null) crashFX.Bump(point, severity);
    }

    System.Collections.IEnumerator CrashRoutine()
    {
        Time.timeScale = slowMotionScale;
        yield return new WaitForSecondsRealtime(slowMotionSeconds);
        Time.timeScale = 0f;
    }

    public void NearMiss()
    {
        if (IsCrashed) return;
        if (stunts != null) stunts.AddNearMiss(50);
    }

    public void Restart()
    {
        if (restarting) return;
        restarting = true;
        Time.timeScale = 1f;

        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
        else SceneManager.LoadScene(scene.name);
    }

    bool RestartPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        return kb != null && kb.rKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.R);
#endif
    }

    public struct GameOverData
    {
        public int score;
        public int coins;
        public float distance;
        public float topSpeedKmh;
        public string cause;

        public static GameOverData From(GameManager g, string cause)
        {
            return new GameOverData
            {
                score = g.Score,
                coins = g.Coins,
                distance = g.Distance,
                topSpeedKmh = g.TopSpeedKmh,
                cause = string.IsNullOrEmpty(cause) ? "CRASHED" : cause
            };
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Time.timeScale = 1f;
    }
}

/// <summary>
/// Creates the GameManager at runtime if the scene does not already contain one.
/// This keeps the game playable even before the Editor auto-setup has run.
/// </summary>
public static class GameBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void EnsureGameManager()
    {
        if (GameManager.Instance == null)
        {
            var go = new GameObject("GameManager");
            go.AddComponent<GameManager>();
        }
    }
}