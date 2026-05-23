using Mirror.BouncyCastle.Asn1.Mozilla;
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

        Debug.DrawLine(transform.position, transform.position + velocity * 10, Color.cyan, 0.3f);
    }
}
