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
    // Start is called before the first frame update
    void Start()
    {
        updates = 0;
        lastPos = transform.position;
        updateTime = Time.time;
    }

    public void UpdatePosition(Vector3 newPos)
    {
        if (Vector3.Distance(newPos, lastPos) < 0.001f)
            return;
        float deltaTime = Time.time - updateTime;

        if (updates > 0 && Vector3.Distance(lastPos, newPos) < 2f && deltaTime > 0f)
        {
            velocity = (newPos - lastPos) / deltaTime;
        }
        else
        {
            velocity = Vector3.zero;
        }

        lastPos = newPos;
        updateTime = Time.time;
        updates++;
        Debug.DrawLine(transform.position, transform.position + velocity * 100, Color.cyan, 0.3f);

    }

}
