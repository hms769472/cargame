using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// One-shot scene builder for the endless driving prototype.
/// Run it from the Unity CLI with:
///   unity command script run -- --file AgentScripts/PrototypeSceneBuilder.cs --entry PrototypeSceneBuilder.Build
/// It creates materials, the car (from primitives), road spawner, audio, beat
/// systems, stunt tracker, environment, UI and chase camera, then saves the scene.
/// </summary>
public static class PrototypeSceneBuilder
{
    const string ScenePath = "Assets/Scenes/EndlessDrive.unity";
    const string MatDir = "Assets/Materials";

    public static void Build()
    {
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets", "Scenes");

        var roadMat = MakeLit("Road", new Color(0.16f, 0.17f, 0.19f), null, 0.15f, 0f);
        var laneMat = MakeLit("LaneLight", new Color(0.05f, 0.8f, 1f), new Color(0.1f, 0.9f, 1.8f), 0.5f, 0f);
        var carMat = MakeLit("CarBody", new Color(0.85f, 0.12f, 0.1f), null, 0.65f, 0.2f);
        var cabinMat = MakeLit("CarCabin", new Color(0.07f, 0.08f, 0.11f), null, 0.85f, 0.3f);
        var wheelMat = MakeLit("Wheel", new Color(0.04f, 0.04f, 0.045f), null, 0.25f, 0f);
        var groundMat = MakeLit("Ground", new Color(0.16f, 0.32f, 0.16f), null, 0.1f, 0f);
        var trailMat = MakeParticle("CarTrail", new Color(0.2f, 0.9f, 1f, 0.8f));

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // Camera
        var cam = Camera.main;
        if (cam == null)
        {
            var camGO = new GameObject("Main Camera");
            camGO.tag = "MainCamera";
            cam = camGO.AddComponent<Camera>();
            camGO.AddComponent<AudioListener>();
        }
        cam.fieldOfView = 62f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 700f;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.transform.position = new Vector3(0f, 5f, -10f);
        cam.transform.rotation = Quaternion.Euler(12f, 0f, 0f);

        // Directional light
        var light = UnityEngine.Object.FindAnyObjectByType<Light>();
        if (light != null)
        {
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }

        // Atmosphere
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.0075f;
        RenderSettings.fogColor = new Color(0.55f, 0.7f, 0.9f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.6f);

        var game = new GameObject("Game");

        // ---- Car (primitives) ----
        var car = new GameObject("Car");
        car.transform.SetParent(game.transform, false);

        var body = MakeBox("Body", car.transform, new Vector3(0f, 0.75f, 0f), new Vector3(2.0f, 0.6f, 4.0f), carMat);
        MakeBox("Cabin", car.transform, new Vector3(0f, 1.28f, -0.35f), new Vector3(1.55f, 0.55f, 1.8f), cabinMat);
        MakeBox("Spoiler", car.transform, new Vector3(0f, 1.2f, 1.75f), new Vector3(1.9f, 0.1f, 0.45f), cabinMat);

        var wFL = MakeWheel("Wheel_FL", car.transform, new Vector3(-0.98f, 0.4f, 1.3f), wheelMat);
        var wFR = MakeWheel("Wheel_FR", car.transform, new Vector3(0.98f, 0.4f, 1.3f), wheelMat);
        var wRL = MakeWheel("Wheel_RL", car.transform, new Vector3(-0.98f, 0.4f, -1.3f), wheelMat);
        var wRR = MakeWheel("Wheel_RR", car.transform, new Vector3(0.98f, 0.4f, -1.3f), wheelMat);

        var ps = MakeTrail(car.transform, trailMat);

        var cc = car.AddComponent<CarController>();
        cc.SetBody(body.transform);
        cc.SetWheels(new[] { wFL.transform, wFR.transform, wRL.transform, wRR.transform });
        cc.roadHalfWidth = 9.3f;
        cc.edgeBuffer = 1.2f;

        var pulseGO = new GameObject("BeatLight");
        pulseGO.transform.SetParent(car.transform, false);
        pulseGO.transform.localPosition = new Vector3(0f, 1.7f, 0f);
        var pl = pulseGO.AddComponent<Light>();
        pl.type = LightType.Point;
        pl.range = 14f;
        pl.color = new Color(0.2f, 0.9f, 1f);
        pl.intensity = 0.5f;

        // ---- Road ----
        var road = new GameObject("Road");
        road.transform.SetParent(game.transform, false);
        var rs = road.AddComponent<RoadSpawner>();
        rs.car = car.transform;
        rs.roadMaterial = roadMat;
        rs.laneLightMaterial = laneMat;
        rs.roadWidth = 20f;
        rs.segmentLength = 20f;
        rs.aheadCount = 8;
        rs.behindCount = 2;

        // ---- Ground ----
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.SetParent(game.transform, false);
        ground.transform.position = new Vector3(0f, -0.16f, 0f);
        ground.transform.localScale = new Vector3(200f, 1f, 200f);
        ground.GetComponent<Renderer>().sharedMaterial = groundMat;
        UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());
        rs.ground = ground.transform;

        // ---- Audio ----
        var audioGO = new GameObject("Audio");
        audioGO.transform.SetParent(game.transform, false);
        var src = audioGO.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = true;
        src.spatialBlend = 0f;
        src.volume = 0.6f;

        var music = audioGO.AddComponent<ProceduralMusic>();
        music.bpm = 120;
        music.bars = 8;
        music.volume = 0.6f;
        music.playOnStart = true;

        // ---- Beat ----
        var beatGO = new GameObject("Beat");
        beatGO.transform.SetParent(game.transform, false);
        var beat = beatGO.AddComponent<BeatSync>();
        beat.source = src;
        beat.music = music;
        beat.bpm = 120.0;

        // ---- Stunts ----
        var stuntGO = new GameObject("Stunts");
        stuntGO.transform.SetParent(game.transform, false);
        var stunts = stuntGO.AddComponent<StuntTracker>();
        stunts.car = cc;
        stunts.beat = beat;

        // ---- Environment ----
        var envGO = new GameObject("Environment");
        envGO.transform.SetParent(game.transform, false);
        var env = envGO.AddComponent<BeatEnvironment>();
        env.beat = beat;
        env.laneLightMaterial = laneMat;
        env.particleSystems = new[] { ps };
        env.pulseLight = pl;

        // ---- UI ----
        var uiGO = new GameObject("UI");
        uiGO.transform.SetParent(game.transform, false);
        var ui = uiGO.AddComponent<GameUI>();
        ui.car = cc;
        ui.stunts = stunts;
        ui.beat = beat;

        // ---- Chase camera ----
        var chase = cam.gameObject.AddComponent<ChaseCamera>();
        chase.target = car.transform;
        chase.offset = new Vector3(0f, 4.6f, -9.5f);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[PrototypeSceneBuilder] Built " + ScenePath);
    }

    static void EnsureFolder(string parent, string child)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + child))
            AssetDatabase.CreateFolder(parent, child);
    }

    static Material MakeLit(string name, Color baseColor, Color? emission, float smoothness, float metallic)
    {
        string path = MatDir + "/" + name + ".mat";
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        var m = new Material(shader) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);

        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    static Material MakeParticle(string name, Color color)
    {
        string path = MatDir + "/" + name + ".mat";
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

        var m = new Material(shader) { name = name };
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);

        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    static GameObject MakeBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static GameObject MakeWheel(string name, Transform parent, Vector3 localPos, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        go.transform.localScale = new Vector3(0.8f, 0.25f, 0.8f);
        go.GetComponent<Renderer>().sharedMaterial = mat;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static ParticleSystem MakeTrail(Transform parent, Material mat)
    {
        var go = new GameObject("BoostParticles");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0.35f, -2.1f);

        var ps = go.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = 0.7f;
        main.startSpeed = 3.5f;
        main.startSize = 0.35f;
        main.startColor = new Color(0.2f, 0.9f, 1f, 0.85f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;

        var emission = ps.emission;
        emission.rateOverTime = 4f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 15f;
        shape.radius = 0.15f;
        shape.rotation = new Vector3(0f, 180f, 0f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.2f, 0.9f, 1f), 0f),
                new GradientColorKey(new Color(0.6f, 0.35f, 1f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.9f, 0f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = grad;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;

        return ps;
    }
}