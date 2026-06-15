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
        StrafeApproach, // strafe while still moving towards the enemy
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

    // Random movement speed bonus for backbone-controlled agents.
    // Rolled once per episode: 0% to +100% (i.e. multiplier in [1.0, 2.0]).
    private float speedMultiplier = 1f;

    // Store the original spd so we can restore it when the episode ends
    private float originalSpd = 0f;
    private bool originalSpdSaved = false;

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

    // Tracks whether the agent is currently within 14 Z-tiles of the enemy.
    // Resets when the agent moves out of range, allowing a new reposition roll
    // each time the agent re-enters the 14-tile Z range.
    private bool wasWithinZRange = false;
    // Prevents re-rolling every frame while staying inside the range —
    // set true once the snap decision (yes or no) has been made for this visit.
    private bool lateralRepositionResolved = false;

    // Strafe direction: +1 = clockwise offset, -1 = counter-clockwise offset.
    // Flips automatically when the agent hits a map boundary so it doesn't get stuck,
    // and also on a timed interval so the agent doesn't circle forever.
    private int strafeDirection = 1;

    // How close (in world units) the agent must be to a boundary before we consider it "stuck".
    private const float boundaryMargin = 1.5f;

    // Cooldown to prevent rapid flipping when lingering near a boundary.
    private float strafeFlipCooldown = 0f;
    private const float strafeFlipCooldownDuration = 0.5f;

    // Timed strafe direction change: flip every few seconds even if not at boundary.
    private float strafeTimer = 0f;
    private float strafeFlipInterval = 3f; // seconds between direction flips

    // TODO: remove this when you add smoothing, but keep for now i guess.
    private float erraticTimer = 0f;
    private float nextTeleportTime = 0f;

    // =========================
    // Predictive aiming
    // =========================

    // 50% of episodes use predictive aiming
    private bool usePredictiveAim;

    // how far ahead to extrapolate (seconds)
    // Increased from 0.5s — with the corrected velocityToWorldUnits, this now
    // produces a visible lead offset at typical combat distances.
    private const float predictiveAimTime = 1.5f;

    // The velocity from movementScript is a running accumulator with 0.5x damping.
    // The actual world-space displacement per frame is velocity / 2600.
    // At 60 fps the world-space velocity per second is velocity * 60 / 2600.
    // However, the raw velocity values are small (typically 0–5 after damping),
    // so we need a much larger multiplier to produce a meaningful prediction offset.
    // Empirically, multiplying by 10 gives good lead-aim at typical combat ranges.
    // aimMult is rolled randomly per episode (0.02–0.06) to vary prediction strength.
    private float aimMult = 0.04f;
    private float velocityToWorldUnits => 60f / 2600f * 10f * aimMult;
    // Predictive aim strength multiplier:
    // 0 = aim straight at enemy (no prediction),
    // 1 = normal prediction,
    // 2 = double the prediction offset
    public float predictiveAimStrength = 0f;

    private void Awake()
    {
        if (testAgent == null)
            testAgent = GetComponent<TestAgent>();
    }

    // Reset the thing
    public void ResetBehaviorState()
    {
        wasWithinZRange = false;
        lateralRepositionResolved = false;
        originalPositionSaved = false;
        strafeDirection = 1;
        strafeFlipCooldown = 0f;
        strafeTimer = 0f;
        strafeFlipInterval = UnityEngine.Random.Range(2f, 5f);
    
        // Roll a random speed bonus for this episode: +0% to +100%
        speedMultiplier = 1f + UnityEngine.Random.value * 0.25f;
    
        // Only apply the speed bonus if this agent is actually backbone-controlled
        if (testAgent != null && testAgent.backboneControlled && testAgent.moveScript != null)
        {
            if (!originalSpdSaved)
            {
                originalSpd = Mathf.Abs(testAgent.moveScript.spd);
                originalSpdSaved = true;
            }
            // Apply the speed bonus by modifying spd directly
            float sign = testAgent.moveScript.spd >= 0f ? 1f : -1f;
            testAgent.moveScript.spd = originalSpd * speedMultiplier * sign;
        }
    
        // Roll aimMult per episode: random between 0.02 and 0.06
        aimMult = UnityEngine.Random.Range(0.02f, 0.06f);

        // decide once per episode
        usePredictiveAim = UnityEngine.Random.value < 0.7f;
    }
    
    /// Restore the original spd when the agent is no longer backbone-controlled
    /// or when the episode ends. Called from TestAgent.OnEpisodeBegin for
    /// non-backbone agents, and when backboneControlled flips to false.
    public void RestoreOriginalSpd()
    {
        if (originalSpdSaved && testAgent != null && testAgent.moveScript != null)
        {
            float sign = testAgent.moveScript.spd >= 0f ? 1f : -1f;
            testAgent.moveScript.spd = originalSpd * sign;
            originalSpdSaved = false;
        }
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

    // =========================
    // Team-aware movement
    // =========================

    /// Team sign: team 1 faces the opposite direction, so horizontal and vertical
    /// inputs need to be flipped to produce the correct world-space motion.
    private float TeamSign =>
        (testAgent.shootScript != null && testAgent.shootScript.team == 1) ? -1f : 1f;

    // =========================
    // Arena X bounds
    // =========================

    /// Returns the arena X bounds (minX, maxX) for the agent's current world.
    private void GetArenaXBounds(out float minX, out float maxX)
    {
        if (testAgent.shootScript.aiTrainingMode)
        {
            float worldOffset = testAgent.shootScript.world * 200f;
            minX = worldOffset;
            maxX = 30f + worldOffset;
        }
        else
        {
            minX = 0f;
            maxX = 20f;
        }
    }

    // =========================
    // Lateral repositioning
    // =========================

    /// When the backbone agent comes within 14 tiles of the enemy in the Z direction,
    /// there is a 50% chance it will snap its X position to the opposite side of the
    /// arena from the enemy (e.g. if the enemy is on the right side, move to the very
    /// left of the arena bounds). This encourages the ML agent to fight properly when
    /// facing the enemy horizontally/diagonally instead of only in the Z direction.
    ///
    /// The reposition is evaluated once per "visit" — when the agent leaves the 14-tile
    /// Z range and comes back in, a new 50% roll is made.
    private void TryLateralReposition()
    {
        Vector3 enemyPos = testAgent.GetEnemyPosition();
        float zDist = Mathf.Abs(transform.position.z - enemyPos.z);
        bool nowWithinRange = zDist <= 14f;

        // Track transitions: when the agent leaves the 14-tile Z range, reset flags
        // so that a new roll is made on the next entry.
        if (!nowWithinRange)
        {
            wasWithinZRange = false;
            lateralRepositionResolved = false;
            return;
        }

        // Just entered the range (or still inside but not yet resolved)
        if (lateralRepositionResolved) return; // already decided for this visit

        // 50% chance to reposition
        if (UnityEngine.Random.value >= 0.5f)
        {
            // Decided not to reposition this time — mark resolved so we don't re-roll
            lateralRepositionResolved = true;
            wasWithinZRange = true;
            return;
        }

        GetArenaXBounds(out float minX, out float maxX);

        // Determine which side of the arena the enemy is on relative to center
        float centerX = (minX + maxX) / 2f;
        bool enemyOnRight = enemyPos.x >= centerX;

        // Snap to the opposite side: small offset inward from the wall
        float margin = 0.5f; // stay slightly inside the boundary
        float targetX = enemyOnRight ? minX + margin : maxX - margin;

        Vector3 pos = transform.position;
        pos.x = targetX;
        transform.position = pos;

        lateralRepositionResolved = true;
        wasWithinZRange = true;
    }

    /// Write horizontal/vertical movement with the team-direction correction applied.
    /// Speed bonus is handled via moveScript.spd, so we just write normal [-1,1] values.
    private void SetMovement(float h, float v)
    {
        float s = TeamSign;
        testAgent.moveScript.horizontal = h * s;
        testAgent.moveScript.vertical = v * s;
    }

    // From RandomNonAdvanceBehavior(), some more descriptive variables.
    // Just chooses which deterministic behavior to do
    private BackboneBehaviorType RandomNonAdvanceBehavior()
    {
        var behaviors = Enum.GetValues(typeof(BackboneBehaviorType));

        List<BackboneBehaviorType> behavings =
            new List<BackboneBehaviorType>();

        foreach (BackboneBehaviorType behavior in behaviors)
        {
            // Skip temporarily removed behaviors
            if (
                behavior == BackboneBehaviorType.ErraticTeleport
                || behavior == BackboneBehaviorType.VanishAppearCycle
                || behavior == BackboneBehaviorType.ZigZag
                || behavior == BackboneBehaviorType.StraightWithStutter
            )
                continue;

            behavings.Add(behavior);
        }

        return behavings[rng.Next(behavings.Count)];
    }

    /// Move towards the enemy but not *exactly* towards the enemy
    private void MoveTowardEnemyWithOffset(float baseAngleOffset)
    {
        Vector3 toEnemy =
            (testAgent.GetEnemyPosition() - transform.position).normalized;

        Vector3 dir =
            Quaternion.Euler(
                0,
                baseAngleOffset + UnityEngine.Random.Range(-10f, 10f),
                0
            ) * toEnemy;

        SetMovement(
            dir.x >= 0f ? 1f : -1f,
            dir.z >= 0f ? 1f : -1f
        );
    }

    /// Returns true when the agent is within boundaryMargin of any map edge.
    private bool IsNearMapBoundary()
    {
        float x = transform.position.x;
        float z = transform.position.z;

        if (testAgent.shootScript.aiTrainingMode)
        {
            float worldOffset =
                testAgent.shootScript.world * 200f;

            float minX = worldOffset;
            float maxX = 30f + worldOffset;

            float minZ = 0f;
            float maxZ = 30f;

            return
                x <= minX + boundaryMargin
                || x >= maxX - boundaryMargin
                || z <= minZ + boundaryMargin
                || z >= maxZ - boundaryMargin;
        }
        else
        {
            return
                x <= 0f + boundaryMargin
                || x >= 20f - boundaryMargin
                || z <= 0f + boundaryMargin
                || z >= 32f - boundaryMargin;
        }
    }

    /// Move towards the enemy but zigzag
    private void MoveZigZag()
    {
        Vector3 toEnemy =
            (testAgent.GetEnemyPosition() - transform.position).normalized;

        if (behaviorTimer % 1.0f > 0.5f)
        {
            zigzagDirection =
                Quaternion.Euler(
                    0,
                    90 *
                    (
                        UnityEngine.Random.value > 0.5f
                        ? 1
                        : -1
                    )
                    + UnityEngine.Random.Range(-10f, 10f),
                    0
                ) * toEnemy;
        }

        SetMovement(
            zigzagDirection.x >= 0f ? 1f : -1f,
            zigzagDirection.z >= 0f ? 1f : -1f
        );
    }

    private void MoveStraightWithStutter()
    {
        Vector3 toEnemy =
            (testAgent.GetEnemyPosition() - transform.position).normalized;

        stutterCooldown -= Time.fixedDeltaTime;

        Vector3 dir =
            Quaternion.Euler(
                0,
                UnityEngine.Random.Range(-10f, 10f),
                0
            ) * toEnemy;

        if (stutterCooldown <= 0)
        {
            if (UnityEngine.Random.value < 0.3f)
            {
                SetMovement(0f, 0f);
            }

            stutterCooldown = 0.5f;
        }
        else
        {
            SetMovement(
                dir.x >= 0f ? 1f : -1f,
                dir.z >= 0f ? 1f : -1f
            );
        }
    }

    private void DoErraticTeleportBehavior()
    {
        erraticTimer += Time.fixedDeltaTime;

        // frantic movement — no team flip needed here since these are already random
        // speed bonus is handled via moveScript.spd, so just write normal [-1,1] values
        testAgent.moveScript.horizontal =
            UnityEngine.Random.Range(-1f, 1f);
    
        testAgent.moveScript.vertical =
            UnityEngine.Random.Range(-1f, 1f);

        // small jitter teleports
        if (erraticTimer >= nextTeleportTime)
        {
            float jitterX =
                UnityEngine.Random.Range(-1f, 1f);

            float jitterZ =
                UnityEngine.Random.Range(-1f, 1f);

            transform.position +=
                new Vector3(jitterX, 0f, jitterZ);

            nextTeleportTime =
                erraticTimer +
                UnityEngine.Random.Range(0.2f, 0.6f);
        }

        // occasional big blinks
        if (UnityEngine.Random.value < 0.02f)
        {
            Vector3 blink =
                new Vector3(
                    UnityEngine.Random.Range(-3f, 3f),
                    0f,
                    UnityEngine.Random.Range(-3f, 3f)
                );

            transform.position += blink;
        }
    }

    /// StrafeApproach: move towards the enemy while strafing sideways.
    /// Combines forward pressure with lateral movement to dodge shots while closing distance.
    /// The strafe angle is smaller than pure Strafe (30-50° instead of 90°) so the agent
    /// still advances. Direction flips on boundary hits and a timed interval.
    private void DoStrafeApproachBehavior()
    {
        strafeFlipCooldown -= Time.fixedDeltaTime;
        strafeTimer += Time.fixedDeltaTime;

        // Timed direction flip every few seconds
        if (strafeTimer >= strafeFlipInterval)
        {
            strafeDirection *= -1;
            strafeTimer = 0f;
            strafeFlipInterval = UnityEngine.Random.Range(2f, 5f);
        }

        if (IsNearMapBoundary() && strafeFlipCooldown <= 0f)
        {
            strafeDirection *= -1;
            strafeFlipCooldown = strafeFlipCooldownDuration;
        }

        // Strafe angle: 30-50° offset gives lateral dodge while still approaching
        float strafeAngle = UnityEngine.Random.Range(30f, 50f) * strafeDirection;

        MoveTowardEnemyWithOffset(strafeAngle);
    }

    /// RushDown: hold ammo and charge at the enemy until within 12 tiles,
    /// then move straight in and spam all shots.
    private void DoRushDownBehavior()
    {
        float distToEnemy =
            Vector3.Distance(
                transform.position,
                testAgent.GetEnemyPosition()
            );

        if (distToEnemy > 12f)
        {
            // 50% chance to approach diagonally
            if (rng.Next(2) == 0)
            {
                float flankSign =
                    (rng.Next(2) == 0) ? 1f : -1f;

                MoveTowardEnemyWithOffset(
                    60f * flankSign
                );
            }
            else
            {
                MoveTowardEnemyWithOffset(0f);
            }

            // hold fire
            testAgent.shooting = false;
        }
        else
        {
            MoveTowardEnemyWithOffset(0f);

            AimAndShootAtEnemy();
        }
    }

    // =========================
    // AIMING
    // =========================
    private void AimAndShootAtEnemy()
    {
        Vector3 targetPosition =
            testAgent.GetEnemyPosition();

        // =========================
        // Predictive aiming
        // =========================
        if (usePredictiveAim && predictiveAimStrength > 0f)
        {
            Vector3 enemyVelocity =
                testAgent.GetEnemyVelocityUnnormalized();

            // Convert velocity to world units/sec, then extrapolate ahead.
            // predictiveAimStrength scales the offset (1 = normal, 2 = double, etc.)
            targetPosition +=
                enemyVelocity * velocityToWorldUnits * predictiveAimTime * predictiveAimStrength;

            // small imperfection
            targetPosition +=
                new Vector3(
                    UnityEngine.Random.Range(-0.1f, 0.1f),
                    0f,
                    UnityEngine.Random.Range(-0.1f, 0.1f)
                );
        }

        // =========================
        // Aim calculation
        // =========================
        Vector3 aimDirection =
            targetPosition - transform.position;

        float baseAngle =
            aimDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(
                aimDirection,
                Vector3.up
            ).eulerAngles.y
            : transform.eulerAngles.y;

        // predictive aim is more accurate
        float offset =
            usePredictiveAim
            ? UnityEngine.Random.Range(-0f, 0f)
            : UnityEngine.Random.Range(-2f, 2f);

        float passAngle =
            baseAngle +
            offset -
            (
                testAgent.shootScript.team == 1
                ? 180f
                : 0f
            );

        passAngle =
            Mathf.Repeat(passAngle, 360f);

        testAgent.shooting = true;
        testAgent.shootScript.AIFire(
            passAngle,
            1,
            offset
        );
    }

    /// AI to disappear and reappear with a different behavior
    private void DoVanishAppearCycleBehavior()
    {
        if (
            testAgent.moveScript == null
            || testAgent.shootScript == null
        )
            return;

        int teamDir =
            (testAgent.shootScript.team == 0)
            ? 1
            : 1;

        float phaseDuration =
            2f + UnityEngine.Random.Range(0f, 3f);

        behaviorTimer += Time.fixedDeltaTime;

        // anchored phase
        if (behaviorTimer < phaseDuration)
        {
            float baseZ =
                (testAgent.shootScript.team == 0)
                ? 72f
                : -40f;

            transform.position =
                new Vector3(
                    transform.position.x,
                    0f,
                    baseZ
                );

            testAgent.moveScript.horizontal = 0f;
            testAgent.moveScript.vertical = 0f;

            testAgent.shooting = false;
        }
        else
        {
            // active phase
            if (behaviorTimer < phaseDuration + 3f)
            {
                if (!testAgent.farDummy)
                {
                    float xOffset =
                        UnityEngine.Random.Range(-10f, 10f);

                    Vector3 offset =
                        new Vector3(
                            xOffset,
                            0f,
                            13f * teamDir
                        );

                    transform.position += offset;

                    testAgent.farDummy = true;

                    activeBehavior =
                        RandomNonAdvanceBehavior();

                    behaviorTimer = 0f;
                }
            }
            else
            {
                testAgent.farDummy = false;
                behaviorTimer = 0f;
            }
        }
    }

    public void ExecuteBackboneBehavior()
    {
        if (testAgent == null)
            testAgent = GetComponent<TestAgent>();

        if (
            testAgent == null
            || testAgent.moveScript == null
            || testAgent.shootScript == null
        )
            return;

        // Try lateral reposition: snap to opposite arena side when within 14 Z tiles of enemy
        TryLateralReposition();

        // When the backbone agent is at the edge of the map, gain +25% bullet range
        // and +25% bullet hit range, and constantly shoot until out of range again
        bool atMapEdge = IsNearMapBoundary();
        if (atMapEdge)
        {
            testAgent.shootScript.rangeMultiplier = 1.25f;
            testAgent.shootScript.hitRangeMultiplier = 1.25f;
        }
        else
        {
            testAgent.shootScript.rangeMultiplier = 1f;
            testAgent.shootScript.hitRangeMultiplier = 1f;
        }

        if (testAgent.hybridMode)
        {
            hybridTimer += Time.fixedDeltaTime;

            if (hybridTimer >= hybridInterval)
            {
                activeBehavior =
                    RandomNonAdvanceBehavior();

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

            if (
                behaviorTimer >= behaviorDuration
                || (
                    activeBehavior ==
                    default(BackboneBehaviorType)
                    && behaviorTimer == 0f
                )
            )
            {
                activeBehavior =
                    RandomNonAdvanceBehavior();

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
                    strafeFlipCooldown -= Time.fixedDeltaTime;
                    strafeTimer += Time.fixedDeltaTime;
    
                    // Timed direction flip every few seconds
                    if (strafeTimer >= strafeFlipInterval)
                    {
                        strafeDirection *= -1;
                        strafeTimer = 0f;
                        strafeFlipInterval = UnityEngine.Random.Range(2f, 5f);
                    }
    
                    if (
                        IsNearMapBoundary()
                        && strafeFlipCooldown <= 0f
                    )
                    {
                        strafeDirection *= -1;
    
                        strafeFlipCooldown =
                        strafeFlipCooldownDuration;
                    }
    
                    float distToEnemy =
                    Vector3.Distance(
                        transform.position,
                        testAgent.GetEnemyPosition()
                    );
    
                    if (distToEnemy > 14f)
                    {
                        MoveTowardEnemyWithOffset(0f);
                    }
                    else
                    {
                        MoveTowardEnemyWithOffset(
                        90f * strafeDirection
                        );
                    }
    
                    break;
                }
    
            case BackboneBehaviorType.StrafeApproach:
    
                DoStrafeApproachBehavior();
    
                break;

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

        // At the map edge: always shoot constantly (even RushDown overrides to always fire)
        // Otherwise, RushDown handles its own shooting
        if (atMapEdge)
        {
            AimAndShootAtEnemy();
        }
        else if (
            activeBehavior !=
            BackboneBehaviorType.RushDown
        )
        {
            AimAndShootAtEnemy();
        }
    }
}