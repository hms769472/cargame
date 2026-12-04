using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Right-side GPS minimap. Draws every active road segment of RoadSpawner.Path
/// as one connected ribbon and a live car arrow that always points up, so the
/// road scrolls underneath you exactly like a car-game minimap.
///
/// Built at runtime from GameUI so it needs no scene prefab.
/// </summary>
[DisallowMultipleComponent]
public class Minimap : MonoBehaviour
{
    const string PrefMap = "drive.map.enabled";

    public static Minimap Instance { get; private set; }

    /// <summary>Shared persisted setting (usable before the map component exists).</summary>
    public static bool MapEnabledPref
    {
        get => PlayerPrefs.GetInt(PrefMap, 1) == 1;
        set
        {
            PlayerPrefs.SetInt(PrefMap, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    public bool MapEnabled { get; private set; }

    CarController car;
    GameObject panel;
    Text statusText;
    RoadMapGraphic mapGraphic;

    /// <summary>Builds the map under an existing HUD canvas and returns the live component.</summary>
    public static Minimap Create(Transform canvas, CarController player)
    {
        if (Instance != null) return Instance;

        var go = new GameObject("Minimap", typeof(RectTransform));
        go.transform.SetParent(canvas, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var map = go.AddComponent<Minimap>();
        map.car = player != null ? player : FindAnyObjectByType<CarController>();
        map.Build();
        return map;
    }

    void Awake()
    {
        Instance = this;
        MapEnabled = MapEnabledPref;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Build()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Segoe UI", 16);

        // Top-right, directly under the COINS readout.
        panel = Rect(canvasParent(), "MapPanel", new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-40f, -150f), new Vector2(360f, 400f)).gameObject;
        var bg = panel.AddComponent<Image>();
        bg.color = new Color(0.035f, 0.055f, 0.085f, 0.78f);
        bg.raycastTarget = false;
        var outline = panel.AddComponent<Outline>();
        outline.effectColor = new Color(0.10f, 0.55f, 0.85f, 0.95f);
        outline.effectDistance = new Vector2(2f, -2f);

        MakeText(panel.transform, "Title", "ROAD MAP", font, 20, TextAnchor.MiddleLeft,
            new Color(0.35f, 0.78f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(12f, -3f), new Vector2(220f, 30f));
        statusText = MakeText(panel.transform, "Status", "", font, 17, TextAnchor.MiddleRight,
            new Color(0.65f, 0.82f, 0.95f), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-12f, -3f), new Vector2(150f, 30f));

        // Clipped view that holds the drawn map. Stretch anchors (0,0)-(1,1)
        // are required here; a pinned anchor would collapse the rect to zero.
        var viewGO = new GameObject("MapView", typeof(RectTransform));
        viewGO.transform.SetParent(panel.transform, false);
        var view = viewGO.GetComponent<RectTransform>();
        view.anchorMin = Vector2.zero;
        view.anchorMax = Vector2.one;
        view.offsetMin = new Vector2(8f, 8f);
        view.offsetMax = new Vector2(-8f, -38f);
        var viewBg = view.gameObject.AddComponent<Image>();
        viewBg.color = new Color(0.015f, 0.025f, 0.04f, 0.9f);
        viewBg.raycastTarget = false;
        // No RectMask2D: it clips the road whenever the fitted mesh drifts a
        // pixel past the view rect during fast movement, making roads vanish.
        // The road is fit to the view, so clipping is unnecessary.

        var graphicGO = new GameObject("MapDrawing", typeof(RectTransform), typeof(CanvasRenderer));
        graphicGO.transform.SetParent(view, false);
        var grt = graphicGO.GetComponent<RectTransform>();
        grt.anchorMin = Vector2.zero;
        grt.anchorMax = Vector2.one;
        grt.offsetMin = Vector2.zero;
        grt.offsetMax = Vector2.zero;
        mapGraphic = graphicGO.AddComponent<RoadMapGraphic>();
        mapGraphic.raycastTarget = false;
        mapGraphic.minimap = this;

        ApplyState();
    }

    Transform canvasParent() => transform;

    void Update()
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null) pressed = kb.gKey.wasPressedThisFrame;
#else
        pressed = Input.GetKeyDown(KeyCode.G);
#endif
        if (pressed) SetMapEnabled(!MapEnabled);

        if (statusText != null)
            statusText.text = (MapEnabled ? "ON" : "OFF") + "  [G]";

        // The mesh follows the car every frame.
        if (MapEnabled && mapGraphic != null) mapGraphic.SetVerticesDirty();
    }

    public void SetMapEnabled(bool enabled)
    {
        MapEnabled = enabled;
        MapEnabledPref = enabled;
        ApplyState();
    }

    void ApplyState()
    {
        if (panel != null) panel.SetActive(MapEnabled);
    }

    static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot,
        Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    static Text MakeText(Transform parent, string name, string content, Font font, int size,
        TextAnchor align, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box)
    {
        var rt = Rect(parent, name, anchor, pivot, pos, box);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = content;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = align;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.raycastTarget = false;
        return t;
    }

    internal CarController Player => car;
}

/// <summary>
/// Draws the connected road ribbon and the car arrow in local UI space.
/// </summary>
public class RoadMapGraphic : MaskableGraphic
{
    public Minimap minimap;

    const float SampleStep = 8f;     // road sampling resolution in metres
    const float MapPadding = 16f;    // pixels kept clear around the road network
    const float MinRoadHalfWidth = 2.2f; // keep thin rural roads visible when zoomed out

    static readonly Color ShoulderColor = new Color(0.16f, 0.20f, 0.26f, 0.95f);
    static readonly Color HighwayColor = new Color(0.34f, 0.40f, 0.49f, 1f);
    static readonly Color CountryColor = new Color(0.33f, 0.43f, 0.36f, 1f);
    static readonly Color DashColor = new Color(1f, 0.86f, 0.35f, 0.85f);
    static readonly Color CarOutline = new Color(0.02f, 0.05f, 0.08f, 1f);
    static readonly Color CarColor = new Color(0.25f, 0.92f, 1f, 1f);

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var map = minimap;
        if (map == null) return;
        var car = map.Player;
        var spawner = RoadSpawner.Instance;
        if (car == null || spawner == null) return;
        var path = spawner.Path;
        if (path == null || !path.HasSegments) return;

        Rect r = rectTransform.rect;

        // Fit the ENTIRE active road network (every segment) into the map.
        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        for (int i = 0; i < path.Count; i++)
        {
            var seg = path[i];
            for (int k = 0; k <= 4; k++)
            {
                Vector3 p = seg.WorldPosAt(seg.length * k / 4f);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
        }
        Vector3 carPos = car.transform.position;
        minX = Mathf.Min(minX, carPos.x); maxX = Mathf.Max(maxX, carPos.x);
        minZ = Mathf.Min(minZ, carPos.z); maxZ = Mathf.Max(maxZ, carPos.z);

        float spanX = Mathf.Max(1f, maxX - minX);
        float spanZ = Mathf.Max(1f, maxZ - minZ);
        float scale = Mathf.Min((r.width - MapPadding * 2f) / spanX,
                                (r.height - MapPadding * 2f) / spanZ);
        var origin = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
        var ctr = r.center;

        System.Func<Vector3, Vector2> toMap = p => new Vector2(
            ctr.x + (p.x - origin.x) * scale,
            ctr.y + (p.z - origin.y) * scale);

        DrawRoad(vh, path, spawner, toMap, scale);

        Vector3 fwd = car.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        DrawCar(vh, toMap(carPos), fwd.normalized);
    }

    void DrawRoad(VertexHelper vh, RoadPath path, RoadSpawner spawner,
        System.Func<Vector3, Vector2> toMap, float scale)
    {
        float s0 = path.StartS;
        float s1 = path.EndS;
        if (s1 <= s0) return;

        Sample(path, spawner, s0, out Vector3 pc, out Vector3 pr, out float phw, out _);
        int steps = Mathf.CeilToInt((s1 - s0) / SampleStep);
        Vector2 c0 = toMap(pc);
        Vector2 r0 = new Vector2(pr.x, pr.z).normalized;
        float hw0 = Mathf.Max(MinRoadHalfWidth, phw * scale);

        for (int i = 1; i <= steps; i++)
        {
            float s = Mathf.Min(s0 + i * SampleStep, s1);
            Sample(path, spawner, s, out Vector3 cc, out Vector3 cr, out float chw, out int theme);
            Vector2 c1 = toMap(cc);
            Vector2 r1 = new Vector2(cr.x, cr.z).normalized;
            float hw1 = Mathf.Max(MinRoadHalfWidth, chw * scale);

            Quad(vh, c0 - r0 * (hw0 + 1.6f), c0 + r0 * (hw0 + 1.6f),
                     c1 + r1 * (hw1 + 1.6f), c1 - r1 * (hw1 + 1.6f), ShoulderColor);

            Color road = theme == 0 ? HighwayColor : CountryColor;
            Quad(vh, c0 - r0 * hw0, c0 + r0 * hw0,
                     c1 + r1 * hw1, c1 - r1 * hw1, road);

            if ((Mathf.FloorToInt(s / 24f) & 1) == 0)
                Quad(vh, c0 - r0 * 0.5f, c0 + r0 * 0.5f,
                         c1 + r1 * 0.5f, c1 - r1 * 0.5f, DashColor);

            c0 = c1; r0 = r1; hw0 = hw1;
        }
    }

    static void Sample(RoadPath path, RoadSpawner spawner, float s,
        out Vector3 center, out Vector3 right, out float halfWidth, out int theme)
    {
        path.Evaluate(s, out center, out _, out _, out theme, out _);
        right = path.RightAt(s);
        var themes = spawner.themes;
        halfWidth = themes != null && theme >= 0 && theme < themes.Length
            ? themes[theme].halfWidth
            : 7f;
    }

    void DrawCar(VertexHelper vh, Vector2 c, Vector2 dir)
    {
        Vector2 side = new Vector2(-dir.y, dir.x);
        Vector2 tip = c + dir * 13f;
        Vector2 back = c - dir * 9f;
        Tri(vh, tip, back + side * 8f, back - side * 8f, CarOutline);
        Tri(vh, c + dir * 9f, back + side * 5f, back - side * 5f, CarColor);
    }

    static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
    {
        int i = vh.currentVertCount;
        Vert(vh, a, col); Vert(vh, b, col); Vert(vh, c, col); Vert(vh, d, col);
        vh.AddTriangle(i, i + 1, i + 2);
        vh.AddTriangle(i, i + 2, i + 3);
    }

    static void Tri(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color col)
    {
        int i = vh.currentVertCount;
        Vert(vh, a, col); Vert(vh, b, col); Vert(vh, c, col);
        vh.AddTriangle(i, i + 1, i + 2);
    }

    static void Vert(VertexHelper vh, Vector2 p, Color col)
    {
        var v = UIVertex.simpleVert;
        v.position = new Vector3(p.x, p.y, 0f);
        v.color = col;
        vh.AddVert(v);
    }
}
