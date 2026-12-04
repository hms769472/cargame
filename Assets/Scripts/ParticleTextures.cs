using UnityEngine;

/// <summary>
/// Procedurally generated particle sprites (no art assets required).
/// </summary>
public static class ParticleTextures
{
    static Texture2D softCircle;

    /// <summary>Soft white radial gradient, used as a billboard alpha mask.</summary>
    public static Texture2D SoftCircle
    {
        get
        {
            if (softCircle != null) return softCircle;

            const int size = 64;
            softCircle = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "SoftCircle",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) / radius;
                    float dy = (y - center) / radius;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a); // smoothstep for a soft edge
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            softCircle.SetPixels32(pixels);
            softCircle.Apply();
            return softCircle;
        }
    }
}
