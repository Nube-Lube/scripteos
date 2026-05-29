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
        ChargeAt,
        //ChargeAway, // temporarily removed
        ZigZag, // temporarily removed from rotation
        StraightWithStutter, // temporarily removed from rotation
        //AdvanceUpMap, // temporarily removed
        RushDown,
        ErraticTeleport, // temporarily removed from rotation
        VanishAppearCycle // temporarily removed from rotation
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

    // Strafe direction: +1 = clockwise offset, -1 = counter-clockwise offset.
    // Flips automatically when the agent hits a map boundary so it doesn't get stuck.
    private int strafeDirection = 1;
    // How close (in world units) the agent must be to a boundary before we consider it "stuck".
    private const float boundaryMargin = 1.5f;
    // Cooldown to prevent rapid flipping when lingering near a boundary.
    private float strafeFlipCooldown = 0f;
    private const float strafeFlipCooldownDuration = 0.5f;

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
        strafeDirection = 1;
        strafeFlipCooldown = 0f;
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
            // Skip temporarily removed behaviors
            if (behavior == BackboneBehaviorType.ErraticTeleport
                || behavior == BackboneBehaviorType.VanishAppearCycle
                || behavior == BackboneBehaviorType.ZigZag
                || behavior == BackboneBehaviorType.StraightWithStutter)
                continue;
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

    /// Returns true when the agent is within boundaryMargin of any map edge.
    /// Boundaries must match the clamping logic in movementScript.FixedUpdate().
    private bool IsNearMapBoundary()
    {
        float x = transform.position.x;
        float z = transform.position.z;

        if (testAgent.shootScript.aiTrainingMode)
        {
            float worldOffset = testAgent.shootScript.world * 200f;
            float minX = worldOffset;
            float maxX = 30f + worldOffset;
            float minZ = 0f;
            float maxZ = 30f;
            return x <= minX + boundaryMargin || x >= maxX - boundaryMargin
                || z <= minZ + boundaryMargin || z >= maxZ - boundaryMargin;
        }
        else
        {
            return x <= 0f + boundaryMargin || x >= 20f - boundaryMargin
                || z <= 0f + boundaryMargin || z >= 32f - boundaryMargin;
        }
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

    /// RushDown: hold ammo and charge at the enemy until within 12 tiles,
    /// then move straight in and spam all shots.
    /// 50% chance to approach diagonally (flanking) instead of charging straight.
    private void DoRushDownBehavior()
    {
        float distToEnemy = Vector3.Distance(transform.position, testAgent.GetEnemyPosition());

        if (distToEnemy > 12f)
        {
            // --- Approach phase: hold ammo, charge toward the enemy ---

            // 50% chance to approach diagonally for a flank angle
            if (rng.Next(2) == 0)
            {
                // Diagonal approach: offset ±45° from direct line to enemy
                float flankSign = (rng.Next(2) == 0) ? 1f : -1f;
                MoveTowardEnemyWithOffset(45f * flankSign);
            }
            else
            {
                // Straight charge
                MoveTowardEnemyWithOffset(0f);
            }

            // Hold ammo — do NOT shoot while closing distance
            testAgent.shooting = false;
        }
        else
        {
            // --- Attack phase: within 12 tiles, move straight in and spam shots ---

            // Move directly toward the enemy
            MoveTowardEnemyWithOffset(0f);

            // Spam all available ammo
            AimAndShootAtEnemy();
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
                activeBehavior = RandomNonAdvanceBehavior();
                behaviorTimer = 0f;
            }
        }

        switch (activeBehavior)
        {
            case BackboneBehaviorType.ChargeAt:
                MoveTowardEnemyWithOffset(0f);
                break;
    
            case BackboneBehaviorType.Strafe:
            {
                // If we're stuck against a map boundary, flip strafe direction (with cooldown)
                strafeFlipCooldown -= Time.fixedDeltaTime;
                if (IsNearMapBoundary() && strafeFlipCooldown <= 0f)
                {
                    strafeDirection *= -1;
                    strafeFlipCooldown = strafeFlipCooldownDuration;
                }
    
                float distToEnemy = Vector3.Distance(transform.position, testAgent.GetEnemyPosition());
                if (distToEnemy > 14f)
                    MoveTowardEnemyWithOffset(0f); // too far — charge in
                else if (distToEnemy < 12f)
                    MoveTowardEnemyWithOffset(90f * strafeDirection); // close enough — strafe
                else
                    MoveTowardEnemyWithOffset(90f * strafeDirection); // hysteresis band — keep current (strafe)
                break;
            }
    
            case BackboneBehaviorType.RushDown:
                DoRushDownBehavior();
                break;
    
            case BackboneBehaviorType.ZigZag:
                MoveZigZag();
                break;
    
            case BackboneBehaviorType.StraightWithStutter:
                MoveStraightWithStutter();
                break;
    
        }
    
        // RushDown handles its own shooting; all other behaviors shoot normally
        if (activeBehavior != BackboneBehaviorType.RushDown)
            AimAndShootAtEnemy();
    }
}
