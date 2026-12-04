using UnityEngine;

[ExecuteInEditMode]
public class SceneStyler : MonoBehaviour
{
    public Color sunColor = new Color(1f, 0.6f, 0.3f);
    public Color fogColor = new Color(0.6f, 0.4f, 0.5f);
    public Color ambientColor = new Color(0.15f, 0.2f, 0.25f); // Thoda dark

    void OnValidate() { ApplyStyle(); }
    void Start() { ApplyStyle(); }

    void ApplyStyle()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.005f;
        RenderSettings.fogColor = fogColor;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = ambientColor;

        Light[] lights = FindObjectsByType<Light>();
        foreach (Light l in lights)
        {
            if (l.type == LightType.Directional)
            {
                l.color = sunColor;
                l.intensity = 1.5f;
                l.transform.rotation = Quaternion.Euler(15f, -30f, 0f);
                l.shadows = LightShadows.Soft;
                break;
            }
        }
    }
}

