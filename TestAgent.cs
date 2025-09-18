using System;
using System.Collections.Generic;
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
    public string notes;
    public bool shooting;
    public int state;

    private Dictionary<string, GameObject[]> tagCache = new Dictionary<string, GameObject[]>();
    private float cacheRefreshTimer = 0f;
    private const float cacheRefreshInterval = 1f;

    // Backbone
    public bool backboneControlled = false;
    public enum BackboneBehaviorType { Strafe, ChargeAt, ChargeAway, ZigZag, StraightWithStutter }
    public BackboneBehaviorType activeBehavior;
    private float behaviorTimer = 0f;
    private const float behaviorDuration = 0.5f;
    private Vector3 zigzagDirection;
    private float stutterCooldown = 0f;

    // Hybrid
    public bool hybridMode = false;
    private float hybridTimer = 0f;
    private const float hybridInterval = 5f;
    private System.Random rng = new System.Random();

    // ML-Agents
    private DecisionRequester dr;
    private BehaviorParameters bp;

    // Global caches
    private static GameObject[] s_cachedPlayers = new GameObject[0];
    private static GameObject[] s_cachedProjectiles = new GameObject[0];
    private static float s_lastGlobalCacheTime = -999f;
    private const float s_globalCacheInterval = 0.25f;

    private void Awake()
    {
        dr = GetComponent<DecisionRequester>();
        bp = GetComponent<BehaviorParameters>();
    }

    private void FixedUpdate()
    {
        if (gameObject.tag != "player") return;

        UpdateGlobalCaches();

        tagCache["player"] = s_cachedPlayers;
        tagCache["enemy"] = s_cachedPlayers;

        UpdateEnemy();

        if (backboneControlled && bp != null)
        {
            bp.BehaviorType = BehaviorType.HeuristicOnly;
            if (dr != null) dr.enabled = false;
            return;
        }

        if (bp != null)
        {
            if (bp.Model == null)
            {
                bp.BehaviorType = BehaviorType.Default;
                if (dr != null) dr.enabled = true;
            }
            else
            {
                bp.BehaviorType = BehaviorType.InferenceOnly;
                if (dr != null) dr.enabled = false;
            }
        }
    }

    private static void UpdateGlobalCaches()
    {
        if (Time.time - s_lastGlobalCacheTime < s_globalCacheInterval) return;
        s_lastGlobalCacheTime = Time.time;

        s_cachedPlayers = Array.FindAll(GameObject.FindGameObjectsWithTag("player"), g => g != null && g.activeInHierarchy);
        s_cachedProjectiles = Array.FindAll(GameObject.FindGameObjectsWithTag("projectile"), g => g != null && g.activeInHierarchy);
    }

    private void UpdateEnemy()
    {
        if (gameObject.tag != "player") { enemyAgent = null; return; }

        float closestDist = float.MaxValue;
        GameObject closest = null;

        foreach (var e in s_cachedPlayers)
        {
            if (e == null || e == gameObject) continue;
            float dist = Vector3.SqrMagnitude(transform.position - e.transform.position);
            if (dist < closestDist)
            {
                closestDist = dist;
                closest = e;
            }
        }
        enemyAgent = closest;
    }

    public override void OnEpisodeBegin()
    {
        if (gameObject.tag != "player") return;

        var allAgents = GameObject.FindObjectsOfType<TestAgent>();
        bool ppoAssigned = false;

        foreach (var a in allAgents)
        {
            if (a.gameObject.tag != "player") continue;

            if (!ppoAssigned)
            {
                a.backboneControlled = UnityEngine.Random.value < 0f;
                if (!a.backboneControlled) ppoAssigned = true;
            }

            if (a.backboneControlled)
            {
                a.hybridMode = UnityEngine.Random.value < 0.3f;
                a.activeBehavior = (BackboneBehaviorType)a.rng.Next(Enum.GetNames(typeof(BackboneBehaviorType)).Length);
                a.behaviorTimer = 0f;
                a.hybridTimer = 0f;
                a.stutterCooldown = 0f;
            }

            if (a.bp != null)
            {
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

            a.transform.position = new Vector3(UnityEngine.Random.Range(-6f, 6f), 0f, UnityEngine.Random.Range(-12f, 12f));

            if (a.shootScript != null)
            {
                a.transform.rotation = a.shootScript.team == 0
                    ? Quaternion.Euler(0, 0, 0)
                    : Quaternion.Euler(0, 180, 0);
                a.shootScript.Reset();
            }

            a.state = UnityEngine.Random.Range(0, 10);
        }

        foreach (var b in s_cachedProjectiles)
        {
            if (b != null) Destroy(b);
        }
        s_cachedProjectiles = new GameObject[0];
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (gameObject.tag != "player") return;
        if (backboneControlled)
        {
            ExecuteBackboneBehavior();
            return;
        }

        if (shootScript != null && moveScript != null && enemyAgent != null)
        {
            moveScript.horizontal = actions.DiscreteActions[0] - 1;
            moveScript.vertical = actions.DiscreteActions[1] - 1;
            shooting = actions.DiscreteActions[2] == 1;

            float baseAngle = Quaternion.LookRotation(enemyAgent.transform.position - transform.position, Vector3.up).eulerAngles.y;
            float rotationOffset = actions.ContinuousActions[0] * 180f + (naughty ? 180f : 0f);
            float desiredAngle = baseAngle + rotationOffset;

            float passAngle = desiredAngle - (shootScript.team == 1 ? 180f : 0f);
            passAngle = Mathf.Repeat(passAngle, 360f);

            shootScript.AIFire(passAngle, actions.DiscreteActions[2]);
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        bool buildNotes = false;
        try { buildNotes = (shootScript != null && shootScript.gameManager.level == 1); } catch { buildNotes = false; }

        if (buildNotes) notes = "";

        if (gameObject.tag != "player")
        {
            AddZeroObservations(sensor);
            return;
        }

        float teamSign = 1f;
        if (shootScript != null) teamSign = (shootScript.team == 0) ? 1f : -1f;

        // Self velocity
        Vector3 myVel = (moveScript != null) ? moveScript.velocity : Vector3.zero;
        sensor.AddObservation(myVel.x / 20f);
        sensor.AddObservation(myVel.z / 20f);
        sensor.AddObservation(myVel.magnitude / 20f);
        sensor.AddObservation(transform.forward.x * teamSign);
        sensor.AddObservation(transform.forward.z * teamSign);
        sensor.AddObservation(1f);

        if (buildNotes)
        {
            notes += $"my vel: ({myVel.x / 20f:F3}, {myVel.z / 20f:F3})\n";
            notes += $"my speed: {myVel.magnitude / 20f:F3}\n";
            notes += $"my dir: ({transform.forward.x * teamSign:F3}, {transform.forward.z * teamSign:F3})\n";
        }

        // Enemy
        if (enemyAgent != null)
        {
            bool useNormalObs = true;
            try { useNormalObs = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning; } catch { }

            Vector3 posDiff = transform.position - enemyAgent.transform.position;
            sensor.AddObservation((posDiff.x / 20f) * teamSign);
            sensor.AddObservation((posDiff.z / 32f) * teamSign);
            sensor.AddObservation(posDiff.magnitude / 40f);

            Vector3 enemyVel = Vector3.zero;
            if (useNormalObs)
            {
                var mv = enemyAgent.GetComponent<movementScript>();
                if (mv != null) enemyVel = mv.velocity;
            }
            else
            {
                var soy = enemyAgent.GetComponent<soypro>();
                if (soy != null) enemyVel = soy.velocity;
            }

            sensor.AddObservation((enemyVel.x / 20f) * teamSign);
            sensor.AddObservation((enemyVel.z / 20f) * teamSign);
            sensor.AddObservation(enemyVel.magnitude / 20f);

            Vector3 relDir = (enemyAgent.transform.position - transform.position).normalized;
            sensor.AddObservation(Vector3.Dot(transform.forward * teamSign, relDir));
            sensor.AddObservation(Vector3.Cross(transform.forward * teamSign, relDir).y);
        }
        else
        {
            for (int i = 0; i < 7; i++) sensor.AddObservation(0f);
        }

        // Bullets
        int K = 3;
        if (s_cachedProjectiles != null)
        {
            var sorted = new List<(GameObject, float)>();
            foreach (var b in s_cachedProjectiles)
            {
                if (b == null) continue;
                var bs = b.GetComponent<bulletScript>();
                if (bs == null || bs.playerNum == agentIdentity.netId) continue;
                sorted.Add((b, Vector3.SqrMagnitude(b.transform.position - transform.position)));
            }
            sorted.Sort((a, b) => a.Item2.CompareTo(b.Item2));

            for (int i = 0; i < K; i++)
            {
                if (i < sorted.Count)
                {
                    var bObj = sorted[i].Item1;
                    var bs = bObj.GetComponent<bulletScript>();
                    Vector3 rel = bObj.transform.position - transform.position;
                    Vector3 vel = bs != null ? bs.velocity : Vector3.zero;
                    float speed = vel.magnitude;
                    float tImpact = (speed > 0.01f) ? (rel.magnitude / speed) : 5f;

                    sensor.AddObservation((rel.x / 20f) * teamSign);
                    sensor.AddObservation((rel.z / 32f) * teamSign);
                    sensor.AddObservation((vel.x / 20f) * teamSign);
                    sensor.AddObservation((vel.z / 20f) * teamSign);
                    sensor.AddObservation(speed / 20f);
                    sensor.AddObservation(Mathf.Clamp(tImpact / 3f, 0f, 1f));
                }
                else
                {
                    for (int j = 0; j < 6; j++) sensor.AddObservation(0f);
                }
            }
        }

        if (buildNotes)
            notes += $"\n Reward: {Mathf.Round(GetCumulativeReward() * 1000f) / 1000f}";
    }

    private void AddZeroObservations(VectorSensor sensor)
    {
        for (int i = 0; i < 6 + 7 + 3 * 6; i++) sensor.AddObservation(0f);
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var discrete = actionsOut.DiscreteActions;
        discrete[0] = UnityEngine.Random.Range(0, 3);
        discrete[1] = UnityEngine.Random.Range(0, 3);
        discrete[2] = UnityEngine.Random.Range(0, 2);
    }

    private void ExecuteBackboneBehavior()
    {
        if (enemyAgent == null || moveScript == null || shootScript == null) return;

        if (hybridMode)
        {
            hybridTimer += Time.fixedDeltaTime;
            if (hybridTimer >= hybridInterval)
            {
                activeBehavior = (BackboneBehaviorType)rng.Next(Enum.GetNames(typeof(BackboneBehaviorType)).Length);
                hybridTimer = 0f;
            }
        }

        behaviorTimer += Time.fixedDeltaTime;
        Vector3 toEnemy = (enemyAgent.transform.position - transform.position).normalized;

        switch (activeBehavior)
        {
            case BackboneBehaviorType.Strafe:
                {
                    float sign = Mathf.Sin(Time.time * 3f) > 0 ? 1f : -1f;
                    Vector3 dir = Quaternion.Euler(0, 90 * sign + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
                    moveScript.horizontal = dir.x >= 0 ? 1 : -1;
                    moveScript.vertical = dir.z >= 0 ? 1 : -1;
                }
                break;
            case BackboneBehaviorType.ChargeAt:
                {
                    Vector3 dir = Quaternion.Euler(0, UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
                    moveScript.horizontal = dir.x >= 0 ? 1 : -1;
                    moveScript.vertical = dir.z >= 0 ? 1 : -1;
                }
                break;
            case BackboneBehaviorType.ChargeAway:
                {
                    Vector3 dir = Quaternion.Euler(0, 180 + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
                    moveScript.horizontal = dir.x >= 0 ? 1 : -1;
                    moveScript.vertical = dir.z >= 0 ? 1 : -1;
                }
                break;
            case BackboneBehaviorType.ZigZag:
                {
                    if (behaviorTimer > behaviorDuration)
                    {
                        zigzagDirection = Quaternion.Euler(0, 90 * (UnityEngine.Random.value > 0.5f ? 1 : -1) + UnityEngine.Random.Range(-10f, 10f), 0) * toEnemy;
                        behaviorTimer = 0f;
                    }
                    moveScript.horizontal = zigzagDirection.x >= 0 ? 1 : -1;
                    moveScript.vertical = zigzagDirection.z >= 0 ? 1 : -1;
                }
                break;
            case BackboneBehaviorType.StraightWithStutter:
                {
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
                break;
        }

        float baseAngle = Quaternion.LookRotation(enemyAgent.transform.position - transform.position, Vector3.up).eulerAngles.y;
        float passAngle = baseAngle - (shootScript.team == 1 ? 180f : 0f);
        passAngle = Mathf.Repeat(passAngle, 360f);

        shooting = true;
        shootScript.AIFire(passAngle, 1);
    }

    public void SafeAddReward(float r)
    {
        if (!backboneControlled) AddReward(r);
    }
}
