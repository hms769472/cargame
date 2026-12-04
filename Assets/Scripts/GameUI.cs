using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds a lightweight uGUI HUD at runtime: score, speed, combo, stunt event
/// text and beat/BPM readout.
/// </summary>
[DisallowMultipleComponent]
public class GameUI : MonoBehaviour
{
    public CarController car;
    public StuntTracker stunts;
    public BeatSync beat;
    public CoinSpawner coins;
    public NitroSystem nitro;
    public ChaseCamera cameraRig;

    Font font;
    Text scoreText;
    Text speedText;
    Text comboText;
    Text eventText;
    Text recoveryText;
    Text beatText;
    Text lightText;
    Text coinsText;
    Text camText;
    Image nitroFill;
    Minimap minimap;

    void Start()
    {
        if (car == null) car = FindAnyObjectByType<CarController>();
        if (coins == null) coins = FindAnyObjectByType<CoinSpawner>();
        if (nitro == null) nitro = FindAnyObjectByType<NitroSystem>();
        if (cameraRig == null) cameraRig = FindAnyObjectByType<ChaseCamera>();
        Build();
        if (car != null) car.Recovered += ShowRecovery;
    }

    void OnDestroy()
    {
        if (car != null) car.Recovered -= ShowRecovery;
    }

    void ShowRecovery(string message)
    {
        if (recoveryText == null) return;
        recoveryText.text = message;
        CancelInvoke(nameof(ClearRecovery));
        Invoke(nameof(ClearRecovery), 1.8f);
    }

    void ClearRecovery()
    {
        if (recoveryText != null) recoveryText.text = "";
    }

    void Build()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Segoe UI", 16);

        var canvasGO = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.transform.SetParent(transform, false);

        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        scoreText = MakeText(canvasGO.transform, "Score", new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(40f, -36f), 64, TextAnchor.UpperLeft, Color.white);

        speedText = MakeText(canvasGO.transform, "Speed", new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(40f, -112f), 40, TextAnchor.UpperLeft, new Color(0.8f, 0.95f, 1f));

        coinsText = MakeText(canvasGO.transform, "Coins", new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-40f, -36f), 56, TextAnchor.UpperRight, new Color(1f, 0.85f, 0.2f));

        nitroFill = MakeBar(canvasGO.transform, "NitroBar", new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(40f, -168f), new Vector2(320f, 24f),
            new Color(0f, 0f, 0f, 0.6f), new Color(0.2f, 0.8f, 1f));

        var nitroLabel = MakeText(canvasGO.transform, "NitroLabel", new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(40f, -196f), 22, TextAnchor.UpperLeft, new Color(0.6f, 0.9f, 1f));
        nitroLabel.text = "NITRO";

        comboText = MakeText(canvasGO.transform, "Combo", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -40f), 48, TextAnchor.UpperCenter, new Color(1f, 0.85f, 0.2f));

        eventText = MakeText(canvasGO.transform, "Event", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -150f), 52, TextAnchor.UpperCenter, new Color(0.3f, 1f, 0.6f));

        recoveryText = MakeText(canvasGO.transform, "Recovery", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 118f), 34, TextAnchor.LowerCenter, new Color(1f, 0.62f, 0.18f));

        beatText = MakeText(canvasGO.transform, "Beat", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 28f), 32, TextAnchor.LowerCenter, Color.white);

        camText = MakeText(canvasGO.transform, "CameraMode", new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-40f, 28f), 28, TextAnchor.LowerRight, new Color(0.75f, 0.9f, 1f));

        lightText = MakeText(canvasGO.transform, "Lights", new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(40f, 28f), 18, TextAnchor.LowerLeft, new Color(1f, 0.82f, 0.45f));
        lightText.rectTransform.sizeDelta = new Vector2(520f, 90f);

        // GPS-style connected-road map on the right (toggle with G or the menu).
        minimap = Minimap.Create(canvasGO.transform, car);
    }

    Image MakeBar(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
        Color background, Color fill)
    {
        var bgGO = new GameObject(name, typeof(RectTransform), typeof(Image));
        bgGO.transform.SetParent(parent, false);

        var rt = bgGO.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        bgGO.GetComponent<Image>().color = background;

        var fillGO = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillGO.transform.SetParent(bgGO.transform, false);

        var frt = fillGO.GetComponent<RectTransform>();
        frt.anchorMin = Vector2.zero;
        frt.anchorMax = Vector2.one;
        frt.offsetMin = new Vector2(2f, 2f);
        frt.offsetMax = new Vector2(-2f, -2f);

        var img = fillGO.GetComponent<Image>();
        img.color = fill;
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Horizontal;
        img.fillOrigin = 0;
        img.fillAmount = 1f;

        return img;
    }

    Text MakeText(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos,
        int size, TextAnchor align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(760, 90);

        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.fontStyle = FontStyle.Bold;
        // Live HUD strings change length constantly; keep every line inside its
        // own box instead of spilling across the screen.
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = Mathf.Max(10, size / 2);
        t.resizeTextMaxSize = size;

        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);

        return t;
    }

    void Update()
    {
        if (car != null)
        {
            string reverse = car.IsReversing ? "   REVERSE" : "";
            speedText.text = "SPEED  " + Mathf.RoundToInt(Mathf.Abs(car.Speed) * 3.6f) + " km/h" + reverse;
            if (GameManager.Instance != null)
                speedText.text += "     " + Mathf.RoundToInt(GameManager.Instance.Distance) + " m";
        }

        if (coins != null)
            coinsText.text = "COINS  " + coins.CoinsCollected;

        if (nitro != null)
        {
            nitroFill.fillAmount = nitro.Nitro01;
            nitroFill.color = nitro.IsBoosting
                ? new Color(1f, 0.55f, 0.1f)
                : new Color(0.2f, 0.8f, 1f);
        }

        if (stunts != null)
        {
            scoreText.text = "SCORE  " + stunts.Score;
            comboText.text = stunts.Combo > 1 ? "x" + stunts.Combo + " COMBO" : "";
            eventText.text = (Time.time - stunts.LastEventTime < 1.2f) ? stunts.LastEvent : "";
        }

        if (cameraRig != null)
            camText.text = "CAM " + (cameraRig.ModeIndex + 1) + "/" + cameraRig.ModeCount +
                " " + cameraRig.ModeName + "   [C/E] NEXT   [V/Q] PREV   [1-6] VIEWS";

        if (car != null && lightText != null)
        {
            string indicator = car.Indicator < 0 ? "LEFT" : car.Indicator > 0 ? "RIGHT" : "OFF";
            string time = DayNightController.Instance != null
                ? DayNightController.Instance.CurrentMode.ToString().ToUpperInvariant()
                : "DAY";
            string head = car.Headlights.ToString().ToUpperInvariant();
            string rear = car.IsReversing ? "REVERSE" : car.IsBraking ? "BRAKE" : "OFF";
            lightText.text = "IND " + indicator + " [Z/X]   HEAD " + head + " [L]\n" +
                             "REAR " + rear + "   TIME " + time + " [T]";
        }

        if (beat != null)
            beatText.text = "BEAT " + beat.Bpm.ToString("F0") +
                " BPM     |     W/S DRIVE   A/D TURN   SPACE JUMP   SHIFT NITRO   Z/X IND   L LIGHTS   T TIME   C CAMERA   G MAP   R RESTART";
        else
            beatText.text = "W/S DRIVE   A/D TURN   SPACE JUMP   SHIFT NITRO   Z/X IND   L LIGHTS   T TIME   C CAMERA   G MAP   R RESTART";
    }
}