using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class CarSound : MonoBehaviour
{
    public CarController carController;
    private AudioSource engineSource;
    private float basePitch = 0.8f;

    void Start()
    {
        engineSource = GetComponent<AudioSource>();
        if (carController == null) carController = GetComponentInParent<CarController>();
        
        // Agar koi audio clip nahi hai, toh hum ek simple procedural engine sound generate karenge
        if (engineSource.clip == null)
        {
            engineSource.clip = CreateEngineSound();
            engineSource.loop = true;
        }
        engineSource.Play();
    }

    void Update()
    {
        if (carController != null)
        {
            // Speed ke hisab se engine ki awaz (pitch) barhayen
            float speedPercent = Mathf.Clamp01(Mathf.Abs(carController.Speed) / carController.maxSpeed);
            engineSource.pitch = Mathf.Lerp(0.5f, 2.0f, speedPercent);
            engineSource.volume = Mathf.Lerp(0.2f, 0.8f, speedPercent);
        }
    }

    AudioClip CreateEngineSound()
    {
        int sampleRate = 44100;
        float[] samples = new float[sampleRate]; // 1 second loop
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / sampleRate;
            // Low frequency engine rumble (sawtooth wave)
            samples[i] = (Mathf.PingPong(t * 50f, 1f) * 2f - 1f) * 0.5f; 
        }
        AudioClip clip = AudioClip.Create("Engine", samples.Length, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
