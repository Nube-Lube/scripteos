using System;
using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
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
    public string notes;
    public bool shooting;
    public int state;
    public int horizontal, vertical;
    public float aim;

    private float behaviorTimer = 0f;
    private const float behaviorDuration = 30f;
    private Vector3 zigzagDirection;
    private float stutterCooldown = 0f;

    public bool farDummy = false;

    public bool backboneControlled = false, usingBackbone = true;
    public enum BackboneBehaviorType
    {
        Strafe,
        ChargeAt,
        ChargeAway,
        ZigZag,
        StraightWithStutter,
        AdvanceUpMap,
        ErraticTeleport,
        VanishAppearCycle
    }

    public BackboneBehaviorType activeBehavior;

    public bool hybridMode = false;
    private float hybridTimer = 0f;
    private const float hybridInterval = 2f;
    private System.Random rng = new System.Random();

    private Vector3 originalPosition;
    private bool originalPositionSaved = false;

    private DecisionRequester dr;
    private BehaviorParameters bp;

    // erratic control
    private float erraticTimer = 0f;
    private float nextTeleportTime = 0f;

    private void Awake()
    {
        dr = GetComponent<DecisionRequester>();
        bp = GetComponent<BehaviorParameters>();

        // --- Absolute heuristic override ---
        if (bp != null && bp.BehaviorType == BehaviorType.HeuristicOnly)
        {
            // Ignore any loaded model
            bp.Model = null;
            backboneControlled = false;
            usingBackbone = false;
        }
    }


    private void FixedUpdate()
    {
        if (gameObject.tag != "player") return;

        bool visioning = shootScript.gameManager.visioning;
        if (visioning)
        {
            backboneControlled = false;
            bp.BehaviorType = BehaviorType.Default;
        }
        UpdateEnemy(visioning);

        if (backboneControlled)
        {
            ExecuteBackboneBehavior();
        }
        else
        {
            if (farDummy)
            {
                farDummy = false;
                RestoreOriginalPositionIfNeeded();
            }
        }

        if (activeBehavior != BackboneBehaviorType.AdvanceUpMap && farDummy)
        {
            farDummy = false;
            RestoreOriginalPositionIfNeeded();
        }
    }

    private void UpdateEnemy(bool visioning)
    {
        if (gameObject.tag != "player") { enemyAgent = null; return; }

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
        }
        else
        {
            enemyAgent = null;
            foreach (var p in GameObject.FindGameObjectsWithTag("player"))
            {
                if (p == null || p == gameObject) continue;
                var es = p.GetComponent<shootScript>();
                if (es != null && es.world == shootScript.world && es.team != shootScript.team)
                {
                    enemyAgent = p;
                    break;
                }
            }
        }
    }

    public override void OnEpisodeBegin()
    {
        shootScript.Reset();
        if (gameObject.tag != "player") return;

        TestAgent a = this;
        shootScript.timer = Time.time + 60f;

        bool selfHeuristicOnly = a.bp != null && a.bp.BehaviorType == BehaviorType.HeuristicOnly;
        bool enemyHeuristicOnly = false;
        bool enemyBackboneControlled = false;

        // Detect opponent state
        if (enemyAgent != null)
        {
            var enemyBP = enemyAgent.GetComponent<BehaviorParameters>();
            var enemyTestAgent = enemyAgent.GetComponent<TestAgent>();

            if (enemyBP != null && enemyBP.BehaviorType == BehaviorType.HeuristicOnly)
                enemyHeuristicOnly = true;

            if (enemyTestAgent != null)
                enemyBackboneControlled = enemyTestAgent.backboneControlled;
        }

        // === Decision logic ===
        if (selfHeuristicOnly)
        {
            // (1) This agent is heuristic-only
            a.backboneControlled = false;
            a.usingBackbone = false;

            if (a.bp != null)
            {
                a.bp.Model = null;
                a.bp.BehaviorType = BehaviorType.HeuristicOnly;
            }

            if (a.dr != null) a.dr.enabled = false;
        }
        else if (enemyHeuristicOnly)
        {
            // (2) Opponent is heuristic-only we just use model normally
            a.backboneControlled = false;
            a.usingBackbone = false;

            if (a.bp != null)
            {
                a.bp.BehaviorType = a.bp.Model != null
                    ? BehaviorType.InferenceOnly
                    : BehaviorType.Default;
            }

            if (a.dr != null) a.dr.enabled = a.bp != null && a.bp.Model != null;
        }
        else
        {
            // (3) Neither is heuristic-only

            // Both have default behavior (no backbone control)
            bool bothDefault = !a.backboneControlled && !enemyBackboneControlled;

            if (bothDefault)
            {
                // Both use NN model
                a.backboneControlled = false;
                a.usingBackbone = false;

                if (a.bp != null)
                    a.bp.BehaviorType = a.bp.Model != null
                        ? BehaviorType.InferenceOnly
                        : BehaviorType.Default;

                if (a.dr != null)
                    a.dr.enabled = a.bp != null && a.bp.Model != null;
            }
            else
            {
                // Otherwise, allow random backbone logic
                a.backboneControlled = UnityEngine.Random.value < 0.5f;

                if (a.backboneControlled)
                {
                    a.bp.BehaviorType = BehaviorType.HeuristicOnly;
                    if (a.dr != null) a.dr.enabled = false;
                }
                else
                {
                    if (a.bp.Model == null)
                    {
                        a.bp.BehaviorType = BehaviorType.Default;
                        if (a.dr != null) a.dr.enabled = true;
                    }
                    else
                    {
                        a.bp.BehaviorType = BehaviorType.InferenceOnly;
                        if (a.dr != null) a.dr.enabled = false;
                    }
                }
            }
        }

        // Reset behavior state
        a.state = UnityEngine.Random.Range(0, 10);
        originalPositionSaved = false;
    }




    private BackboneBehaviorType RandomNonAdvanceBehavior()
    {
        var values = Enum.GetValues(typeof(BackboneBehaviorType));
        List<BackboneBehaviorType> list = new List<BackboneBehaviorType>();
        foreach (BackboneBehaviorType v in values)
        {
            if (v != BackboneBehaviorType.AdvanceUpMap)
                list.Add(v);
        }
        return list[rng.Next(list.Count)];
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (gameObject.tag != "player") return;

        if (backboneControlled && bp != null && bp.BehaviorType != BehaviorType.HeuristicOnly)
        {
            ExecuteBackboneBehavior();
            return;
        }

        if (shootScript != null && moveScript != null && enemyAgent != null)
        {
            // --- Movement ---
            moveScript.horizontal = actions.DiscreteActions[0] - 1;
            moveScript.vertical = actions.DiscreteActions[1] - 1;
            horizontal = actions.DiscreteActions[0] - 1;
            vertical = actions.DiscreteActions[1] - 1;
            aim = actions.ContinuousActions[0];

            // --- Shooting button ---
            shooting = actions.DiscreteActions[2] == 1;


            // --- Compute base angle to enemy ---
            float baseAngle = Quaternion.LookRotation(enemyAgent.transform.position - transform.position, Vector3.up).eulerAngles.y;
            float rotationOffset = (naughty ? 180f : 0f);
            float desiredAngle = baseAngle + rotationOffset;

            // --- Apply continuous action[0] for ±30° adjustment ---
            float aimAdjustment = 0f;
            if (actions.ContinuousActions.Length > 0)
            {
                // Continuous action normalized in [-1,1]
                aimAdjustment = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f) * 15f;
            }

            // --- Final angle accounting for team ---
            float passAngle = desiredAngle + aimAdjustment - (shootScript.team == 1 ? 180f : 0f);
            passAngle = Mathf.Repeat(passAngle, 360f);

            // --- Fire ---e
            shootScript.AIFire(passAngle, /*Input.GetKey(KeyCode.Space) ? 1 : */actions.DiscreteActions[2]);
            // Add at the top of OnActionReceived, after reading actions
            float rawAction = 0f;
            if (actions.ContinuousActions.Length > 0)
            {
                rawAction = actions.ContinuousActions[0];
            }
            float clampedActionValue = Mathf.Clamp(rawAction, -1f, 1f);

            if (Mathf.Abs(rawAction - clampedActionValue) > 1e-6f)
            {
                Debug.Log($"[TestAgent] Raw action out-of-range: {rawAction} -> clamped {clampedActionValue}");
            }

            // Optional: log when action is exactly -1 or 1
            if (Mathf.Approximately(rawAction, 1f) || Mathf.Approximately(rawAction, -1f))
            {
                Debug.Log($"[TestAgent] Continuous action saturated: raw={rawAction:F3}, clamped={clampedActionValue:F3}, aimAdj={clampedActionValue * 4f:F2}");
            }

        }
    }


    public override void CollectObservations(VectorSensor sensor)
    {
        notes = "";

        Vector3 myVel = moveScript.velocity;
        sensor.AddObservation(myVel.x / 20f);
        sensor.AddObservation(myVel.z / 20f);
        sensor.AddObservation(myVel.magnitude / 20f);
        sensor.AddObservation(transform.forward.x);
        sensor.AddObservation(transform.forward.z);
        sensor.AddObservation(1f);

        if (enemyAgent != null)
        {
            Vector3 relPos = enemyAgent.transform.position - transform.position;
            sensor.AddObservation(relPos.x / 20f);
            sensor.AddObservation(relPos.z / 32f);
            sensor.AddObservation(relPos.magnitude / 40f);

            bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;
            Vector3 enemyVel = useNormalObservations
                ? enemyAgent.GetComponent<movementScript>().velocity
                : enemyAgent.GetComponent<soypro>().velocity * 100;

            sensor.AddObservation(enemyVel.x / 20f);
            sensor.AddObservation(enemyVel.z / 20f);
            sensor.AddObservation(enemyVel.magnitude / 20f);

            Vector3 relDir = relPos.normalized;
            sensor.AddObservation(Vector3.Dot(transform.forward, relDir));
            sensor.AddObservation(Vector3.Cross(transform.forward, relDir).y);
        }
        else
        {
            for (int i = 0; i < 7; i++) sensor.AddObservation(0f);
        }

        GameObject nearestBullet = FindNearestBullet(20f);

        if (nearestBullet != null)
        {
            Vector3 rel = nearestBullet.transform.position - transform.position;
            Vector3 vel = nearestBullet.GetComponent<bulletScript>().velocity;
            float speed = vel.magnitude;

            sensor.AddObservation(rel.x / 20f);
            sensor.AddObservation(rel.z / 32f);
            sensor.AddObservation(vel.x / 20f);
            sensor.AddObservation(vel.z / 20f);
            sensor.AddObservation(speed / 20f);

            // Replace time-to-impact with normalized health
            float normalizedHealth = shootScript.health / shootScript.maxHealth;
            sensor.AddObservation(Mathf.Clamp01(normalizedHealth));
        }
        else
        {
            for (int j = 0; j < 6; j++) sensor.AddObservation(0f);
        }
        notes += "\nDistance to Enemy: " + (enemyAgent != null ? Vector3.Distance(transform.position, enemyAgent.transform.position) : -1f);
        notes += "\nVelocity: " + ((int)(moveScript.velocity.magnitude * 1000))/1000f;
        notes += "\nVelocity relative to enemy: " + ((int)(Vector3.Dot((enemyAgent.transform.position - transform.position).normalized, moveScript.velocity.normalized) * 1000))/1000f + ", " + ((int)(Vector3.Cross((enemyAgent.transform.position - transform.position).normalized, moveScript.velocity.normalized).magnitude * 1000))/1000f;
        notes += "\nReward: " + Mathf.Round(GetCumulativeReward() * 1000) / 1000f;
        notes += "\nHealth: " + shootScript.health;
        notes += (
$"Move(H:{horizontal}, V:{vertical}), " +
$"\nShoot:{shooting}, " +
$"\nAngle:{aim:F3}");
        if (backboneControlled)
            notes += "\nMIND CONTROLLED";
    }


    private GameObject FindNearestBullet(float radius)
    {
        GameObject[] bullets = GameObject.FindGameObjectsWithTag(
            shootScript.gameManager.visioning ? "detectile" : "projectile"
        );

        GameObject nearest = null;
        float minDistSqr = radius * radius;

        foreach (GameObject b in bullets)
        {
            if (b == null) continue;
            bulletScript bs = b.GetComponent<bulletScript>();
            if (bs == null || bs.playerNum == agentIdentity.netId) continue;

            float distSqr = (b.transform.position - transform.position).sqrMagnitude;
            if (distSqr < minDistSqr)
            {
                minDistSqr = distSqr;
                nearest = b;
            }
        }

        return nearest;
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var discrete = actionsOut.DiscreteActions;
        var cont = actionsOut.ContinuousActions;
        float moveX = Input.GetAxis("Horizontal");
        float moveZ = Input.GetAxis("Vertical");
        discrete[0] = moveX < -0.1f ? 0 : (moveX > 0.1f ? 2 : 1);
        discrete[1] = moveZ < -0.1f ? 0 : (moveZ > 0.1f ? 2 : 1);
        discrete[2] = Input.GetMouseButton(0) ? 1 : 0;
        cont[0] = Input.mousePosition.x / Screen.width * 2f - 1f;
    }

    private void ExecuteBackboneBehavior()
    {
        if (moveScript == null || shootScript == null) return;

        if (hybridMode)
        {
            hybridTimer += Time.fixedDeltaTime;
            if (hybridTimer >= hybridInterval)
            {
                activeBehavior = RandomNonAdvanceBehavior();
                hybridTimer = 0f;
                behaviorTimer = 0f;
                if (farDummy)
                {
                    farDummy = false;
                    RestoreOriginalPositionIfNeeded();
                }
            }
        }
        else
        {
            behaviorTimer += Time.fixedDeltaTime;
            if (behaviorTimer >= behaviorDuration || activeBehavior == default(BackboneBehaviorType) && behaviorTimer == 0f)
            {
                activeBehavior = BackboneBehaviorType.VanishAppearCycle;//(BackboneBehaviorType)rng.Next(Enum.GetNames(typeof(BackboneBehaviorType)).Length);
                behaviorTimer = 0f;
            }
        }

        switch (activeBehavior)
        {
            case BackboneBehaviorType.AdvanceUpMap:
                DoAdvanceUpMapBehavior();
                return;

            case BackboneBehaviorType.Strafe:
                MoveTowardEnemyWithOffset(90f);
                break;

            case BackboneBehaviorType.ChargeAt:
                MoveTowardEnemyWithOffset(0f);
                break;

            case BackboneBehaviorType.ChargeAway:
                MoveTowardEnemyWithOffset(180f);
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

    private void MoveTowardEnemyWithOffset(float baseAngleOffset)
    {
        Vector3 toEnemy = (enemyAgent != null) ? (enemyAgent.transform.position - transform.position).normalized : transform.forward;
        Vector3 dir = Quaternion.Euler(0, baseAngleOffset + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        moveScript.horizontal = dir.x >= 0 ? 1 : -1;
        moveScript.vertical = dir.z >= 0 ? 1 : -1;
    }

    private void MoveZigZag()
    {
        Vector3 toEnemy = (enemyAgent != null) ? (enemyAgent.transform.position - transform.position).normalized : transform.forward;
        if (behaviorTimer % 1.0f > 0.5f)
            zigzagDirection = Quaternion.Euler(0, 90 * (UnityEngine.Random.value > 0.5f ? 1 : -1) + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        moveScript.horizontal = zigzagDirection.x >= 0 ? 1 : -1;
        moveScript.vertical = zigzagDirection.z >= 0 ? 1 : -1;
    }

    private void MoveStraightWithStutter()
    {
        Vector3 toEnemy = (enemyAgent != null) ? (enemyAgent.transform.position - transform.position).normalized : transform.forward;
        stutterCooldown -= Time.fixedDeltaTime;
        Vector3 dir = Quaternion.Euler(0, UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
        if (stutterCooldown <= 0)
        {
            if (UnityEngine.Random.value < 0.3f)
            {
                moveScript.horizontal = 0;
                moveScript.vertical = 0;
            }
            stutterCooldown = 0.5f;
        }
        else
        {
            moveScript.horizontal = dir.x >= 0 ? 1 : -1;
            moveScript.vertical = dir.z >= 0 ? 1 : -1;
        }
    }

    private void DoErraticTeleportBehavior()
    {
        erraticTimer += Time.fixedDeltaTime;

        // frantic movement
        moveScript.horizontal = UnityEngine.Random.Range(-1, 2);
        moveScript.vertical = UnityEngine.Random.Range(-1, 2);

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

    private void AimAndShootAtEnemy()
    {
        if (enemyAgent != null)
        {
            float baseAngle = Quaternion.LookRotation(enemyAgent.transform.position - transform.position, Vector3.up).eulerAngles.y;
            float offset = UnityEngine.Random.Range(-5f, 5f);
            float passAngle = baseAngle + offset - (shootScript.team == 1 ? 180f : 0f);
            passAngle = Mathf.Repeat(passAngle, 360f);

            shooting = true;
            shootScript.AIFire(passAngle, 1);
        }
    }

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
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 72f;
                transform.position = originalPosition + offset;
            }
            else
            {
                // 50% chance: keep the original "advance up map" straight positioning
                float targetZ = (enemyTeam == 0) ? 72f : -40f;
                transform.position = new Vector3(transform.position.x, 0f, targetZ);
            }

            // Reset movement so they don’t slide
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

    private void DoVanishAppearCycleBehavior()
    {
        if (moveScript == null || shootScript == null) return;

        int teamDir = (shootScript.team == 0) ? 1 : 1; // team 0 moves +Z, team 1 moves -Z
        float phaseDuration = 2f + UnityEngine.Random.Range(0f, 3f); // 2–5 seconds active
        behaviorTimer += Time.fixedDeltaTime;

        // First few seconds = anchored phase
        if (behaviorTimer < phaseDuration)
        {
            // Hold steady at AdvanceUpMap anchor
            float baseZ = (shootScript.team == 0) ? 72f : -40f;
            transform.position = new Vector3(transform.position.x, 0f, baseZ);

            moveScript.horizontal = 0;
            moveScript.vertical = 0;
            shooting = false;
        }
        else
        {
            // Now teleport into the "active" phase
            if (behaviorTimer < phaseDuration + 3f)
            {
                if (!farDummy)
                {
                    float xOffset = UnityEngine.Random.Range(-10f, 10f);
                    Vector3 offset = new Vector3(xOffset, 0f, 13f * teamDir);
                    transform.position += offset;
                    farDummy = true;

                    // pick a random regular play behavior for the reappear window
                    activeBehavior = RandomNonAdvanceBehavior();
                    behaviorTimer = 0f; // reset timer so sub-behavior runs cleanly
                }
            }
            else
            {
                // After active phase ends, reset and repeat vanish phase
                farDummy = false;
                behaviorTimer = 0f;
            }
        }
    }


    private void RestoreOriginalPositionIfNeeded()
    {
        if (originalPositionSaved)
        {
            transform.position = originalPosition;
            originalPositionSaved = false;
        }
    }

    public void SafeAddReward(float r)
    {
        if (!backboneControlled) AddReward(1f * r);
    }
    private void OnGUI()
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
    }

}

