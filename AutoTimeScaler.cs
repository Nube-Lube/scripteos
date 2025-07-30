/*using System;
using UnityEngine;

[CLSCompliant(false)]
public class AutoTimeScaler : MonoBehaviour
{
    [Tooltip("Set your base physics tick (usually 0.02 for 50Hz)")]
    public float baseFixedDelta = 0.02f;

    [Tooltip("If true, adjusts fixedDeltaTime when timeScale changes")]
    public bool autoAdjust = true;

    private float lastTimeScale;
    public float timeScale;

    void Awake()
    {
        timeScale = 1f; // Default time scale
        lastTimeScale = Time.timeScale;
        AdjustFixedDelta();
    }

    void Update()
    {
        if (autoAdjust && Time.timeScale != lastTimeScale)
        {
            AdjustFixedDelta();
            lastTimeScale = Time.timeScale;
        }
        //Time.timeScale = timeScale;
    }

    private void AdjustFixedDelta()
    {
        if (Time.timeScale > 0)
        {
            Time.fixedDeltaTime = baseFixedDelta / Time.timeScale;
            Debug.Log($"[AutoTimeScaler] timeScale = {Time.timeScale}, fixedDeltaTime = {Time.fixedDeltaTime}");
        }
    }
}*/
