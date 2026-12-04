using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds and shows the crash / game-over screen: dark overlay, cause, run
/// stats and a Restart button. Uses unscaled time so it works while the game
/// is paused (timeScale = 0).
/// </summary>
[DisallowMultipleComponent]
public class GameOverUI : MonoBehaviour
{
    GameManager gameManager;
    Font font;

    GameObject panel;
    CanvasGroup group;
    Text title;
    Text stats;
    Button restartButton;

    void Start()
    {
        if (gameManager == null) gameManager = GameManager.Instance;
        Build();

        if (panel != null && (gameManager == null || !gameManager.IsCrashed))
            panel.SetActive(false);
    }

    void Build()
    {
        if (panel != null) return;

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Segoe UI", 16);

        var canvasGO = new GameObject("GameOverCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.transform.SetParent(transform, false);

        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        panel.transform.SetParent(canvasGO.transform, false);

        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var bg = panel.GetComponent<Image>();
        bg.color = new Color(0.02f, 0.02f, 0.04f, 0.84f);

        group = panel.GetComponent<CanvasGroup>();

        title = MakeText(panel.transform, "CRASHED", 96, new Color(1f, 0.25f, 0.2f), new Vector2(0f, 150f));
        stats = MakeText(panel.transform, "", 40, Color.white, new Vector2(0f, 20f));
        MakeButton(panel.transform, "RESTART", new Vector2(0f, -150f), Restart);
        MakeText(panel.transform, "Press R to restart", 28, new Color(0.7f, 0.8f, 0.9f), new Vector2(0f, -250f));
    }

    Text MakeText(Transform parent, string content, int size, Color color, Vector2 pos)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(1200, 120);

        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = color;
        t.fontStyle = FontStyle.Bold;
        t.text = content;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = Mathf.Max(10, size / 2);
        t.resizeTextMaxSize = size;

        var outline = go.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(3f, -3f);

        return t;
    }

    void MakeButton(Transform parent, string label, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("RestartButton", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(340, 90);

        var img = go.GetComponent<Image>();
        img.color = new Color(0.1f, 0.55f, 1f, 1f);

        restartButton = go.GetComponent<Button>();
        restartButton.onClick.AddListener(onClick);

        var labelText = MakeText(go.transform, label, 40, Color.white, Vector2.zero);
        labelText.rectTransform.anchorMin = Vector2.zero;
        labelText.rectTransform.anchorMax = Vector2.one;
        labelText.rectTransform.offsetMin = Vector2.zero;
        labelText.rectTransform.offsetMax = Vector2.zero;
    }

    public bool IsShowing => panel != null && panel.activeSelf;

    public void Show(GameManager.GameOverData data)
    {
        if (panel == null) Build();

        panel.SetActive(true);
        if (group != null) group.alpha = 0f;

        title.text = data.cause.ToUpperInvariant();
        stats.text =
            "SCORE    " + data.score + "\n" +
            "COINS    " + data.coins + "\n" +
            "DISTANCE    " + data.distance.ToString("F0") + " m\n" +
            "TOP SPEED    " + data.topSpeedKmh.ToString("F0") + " km/h";
    }

    void Update()
    {
        if (panel == null || !panel.activeSelf) return;

        if (group != null && group.alpha < 1f)
            group.alpha = Mathf.MoveTowards(group.alpha, 1f, Time.unscaledDeltaTime * 3.5f);
    }

    void Restart()
    {
        if (gameManager == null) gameManager = GameManager.Instance;
        if (gameManager != null) gameManager.Restart();
    }
}