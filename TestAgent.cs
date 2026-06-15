using System;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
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
    public float lastContAction0, lastContAction1; // raw continuous action values from OnActionReceived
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


    // Dummy enemy state — used when enemyAgent is null, consistent with CollectObservations
    private Vector3 dummyEnemyPos;
    private Vector3 dummyEnemyVel;
    private bool dummyEnemyGenerated = false;

    // Last-known-position tracking: when enemy disappears, extrapolate at relative velocity for 100 frames
    private bool hadEnemyLastFrame = false;
    private Vector3 lastKnownEnemyPos; // world position of enemy when last seen
    private Vector3 lastKnownEnemyVel; // world velocity of enemy when last seen
    private Vector3 lastKnownAgentPos; // world position of agent when enemy was last seen
    private int framesSinceEnemyLost = 0; // frame counter since enemy disappeared
    private const int extrapolateFrames = 100; // how many FixedUpdates to extrapolate before going to distant dummy]

    private shootScript enemyShoot;

    // --- Cached enemy soypro (flickers in/out, so lazy-resolved with throttle) ---
    private soypro enemySoy;
    private float soyRetryTimer;

    /// <summary>
    /// Lazily resolve enemySoy from the current enemyAgent.
    /// soypro flickers in/out, so we cache the reference and only re-fetch
    /// via GetComponent when it has gone null, throttled to ~10x/sec.
    /// </summary>
    private void ResolveEnemySoy()
    {
        if (enemySoy != null) return; // still valid — done
        var ea = enemyAgent;
        if (ea == null) return;
        soyRetryTimer -= Time.fixedDeltaTime;
        if (soyRetryTimer > 0f) return; // don't hammer GetComponent while absent
        soyRetryTimer = 0.1f; // retry ~10x/sec instead of every frame
        enemySoy = ea.GetComponent<soypro>();
    }

    /// <summary>
    /// Returns the enemy position. When the enemy just disappeared (out of Z range),
    /// extrapolates at the last known relative velocity for 100 FixedUpdate frames,
    /// then falls back to a distant dummy position (40 units in the team's forward direction).
    /// The extrapolation is independent of the agent's own velocity — it tracks the
    /// relative offset and moves it at the relative velocity the agent last observed.
    /// </summary>
    public Vector3 GetEnemyPosition()
    {
        var ea = enemyAgent; // copy reference once — single Unity null check
        if (ea != null)
            return ea.transform.position;

        // Backbone-controlled agents always see the real enemy — skip dummy/extrapolation
        if (backboneControlled)
        {
            // Force a full enemy scan without range limit
            ForceFullEnemyScan();
            ea = enemyAgent;
            if (ea != null)
                return ea.transform.position;
        }

        // Enemy is gone — extrapolate at relative velocity for N frames
        if (framesSinceEnemyLost < extrapolateFrames)
        {
            // Compute the relative offset at the moment the enemy was lost
            Vector3 relOffsetAtLoss = lastKnownEnemyPos - lastKnownAgentPos;
            // Move that offset at the last known relative velocity (enemyVel - agentVel, but we stored it as relative)
            Vector3 extrapolatedOffset = relOffsetAtLoss + lastKnownEnemyVel * (framesSinceEnemyLost / 4000f);
            return transform.position + extrapolatedOffset;
        }

        // Extrapolation period expired — use distant dummy
        if (!dummyEnemyGenerated)
        {
            float dummyDir = (shootScript.team == 1) ? -1f : 1f;
            float dummyX = 15 + shootScript.world * 200;
            dummyEnemyPos = new Vector3(dummyX, 0, transform.position.z + 40 * dummyDir);
            dummyEnemyGenerated = true;
        }
        return dummyEnemyPos;
    }

    /// <summary>
    /// Returns the enemy velocity. During the extrapolation period after enemy disappears,
    /// returns the last known relative velocity. After that, returns a random normalized velocity.
    /// Uses cached enemySoy instead of per-frame GetComponent.
    /// </summary>
    public Vector3 GetEnemyVelocity()
    {
        var ea = enemyAgent; // copy reference once
        if (ea != null)
        {
            bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
            if (useNormalObservations)
            {
                var ems = enemyMoveScript;
                return ems != null ? ems.velocity.normalized : Vector3.zero;
            }
            // Use cached soypro — ResolveEnemySoy keeps it fresh
            ResolveEnemySoy();
            var soy = enemySoy;
            return soy != null ? soy.velocity.normalized : Vector3.zero;
        }

        // Backbone-controlled agents always see the real enemy — skip dummy/extrapolation
        if (backboneControlled)
        {
            ForceFullEnemyScan();
            ea = enemyAgent;
            if (ea != null)
            {
                bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
                if (useNormalObservations)
                {
                    var ems = enemyMoveScript;
                    return ems != null ? ems.velocity.normalized : Vector3.zero;
                }
                ResolveEnemySoy();
                var soy = enemySoy;
                return soy != null ? soy.velocity.normalized : Vector3.zero;
            }
        }

        // During extrapolation period, keep using last known relative velocity
        if (framesSinceEnemyLost < extrapolateFrames)
        {
            return lastKnownEnemyVel;
        }

        // Extrapolation expired — use random dummy velocity
        if (!dummyEnemyGenerated)
        {
            dummyEnemyVel = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0, UnityEngine.Random.Range(-1f, 1f)).normalized;
        }
        return dummyEnemyVel;
    }

    public Vector3 GetEnemyVelocityUnnormalized()
    {
        var ea = enemyAgent; // copy reference once
        if (ea != null)
        {
            bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
            if (useNormalObservations)
            {
                var ems = enemyMoveScript;
                return ems != null ? ems.velocity : Vector3.zero;
            }
            // Use cached soypro — ResolveEnemySoy keeps it fresh
            ResolveEnemySoy();
            var soy = enemySoy;
            return soy != null ? soy.velocity : Vector3.zero;
        }

        // Backbone-controlled agents always see the real enemy — skip dummy/extrapolation
        if (backboneControlled)
        {
            ForceFullEnemyScan();
            ea = enemyAgent;
            if (ea != null)
            {
                bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
                if (useNormalObservations)
                {
                    var ems = enemyMoveScript;
                    return ems != null ? ems.velocity : Vector3.zero;
                }
                ResolveEnemySoy();
                var soy = enemySoy;
                return soy != null ? soy.velocity : Vector3.zero;
            }
        }

        // During extrapolation period, keep using last known relative velocity
        if (framesSinceEnemyLost < extrapolateFrames)
        {
            return lastKnownEnemyVel;
        }

        // Extrapolation expired — use random dummy velocity
        if (!dummyEnemyGenerated)
        {
            dummyEnemyVel = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0, UnityEngine.Random.Range(-1f, 1f)).normalized;
        }
        return dummyEnemyVel;
    }

    /// <summary>
    /// Track enemy presence and update extrapolation state. Call once per fixed update.
    /// When enemy disappears, saves last known relative position/velocity and starts frame counter.
    /// After 100 frames, falls back to distant dummy values.
    /// Uses cached enemySoy instead of per-frame GetComponent.
    /// </summary>
    public void RefreshDummyEnemy()
    {
        var ea = enemyAgent; // copy reference once
        if (ea != null)
        {
            // Save last known state every frame while enemy is visible
            lastKnownEnemyPos = ea.transform.position;
            lastKnownAgentPos = transform.position;

            // Compute relative velocity (enemy velocity minus agent velocity, in world space)
            bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
            Vector3 enemyWorldVel;
            if (useNormalObservations)
            {
                var ems = enemyMoveScript;
                enemyWorldVel = ems != null ? ems.velocity : Vector3.zero;
            }
            else
            {
                ResolveEnemySoy();
                var soy = enemySoy;
                enemyWorldVel = soy != null ? soy.velocity : Vector3.zero;
            }
            Vector3 agentWorldVel = moveScript != null ? moveScript.velocity : Vector3.zero;
            lastKnownEnemyVel = (enemyWorldVel - agentWorldVel); // relative velocity (per frame units)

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
                // Enemy just disappeared — start extrapolation
                framesSinceEnemyLost = 0;
                hadEnemyLastFrame = false;
            }

            // Count frames since enemy was lost
            if (framesSinceEnemyLost < extrapolateFrames)
            {
                framesSinceEnemyLost++;
            }

            // After extrapolation period, generate distant dummy
            if (framesSinceEnemyLost >= extrapolateFrames)
            {
                float dummyDir = (shootScript.team == 1) ? -1f : 1f;
                float dummyX = 15 + shootScript.world * 200;
                dummyEnemyPos = new Vector3(dummyX, 0, transform.position.z + 40 * dummyDir);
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
    //     //ChargeAt, // temporarily removed
    //     //ChargeAway, // temporarily removed
    //     ZigZag,
    //     StraightWithStutter,
    //     //AdvanceUpMap, // temporarily removed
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
            backboneAgent.RestoreOriginalSpd();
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
            backboneAgent.RestoreOriginalSpd();
        }
        UpdateEnemy(visioning);
        RefreshDummyEnemy();
        if (backboneControlled)
        {
            // CHANGE: direct towards the new backbone class
            backboneAgent.ExecuteBackboneBehavior();
        }
        else if (farDummy)
        {
            farDummy = false;
            // CHANGE: direct towards the new backbone class
            backboneAgent.RestoreOriginalPositionIfNeeded();
        }
    }

    // --- Cached player data: built once per refresh, no per-frame Unity-null or dict lookups ---
    private struct CachedPlayer
    {
        public GameObject go;
        public Transform tf;         // cache transform — accessing .transform is a native call
        public shootScript shoot;    // permanent — safe to cache
        public movementScript move;  // permanent — safe to cache
    }
    private CachedPlayer[] cachedPlayerStructs;
    private int cachedPlayerCount;
    private float playerCacheTimer = 0f;
    [SerializeField] private float playerCacheRefreshRate = 4f; // seconds between refreshes

    /// <summary>
    /// Rebuild the cached player struct array from FindGameObjectsWithTag.
    /// Resolves shootScript, movementScript, and Transform once per refresh
    /// so per-frame loops never call GetComponent or hash Unity objects.
    /// </summary>
    private void RefreshPlayerCache()
    {
        var found = GameObject.FindGameObjectsWithTag("player");
        if (cachedPlayerStructs == null || cachedPlayerStructs.Length < found.Length)
            cachedPlayerStructs = new CachedPlayer[found.Length];

        cachedPlayerCount = 0;
        var myGo = gameObject;

        for (int i = 0; i < found.Length; i++)
        {
            var go = found[i];
            if (go == null || go == myGo) continue; // Unity null check ONCE per player, only on refresh

            var es = go.GetComponent<shootScript>(); // GetComponent ONCE per refresh, not per frame
            if (es == null) continue;

            cachedPlayerStructs[cachedPlayerCount++] = new CachedPlayer
            {
                go = go,
                tf = go.transform,
                shoot = es,
                move = go.GetComponent<movementScript>(),
            };
        }
        playerCacheTimer = playerCacheRefreshRate;
    }

    /// <summary>
    /// Forces a full enemy scan with no range limit. Used by backbone-controlled agents
    /// so they always see the real enemy instead of falling back to dummy/extrapolation.
    /// Uses the cached struct array — no dictionary lookups, no per-frame GetComponent.
    /// </summary>
    private void ForceFullEnemyScan()
    {
        if (gameObject.tag != "player") return;

        // Refresh the cached player list
        RefreshPlayerCache();

        enemyAgent = null;
        enemyMoveScript = null;
        enemySoy = null;
        float closestDist = float.MaxValue;
        Vector3 myPos = transform.position;
        int myWorld = shootScript.world;
        int myTeam = shootScript.team;

        for (int i = 0; i < cachedPlayerCount; i++)
        {
            ref CachedPlayer c = ref cachedPlayerStructs[i];
            var es = c.shoot;

            // Cheap int compares first — short-circuit before touching transform
            if (es.world != myWorld || es.team == myTeam) continue;

            float dist = Vector3.SqrMagnitude(myPos - c.tf.position);
            if (dist < closestDist)
            {
                closestDist = dist;
                enemyAgent = c.go;
                enemyMoveScript = c.move; // take from cache directly
                enemySoy = null; // force re-resolve for new enemy
            }
        }
    }

    private void UpdateEnemy(bool visioning)
    {
        if (gameObject.tag != "player")
        {
            enemyAgent = null;
            return;
        }

        // --- When visioning: do real-time scan with sight range (50% more than normal) ---
        if (visioning)
        {
            float visionRange = Mathf.Clamp(sightRange, 0, 1300) * 1.5f;
            float visionRangeSq = visionRange * visionRange;
            float closestDist = float.MaxValue;
            GameObject closest = null;
            var enemies = GameObject.FindGameObjectsWithTag("enemy");

            for (int i = 0; i < enemies.Length; i++)
            {
                var e = enemies[i];
                if (e == null) continue;

                float distSq = Vector3.SqrMagnitude(transform.position - e.transform.position);
                if (distSq < visionRangeSq && distSq < closestDist)
                {
                    closestDist = distSq;
                    closest = e;
                }
            }

            if (closest != enemyAgent)
            {
                enemyAgent = closest;
                enemyMoveScript = null;
                enemySoy = null;
            }
            return;
        }

        // --- When NOT visioning: use cached player struct array ---
        playerCacheTimer -= Time.fixedDeltaTime;
        if (playerCacheTimer <= 0f || cachedPlayerStructs == null)
            RefreshPlayerCache();

        enemyAgent = null;
        int myWorld = shootScript.world;
        int myTeam = shootScript.team;
        float myZ = transform.position.z;
        float range = Mathf.Clamp(sightRange, 0, 1300);

        for (int i = 0; i < cachedPlayerCount; i++)
        {
            ref CachedPlayer c = ref cachedPlayerStructs[i];
            var es = c.shoot;

            // Cheap int compares first — short-circuit before touching transform.position
            if (es.world != myWorld || es.team == myTeam) continue;

            if (backboneControlled || Math.Abs(c.tf.position.z - myZ) < range)
            {
                enemyAgent = c.go;
                enemyMoveScript = c.move; // take from cache directly
                enemySoy = null; // force re-resolve for new enemy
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
        shootScript.timer = Time.time + 120f;
        sightRange = 10.5f;

        // Normal backbone logic
        a.backboneControlled = UnityEngine.Random.value < 0.4f;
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
            // Not backbone-controlled this episode — restore original speed
            backboneAgent.RestoreOriginalSpd();
        }
    
        // Reset behavior state
        a.state = UnityEngine.Random.Range(0, 10);
        // CHANGE: you can have this /\
        // reset the backbone agent's behavior state (applies speed bonus if backbone-controlled)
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
            lastContAction0 = actions.ContinuousActions[0];
            lastContAction1 = actions.ContinuousActions[1];
            aim = actions.ContinuousActions[2];
    
            // --- Shooting button ---
            shooting = actions.DiscreteActions[0] == 1;
    
    
            // --- Compute base angle to enemy ---
            Vector3 enemyDirection = GetEnemyPosition() - transform.position;
            float baseAngle = enemyDirection.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(enemyDirection, Vector3.up).eulerAngles.y
                : transform.eulerAngles.y;
            float rotationOffset = (naughty ? 180f : 0f);
            float desiredAngle = baseAngle + rotationOffset;
    
            // --- Apply continuous action[2] for aim adjustment ---
            aimAdjustment = 0f;
            if (actions.ContinuousActions.Length > 2)
            {
                // Continuous action normalized in [-1,1]
                float a = actions.ContinuousActions[2];
                //aimAdjustment = (1f - Mathf.Abs(a)) * 15f * Mathf.Sign(a);
                aimAdjustment = a * 15f;
                //aimAdjustment += UnityEngine.Random.Range(-15f, 15f);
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
            for (int i = 0; i < 27; i++)
                sensor.AddObservation(0f);
            return;
        }

        /*        float normalizedWorldX = (transform.position.x - (shootScript.world * 200f)) / 40f;
                sensor.AddObservation(normalizedWorldX);*/  
        float normalizedHealth = shootScript.health / shootScript.maxHealth;
        sensor.AddObservation(Mathf.Clamp01(normalizedHealth));

        myVel = moveScript.smoothedVelocity.normalized;
        float teamSign = (shootScript.team == 1) ? -1f : 1f;
        sensor.AddObservation(myVel.x * teamSign);
        sensor.AddObservation(myVel.z * teamSign);
        sensor.AddObservation(shootScript.ammo / 3f); // ammo
        /*         sensor.AddObservation(transform.forward.x);
                sensor.AddObservation(transform.forward.z); */
        sensor.AddObservation(shootScript.distToSpawn / 100); // NEW - spawnpoint tracking
        sensor.AddObservation((shootScript.spawnX - transform.position.x) / 100); // spawnpoint x tracking */

        relPos = GetEnemyPosition() - transform.position;
        sensor.AddObservation(relPos.x / 20f * teamSign);
        sensor.AddObservation(relPos.z / 32f * teamSign);
        sensor.AddObservation(relPos.magnitude / 40f); 

/*         enemyVel = GetEnemyVelocity();

        sensor.AddObservation(enemyVel.x);
        sensor.AddObservation(enemyVel.z);  */
        //sensor.AddObservation(1);

        relDir = relPos.normalized;
        float enemyVelAlongDisplacement = Vector3.Dot(enemyVel.normalized, relDir);
        //sensor.AddObservation(enemyVelAlongDisplacement);
        /*             sensor.AddObservation(Vector3.Dot(myVel, relDir));
                    sensor.AddObservation(Vector3.Cross(myVel, relDir).y); */

        // --- Resolve enemy bullet references from enemy's shootScript ---
        ResolveEnemyBullets();
    
        // --- Observe all 3 enemy persistent bullets ---
        // When visioning, agents see real-time bullet positions (no delay).
        // When not visioning, agents observe bullet positions as they were
        // obsDelay seconds ago, creating a per-bullet lag-back effect.
        const float bulletRewardConstant = 0.02f;
        nearestBullet = null; // for notes
        float nearestBulletDist = float.MaxValue;
        bool useBulletDelay = !shootScript.gameManager.visioning;
    
        for (int i = 0; i < 3; i++)
        {
            bulletScript bul = enemyBullets[i];
            if (bul != null && (bul.state == bulletScript.BulletState.Flying || bul.state == bulletScript.BulletState.Stuck || bul.state == bulletScript.BulletState.Returning))
            {
                // Use delayed position/velocity when not visioning, real-time when visioning
                float delay = useBulletDelay ? bul.obsDelay : 0f;
                Vector3 bulletObsPos = bul.GetObservedPosition(delay);
                Vector3 bulletObsVel = bul.GetObservedVelocity(delay);

                rel = transform.position - bulletObsPos;
                Vector3 bulletVel = bulletObsVel.normalized;
    
                // Dot product of normalized displacement (player-to-bullet) and bullet velocity:
                // positive = bullet heading toward player (dangerous), negative = moving away
                Vector3 playerToBulletDir = rel.normalized;
                float bulletDangerDot = Vector3.Dot(playerToBulletDir, bulletVel);

                // Perpendicular distance from the agent to the bullet's trajectory line.
                // Shows how close the bullet's path will come — used as observation and for reward.
                // When the bullet is moving away (t <= 0), perpDistObs is 0 (not a threat).
                Vector3 bulletPos = bulletObsPos;
                Vector3 bulletDir = bulletVel; // already normalized
                Vector3 bulletToAgent = transform.position - bulletPos;
                bulletToAgent.y = 0f;
                float t = Vector3.Dot(bulletToAgent, bulletDir);
                float perpDistObs = 0f; // default: bullet moving away, no perpendicular threat
                if (t > 0f)
                {
                    Vector3 closestPoint = bulletPos + bulletDir * t;
                    Vector3 agentToClosest = closestPoint - transform.position;
                    agentToClosest.y = 0f;
                    perpDistObs = agentToClosest.magnitude;
                }

                // Observations for this bullet
                sensor.AddObservation(1f); // bullet exists and is active
                sensor.AddObservation(rel.x / 20f * teamSign); //may remove?
                sensor.AddObservation(rel.z / 32f * teamSign);
                sensor.AddObservation(bulletDangerDot * teamSign);
                sensor.AddObservation(perpDistObs / 10f);
                sensor.AddObservation(rel.magnitude / 32f);
    
                // Reward: raycast prediction — punish the agent for being close to the
                // bullet's trajectory line, weighted by how soon the bullet reaches the
                // closest point on that line. The "raycast" is a straight line from the
                // bullet's current position along its velocity (no bounce prediction).
                if (t > 0f)
                {
                    float perpDist = perpDistObs; // reuse already-computed value
    
                    // Time factor: how soon the bullet reaches the closest point.
                    // Use the bullet's observed speed (velocity magnitude, not normalized).
                    float bulletSpeed = bulletObsVel.magnitude;
                    float timeToReach = (bulletSpeed > 0.0001f) ? t / bulletSpeed : 999f;
    
                    // Proximity: inverse perpendicular distance (closer = more dangerous)
                    // Capped to avoid division-by-zero or extreme values
                    float perpProximity = 1f / Mathf.Max(perpDist, 0.5f);
    
                    // Time weight: bullets arriving soon are more dangerous than far-future ones.
                    // Exponential decay so distant-future threats fade out smoothly.
                    float timeWeight = 1f / (1f + timeToReach * 2f);
    
                    // Punish proportional to proximity x time urgency
                    SafeAddReward(-perpProximity * timeWeight * bulletRewardConstant);
                }
                // If t <= 0, the bullet is moving away from the agent — no reward/punishment
    
                // Additional punishment: proximity to the bullet itself (distance squared)
                // Closer bullets are more dangerous — punish inversely proportional to dist^2
                float distSq = rel.sqrMagnitude;
                float distSqProximity = 8f / Mathf.Max(distSq, 0.5f); // cap to avoid extreme values
                SafeAddReward(-distSqProximity * bulletRewardConstant);
                enemyShoot.aiScript.SafeAddReward(0.2f * distSqProximity * bulletRewardConstant);
                
                
    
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
                sensor.AddObservation(0f); // danger dot (displacement·bulletVel)
                sensor.AddObservation(0f); // perpDist / 10 (distance to bullet trajectory)
                sensor.AddObservation(0f); // dist
            }
        }

        //#if UNITY_EDITOR
        notes += "\nDistance to Enemy: " + Vector3.Distance(transform.position, GetEnemyPosition());
        notes += $"\n{relPos.x * teamSign:F3}, {relPos.z * teamSign:F3}";
        notes += "\nSpeed: " + ((int)(moveScript.smoothedVelocity.magnitude * 1000)) / 1000f;
        {
            Vector3 enemyPos = GetEnemyPosition();
            notes += "\nVelocity relative to enemy: " + ((int)(Vector3.Dot((enemyPos - transform.position).normalized, moveScript.smoothedVelocity.normalized) * 1000)) / 1000f + ", " + ((int)(Vector3.Cross((enemyPos - transform.position).normalized, moveScript.smoothedVelocity.normalized).magnitude * 1000)) / 1000f;
        }
        notes += "\nReward: " + Mathf.Round(GetCumulativeReward() * 1000) / 1000f;
        notes += "\nHealth: " + shootScript.health;
        notes += "\nDist to spawn: " + shootScript.distToSpawn;
        notes += "\nX Dist to spawn: " + (shootScript.spawnX - transform.position.x);

        notes += "\nAmmo: " + shootScript.ammo;
        notes += (
            $"\nMove(H:{horizontal}, V:{vertical}), " +
            $"\nContActions[0]:{horizontal:F3}, ContActions[1]:{vertical:F3}, " +
            $"\nShoot:{shooting}, " +
            $"\nAngle:{aim:F3}");
        notes += nearestBullet != null ? $"\nNearest Bullet at {nearestBulletDist:F2} units" : "\nNo Active Bullets";
        if (nearestBullet != null)
        {
            Vector3 nearestRel = transform.position - nearestBullet.transform.position;
            bulletScript nearestBul = nearestBullet.GetComponent<bulletScript>();
            Vector3 nearestBulVel = (nearestBul != null) ? nearestBul.velocity.normalized : Vector3.zero;
            float nearestDangerDot = Vector3.Dot(nearestRel.normalized, nearestBulVel);
            // Compute perpDist for nearest bullet notes
            Vector3 nearestBulletToAgent = transform.position - nearestBullet.transform.position;
            nearestBulletToAgent.y = 0f;
            float nearestT = Vector3.Dot(nearestBulletToAgent, nearestBulVel);
            float nearestPerpDist = 0f;
            if (nearestT > 0f)
            {
                Vector3 nearestClosest = nearestBullet.transform.position + nearestBulVel * nearestT;
                Vector3 nearestAgentToClosest = nearestClosest - transform.position;
                nearestAgentToClosest.y = 0f;
                nearestPerpDist = nearestAgentToClosest.magnitude;
            }
            notes += $"\nBullet RelX (obs): {nearestRel.x / 20f * teamSign:F3}, RelZ (obs): {nearestRel.z / 32f * teamSign:F3}";
            notes += $"\nBullet DangerDot (obs): {nearestDangerDot * teamSign:F3}, PerpDist/10 (obs): {nearestPerpDist / 10f:F3}";
        }
        if (backboneControlled)
            notes += "\nMIND CONTROLLED";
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
            enemyShoot = enemyAgent.GetComponent<shootScript>();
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

        // Determine which keys are "pressed" by the agent's horizontal/vertical
        bool wPressed = vertical > 0;
        bool sPressed = vertical < 0;
        bool aPressed = horizontal < 0;
        bool dPressed = horizontal > 0;

        DrawKey("W", wRect, wPressed);
        DrawKey("A", aRect, aPressed);
        DrawKey("S", sRect, sPressed);
        DrawKey("D", dRect, dPressed);
        */
    #if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!Application.isPlaying) return;
            if (gameObject.tag != "player") return;
            if (moveScript == null || shootScript == null) return;
    
            // Get the velocity vector from movementScript to match its length
            Vector3 vel = moveScript.velocity;
            float velMag = vel.magnitude;
            if (velMag < 0.001f) return; // don't draw if velocity is zero
    
            // Build the action direction from continuous actions 0 (horizontal) and 1 (vertical)
            // For team 1 agents, the agent is rotated 180 degrees, so flip the action direction
            float teamSign = (shootScript.team == 1) ? -1f : 1f;
            Vector3 actionDir = new Vector3(lastContAction0 * teamSign, 0, lastContAction1 * teamSign);
            float actionMag = actionDir.magnitude;
            if (actionMag < 0.001f) return;
    
            // Normalize and scale to same length as the velocity vector
            Vector3 actionVec = actionDir.normalized * velMag;
    
            // Draw the red action arrow slightly above the cyan velocity arrow
            Vector3 start = transform.position + Vector3.up * 2.0f;
            Vector3 end = start + actionVec;
    
            Gizmos.color = Color.red;
            Gizmos.DrawRay(start, actionVec);
    
            // Draw arrowhead
            Vector3 dir = actionVec.normalized;
            Vector3 right = Quaternion.LookRotation(dir) * Quaternion.Euler(0, 150, 0) * Vector3.forward;
            Vector3 left = Quaternion.LookRotation(dir) * Quaternion.Euler(0, -150, 0) * Vector3.forward;
            Gizmos.DrawRay(end, right * 0.5f);
            Gizmos.DrawRay(end, left * 0.5f);
            // Draw a thick debug circle at the dummy enemy position when enemy is not visible
            if (enemyAgent == null)
            {
                Vector3 dummyPos = GetEnemyPosition();
                Gizmos.color = Color.yellow;
                float radius = 2f;
                int segments = 32;
                Vector3 prevPoint = dummyPos + new Vector3(radius, 0.5f, 0);
                for (int s = 1; s <= segments; s++)
                {
                    float angle = (s / (float)segments) * Mathf.PI * 2f;
                    Vector3 nextPoint = dummyPos + new Vector3(Mathf.Cos(angle) * radius, 0.5f, Mathf.Sin(angle) * radius);
                    Gizmos.DrawLine(prevPoint, nextPoint);
                    // Draw a second pass slightly offset for thickness
                    Vector3 prevThick = prevPoint + Vector3.up * 0.1f;
                    Vector3 nextThick = nextPoint + Vector3.up * 0.1f;
                    Gizmos.DrawLine(prevThick, nextThick);
                    Gizmos.DrawLine(prevPoint, prevThick);
                    Gizmos.DrawLine(nextPoint, nextThick);
                    prevPoint = nextPoint;
                }
            }
        }
        #endif


}
