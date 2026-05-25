using System;
using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;

/// Deterministic brain
/// it can directly read the world state and outputs like TestAgent did but not now
[CLSCompliant(false)]
public class BackBoneAgent : MonoBehaviour
{
    public TestAgent testAgent;

    // CHANGE: moved from TestAgent because this enum is deterministic-brain state.
    public enum BackboneBehaviorType
    {
        Strafe,
        //ChargeAt,       // temporarily removed
        //ChargeAway,     // temporarily removed
        ZigZag,
        StraightWithStutter,
        //AdvanceUpMap,   // temporarily removed
        ErraticTeleport,
        VanishAppearCycle
    }

    // CHANGE: moved from TestAgent because the currently active deterministic behavior
    // belongs to the deterministic brain, not the ML wrapper.
    public BackboneBehaviorType activeBehavior;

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
    // CHANGE: copied from TestAgent.RandomNonAdvanceBehavior().
    private BackboneBehaviorType RandomNonAdvanceBehavior()
    {
        var behaviors = Enum.GetValues(typeof(BackboneBehaviorType));
        List<BackboneBehaviorType> behavings = new List<BackboneBehaviorType>();
        foreach (BackboneBehaviorType behavior in behaviors)
        {
            behavings.Add(behavior);
        }
        return behavings[rng.Next(behavings.Count)];
    }

    /// Move towards the enemy but not *exactly* towards the enemy to dont get shot i guess
    // CHANGE: copied from TestAgent.MoveTowardEnemyWithOffset().
    private void MoveTowardEnemyWithOffset(float baseAngleOffset)
    {
        Vector3 toEnemy = (testAgent.GetEnemyPosition() - transform.position).normalized;
        Vector3 dir = Quaternion.Euler(0, baseAngleOffset + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        // must be a bit more verbose now
        testAgent.moveScript.horizontal = dir.x >= 0 ? 1f : -1f;
        testAgent.moveScript.vertical = dir.z >= 0 ? 1f : -1f;
    }

    /// Move towards the enemy but zigzag (improve documentation later)
    // CHANGE: copied from TestAgent.MoveZigZag().
    private void MoveZigZag()
    {
        Vector3 toEnemy = (testAgent.GetEnemyPosition() - transform.position).normalized;
        if (behaviorTimer % 1.0f > 0.5f)
            zigzagDirection = Quaternion.Euler(0, 90 * (UnityEngine.Random.value > 0.5f ? 1 : -1) + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        testAgent.moveScript.horizontal = zigzagDirection.x >= 0 ? 1f : -1f;
        testAgent.moveScript.vertical = zigzagDirection.z >= 0 ? 1f : -1f;
    }

    // CHANGE: copied from TestAgent.MoveStraightWithStutter().
    private void MoveStraightWithStutter()
    {
        Vector3 toEnemy = (testAgent.GetEnemyPosition() - transform.position).normalized;
        stutterCooldown -= Time.fixedDeltaTime;
        Vector3 dir = Quaternion.Euler(0, UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        if (stutterCooldown <= 0)
        {
            if (UnityEngine.Random.value < 0.3f)
            {
                testAgent.moveScript.horizontal = 0f;
                testAgent.moveScript.vertical = 0f;
            }
            stutterCooldown = 0.5f;
        }
        else
        {
            testAgent.moveScript.horizontal = dir.x >= 0 ? 1f : -1f;
            testAgent.moveScript.vertical = dir.z >= 0 ? 1f : -1f;
        }
    }

    /// TODO: Remove eventually?
    // CHANGE: copied from TestAgent.DoErraticTeleportBehavior().
    private void DoErraticTeleportBehavior()
    {
        erraticTimer += Time.fixedDeltaTime;

        // frantic movement
        testAgent.moveScript.horizontal = UnityEngine.Random.Range(-1f, 1f);
        testAgent.moveScript.vertical = UnityEngine.Random.Range(-1f, 1f);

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

    // TODO: write documentation later
    // CHANGE: copied from TestAgent.AimAndShootAtEnemy().
    private void AimAndShootAtEnemy()
    {
        Vector3 enemyDirection = testAgent.GetEnemyPosition() - transform.position;
        float baseAngle = enemyDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(enemyDirection, Vector3.up).eulerAngles.y
            : transform.eulerAngles.y;
        float offset = UnityEngine.Random.Range(-15f, 15f);
        float passAngle = baseAngle + offset - (testAgent.shootScript.team == 1 ? 180f : 0f);
        passAngle = Mathf.Repeat(passAngle, 360f);

        testAgent.shooting = true;
        testAgent.shootScript.AIFire(passAngle, 1, offset);
    }

    /* AdvanceUpMap behavior temporarily removed
    private void DoAdvanceUpMapBehavior()
    {
        if (!originalPositionSaved)
        {
            originalPosition = transform.position;
            originalPositionSaved = true;

            int enemyTeam = -1;
            if (enemyAgent != null)
            {
                var es = enemyAgent.GetComponent<shootScript>();
                if (es != null) enemyTeam = es.team;
            }

            if (enemyTeam == -1)
            {
                enemyTeam = (shootScript != null && shootScript.team == 0) ? 1 : 0;
            }

            // --- NEW BEHAVIOR, but only chosen ONCE ---
            if (UnityEngine.Random.value < 0.5f)
            {
                // 50% chance: place 72 tiles away in a random direction
                float angle = UnityEngine.Random.Range(0f, 360f);
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 18f;
                transform.position = originalPosition + offset;
            }
            else
            {
                // 50% chance: keep the original "advance up map" straight positioning
                float targetZ = (enemyTeam == 0) ? 40f : -8f;
                transform.position = new Vector3(transform.position.x, 0f, targetZ);
            }

            // Reset movement so they don't slide
            if (moveScript != null)
            {
                moveScript.velocity = Vector3.zero;
                moveScript.move = Vector3.zero;
                moveScript.horizontal = 0;
                moveScript.vertical = 0;
            }

            farDummy = true;
            shooting = false;
        }

        // Timer control (unchanged)
        behaviorTimer += Time.fixedDeltaTime;
        if (behaviorTimer >= behaviorDuration)
        {
            farDummy = false;
            RestoreOriginalPositionIfNeeded();
            behaviorTimer = 0f;
            activeBehavior = RandomNonAdvanceBehavior();
            hybridTimer = 0f;
        }
    }
    */

    /// AI to disappear and reappear with a different behavior for chaos
    /// TODO: Function could be improved?
    // CHANGE: copied from TestAgent.DoVanishAppearCycleBehavior().
    private void DoVanishAppearCycleBehavior()
    {
        if (testAgent.moveScript == null || testAgent.shootScript == null) return;

        int teamDir = (testAgent.shootScript.team == 0) ? 1 : 1; // team 0 moves +Z, team 1 moves -Z
        float phaseDuration = 2f + UnityEngine.Random.Range(0f, 3f); // 2–5 seconds active
        behaviorTimer += Time.fixedDeltaTime;

        // First few seconds = anchored phase
        if (behaviorTimer < phaseDuration)
        {
            // Hold steady at AdvanceUpMap anchor
            float baseZ = (testAgent.shootScript.team == 0) ? 72f : -40f;
            transform.position = new Vector3(transform.position.x, 0f, baseZ);

            testAgent.moveScript.horizontal = 0f;
            testAgent.moveScript.vertical = 0f;
            testAgent.shooting = false;
        }
        else
        {
            // Now teleport into the "active" phase
            if (behaviorTimer < phaseDuration + 3f)
            {
                if (!testAgent.farDummy)
                {
                    float xOffset = UnityEngine.Random.Range(-10f, 10f);
                    Vector3 offset = new Vector3(xOffset, 0f, 13f * teamDir);
                    transform.position += offset;
                    testAgent.farDummy = true;

                    // pick a random regular play behavior for the reappear window
                    activeBehavior = RandomNonAdvanceBehavior();
                    behaviorTimer = 0f; // reset timer so sub-behavior runs cleanly
                }
            }
            else
            {
                // After active phase ends, reset and repeat vanish phase
                testAgent.farDummy = false;
                behaviorTimer = 0f;
            }
        }
    }

    // CHANGE: copied from TestAgent.ExecuteBackboneBehavior().
    public void ExecuteBackboneBehavior()
    {
        // add a guard here to prevent testagent from being nothing or else all breaks
        if (testAgent == null)
            testAgent = GetComponent<TestAgent>();
        if (testAgent == null || testAgent.moveScript == null || testAgent.shootScript == null) return;

        if (testAgent.hybridMode)
        {
            hybridTimer += Time.fixedDeltaTime;
            if (hybridTimer >= hybridInterval)
            {
                activeBehavior = RandomNonAdvanceBehavior();
                hybridTimer = 0f;
                behaviorTimer = 0f;
                if (testAgent.farDummy)
                {
                    testAgent.farDummy = false;
                    RestoreOriginalPositionIfNeeded();
                }
            }
        }
        else
        {
            behaviorTimer += Time.fixedDeltaTime;
            if (behaviorTimer >= behaviorDuration || activeBehavior == default(BackboneBehaviorType) && behaviorTimer == 0f)
            {
                if (UnityEngine.Random.value < 0.5f)
                    activeBehavior = BackboneBehaviorType.VanishAppearCycle;//(BackboneBehaviorType)rng.Next(Enum.GetNames(typeof(BackboneBehaviorType)).Length);
                else
                    activeBehavior = (BackboneBehaviorType)rng.Next(Enum.GetNames(typeof(BackboneBehaviorType)).Length);
                behaviorTimer = 0f;
            }
        }

        switch (activeBehavior)
        {
            // ChargeAt, ChargeAway, AdvanceUpMap temporarily removed

            case BackboneBehaviorType.Strafe:
                MoveTowardEnemyWithOffset(90f);
                break;

            case BackboneBehaviorType.ZigZag:
                MoveZigZag();
                break;

            case BackboneBehaviorType.StraightWithStutter:
                MoveStraightWithStutter();
                break;

            case BackboneBehaviorType.ErraticTeleport:
                DoErraticTeleportBehavior();
                break;

            case BackboneBehaviorType.VanishAppearCycle:
                DoVanishAppearCycleBehavior();
                return;

        }

        AimAndShootAtEnemy();
    }
}
