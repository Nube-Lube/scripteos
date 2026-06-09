using Mirror;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[CLSCompliant(false)]
public class GameManager : NetworkBehaviour
{
    [Header("variable")]
    public int variable, variable2;
    [Header("References")]
    public YOLOClient yoloClient;
    public MakeUI makeUI;
    public GameObject aiPlayer;
    public GameObject cam;
    public GameObject proGamer;
    public GameObject healthBar;
    public GameObject ammoBar;
    public GameObject specialBar;
    public GameObject myPlayer;
    public GameObject playerBoom;
    public Material playerMat;
    public Material myHitboxMat;
    public Material teamHitboxMat;
    public Material enemyHitboxMat;
    public GameObject fadeInPanel;
    public TMP_Text winText, friendlyBountyText, enemyBountyText, explain;
    [Header("Lists")]
    public List<float> unloadSpd;
    public List<float> superUnloadSpd;
    public List<float> reloadSpd;
    public List<float> supercharge;
    public List<int> damage;
    public List<int> speed;
    public List<int> gadgetCooldowns;
    public List<AudioClip> sounds;
    public List<GameObject> maps;
    [Header("Instantiating stuff")]
    public List<GameObject> bulletModels;
    public List<Sprite> gadImages;
    public List<Sprite> spImages;
    public List<GameObject> brawlerModels;
    public List<GameObject> weaponModels;
    public List<string> names;
    [Header("Runtime")]
    public List<GameObject> activeObjects;
    public GameObject mainCharacter;
    public bool controlling, visioning, chained, cinco;
    public bool eyeTest;
    public bool dummyEye;
    public int timer;
    public int eyeShootTimer;
    public float dummyDist; // only used by the distant-dummy fallback now; dummyDistShort removed (replaced by extrapolation)
    [SyncVar]
    public int blueStars, redStars;
    public bool gameWon, foundEnemy;
    [Header("Health from vision")]
    public float mainHealth = 7400f; // smoothed health value (fill * 7400)
    // --- Main buffer (outlier-filtered) ---
    private const int healthSmoothWindow = 50;
    private float[] healthBuffer = new float[healthSmoothWindow];
    private int healthBufferIndex = 0;
    private int healthBufferCount = 0;
    [Tooltip("Fraction of highest measurements to use for averaging (0–1)")]
    [SerializeField] private float topPercentile = 0.4f; // use top 40% of values
    private float[] sortedTemp = new float[healthSmoothWindow]; // reusable array for partial sort
    // --- Outlier buffer (captures low values for confirmation) ---
    private const int outlierWindowSize = 5;
    private float[] outlierBuffer = new float[outlierWindowSize];
    private int outlierBufferIndex = 0;
    private int outlierBufferCount = 0;
    // --- Streak tracking ---
    [Tooltip("Fill values below this are considered outliers")]
    [SerializeField] private float outlierThreshold = 0.05f; // ~370 HP out of 7400
    [Tooltip("Consecutive outliers needed before accepting them as real")]
    [SerializeField] private int confirmStreak = 3;
    private int outlierStreak = 0;
    [Header("Other variables")]
    public float eyeTestSpeed = 0.5f;
    public bool straightFromScene, AIControl;
    public int winner, team, mode;
    public Vector3 agentPos;
    public float detectSize, detectXOff, detectYOff, level, gcTimer;
    public bool firstFrame;
    public float noEnemyDuration = 6f;
    [Header("Per-class confidence thresholds (-1 = use global/default)")]
    public List<int> classConfidenceThresholds; // index = class label, value = min confidence * 100, -1 = no override
    [SerializeField] private float shotCooldown; // default 0.5s between shots
    public float lastShotTime = -999f;
    private float noEnemyTimer = 0f;
    private float timescl = 0f;
    private System.Random rng = new System.Random();
    private WindowInputSender bluestacksInput;
    [SerializeField] private Vector2 referenceWindowSize = new Vector2(1915 - 583, 765 - 1);
    [SerializeField] private Vector2 currentWindowSize = new Vector2(1332, 764);
    [SerializeField] private float baseDetectSize = 0.02f;
    // =========================
    // UI DETECTION INPUTS
    // =========================
    public float superAvailable = 0f;
    public float menuFill1 = 0f;
    public float menuFill2 = 0f;

    [SerializeField] private float superThreshold = 0.15f;
    [SerializeField] private float menuFill1Threshold = 0.4f;
    [SerializeField] private float menuFill2Threshold = 0.3f;

    // --- Menu press cooldown ---
    private float lastMenuPressTime = -999f;
    [SerializeField] private float menuPressCooldown = 0.5f;

    // --- Window focus cooldown ---
    private float lastFocusTime = -999f;
    [SerializeField] private float focusCooldown = 5f;

    void Start()
    {
        bluestacksInput = gameObject.GetComponent<WindowInputSender>();
        if (visioning)
            bluestacksInput.StartCoroutine(bluestacksInput.InitializeWindow());
        gcTimer = 0;
        Init();
        firstFrame = true;
        winText.enabled = false;
        //if (!straightFromScene)
        {
            fadeInPanel.GetComponent<Animation>().Play();
        }
        //FillEmptyGame();
        if (AIControl)
        {
            controlling = false;
            StartCoroutine("control");
        }
    }

    void Update()
    {
#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.O))
            timescl--;
        if (Input.GetKeyDown(KeyCode.P))
            timescl++;
        Time.timeScale = (float)Math.Pow(2, timescl);
#endif
        if (Time.realtimeSinceStartup > gcTimer)
        {
            gcTimer = Time.realtimeSinceStartup + 1;
        }
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Screen.fullScreen = !Screen.fullScreen;
        }
        if (team == 0)
        {
            if (mode == 0)
            {

            }
            else
            {
                if (!cam.GetComponent<cameraScript>().aiTrainingMode)
                {
                    friendlyBountyText.text = blueStars + "";
                    enemyBountyText.text = redStars + "";
                }
            }
        }
        else if (team == 1)
        {
            if (mode == 0)
            {

            }
            else
            {
                if (!cam.GetComponent<cameraScript>().aiTrainingMode)
                {
                    friendlyBountyText.text = redStars + "";
                    enemyBountyText.text = blueStars + "";
                }
            }
        }
        if (firstFrame && isServer && !cam.GetComponent<cameraScript>().aiTrainingMode && !AIControl)
        {
            FillEmptyGame();
        }
        if (firstFrame)
            firstFrame = false;
    }

    // --- Tracking state ---
    private Vector3 lastSeenEnemyPos = Vector3.zero;
    private float lastSeenTime = -999f;
    private int enemyVisibleFrames = 0;
    [SerializeField] private int minEnemyFrames = 0; // must persist this many frames before trusted (0 = immediate)

    // --- Extrapolation state (mirrors TestAgent's system) ---
    private bool hadEnemyLastFrame = false;
    private Vector3 lastKnownEnemyPos;   // world position of enemy when last seen
    private Vector3 lastKnownEnemyVel;   // velocity of enemy when last seen (from soypro)
    private Vector3 lastKnownPlayerPos;  // world position of player when enemy was last seen
    private int framesSinceEnemyLost = 0;
    public const int extrapolateFrames = 0; // how many FixedUpdates to extrapolate before going to distant dummy
    private bool dummyEnemyGenerated = false;
    private Vector3 dummyEnemyPos;

    [SerializeField] private GameObject bulletPrefab; // Assign the class 1 bullet prefab in the Inspector
    private List<GameObject> bulletObjects = new List<GameObject>();
    private Queue<GameObject> bulletPool = new Queue<GameObject>();
    private const int BULLET_POOL_SIZE = 100;

    [SerializeField] private GameObject spawnpointPrefab; // Assign the class 3 spawnpoint prefab in the Inspector
    private List<GameObject> spawnpointObjects = new List<GameObject>();
    private Queue<GameObject> spawnpointPool = new Queue<GameObject>();
    [HideInInspector] public float lastSpawnpointZ = 0f; // z position of the most recent spawnpoint detection
    [HideInInspector] public float lastSpawnpointX = 0f; // x position of the most recent spawnpoint detection

    // CHANGE: convert detections to world offset from bbox centers to represent actual motion
    private void FixedUpdate()
    {
        if (!visioning) return;

        foundEnemy = false;

        // --- Separate bullets (class 1), spawnpoints (class 3) from other objects ---
        List<YOLOClient.BoundingBox> bullets = new List<YOLOClient.BoundingBox>();
        List<YOLOClient.BoundingBox> spawnpoints = new List<YOLOClient.BoundingBox>();
        List<YOLOClient.BoundingBox> others = new List<YOLOClient.BoundingBox>();

        foreach (YOLOClient.BoundingBox box in yoloClient.currentBoundingBoxes)
        {
            // --- Per-class confidence threshold filter ---
            if (!PassesClassThreshold(box.label, box.confidence))
                continue;

            if (box.label == 1) // class 1 bullet
                bullets.Add(box);
            else if (box.label == 3) // class 3 spawnpoint
                spawnpoints.Add(box);
            else
                others.Add(box);

            if (box.label == 2) // enemy
                foundEnemy = true;
        }

        // --- Resize activeObjects for players/enemies only ---
        int requiredObjects = others.Count + (foundEnemy ? 0 : 1);
        while (activeObjects.Count > requiredObjects)
        {
            Destroy(activeObjects[activeObjects.Count - 1]);
            activeObjects.RemoveAt(activeObjects.Count - 1);
        }
        while (activeObjects.Count < requiredObjects)
        {
            activeObjects.Add(Instantiate(proGamer));
        }

        // --- Reference player position ---
        Vector2 playerPos = Vector2.zero;
        bool playerFound = false;
        foreach (var box in others)
        {
            if (box.label == 0)
            {
                // CHANGE:
                playerPos = GetBoxCenter(box);
                playerFound = true;
                break;
            }
        }

        // --- Update positions for players/enemies ---
        for (int i = 0; i < others.Count; i++)
        {
            var box = others[i];
            Vector3 targetPos;

            if (chained)
                mainCharacter.transform.position = new Vector3(15, 0, 0);
            if (box.label == 0 && playerFound)
                targetPos = chained ? mainCharacter.transform.position : Vector3.zero;
            else if (playerFound)
            {
                // CHANGE
                Vector3 offset = GetRelativeOffset(box, playerPos);
                targetPos = chained ? mainCharacter.transform.position + offset : offset;

                if (box.label == 2)
                {
                    enemyVisibleFrames++;
                    if (enemyVisibleFrames >= minEnemyFrames)
                    {
                        lastSeenEnemyPos = targetPos;
                        lastSeenTime = Time.time;
                    }
    
                    // Save extrapolation state every frame while enemy is visible
                    lastKnownEnemyPos = targetPos;
                    lastKnownPlayerPos = chained ? mainCharacter.transform.position : Vector3.zero;
                    // Get enemy velocity from the soypro component on the activeObject
                    soypro enemySoypro = activeObjects[i].GetComponent<soypro>();
                    lastKnownEnemyVel = enemySoypro != null ? enemySoypro.velocity : Vector3.zero;
                    if (!hadEnemyLastFrame)
                    {
                        hadEnemyLastFrame = true;
                        dummyEnemyGenerated = false;
                    }
                }
            }
            else
                targetPos = Vector3.zero;

            activeObjects[i].transform.position = targetPos;
            activeObjects[i].GetComponent<soypro>().UpdatePosition(targetPos);

            switch (box.label)
            {
                case 0: activeObjects[i].tag = "detectois"; activeObjects[i].GetComponent<MeshRenderer>().material.color = Color.green; break;
                case 2: activeObjects[i].tag = "enemy"; activeObjects[i].GetComponent<MeshRenderer>().material.color = Color.red; break;
            }
        }

        //mainCharacter.GetComponent<shootScript>().health = 7400;

        // --- Handle "no enemy" fallback using extrapolation (same system as TestAgent) ---
        if (!foundEnemy)
        {
            enemyVisibleFrames = 0;
            //mainCharacter.GetComponent<shootScript>().health = 1;
            GameObject e = activeObjects[activeObjects.Count - 1];
        
            Vector3 playerWorld = chained ? mainCharacter.transform.position : Vector3.zero;
        
            // Transition: enemy just disappeared — start extrapolation
            if (hadEnemyLastFrame)
            {
                framesSinceEnemyLost = 0;
                hadEnemyLastFrame = false;
                dummyEnemyGenerated = false;
            }
        
            // Count frames since enemy was lost
            if (framesSinceEnemyLost < extrapolateFrames)
                framesSinceEnemyLost++;
        
            Vector3 enemyPos;
        
            // Extrapolation period: move the last known relative offset at the last known relative velocity
            if (framesSinceEnemyLost < extrapolateFrames)
            {
                Vector3 relOffsetAtLoss = lastKnownEnemyPos - lastKnownPlayerPos;
                Vector3 extrapolatedOffset = relOffsetAtLoss + lastKnownEnemyVel * (framesSinceEnemyLost / 4000f);
                enemyPos = playerWorld + extrapolatedOffset;
            }
            // Extrapolation expired — use distant dummy (same as TestAgent's fallback)
            else
            {
                if (!dummyEnemyGenerated)
                {
                    float dummyDir = (mainCharacter.GetComponent<shootScript>().team == 1) ? -1f : 1f;
                    float dummyX = 15 + mainCharacter.GetComponent<shootScript>().world * 200;
                    dummyEnemyPos = new Vector3(dummyX, 0, playerWorld.z + 40 * dummyDir);
                    dummyEnemyGenerated = true;
                }
                enemyPos = dummyEnemyPos;
            }
        
            e.transform.position = enemyPos;
            e.GetComponent<soypro>().UpdatePosition(enemyPos);
            e.GetComponent<MeshRenderer>().material.color = Color.red;
            e.tag = "enemy";
        }

        // --- Handle class 1 bullets ---
        // Resize bulletObjects pool if needed
        while (bulletObjects.Count < bullets.Count)
        {
            GameObject b;
            if (bulletPool.Count > 0)
            {
                b = bulletPool.Dequeue();
                b.SetActive(true);
            }
            else
            {
                b = Instantiate(bulletPrefab); // Always class 1 prefab
            }
            bulletObjects.Add(b);
        }

        // Deactivate unused bullets and return to pool
        for (int i = bullets.Count; i < bulletObjects.Count; i++)
        {
            bulletObjects[i].SetActive(false);
            bulletPool.Enqueue(bulletObjects[i]);
        }
        bulletObjects.RemoveRange(bullets.Count, bulletObjects.Count - bullets.Count);

        // eye test
        HandleEyeTest();
        // Update bullet positions
        for (int i = 0; i < bullets.Count; i++)
        {
            var box = bullets[i];
            Vector3 targetPos;

            if (playerFound)
            {
                // CHANGE
                Vector3 offset = GetRelativeOffset(box, playerPos);
                targetPos = chained ? mainCharacter.transform.position + offset : offset;
            }
            else
            {
                targetPos = Vector3.zero;
            }

            bulletObjects[i].transform.position = targetPos;
            bulletObjects[i].GetComponent<soypro>().UpdatePosition(targetPos);
            bulletObjects[i].tag = "detectile"; // class 1 bullet tag
            bulletObjects[i].GetComponent<MeshRenderer>().material.color = Color.magenta;
        }

        // --- Handle class 3 spawnpoints ---
        // Resize spawnpointObjects pool if needed
        while (spawnpointObjects.Count < spawnpoints.Count)
        {
            GameObject s;
            if (spawnpointPool.Count > 0)
            {
                s = spawnpointPool.Dequeue();
                s.SetActive(true);
            }
            else
            {
                s = Instantiate(spawnpointPrefab);
            }
            spawnpointObjects.Add(s);
        }

        // Deactivate unused spawnpoints and return to pool
        for (int i = spawnpoints.Count; i < spawnpointObjects.Count; i++)
        {
            spawnpointObjects[i].SetActive(false);
            spawnpointPool.Enqueue(spawnpointObjects[i]);
        }
        spawnpointObjects.RemoveRange(spawnpoints.Count, spawnpointObjects.Count - spawnpoints.Count);

        // Update spawnpoint positions and calculate distToSpawn
        for (int i = 0; i < spawnpoints.Count; i++)
        {
            var box = spawnpoints[i];
            Vector3 targetPos;

            if (playerFound)
            {
                // CHANGE
                Vector3 offset = GetRelativeOffset(box, playerPos);
                targetPos = chained ? mainCharacter.transform.position + offset : offset;
            }
            else
            {
                targetPos = Vector3.zero;
            }

            spawnpointObjects[i].transform.position = targetPos;
            spawnpointObjects[i].GetComponent<soypro>().UpdatePosition(targetPos);
            spawnpointObjects[i].tag = "Untagged"; // no detectile tag
            spawnpointObjects[i].GetComponent<MeshRenderer>().material.color = Color.yellow;

            // Use the first (or most recent) spawnpoint to calculate distToSpawn
            if (i == 0)
            {
                lastSpawnpointZ = targetPos.z;
                lastSpawnpointX = targetPos.x;
            }
        }

        // Update distToSpawn on mainCharacter only when 3+ spawnpoints are visible
        if (mainCharacter != null && spawnpoints.Count >= 2)
        {
            mainCharacter.GetComponent<shootScript>().distToSpawn = mainCharacter.transform.position.z - lastSpawnpointZ;
            mainCharacter.GetComponent<shootScript>().spawnX = mainCharacter.transform.position.x - lastSpawnpointX;
        }
    }

    // CHANGE: bbox centers as the location instead of the corner which can fluctuate
    private static Vector2 GetBoxCenter(YOLOClient.BoundingBox box)
    {
        return new Vector2(
            (box.bbox[0] + box.bbox[2]) * 0.5f,
            (box.bbox[1] + box.bbox[3]) * 0.5f
        );
    }

    // CHANGE: reusable center based pixel to world converter for anything
    private Vector3 GetRelativeOffset(YOLOClient.BoundingBox box, Vector2 referenceCenter)
    {
        Vector2 boxCenter = GetBoxCenter(box);
        return new Vector3(
            (boxCenter.x - referenceCenter.x) * detectSize,
            0,
            (boxCenter.y - referenceCenter.y) * detectSize * -1
        );
    }



    /// checks if a detection passes its confidence level and returns true if threshold is disabled (-1)
    /// or there is no entry for the label
    public bool PassesClassThreshold(int label, float confidence)
    {
        if (classConfidenceThresholds == null || label < 0 || label >= classConfidenceThresholds.Count)
            return true; // no override configured for this class

        int threshold = classConfidenceThresholds[label];
        if (threshold < 0) // -1 means do nothing / use default
            return true;

        return confidence * 100f >= threshold;
    }

    void Awake()
    {
        level = 1;
        string[] args = System.Environment.GetCommandLineArgs();
        foreach (string arg in args)
        {
            if (arg.StartsWith("--debug="))
            {
                string value = arg.Split('=')[1];
                if (float.TryParse(value, out float debug))
                {
                    level = debug;
                }
            }
        }
    }

    public void Init()
    {
        gameWon = false;
        if (GameObject.FindWithTag("NetworkRoomManager") == null)
        {
            straightFromScene = true;
        }
        else
        {
            makeUI = GameObject.FindWithTag("NetworkRoomManager").GetComponent<MakeUI>();
            straightFromScene = false;
            Instantiate(maps[makeUI.mode], GameObject.Find("game").transform);
            mode = makeUI.mode;
        }
        if (explain == null)
        {
            explain = GameObject.FindWithTag("explain").GetComponent<TMP_Text>();
            switch (mode)
            {
                case 0: explain.text = "Capture the Hot Zone!"; break;
                case 1: explain.text = "Defeat enemies for stars!"; break;
            }
        }
    }

    public void PlaySound(int s)
    {
        cam.GetComponentInChildren<AudioSource>().clip = sounds[s];
        cam.GetComponentInChildren<AudioSource>().Play();
        cam.GetComponentInChildren<AudioSource>().pitch = UnityEngine.Random.value * 0.3f + 0.85f;
    }

    public void shake(float s)
    {
        cam.GetComponent<cameraScript>().shake = s;
    }
    public void FillEmptyGame()
    {
        int blueTeam = 0, redTeam = 0;
        foreach (GameObject roomPlayer in GameObject.FindGameObjectsWithTag("RoomPlayer"))
        {
            if (roomPlayer.GetComponent<NetworkRoomPlayer>().index % 2 == 0)
            {
                blueTeam++;
            }
            else
            {
                redTeam++;
            }
        }

        while (blueTeam < 3)
        {
            blueTeam++;
            GameObject g = Instantiate(aiPlayer);
            shootScript shot = g.GetComponent<shootScript>();
            shot.team = 0;
            shot.clientIndex = 0;
            shot.health = 7400;
            shot.AIPlayerReset(0, blueTeam);
            NetworkServer.Spawn(g);
        }
        while (redTeam < 3)
        {
            redTeam++;
            GameObject g = Instantiate(aiPlayer);
            shootScript shot = g.GetComponent<shootScript>();
            shot.team = 1;
            shot.clientIndex = 1;
            shot.health = 7400;
            shot.AIPlayerReset(1, redTeam);
            NetworkServer.Spawn(g);
        }
    }

    [Command(requiresAuthority = false)]
    public void CmdAddEffect(GameObject target, int type, int duration)
    {
        addEffect(target, type, duration);
    }

    [Command(requiresAuthority = false)]
    public void CmdDamage(uint target, int damage)
    {
        dealDamage(target, damage);
    }

    [Command(requiresAuthority = false)]
    public void CmdSetLastAttacker(GameObject target, GameObject attacker)
    {
        setLastAttacker(target, attacker);
    }

    [Server]
    public void addEffect(GameObject target, int type, int duration)
    {
        target.GetComponent<shootScript>().effects.Add(type);
        target.GetComponent<shootScript>().effectsTime.Add(duration);
    }
    [Server]
    public void dealDamage(uint target, int damage)
    {
        foreach (GameObject g in GameObject.FindGameObjectsWithTag("player"))
        {
            if (g.GetComponent<shootScript>().netId == target)
            {
                g.GetComponent<shootScript>().health -= damage;
                return;
            }
        }
    }

    [Server]
    public void setLastAttacker(GameObject target, GameObject attacker)
    {
        target.GetComponent<shootScript>().lastHitter = attacker;
    }

    public void winBlue()
    {
        if (gameWon) return;
        winner = 0;
        doClientWin(0);
        Invoke("StopClients", 3);
        Invoke("StopServer", 7);
    }
    public void winRed()
    {
        if (gameWon) return;
        winner = 1;
        doClientWin(1);
        Invoke("StopClients", 3);
        Invoke("StopServer", 7);
    }

    public void StopServer()
    {
        makeUI.GetComponent<NetworkRoomManager>().StopServer();
    }

    [ClientRpc]
    public void StopClients()
    {
        makeUI.GetComponent<NetworkRoomManager>().StopClient();
    }

    [ClientRpc]
    public void doClientWin(int w)
    {
        winText.enabled = true;
        switch (mode)
        {
            case 0:
                winText.text = w == myPlayer.GetComponent<shootScript>().team ?
                    "Team captured Hot Zone!" : "Enemy captured Hot Zone!";
                break;
            case 1:
                winText.text = w == myPlayer.GetComponent<shootScript>().team ?
                    "Team collected 20 stars!" : "Enemy collected 20 stars!";
                break;
        }
    }

    private Vector3 eyeTestPos;

    private void HandleEyeTest()
    {
        if (!eyeTest || activeObjects.Count == 0) return;

        GameObject soy = activeObjects[0];
        if (soy == null) return;

        if (eyeTestPos == Vector3.zero)
            eyeTestPos = soy.transform.position;

        Vector3 move = Vector3.zero;

        if (Input.GetKey(KeyCode.UpArrow)) move += Vector3.forward * eyeTestSpeed;
        if (Input.GetKey(KeyCode.DownArrow)) move += Vector3.back * eyeTestSpeed;
        if (Input.GetKey(KeyCode.LeftArrow)) move += Vector3.left * eyeTestSpeed;
        if (Input.GetKey(KeyCode.RightArrow)) move += Vector3.right * eyeTestSpeed;

        eyeTestPos += move;

        soy.transform.position = eyeTestPos;
        soy.GetComponent<soypro>().UpdatePosition(eyeTestPos);
    }

    /// Called by YOLOClient when a player (class 0) detection arrives with a health fill value.
    /// fill is 0–1 proportion. Low outliers are quarantined in a secondary buffer until enough
    /// consecutive outliers confirm a real health drop, at which point they are flushed into the
    /// main smoothing buffer.
    public void UpdateMainHealth(float fill)
    {
        if (fill < outlierThreshold)
        {
            // --- Outlier path: store in secondary buffer, track streak ---
            outlierBuffer[outlierBufferIndex] = fill;
            outlierBufferIndex = (outlierBufferIndex + 1) % outlierWindowSize;
            if (outlierBufferCount < outlierWindowSize)
                outlierBufferCount++;
    
            outlierStreak++;
    
            if (outlierStreak >= confirmStreak)
            {
                // Enough consecutive outliers → this is a real health drop, accept it
                // Flush all buffered outlier values into the main buffer
                for (int i = 0; i < outlierBufferCount; i++)
                {
                    healthBuffer[healthBufferIndex] = outlierBuffer[i];
                    healthBufferIndex = (healthBufferIndex + 1) % healthSmoothWindow;
                    if (healthBufferCount < healthSmoothWindow)
                        healthBufferCount++;
                }
    
                // Reset outlier tracking
                outlierStreak = 0;
                outlierBufferCount = 0;
                outlierBufferIndex = 0;
            }
        }
        else
        {
            // --- Normal path: push to main buffer, reset streak ---
            healthBuffer[healthBufferIndex] = fill;
            healthBufferIndex = (healthBufferIndex + 1) % healthSmoothWindow;
            if (healthBufferCount < healthSmoothWindow)
                healthBufferCount++;
    
            outlierStreak = 0; // a single normal value breaks the streak
    
            // Clear outlier buffer so stale outliers don't get flushed later
            outlierBufferCount = 0;
            outlierBufferIndex = 0;
        }
    
        // Compute smoothed health from top N% of main buffer values
        float avgFill = 1f;
        if (healthBufferCount > 0)
        {
            // Copy buffer into temp array for partial sort
            for (int i = 0; i < healthBufferCount; i++)
                sortedTemp[i] = healthBuffer[i];
    
            // Partial selection sort — only need the top `takeCount` largest values
            int takeCount = Mathf.Max(1, Mathf.RoundToInt(healthBufferCount * topPercentile));
            float sum = 0f;
            for (int rank = 0; rank < takeCount; rank++)
            {
                // Find the largest remaining element
                int bestIdx = rank;
                for (int j = rank + 1; j < healthBufferCount; j++)
                {
                    if (sortedTemp[j] > sortedTemp[bestIdx])
                        bestIdx = j;
                }
                // Swap it into position `rank`
                float tmp = sortedTemp[rank];
                sortedTemp[rank] = sortedTemp[bestIdx];
                sortedTemp[bestIdx] = tmp;
    
                sum += sortedTemp[rank];
            }
            avgFill = sum / takeCount;
        }
    
        mainHealth = avgFill * 7400f;
    
        if (mainCharacter != null)
            mainCharacter.GetComponent<shootScript>().health = (int)mainHealth;
    }

    public void UpdateWindowSize(Vector2 newSize)
    {
        currentWindowSize = newSize;
        float scaleX = newSize.x / referenceWindowSize.x;
        float scaleY = newSize.y / referenceWindowSize.y;
        float avgScale = (scaleX + scaleY) * 0.5f;
        detectSize = baseDetectSize * avgScale;
    }

    public IEnumerator control()
    {
        float normalInterval = 0.05f;
        float cycleLength = 30f;
        float shiftDuration = 7f;
        float elapsed = 0f;
        bool shifting = false;
        timer = 72000;

        bool emoting = false;
        float emoteTimer = 0f;

        while (true)
        {
            elapsed += normalInterval;

            if (!emoting)
            {
                //StartCoroutine(DoEmote(GetWeightedEmote()));
                emoting = true;
                emoteTimer = UnityEngine.Random.Range(0.1f, 3f);
            }
            else
            {
                emoteTimer -= normalInterval;
                if (emoteTimer <= 0f)
                    emoting = false;
            }

            getInputs();


            yield return new WaitForSecondsRealtime(normalInterval);
        }
    }

    private KeyCode GetWeightedEmote()
    {
        float roll = UnityEngine.Random.value;

        if (roll < 0.20f) return KeyCode.Minus;
        if (roll < 0.40f) return KeyCode.Equals;
        if (roll < 0.60f) return KeyCode.LeftBracket;

        float subRoll = (roll - 0.60f) / 0.40f;
        int idx = Mathf.FloorToInt(subRoll * 5);

        switch (idx)
        {
            case 0: return KeyCode.RightBracket;
            case 1: return KeyCode.Backslash;
            case 2: return KeyCode.Semicolon;
            case 3: return KeyCode.Quote;
            default: return KeyCode.Slash;
        }
    }

    private IEnumerator DoEmote(KeyCode emoteKey)
    {
        SimulateKeyDown(KeyCode.BackQuote);
        yield return new WaitForSecondsRealtime(0.05f);
        SimulateKeyUp(KeyCode.BackQuote);

        yield return new WaitForSecondsRealtime(0.2f);

        SimulateKeyDown(emoteKey);
        yield return new WaitForSecondsRealtime(0.05f);
        SimulateKeyUp(emoteKey);
    }

    public void getInputs()
    {
        timer--;
        if (false && timer <= 0) return;

        if (mainCharacter == null)
            mainCharacter = GameObject.Find("AIPlayer");

        if (!foundEnemy) noEnemyTimer += Time.deltaTime;
        else noEnemyTimer = 0f;

        if (AIControl)
        {
            TestAgent ai = mainCharacter.GetComponent<TestAgent>();
    
            // Continuous movement: use threshold to simulate key presses
            float threshold = 0.1f;
            if (ai.vertical > threshold) SimulateKeyDown(KeyCode.W);
            if (ai.horizontal < -threshold) SimulateKeyDown(KeyCode.A);
            if (ai.vertical < -threshold) SimulateKeyDown(KeyCode.S);
            if (ai.horizontal > threshold) SimulateKeyDown(KeyCode.D);
    
            if (ai.vertical <= threshold) SimulateKeyUp(KeyCode.W);
            if (ai.horizontal >= -threshold) SimulateKeyUp(KeyCode.A);
            if (ai.vertical >= -threshold) SimulateKeyUp(KeyCode.S);
            if (ai.horizontal <= threshold) SimulateKeyUp(KeyCode.D);
        }
        bool shouldPressMenu =
            menuFill1 > menuFill1Threshold ||
            menuFill2 > menuFill2Threshold;

        // --- Handle window focus every 5s: zero movement → focus Unity → focus BlueStacks → resume ---
        if (Time.time - lastFocusTime > focusCooldown)
        {
            if (bluestacksInput != null)
            {
                movementScript moveScript = null;
                if (mainCharacter != null)
                    moveScript = mainCharacter.GetComponent<movementScript>();

                StartCoroutine(bluestacksInput.RefocusRoutine(moveScript));
            }

            lastFocusTime = Time.time;
        }

// --- Handle menu press with cooldown ---
if (shouldPressMenu && Time.time - lastMenuPressTime > menuPressCooldown)
{

    // Tap (down + up) instead of holding
    StartCoroutine(PressKey(bluestacksInput, KeyCode.H, 0.06f));

    lastMenuPressTime = Time.time;
}
    }

    public void SendClick()
    {
        bluestacksInput.SendLeftClick(1650, 500);
    }
    public void SendShot(int x, int y)
    {
        // Check cooldown
        if (Time.time - lastShotTime < shotCooldown)
        {
            return;
        }
        lastShotTime = Time.time;

        // Run coroutine that does drag + presses keys after
        StartCoroutine(SendShotRoutine(x, y));
    }

    private IEnumerator SendShotRoutine(int x, int y)
    {
        if (!AIControl) yield break;

        yield return StartCoroutine(bluestacksInput.SendMouseDrag(
            1650,
            500,
            1650 + x,
            500 - y,
            0.02f,
            0.02f
        ));

        yield return new WaitForSecondsRealtime(0.04f);

        // =========================
        // SUPER AVAILABLE → HOLD I
        // =========================
        if (superAvailable > superThreshold)
        {
            yield return StartCoroutine(PressKey(bluestacksInput, KeyCode.I, 0.06f));
            yield return new WaitForSecondsRealtime(0.04f);
        }

        yield return StartCoroutine(PressKey(bluestacksInput, KeyCode.V, 0.06f));
    }

    // Coroutine helper for pressing a key with proper down & up
    private IEnumerator PressKey(WindowInputSender inputSender, KeyCode key, float holdTime = 0.05f)
    {
        inputSender.SendKeyDown(key);
        yield return new WaitForSecondsRealtime(holdTime);
        inputSender.SendKeyUp(key);
        yield return new WaitForSecondsRealtime(0.02f);
    }


    public void SimulateKeyPress(KeyCode key)
    {
        if (bluestacksInput != null)
            bluestacksInput.SendKeyPress(key);
    }

    public void SimulateKeyDown(KeyCode key)
    {
        if (bluestacksInput != null)
            bluestacksInput.SendKeyDown(key);
    }

    public void SimulateKeyUp(KeyCode key)
    {
        if (bluestacksInput != null)
            bluestacksInput.SendKeyUp(key);
    }

    public void UpdateUIState(float superAvail, float mFill1, float mFill2)
    {
        superAvailable = superAvail;
        menuFill1 = mFill1;
        menuFill2 = mFill2;
/*         UnityEngine.Debug.Log(
            $"[GameManager] UpdateUIState: superAvailable={superAvail:F3} " +
            $"menuFill1={mFill1:F3} menuFill2={mFill2:F3}"
        ); */
    }

#if UNITY_EDITOR
private void OnDrawGizmos()
{
    DrawWorldGrid();
}

private void OnDrawGizmosSelected()
{
    DrawWorldGrid();
}

private void DrawWorldGrid()
{
    Gizmos.color = Color.cyan;

    // Grid settings
    int sizeX = 32;
    int sizeZ = 40;

    // Center of the grid
    Vector3 center = new Vector3(16f, 0f, 20f);

    // Bottom-left corner
    float startX = center.x - (sizeX * 0.5f);
    float startZ = center.z - (sizeZ * 0.5f);

    // Draw vertical lines (Z direction)
    for (int x = 0; x <= sizeX; x++)
    {
        float worldX = startX + x;

        Vector3 from = new Vector3(worldX, 0f, startZ);
        Vector3 to   = new Vector3(worldX, 0f, startZ + sizeZ);

        Gizmos.DrawLine(from, to);
    }

    // Draw horizontal lines (X direction)
    for (int z = 0; z <= sizeZ; z++)
    {
        float worldZ = startZ + z;

        Vector3 from = new Vector3(startX, 0f, worldZ);
        Vector3 to   = new Vector3(startX + sizeX, 0f, worldZ);

        Gizmos.DrawLine(from, to);
    }
}
#endif
    // Grid drawing moved to WorldGridEditor.cs (Assets/Editor/)
    // Uses Handles which render regardless of the Gizmo toggle
}
