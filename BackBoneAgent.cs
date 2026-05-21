using JetBrains.Annotations;
using Mirror.BouncyCastle.Asn1.Mozilla;
using System;
using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using Unity.VisualScripting;
using UnityEditor;
using UnityEngine;

/// Deterministic brain
/// it can directly read the world state and outputs like TestAgent did but not now
[CLSCompliant(false)]
public class BackBoneAgent : MonoBehaviour
{
    public TestAgent testAgent;

    // a bunch of states that were there so yea
    private float behaviorTimer = 0f;
    private const float behaviorDuration = 30f;
    private Vector3 zigzagDirection;
    private float stutterCooldown = 0f;
    private float hybridTimer = 0f;
    private const float hybridInterval = 2f;
    private System.Random rng = new System.Random();
    private Vector3 originalPosition;
    private bool originalPositionSaved = false;

    // TODO: remove this when you add smoothing, but keep for now i guess.
    private float erraticTimer = 0f;
    private float nextTeleportTime = 0f;

    private void Awake()
    {
        if (testAgent == null)
            testAgent = GetComponent<TestAgent>();
    }

    // Reset the thing
    public void ResetBehaviorState()
    {
        originalPositionSaved = false;
    }

    /// Kept the same, move it back to the original position if it has one
    public void RestoreOriginalPositionIfNeeded()
    {
        if (originalPositionSaved)
        {
            transform.position = originalPosition;
            originalPositionSaved = false;
        }
    }

    // From RandomNonAdvanceBehavior(), some more descriptive variables.
    // Just chooses which deterministic behavior to do
    private TestAgent.BackboneBehaviorType RandomNonAdvanceBehavior()
    {
        var behaviors = Enum.GetValues(typeof(TestAgent.BackboneBehaviorType));
        List<TestAgent.BackboneBehaviorType> behavings = new List<TestAgent.BackboneBehaviorType>();
        foreach (TestAgent.BackboneBehaviorType behavior in behaviors)
        {
            behavings.Add(behavior);
        }
        return behavings[rng.Next(behavings.Count)];
    }
}
