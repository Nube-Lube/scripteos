//using static UnityEditor.Searcher.SearcherWindow.Alignment;
using Mirror;
using Mirror.BouncyCastle.Security;
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Experimental.AI;
using UnityEngine.Profiling;

[CLSCompliant(false)]
public class TestAgent : Agent
{
    public bool naughty;
    public AgentIdentity agentIdentity;
    public shootScript shootScript;
    public movementScript moveScript;
    public GameObject enemyAgent;
    public string notes, output;
    public float difficulty;
    public bool shooting;
    public int state;
    private Dictionary<string, GameObject[]> tagCache = new Dictionary<string, GameObject[]>();
    private float cacheRefreshTimer = 0f;
    private float cacheRefreshInterval = 1f; // Refresh every 1 second

    private void Update()
    {
    }

    void FixedUpdate()
    {
        cacheRefreshTimer += Time.fixedDeltaTime;
        if (cacheRefreshTimer >= cacheRefreshInterval)
        {
            tagCache["player"] = GameObject.FindGameObjectsWithTag("player");
            tagCache["enemy"] = GameObject.FindGameObjectsWithTag("enemy");
            cacheRefreshTimer = 0f;

            if (shootScript != null)
            {
                GameObject[] players = tagCache.ContainsKey("player") ? tagCache["player"] : new GameObject[0];
                GameObject[] enemies = tagCache.ContainsKey("enemy") ? tagCache["enemy"] : new GameObject[0];

                GetComponent<DecisionRequester>().DecisionPeriod = (int)(5 * (0.02f / Time.fixedDeltaTime));
                difficulty = shootScript.level;
                try
                {
                    if (shootScript.aiTrainingMode)
                    {
                        foreach (GameObject g in players)
                        {
                            TestAgent tagent = g.GetComponent<TestAgent>();
                            shootScript ts = g.GetComponent<shootScript>();

                            if ((tagent == null && ts.team != shootScript.team) || (tagent != null && ts.world == shootScript.world && tagent.agentIdentity.netId != agentIdentity.netId && (shootScript.aiTrainingMode || ts.team != shootScript.team)))
                            {
                                if (enemyAgent == null || Vector3.Distance(g.transform.position, transform.position) < Vector3.Distance(enemyAgent.transform.position, transform.position))
                                    enemyAgent = g;
                            }
                        }
                        if (enemyAgent == null || enemyAgent.tag != "enemy")
                        {
                            foreach (GameObject g in enemies)
                            {
                                if (enemyAgent == null || Vector3.Distance(g.transform.position, transform.position) < Vector3.Distance(enemyAgent.transform.position, transform.position))
                                    enemyAgent = g;
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.Log("Error finding enemy agent: " + e.Message);
                }
            }
        }
    }

    public override void OnEpisodeBegin()
    {
        state = (int)UnityEngine.Random.Range(0, 10);

        foreach (GameObject b in GameObject.FindGameObjectsWithTag("projectile"))
        {
            Destroy(b);
        }

        if (shootScript == null)
        {
            shootScript = gameObject.GetComponent<shootScript>();
            shootScript.Reset();
            if (shootScript.gameManager != null && !shootScript.aiTrainingMode)
                shootScript.gameManager.agentPos = new Vector3(UnityEngine.Random.value * 13, 0, UnityEngine.Random.value * 25);
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        if (!shootScript.isClientOnly)
        {
            ActionSegment<int> discreteActions = actionsOut.DiscreteActions;
            ActionSegment<float> continuousActions = actionsOut.ContinuousActions;
            discreteActions[0] = (int)Mathf.Round(Input.GetAxis("Horizontal")) + 1;
            discreteActions[1] = (int)Mathf.Round(Input.GetAxis("Vertical")) + 1;
            discreteActions[2] = Input.GetKey(KeyCode.Space) ? 1 : 0;
            continuousActions[0] = Input.mousePosition.x / 180f / 5 - 0.5f;
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        if (shootScript != null && enemyAgent != null)
        {
            notes = "";
            Vector3 posDiff = transform.position - enemyAgent.transform.position;
            sensor.AddObservation(new Vector3(posDiff.x / 20f, 0, posDiff.z / 32f) * (shootScript.team == 0 ? 1 : -1));
            notes += "position diff: " + (new Vector3(posDiff.x / 20f, 0, posDiff.z / 32f) * (shootScript.team == 0 ? 1 : -1));
            sensor.AddObservation(transform.forward * (shootScript.team == 0 ? 1 : -1));
            notes += "my dir: " + (transform.forward * (shootScript.team == 0 ? 1 : -1));
            sensor.AddObservation(Vector3.Distance(transform.position, enemyAgent.transform.position) / 20f);
            notes += "\ndistance to enemy: " + Vector3.Distance(transform.position, enemyAgent.transform.position) / 20f;
            sensor.AddObservation(moveScript.velocity.normalized * (shootScript.team == 0 ? 1 : -1));
            notes += "\nmy vel: " + moveScript.velocity.normalized * (shootScript.team == 0 ? 1 : -1);
            sensor.AddObservation(moveScript.velocity.magnitude / 500f);
            notes += "\nmy speed: " + moveScript.velocity.magnitude / 500f;

            // Determine whether to use normal observations or visioning
            bool useNormalObservations = shootScript.gameManager.dummyEye || !shootScript.gameManager.visioning;

            if (useNormalObservations)
            {
                // Normal movementScript-based observations
                sensor.AddObservation(enemyAgent.GetComponent<movementScript>().velocity.magnitude / 500f);
                notes += "\nenemy speed: " + enemyAgent.GetComponent<movementScript>().velocity.magnitude / 500f;
                sensor.AddObservation(enemyAgent.GetComponent<movementScript>().velocity.normalized * (shootScript.team == 0 ? 1 : -1));
                notes += "\nenemy vel: " + enemyAgent.GetComponent<movementScript>().velocity.normalized * (shootScript.team == 0 ? 1 : -1);
                sensor.AddObservation(Vector3.Dot(transform.forward, enemyAgent.GetComponent<movementScript>().velocity.normalized));
                sensor.AddObservation(Vector3.Cross(transform.forward, enemyAgent.GetComponent<movementScript>().velocity.normalized).y);
                notes += "\n enemy local vel: " + Vector3.Dot(transform.forward, enemyAgent.GetComponent<movementScript>().velocity.normalized) + ", " + Vector3.Cross(transform.forward, enemyAgent.GetComponent<movementScript>().velocity.normalized).y;
            }
            else
            {
                // Visioning-specific observations
                sensor.AddObservation(enemyAgent.GetComponent<soypro>().velocity.magnitude / 3f);
                notes += "\nenemy speed: " + enemyAgent.GetComponent<soypro>().velocity.magnitude / 3f;
                sensor.AddObservation(enemyAgent.GetComponent<soypro>().velocity.normalized * (shootScript.team == 0 ? 1 : -1));
                notes += "\nenemy vel: " + enemyAgent.GetComponent<soypro>().velocity.normalized * (shootScript.team == 0 ? 1 : -1);
                sensor.AddObservation(Vector3.Dot(transform.forward, enemyAgent.GetComponent<soypro>().velocity.normalized));
                sensor.AddObservation(Vector3.Cross(transform.forward, enemyAgent.GetComponent<soypro>().velocity.normalized).y);
                notes += "\n enemy local vel: " + Vector3.Dot(transform.forward, enemyAgent.GetComponent<soypro>().velocity.normalized) + ", " + Vector3.Cross(transform.forward, enemyAgent.GetComponent<soypro>().velocity.normalized).y;
            }

            // Common observations
            sensor.AddObservation(shootScript.ammo / 3f);
            notes += "\nammo: " + shootScript.ammo / 3f;
            sensor.AddObservation(Vector3.Dot(transform.forward, (enemyAgent.transform.position - transform.position).normalized));
            sensor.AddObservation(Vector3.Cross(transform.forward, (enemyAgent.transform.position - transform.position).normalized).y);
            notes += "\n direction to enemy: " + Vector3.Dot(transform.forward, (enemyAgent.transform.position - transform.position).normalized) + ", " + Vector3.Cross(transform.forward, (enemyAgent.transform.position - transform.position).normalized).y;
            sensor.AddObservation(shootScript.team);
            notes += "\n team: " + shootScript.team;

            // Closest bullet observations
            float dist = 40;
            GameObject closestBullet = null;
            foreach (GameObject bullet in GameObject.FindGameObjectsWithTag("projectile"))
            {
                if (bullet.GetComponent<bulletScript>().playerNum != agentIdentity.netId && Vector3.Distance(bullet.transform.position, transform.position) < dist)
                {
                    closestBullet = bullet;
                    dist = Vector3.Distance(bullet.transform.position, transform.position);
                }
            }
            if (dist != 40)
            {
                sensor.AddObservation((closestBullet.transform.position.x - transform.position.x) / 20f * (shootScript.team == 0 ? 1 : -1));
                notes += "\n closest bullet x diff: " + (closestBullet.transform.position.x - transform.position.x) / 20f * (shootScript.team == 0 ? 1 : -1);
                sensor.AddObservation((closestBullet.transform.position.z - transform.position.z) / 32f * (shootScript.team == 0 ? 1 : -1));
                notes += "\n closest bullet z diff: " + (closestBullet.transform.position.z - transform.position.z) / 32f * (shootScript.team == 0 ? 1 : -1);
                sensor.AddObservation(closestBullet.GetComponent<bulletScript>().velocity.normalized * (shootScript.team == 0 ? 1 : -1));
                notes += "\n closest bullet velocity: " + closestBullet.GetComponent<bulletScript>().velocity.normalized * (shootScript.team == 0 ? 1 : -1);
                sensor.AddObservation(closestBullet.GetComponent<bulletScript>().velocity.magnitude / 10f);
                notes += "\n closest bullet speed: " + closestBullet.GetComponent<bulletScript>().velocity.magnitude / 10f;
            }
            else
            {
                sensor.AddObservation(5);
                notes += "\n closest bullet x dif: " + 5;
                sensor.AddObservation(5);
                notes += "\n closest bullet z dif: " + 5;
                sensor.AddObservation(Vector3.zero);
                notes += "\n closest bullet velocity: " + Vector3.zero;
                sensor.AddObservation(0);
                notes += "\n closest bullet speed: " + 0;
            }

            // Health observations
            sensor.AddObservation(shootScript.health / 7400f);
            notes += "\nhealth: " + shootScript.health / 7400f;
            if (useNormalObservations)
            {
                sensor.AddObservation(enemyAgent.GetComponent<shootScript>().health / 7400f);
                notes += "\nenemy health: " + enemyAgent.GetComponent<shootScript>().health / 7400f;
            }
            else
            {
                sensor.AddObservation(1);
                notes += "\nenemy health: " + 1;
            }

            notes += "\nstrafing: " + Vector3.Cross(moveScript.velocity.normalized, (enemyAgent.transform.position - transform.position).normalized).magnitude;
            notes += output;
        }
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (shootScript != null && moveScript != null)
        {
            output = ("\nactions: " + actions.DiscreteActions[0] + ", " + actions.DiscreteActions[1] + ", "
                + actions.DiscreteActions[2] + ", " + actions.ContinuousActions[0] + "\nReward: " + GetCumulativeReward());

            moveScript.horizontal = 1 * (actions.DiscreteActions[0] - 1);
            moveScript.vertical = 1 * (actions.DiscreteActions[1] - 1);

            shooting = actions.DiscreteActions[2] == 1;
            float rotationOffset = actions.ContinuousActions[0] * 180f + ((naughty ? 180f : 0f)) + ((shootScript.team == 0) ? 0f : 180f);

            if (GetComponent<BehaviorParameters>().BehaviorType == BehaviorType.InferenceOnly)
            {
                shootScript.AIFire((Quaternion.LookRotation(enemyAgent.transform.position - transform.position, transform.up).eulerAngles.y + actions.ContinuousActions[0] * 180 + ((shootScript.team == 0) ? 0 : 180)), actions.DiscreteActions[2]);
            }
            else
            {
                shootScript.AIFire(Quaternion.LookRotation(enemyAgent.transform.position - transform.position, transform.up).eulerAngles.y + rotationOffset, actions.DiscreteActions[2]);
            }
        }
    }
}
