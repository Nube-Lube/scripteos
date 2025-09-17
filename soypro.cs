using Mirror.BouncyCastle.Asn1.Mozilla;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CLSCompliant(false)]
public class soypro : MonoBehaviour
{
    public Vector3 velocity;
    public Vector3 lastPos;
    public int updates;
    public float updateTime;

    [Tooltip("Use this delta time instead of Time.deltaTime for velocity calculation")]
    public float customDeltaTime = 0.05f; // default 20ms

    void Start()
    {
        updates = 0;
        lastPos = transform.position;
        updateTime = Time.time;
    }

    public void UpdatePosition(Vector3 newPos)
    {
        Vector3 delta = newPos - lastPos;
        float deltaTime = customDeltaTime;

        if (delta.magnitude < 0.0001f)
        {
            velocity = Vector3.zero;
        }
        else
        {
            // Compute velocity
            velocity = delta / deltaTime;

            // If magnitude exceeds 3, cap it while preserving direction
/*            if (velocity.magnitude > 3f)
            {
                velocity = velocity.normalized * 3f;
            }*/
        }

        lastPos = newPos;
        updateTime = Time.time;
        updates++;

        Debug.DrawLine(transform.position, transform.position + velocity * 10, Color.cyan, 0.3f);
    }
}
