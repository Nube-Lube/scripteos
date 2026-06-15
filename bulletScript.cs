using Mirror;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CLSCompliant(false)]
public class bulletScript : NetworkBehaviour
{
    public GameManager gameManager;
    public GameObject myPlayer;
    public Vector3 velocity;
    public GameObject model;
    public Vector2 targetPos;
    public shootScript shoot, myShoot;
    public int speed, damage, typ;
    private float spd;
    private int dmg;
    public bool thrown, willHit;
    public int playerNum;
    public uint playerId;
    public float lifeTime;
    public float life, nextHit;
    public bool seeable;
    private GameObject enemy;
    public float obsDelay;

    private const int observationHistoryCapacity = 256;
    private readonly Vector3[] positionHistory = new Vector3[observationHistoryCapacity];
    private readonly Vector3[] velocityHistory = new Vector3[observationHistoryCapacity];
    private readonly float[] timeHistory = new float[observationHistoryCapacity];
    private int historyWriteIndex;
    private int historyCount;

    // --- Persistent bullet state machine ---
    public enum BulletState { Idle, Flying, Stuck, Returning }
    public BulletState state = BulletState.Idle; // persistent bullets stay Idle; non-persistent set to Flying in Clone()
    public bool isPersistent = false; // true = this is one of the 3 persistent bullets for an AI agent
    
    // --- Boomerang return fields ---
    public float returnSpeed = 0.16f; // speed when returning to owner
    
    // --- Stuck state fields (bullet sticks at hit point until player moves away) ---
    public Vector3 stuckPosition = Vector3.zero; // world position where bullet sticks
    public GameObject stuckTarget = null; // the player that was hit — track their distance
    public float stuckReleaseDist = 3f; // how far the hit player must move before bullet returns

    // Start is called before the first frame update
    void Start()
    {
        gameManager = GameObject.FindWithTag("GameManager")?.GetComponent<GameManager>();
        if (obsDelay <= 0f)
        {
            obsDelay = UnityEngine.Random.Range(0f, 0.3f);
        }

        // Persistent bullets: skip all legacy initialization.
        // CreatePersistentBullets() sets myPlayer/isPersistent before Start() runs,
        // and Launch() handles all setup when the bullet is actually fired.
        if (isPersistent)
        {
            return;
        }

        // Non-persistent bullet: ensure state is Flying
        if (state == BulletState.Idle)
            state = BulletState.Flying;

        // Legacy non-persistent bullet initialization
        BulletList.bullets.Add(this);
        spd = speed / 1000f;
        life *= 9.5f;
        dmg = damage;
        if (myPlayer != null && myPlayer.name.Contains("AIPlayer") && UnityEngine.Random.value < 1f)
        {
            float rand = 0.7f + UnityEngine.Random.Range(0f, 0.6f);
            spd *= rand * 1.3f;
            life /= rand;
            transform.Rotate(0f, UnityEngine.Random.Range(-2, 2), 0f);
        }
        lifeTime = Time.time + life;
        myShoot = myPlayer != null ? myPlayer.GetComponent<shootScript>() : null;
        if (myPlayer != null && !myPlayer.name.Contains("AIPlayer"))
            shoot = gameManager.myPlayer.GetComponent<shootScript>();
        if (myShoot != null && myShoot.type == 1 && !myShoot.firstStarPower)
        {
            spd *= 1.11f;
        }
        velocity = transform.forward * spd;
        if (thrown && model != null)
        {
            model.GetComponent<BoxCollider>().enabled = false;
            velocity.y = life * 0.4f;
        }
        if (typ == 6)
            nextHit = Time.time + 1;
    }

    /// <summary>
    /// Launch this persistent bullet from its owner's position in the given direction.
    /// Transitions from Idle to Flying state.
    /// </summary>
    public void Launch(Vector3 origin, Vector3 direction, float bulletSpeed, int bulletDamage, int bulletType, float bulletLife)
    {
        // Snap to origin
        transform.position = origin;
        spd = bulletSpeed / 1100f;
        dmg = bulletDamage;
        typ = bulletType;
        life = bulletLife * 1.1f;
        velocity = direction.normalized * spd;
        transform.forward = direction.normalized;
        seeable = true;
        willHit = false;
        nextHit = 0f;
        stuckTarget = null;
        state = BulletState.Flying;
        ResetObservationHistory();

        // Set lifetime for persistent bullets so they boomerang back when it expires
        if (isPersistent)
        {
            lifeTime = Time.time + life;
        }
    
        // Show the bullet
        if (model != null) model.SetActive(true);
        gameObject.SetActive(true);
    
        // Re-add to BulletList if not present
        if (!BulletList.bullets.Contains(this))
        {
            BulletList.bullets.Add(this);
        }
    }

    /// <summary>
    /// Stick the bullet at the collision point. It stays here until the hit player
    /// moves more than stuckReleaseDist away, then it boomerangs back to its owner.
    /// Transitions from Flying to Stuck state.
    /// </summary>
    public void StartStuck(GameObject hitPlayer)
    {
        state = BulletState.Stuck;
        velocity = Vector3.zero;
        willHit = false;
        nextHit = 0f;
        stuckPosition = transform.position;
        stuckTarget = hitPlayer;
    }

    /// <summary>
    /// Start the boomerang return — bullet flies back to its owner.
    /// Transitions from Flying/Stuck to Returning state.
    /// </summary>
    public void StartReturning()
    {
        state = BulletState.Returning;
        velocity = Vector3.zero;
        willHit = false;
        nextHit = 0f;
        stuckTarget = null;
    }

    /// <summary>
    /// Recall this bullet back to its owner immediately (e.g. on episode reset).
    /// </summary>
    public void Recall()
    {
        state = BulletState.Idle;
        velocity = Vector3.zero;
        seeable = false;
        willHit = false;
        nextHit = 0f;
        stuckTarget = null;

        // Persistent bullets stay visible when idle (stick to player)
        // Non-persistent bullets get hidden (they're going back to pool)
        if (!isPersistent && model != null) model.SetActive(false);

        // Snap to owner
        if (myPlayer != null)
        {
            transform.position = myPlayer.transform.position + Vector3.up * 0.5f;
        }

        // Remove from BulletList
        if (BulletList.bullets.Contains(this))
        {
            BulletList.bullets.Remove(this);
        }

        ResetObservationHistory();
    }

    // Update is called once per frame
    void Update()
    {
        // No more lifeTime-based destruction for persistent bullets
        // The state machine handles everything
    }

    void FixedUpdate()
    {
        switch (state)
        {
        case BulletState.Idle:
            // Stick to owner player
            if (myPlayer != null)
            {
                transform.position = myPlayer.transform.position + Vector3.up * 0.5f;
            }
            RecordObservationSample();
            return;
    
        case BulletState.Flying:
            // Check lifetime — non-persistent bullets destroy, persistent bullets boomerang back
            if (lifeTime > 0 && Time.time >= lifeTime)
            {
                if (isPersistent)
                {
                    StartReturning();
                }
                else
                {
                    Destroy();
                }
                return;
            }

            // Normal flight physics
            DoFlightPhysics();
            break;

        case BulletState.Stuck:
            // Stay at the collision point until the hit player moves far enough away
            transform.position = stuckPosition;
            velocity = Vector3.zero;

            if (stuckTarget != null)
            {
                Vector3 targetPos = stuckTarget.transform.position;
                Vector3 toTarget = targetPos - stuckPosition;
                toTarget.y = 0f;
                float distToTarget = toTarget.magnitude;

                if (distToTarget >= stuckReleaseDist)
                {
                    // Player moved far enough — start boomeranging back
                    StartReturning();
                }
            }
            else
            {
                // Hit player is gone — start returning immediately
                StartReturning();
            }
            RecordObservationSample();
            break;

        case BulletState.Returning:
            // Boomerang back to owner
            if (myPlayer != null)
            {
                Vector3 targetPos = myPlayer.transform.position + Vector3.up * 0.5f;
                Vector3 toOwner = targetPos - transform.position;
                toOwner.y = 0f;
                float dist = toOwner.magnitude;

                if (dist < 0.5f)
                {
                    // Arrived at owner — snap to idle
                    Recall();
                    return;
                }

                // Fly toward owner at return speed
                Vector3 dir = toOwner.normalized;
                velocity = dir * returnSpeed;
                transform.position += velocity;
                transform.forward = dir;
            }
            else
            {
                // No owner reference — just recall immediately
                Recall();
            }
            RecordObservationSample();
            break;
        }
    }
    
    private void DoFlightPhysics()
    {
        if (thrown)
        {
            velocity.y -= 0.015f;
            transform.LookAt(transform.position + velocity);
        }
        if (transform.position.y < 0 && thrown)
        {
            transform.position = new Vector3(transform.position.x, 0, transform.position.z);
            velocity.y = 0;
        }

        Vector3 nextPos = transform.position + velocity;

        // get enemy reference
        enemy = myShoot != null && myShoot.aiScript != null ? myShoot.aiScript.enemyAgent : null;

        bool hitPlayer = false;
        Collider hitCol = null;
        if (enemy != null)
        {
            float dist = Vector3.Distance(transform.position, enemy.transform.position);
            float hitRange = 1.1f * (myShoot != null ? myShoot.hitRangeMultiplier : 1f);
            if (dist <= hitRange)
            {
                hitPlayer = true;
                hitCol = enemy.GetComponent<Collider>();
            }
        }

        if (hitPlayer)
        {
            transform.position = nextPos;
            bulletCollision(hitCol);
        }
        else
        {
            transform.position = nextPos;
        }

        seeable = true;
        RecordObservationSample();
    }

    private void RecordObservationSample()
    {
        positionHistory[historyWriteIndex] = transform.position;
        velocityHistory[historyWriteIndex] = velocity;
        timeHistory[historyWriteIndex] = Time.time;
        historyWriteIndex = (historyWriteIndex + 1) % observationHistoryCapacity;
        if (historyCount < observationHistoryCapacity)
        {
            historyCount++;
        }
    }

    private void ResetObservationHistory()
    {
        historyWriteIndex = 0;
        historyCount = 0;
    }

    private int FindHistorySampleIndex(float targetTime)
    {
        if (historyCount == 0)
        {
            return -1;
        }

        int newestIndex = (historyWriteIndex - 1 + observationHistoryCapacity) % observationHistoryCapacity;
        int oldestIndex = (historyWriteIndex - historyCount + observationHistoryCapacity) % observationHistoryCapacity;

        if (timeHistory[newestIndex] <= targetTime)
        {
            return newestIndex;
        }

        if (timeHistory[oldestIndex] >= targetTime)
        {
            return oldestIndex;
        }

        int steps = historyCount - 1;
        for (int i = 0; i < steps; i++)
        {
            int currentIndex = (oldestIndex + i) % observationHistoryCapacity;
            int nextIndex = (currentIndex + 1) % observationHistoryCapacity;
            if (timeHistory[currentIndex] <= targetTime && timeHistory[nextIndex] >= targetTime)
            {
                return currentIndex;
            }
        }

        return oldestIndex;
    }

    public Vector3 GetObservedPosition(float delaySeconds)
    {
        if (delaySeconds <= 0f || historyCount == 0)
        {
            return transform.position;
        }

        float targetTime = Time.time - delaySeconds;
        int sampleIndex = FindHistorySampleIndex(targetTime);
        return sampleIndex >= 0 ? positionHistory[sampleIndex] : transform.position;
    }

    public Vector3 GetObservedVelocity(float delaySeconds)
    {
        if (delaySeconds <= 0f || historyCount == 0)
        {
            return velocity;
        }

        float targetTime = Time.time - delaySeconds;
        int sampleIndex = FindHistorySampleIndex(targetTime);
        return sampleIndex >= 0 ? velocityHistory[sampleIndex] : velocity;
    }

    public void bulletCollision(Collider other)
    {
        if (other == null)
            return;

        if (other.gameObject.CompareTag("map") && !thrown)
        {
            if (typ == 5 && model != null && model.GetComponent<BoxCollider>().size.x == 0.5f)
            {
                // Skip sub-projectile for persistent bullets, just return/destroy
                Destroy();
                return;
            }
            if (typ != 6)
            {
                // Hit a wall — return to owner (persistent) or destroy (non-persistent)
                Destroy();
                return;
            }
        }
        shootScript enemyScript;
        if (!(thrown && transform.position.y > 0))
        {
            enemyScript = other.GetComponent<shootScript>();
            if ((other.gameObject.CompareTag("enemy") || other.gameObject.CompareTag("player")) && enemyScript != null && enemyScript.team != playerNum)
            {
                if (myShoot != null && myShoot.aiTrainingMode && Time.time > nextHit)
                {
                    nextHit = Time.time + 0.5f;
                    myShoot.GetComponent<TestAgent>().SafeAddReward(0.1f);
                    other.GetComponent<TestAgent>()?.SafeAddReward(-0.3f);
                    myShoot.hitSomeone = true;
                    enemyScript.lastHitter = myPlayer;
                    enemyScript.health -= 1 * (int)(dmg * 2 * (0.3 + UnityEngine.Random.value * 1f));
                    // Hit a player — set stuck target then return/destroy
                    stuckTarget = other.gameObject;
                    Destroy();
                    return;
                }
                if (false && Time.time > nextHit)
                {
                    if (other.name.Contains("AIPlayer"))
                    {
                        if (myShoot != null && myShoot.aiTrainingMode)
                        {
                            myShoot.hitSomeone = true;
                        }
                        if (gameManager.myPlayer != null)
                        {
                            if (playerNum == gameManager.myPlayer.GetComponent<shootScript>().team)
                                shoot.SuperCharge(gameManager.supercharge[typ]);
                        }
                    }
                }
                if (isClient)
                {
                    gameManager.CmdSetLastAttacker(other.gameObject, myPlayer);
                    gameManager.CmdDamage((uint)enemyScript.team, dmg);
                }
                else
                {
                    if (enemyScript != null)
                    {
                        enemyScript.lastHitter = myPlayer;
                        enemyScript.health -= dmg;
                    }
                }
                if (typ == 1 && myShoot != null && myShoot.firstStarPower)
                {
                    gameManager.CmdAddEffect(other.gameObject, 1, 100);
                }
            }
            else
            {
                if (gameManager.myPlayer != null)
                {
                    if (playerNum == gameManager.myPlayer.GetComponent<shootScript>().team)
                        shoot.SuperCharge(gameManager.supercharge[typ]);
                    else if (enemyScript != null && enemyScript.gameObject.tag != "enemy" && enemyScript.team == gameManager.myPlayer.GetComponent<shootScript>().team && gameManager.myPlayer.GetComponent<shootScript>().team != 0)
                    {
                        if (typ == 1 && myShoot != null && myShoot.firstStarPower)
                        {
                            gameManager.CmdAddEffect(other.gameObject, 1, 100);
                        }
                        if (enemyScript != null)
                            enemyScript.health -= dmg;
                    }
                }
            }

            nextHit = Time.time + 0.5f;

            if (typ == 5 && model != null && model.GetComponent<BoxCollider>().size.x == 0.5f)
            {
                // Skip sub-projectile, just return/destroy
                Destroy();
                return;
            }
            if (typ == 6)
                nextHit += 0.5f;

            // Hit something — set stuck target if we hit a player, then return/destroy
            if (other != null) stuckTarget = other.gameObject;
            Destroy();
        }
    }

    private IEnumerator DelayedDestroy(float delay)
    {
        velocity = Vector3.zero;
        yield return new WaitForSeconds(delay);
        Destroy();
    }

    public void Destroy()
    {
        if (isPersistent)
        {
            // Persistent bullets don't destroy — they stick at the hit point
            // and wait for the hit player to move away before boomeranging back.
            // If we have a reference to what we hit, pass it; otherwise just return.
            if (stuckTarget != null)
            {
                StartStuck(stuckTarget);
            }
            else
            {
                StartReturning();
            }
        }
        else
        {
            // Non-persistent bullets: use old destroy behavior
            if (model != null) model.SetActive(false);
            BulletList.bullets.Remove(this);

            // Use bullet pool if available
            if (BulletPool.Instance != null)
            {
                BulletPool.Instance.ReturnBullet(gameObject, typ);
            }
            else
            {
                Invoke("kms", GetComponent<AudioSource>().clip.length - GetComponent<AudioSource>().time);
            }
        }
    }

    public void kms()
    {
        if (!isPersistent)
        {
            Destroy(gameObject);
        }
    }

    public void makeModel(GameObject m)
    {
        if (model != null)
        {
            // Already have a model, skip
            return;
        }
        model = Instantiate(m, transform);
    }
}
