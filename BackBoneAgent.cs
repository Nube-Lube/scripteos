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

    /// Move towards the enemy but not *exactly* towards the enemy to dont get shot i guess
    private void MoveTowardEnemyWithOffset(float baseAngleOffset)
    {
        Vector3 toEnemy = (testAgent.GetEnemyPosition() - transform.position).normalized;
        Vector3 dir = Quaternion.Euler(0, baseAngleOffset + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        // must be a bit more verbose now
        testAgent.moveScript.horizontal = dir.x >= 0 ? 1 : -1;
        testAgent.moveScript.vertical = dir.z >= 0 ? 1 : -1;
    }

    /// Move towards the enemy but zigzag (improve documentation later)
    private void MoveZigZag()
    {
        Vector3 toEnemy = (testAgent.GetEnemyPosition() - transform.position).normalized;
        if (behaviorTimer % 1.0f > 0.5f)
            zigzagDirection = Quaternion.Euler(0, 90 * (UnityEngine.Random.value > 0.5f ? 1 : -1) + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        testAgent.moveScript.horizontal = zigzagDirection.x >= 0 ? 1 : -1;
        testAgent.moveScript.vertical = zigzagDirection.z >= 0 ? 1 : -1;
    }

    private void MoveStraightWithStutter()
    {
        Vector3 toEnemy = (testAgent.GetEnemyPosition() - transform.position).normalized;
        stutterCooldown -= Time.fixedDeltaTime;
        Vector3 dir = Quaternion.Euler(0, UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        if (stutterCooldown <= 0)
        {
            if (UnityEngine.Random.value < 0.3f)
            {
                testAgent.moveScript.horizontal = 0;
                testAgent.moveScript.vertical = 0;
            }
            stutterCooldown = 0.5f;
        }
        else
        {
            testAgent.moveScript.horizontal = dir.x >= 0 ? 1 : -1;
            testAgent.moveScript.vertical = dir.z >= 0 ? 1 : -1;
        }
    }

    /// TODO: Remove eventually?
    private void DoErraticTeleportBehavior()
    {
        erraticTimer += Time.fixedDeltaTime;

        // frantic movement
        testAgent.moveScript.horizontal = UnityEngine.Random.Range(-2, 2);
        testAgent.moveScript.vertical = UnityEngine.Random.Range(-2, 2);

        // small jitter teleports
        if (erraticTimer >= nextTeleportTime)
        {
            float jitterX = UnityEngine.Random.Range(-1f, 1f);
            float jitterZ = UnityEngine.Random.Range(-1f, 1f);
            transform.position += new Vector3(jitterX, 0f, jitterZ);

            nextTeleportTime = erraticTimer + UnityEngine.Random.Range(0.2f, 0.6f);
        }

        // occasional big blinks
        if (UnityEngine.Random.value < 0.02f)
        {
            Vector3 blink = new Vector3(
                UnityEngine.Random.Range(-3f, 3f),
                0f,
                UnityEngine.Random.Range(-3f, 3f)
            );
            transform.position += blink;
        }
    }
}
