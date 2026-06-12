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

    /// <summary>
    /// Velocity with the main character's movementScript.velocity subtracted,
    /// to account for the camera following the player.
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

            return velocity.normalized + _cachedMainMoveScript.velocity.normalized;
        }
    }

    // Cached references to avoid FindWithTag every frame
    private GameManager _cachedGameManager;
    private movementScript _cachedMainMoveScript;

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

        Gizmos.color = Color.green;
        Gizmos.DrawLine(transform.position, transform.position + drawVel * debugVelocityLineScale);
    }
}
