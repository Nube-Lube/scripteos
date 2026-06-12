using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CLSCompliant(false)]
public class soypro : MonoBehaviour
{
    public Vector3 velocity;
    // unsmoothed velocity is available for debug
    public Vector3 rawVelocity;
    public Vector3 lastPos;
    public int updates;
    public float updateTime;

    [Tooltip("Use this delta time instead of Time.deltaTime for velocity calculation")]
    public float customDeltaTime = 0.05f; // default 20ms
    // CHANGE: keep position estimates raw but at least motion looks less jittery
    [SerializeField] private float velocitySmoothingFactor = 0.25f;

    [Header("Debug")]
    [Tooltip("Draw a red line from this object's position in the direction of its camera-relative velocity")]
    public bool debugDrawVelocity = true;

    [Tooltip("Length multiplier for the debug velocity line")]
    public float debugVelocityLineScale = 3f;

    [Header("Camera-Relative Velocity")]
    [Tooltip("Base divisor for main character velocity contribution (1 = full, 100 = 1%)")]
    public float baseVelocityDivisor = 100f;

    [Tooltip("Acceleration threshold above which the main character influence starts reducing")]
    public float accelDampenThreshold = 5f;

    [Tooltip("How strongly acceleration reduces the main character velocity influence (higher = faster falloff)")]
    public float accelDampenStrength = 5.5f;

    /// <summary>
    /// Velocity with the main character's movementScript.velocity added (divided by baseVelocityDivisor),
    /// to account for the camera following the player. When the main character's velocity is
    /// rapidly changing (high acceleration), its influence is further reduced so jittery
    /// camera movement doesn't distort the relative velocity.
    /// </summary>
    public Vector3 cameraRelativeVelocity
    {
        get
        {
            if (_cachedGameManager == null)
                _cachedGameManager = GameObject.FindWithTag("GameManager")?.GetComponent<GameManager>();

            if (_cachedGameManager == null || _cachedGameManager.mainCharacter == null)
                return velocity;

            // Lazy-resolve movementScript (object persists, just cache once)
            if (_cachedMainMoveScript == null)
                _cachedMainMoveScript = _cachedGameManager.mainCharacter.GetComponent<movementScript>();

            if (_cachedMainMoveScript == null)
                return velocity;

            Vector3 mainCharVel = _cachedMainMoveScript.velocity;
            float mainCharAccel = (mainCharVel - _prevMainCharVel).magnitude / customDeltaTime;
            _prevMainCharVel = mainCharVel;

            // Compute a divisor that increases (less influence) when acceleration is high
            // At zero acceleration, divisor = baseVelocityDivisor
            // As acceleration rises above the threshold, divisor increases proportionally
            float effectiveDivisor = baseVelocityDivisor;
            if (mainCharAccel > accelDampenThreshold)
            {
                // Exponential dampening: divisor grows with excess acceleration
                float excessAccel = mainCharAccel - accelDampenThreshold;
                effectiveDivisor = baseVelocityDivisor * (1f + accelDampenStrength * excessAccel);
            }

            return velocity + mainCharVel / effectiveDivisor;
        }
    }

    // Cached references to avoid FindWithTag every frame
    private GameManager _cachedGameManager;
    private movementScript _cachedMainMoveScript;
    private Vector3 _prevMainCharVel;

    void Start()
    {
        updates = 0;
        lastPos = transform.position;
        updateTime = Time.time;
    }

    // CHANGE: compute raw position but smooth velocity
    public void UpdatePosition(Vector3 newPos)
    {
        Vector3 delta = newPos - lastPos;
        float deltaTime = customDeltaTime;
        // CHANGE
        rawVelocity = delta.magnitude < 0.0001f ? Vector3.zero : delta / deltaTime;

        // CHANGE
        if (updates == 0)
            velocity = rawVelocity;
        else
            velocity = Vector3.Lerp(velocity, rawVelocity, velocitySmoothingFactor);

        lastPos = newPos;
        updateTime = Time.time;
        updates++;

        // Debug.DrawLine(transform.position, transform.position + velocity * 10, Color.cyan, 0.3f);
    }

    void OnDrawGizmos()
    {
        if (!debugDrawVelocity) return;

        Vector3 drawVel = cameraRelativeVelocity;
        if (drawVel.sqrMagnitude < 0.0001f) return;

        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.position, transform.position + drawVel * debugVelocityLineScale);
    }
}
