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

[CLSCompliant(false)]
public class TestAgent : Agent
{
    public bool naughty;
    public AgentIdentity agentIdentity;
    public shootScript shootScript;
    public movementScript moveScript;
    public GameObject enemyAgent;
    public movementScript enemyMoveScript;
    public string notes;
    public bool shooting;
    public int state;
    public float horizontal, vertical;
    public float aim;
    public float sightRange;
    // --- Persistent enemy bullet references ---
    public bulletScript[] enemyBullets = new bulletScript[3]; // references to enemy's 3 persistent bullets
    private bool enemyBulletsResolved = false;

    public GameObject nearestBullet; // kept for notes/debugging
    public BackBoneAgent backboneAgent; // CHANGE: require backbone agent

    // MOVED 2
    // private float behaviorTimer = 0f;
    // private const float behaviorDuration = 30f;
    // private Vector3 zigzagDirection;
    // private float stutterCooldown = 0f;
    private Vector3 relPos, relDir, enemyVel, myVel, rel, vel;
    public bool farDummy = false;

    // Circle modes — random chance per episode to either lock or spawn agents in a circle
    public bool circleLocked = false; // agents are confined to the circle
    public bool circleSpawnOnly = false; // agents spawn in the circle but can leave
    public Vector3 circleCenter; // world-space center (accounts for world offset)
    public float circleRadius;
    private const float CIRCLE_LOCK_CHANCE = 1.00f; // 25% chance: locked inside circle
    private const float CIRCLE_SPAWN_ONLY_CHANCE = 0.0f; // 25% chance: spawn in circle but free to leave
    private const float CIRCLE_CENTER_X_LOCAL = 10f; // local x within the world
    private const float CIRCLE_CENTER_Z = 16f;
    private const float CIRCLE_RADIUS_MIN = 15f;
    private const float CIRCLE_RADIUS_MAX = 15.5f;

    // Static shared circle state — keyed by world so each world's agent pair
    // gets its own independent circle params regardless of initialization order.
    private static Dictionary<int, int> sharedCircleEpisode = new Dictionary<int, int>();
    private static Dictionary<int, bool> sharedCircleLocked = new Dictionary<int, bool>();
    private static Dictionary<int, bool> sharedCircleSpawnOnly = new Dictionary<int, bool>();
    private static Dictionary<int, float> sharedCircleRadius = new Dictionary<int, float>();
    private static Dictionary<int, Vector3> sharedCircleCenter = new Dictionary<int, Vector3>();
    private static Dictionary<int, int> sharedCircleInitCount = new Dictionary<int, int>();

    // Dummy enemy state — used when enemyAgent is null, consistent with CollectObservations
    private Vector3 dummyEnemyPos;
    private Vector3 dummyEnemyVel;
    private bool dummyEnemyGenerated = false;

    // Last-known-position tracking: when enemy disappears, extrapolate 25% further for 3 seconds
    private bool hadEnemyLastFrame = false;
    private Vector3 lastKnownEnemyPos;
    private Vector3 lastKnownEnemyVel;
    private float lastKnownEnemyTime = -999f;
    private const float lastKnownGraceDuration = 3f; // seconds to keep extrapolating after enemy disappears

    /// <summary>
    /// Returns the enemy position. When the enemy just disappeared (out of Z range),
    /// extrapolates 50% further in the last known direction for 3 seconds before
    /// falling back to a distant dummy position.
    /// </summary>
    public Vector3 GetEnemyPosition()
    {
        if (enemyAgent != null)
            return enemyAgent.transform.position;

        // Enemy is gone — check if we're still in the grace period
        float timeSinceLost = Time.time - lastKnownEnemyTime;
        if (hadEnemyLastFrame && timeSinceLost < lastKnownGraceDuration)
        {
            // Extrapolate: last known position + 50% of the direction from us to them
            Vector3 dir = (lastKnownEnemyPos - transform.position).normalized;
            float lastDist = Vector3.Distance(transform.position, lastKnownEnemyPos);
            return lastKnownEnemyPos + dir * (lastDist * 0.5f);
        }

        // Grace period expired — use distant dummy
        if (!dummyEnemyGenerated)
        {
            dummyEnemyPos = transform.position + new Vector3(0, 0, 40);
            dummyEnemyGenerated = true;
        }
        return dummyEnemyPos;
    }

    /// <summary>
    /// Returns the enemy velocity. During the grace period after enemy disappears,
    /// returns the last known velocity. After that, returns a random normalized velocity.
    /// </summary>
    public Vector3 GetEnemyVelocity()
    {
        if (enemyAgent != null)
        {
            bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
            return useNormalObservations
                ? (enemyMoveScript != null ? enemyMoveScript.velocity.normalized : Vector3.zero)
                : (enemyAgent.GetComponent<soypro>() != null ? enemyAgent.GetComponent<soypro>().velocity.normalized : Vector3.zero);
        }

        // During grace period, keep using last known velocity
        float timeSinceLost = Time.time - lastKnownEnemyTime;
        if (hadEnemyLastFrame && timeSinceLost < lastKnownGraceDuration)
        {
            return lastKnownEnemyVel;
        }

        // Grace period expired — use random dummy velocity
        if (!dummyEnemyGenerated)
        {
            dummyEnemyVel = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0, UnityEngine.Random.Range(-1f, 1f)).normalized;
        }
        return dummyEnemyVel;
    }

    /// <summary>
    /// Track enemy presence and regenerate dummy values. Call once per fixed update.
    /// When enemy disappears, saves last known position/velocity and timestamps it.
    /// After the grace period (3s), falls back to distant dummy values.
    /// </summary>
    public void RefreshDummyEnemy()
    {
        if (enemyAgent != null)
        {
            // Save last known state every frame while enemy is visible
            lastKnownEnemyPos = enemyAgent.transform.position;
            bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
            lastKnownEnemyVel = useNormalObservations
                ? (enemyMoveScript != null ? enemyMoveScript.velocity.normalized : Vector3.zero)
                : (enemyAgent.GetComponent<soypro>() != null ? enemyAgent.GetComponent<soypro>().velocity.normalized : Vector3.zero);

            if (!hadEnemyLastFrame)
            {
                // Enemy just appeared — mark transition
                hadEnemyLastFrame = true;
            }
            dummyEnemyGenerated = false;
        }
        else
        {
            if (hadEnemyLastFrame)
            {
                // Enemy just disappeared — start grace period
                lastKnownEnemyTime = Time.time;
                hadEnemyLastFrame = false;
            }

            // Only generate distant dummy if grace period has expired
            float timeSinceLost = Time.time - lastKnownEnemyTime;
            if (timeSinceLost >= lastKnownGraceDuration)
            {
                dummyEnemyPos = transform.position + new Vector3(0, 0, UnityEngine.Random.value * 40 + 30);
                dummyEnemyVel = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0, UnityEngine.Random.Range(-1f, 1f)).normalized;
                dummyEnemyGenerated = true;
            }
        }
    }

    public bool backboneControlled = false, usingBackbone = true;
    // MOVED 2
    // public enum BackboneBehaviorType
    // {
    //     Strafe,
    //     //ChargeAt,       // temporarily removed
    //     //ChargeAway,     // temporarily removed
    //     ZigZag,
    //     StraightWithStutter,
    //     //AdvanceUpMap,   // temporarily removed
    //     ErraticTeleport,
    //     VanishAppearCycle
    // }

    // MOVED 2
    // public BackboneBehaviorType activeBehavior;

    public bool hybridMode = false;
    // MOVED 2
    // private float hybridTimer = 0f;
    // private const float hybridInterval = 2f;
    // private System.Random rng = new System.Random();

    // MOVED 2
    // private Vector3 originalPosition;
    // private bool originalPositionSaved = false;

    private DecisionRequester dr;
    private BehaviorParameters bp;

    // erratic control
    // MOVED 2
    // private float erraticTimer = 0f;
    // private float nextTeleportTime = 0f;
    public float aimAdjustment = 0f;

    private void Awake()
    {
        // CHANGE: use the backbone agent here
        dr = GetComponent<DecisionRequester>();
        bp = GetComponent<BehaviorParameters>();
        backboneAgent = GetComponent<BackBoneAgent>();
        if (backboneAgent == null)
            backboneAgent = gameObject.AddComponent<BackBoneAgent>();
        backboneAgent.testAgent = this;

        // --- Absolute heuristic override ---
        if (bp != null && bp.BehaviorType == BehaviorType.HeuristicOnly)
        {
            // Ignore any loaded model
            bp.Model = null;
            backboneControlled = false;
            usingBackbone = false;
        }
#if UNITY_EDITOR
        //backboneControlled = false;
        //usingBackbone = false;
#endif
    }


    private void FixedUpdate()
    {
        if (gameObject.tag != "player") return;

        bool visioning = shootScript.gameManager.visioning;
        if (visioning && bp.BehaviorType != BehaviorType.Default)
        {
            backboneControlled = false;
            bp.BehaviorType = BehaviorType.Default;
        }
        if (visioning) UpdateEnemy(visioning);
        if (!visioning) UpdateEnemy(visioning);
        RefreshDummyEnemy();
        if (backboneControlled)
        {
            // CHANGE: direct towards the new backbone class
            backboneAgent.ExecuteBackboneBehavior();
        }
        else
        {
            if (farDummy)
            {
                farDummy = false;
                // CHANGE: direct towards the new backbone class
                backboneAgent.RestoreOriginalPositionIfNeeded();
            }
        }

        if (farDummy)
        {
            farDummy = false;
            // CHANGE: direct towards the new backbone class
            backboneAgent.RestoreOriginalPositionIfNeeded();
        }
    }

    private GameObject[] cachedPlayers;
    private float playerCacheTimer = 0f;
    [SerializeField] private float playerCacheRefreshRate = 4f; // seconds between refreshes
    private Dictionary<GameObject, shootScript> shootScriptCache = new Dictionary<GameObject, shootScript>();

    private void UpdateEnemy(bool visioning)
    {
        if (gameObject.tag != "player")
        {
            enemyAgent = null;
            return;
        }

        // --- When visioning: do full real-time scan ---
        if (visioning)
        {
            float closestDist = float.MaxValue;
            GameObject closest = null;

            foreach (var e in GameObject.FindGameObjectsWithTag("enemy"))
            {
                if (e == null) continue;

                float dist = Vector3.SqrMagnitude(transform.position - e.transform.position);
                if (dist < closestDist)
                {
                    closestDist = dist;
                    closest = e;
                }
            }

            enemyAgent = closest;
            return;
        }

        // --- When NOT visioning: use cached player list ---
        playerCacheTimer -= Time.fixedDeltaTime;
        if (playerCacheTimer <= 0f || cachedPlayers == null)
        {
            cachedPlayers = GameObject.FindGameObjectsWithTag("player");
            playerCacheTimer = playerCacheRefreshRate;
            shootScriptCache.Clear(); // Clear cache when refreshing player list
        }

        enemyAgent = null;

        foreach (var p in cachedPlayers)
        {
            if (p == null || p == gameObject) continue;

            // Cache shootScript components
            if (!shootScriptCache.TryGetValue(p, out var es))
            {
                es = p.GetComponent<shootScript>();
                shootScriptCache[p] = es;
            }

            if (es != null && es.world == shootScript.world && es.team != shootScript.team && (backboneControlled || Math.Abs(es.transform.position.z - transform.position.z) < Mathf.Clamp(sightRange, 0, 1300)))
            {
                enemyAgent = p;
                if (enemyMoveScript == null)
                {
                    enemyMoveScript = enemyAgent.GetComponent<movementScript>();
                }
                break;
            }
        }
    }


    public override void OnEpisodeBegin()
    {
        shootScript.Reset();
        if (gameObject.tag != "player") return;
        dr.enabled = !backboneControlled;

        TestAgent a = this;
        shootScript.timer = Time.time + 40f;
        sightRange = 912;

        // --- Circle modes: lock or spawn-in-circle ---
        // Use static shared state keyed by world so each world's agent pair
        // gets its own independent circle params regardless of initialization order.
        int worldKey = shootScript.world;
        int thisEpisode = CompletedEpisodes;
        bool needsInit = !sharedCircleEpisode.ContainsKey(worldKey) || thisEpisode != sharedCircleEpisode[worldKey];
        if (needsInit)
        {
            // First agent in this world this episode — generate shared circle params
            sharedCircleEpisode[worldKey] = thisEpisode;
            float circleRoll = UnityEngine.Random.value;
            sharedCircleLocked[worldKey] = circleRoll < CIRCLE_LOCK_CHANCE;
            sharedCircleSpawnOnly[worldKey] = !sharedCircleLocked[worldKey] && circleRoll < CIRCLE_LOCK_CHANCE + CIRCLE_SPAWN_ONLY_CHANCE;
            if (sharedCircleLocked[worldKey] || sharedCircleSpawnOnly[worldKey])
            {
                sharedCircleRadius[worldKey] = UnityEngine.Random.Range(CIRCLE_RADIUS_MIN, CIRCLE_RADIUS_MAX);
                sharedCircleCenter[worldKey] = new Vector3(CIRCLE_CENTER_X_LOCAL + worldKey * 200f, 0f, CIRCLE_CENTER_Z);
            }
            sharedCircleInitCount[worldKey] = 0;
        }
    
        circleLocked = sharedCircleLocked[worldKey];
        circleSpawnOnly = sharedCircleSpawnOnly[worldKey];
        circleRadius = sharedCircleRadius[worldKey];
        circleCenter = sharedCircleCenter[worldKey];
    
        if (circleLocked || circleSpawnOnly)
        {
            // Spawn this agent at a random point inside the circle
            Vector2 offset2D = UnityEngine.Random.insideUnitCircle * circleRadius;
            transform.position = new Vector3(circleCenter.x + offset2D.x, 0f, circleCenter.z + offset2D.y);
        }

        // Normal backbone logic
        a.backboneControlled = UnityEngine.Random.value < 0.0f;
#if UNITY_EDITOR
        //a.backboneControlled = false;
#endif
        if (enemyAgent != null && enemyAgent.GetComponent<BehaviorParameters>()?.BehaviorType == BehaviorType.HeuristicOnly)
        {
            a.backboneControlled = false;
        }

        if (a.backboneControlled)
        {
            a.bp.BehaviorType = BehaviorType.HeuristicOnly;
        }
        else
        {
            a.bp.BehaviorType = BehaviorType.Default;
        }

        // Reset behavior state
        a.state = UnityEngine.Random.Range(0, 10);
        // CHANGE: you can have this /\
        // reset the backbone agent's behavior state
        backboneAgent.ResetBehaviorState();
        // MOVED 2
        // originalPositionSaved = false;
    }


    // MOVED
    // private BackboneBehaviorType RandomNonAdvanceBehavior()
    // {
    //     var values = Enum.GetValues(typeof(BackboneBehaviorType));
    //     List<BackboneBehaviorType> list = new List<BackboneBehaviorType>();
    //     foreach (BackboneBehaviorType v in values)
    //     {
    //         list.Add(v); // All remaining enum values are valid (ChargeAt, ChargeAway, AdvanceUpMap removed from enum)
    //     }
    //     return list[rng.Next(list.Count)];
    // }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (gameObject.tag != "player") return;

        if (backboneControlled)
        {
            // CHANGE: use the backbone class!!!
            return;
        }

        if (shootScript != null && moveScript != null)
        {
            // --- Movement (continuous: horizontal and vertical in [-1, 1]) ---
            moveScript.horizontal = actions.ContinuousActions[0];
            moveScript.vertical = actions.ContinuousActions[1];
            horizontal = actions.ContinuousActions[0];
            vertical = actions.ContinuousActions[1];
            aim = actions.ContinuousActions[2];
    
            // --- Shooting button ---
            shooting = actions.DiscreteActions[0] == 1;
    
    
            // --- Compute base angle to enemy ---
            float baseAngle = Quaternion.LookRotation(GetEnemyPosition() - transform.position, Vector3.up).eulerAngles.y;
            float rotationOffset = (naughty ? 180f : 0f);
            float desiredAngle = baseAngle + rotationOffset;
    
            // --- Apply continuous action[2] for aim adjustment ---
            aimAdjustment = 0f;
            if (actions.ContinuousActions.Length > 2)
            {
                // Continuous action normalized in [-1,1]
                float a = actions.ContinuousActions[2];
                //aimAdjustment = (1f - Mathf.Abs(a)) * 60f * Mathf.Sign(a);
                aimAdjustment = a * 0f;
                aimAdjustment += UnityEngine.Random.Range(-1f, 1f);
            }
    
            // --- Final angle accounting for team ---
            float passAngle = desiredAngle + aimAdjustment - (shootScript.team == 1 ? 180f : 0f);
            passAngle = Mathf.Repeat(passAngle, 360f);
    
    
            // --- Fire ---e
            shootScript.AIFire(passAngle, /*Input.GetKey(KeyCode.Space) ? 1 : */actions.DiscreteActions[0], aimAdjustment);
            // Add at the top of OnActionReceived, after reading actions
            float rawAction = 0f;
            if (actions.ContinuousActions.Length > 2)
            {
                rawAction = actions.ContinuousActions[2];
            }
            float clampedActionValue = Mathf.Clamp(rawAction, -1f, 1f);

        }
    }


    public override void CollectObservations(VectorSensor sensor)
    {
        notes = "";

        if (backboneControlled)
        {
            for (int i = 0; i < 24; i++)
                sensor.AddObservation(0f);
            return;
        }

        /*        float normalizedWorldX = (transform.position.x - (shootScript.world * 200f)) / 40f;
                sensor.AddObservation(normalizedWorldX);*/
        myVel = moveScript.smoothedVelocity.normalized;
        sensor.AddObservation(myVel.x);
        sensor.AddObservation(myVel.z);
        sensor.AddObservation(shootScript.ammo / 3f); // ammo
        /*         sensor.AddObservation(transform.forward.x);
                sensor.AddObservation(transform.forward.z); */
        /*         sensor.AddObservation(shootScript.distToSpawn / 100); // NEW - spawnpoint tracking */

        if (true)
        {
            relPos = GetEnemyPosition() - transform.position;
            sensor.AddObservation(relPos.x / 20f);
            sensor.AddObservation(relPos.z / 32f);
            /*             sensor.AddObservation(relPos.magnitude / 40f); */

            enemyVel = GetEnemyVelocity();

            /*             sensor.AddObservation(enemyVel.x);
                        sensor.AddObservation(enemyVel.z); */
            //sensor.AddObservation(1);

            relDir = relPos.normalized;
            /*             sensor.AddObservation(Vector3.Dot(myVel, relDir));
                        sensor.AddObservation(Vector3.Cross(myVel, relDir).y); */
        }

        // --- Resolve enemy bullet references from enemy's shootScript ---
        ResolveEnemyBullets();
    
        // --- Observe all 3 enemy persistent bullets ---
        const float bulletRewardConstant = 0.02f;
        nearestBullet = null; // for notes
        float nearestBulletDist = float.MaxValue;
    
        for (int i = 0; i < 3; i++)
        {
            bulletScript bul = enemyBullets[i];
            if (bul != null && (bul.state == bulletScript.BulletState.Flying || bul.state == bulletScript.BulletState.Stuck || bul.state == bulletScript.BulletState.Returning))
            {
                rel = transform.position - bul.transform.position;
                Vector3 bulletVel = bul.velocity.normalized;
    
                // Observations for this bullet
                sensor.AddObservation(1f); // bullet exists and is active
                sensor.AddObservation(rel.x / 20f);
                sensor.AddObservation(rel.z / 32f);
                sensor.AddObservation(bulletVel.x);
                sensor.AddObservation(bulletVel.z);
                sensor.AddObservation(rel.magnitude / 32f);
    
                // Reward: raycast prediction — punish the agent for being close to the
                // bullet's trajectory line, weighted by how soon the bullet reaches the
                // closest point on that line. The "raycast" is a straight line from the
                // bullet's current position along its velocity (no bounce prediction).
                Vector3 bulletPos = bul.transform.position;
                Vector3 bulletDir = bulletVel; // already normalized
                Vector3 bulletToAgent = transform.position - bulletPos;
                bulletToAgent.y = 0f;
    
                // Project agent position onto the bullet's ray (parameter t along the ray)
                float t = Vector3.Dot(bulletToAgent, bulletDir);
    
                // Only consider the forward direction of the ray (t > 0 means the bullet
                // is heading toward the agent's perpendicular foot)
                if (t > 0f)
                {
                    // Closest point on the ray to the agent
                    Vector3 closestPoint = bulletPos + bulletDir * t;
                    Vector3 agentToClosest = closestPoint - transform.position;
                    agentToClosest.y = 0f;
                    float perpDist = agentToClosest.magnitude;
    
                    // Time factor: how soon the bullet reaches the closest point.
                    // Use the bullet's actual speed (velocity magnitude, not normalized).
                    float bulletSpeed = bul.velocity.magnitude;
                    float timeToReach = (bulletSpeed > 0.0001f) ? t / bulletSpeed : 999f;
    
                    // Proximity: inverse perpendicular distance (closer = more dangerous)
                    // Capped to avoid division-by-zero or extreme values
                    float perpProximity = 1f / Mathf.Max(perpDist, 0.5f);
    
                    // Time weight: bullets arriving soon are more dangerous than far-future ones.
                    // Exponential decay so distant-future threats fade out smoothly.
                    float timeWeight = 1f / (1f + timeToReach * 2f);
    
                    // Punish proportional to proximity × time urgency
                    SafeAddReward(-perpProximity * timeWeight * bulletRewardConstant);
                }
                // If t <= 0, the bullet is moving away from the agent — no reward/punishment
    
                // Additional punishment: proximity to the bullet itself (distance squared)
                // Closer bullets are more dangerous — punish inversely proportional to dist²
                float distSq = rel.sqrMagnitude;
                float distSqProximity = 2f / Mathf.Max(distSq, 0.25f); // cap to avoid extreme values
                SafeAddReward(-distSqProximity * bulletRewardConstant);
    
                // Track nearest for notes
                if (rel.magnitude < nearestBulletDist)
                {
                    nearestBulletDist = rel.magnitude;
                    nearestBullet = bul.gameObject;
                }
    
                notes += $"\nBullet[{i}] relDist: {rel.magnitude:F2}";
            }
            else
            {
                // No active bullet in this slot — pad observations with zeros
                sensor.AddObservation(0f); // exists
                sensor.AddObservation(0f); // rel.x
                sensor.AddObservation(0f); // rel.z
                sensor.AddObservation(0f); // vel.x
                sensor.AddObservation(0f); // vel.z
                sensor.AddObservation(0f); // dist
            }
        }

        float normalizedHealth = shootScript.health / shootScript.maxHealth;
        sensor.AddObservation(Mathf.Clamp01(normalizedHealth));

        //#if UNITY_EDITOR
        notes += "\nDistance to Enemy: " + Vector3.Distance(transform.position, GetEnemyPosition());
        notes += "\nSpeed: " + ((int)(moveScript.smoothedVelocity.magnitude * 1000)) / 1000f;
        {
            Vector3 enemyPos = GetEnemyPosition();
            notes += "\nVelocity relative to enemy: " + ((int)(Vector3.Dot((enemyPos - transform.position).normalized, moveScript.smoothedVelocity.normalized) * 1000)) / 1000f + ", " + ((int)(Vector3.Cross((enemyPos - transform.position).normalized, moveScript.smoothedVelocity.normalized).magnitude * 1000)) / 1000f;
        }
        notes += "\nReward: " + Mathf.Round(GetCumulativeReward() * 1000) / 1000f;
        notes += "\nHealth: " + shootScript.health;
        notes += "\nDist to spawn: " + shootScript.distToSpawn;
        notes += "\nAmmo: " + shootScript.ammo;
        notes += (
$"\nMove(H:{horizontal}, V:{vertical}), " +
$"\nShoot:{shooting}, " +
$"\nAngle:{aim:F3}");
        notes += nearestBullet != null ? $"\nNearest Bullet at {nearestBulletDist:F2} units" : "\nNo Active Bullets";
        if (backboneControlled)
            notes += "\nMIND CONTROLLED";
        if (circleLocked) notes += $"\nCIRCLE LOCKED (r={circleRadius:F1})";
        if (circleSpawnOnly) notes += $"\nCIRCLE SPAWN (r={circleRadius:F1})";
        //#endif
    }


    /// <summary>
    /// Resolve references to the enemy agent's 3 persistent bullets.
    /// Called once per CollectObservations, but only does the expensive lookup once
    /// (re-resolves if enemy changes or references become stale).
    /// </summary>
    private void ResolveEnemyBullets()
    {
        // Try to resolve from enemyAgent's shootScript
        if (enemyAgent != null)
        {
            shootScript enemyShoot = enemyAgent.GetComponent<shootScript>();
            if (enemyShoot != null && enemyShoot.persistentBullets != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    enemyBullets[i] = enemyShoot.persistentBullets[i];
                }
                enemyBulletsResolved = true;
                return;
            }
        }

        // Enemy not available — clear references
        if (enemyBulletsResolved)
        {
            for (int i = 0; i < 3; i++)
                enemyBullets[i] = null;
            enemyBulletsResolved = false;
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var discrete = actionsOut.DiscreteActions;
        var cont = actionsOut.ContinuousActions;
        // Continuous movement: horizontal and vertical in [-1, 1]
        cont[0] = Input.GetAxis("Horizontal");  // left/right
        cont[1] = Input.GetAxis("Vertical");    // down/up
        // Continuous aim adjustment
        cont[2] = Input.mousePosition.x / Screen.width * 2f - 1f;
        // Discrete shoot
        discrete[0] = Input.GetMouseButton(0) ? 1 : 0;
    }

    // MOVED
    // private void ExecuteBackboneBehavior()
    // {
    //     if (moveScript == null || shootScript == null) return;

    //     if (hybridMode)
    //     {
    //         hybridTimer += Time.fixedDeltaTime;
    //         if (hybridTimer >= hybridInterval)
    //         {
    //             activeBehavior = RandomNonAdvanceBehavior();
    //             hybridTimer = 0f;
    //             behaviorTimer = 0f;
    //             if (farDummy)
    //             {
    //                 farDummy = false;
    //                 RestoreOriginalPositionIfNeeded();
    //             }
    //         }
    //     }
    //     else
    //     {
    //         behaviorTimer += Time.fixedDeltaTime;
    //         if (behaviorTimer >= behaviorDuration || activeBehavior == default(BackboneBehaviorType) && behaviorTimer == 0f)
    //         {
    //             if (UnityEngine.Random.value < 0.5f)
    //                 activeBehavior = BackboneBehaviorType.VanishAppearCycle;//(BackboneBehaviorType)rng.Next(Enum.GetNames(typeof(BackboneBehaviorType)).Length);
    //             else
    //                 activeBehavior = (BackboneBehaviorType)rng.Next(Enum.GetNames(typeof(BackboneBehaviorType)).Length);
    //             behaviorTimer = 0f;
    //         }
    //     }

    //     switch (activeBehavior)
    //     {
    //         // ChargeAt, ChargeAway, AdvanceUpMap temporarily removed

    //         case BackboneBehaviorType.Strafe:
    //             MoveTowardEnemyWithOffset(90f);
    //             break;

    //         case BackboneBehaviorType.ZigZag:
    //             MoveZigZag();
    //             break;

    //         case BackboneBehaviorType.StraightWithStutter:
    //             MoveStraightWithStutter();
    //             break;

    //         case BackboneBehaviorType.ErraticTeleport:
    //             DoErraticTeleportBehavior();
    //             break;

    //         case BackboneBehaviorType.VanishAppearCycle:
    //             DoVanishAppearCycleBehavior();
    //             return;

    //     }

    //     AimAndShootAtEnemy();
    // }

    // MOVED
    // private void MoveTowardEnemyWithOffset(float baseAngleOffset)
    // {
    //     Vector3 toEnemy = (GetEnemyPosition() - transform.position).normalized;
    //     Vector3 dir = Quaternion.Euler(0, baseAngleOffset + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
    //     moveScript.horizontal = dir.x >= 0 ? 1 : -1;
    //     moveScript.vertical = dir.z >= 0 ? 1 : -1;
    // }

    // MOVED
    // private void MoveZigZag()
    // {
    //     Vector3 toEnemy = (GetEnemyPosition() - transform.position).normalized;
    //     if (behaviorTimer % 1.0f > 0.5f)
    //         zigzagDirection = Quaternion.Euler(0, 90 * (UnityEngine.Random.value > 0.5f ? 1 : -1) + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
    //     moveScript.horizontal = zigzagDirection.x >= 0 ? 1 : -1;
    //     moveScript.vertical = zigzagDirection.z >= 0 ? 1 : -1;
    // }

    // MOVED
    // private void MoveStraightWithStutter()
    // {
    //     Vector3 toEnemy = (GetEnemyPosition() - transform.position).normalized;
    //     stutterCooldown -= Time.fixedDeltaTime;
    //     Vector3 dir = Quaternion.Euler(0, UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
    //     if (stutterCooldown <= 0)
    //     {
    //         if (UnityEngine.Random.value < 0.3f)
    //         {
    //             moveScript.horizontal = 0;
    //             moveScript.vertical = 0;
    //         }
    //         stutterCooldown = 0.5f;
    //     }
    //     else
    //     {
    //         moveScript.horizontal = dir.x >= 0 ? 1 : -1;
    //         moveScript.vertical = dir.z >= 0 ? 1 : -1;
    //     }
    // }

    // MOVED
    // private void DoErraticTeleportBehavior()
    // {
    //     erraticTimer += Time.fixedDeltaTime;

    //     // frantic movement
    //     moveScript.horizontal = UnityEngine.Random.Range(-2, 2);
    //     moveScript.vertical = UnityEngine.Random.Range(-2, 2);

    //     // small jitter teleports
    //     if (erraticTimer >= nextTeleportTime)
    //     {
    //         float jitterX = UnityEngine.Random.Range(-1f, 1f);
    //         float jitterZ = UnityEngine.Random.Range(-1f, 1f);
    //         transform.position += new Vector3(jitterX, 0f, jitterZ);

    //         nextTeleportTime = erraticTimer + UnityEngine.Random.Range(0.2f, 0.6f);
    //     }

    //     // occasional big blinks
    //     if (UnityEngine.Random.value < 0.02f)
    //     {
    //         Vector3 blink = new Vector3(
    //             UnityEngine.Random.Range(-3f, 3f),
    //             0f,
    //             UnityEngine.Random.Range(-3f, 3f)
    //         );
    //         transform.position += blink;
    //     }
    // }

    // MOVED
    // private void AimAndShootAtEnemy()
    // {
    //     float baseAngle = Quaternion.LookRotation(GetEnemyPosition() - transform.position, Vector3.up).eulerAngles.y;
    //     float offset = UnityEngine.Random.Range(-15f, 15f);
    //     float passAngle = baseAngle + offset - (shootScript.team == 1 ? 180f : 0f);
    //     passAngle = Mathf.Repeat(passAngle, 360f);

    //     shooting = true;
    //     shootScript.AIFire(passAngle, 1, offset);
    // }

    // MOVED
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

    // MOVED
    // private void DoVanishAppearCycleBehavior()
    // {
    //     if (moveScript == null || shootScript == null) return;

    //     int teamDir = (shootScript.team == 0) ? 1 : 1; // team 0 moves +Z, team 1 moves -Z
    //     float phaseDuration = 2f + UnityEngine.Random.Range(0f, 3f); // 2–5 seconds active
    //     behaviorTimer += Time.fixedDeltaTime;

    //     // First few seconds = anchored phase
    //     if (behaviorTimer < phaseDuration)
    //     {
    //         // Hold steady at AdvanceUpMap anchor
    //         float baseZ = (shootScript.team == 0) ? 72f : -40f;
    //         transform.position = new Vector3(transform.position.x, 0f, baseZ);

    //         moveScript.horizontal = 0;
    //         moveScript.vertical = 0;
    //         shooting = false;
    //     }
    //     else
    //     {
    //         // Now teleport into the "active" phase
    //         if (behaviorTimer < phaseDuration + 3f)
    //         {
    //             if (!farDummy)
    //             {
    //                 float xOffset = UnityEngine.Random.Range(-10f, 10f);
    //                 Vector3 offset = new Vector3(xOffset, 0f, 13f * teamDir);
    //                 transform.position += offset;
    //                 farDummy = true;

    //                 // pick a random regular play behavior for the reappear window
    //                 activeBehavior = RandomNonAdvanceBehavior();
    //                 behaviorTimer = 0f; // reset timer so sub-behavior runs cleanly
    //             }
    //         }
    //         else
    //         {
    //             // After active phase ends, reset and repeat vanish phase
    //             farDummy = false;
    //             behaviorTimer = 0f;
    //         }
    //     }
    // }


    // MOVED 2
    // private void RestoreOriginalPositionIfNeeded()
    // {
    //     if (originalPositionSaved)
    //     {
    //         transform.position = originalPosition;
    //         originalPositionSaved = false;
    //     }
    // }

    public void SafeAddReward(float r)
    {
        if (!backboneControlled) AddReward(1f * r);
    }
    /*private void OnGUI()
    {
        if (Camera.current == null) return; // Prevents scene view errors

        // Draw only for local or player agents if you wish:
        if (gameObject.tag != "player") return;

        float boxSize = 32f;
        float padding = 4f;
        float startX = Screen.width - (boxSize * 3 + padding * 4);
        float startY = 20f;

        // Colors
        Color inactive = new Color(0.3f, 0.3f, 0.3f, 0.8f); // gray
        Color active = new Color(0f, 1f, 0f, 0.9f); // green

        // Helper local function to draw key boxes
        void DrawKey(string label, Rect rect, bool pressed)
        {
            Color prev = GUI.color;
            GUI.color = pressed ? active : inactive;
            GUI.Box(rect, GUIContent.none);
            GUI.color = Color.white;
            GUI.Label(rect, label, new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                normal = { textColor = pressed ? Color.green : Color.gray }
            });
            GUI.color = prev;
        }

        // Layout (top-right cluster)
        //     W
        //   A S D
        Rect wRect = new Rect(startX + boxSize + padding * 2, startY, boxSize, boxSize);
        Rect aRect = new Rect(startX, startY + boxSize + padding, boxSize, boxSize);
        Rect sRect = new Rect(startX + boxSize + padding * 2, startY + boxSize + padding, boxSize, boxSize);
        Rect dRect = new Rect(startX + boxSize * 2 + padding * 4, startY + boxSize + padding, boxSize, boxSize);

        // Determine which keys are “pressed” by the agent’s horizontal/vertical
        bool wPressed = vertical > 0;
        bool sPressed = vertical < 0;
        bool aPressed = horizontal < 0;
        bool dPressed = horizontal > 0;

        DrawKey("W", wRect, wPressed);
        DrawKey("A", aRect, aPressed);
        DrawKey("S", sRect, sPressed);
        DrawKey("D", dRect, dPressed);
    }*/

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;
        if (!circleLocked && !circleSpawnOnly) return;

        // Draw the circle on the XZ plane
        Gizmos.color = circleLocked
            ? new Color(1f, 0.3f, 0.3f, 0.6f)  // red = locked
            : new Color(0.3f, 0.6f, 1f, 0.4f);  // blue = spawn-only
        Vector3 center = new Vector3(circleCenter.x, 0.1f, circleCenter.z);

        // Draw circle as line segments
        int segments = 64;
        for (int i = 0; i < segments; i++)
        {
            float angle1 = (i / (float)segments) * Mathf.PI * 2f;
            float angle2 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
            Vector3 p1 = center + new Vector3(Mathf.Cos(angle1) * circleRadius, 0f, Mathf.Sin(angle1) * circleRadius);
            Vector3 p2 = center + new Vector3(Mathf.Cos(angle2) * circleRadius, 0f, Mathf.Sin(angle2) * circleRadius);
            Gizmos.DrawLine(p1, p2);
        }

        // Draw center marker
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(center, 0.3f);
    }
#endif

}
