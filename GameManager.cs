using Mirror;
using Mirror.BouncyCastle.Asn1.Mozilla;
using Mirror.Examples.PredictionBenchmark;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Runtime.InteropServices;
using TMPro;
//using UnityEditor.EditorTools;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Assertions.Must;
using UnityEngine.UI;
using UnityEngine.UIElements;
using WindowsInput;
using WindowsInput.Native;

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
    public bool controlling, visioning, chained;
    public bool eyeTest;
    public bool dummyEye;
    public int timer;
    public int eyeShootTimer;
    [SyncVar]
    public int blueStars, redStars;
    public bool gameWon, foundEnemy;
    [Header("Other variables")]
    public float eyeTestSpeed = 0.5f;
    public bool straightFromScene, AIControl;
    public int winner, team, mode;
    public Vector3 agentPos;
    public float detectSize, detectXOff, detectYOff, level, gcTimer;
    public bool firstFrame;
    public float noEnemyDuration = 6f;
    [SerializeField] private float shotCooldown; // default 0.5s between shots
    public float lastShotTime = -999f;
    private float noEnemyTimer = 0f;    
    private System.Random rng = new System.Random();
    private WindowInputSender bluestacksInput;
    void Start()
    {
        bluestacksInput = gameObject.GetComponent<WindowInputSender>();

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

    // Update is called once per frame
    void Update()
    {
        if (Time.realtimeSinceStartup > gcTimer)
        {
/*            System.GC.Collect();
            Resources.UnloadUnusedAssets();*/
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
/*            GameObject g = Instantiate(aiPlayer);
            NetworkServer.Spawn(g);*/
        }
        if (firstFrame)
            firstFrame = false;
    }

    // --- Tracking state ---
    private Vector3 lastSeenEnemyPos = Vector3.zero;
    private float lastSeenTime = -999f;
    private int enemyVisibleFrames = 0;
    [SerializeField] private int minEnemyFrames = 50; // must persist this many frames before trusted

    private void FixedUpdate()
    {
        if (visioning)
        {
            foundEnemy = false;

            // Check if any enemy (label == 2) exists
            foreach (YOLOClient.BoundingBox box in yoloClient.currentBoundingBoxes)
            {
                if (box.label == 2)
                {
                    foundEnemy = true;
                    break;
                }
            }

            // Spawn/despawn objects to match YOLO count (+1 if no enemy found)
            if (!foundEnemy && activeObjects.Count <= yoloClient.currentBoundingBoxes.Count)
            {
                activeObjects.Add(Instantiate(proGamer));
            }
            while (activeObjects.Count > yoloClient.currentBoundingBoxes.Count + (foundEnemy ? 0 : 1))
            {
                Destroy(activeObjects[activeObjects.Count - 1]);
                activeObjects.RemoveAt(activeObjects.Count - 1);
            }
            while (activeObjects.Count < yoloClient.currentBoundingBoxes.Count + (foundEnemy ? 0 : 1))
            {
                activeObjects.Add(Instantiate(proGamer));
            }

            // --- RELATIVE POSITIONING LOGIC ---
            Vector2 playerPos = Vector2.zero;
            bool playerFound = false;
            foreach (var box in yoloClient.currentBoundingBoxes)
            {
                if (box.label == 0)
                {
                    playerPos = new Vector2(box.bbox[0], box.bbox[1]);
                    playerFound = true;
                    break;
                }
            }

            for (int i = 0; i < yoloClient.currentBoundingBoxes.Count; i++)
            {
                var box = yoloClient.currentBoundingBoxes[i];

                if (box.label == 0 && playerFound)
                {
                    Vector3 playerWorldPos = chained
                        ? mainCharacter.transform.position
                        : Vector3.zero;

                    activeObjects[i].transform.position = playerWorldPos;
                    activeObjects[i].GetComponent<soypro>().UpdatePosition(playerWorldPos);
                }
                else if (playerFound)
                {
                    Vector3 offset = new Vector3(
                        (box.bbox[0] - playerPos.x) * detectSize,
                        0,
                        (box.bbox[1] - playerPos.y) * detectSize * -1
                    );

                    Vector3 targetPos = chained
                        ? mainCharacter.transform.position + offset
                        : offset;

                    activeObjects[i].transform.position = targetPos;
                    activeObjects[i].GetComponent<soypro>().UpdatePosition(targetPos);

                    // --- Record enemy sightings ---
                    if (box.label == 2)
                    {
                        enemyVisibleFrames++;
                        if (enemyVisibleFrames >= minEnemyFrames)
                        {
                            lastSeenEnemyPos = targetPos;
                            lastSeenTime = Time.time;
                        }
                    }
                }

                // Tag + color assignment
                switch (box.label)
                {
                    case 0: activeObjects[i].tag = "detectois"; activeObjects[i].GetComponent<MeshRenderer>().material.color = Color.green; break;
                    case 1: activeObjects[i].tag = "detectile"; activeObjects[i].GetComponent<MeshRenderer>().material.color = Color.magenta; break;
                    case 2: activeObjects[i].tag = "enemy"; activeObjects[i].GetComponent<MeshRenderer>().material.color = Color.red; break;
                }
            }
            mainCharacter.GetComponent<shootScript>().health = 7400;
            // --- Fake enemy logic ---
            if (!foundEnemy)
            {
                enemyVisibleFrames = 0; // reset counter
                GameObject e = activeObjects[activeObjects.Count - 1];

                Vector3 playerWorld = chained ? mainCharacter.transform.position : Vector3.zero;
                Vector3 enemyPos = new Vector3(10, 0, 72 + playerWorld.z); // fallback

                // If we have a trusted last seen enemy pos
                if (Time.time - lastSeenTime < 5f) // expires after 6s
                {
                    Vector3 toEnemy = lastSeenEnemyPos - playerWorld;
                    float distTiles = toEnemy.magnitude / detectSize;

                    if (distTiles > 10f)
                    {
                        Vector3 dir = toEnemy.normalized;
                        enemyPos = playerWorld + dir * 72;
                        mainCharacter.GetComponent<shootScript>().health = 2000;
                    }
                }

                e.transform.position = enemyPos;
                e.GetComponent<soypro>().UpdatePosition(enemyPos);
                e.GetComponent<MeshRenderer>().material.color = Color.red;
                e.tag = "enemy";
            }
        }

        // --- Win condition ---
        if (isServer)
        {
            if (blueStars > 19) winBlue();
            else if (redStars > 19) winRed();
        }

        HandleEyeTest();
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
                    // Store or apply difficulty here
                    // Example: pass to a static config or apply directly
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
                case 0:
                    {
                        explain.text = "Capture the Hot Zone!";
                        break;
                    }
                case 1:
                    {
                        explain.text = "Defeat enemies for stars!";
                        break;
                    }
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
        if (gameWon)
            return;
        winner = 0;
        doClientWin(0);
        Invoke("StopClients", 3);
        Invoke("StopServer", 7);
    }
    public void winRed()
    {
        if (gameWon)
            return;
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
                {
                    if (w == myPlayer.GetComponent<shootScript>().team)
                    {
                        winText.text = "Team captured Hot Zone!";
                    }
                    else
                    {
                        winText.text = "Enemy captured Hot Zone!";
                    }
                    break;
                }
            case 1:
                {
                    if (w == myPlayer.GetComponent<shootScript>().team)
                    {
                        winText.text = "Team collected 20 stars!";
                    }
                    else
                    {
                        winText.text = "Enemy collected 20 stars!";
                    }
                    break;
                }
        }
    }

    private Vector3 eyeTestPos; // persistent position

    private void HandleEyeTest()
    {
        if (!eyeTest || activeObjects.Count == 0) return;

        GameObject soy = activeObjects[0];
        if (soy == null) return;

        // Initialize position on first call
        if (eyeTestPos == Vector3.zero)
            eyeTestPos = soy.transform.position;

        Vector3 move = Vector3.zero;

        if (Input.GetKey(KeyCode.UpArrow)) move += Vector3.forward * eyeTestSpeed;
        if (Input.GetKey(KeyCode.DownArrow)) move += Vector3.back * eyeTestSpeed;
        if (Input.GetKey(KeyCode.LeftArrow)) move += Vector3.left * eyeTestSpeed;
        if (Input.GetKey(KeyCode.RightArrow)) move += Vector3.right * eyeTestSpeed;

        // Apply movement to the persistent position
        eyeTestPos += move;

        // Clamp position if needed (optional)
        // eyeTestPos.x = Mathf.Clamp(eyeTestPos.x, -50f, 50f);
        // eyeTestPos.z = Mathf.Clamp(eyeTestPos.z, -50f, 50f);

        // Move soypro to the updated position
        soy.transform.position = eyeTestPos;
        soy.GetComponent<soypro>().UpdatePosition(eyeTestPos);
    }


    public IEnumerator control()
    {
        float normalInterval = 0.05f;   // 20 Hz update rate
        float cycleLength = 30f;        // cycle length for shift spam
        float shiftDuration = 7f;       // duration of shift spam
        float elapsed = 0f;
        bool shifting = false;
        timer = 72000;

        bool emoting = false;
        float emoteTimer = 0f;

        while (true)
        {
            elapsed += normalInterval;

            // --- Emote handling ---
            if (!emoting)
            {
                // Start a weighted emote
                StartCoroutine(DoEmote(GetWeightedEmote()));
                emoting = true;
                emoteTimer = UnityEngine.Random.Range(0.1f, 8f); // wait until next emote
            }
            else
            {
                emoteTimer -= normalInterval;
                if (emoteTimer <= 0f)
                    emoting = false;
            }

            // Normal input behavior
            getInputs();
            // --- Shift spam cycle ---
            if ((elapsed % cycleLength) < shiftDuration && timer > 60)
            {
                if (shifting)
                    SimulateKeyUp(VirtualKeyCode.SHIFT);
                else
                    SimulateKeyDown(VirtualKeyCode.SHIFT);
                shifting = !shifting;
            }
            else
            {
                SimulateKeyUp(VirtualKeyCode.SHIFT);
            }

            yield return new WaitForSecondsRealtime(normalInterval);
        }
    }

    // --- Weighted emote selection ---
    private VirtualKeyCode GetWeightedEmote()
    {
        float roll = UnityEngine.Random.value; // 0–1

        if (roll < 0.20f) return VirtualKeyCode.OEM_MINUS; // -
        if (roll < 0.40f) return VirtualKeyCode.OEM_PLUS;  // =
        if (roll < 0.60f) return VirtualKeyCode.OEM_4;     // [

        // Remaining 40% split evenly among 5 keys (8% each)
        float subRoll = (roll - 0.60f) / 0.40f; // normalize to 0–1
        int idx = Mathf.FloorToInt(subRoll * 5);

        switch (idx)
        {
            case 0: return VirtualKeyCode.OEM_6; // ]
            case 1: return VirtualKeyCode.OEM_5; // \
            case 2: return VirtualKeyCode.OEM_1; // ;
            case 3: return VirtualKeyCode.OEM_7; // '
            default: return VirtualKeyCode.OEM_2; // /
        }
    }


    // --- Emote coroutine ---
    private IEnumerator DoEmote(VirtualKeyCode emoteKey)
    {
        // Press `
        SimulateKeyDown(VirtualKeyCode.OEM_3); // `
        yield return new WaitForSecondsRealtime(0.05f);
        SimulateKeyUp(VirtualKeyCode.OEM_3);

        yield return new WaitForSecondsRealtime(0.2f);

        // Press chosen emote key
        SimulateKeyDown(emoteKey);
        yield return new WaitForSecondsRealtime(0.05f);
        SimulateKeyUp(emoteKey);
        if (foundEnemy && false)
        {
            yield return new WaitForSecondsRealtime(0.1f);
            SimulateKeyDown(emoteKey);
            yield return new WaitForSecondsRealtime(0.05f);
            SimulateKeyUp(emoteKey);
        }
    }




    public void getInputs()
    {
        timer--;
        if (false && timer <= 0)
        {
            return;
            //controlling = false;
        }

        if (mainCharacter == null)
            mainCharacter = GameObject.Find("AIPlayer");


        // --- Track noEnemy duration ---
        if (!foundEnemy)
        {
            noEnemyTimer += Time.deltaTime;
        }
        else
        {
            noEnemyTimer = 0f;
        }

        if (true || controlling)
        {
            TestAgent ai = mainCharacter.GetComponent<TestAgent>();

            if (ai.vertical == 1)
            {
                SimulateKeyDown(VirtualKeyCode.VK_W);
            }
            if (ai.horizontal == -1)
            {
                SimulateKeyDown(VirtualKeyCode.VK_A);
            }
            if (ai.vertical == -1)
            {
                SimulateKeyDown(VirtualKeyCode.VK_S);
            }
            if (ai.horizontal == 1)
            {
                SimulateKeyDown(VirtualKeyCode.VK_D);
            }

            if (ai.vertical != 1)
            {
                SimulateKeyUp(VirtualKeyCode.VK_W);
            }
            if (ai.horizontal != -1)
            {
                SimulateKeyUp(VirtualKeyCode.VK_A);
            }
            if (ai.vertical != -1)
            {
                SimulateKeyUp(VirtualKeyCode.VK_S);
            }
            if (ai.horizontal != 1)
            {
                SimulateKeyUp(VirtualKeyCode.VK_D);
            }

/*            if (ai.shooting)
            {
                if (eyeShootTimer < 1)
                {
                    SimulateKeyDown(VirtualKeyCode.VK_I);
                    SimulateKeyDown(VirtualKeyCode.VK_V);
                    eyeShootTimer++;
                }
                else
                {
                    SimulateKeyUp(VirtualKeyCode.VK_I);
                    SimulateKeyUp(VirtualKeyCode.VK_V);
                    eyeShootTimer = 0;
                }
            }
            else
            {
                SimulateKeyUp(VirtualKeyCode.VK_I);
                SimulateKeyUp(VirtualKeyCode.VK_V);
            }*/
        }
    }

    public void SendClick()
    {
        bluestacksInput.SendLeftClick(variable, variable2);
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
        // Perform the drag first
        yield return StartCoroutine(bluestacksInput.SendMouseDrag(
            variable,
            variable2,
            variable + x,
            variable2 - y,
            0.04f,
            0.02f
        ));

        // Now press keys AFTER drag finishes
        SimulateKeyPress(VirtualKeyCode.VK_I);
        SimulateKeyPress(VirtualKeyCode.VK_V);
    }


    private static InputSimulator sim = new InputSimulator();
    public static void SimulateKeyPress(VirtualKeyCode code)
    {
        sim.Keyboard.KeyDown(code);
        sim.Keyboard.KeyUp(code);
    }
    public static void SimulateKeyDown(VirtualKeyCode code)
    {
        sim.Keyboard.KeyDown(code);
    }

    public static void SimulateKeyUp(VirtualKeyCode code)
    {
        sim.Keyboard.KeyUp(code);
    }
}