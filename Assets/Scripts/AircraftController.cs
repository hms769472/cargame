#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using UnityEngine;

/// <summary>
/// Minimal aircraft flight controller. Attach to a GameObject with a Rigidbody
/// and colliders. This is NOT wired into the existing driving game's input or
/// spawning systems; it is provided as a starting point for the imported
/// FA-18E model. The existing CarController/vehicle pipeline is untouched.
/// Uses the Input System when available, legacy Input otherwise.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AircraftController : MonoBehaviour
{
    public float thrust = 40f;
    public float pitchSpeed = 45f;
    public float rollSpeed = 60f;
    public float yawSpeed = 30f;
    public float liftCoefficient = 0.5f;

    Rigidbody rb;

    void Awake() { rb = GetComponent<Rigidbody>(); }

    void FixedUpdate()
    {
        float pitch, roll, yaw;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        pitch = kb != null ? (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f) : 0f;
        roll = kb != null ? (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f) : 0f;
        yaw = kb != null ? (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f) : 0f;
#else
        pitch = Input.GetAxis("Vertical");
        roll = Input.GetAxis("Horizontal");
        yaw = Input.GetAxis("Yaw");
#endif

        rb.AddForce(transform.forward * thrust, ForceMode.Force);
        rb.AddForce(transform.up * (rb.linearVelocity.magnitude * liftCoefficient), ForceMode.Force);
        rb.AddTorque(transform.right * (pitch * pitchSpeed), ForceMode.Force);
        rb.AddTorque(transform.forward * (-roll * rollSpeed), ForceMode.Force);
        rb.AddTorque(transform.up * (yaw * yawSpeed), ForceMode.Force);

        // Simple drag
        rb.linearVelocity *= 0.995f;
        rb.angularVelocity *= 0.98f;
    }
}
