using UnityEngine;

/// <summary>
/// Makes the environment react to the beat: pulses the shared emissive lane-light
/// material, the car's point light, and the particle emission rate.
/// </summary>
[DisallowMultipleComponent]
public class BeatEnvironment : MonoBehaviour
{
    public BeatSync beat;
    public Material laneLightMaterial;
    public ParticleSystem[] particleSystems;
    public Light pulseLight;

    [Header("Emission")]
    public Color emissionColor = new Color(0.1f, 0.85f, 1f);
    public float minEmission = 0.6f;
    public float maxEmission = 5.5f;

    [Header("Particles")]
    public float minRate = 4f;
    public float maxRate = 90f;

    [Header("Light")]
    public float minLight = 0.4f;
    public float maxLight = 5f;

    void Update()
    {
        float p = beat != null ? beat.Pulse : 0f;

        if (laneLightMaterial != null)
        {
            if (!laneLightMaterial.IsKeywordEnabled("_EMISSION"))
            {
                laneLightMaterial.EnableKeyword("_EMISSION");
                laneLightMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            laneLightMaterial.SetColor("_EmissionColor",
                emissionColor * Mathf.Lerp(minEmission, maxEmission, p));
        }

        if (particleSystems != null)
        {
            for (int i = 0; i < particleSystems.Length; i++)
            {
                var ps = particleSystems[i];
                if (ps == null) continue;
                var em = ps.emission;
                em.rateOverTime = Mathf.Lerp(minRate, maxRate, p);
            }
        }

        if (pulseLight != null)
            pulseLight.intensity = Mathf.Lerp(minLight, maxLight, p);
    }
}