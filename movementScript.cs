using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
//using UnityEditor;
using UnityEngine;
using Mirror;
using System;

[CLSCompliant(false)]
public class movementScript : NetworkBehaviour
{
    public bool isAI;
    public Rigidbody rb;
    public Animator anim;
    public TestAgent agent;
    public Camera cam;
    public MeshRenderer circle;
    public Material modelMat, hitboxMat;
    public GameObject weaponModel;
    private shootScript shootScript;
    public bool alesiMode;
    public bool moving;
    private bool wasMoving, inGrass;
    public Vector3 move, velocity;
    public Vector3 smoothedVelocity; // position now minus position 20 frames ago
    private Vector3[] positionHistory = new Vector3[20];
    private int positionHistoryIndex = 0;
    private int positionHistoryCount = 0;
    public float spd, transparency;
    public float lastMoveDir;
    public float horizontal, vertical;
    private Color myColor;
    // Start is called before the first frame update
    void Start()
    {
        if (isAI)
        {
            agent = GetComponent<TestAgent>();
            GetComponent<TestAgent>().moveScript = this;
        }
        horizontal = 0;
        vertical = 0;
        rb = GetComponent<Rigidbody>();
        cam = GameObject.FindWithTag("camera").GetComponent<Camera>();
        shootScript = GetComponent<shootScript>();
        if (isLocalPlayer)
        {
            myColor = new Color(0.0642f, 1, 0, 1);
            cam.gameObject.GetComponentInParent<cameraScript>().target = transform;
        }
        else
        {
            myColor = new Color(1, 0.09470583f, 0, 1);
            //gameObject.tag = "enemy";
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (isLocalPlayer && !isAI)
        {
            DoLocal();
        }
        if (isAI)
        {
            DoAI();
        }
        if (true)
        {
            if (shootScript.aiTrainingMode)
                return;
            if (shootScript.dead)
                SetTransparency(0);
            else
            {
                if (inGrass && transparency != 0.5f)
                {
                    transparency = Mathf.Lerp(transparency, 0.5f, 0.06f);
                    SetTransparency(transparency);
                }
                else if (!inGrass && transparency != 1)
                {
                    transparency = Mathf.Lerp(transparency, 1, 0.06f);
                    SetTransparency(transparency);
                }
                if (transparency > 0.99)
                    transparency = 1;
                if (transparency < 0.51)
                    transparency = 0.5f;

            }
            if (shootScript.effects.Contains(1))
            {
                foreach (SkinnedMeshRenderer s in GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    s.material.color = new Color(0.3f, 0.6f, 1, s.material.color.a);
                }
            }
            else
            {
                foreach (SkinnedMeshRenderer s in GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    s.material.color = new Color(1, 1, 1, s.material.color.a);
                }
            }
        }
    }

    void FixedUpdate()
    {
        if (!isLocalPlayer && !shootScript.aiTrainingMode)
        {
            if (shootScript.team == shootScript.gameManager.team)
            {
                if (!circle.material.Equals(shootScript.gameManager.teamHitboxMat))
                    circle.material = shootScript.gameManager.teamHitboxMat;
            }
            else
            {
                if (!circle.material.Equals(shootScript.gameManager.enemyHitboxMat))
                    circle.material = shootScript.gameManager.enemyHitboxMat;
            }
        }
        if (isLocalPlayer)
        {
            velocity = new Vector3(move.x, 0, move.y);
            velocity *= 0.8f;
            if (shootScript.aiScript.state == 0)
                velocity *= 0;
            if (!shootScript.dead)
                transform.position += velocity / 2600;
        }
        else if (isAI)
        {
            velocity += new Vector3(move.x, 0, move.y);
            velocity *= 0.5f;
/*            if (velocity.magnitude > 0.2f && Mathf.DeltaAngle(Quaternion.LookRotation(velocity.normalized, Vector3.up).eulerAngles.y, Quaternion.LookRotation(shootScript.aiScript.enemyAgent.transform.position - transform.position, Vector3.up).eulerAngles.y) < 100)
            {
                shootScript.aiScript.AddReward(0.001f);
            }
            else
            {
                shootScript.aiScript.AddReward(-0.001f);
            }*/
            if (!shootScript.dead)
                transform.position += velocity / 3100;
        }
        rb.velocity = Vector3.zero;
    
        // Update smoothed velocity (position now minus position 20 frames ago)
        positionHistory[positionHistoryIndex] = transform.position;
        positionHistoryIndex = (positionHistoryIndex + 1) % positionHistory.Length;
        if (positionHistoryCount < positionHistory.Length) positionHistoryCount++;
        Vector3 oldPos = positionHistoryCount >= positionHistory.Length
            ? positionHistory[positionHistoryIndex]
            : positionHistory[0];
        smoothedVelocity = transform.position - oldPos;
    
        if (!agent.farDummy)
        {
            if (shootScript.aiTrainingMode)
            {
                if (!shootScript.gameManager || shootScript.gameManager.visioning)
                    return;
                /*if (Vector3.Distance(transform.position, shootScript.gameManager.agentPos + Vector3.right * shootScript.world * 200) > 4)
                    transform.position = shootScript.gameManager.agentPos + Vector3.right * shootScript.world * 200 + (transform.position - shootScript.gameManager.agentPos - Vector3.right * shootScript.world * 200) * 4 / Vector3.Distance(transform.position, shootScript.gameManager.agentPos + Vector3.right * shootScript.world * 200);*/
                if (transform.position.z < 0)
                    transform.position = new Vector3(transform.position.x, transform.position.y, 0);
                if (transform.position.z > 30)
                    transform.position = new Vector3(transform.position.x, transform.position.y, 30);
                if (transform.position.x < 0 + shootScript.world * 200)
                    transform.position = new Vector3(0 + shootScript.world * 200, transform.position.y, transform.position.z);
                if (transform.position.x > 30 + shootScript.world * 200)
                    transform.position = new Vector3(30 + shootScript.world * 200, transform.position.y, transform.position.z);
    
                // Circle lock boundary enforcement
                if (agent.circleLocked)
                {
                    Vector2 pos2D = new Vector2(transform.position.x, transform.position.z);
                    Vector2 center2D = new Vector2(agent.circleCenter.x, agent.circleCenter.z);
                    float dist = Vector2.Distance(pos2D, center2D);
                    if (dist > agent.circleRadius)
                    {
                        Vector2 dir = (pos2D - center2D).normalized;
                        Vector2 clamped2D = center2D + dir * agent.circleRadius;
                        transform.position = new Vector3(clamped2D.x, transform.position.y, clamped2D.y);
                    }
                }
            }
            else
            {
                if (transform.position.z < 0)
                    transform.position = new Vector3(transform.position.x, transform.position.y, 0);
                if (transform.position.z > 32)
                    transform.position = new Vector3(transform.position.x, transform.position.y, 32);
                if (transform.position.x < 0)
                    transform.position = new Vector3(0, transform.position.y, transform.position.z);
                if (transform.position.x > 20)
                    transform.position = new Vector3(20, transform.position.y, transform.position.z);
            }
        }
    }

    private void DoAI()
    {
        if (cam == null)
        {
            cam = GameObject.FindWithTag("camera").GetComponent<Camera>();
            cam.gameObject.GetComponent<cameraScript>().target = transform;
            if (cam.gameObject.GetComponent<cameraScript>().target == null && shootScript.world == 0 && shootScript.team == 0)
            {
                cam.gameObject.GetComponent<cameraScript>().target = transform;
            }
        }
        if (shootScript.dashTick < 1)
        {
            if (shootScript.isShooting)
            {
                transform.eulerAngles = new Vector3(transform.eulerAngles.x, shootScript.AIDir, transform.eulerAngles.z);
            }
            else if (move.magnitude != 0)
            {
                //transform.eulerAngles = new Vector3(0, getDir(), 0);
            }
            else if (move.magnitude == 0)
            {
                if (shootScript.team == 1)
                    transform.eulerAngles = new Vector3(0, getDir(), 0);
            }
            move = new Vector2(horizontal, vertical).normalized * spd;
            if (shootScript.effects.Contains(1))
            {
                move *= 0.5f;
            }
            if (shootScript.type == 1 && shootScript.firstStarPower)
                move *= 1.13f;
            moving = move.magnitude != 0;
            anim.SetBool("move", moving);
            if (!isAI)
            {
                if (Input.GetKeyDown(KeyCode.F))
                {
                    anim.SetBool("emoting", true);
                }
            }
        }
        else
        {
            transform.eulerAngles = new Vector3(0, shootScript.dashDir + (((shootScript.team == 1) && !moving) ? 180 : 0), 0);
            move = Vector2.zero;
        }

/*        if (alesiMode)
        {
            modelMat.color = new Color(modelMat.color.r, modelMat.color.g, modelMat.color.b, 0);
            shootScript.superIcon.color = Color.clear;
        }
        else
        {
            shootScript.superIcon.color = Color.white;
        }*/
    }
    private void DoLocal()
    {
        horizontal = Input.GetAxis("Horizontal");
        vertical = Input.GetAxis("Vertical");
        if (cam == null)
        {
            cam = GameObject.FindWithTag("camera").GetComponent<Camera>();
            cam.gameObject.GetComponent<cameraScript>().target = transform;
        }
        if (shootScript.dashTick < 1)
        {
            if (shootScript.isShooting)
            {
                transform.LookAt(shootScript.pointAt);
                if (shootScript.team == 1)
                    transform.eulerAngles = new Vector3(transform.eulerAngles.x, transform.eulerAngles.y + 180, transform.eulerAngles.z);
            }
            else if (move.magnitude != 0)
            {
                transform.eulerAngles = new Vector3(0, getDir(), 0);
            }
            else if (move.magnitude == 0)
            {
                if (shootScript.team == 1)
                    transform.eulerAngles = new Vector3(0, getDir(), 0);
            }
            move = new Vector2(horizontal, vertical).normalized * spd;
            if (shootScript.effects.Contains(1))
            {
                move *= 0.5f;
            }
            if (shootScript.type == 1 && shootScript.firstStarPower)
                move *= 1.13f;
            moving = move.magnitude != 0;
            anim.SetBool("move", moving);
            if (Input.GetKeyDown(KeyCode.F))
            {
                anim.SetBool("emoting", true);
            }
        } else
        {
            transform.eulerAngles = new Vector3(0, shootScript.dashDir + (((shootScript.team == 1) && !moving) ? 180 : 0), 0);
            move = Vector2.zero;
        }

        if (alesiMode)
        {
            modelMat.color = new Color(modelMat.color.r, modelMat.color.g, modelMat.color.b, 0);
            shootScript.superIcon.color = Color.clear;
        }
        else
        {
            shootScript.superIcon.color = Color.white;
        }
    }

    public void SetTransparency(float t)
    {
 
        circle.material.color = new Color(myColor.r, myColor.g, myColor.b, t * 0.6f);
        //modelMat.color = new Color(modelMat.color.r, modelMat.color.g, modelMat.color.b, t);
        foreach (SkinnedMeshRenderer s in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            s.material.color = new Color(s.material.color.r, s.material.color.g, s.material.color.b, t);
        }
    }

    public void startEmote()
    {
        weaponModel.SetActive(false);
    }

    public void endEmote()
    {
        anim.SetBool("emoting", false);
        weaponModel.SetActive(true);
    }

    private void OnTriggerStay(Collider other)
    {
        if (!inGrass && other.gameObject.CompareTag("grass"))
            inGrass = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject.CompareTag("grass"))
            inGrass = false;
    }

    public float getDir()
    {
        float toDir;
        if (moving)
        {
            lastMoveDir = transform.eulerAngles.y;
        }
        if (Input.GetAxis("Horizontal") > 0)
        {
            if (Input.GetAxis("Vertical") > 0)
            {
                toDir = 45;
            }
            else if (Input.GetAxis("Vertical") < 0)
            {
                toDir = 135;
            }
            else
                toDir = 90;
        }
        else if (Input.GetAxis("Horizontal") < 0)
        {
            if (Input.GetAxis("Vertical") > 0)
            {
                toDir = -45;
            }
            else if (Input.GetAxis("Vertical") < 0)
            {
                toDir = -135;
            }
            else
                toDir = -90;
        }
        else if (Input.GetAxis("Vertical") > 0)
        {
            toDir = 0;
        }
        else if (Input.GetAxis("Vertical") < 0)
        {
            toDir = 180;
        }
        else if (wasMoving != moving)
        {
            lastMoveDir = transform.eulerAngles.y;
            toDir = lastMoveDir;
        }
        else
        {
            if (moving)
                toDir = transform.eulerAngles.y;
            else
                toDir = lastMoveDir;
        }
        if (shootScript.dashTick > 0)
        {
            toDir = lastMoveDir;
        }
        if (shootScript.team == 1)
        {
            toDir *= -1;
            toDir = 180 - toDir;
        }
        if (wasMoving != moving && wasMoving == true)
        {
            toDir *= -1;
            toDir = 180 - toDir;
        }
        if (shootScript.dashTick > 0)
        {
            toDir = shootScript.dashDir;
            if (!moving)
            {
                //toDir += 180;
            }
        }
        wasMoving = moving;
        return toDir;
    }
#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;
        if (velocity == Vector3.zero) return;

        // Arrow parameters
        float arrowLength = 4f;
        Vector3 start = transform.position + Vector3.up * 1.5f; // slightly above player
        Vector3 dir = velocity.normalized;
        Vector3 end = start + dir * arrowLength;

        // Arrow color
        Gizmos.color = Color.cyan;

        // Draw main shaft
        Gizmos.DrawRay(start, dir * arrowLength);

        // Draw arrowhead
        Vector3 right = Quaternion.LookRotation(dir) * Quaternion.Euler(0, 150, 0) * Vector3.forward;
        Vector3 left = Quaternion.LookRotation(dir) * Quaternion.Euler(0, -150, 0) * Vector3.forward;
        Gizmos.DrawRay(end, right * 0.5f);
        Gizmos.DrawRay(end, left * 0.5f);
    }
#endif

}
