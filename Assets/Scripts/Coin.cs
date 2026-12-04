using UnityEngine;

/// <summary>
/// A single floating, spinning coin.
///
/// Collection uses a distance check against the player car (and also supports
/// trigger colliders), so it works regardless of how the project's rigidbody
/// / collider setup is configured.
/// </summary>
[DisallowMultipleComponent]
public class Coin : MonoBehaviour
{
    public int value = 10;
    public float spinSpeed = 180f;
    public float bobAmplitude = 0.12f;
    public float bobFrequency = 2f;
    public float collectRadius = 1.8f;

    [Tooltip("Assigned by the CoinSpawner. Falls back to the first CarController.")]
    public Transform car;

    /// <summary>Distance along the road where this coin sits (used for recycling).</summary>
    public float pathS;

    /// <summary>Raised once when the coin is collected.</summary>
    public System.Action<Coin> onCollected;

    Vector3 basePos;
    bool collected;

    void Start()
    {
        basePos = transform.position;

        if (car == null)
        {
            var cc = Object.FindAnyObjectByType<CarController>();
            if (cc != null) car = cc.transform;
        }
    }

    void Update()
    {
        if (collected) return;

        // Spin around the world up axis so the disc reads as a coin.
        transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);

        // Gentle bob so it feels alive.
        float y = basePos.y + Mathf.Sin(Time.time * bobFrequency + basePos.z) * bobAmplitude;
        transform.position = new Vector3(basePos.x, y, basePos.z);

        // Fallback proximity pickup (ignores Y, so it works even while airborne).
        if (car != null && IsNear(car.position))
            Collect();
    }

    void OnTriggerEnter(Collider other)
    {
        if (collected) return;
        if (other.GetComponentInParent<CarController>() != null)
            Collect();
    }

    bool IsNear(Vector3 carPos)
    {
        float dx = carPos.x - transform.position.x;
        float dz = carPos.z - transform.position.z;
        return dx * dx + dz * dz <= collectRadius * collectRadius;
    }

    void Collect()
    {
        if (collected) return;
        collected = true;
        onCollected?.Invoke(this);
        Destroy(gameObject);
    }
}