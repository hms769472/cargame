using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using System.Collections.Generic;

/// <summary>
/// Racing game garage/menu script with auto-fixing for UI and 3D model issues.
/// </summary>
public class OptionsMenu : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void EnsureOptionsMenu()
    {
        if (FindAnyObjectByType<OptionsMenu>() == null)
        {
            var go = new GameObject("OptionsMenu");
            go.AddComponent<OptionsMenu>();
            Debug.Log("[OptionsMenu] Auto-created OptionsMenu GameObject in scene");
        }
    }

    // ------------------------------------------------------------------ references

    Font font;
    GameObject panel;
    Text summaryText;

    GameObject[] tabs = new GameObject[5];
    Image[] tabImages = new Image[5];
    GameObject[] sections = new GameObject[5];

    ScrollRect vehicleScroll;
    ScrollRect songScroll;
    InputField searchInput;
    InputField bpmInput;
    Button[] trackButtons;

    Text songStatus;
    Text trafficInfo;
    Text beatStatus;
    Toggle trafficToggle;
    Toggle beatToggle;
    Toggle mapToggle;
    Toggle coinToggle;
    Text mapStatus;

    Text indicatorStatus;
    Text rearLightStatus;
    Image[] indicatorButtonImages = new Image[3];
    Image[] headlightButtonImages = new Image[3];
    Image[] timeButtonImages = new Image[3];

    Image ColorPreview;
    Slider rSlider, gSlider, bSlider;
    bool updatingColor;

    VehicleCustomizer customizer;
    VehicleCatalog catalog;
    CarController car;
    TrafficSpawner traffic;
    LocalMusicLibrary music;
    BeatSync beat;
    Minimap minimap;
    ProceduralMusic procedural;

    int activeTab;
    bool menuOpen;
    bool beatEnabled = true;
    float timeScaleBeforeOpen = 1f;
    Color chosenColor = new Color(0.10f, 0.62f, 1f, 1f);
    float garageFixTimer = 0f;
    bool garageFixActive = false;
    bool debugRaycastDone = false;

    static readonly Color Accent = new Color(0.10f, 0.68f, 1f, 1f);
    static readonly Color Accent2 = new Color(1f, 0.42f, 0.10f, 1f);
    static readonly Color Muted = new Color(0.055f, 0.068f, 0.10f, 1f);
    static readonly Color MutedText = new Color(0.62f, 0.70f, 0.82f, 1f);
    static readonly Color Card = new Color(0.055f, 0.068f, 0.10f, 1f);
    static readonly Color Line = new Color(0.16f, 0.21f, 0.30f, 1f);

    static readonly Color[] Presets =
    {
        new Color(0.10f, 0.62f, 1f),  new Color(0.96f, 0.20f, 0.16f),
        new Color(0.12f, 0.86f, 0.42f), new Color(1f, 0.78f, 0.10f),
        new Color(0.72f, 0.28f, 1f),  new Color(1f, 0.44f, 0.10f),
        new Color(0.92f, 0.93f, 0.96f), new Color(0.06f, 0.08f, 0.12f)
    };

    public bool IsOpen => menuOpen;
    public bool BeatEnabled => beatEnabled;

    // ------------------------------------------------------------------ open / close

    public void Open()
    {
        if (panel == null) Build();
        if (panel == null) return;
        FindReferences();

        menuOpen = true;
        timeScaleBeforeOpen = Time.timeScale;
        Time.timeScale = 0f;
        panel.SetActive(true);
        garageFixActive = true;
        garageFixTimer = 2f;
        debugRaycastDone = false;

        if (trackButtons != null && trackButtons.Length > 0)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null) es.SetSelectedGameObject(trackButtons[0].gameObject);

            for (int i = 0; i < trackButtons.Length; i++)
            {
                int idx = i;
                trackButtons[i].onClick.AddListener(() => SelectTrack(idx));
            }
        }

        if (customizer != null) chosenColor = customizer.Color;

        ApplyBeatState();

        if (trafficToggle != null && traffic != null)
        {
            trafficToggle.SetIsOnWithoutNotify(traffic.trafficEnabled);
            SetToggleVisual(trafficToggle, traffic.trafficEnabled);
        }
        if (mapToggle != null)
        {
            bool mapOn = Minimap.MapEnabledPref;
            mapToggle.SetIsOnWithoutNotify(mapOn);
            SetToggleVisual(mapToggle, mapOn);
        }
        if (coinToggle != null)
        {
            bool coinOn = CoinSpawner.CoinSoundEnabled;
            coinToggle.SetIsOnWithoutNotify(coinOn);
            SetToggleVisual(coinToggle, coinOn);
        }
        RefreshDriveUI();

        SetTab(activeTab);
        RefreshVehicles();
        RefreshTracks();
        RefreshSongs();
        RefreshColorUI();
    }

    public void Close()
    {
        Debug.Log("[OptionsMenu] START DRIVE clicked - Closing garage menu");
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(null);

        if (panel != null) panel.SetActive(false);
        menuOpen = false;

        // Restore track visuals when leaving garage
        RestoreTrackVisuals();

        bool crashed = GameManager.Instance != null && GameManager.Instance.IsCrashed;
        Time.timeScale = crashed ? 0f : Mathf.Max(0.01f, timeScaleBeforeOpen);
        Debug.Log("[OptionsMenu] Garage menu closed. timeScale=" + Time.timeScale);
    }

    void HideTrackVisualsIfOpen()
    {
        if (!menuOpen) return;
        var spawner = FindAnyObjectByType<RoadSpawner>();
        if (spawner != null)
        {
            var rs = spawner.GetComponentsInChildren<Renderer>(true);
            foreach (var r in rs) if (r.enabled) r.enabled = false;
        }
        var allGOs = FindObjectsByType<GameObject>(FindObjectsInactive.Exclude);
        foreach (var go in allGOs)
        {
            string n = go.name;
            bool isTrackModel =
                n == "TrackWorld" || n == "EndlessRoad" || n == "Road450M" || n == "Road1800m" || n == "Tahiti" ||
                n.StartsWith("Road_") || n.StartsWith("TrackRoad_") || n.StartsWith("Connector_") || n.StartsWith("Transition_") || n.StartsWith("GrassShoulders") ||
                n.EndsWith("(Clone)") && (n.Contains("Road") || n.Contains("Tahiti"));
            if (!isTrackModel) continue;
            bool underCanvas = false;
            Transform pt = go.transform;
            while (pt != null) { if (pt.GetComponent<Canvas>() != null) { underCanvas = true; break; } pt = pt.parent; }
            if (underCanvas) continue;
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers) if (r.enabled) r.enabled = false;
        }
    }

    void RestoreTrackVisuals()
    {
        int restored = 0;
        var trackModelNames = new[] { "EndlessRoad", "Road450M", "Road1800m", "Tahiti", "TrackWorld" };
        var allGOs = FindObjectsByType<GameObject>(FindObjectsInactive.Include);
        foreach (var go in allGOs)
        {
            bool isTrackModel = false;
            for (int i = 0; i < trackModelNames.Length; i++)
            {
                if (go.name == trackModelNames[i]) { isTrackModel = true; break; }
                if (go.name.EndsWith("(Clone)"))
                {
                    string baseName = go.name.Replace("(Clone)", "");
                    if (baseName == trackModelNames[i]) { isTrackModel = true; break; }
                }
            }
            if (!isTrackModel)
            {
                string n = go.name;
                if (n.StartsWith("Road_") || n.StartsWith("TrackRoad_") || n.StartsWith("Connector_") || n.StartsWith("Transition_") || n.StartsWith("GrassShoulders") || n.StartsWith("LampPost") || n.StartsWith("LampBulb"))
                    isTrackModel = true;
            }
            if (!isTrackModel) continue;
            bool underCanvas = false;
            Transform pt = go.transform;
            while (pt != null) { if (pt.GetComponent<Canvas>() != null) { underCanvas = true; break; } pt = pt.parent; }
            if (underCanvas) continue;
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers) { if (!r.enabled) { r.enabled = true; restored++; } }
        }

        var spawner = FindAnyObjectByType<RoadSpawner>();
        if (spawner != null)
        {
            var rs = spawner.GetComponentsInChildren<Renderer>(true);
            foreach (var r in rs) { if (!r.enabled) { r.enabled = true; restored++; } }
        }
        if (restored > 0) Debug.Log("[OptionsMenu] Restored " + restored + " track renderer(s) after closing garage");
    }

    void OnDestroy()
    {
        if (menuOpen) Time.timeScale = 1f;
    }

    void Update()
    {
        // Run garage fixes on unscaled time (Invoke doesn't run when timeScale=0)
        if (garageFixActive)
        {
            garageFixTimer -= Time.unscaledDeltaTime;
            ApplyGarageUIFixes();
            if (garageFixTimer <= 0f)
            {
                garageFixActive = false;
                Debug.Log("[OptionsMenu] Stopped repeated garage UI fixes");
            }
        }
        else if (menuOpen)
        {
            // Keep hiding late-spawned track visuals while garage stays open
            HideTrackVisualsIfOpen();
        }
        if (menuOpen && !garageFixActive && !debugRaycastDone)
        {
            debugRaycastDone = true;
            DebugRaycastTest();
        }

        if (MenuPressed())
        {
            if (menuOpen) Close();
            else if (GameManager.Instance == null || !GameManager.Instance.IsCrashed) Open();
        }

        // Keyboard fallback: start drive even if pointer click is blocked
        if (menuOpen && StartDrivePressed())
        {
            Close();
            return;
        }

        if (!menuOpen) return;

        if (songStatus != null)
        {
            string bpm = beat != null ? beat.Bpm.ToString("F0") : "120";
            if (!beatEnabled)
                songStatus.text = "BEAT MUTED · TURN IT ON TO HEAR MUSIC";
            else if (music != null && music.IsPlayingLocal)
                songStatus.text = "NOW PLAYING · " + music.CurrentName + " · BPM " + bpm;
            else
                songStatus.text = "BUILT-IN BEAT · BPM " + bpm;
        }

        if (trafficInfo != null && traffic != null)
            trafficInfo.text = traffic.trafficEnabled
                ? "TRAFFIC ON\\nCars stream ahead and behind you."
                : "TRAFFIC OFF\\nThe road is clear for practice.";

        if (mapToggle != null)
        {
            bool mapOn = Minimap.MapEnabledPref;
            if (mapToggle.isOn != mapOn)
            {
                mapToggle.SetIsOnWithoutNotify(mapOn);
                SetToggleVisual(mapToggle, mapOn);
            }
        }

        RefreshDriveUI();
        RefreshSummary();
    }

    // ------------------------------------------------------------------ menu input

    bool StartDrivePressed()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        var selected = es != null ? es.currentSelectedGameObject : null;
        bool inInput = selected != null && selected.GetComponent<InputField>() != null;
        if (inInput) return false;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return false;
        return kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);
#endif
    }

    bool MenuPressed()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        var selected = es != null ? es.currentSelectedGameObject : null;
        bool inInput = selected != null && selected.GetComponent<InputField>() != null;

        bool tab = false, m = false;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null)
        {
            tab = kb.tabKey.wasPressedThisFrame;
            m = kb.mKey.wasPressedThisFrame;
        }
#else
        tab = Input.GetKeyDown(KeyCode.Tab);
        m = Input.GetKeyDown(KeyCode.M);
#endif

        if (inInput && tab)
        {
            if (es != null) es.SetSelectedGameObject(null);
            return false;
        }
        return tab || m;
    }

    // ------------------------------------------------------------------ garage UI fixes (auto-run when scene starts)

    void Start()
    {
#if UNITY_EDITOR
        // Project sometimes starts Play Mode paused; force-unpause so UI/clicks work immediately.
        UnityEditor.EditorApplication.isPaused = false;
#endif
        // Assign built-in font if not set
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        FindReferences();
        Build();
        Open();
        ApplyGarageUIFixes();
        // Re-run fixes for a few seconds (unscaled time) to catch late-spawned track objects
        garageFixActive = true;
        garageFixTimer = 4f;
        debugRaycastDone = false;
    }

    void FindReferences()
    {
        if (customizer == null) customizer = FindAnyObjectByType<VehicleCustomizer>();
        if (catalog == null && customizer != null) catalog = customizer.catalog;
        if (catalog == null) catalog = Resources.Load<VehicleCatalog>("VehicleCatalog");
        if (car == null) car = FindAnyObjectByType<CarController>();
        if (traffic == null) traffic = FindAnyObjectByType<TrafficSpawner>();
        if (music == null) music = FindAnyObjectByType<LocalMusicLibrary>();
        if (beat == null) beat = FindAnyObjectByType<BeatSync>();
        if (minimap == null) minimap = FindAnyObjectByType<Minimap>();
        if (procedural == null) procedural = FindAnyObjectByType<ProceduralMusic>();
    }

    void DebugRaycastTest()
    {
        if (!menuOpen) return;
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null) { Debug.LogWarning("[OptionsMenu] DebugRaycast: no EventSystem"); return; }

        // Find DriveButton position
        var driveBtn = GameObject.Find("DriveButton");
        if (driveBtn == null) { Debug.LogWarning("[OptionsMenu] DebugRaycast: DriveButton not found"); return; }
        var rt = driveBtn.GetComponent<RectTransform>();
        var img = driveBtn.GetComponent<Image>();
        var btn = driveBtn.GetComponent<Button>();
        Debug.Log("[OptionsMenu] DriveButton found active=" + driveBtn.activeInHierarchy + " btn=" + (btn!=null) + " interactable=" + (btn!=null && btn.interactable) + " img=" + (img!=null) + " raycast=" + (img!=null && img.raycastTarget));

        // Raycast at screen center of the button
        Camera cam = null;
        var canvas = driveBtn.GetComponentInParent<Canvas>();
        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            cam = canvas.worldCamera;
        Vector3 worldPos = rt.TransformPoint(rt.rect.center);
        Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(cam, worldPos);
        Debug.Log("[OptionsMenu] DriveButton screenPos=" + screenPos);

        var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = screenPos };
        var results = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
        es.RaycastAll(ped, results);
        Debug.Log("[OptionsMenu] Raycast hits=" + results.Count);
        for (int i = 0; i < results.Count && i < 10; i++)
        {
            Debug.Log("[OptionsMenu] Hit[" + i + "]=" + results[i].gameObject.name + " module=" + (results[i].module != null ? results[i].module.GetType().Name : "null") + " depth=" + results[i].depth + " sort=" + results[i].sortingOrder);
        }

        // NOTE: not auto-invoking click; user should click manually. Button wiring confirmed by raycast results above.
    }

    void ApplyGarageUIFixes()
    {
        // Ensure EventSystem has working input module (handles "Both" input mode)
        EnsureEventSystem();
#if ENABLE_INPUT_SYSTEM
        // Hard-remove any StandaloneInputModule anywhere (it throws in Input System mode)
        var standalones = FindObjectsByType<UnityEngine.EventSystems.StandaloneInputModule>(FindObjectsInactive.Include);
        foreach (var s in standalones)
        {
            Destroy(s);
            Debug.Log("[OptionsMenu] Destroyed StandaloneInputModule on: " + s.gameObject.name);
        }
#endif

        // DIAG: EventSystem state
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null)
        {
            var mods = es.GetComponents<UnityEngine.EventSystems.BaseInputModule>();
            string modNames = "";
            foreach (var m in mods) modNames += m.GetType().Name + ",";
            Debug.Log("[OptionsMenu] EventSystem='" + es.name + "' modules=" + modNames + " current=" + (es.currentInputModule != null ? es.currentInputModule.GetType().Name : "null"));
        }
        else
        {
            Debug.LogWarning("[OptionsMenu] No EventSystem.current!");
        }
        var allEventSystems = FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Exclude);
        Debug.Log("[OptionsMenu] EventSystem count=" + allEventSystems.Length);

        // FIX 1b: Disable PhysicsRaycaster components from ALL cameras (they can block UI clicks)
        var allCameras = FindObjectsByType<Camera>(FindObjectsInactive.Exclude);
        int camDisabled = 0;
        foreach (var cam in allCameras)
        {
            var physRay = cam.GetComponent<UnityEngine.EventSystems.PhysicsRaycaster>();
            if (physRay != null && physRay.enabled)
            {
                physRay.enabled = false;
                camDisabled++;
                Debug.Log("[OptionsMenu] Disabled PhysicsRaycaster on camera: " + cam.name);
            }
            var phys2DRay = cam.GetComponent<UnityEngine.EventSystems.Physics2DRaycaster>();
            if (phys2DRay != null && phys2DRay.enabled)
            {
                phys2DRay.enabled = false;
                camDisabled++;
                Debug.Log("[OptionsMenu] Disabled Physics2DRaycaster on camera: " + cam.name);
            }
        }
        if (camDisabled > 0) Debug.Log("[OptionsMenu] Disabled PhysicsRaycaster on " + camDisabled + " camera(s)");

        // FIX 1d: Disable blocksRaycasts on ALL CanvasGroups in ENTIRE scene (except buttons)
        var allSceneCanvasGroups = FindObjectsByType<CanvasGroup>(FindObjectsInactive.Exclude);
        int sceneGcCount = 0;
        foreach (var cg in allSceneCanvasGroups)
        {
            bool isOnButton = cg.GetComponent<Button>() != null;
            if (!isOnButton && cg.blocksRaycasts)
            {
                cg.blocksRaycasts = false;
                sceneGcCount++;
                Debug.Log("[OptionsMenu] Disabled scene-wide CanvasGroup blocksRaycasts on: " + cg.name);
            }
        }
        if (sceneGcCount > 0) Debug.Log("[OptionsMenu] Disabled blocksRaycasts on " + sceneGcCount + " scene-wide CanvasGroup(s)");

        // FIX 1e: Disable raycastTarget on ALL non-button images in ENTIRE scene
        var allSceneImages = FindObjectsByType<Image>(FindObjectsInactive.Exclude);
        int sceneImgCount = 0;
        foreach (var img in allSceneImages)
        {
            bool isButtonImage = false;
            var btn = img.GetComponent<Button>();
            if (btn != null && btn.targetGraphic == img) isButtonImage = true;
            if (!isButtonImage)
            {
                var parentBtn = img.GetComponentInParent<Button>();
                if (parentBtn != null && parentBtn.GetComponent<Image>() == img) isButtonImage = true;
            }

            if (!isButtonImage && img.raycastTarget)
            {
                img.raycastTarget = false;
                sceneImgCount++;
            }
        }
        if (sceneImgCount > 0) Debug.Log("[OptionsMenu] Disabled raycastTarget on " + sceneImgCount + " scene-wide non-button image(s)");

        // FIX 1c: Hide 3D track/road visuals while garage is open (restore on Close)
        if (menuOpen)
        {
            int trackHidden = 0;
            var trackModelNames = new[] { "EndlessRoad", "Road450M", "Road1800m", "Tahiti", "TrackWorld" };
            var allGOs = FindObjectsByType<GameObject>(FindObjectsInactive.Exclude);
            foreach (var go in allGOs)
            {
                bool isTrackModel = false;
                for (int i = 0; i < trackModelNames.Length; i++)
                {
                    if (go.name == trackModelNames[i]) { isTrackModel = true; break; }
                    if (go.name.EndsWith("(Clone)"))
                    {
                        string baseName = go.name.Replace("(Clone)", "");
                        if (baseName == trackModelNames[i]) { isTrackModel = true; break; }
                    }
                }
                if (!isTrackModel)
                {
                    string n = go.name;
                    if (n.StartsWith("Road_") || n.StartsWith("TrackRoad_") || n.StartsWith("Connector_") || n.StartsWith("Transition_") || n.StartsWith("GrassShoulders") || n.StartsWith("LampPost") || n.StartsWith("LampBulb"))
                        isTrackModel = true;
                }

                if (isTrackModel)
                {
                    bool underCanvas = false;
                    Transform pt = go.transform;
                    while (pt != null) { if (pt.GetComponent<Canvas>() != null) { underCanvas = true; break; } pt = pt.parent; }
                    if (!underCanvas)
                    {
                        var renderers = go.GetComponentsInChildren<Renderer>(true);
                        foreach (var r in renderers)
                        {
                            if (r.enabled) { r.enabled = false; trackHidden++; }
                        }
                    }
                }
            }

            // Also hide anything spawned under RoadSpawner
            var spawner = FindAnyObjectByType<RoadSpawner>();
            if (spawner != null)
            {
                var rs = spawner.GetComponentsInChildren<Renderer>(true);
                foreach (var r in rs)
                {
                    if (r.enabled) { r.enabled = false; trackHidden++; }
                }
            }

            if (trackHidden > 0) Debug.Log("[OptionsMenu] Hid " + trackHidden + " track renderer(s) while garage is open");
        }

        // FIX 2: Fix garage buttons interactable/raycastTarget
        Canvas canvas = null;

        // Method 1: Try direct name search
        canvas = GameObject.Find("OptionsCanvas")?.GetComponent<Canvas>();
        Debug.Log("[OptionsMenu] Method 1 - GameObject.Find OptionsCanvas: " + (canvas != null ? "Found" : "Not found"));

        // Method 2: Search all canvases and find one belonging to this garage
        if (canvas == null)
        {
            Canvas[] allCanvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            foreach (var c in allCanvases)
            {
                Transform tt = c.transform;
                while (tt != null)
                {
                    if (tt == transform) { canvas = c; Debug.Log("[OptionsMenu] Method 2 - Found canvas via parent transform"); break; }
                    tt = tt.parent;
                }
                if (canvas != null) break;
            }
        }

        // Method 3: Use first canvas found if others fail
        if (canvas == null)
        {
            Canvas[] allCanvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            if (allCanvases.Length > 0)
            {
                canvas = allCanvases[0];
                Debug.Log("[OptionsMenu] Method 3 - Using first canvas in scene: " + canvas.name);
            }
        }

        // Method 4: Look for canvas as child of our transform
        if (canvas == null && transform != null)
        {
            foreach (Transform tt in transform)
            {
                if (tt.GetComponent<Canvas>() != null)
                {
                    canvas = tt.GetComponent<Canvas>();
                    Debug.Log("[OptionsMenu] Method 4 - Found canvas as transform child: " + canvas.name);
                    break;
                }
            }
        }

        // Ensure canvas is on top with proper settings
        if (canvas != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            canvas.overrideSorting = true;
            var gr = canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>();
            if (gr == null) { canvas.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>(); Debug.Log("[OptionsMenu] Added missing GraphicRaycaster to canvas"); }
            else if (!gr.enabled) { gr.enabled = true; Debug.Log("[OptionsMenu] Enabled GraphicRaycaster on canvas"); }
            Debug.Log("[OptionsMenu] Canvas sortingOrder set to 200, raycaster=" + (gr != null ? gr.enabled.ToString() : "added"));

            // Also log other canvases
            var allCanvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            foreach (var c in allCanvases)
            {
                var cgr = c.GetComponent<UnityEngine.UI.GraphicRaycaster>();
                Debug.Log("[OptionsMenu] Canvas '" + c.name + "' sorting=" + c.sortingOrder + " override=" + c.overrideSorting + " raycaster=" + (cgr != null ? cgr.enabled.ToString() : "none") + " active=" + c.gameObject.activeInHierarchy);
            }
        }

        int fixedCount = 0;

        if (canvas != null)
        {
            Button[] buttons = canvas.GetComponentsInChildren<Button>(true);

            Debug.Log("[OptionsMenu] Buttons found under canvas: " + (buttons != null ? buttons.Length : 0));

            if (buttons.Length == 0)
            {
                buttons = FindObjectsByType<Button>(FindObjectsInactive.Exclude);
                Debug.Log("[OptionsMenu] No canvas children buttons, searching all scene buttons: " + buttons.Length);
            }

            foreach (Button btn in buttons)
            {
                if (!btn.interactable) { btn.interactable = true; fixedCount++; }
                else Debug.Log("[OptionsMenu] Button already interactable: " + btn.name);

                Image img = btn.GetComponent<Image>();
                if (img != null)
                {
                    if (!img.raycastTarget) { img.raycastTarget = true; fixedCount++; }
                    else Debug.Log("[OptionsMenu] Button already has raycastTarget: " + btn.name);
                }
                else Debug.Log("[OptionsMenu] Button has no Image component: " + btn.name);
            }

            Debug.Log("[OptionsMenu] Fixed " + fixedCount + " button properties out of " + buttons.Length + " buttons");

            // Disable raycastTarget on ALL images under canvas EXCEPT button target graphics
            var allImages = canvas.GetComponentsInChildren<Image>(true);
            int imgDisabled = 0;
            foreach (var img in allImages)
            {
                bool isButtonImage = false;
                var btn = img.GetComponent<Button>();
                if (btn != null && btn.targetGraphic == img) isButtonImage = true;
                if (!isButtonImage)
                {
                    var parentBtn = img.GetComponentInParent<Button>();
                    if (parentBtn != null && parentBtn.GetComponent<Image>() == img) isButtonImage = true;
                }

                if (!isButtonImage && img.raycastTarget)
                {
                    img.raycastTarget = false;
                    imgDisabled++;
                }
            }
            Debug.Log("[OptionsMenu] Disabled raycastTarget on " + imgDisabled + " non-button image(s)");

            // Disable blocksRaycasts on ALL CanvasGroups under canvas EXCEPT buttons
            var allCanvasGroups = canvas.GetComponentsInChildren<CanvasGroup>(true);
            int gcCount = 0;
            foreach (var cg in allCanvasGroups)
            {
                bool isButtonGroup = false;
                var btn = cg.GetComponent<Button>();
                if (btn != null && btn.GetComponent<CanvasGroup>() == cg) isButtonGroup = true;
                if (!isButtonGroup)
                {
                    var parentBtn = cg.GetComponentInParent<Button>();
                    if (parentBtn != null && parentBtn.GetComponent<CanvasGroup>() == cg) isButtonGroup = true;
                }

                if (!isButtonGroup && cg.blocksRaycasts)
                {
                    cg.blocksRaycasts = false;
                    cg.interactable = true;
                    cg.alpha = 1f;
                    gcCount++;
                    Debug.Log("[OptionsMenu] Disabled CanvasGroup blocksRaycasts on: " + cg.name);
                }
            }
            Debug.Log("[OptionsMenu] Disabled blocksRaycasts on " + gcCount + " non-button CanvasGroup(s)");
        }
        else
        {
            Debug.LogWarning("[OptionsMenu] No Canvas found in scene - cannot fix buttons. Canvas was null.");
            Canvas[] allCanvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Debug.LogWarning("[OptionsMenu] Available canvas " + i + ": " + allCanvases[i].name);
            }
        }

        Debug.Log("[OptionsMenu] Garage UI fixes applied successfully - total fixed: " + fixedCount);
    }

    // ------------------------------------------------------------------ build UI

    void Build()
    {
        if (panel != null) return;
        EnsureEventSystem();

        var canvasGO = new GameObject("OptionsCanvas", typeof(Canvas),
            typeof(CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 80;

        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        panel = Stretch(canvasGO.transform, "Panel", Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero).gameObject;
        AddImage(panel, new Color(0.012f, 0.018f, 0.032f, 0.985f));

        Image(panel.transform, "LeftStripe", new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(8f, 0f), Accent2);
        Image(panel.transform, "RightStripe", new Vector2(1f, 0f), new Vector2(1f, 1f),
            new Vector2(-8f, 0f), new Vector2(0f, 0f), Accent);

        var header = Stretch(panel.transform, "Header", new Vector2(0f, 1f), Vector2.one,
            new Vector2(0f, -140f), Vector2.zero);
        Image(header, "HeaderBg", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
            new Color(0.035f, 0.045f, 0.07f, 1f));
        Image(header, "HeaderLine", new Vector2(0f, 0f), new Vector2(1f, 0f),
            Vector2.zero, new Vector2(0f, 3f), Line);

        Text(header, "Brand", "ENDLESS  /  DRIVE", 24, Accent2,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(64f, 28f),
            new Vector2(600f, 40f), TextAnchor.MiddleLeft, FontStyle.Bold);
        Text(header, "Title", "GARAGE", 50, Color.white,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(62f, -28f),
            new Vector2(600f, 70f), TextAnchor.MiddleLeft, FontStyle.Bold);
        Text(header, "Hint", "TAB  /  M   TO RETURN TO THE ROAD", 18, MutedText,
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-60f, 38f),
            new Vector2(520f, 34f), TextAnchor.MiddleRight, FontStyle.Normal);

        beatToggle = MakePillToggle(header, "BeatToggle", "BEAT", beatEnabled,
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-60f, -26f),
            new Vector2(270f, 66f), v => SetBeatEnabled(v), out beatStatus);
        SetToggleVisual(beatToggle, beatEnabled);

        mapToggle = MakePillToggle(header, "MapToggle", "MAP", Minimap.MapEnabledPref,
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-350f, -26f),
            new Vector2(270f, 66f), v => SetMapEnabled(v), out mapStatus);
        SetToggleVisual(mapToggle, Minimap.MapEnabledPref);

        coinToggle = MakePillToggle(header, "CoinSoundToggle", "COIN SFX",
            CoinSpawner.CoinSoundEnabled,
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-640f, -26f),
            new Vector2(280f, 66f), v => SetCoinSound(v), out _);
        SetToggleVisual(coinToggle, CoinSpawner.CoinSoundEnabled);

        var tabBar = Stretch(panel.transform, "TabBar", new Vector2(0f, 1f), Vector2.one,
            new Vector2(190f, -254f), new Vector2(-190f, -156f));
        string[] tabLabels = { "GARAGE", "PAINT", "TRAFFIC", "MUSIC", "DRIVE" };
        for (int i = 0; i < tabLabels.Length; i++)
        {
            int idx = i;
            var btn = MakeButton(tabBar, "Tab_" + tabLabels[i],
                (i + 1).ToString("00") + "   " + tabLabels[i],
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(i * 308f, 0f), new Vector2(300f, 76f),
                () => SetTab(idx), Muted);
            tabs[i] = btn.gameObject;
            tabImages[i] = btn.GetComponent<Image>();
        }

        var content = Stretch(panel.transform, "Content", Vector2.zero, Vector2.one,
            new Vector2(190f, 170f), new Vector2(-190f, -280f));

        sections[0] = Stretch(content, "VehicleSection", Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero).gameObject;
        sections[1] = Stretch(content, "ColourSection", Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero).gameObject;
        sections[2] = Stretch(content, "TrafficSection", Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero).gameObject;
        sections[3] = Stretch(content, "MusicSection", Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero).gameObject;
        sections[4] = Stretch(content, "DriveSection", Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero).gameObject;

        BuildVehicleSection(sections[0].transform);
        BuildColourSection(sections[1].transform);
        BuildTrafficSection(sections[2].transform);
        BuildMusicSection(sections[3].transform);
        BuildDriveSection(sections[4].transform);

        var bottom = Stretch(panel.transform, "BottomBar", Vector2.zero, new Vector2(1f, 0f),
            Vector2.zero, new Vector2(0f, 142f));
        Image(bottom, "BottomBg", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
            new Color(0.035f, 0.045f, 0.07f, 1f));
        Image(bottom, "BottomLine", new Vector2(0f, 1f), new Vector2(1f, 1f),
            Vector2.zero, new Vector2(0f, 3f), Line);

        summaryText = Text(bottom, "Summary", "", 22, MutedText,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(64f, 0f),
            new Vector2(1000f, 80f), TextAnchor.MiddleLeft, FontStyle.Normal);

        MakeButton(bottom, "DriveButton", "START DRIVE ›",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-64f, 0f),
            new Vector2(430f, 88f), Close, Accent);

        SetTab(0);
        panel.SetActive(false);
    }

    static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current == null)
        {
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            go.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
#endif
            Debug.Log("[OptionsMenu] Created EventSystem");
        }
        else
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
#if ENABLE_INPUT_SYSTEM
            // Project is using Input System package: StandaloneInputModule throws and breaks clicks.
            var standalone = es.GetComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            if (standalone != null)
            {
                Destroy(standalone);
                Debug.Log("[OptionsMenu] Removed StandaloneInputModule (conflicts with Input System)");
            }
            var inputModule = es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            if (inputModule == null)
            {
                inputModule = es.gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                Debug.Log("[OptionsMenu] Added InputSystemUIInputModule to existing EventSystem");
            }
            inputModule.enabled = true;
#else
            if (es.GetComponent<UnityEngine.EventSystems.BaseInputModule>() == null)
            {
                es.gameObject.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
                Debug.Log("[OptionsMenu] Added StandaloneInputModule to existing EventSystem");
            }
#endif
            Debug.Log("[OptionsMenu] EventSystem exists: " + es.name + ", modules=" + es.GetComponents<UnityEngine.EventSystems.BaseInputModule>().Length);
        }
    }

    // ---------------------------------------------------------------- sections

    void SetTab(int idx)
    {
        activeTab = idx;
        for (int i = 0; i < tabs.Length; i++)
        {
            if (tabs[i] == null) continue;
            var img = tabs[i].GetComponent<Image>();
            if (img != null)
                img.color = i == idx ? new Color(0.07f, 0.19f, 0.28f, 1f) : Muted;
        }
        for (int i = 0; i < sections.Length; i++)
        {
            if (sections[i] != null) sections[i].SetActive(i == idx);
        }
    }

    void ApplyBeatState()
    {
        if (beatToggle != null)
        {
            beatToggle.isOn = beatEnabled;
            SetToggleVisual(beatToggle, beatEnabled);
        }
    }

    void SetToggleVisual(Toggle toggle, bool isOn)
    {
        if (toggle == null) return;
        var switchBg = toggle.transform.Find("SwitchBg");
        var knob = switchBg != null ? switchBg.transform.Find("Knob") : null;
        if (switchBg != null) switchBg.GetComponent<Image>().color = isOn ? Accent : new Color(0.12f, 0.14f, 0.20f, 1f);
        if (knob != null) knob.GetComponent<Image>().rectTransform.anchoredPosition = isOn ? new Vector2(22f, 0f) : new Vector2(-22f, 0f);
        var status = toggle.transform.Find("Status");
        if (status != null) status.GetComponent<Text>().text = isOn ? "ON" : "OFF";
    }

    void SetBeatEnabled(bool enabled)
    {
        beatEnabled = enabled;
        if (beat != null) beat.beatEnabled = enabled;
        RefreshDriveUI();
        RefreshSummary();
    }

    void SetMapEnabled(bool enabled)
    {
        if (minimap != null) Minimap.MapEnabledPref = enabled;
        if (mapToggle != null) SetToggleVisual(mapToggle, enabled);
    }

    void SetCoinSound(bool enabled)
    {
        CoinSpawner.CoinSoundEnabled = enabled;
    }

    // ------------------------------------------------------------------ build vehicle section

    void BuildVehicleSection(Transform root)
    {
        SectionHeading(root, "SELECT TRACK & VEHICLE", "Pick a road and your ride. Both are saved automatically.");

        trackButtons = new Button[3];
        string[] trackHints = { "ENDLESS HIGHWAY", "FOREST 450M", "TAHITI 1.8KM" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var btn = MakeButton(root, "Track_" + i, "",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-510f + i * 510f, 86f), new Vector2(490f, 104f),
                () => SelectTrack(idx), Muted);
            trackButtons[i] = btn;

            Text(btn.transform, "Number", (i + 1).ToString("00"), 18, Accent2,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(28f, 0f),
                new Vector2(56f, 80f), TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(btn.transform, "Name", TrackSelect.Names[i], 22, Color.white,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(84f, 14f),
                new Vector2(300f, 44f), TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(btn.transform, "Tag", trackHints[i], 13, MutedText,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(84f, -20f),
                new Vector2(300f, 32f), TextAnchor.MiddleLeft, FontStyle.Normal);
            Text(btn.transform, "State", "SELECTED", 13, Accent,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f),
                new Vector2(110f, 70f), TextAnchor.MiddleRight, FontStyle.Bold);
        }

        vehicleScroll = MakeScrollView(root, "VehicleGrid",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -150f),
            new Vector2(1500f, 300f), false);
    }

    void SelectTrack(int index)
    {
        Debug.Log("[OptionsMenu] Track button clicked: index=" + index + ", current=" + TrackSelect.Index);
        if (index == TrackSelect.Index) { RefreshTracks(); return; }
        TrackSelect.Index = index;
        RefreshTracks();
        RefreshSummary();

        var gm = GameManager.Instance;
        if (gm != null) gm.Restart();
        else UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    void RefreshTracks()
    {
        if (trackButtons == null) return;
        int selected = TrackSelect.Index;
        for (int i = 0; i < trackButtons.Length; i++)
        {
            var btn = trackButtons[i];
            if (btn == null) continue;
            bool isSelected = i == selected;
            var img = btn.GetComponent<Image>();
            if (img != null)
                img.color = isSelected ? new Color(0.07f, 0.19f, 0.28f, 1f) : Muted;
            var state = btn.transform.Find("State");
            var stateText = state != null ? state.GetComponent<Text>() : null;
            if (stateText != null)
            {
                stateText.text = isSelected ? "SELECTED" : "SELECT";
                stateText.color = isSelected ? Accent : MutedText;
            }
        }
    }

    void BuildColourSection(Transform root)
    {
        SectionHeading(root, "BODY COLOUR", "Dial in any colour, or start from a racing preset.");

        var preview = Image(root, "CarPreview", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(40f, -34f), new Vector2(520f, 430f), Card);
        Image(preview.transform, "PreviewRoad", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 58f), new Vector2(460f, 8f), Line);
        Image(preview.transform, "Body", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -28f), new Vector2(330f, 96f), chosenColor);
        ColorPreview = Image(preview.transform, "BodyColour", new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), new Vector2(0f, -28f), new Vector2(330f, 96f), chosenColor);
        Image(preview.transform, "Cabin", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(170f, 56f), Vector2.zero, new Color(0.03f, 0.05f, 0.08f, 1f));
        Image(preview.transform, "WheelL", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(-118f, -88f), new Vector2(54f, 54f), new Color(0.02f, 0.02f, 0.03f, 1f));
        Image(preview.transform, "WheelR", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(118f, -88f), new Vector2(54f, 54f), new Color(0.02f, 0.02f, 0.03f, 1f));

        var controls = Image(root, "ColourControls", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-40f, -34f), new Vector2(880f, 430f), Card);
        rSlider = MakeSlider(controls.transform, "Red", "RED", new Vector2(0f, 118f));
        gSlider = MakeSlider(controls.transform, "Green", "GREEN", new Vector2(0f, 12f));
        bSlider = MakeSlider(controls.transform, "Blue", "BLUE", new Vector2(0f, -94f));
        rSlider.onValueChanged.AddListener(_ => SliderChanged());
        gSlider.onValueChanged.AddListener(_ => SliderChanged());
        bSlider.onValueChanged.AddListener(_ => SliderChanged());

        Text(controls.transform, "PresetLabel", "QUICK COLOURS", 16, MutedText,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(140f, -170f),
            new Vector2(260f, 28f), TextAnchor.MiddleLeft, FontStyle.Bold);
        for (int i = 0; i < Presets.Length; i++)
        {
            Color c = Presets[i];
            int swatch = i;
            var btn = MakeButton(controls.transform, "Preset_" + i, "",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(144f + i * 88f, -218f), new Vector2(74f, 58f),
                () => SetColour(Presets[swatch]), c);
            var bar = btn.transform.Find("Bar");
            if (bar != null) bar.gameObject.SetActive(false);
        }
    }

    void BuildTrafficSection(Transform root)
    {
        SectionHeading(root, "TRAFFIC", "Turn live traffic on or off. Crash rules never change.");

        var card = Image(root, "TrafficCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(1200f, 430f), Card);

        trafficToggle = MakeToggleCard(card.transform, "TrafficToggle", "LIVE TRAFFIC", "ON",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 110f),
            new Vector2(1000f, 116f),
            v =>
            {
                if (traffic != null) traffic.SetTrafficEnabled(v);
                if (trafficInfo != null)
                    trafficInfo.text = v
                        ? "TRAFFIC ON\\nCars stream ahead and behind you."
                        : "TRAFFIC OFF\\nThe road is clear for practice.";
            }, out _);

        trafficInfo = Text(card.transform, "Info", "TRAFFIC ON", 30, Color.white,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -12f),
            new Vector2(1000f, 100f), TextAnchor.MiddleCenter, FontStyle.Bold);

        Text(card.transform, "Rules",
            "LIGHT BUMP  < 7 m/s       HARD HIT  7-13 m/s       FATAL  >= 13 m/s",
            20, MutedText, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(0f, -112f), new Vector2(1050f, 44f), TextAnchor.MiddleCenter,
            FontStyle.Normal);
    }

    void BuildMusicSection(Transform root)
    {
        SectionHeading(root, "MUSIC / BEAT", "Search local songs, or keep the built-in synthesized beat.");

        searchInput = MakeInputField(root, "Search", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-210f, 172f), new Vector2(760f, 64f), "Search songs by name...");
        bpmInput = MakeInputField(root, "Bpm", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(300f, 172f), new Vector2(210f, 64f), "BPM auto");
        Text(root, "BpmLabel", "BPM (blank = auto)", 15, MutedText,
            new Vector2(0.5f, 0.5f), new Vector2(0f, 0f),
            new Vector2(300f, 214f), Vector2.zero,
            TextAnchor.MiddleCenter, FontStyle.Normal);

        MakeButton(root, "BuiltIn", "BUILT-IN BEAT",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(520f, 172f),
            new Vector2(230f, 64f), () => music?.PlayProcedural());
        MakeButton(root, "Refresh", "REFRESH",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(770f, 172f),
            new Vector2(160f, 64f), () => { if (music != null) music.Scan(); RefreshSongs(); });
        searchInput.onValueChanged.AddListener(_ => RefreshSongs());

        songScroll = MakeScrollView(root, "SongList",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -72f),
            new Vector2(1500f, 276f), false);
        songStatus = Text(root, "SongStatus", "", 20, Color.white,
            new Vector2(0.5f, 0.5f), new Vector2(0f, 0f),
            new Vector2(1400f, 40f), Vector2.zero,
            TextAnchor.MiddleCenter, FontStyle.Bold);
    }

    void BuildDriveSection(Transform root)
    {
        SectionHeading(root, "DRIVING LIGHTS", "Set indicators, headlights, time of day. Keys: Z / X, L, T, G (map).");

        var card = Image(root, "DriveCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(1400f, 430f), Card);

        Text(card.transform, "IndicatorLabel", "INDICATORS", 22, Accent,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 150f),
            new Vector2(1320f, 36f), TextAnchor.MiddleLeft, FontStyle.Bold);
        indicatorStatus = Text(card.transform, "IndicatorStatus", "OFF", 26, Color.white,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 110f),
            new Vector2(1320f, 42f), TextAnchor.MiddleLeft, FontStyle.Bold);

        indicatorButtonImages[0] = MakeButton(card.transform, "IndicatorLeft", "LEFT   [Z]",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 55f),
            new Vector2(380f, 70f), () => SetIndicatorValue(-1), Muted).GetComponent<Image>();
        indicatorButtonImages[1] = MakeButton(card.transform, "IndicatorOff", "OFF",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(450f, 55f),
            new Vector2(380f, 70f), () => SetIndicatorValue(0), Muted).GetComponent<Image>();
        indicatorButtonImages[2] = MakeButton(card.transform, "IndicatorRight", "RIGHT   [X]",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(860f, 55f),
            new Vector2(380f, 70f), () => SetIndicatorValue(1), Muted).GetComponent<Image>();

        Text(card.transform, "HeadlightLabel", "FRONT HEADLIGHTS", 22, Accent,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, -18f),
            new Vector2(1320f, 36f), TextAnchor.MiddleLeft, FontStyle.Bold);
        headlightButtonImages[0] = MakeButton(card.transform, "HeadlightOff", "OFF",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, -68f),
            new Vector2(380f, 64f), () => SetHeadlightMode(0), Muted).GetComponent<Image>();
        headlightButtonImages[1] = MakeButton(card.transform, "HeadlightLow", "LOW   [L]",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(450f, -68f),
            new Vector2(380f, 64f), () => SetHeadlightMode(1), Muted).GetComponent<Image>();
        headlightButtonImages[2] = MakeButton(card.transform, "HeadlightHigh", "HIGH",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(860f, -68f),
            new Vector2(380f, 64f), () => SetHeadlightMode(2), Muted).GetComponent<Image>();

        rearLightStatus = Text(card.transform, "RearLightStatus",
            "REAR LAMPS · RED ON BRAKE · WHITE ON REVERSE", 15, MutedText,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, -106f),
            new Vector2(1320f, 28f), TextAnchor.MiddleLeft, FontStyle.Normal);

        Text(card.transform, "TimeLabel", "TIME OF DAY · ONE MODE EVERYWHERE", 22, Accent,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, -136f),
            new Vector2(1320f, 36f), TextAnchor.MiddleLeft, FontStyle.Bold);

        timeButtonImages[0] = MakeButton(card.transform, "TimeDay", "DAY",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, -180f),
            new Vector2(380f, 64f), () => SetTimeMode(DayNightController.Mode.Day), Muted).GetComponent<Image>();
        timeButtonImages[1] = MakeButton(card.transform, "TimeEvening", "EVENING",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(450f, -180f),
            new Vector2(380f, 64f), () => SetTimeMode(DayNightController.Mode.Evening), Muted).GetComponent<Image>();
        timeButtonImages[2] = MakeButton(card.transform, "TimeNight", "NIGHT",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(860f, -180f),
            new Vector2(380f, 64f), () => SetTimeMode(DayNightController.Mode.Night), Muted).GetComponent<Image>();
        RefreshDriveUI();
    }

    void SetIndicatorValue(int state)
    {
        if (car != null) car.SetIndicator(state);
        RefreshDriveUI();
    }

    void SetHeadlightMode(int mode)
    {
        if (car != null) car.SetHeadlightMode(mode);
        RefreshDriveUI();
        RefreshSummary();
    }

    void SetTimeMode(DayNightController.Mode mode)
    {
        if (DayNightController.Instance != null) DayNightController.Instance.SetMode(mode);
        RefreshDriveUI();
        RefreshSummary();
    }

    void RefreshDriveUI()
    {
        if (car == null) car = FindAnyObjectByType<CarController>();

        int indicator = car != null ? car.Indicator : 0;
        if (indicatorStatus != null)
        {
            indicatorStatus.text = indicator < 0 ? "LEFT INDICATOR ON" :
                                   indicator > 0 ? "RIGHT INDICATOR ON" : "INDICATORS OFF";
            indicatorStatus.color = indicator == 0 ? Color.white : Accent2;
        }

        for (int i = 0; i < indicatorButtonImages.Length; i++)
        {
            if (indicatorButtonImages[i] == null) continue;
            bool selected = (i == 0 && indicator == -1) ||
                            (i == 1 && indicator == 0) ||
                            (i == 2 && indicator == 1);
            indicatorButtonImages[i].color = selected ? Accent2 : Muted;
        }

        int headlights = car != null ? (int)car.Headlights : 1;
        for (int i = 0; i < headlightButtonImages.Length; i++)
        {
            if (headlightButtonImages[i] == null) continue;
            headlightButtonImages[i].color = i == headlights ? Accent2 : Muted;
        }

        if (rearLightStatus != null)
        {
            string brake = car != null && car.IsBraking ? "BRAKING" : "READY";
            string reverse = car != null && car.IsReversing ? "REVERSING" : "FORWARD";
            rearLightStatus.text = "REAR LAMPS · " + brake + " / " + reverse +
                                   " · RED ON BRAKE · WHITE ON REVERSE";
        }

        int time = DayNightController.Instance != null ? (int)DayNightController.Instance.CurrentMode : 0;
        for (int i = 0; i < timeButtonImages.Length; i++)
        {
            if (timeButtonImages[i] == null) continue;
            timeButtonImages[i].color = i == time ? Accent2 : Muted;
        }
    }

    void RefreshSummary()
    {
        if (summaryText == null) return;
        string vehicle = customizer != null ? customizer.SelectedName : "Vehicle";
        string hex = ColorUtility.ToHtmlStringRGB(chosenColor);
        string colorName = string.IsNullOrEmpty(hex) ? "Custom" : "#" + hex;
        string trafficText = traffic != null && traffic.trafficEnabled ? "ON" : "OFF";
        string timeText = DayNightController.Instance != null
            ? DayNightController.Instance.CurrentMode.ToString().ToUpperInvariant()
            : "DAY";
        string headText = car != null ? car.Headlights.ToString().ToUpperInvariant() : "LOW";
        summaryText.text = vehicle.ToUpperInvariant() + " · " + colorName +
                           " · " + TrackSelect.Names[TrackSelect.Index] +
                           " ·  TRAFFIC " + trafficText +
                           " ·  BEAT " + (beatEnabled ? "ON" : "OFF") +
                           " ·  TIME " + timeText +
                           " ·  LIGHTS " + headText;
    }

    void RefreshVehicles()
    {
        if (vehicleScroll == null) return;
        float savedScroll = vehicleScroll.verticalNormalizedPosition;
        ClearContent(vehicleScroll.content);

        var content = vehicleScroll.content;
        if (content != null)
        {
            var grid = content.GetComponent<GridLayoutGroup>();
            if (grid == null) grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(470f, 112f);
            grid.spacing = new Vector2(16f, 14f);
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.childAlignment = TextAnchor.UpperLeft;

            var fitter = content.GetComponent<ContentSizeFitter>();
            if (fitter == null) fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(0f, 0f);
        }

        if (catalog == null || catalog.Count == 0)
        {
            Text(vehicleScroll.content, "Empty", "No vehicles found. Run Tools > Setup Driving Features.",
                24, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(900f, 120f), TextAnchor.MiddleCenter, FontStyle.Normal);
            return;
        }

        int selected = customizer != null ? customizer.SelectedIndex : -1;
        for (int i = 0; i < catalog.Count; i++)
        {
            int idx = i;
            var entry = catalog.Get(i);
            string label = entry != null ? entry.displayName : "Vehicle " + (i + 1);
            bool isSelected = i == selected;
            var btn = MakeButton(vehicleScroll.content, "Vehicle_" + i, "",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(470f, 112f),
                () => { if (customizer != null) customizer.Apply(idx, chosenColor); RefreshVehicles(); RefreshSummary(); },
                isSelected ? new Color(0.07f, 0.19f, 0.28f, 1f) : Muted);

            Text(btn.transform, "Number", (i + 1).ToString("00"), 18, Accent2,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(33f, 0f),
                new Vector2(60f, 80f), TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(btn.transform, "Name", label, 23, Color.white,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(93f, 0f),
                new Vector2(290f, 80f), TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(btn.transform, "Tag", isSelected ? "SELECTED" : "SELECT", 14,
                isSelected ? Accent : MutedText,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f),
                new Vector2(110f, 70f), TextAnchor.MiddleRight, FontStyle.Bold);
            AddLayoutElement(btn.gameObject, 112f);
        }

        Canvas.ForceUpdateCanvases();
        if (vehicleScroll.content != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(vehicleScroll.content);
        vehicleScroll.StopMovement();
        vehicleScroll.verticalNormalizedPosition = Mathf.Clamp01(savedScroll);
    }

    void RefreshSongs()
    {
        if (songScroll == null) return;
        float savedScroll = songScroll.verticalNormalizedPosition;
        ClearContent(songScroll.content);

        var content = songScroll.content;
        if (content != null)
        {
            var v = content.GetComponent<VerticalLayoutGroup>();
            if (v == null) v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 8f;
            v.padding = new RectOffset(10, 10, 10, 10);
            v.childControlHeight = true;
            v.childControlWidth = true;
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;

            var fitter = content.GetComponent<ContentSizeFitter>();
            if (fitter == null) fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(0f, 0f);
        }

        var found = music != null
            ? music.Search(searchInput != null ? searchInput.text : "")
            : new System.Collections.Generic.List<LocalMusicLibrary.Track>();

        if (found.Count == 0)
        {
            Text(songScroll.content, "Empty",
                "No songs found.\\nAdd .mp3 / .ogg / .wav files to StreamingAssets/Music, then press REFRESH.",
                20, MutedText, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1200f, 120f), TextAnchor.MiddleCenter, FontStyle.Normal);
            return;
        }

        for (int i = 0; i < found.Count; i++)
        {
            var track = found[i];
            var btn = MakeButton(songScroll.content, "Song_" + i, "",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(1450f, 62f), () => PlaySong(track), Muted);
            Text(btn.transform, "Name", track.name, 21, Color.white,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-24f, 0f),
                new Vector2(1180f, 50f), TextAnchor.MiddleLeft, FontStyle.Normal);
            Text(btn.transform, "Tag", "PLAY", 14, Accent,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f),
                new Vector2(90f, 44f), TextAnchor.MiddleRight, FontStyle.Bold);
            AddLayoutElement(btn.gameObject, 62f);
        }

        Canvas.ForceUpdateCanvases();
        if (songScroll.content != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(songScroll.content);
        songScroll.StopMovement();
        songScroll.verticalNormalizedPosition = Mathf.Clamp01(savedScroll);
    }

    void PlaySong(LocalMusicLibrary.Track track)
    {
        if (music == null) return;
        int bpm = 0;
        if (bpmInput != null) int.TryParse(bpmInput.text, out bpm);
        music.PlayTrack(track, bpm);
        if (songStatus != null) songStatus.text = "LOADING · " + track.name;
        if (!beatEnabled) SetBeatEnabled(true);
    }

    // ------------------------------------------------------------------ colour

    void SliderChanged()
    {
        if (updatingColor) return;
        SetColour(new Color(rSlider.value, gSlider.value, bSlider.value, 1f));
    }

    void SetColour(Color c)
    {
        chosenColor = c;
        if (customizer != null) customizer.SetColor(c);
        RefreshColorUI();
        RefreshSummary();
    }

    void RefreshColorUI()
    {
        updatingColor = true;
        if (rSlider != null) rSlider.value = chosenColor.r;
        if (gSlider != null) gSlider.value = chosenColor.g;
        if (bSlider != null) bSlider.value = chosenColor.b;
        updatingColor = false;
        if (ColorPreview != null) ColorPreview.color = chosenColor;
    }

    // -------------------------------------------------------------- UI helpers

    static RectTransform Fixed(Transform parent, string name, Vector2 anchor, Vector2 pivot,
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

    static RectTransform Stretch(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
                                 Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return rt;
    }

    static Image AddImage(GameObject go, Color color)
    {
        var img = go.GetComponent<Image>();
        if (img == null) img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Image Image(Transform parent, string name, Vector2 anchor, Vector2 pivot,
                       Vector2 pos, Vector2 size, Color color)
    {
        var rt = Fixed(parent, name, anchor, pivot, pos, size);
        return AddImage(rt.gameObject, color);
    }

    static Image ImageStretch(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
                              Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        var rt = Stretch(parent, name, anchorMin, anchorMax, offsetMin, offsetMax);
        return AddImage(rt.gameObject, color);
    }

    Text Text(Transform parent, string name, string content, int size, Color color,
              Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box,
              TextAnchor align, FontStyle style)
    {
        var rt = Fixed(parent, name, anchor, pivot, pos, box);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.fontStyle = style;
        t.text = content;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = Mathf.Max(8, size / 2);
        t.resizeTextMaxSize = size;
        return t;
    }

    Button MakeButton(Transform parent, string name, string label, Vector2 anchor, Vector2 pivot,
                      Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick,
                      Color? background = null)
    {
        var rt = Fixed(parent, name, anchor, pivot, pos, size);
        var img = AddImage(rt.gameObject, background ?? Muted);
        img.raycastTarget = true;
        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
        colors.pressedColor = new Color(0.75f, 0.85f, 1f, 1f);
        btn.colors = colors;
        btn.onClick.AddListener(onClick);

        Image(rt, "Bar", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(4f, 0f), new Vector2(6f, size.y - 18f), background ?? Accent);
        if (!string.IsNullOrEmpty(label))
            Text(rt, "Label", label, 22, Color.white, new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.x - 28f, size.y - 8f),
                TextAnchor.MiddleCenter, FontStyle.Bold);
        return btn;
    }

    Toggle MakePillToggle(Transform parent, string name, string title, bool initial,
                          Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
                          UnityEngine.Events.UnityAction<bool> onChanged, out Text statusText)
    {
        var rt = Fixed(parent, name, anchor, pivot, pos, size);
        var bg = AddImage(rt.gameObject, new Color(0.07f, 0.09f, 0.13f, 1f));
        bg.raycastTarget = true;
        var toggle = rt.gameObject.AddComponent<Toggle>();
        toggle.transition = Selectable.Transition.None;

        Text(rt, "Title", title, 19, Color.white, new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(90f, size.y),
            TextAnchor.MiddleLeft, FontStyle.Bold);
        statusText = Text(rt, "Status", initial ? "ON" : "OFF", 16, Accent,
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-108f, 0f),
            new Vector2(60f, size.y), TextAnchor.MiddleRight, FontStyle.Bold);

        var switchBg = Image(rt, "SwitchBg", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-18f, 0f), new Vector2(90f, 42f), new Color(0.12f, 0.14f, 0.20f, 1f));
        switchBg.raycastTarget = true;
        var knob = Image(switchBg.transform, "Knob", new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), new Vector2(-22f, 0f), new Vector2(32f, 32f), Color.white);
        knob.raycastTarget = false;

        toggle.targetGraphic = switchBg;
        toggle.graphic = knob;
        var status = statusText;
        toggle.onValueChanged.AddListener(v =>
        {
            knob.rectTransform.anchoredPosition = new Vector2(v ? 22f : -22f, 0f);
            switchBg.color = v ? Accent : new Color(0.12f, 0.14f, 0.20f, 1f);
            status.text = v ? "ON" : "OFF";
            onChanged(v);
        });
        return toggle;
    }

    Toggle MakeToggleCard(Transform parent, string name, string title, string initialStatus,
                          Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
                          UnityEngine.Events.UnityAction<bool> onChanged, out Text statusText)
    {
        var rt = Fixed(parent, name, anchor, pivot, pos, size);
        var img = AddImage(rt.gameObject, new Color(0.075f, 0.09f, 0.13f, 1f));
        img.raycastTarget = true;
        var toggle = rt.gameObject.AddComponent<Toggle>();
        toggle.transition = Selectable.Transition.None;

        Image(rt, "Accent", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(4f, 0f), new Vector2(6f, size.y - 20f), Accent2);
        Text(rt, "Title", title, 26, Color.white, new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), new Vector2(34f, 12f), new Vector2(size.x - 220f, 40f),
            TextAnchor.MiddleLeft, FontStyle.Bold);
        statusText = Text(rt, "Status", initialStatus, 18, MutedText,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(34f, -24f),
            new Vector2(size.x - 220f, 34f), TextAnchor.MiddleLeft, FontStyle.Bold);

        var switchBg = Image(rt, "SwitchBg", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-30f, 0f), new Vector2(94f, 44f), new Color(0.10f, 0.12f, 0.18f, 1f));
        switchBg.raycastTarget = true;
        var knob = Image(switchBg.transform, "Knob", new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), new Vector2(-22f, 0f), new Vector2(34f, 34f), Color.white);
        knob.raycastTarget = false;

        toggle.targetGraphic = switchBg;
        toggle.graphic = knob;
        var status = statusText;
        toggle.onValueChanged.AddListener(v =>
        {
            knob.rectTransform.anchoredPosition = new Vector2(v ? 22f : -22f, 0f);
            switchBg.color = v ? Accent : new Color(0.10f, 0.12f, 0.18f, 1f);
            status.text = v ? "ON" : "OFF";
            onChanged(v);
        });
        return toggle;
    }

    Slider MakeSlider(Transform parent, string name, string label, Vector2 pos)
    {
        var rt = Fixed(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            pos, new Vector2(720f, 52f));
        var slider = rt.gameObject.AddComponent<Slider>();

        var bg = ImageStretch(rt, "Background", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(0f, -10f), new Vector2(0f, 10f), new Color(0.07f, 0.08f, 0.12f, 1f));
        var fillArea = Stretch(rt, "Fill Area", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(0f, -10f), new Vector2(-18f, 10f));
        var fill = ImageStretch(fillArea, "Fill", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            Vector2.zero, new Vector2(18f, 20f), Accent);
        var handleArea = Stretch(rt, "Handle Slide Area", Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero);
        var handle = Image(handleArea, "Handle", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            Vector2.zero, new Vector2(20f, 34f), Color.white);
        handle.raycastTarget = true;

        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;

        Text(rt, "Label", label, 16, new Color(0.82f, 0.89f, 1f),
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 18f),
            new Vector2(720f, 28f), TextAnchor.MiddleLeft, FontStyle.Bold);
        return slider;
    }

    InputField MakeInputField(Transform parent, string name, Vector2 anchor, Vector2 pivot,
                              Vector2 pos, Vector2 size, string placeholder)
    {
        var rt = Fixed(parent, name, anchor, pivot, pos, size);
        var img = AddImage(rt.gameObject, new Color(0.07f, 0.085f, 0.12f, 1f));
        img.raycastTarget = true;
        var field = rt.gameObject.AddComponent<InputField>();

        var textRT = Stretch(rt, "Text", Vector2.zero, Vector2.one,
            new Vector2(16f, 6f), new Vector2(-16f, -6f));
        var text = textRT.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = 21;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.raycastTarget = false;
        field.textComponent = text;

        var phRT = Stretch(rt, "Placeholder", Vector2.zero, Vector2.one,
            new Vector2(16f, 6f), new Vector2(-16f, -6f));
        var ph = phRT.gameObject.AddComponent<Text>();
        ph.font = font;
        ph.fontSize = 19;
        ph.color = new Color(0.48f, 0.54f, 0.64f, 0.85f);
        ph.alignment = TextAnchor.MiddleLeft;
        ph.text = placeholder;
        ph.raycastTarget = false;
        field.placeholder = ph;
        field.lineType = InputField.LineType.SingleLine;
        return field;
    }

    ScrollRect MakeScrollView(Transform parent, string name, Vector2 anchor, Vector2 pivot,
                              Vector2 pos, Vector2 size, bool horizontal)
    {
        var rt = Fixed(parent, name, anchor, pivot, pos, size);
        AddImage(rt.gameObject, new Color(0f, 0f, 0f, 0.001f)); // raycast target bg for scroll
        var scroll = rt.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = horizontal;
        scroll.vertical = !horizontal;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        // Viewport
        var viewport = Stretch(rt, "Viewport", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var vpImg = AddImage(viewport.gameObject, new Color(0, 0, 0, 0.001f));
        vpImg.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll.viewport = viewport;

        // Content
        var contentGo = new GameObject("Content", typeof(RectTransform));
        contentGo.transform.SetParent(viewport, false);
        var contentRt = contentGo.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 0f);
        scroll.content = contentRt;
        return scroll;
    }

    // -------------------------------------------------------------- utility

    void SectionHeading(Transform root, string title, string subtitle)
    {
        Text(root, "SectionTitle", title, 28, Color.white,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 210f),
            new Vector2(1200f, 44f), TextAnchor.MiddleLeft, FontStyle.Bold);
        Text(root, "SectionSubtitle", subtitle, 16, MutedText,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 178f),
            new Vector2(1200f, 32f), TextAnchor.MiddleLeft, FontStyle.Normal);
    }

    void ClearContent(Transform content)
    {
        if (content == null) return;
        foreach (Transform child in content)
            Destroy(child.gameObject);
    }

    void AddLayoutElement(GameObject go, float minHeight)
    {
        var el = go.AddComponent<UnityEngine.UI.LayoutElement>();
        el.minHeight = minHeight;
    }
}