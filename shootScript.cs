using Mirror;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[CLSCompliant(false)]
public class shootScript : NetworkBehaviour
{

    public Camera cam;
    public bool straightFromScene;
    [SyncVar]
    public int team;
    public bool isAI, hitSomeone, aiTrainingMode;
    public float timer, distToSpawn, spawnX;
    public int world;
    public NetworkRoomManager roomManager;
    public movementScript moveScript;
    public GameManager gameManager;
    public TestAgent aiScript;
    public HotZoneScript zone;
    public Sprite superLoaded;
    public Sprite superUnloaded;
    public Vector3 pointAt;
    public string brawler; //ALL LOWERCASE, NO SPACES, ONLY ALPHANUMERIC CHARACTERS!
    public float ammo, supercharge, level;
    public float fireTime, superTime;
    public float unloadSpd, reloadSpd, superUnloadSpd, regenTimer, regenTick;
    public float lastDistToZone;
    public float dashDir;
    [SyncVar]
    public int clientIndex;
    [SyncVar]
    public int gadgetTime;
    [SyncVar]
    public int specialCharge;
    [SyncVar]
    public int specialMax;
    [SyncVar]
    public float dashSpd;
    [SyncVar]
    public int dashTick;
    [SyncVar]
    public bool firstGadget;
    [SyncVar]
    public bool firstStarPower;
    public readonly SyncList<int> effects = new SyncList<int>();
    public readonly SyncList<int> effectsTime = new SyncList<int>();
    [SyncVar]
    public float deadTimer;
    [SyncVar]
    public int health;
    public int maxHealth, lastHealth, type;
    private uint useId;
    public float rangeMultiplier = 1f; // backbone agents can increase this (e.g. 1.25 when at map edge)
    public float hitRangeMultiplier = 1f; // backbone agents can increase bullet hit range (e.g. 1.25 when at map edge)
    public bool isShooting, wasDead;
    public float AIDir;
    [SyncVar]
    public bool dead;
    public GameObject projectile, bullet, superBullet, healthBar, ammoBar, specialBar, superBar, lastHitter;
    public Slider superSlider;
    public Image superIcon;
    private GameObject newBul;
    private GameObject newy;
    private Image gadgetIcon, gadgetFill;
    public CapsuleCollider col;
    private float resetTime;

    // --- Persistent bullets: 3 per agent, never destroyed, only reused ---
    public bulletScript[] persistentBullets = new bulletScript[3];
    private bool persistentBulletsCreated = false;

    public shootScript()
    {
        effects = new SyncList<int>();
        effectsTime = new SyncList<int>();
    }

    void Awake()
    {
        col = GetComponent<CapsuleCollider>();
    }
    // Start is called before the first frame update
    void Start()
    {
        if (isServer)
        {
            clientIndex = (int)GetComponent<Rigidbody>().mass - 100;
            GetComponent<Rigidbody>().mass = 1;
        }
        lastDistToZone = 16;
        timer = 120;
        if (isAI)
        {
            aiScript = GetComponent<TestAgent>();
            GetComponent<TestAgent>().shootScript = this;
            // Note: CreatePersistentBullets() moved to after gameManager is set
        }
        type = 1;
        firstGadget = true;
        firstStarPower = true;
        if (isServer)
        {
            specialMax = 0;
            specialCharge = -1;
            //effects = new SyncList<int>();
            //effectsTime = new SyncList<int>();
            if (!isAI)
            {
                team = (int)Mathf.Round(UnityEngine.Random.value);
                if (straightFromScene)
                    team = clientIndex % 2;
            }

        }
        if (roomManager == null)
        {
            if (!straightFromScene)
            {
                if (GameObject.FindWithTag("NetworkRoomManager") == null)
                    straightFromScene = true;
            }
        }
        if (isServer)
        {
            if (!isAI)
            {
                if (!straightFromScene)
                    team = 0;
            }

        }
        Init();
        gadgetIcon.sprite = gameManager.gadImages[type * 2 + (firstGadget ? 0 : 1)];
        moveScript = GetComponent<movementScript>();
        if (team == 1)
            moveScript.spd *= -1;
        cam = GameObject.FindWithTag("camera").GetComponent<Camera>();
        aiTrainingMode = cam.GetComponentInParent<cameraScript>().aiTrainingMode;
        gameManager = GameObject.FindWithTag("GameManager").GetComponent<GameManager>();
        // Create persistent bullets for AI agents (needs gameManager and type to be set first)
        if (isAI)
        {
            CreatePersistentBullets();
        }
        GameObject newModel = Instantiate(gameManager.brawlerModels[type], transform);
        GameObject weaponModel = Instantiate(gameManager.weaponModels[type], transform);
        newModel.GetComponent<modelScript>().movementScript = gameObject.GetComponent<movementScript>();
        moveScript.anim = newModel.GetComponent<Animator>();
        /*        if (!isAI)
                    GetComponent<NetworkAnimator>().animator = newModel.GetComponent<Animator>();*/
        if (!isAI)
            Reset();
        unloadSpd = gameManager.unloadSpd[type];
        reloadSpd = gameManager.reloadSpd[type];
        superUnloadSpd = gameManager.superUnloadSpd[type];
        regenTimer = 0;
        regenTick = 0;
    }

    void Update()
    {

        Init(); // TODO: why so paranoid
        if ((isLocalPlayer || isAI) && !dead)
        {
            if (Input.GetKeyUp(KeyCode.LeftShift) && gadgetTime < 1 && !isAI)
            {
                ahhGadget();
            }
            else
            {
                if (!isAI && ((Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonUp(0)) && fireTime + unloadSpd < Time.time && superTime + superUnloadSpd < Time.time && ammo > 1))
                {
                    pointAt = new Vector3(Input.mousePosition.x - cam.WorldToScreenPoint(transform.position).x, transform.position.y, Input.mousePosition.y - cam.WorldToScreenPoint(transform.position).y);
                    if (team == 1)
                    {
                        transform.LookAt(pointAt);
                        transform.eulerAngles = new Vector3(transform.eulerAngles.x, transform.eulerAngles.y + 180, transform.eulerAngles.z);
                    }
                    else
                        transform.LookAt(pointAt);
                    isShooting = true;
                    fireTime = Time.time;
                    ammo--;
                    CmdShoot((int)transform.eulerAngles.y, netId);
                    regenTimer = Time.time;
                }
                if (!isAI && (!(supercharge < 1) && (Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonUp(1)) && superTime + superUnloadSpd < Time.time))
                {
                    pointAt = new Vector3(Input.mousePosition.x - cam.WorldToScreenPoint(transform.position).x, transform.position.y, Input.mousePosition.y - cam.WorldToScreenPoint(transform.position).y);
                    if (team == 1)
                    {
                        transform.LookAt(pointAt);
                        transform.eulerAngles = new Vector3(transform.eulerAngles.x, transform.eulerAngles.y + 180, transform.eulerAngles.z);
                    }
                    else
                        transform.LookAt(pointAt);
                    isShooting = true;
                    superTime = Time.time;
                    supercharge = 0;
                    superIcon.gameObject.SetActive(true);
                    superIcon.sprite = superUnloaded;
                    superIcon.transform.localScale = new Vector3(1.5f, 1.4f, 1.5f);
                    superSlider.gameObject.SetActive(true);
                    superSlider.value = supercharge;
                    CmdSuper((int)transform.eulerAngles.y, netId);
                    regenTimer = Time.time;
                }

                if (Time.time > fireTime + unloadSpd && Time.time > superTime + superUnloadSpd)
                {
                    isShooting = false;
                }

                if (lastHealth != health)
                {
                    if (isLocalPlayer && isClientOnly)
                        CmdUpdateHealth(health, netId);
                    if (lastHealth > health)
                    {
                        regenTimer = Time.time;
                    }
                    lastHealth = health;
                }
                dashDir = moveScript.lastMoveDir;
                if (Time.time > regenTimer + 4 && health < maxHealth)
                {
                    if (Time.time > regenTick)
                    {
                        health += (int)(maxHealth * 0.13);
                        regenTick = Time.time + 1;
                        if (health > maxHealth)
                            health = maxHealth;
                    }
                }
            }
            if (specialCharge != -1 && false)
            {
                specialBar.GetComponentInChildren<SpecialBar>().specialSlider.value = 1 - ((float)specialCharge) / specialMax;
                if (specialCharge == 0)
                    specialBar.GetComponentInChildren<SpecialBar>().fillinga.color = new Color(0.6f, 0, 0);
                else
                    specialBar.GetComponentInChildren<SpecialBar>().fillinga.color = new Color(0.8313726f, 0.742123f, 0);
            }
            if (isLocalPlayer)
                updateGadget();
        }
        if (isServer)
        {
            if (type == 0)
            {
                if (!firstStarPower)
                {
                    if (((float)health) / maxHealth < 0.4f && specialCharge == 0)
                    {
                        health += (int)(maxHealth * 0.3f);
                        specialCharge = specialMax;
                    }
                }
            }
        }
        gadgetIcon.sprite = gameManager.gadImages[type * 2 + (firstGadget ? 0 : 1)];
        updateHealth();

        if (isAI)
        {
            if (Time.time > timer && aiTrainingMode && !gameManager.visioning)
            {
                Reset();
                aiScript.EndEpisode();
                aiScript.enemyAgent?.GetComponent<TestAgent>()?.EndEpisode();
                timer = Time.time + 120f;
            }
            if (aiTrainingMode || gameManager.visioning)
            {
                if (world == 0 && team == 0)
                {
                    gameManager.friendlyBountyText.text = aiScript.notes;//"Dist: " + ((int)(Vector3.Distance(transform.position, aiScript.enemyAgent.transform.position) * 1000)) / 1000 + ", Reward: " + aiScript.GetCumulativeReward() + ", Do: " + aiScript.output;
                }
                else if (team == 1 && world == 0)
                {
                    gameManager.enemyBountyText.text = aiScript.notes;//"Dist: " + ((int)(Vector3.Distance(transform.position, aiScript.enemyAgent.transform.position) * 1000)) / 1000 + ", Reward: " + aiScript.GetCumulativeReward() + ", Do: " + aiScript.output;
                }
            }
            if (aiScript != null && aiScript.shooting && gameManager.visioning && aiScript.enemyAgent != null)
            {
                //                Debug.Log("H: " + aiScript.horizontal + " V: " + aiScript.vertical + " Angle: " + aiScript.aim + " Distance: " + (Vector3.Distance(transform.position, aiScript.enemyAgent.transform.position)));
                Vector3 toEnemy = aiScript.enemyAgent.transform.position - transform.position;
                if (toEnemy.sqrMagnitude > 0.0001f)
                {
                    float randomAngle = Math.Clamp(aiScript.aim, -1, 1) * 15;//UnityEngine.Random.Range(-maxAngle, maxAngle);
                    Quaternion rot = Quaternion.Euler(0f, randomAngle, 0f);
                    Vector3 shotDir = rot * toEnemy.normalized;
                    gameManager.SendShot((int)(shotDir.x * 100), (int)(shotDir.z * 100));
                }
            }

            if (!gameManager.visioning)
            {
                distToSpawn = Math.Clamp((team == 0) ? transform.position.z : (30 - transform.position.z), 0, 30);
                spawnX = 15 + world * 200;
            }
            else
            {
                // When visioning, distToSpawn is calculated from the detected spawnpoint z
                distToSpawn = Mathf.Clamp(transform.position.z - gameManager.lastSpawnpointZ, 0, 30);
                // When visioning, spawnX is calculated from the detected spawnpoint x
                spawnX = gameManager.lastSpawnpointX;
            }
        }

    }

    // Update is called once per frame
    void FixedUpdate()
    {
        if (isAI)
        {
            if (ammo < 3 && !isShooting)
                ammo += 0.015f / reloadSpd;
            if (dashTick > 0)
            {
                transform.position += transform.forward * dashSpd;
            }
        }
        if (isLocalPlayer)
        {
            if (ammo < 3 && !isShooting)
                ammo += 0.015f / reloadSpd;
            if (dashTick > 0)
            {
                transform.position += transform.forward * dashSpd;
            }
            if (!isAI)
                ammoBar.GetComponentInChildren<AmmoBar>().ammoSlider.value = ammo / 3;
        }

        if (isServer)
        {
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                if (effectsTime[i] < 1)
                {
                    effects.RemoveAt(i);
                    effectsTime.RemoveAt(i);
                }
                else
                    effectsTime[i]--;
            }
            if (!firstStarPower)
            {
                specialMax = 750;
                if (specialCharge < 0)
                    specialCharge = specialMax;
                if (specialCharge > 0)
                    specialCharge--;
            }
            if (gadgetTime > 0)
            {
                gadgetTime--;
            }
            if (dashTick > 0)
            {
                dashTick--;
            }

            if (isAI && aiTrainingMode)
            {
                Vector3 enemyPos = aiScript.GetEnemyPosition();
                float dist = Vector3.Distance(transform.position, enemyPos);
                Vector3 toEnemy = (enemyPos - transform.position).normalized;
                float dotVelToEnemy = Vector3.Dot(moveScript.velocity.normalized, toEnemy);

                if (Math.Abs(Math.Abs(aiScript.aim) - 1) < 0.05f)
                {
                    aiScript.SafeAddReward(-0.1f);
                }
                aiScript.SafeAddReward((float)(0.1 * dotVelToEnemy * Math.Min(0.05,  0.08 * Math.Pow(Math.E, 0.1 * (dist - 30)))));
                aiScript.SafeAddReward((float)(-0.05f * dotVelToEnemy/(Math.Pow(dist * 0.13, 8) + 1)));
                aiScript.SafeAddReward((health/maxHealth - 1) * 0.08f * (dotVelToEnemy > 0 ? dotVelToEnemy : 0));
                aiScript.SafeAddReward((float)(toEnemy.magnitude * toEnemy.magnitude * toEnemy.magnitude / 64000f * 100000
                                        * moveScript.velocity.x * toEnemy.x * Math.Sqrt(toEnemy.x * toEnemy.x) * 0.005f
                                        * ((moveScript.velocity.x * toEnemy.x * Math.Sqrt(toEnemy.x * toEnemy.x) * 0.005f) > 0 ? 0.05f : 1)));
                // AI MOVEMENT
                aiScript.SafeAddReward(-0.2f/(1 + (float)(Math.Pow(Math.E, distToSpawn)))); 
                aiScript.SafeAddReward(-0.04f/(1 + (float)(Math.Pow(Math.E, 25 - distToSpawn)))); 
                aiScript.SafeAddReward((float)Math.Pow((spawnX - transform.position.x), 3) * 0.04f * 0.00005f * moveScript.velocity.x * 
                                        (((float)Math.Pow((spawnX - transform.position.x), 3) * moveScript.velocity.x) > 0 ? 0.5f : 1));
            }

            if (isAI && aiTrainingMode)
            {

            }

            if (health < 1 && !dead)
            {
                if (isAI && lastHitter != null && aiTrainingMode && aiScript != null && aiScript.enemyAgent != null)
                {
                    shootScript shooter = aiScript.enemyAgent.GetComponent<shootScript>();
                    TestAgent shooterAgent = aiScript.enemyAgent.GetComponent<TestAgent>();

                    if (shooter != null && shooter.isAI && shooterAgent != null)
                    {
                        shooter.hitSomeone = true;
                        aiScript.SafeAddReward(2);
                        shooterAgent.SafeAddReward(-4);
                        shooterAgent.EndEpisode();
                        aiScript.EndEpisode();

                        timer = Time.time + 120f;
                        shooter.timer = timer;
                    }
                }

                deadTimer = Time.time;
                dead = true;

                if (!aiTrainingMode)
                {
                    GameObject boom = Instantiate(gameManager.playerBoom, transform);
                    boom.GetComponent<playerExplosionParticle>().pos = transform.position;
                }

                if (gameManager.mode == 1 && isServer)
                {
                    if (team == 0)
                        gameManager.redStars += 2;
                    else
                        gameManager.blueStars += 2;
                }
            }

            if (Time.time > deadTimer && dead)
            {
                dead = false;
            }
        }
        if (!wasDead && dead)
            Die();
        if (wasDead && !dead)
            Reset();
        wasDead = dead;
    }

    public void damage(int dmg)
    {
        health -= dmg;
    }

    // TODO: Rename these back if you want i just had these renamed so it would be easier to understand
    public void AIFire(float direction, int should_shoot, float alignment)
    {
        if (team == 1)
        {
            transform.eulerAngles = new Vector3(transform.eulerAngles.x, direction + 180, transform.eulerAngles.z);
        }
        else
            transform.eulerAngles = new Vector3(transform.eulerAngles.x, direction, transform.eulerAngles.z);

        if (fireTime + unloadSpd * 1.5f < Time.time && superTime + superUnloadSpd * 3 < Time.time && ammo > 1 && NetworkServer.active && !dead && should_shoot == 1)
        {
            Vector3 enemyPos = aiScript.GetEnemyPosition();
            float distToEnemy = Vector3.Distance(enemyPos, transform.position);
            ammo--;
            //aiScript.SafeAddReward(-0.05f);
            aiScript.SafeAddReward((10 - distToEnemy * distToEnemy / 10) / 20 + (float)(Math.Pow((health/maxHealth - 1), 3)) * 0.5f);
            isShooting = true;
            fireTime = Time.time;
            if (team == 1)
            {
                AIShoot(direction + 180, netId);
                AIDir = direction + 180;
            }
            else
            {
                AIShoot(direction, netId);
                AIDir = direction;
            }

            regenTimer = Time.time;
        }
    }
    [Command]
    public void ahhGadget()
    {
        if (gadgetTime < 1)
        {
            gadgetTime = gameManager.gadgetCooldowns[type * 2 + (firstGadget ? 0 : 1)];
            switch (type * 2 + (firstGadget ? 0 : 1))
            {
                case 0:
                    {
                        dashSpd = 0.2f;
                        dashTick = 17;
                        break;
                    }
                case 1:
                    {
                        effects.Add(0);
                        effectsTime.Add(250);
                        break;
                    }

                case 2:
                    {
                        ammo += 2;
                        break;
                    }
                case 3:
                    {
                        effects.Add(2);
                        effectsTime.Add(50000);
                        break;
                    }
            }
        }
    }

    public void updateGadget()
    {
        if (gadgetTime < 1)
        {
            gadgetIcon.color = Color.white;
            gadgetFill.color = Color.clear;
        }
        else
        {
            gadgetIcon.color = Color.gray;
            gadgetFill.color = new Color(0.2f, 0.2f, 0.2f, 0.9f);
            gadgetFill.fillAmount = ((float)gadgetTime) / gameManager.gadgetCooldowns[type * 2 + (firstGadget ? 0 : 1)];
        }
    }
    public void updateHealth()
    {
        if (!aiTrainingMode)
        {
            if (healthBar != null && healthBar.GetComponentInChildren<HealthBar>().healthSlider != null)
            {
                healthBar.GetComponentInChildren<HealthBar>().healthSlider.value = Mathf.Clamp(((float)health / maxHealth), 0.12f, 1);
                healthBar.GetComponentInChildren<HealthBar>().text.text = health + "";
            }
        }
    }
    [Command]
    public void CmdUpdateHealth(int h, uint n)
    {
        health = h;
        //clientSetHealth(h, n);
    }
    [ClientRpc]
    public void clientSetHealth(int h, uint n)
    {
        // if (netId == n && !isLocalPlayer)
        //     health = h;
    }
    public void Init()
    {
        moveScript = GetComponent<movementScript>();
        if (gameManager == null)
        {
            gameManager = GameObject.FindWithTag("GameManager").GetComponent<GameManager>();
            level = gameManager.level;
        }
        else
        {
            moveScript.modelMat = gameManager.playerMat;
            if (gameManager.myPlayer == null && isLocalPlayer)
            {
                gameManager.myPlayer = gameObject;
                gameManager.team = team;
            }
        }

        if (roomManager == null)
        {
            if (!straightFromScene)
            {
                if (GameObject.FindWithTag("NetworkRoomManager") != null)
                {
                    roomManager = GameObject.FindWithTag("NetworkRoomManager").GetComponent<NetworkRoomManager>();
                    type = roomManager.gameObject.GetComponent<MakeUI>().type;
                    firstGadget = roomManager.GetComponent<MakeUI>().gadget == 0;
                    firstStarPower = roomManager.GetComponent<MakeUI>().starPower == 0;
                    if (isAI)
                    {
                        type = 1;
                        firstGadget = true;
                        firstStarPower = false;
                    }
                    unloadSpd = gameManager.unloadSpd[type];
                    reloadSpd = gameManager.reloadSpd[type];
                    superUnloadSpd = gameManager.superUnloadSpd[type];
                }
                else
                    straightFromScene = true;
            }
        }
        else
        {
            firstGadget = roomManager.GetComponent<MakeUI>().gadget == 0;
            firstStarPower = roomManager.GetComponent<MakeUI>().starPower == 0;
        }
        if (zone == null && !isAI)
        {
            zone = GameObject.FindWithTag("HotZone").GetComponent<HotZoneScript>();
        }
        if (cam == null)
        {
            cam = GameObject.FindWithTag("camera").GetComponent<Camera>();
            cam.gameObject.GetComponentInParent<cameraScript>().team = team;
            aiTrainingMode = cam.GetComponentInParent<cameraScript>().aiTrainingMode;
        }
        if (healthBar == null && !aiTrainingMode)
        {
            healthBar = Instantiate(gameManager.healthBar);
            healthBar.GetComponentInChildren<HealthBar>().target = transform;
        }
        if (ammoBar == null && isLocalPlayer)
        {
            ammoBar = Instantiate(gameManager.ammoBar);
            ammoBar.GetComponentInChildren<AmmoBar>().target = transform;
        }
        if (specialBar == null && isLocalPlayer && specialCharge != -1)
        {
            specialBar = Instantiate(gameManager.specialBar);
            specialBar.GetComponentInChildren<SpecialBar>().target = transform;
        }
        if (superIcon == null)
        {
            superIcon = GameObject.FindWithTag("superIcon").GetComponent<Image>();
        }
        if (gadgetIcon == null)
        {
            gadgetIcon = GameObject.FindWithTag("gadgetIcon").GetComponent<Image>();
        }
        if (gadgetFill == null)
        {
            gadgetFill = GameObject.FindWithTag("gadgetFill").GetComponent<Image>();
        }
        if (superSlider == null)
        {
            superSlider = GameObject.FindWithTag("superSlider").GetComponent<Slider>();
        }
        if (superBar == null)
        {
            superBar = GameObject.FindWithTag("superBar");
        }
    }
    public void SuperCharge(float c)
    {
        if (supercharge + c > 1)
        {
            supercharge = 1;
            superIcon.sprite = superLoaded;
            superIcon.transform.localScale = new Vector3(1.65f, 1.76f, 1.65f);
            superSlider.gameObject.SetActive(false);
        }
        else
        {
            superIcon.transform.localScale = new Vector3(1.5f, 1.4f, 1.5f);
            supercharge += c;
            superSlider.value = supercharge;
        }
    }

    public void SuperRecharge()
    {
        if (supercharge + 0.07f > 1)
        {
            supercharge = 1;
            superIcon.sprite = superLoaded;
            superIcon.transform.localScale = new Vector3(1.65f, 1.76f, 1.65f);
            superSlider.gameObject.SetActive(false);
        }
        else
        {
            superIcon.transform.localScale = new Vector3(1.5f, 1.4f, 1.5f);
            supercharge += gameManager.supercharge[type];
            superSlider.value = supercharge;
        }
    }

    [Command]
    private void CmdShoot(int d, uint id)
    {
        Shoot(d, id);
    }

    [Command]
    private void CmdSuper(int d, uint id)
    {
        Super(d, id);
    }

    IEnumerator shootCoroutine()
    {
        switch (type)
        {
            case 0:
                {
                    if (effects.Contains(0))
                    {
                        Clone(0, 0.5f, 0, 0.8f, 0);
                        Clone(0, 0.5f, 2.5f, 0.8f, 0);
                        Clone(0, 0.5f, -2.5f, 0.8f, 0);
                        Clone(0, 0.5f, 5, 0.8f, 0);
                        Clone(0, 0.5f, -5, 0.8f, 0);
                    }
                    else
                    {
                        Clone(0, 0.5f, 0, 0.8f, 0);
                        Clone(0, 0.5f, 7.5f, 0.8f, 0);
                        Clone(0, 0.5f, -7.5f, 0.8f, 0);
                        Clone(0, 0.5f, 15, 0.8f, 0);
                        Clone(0, 0.5f, -15, 0.8f, 0);
                    }
                    break;
                }

            case 1:
                {
                    if (effects.Contains(2))
                    {
                        Clone(0, 0.5f, 0, 0.7f, 4);
                        effects.RemoveAt(effects.IndexOf(2));
                    }
                    else
                    {
                        /*                        Clone(-0.17f, 0.5f, 0, 0.7f, 2);
                                                yield return new WaitForSeconds(0.133f);
                                                Clone(0.17f, 0.5f, 0, 0.7f, 2);
                                                yield return new WaitForSeconds(0.133f);
                                                Clone(-0.17f, 0.5f, 0, 0.7f, 2);
                                                yield return new WaitForSeconds(0.133f);
                                                Clone(0.17f, 0.5f, 0, 0.7f, 2);
                                                yield return new WaitForSeconds(0.133f);
                                                Clone(-0.17f, 0.5f, 0, 0.7f, 2);
                                                yield return new WaitForSeconds(0.133f);
                                                Clone(0.17f, 0.5f, 0, 0.7f, 2);
                                                yield return new WaitForSeconds(0.133f);*/
                        Clone(0, 0.5f, 0, 0.7f, 2);
                    }
                    break;
                }

            case 2:
                {
                    if (effects.Contains(2))
                    {
                        Clone(0, 0.5f, 0, 0.8f, 6);
                        effects.RemoveAt(effects.IndexOf(2));
                    }
                    else
                    {
                        Clone(0, 0.5f, 0, 1, 5);
                    }
                    break;
                }

            default: break;
        }
        yield return null;
    }
    [ClientRpc]
    public void Shoot(int d, uint id)
    {
        useId = id;
        transform.eulerAngles = new Vector3(transform.eulerAngles.x, d, transform.eulerAngles.z);
        StartCoroutine("shootCoroutine");
    }

    public void AIShoot(float d, uint id)
    {
        useId = id;
        transform.eulerAngles = new Vector3(transform.eulerAngles.x, d, transform.eulerAngles.z);
        StartCoroutine("shootCoroutine");
    }

    IEnumerator superCoroutine()
    {
        StopCoroutine("shootCoroutine");
        switch (type)
        {
            case 0:
                {
                    Clone(0, 0.5f, 0, 0.8f, 1);
                    Clone(0, 0.5f, 3.75f, 0.8f, 1);
                    Clone(0, 0.5f, -3.75f, 0.8f, 1);
                    Clone(0, 0.5f, 7.5f, 0.8f, 1);
                    Clone(0, 0.5f, -7.5f, 0.8f, 1);
                    Clone(0, 0.5f, 11.25f, 0.8f, 1);
                    Clone(0, 0.5f, -11.25f, 0.8f, 1);
                    Clone(0, 0.5f, 15f, 0.8f, 1);
                    Clone(0, 0.5f, -15f, 0.8f, 1);
                    Clone(0, 0.5f, -18.75f, 0.8f, 1);
                    Clone(0, 0.5f, 18.75f, 0.8f, 1);
                    Clone(0, 0.5f, -21f, 0.8f, 1);
                    Clone(0, 0.5f, 21f, 0.8f, 1);
                    Clone(0, 0.5f, -23.5f, 0.8f, 1);
                    Clone(0, 0.5f, 23.5f, 0.8f, 1);
                    Clone(0, 0.5f, -25f, 0.8f, 1);
                    Clone(0, 0.5f, 25f, 0.8f, 1);
                    break;
                }
            case 1:
                {
                    Clone(-0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(-0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(-0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(-0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(-0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(-0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    Clone(0.17f, 0.5f, 0, 0.7f, 3);
                    yield return new WaitForSeconds(0.12f);
                    break;
                }

            case 2:
                {
                    if (firstStarPower)
                    {
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                        yield return new WaitForSeconds(0.23f);
                        Clone(0, 0, 0, 1, 7, true);
                    }
                    break;
                }

            default: break;
        }
        yield return null;
    }
    [ClientRpc]
    public void Super(int d, uint id)
    {
        useId = id;
        transform.eulerAngles = new Vector3(transform.eulerAngles.x, d, transform.eulerAngles.z);
        StartCoroutine("superCoroutine");
    }

    /// <summary>
    /// Create 3 persistent bullet GameObjects for this agent.
    /// They start in Idle state, stuck to the player.
    /// </summary>
    private void CreatePersistentBullets()
    {
        if (persistentBulletsCreated) return;
        persistentBulletsCreated = true;

        for (int i = 0; i < 3; i++)
        {
            // Instantiate as inactive so Start() doesn't run until we've set isPersistent
            GameObject bulObj = Instantiate(projectile);
            bulObj.SetActive(false);
            bulletScript bulScript = bulObj.GetComponent<bulletScript>();
            // Set persistent fields BEFORE activating (so Start() sees isPersistent=true)
            bulScript.isPersistent = true;
            bulScript.myPlayer = gameObject;
            bulScript.myShoot = this;
            bulScript.playerId = netId;
            bulScript.playerNum = team;
            bulScript.state = bulletScript.BulletState.Idle;
            bulScript.seeable = false;
            bulObj.transform.position = transform.position + Vector3.up * 0.5f;
            persistentBullets[i] = bulScript;
        
            // Now activate — Start() will run and see isPersistent=true, skipping legacy init
            bulObj.SetActive(true);
        
            // Model will be created in FirePersistentBullet with the correct bullet type.
            // Idle bullets are visible but don't need a model — they just stick to the player position.
        
            // Remove from BulletList since it's idle (Start may have added it)
            if (BulletList.bullets.Contains(bulScript))
            {
                BulletList.bullets.Remove(bulScript);
            }
        }
    }

    /// <summary>
    /// Find an idle persistent bullet and launch it.
    /// Returns true if a bullet was fired, false if all are busy.
    /// </summary>
    private bool FirePersistentBullet(float x, float y, float dir, float life, int typ)
    {
        // Find an idle bullet
        bulletScript idleBullet = null;
        foreach (var bul in persistentBullets)
        {
            if (bul != null && bul.state == bulletScript.BulletState.Idle)
            {
                idleBullet = bul;
                break;
            }
        }

        if (idleBullet == null)
        {
            // All bullets are busy (flying/returning), can't fire
            return false;
        }

        if (isLocalPlayer && typ == 1)
            gameManager.shake(0.25f);

        // Calculate launch position and direction
        Vector3 launchPos = transform.position + transform.forward * y + transform.right * x + Vector3.up * 0.5f;
        Quaternion launchRot = transform.rotation * Quaternion.Euler(0, dir, 0);
        Vector3 launchDir = launchRot * Vector3.forward;

        // Configure and launch the persistent bullet
        idleBullet.myPlayer = gameObject;
        idleBullet.myShoot = this;
        idleBullet.playerId = netId;
        idleBullet.playerNum = team;
        idleBullet.typ = typ;
        idleBullet.thrown = false;
        // No audio for persistent AI bullets

        // Make model if not already present
        if (idleBullet.model == null)
        {
            idleBullet.makeModel(gameManager.bulletModels[typ]);
        }
        if (idleBullet.model != null) idleBullet.model.SetActive(true);

        idleBullet.Launch(launchPos, launchDir, gameManager.speed[typ], gameManager.damage[typ], typ, life * rangeMultiplier);
        return true;
    }

    private void Clone(float x, float y, float dir, float life, int typ)
    {
        // For AI training mode, use persistent bullets
        if (aiTrainingMode && isAI)
        {
            FirePersistentBullet(x, y, dir, life, typ);
            return;
        }

        if (isLocalPlayer && typ == 1)
            gameManager.shake(0.25f);

        // Use bullet pool if available
        GameObject newy = null;
        if (BulletPool.Instance != null)
        {
            newy = BulletPool.Instance.GetBullet(typ,
                transform.position + transform.forward * y + transform.right * x + Vector3.up * 0.5f,
                transform.rotation * Quaternion.Euler(0, dir, 0));
        }
        else
        {
            newy = Instantiate(projectile);
            newy.transform.rotation = transform.rotation;
            newy.transform.position = transform.position + newy.transform.forward * y + newy.transform.right * x + Vector3.up * 0.5f;
            newy.transform.eulerAngles += new Vector3(0, dir, 0);
        }

        bulletScript bulScript = newy.GetComponent<bulletScript>();
        bulScript.myPlayer = gameObject;
        bulScript.playerId = netId;
        bulScript.playerNum = team;
        bulScript.state = bulletScript.BulletState.Flying; // ensure non-persistent bullet is Flying
        bulScript.speed = gameManager.speed[typ];
        bulScript.damage = gameManager.damage[typ];
        bulScript.life = life;
        bulScript.typ = typ;
        bulScript.GetComponent<AudioSource>().clip = gameManager.sounds[typ];
        if (!aiTrainingMode)
            bulScript.GetComponent<AudioSource>().Play();

        // Only make model if not using pool (pool bullets already have models)
        if (BulletPool.Instance == null)
        {
            bulScript.makeModel(gameManager.bulletModels[typ]);
        }
    }
    private void Clone(float x, float y, float dir, float life, int typ, bool thrown)
    {
        // For AI training mode, use persistent bullets (thrown variant)
        if (aiTrainingMode && isAI)
        {
            // Find an idle bullet
            bulletScript idleBullet = null;
            foreach (var bul in persistentBullets)
            {
                if (bul != null && bul.state == bulletScript.BulletState.Idle)
                {
                    idleBullet = bul;
                    break;
                }
            }
            if (idleBullet != null)
            {
                if (isLocalPlayer)
                    if (typ == 1 || typ == 3)
                        gameManager.shake(0.15f);

                Vector3 launchPos = transform.position + transform.forward * y + transform.right * x + Vector3.up * 0.5f;
                Quaternion launchRot = transform.rotation * Quaternion.Euler(0, dir, 0);
                Vector3 launchDir = launchRot * Vector3.forward;

                idleBullet.myPlayer = gameObject;
                idleBullet.myShoot = this;
                idleBullet.playerId = netId;
                idleBullet.playerNum = team;
                idleBullet.typ = typ;
                idleBullet.thrown = true;
                // No audio for persistent AI bullets
            
                if (idleBullet.model == null)
                    idleBullet.makeModel(gameManager.bulletModels[typ]);
                idleBullet.model.SetActive(true);

                idleBullet.Launch(launchPos, launchDir, gameManager.speed[typ], gameManager.damage[typ], typ, life);
                return;
            }
            return; // no idle bullet available
        }

        if (isLocalPlayer)
            if (typ == 1 || typ == 3)
                gameManager.shake(0.15f);
        newy = Instantiate(projectile);
        newy.transform.rotation = transform.rotation;
        newy.transform.position = transform.position + newy.transform.forward * y + newy.transform.right * x + Vector3.up * 0.5f;
        newy.transform.eulerAngles += new Vector3(0, dir, 0);
        bulletScript bulScript = newy.GetComponent<bulletScript>();
        bulScript.myPlayer = gameObject;
        bulScript.playerId = netId;
        bulScript.playerNum = team;
        bulScript.state = bulletScript.BulletState.Flying; // ensure non-persistent bullet is Flying
        bulScript.speed = gameManager.speed[typ];
        bulScript.damage = gameManager.damage[typ];
        bulScript.life = life;
        bulScript.typ = typ;
        bulScript.thrown = true;
        bulScript.GetComponent<AudioSource>().clip = gameManager.sounds[typ];
        bulScript.GetComponent<AudioSource>().pitch = UnityEngine.Random.value * 0.4f + 0.8f;
        bulScript.GetComponent<AudioSource>().volume = 3 / (Vector3.Distance(transform.position, gameManager.myPlayer.transform.position) + 3);
        bulScript.GetComponent<AudioSource>().Play();
        bulScript.makeModel(gameManager.bulletModels[typ]);
    }

    private void Die()
    {
        col.enabled = false;
        health = 0;
        moveScript.velocity = Vector3.zero;
        moveScript.move = Vector3.zero;
    }
    public void Reset()
    {
        resetTime = Time.time;
        col.enabled = true;
        maxHealth = 7400;
        health = maxHealth;
        if (moveScript) moveScript.SetTransparency(1);
        if (moveScript != null)
        {
            moveScript.velocity = Vector3.zero;
            moveScript.move = Vector3.zero;
        }
        if (isAI)
        {
            ammo = 3;
            // Ensure persistent bullets exist and recall them all
            CreatePersistentBullets();
            foreach (var bul in persistentBullets)
            {
                if (bul != null)
                {
                    bul.Recall();
                }
            }
        }
        if (aiTrainingMode)
        {
            /* float x = UnityEngine.Random.Range(5, 15);
            float z = UnityEngine.Random.Range(10, 20);

            transform.position = new Vector3(x + world * 200, 0, z); */
            if (team == 0)
            {
                Vector3 basePos = new Vector3(UnityEngine.Random.value * 20 + 0 + world * 200, 0, UnityEngine.Random.value * 15);
                transform.position = (UnityEngine.Random.value < 0.0f && !gameManager.visioning)
                    ? basePos + (UnityEngine.Random.insideUnitSphere * 12f)
                    : basePos;
                transform.position = new Vector3(transform.position.x, 0, transform.position.z);
            }
            else
            {
                Vector3 basePos = new Vector3(UnityEngine.Random.value * 20 + 0 + world * 200, 0, 32 - UnityEngine.Random.value * 15);
                transform.position = (UnityEngine.Random.value < 0.0f && !gameManager.visioning)
                    ? basePos + (UnityEngine.Random.insideUnitSphere * 12f)
                    : basePos;
                transform.position = new Vector3(transform.position.x, 0, transform.position.z);
            }
        }
        else
        {
            if (team == 0)
            {
                Vector3 basePos = new Vector3(10 + world * 200, 0, 0);
                transform.position = (UnityEngine.Random.value < 0.0f)
                    ? basePos + (UnityEngine.Random.insideUnitSphere * 1f)
                    : basePos;
                transform.position = new Vector3(transform.position.x, 0, transform.position.z);
            }
            else
            {
                Vector3 basePos = new Vector3(10 + world * 200, 0, 32);
                transform.position = (UnityEngine.Random.value < 0.0f)
                    ? basePos + (UnityEngine.Random.insideUnitSphere * 1f)
                    : basePos;
                transform.position = new Vector3(transform.position.x, 0, transform.position.z);
            }
        }
    }

    public void AIPlayerReset(int team, int count)
    {
        if (team == 0)
        {
            transform.position = new Vector3(10 + count, 0, 0);
        }
        else
        {
            transform.position = new Vector3(10 - count, 0, 32);
        }
        col.enabled = true;
        maxHealth = 7400;
        health = maxHealth;
    }
}
