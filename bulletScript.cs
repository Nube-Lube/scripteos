using Mirror;
using Mirror.BouncyCastle.Asn1.Mozilla;
using Mirror.BouncyCastle.Security;
using Mirror.Examples.Tanks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using Unity.VisualScripting;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static UnityEngine.UIElements.UxmlAttributeDescription;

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
    // Start is called before the first frame update
    void Start()
    {
        BulletList.bullets.Add(this);
        gameManager = GameObject.FindWithTag("GameManager").GetComponent<GameManager>();
        spd = speed / 5000f;
        life *= 3.5f;
        dmg = damage;
        if (myPlayer.name.Contains("AIPlayer") && UnityEngine.Random.value < 1f)
        {
            float rand = 0.7f + UnityEngine.Random.Range(0f, 0.6f);
            spd *= rand * 1.3f;
            life /= rand;
            transform.Rotate(0f, UnityEngine.Random.Range(-2, 2), 0f);
        }
        lifeTime = Time.time + life;
/*        foreach (GameObject player in GameObject.FindGameObjectsWithTag("player"))
        {
            if (player.GetComponent<shootScript>().team == playerNum)
            {
                myPlayer = player;
                myShoot = player.GetComponent<shootScript>();
                break;
            }
        }*/
        myShoot = myPlayer.GetComponent<shootScript>();
        if (!myPlayer.name.Contains("AIPlayer"))
            shoot = gameManager.myPlayer.GetComponent<shootScript>();
        if (myShoot.type == 1 && !myShoot.firstStarPower)
        {
            spd *= 1.11f;
        }
        velocity = transform.forward * spd;
        if (thrown)
        {
            model.GetComponent<BoxCollider>().enabled = false;
            velocity.y = life * 0.4f;
        }
        if (typ == 6)
            nextHit = Time.time + 1;
        Vector3 toEnemy = (myShoot.aiScript.GetEnemyPosition() - transform.position).normalized;
        float alignment = Vector3.Dot(transform.forward, toEnemy);
        //myShoot.aiScript.AddReward(alignment);
        //myShoot.aiScript.AddReward(1.0f * (alignment - 0.2f) * Mathf.Abs(Mathf.Pow(alignment - 0.2f, 5))/* * (1.4f - Vector3.Distance(transform.position, myShoot.aiScript.enemyAgent.transform.position) / 20f)*/);
/*        if (Physics.Raycast(transform.position + transform.forward * 2, transform.forward, out RaycastHit hit, 9))
        {
            if (Vector3.Distance(transform.position, hit.collider.transform.position) < 9 && hit.collider.gameObject.Equals(myShoot.aiScript.enemyAgent))
            {
                willHit = true;
            }
        }
        else
        {
            willHit = false;
        }*/

    }

    // Update is called once per frame
    void Update()
    {
        if (Time.time > lifeTime)
        {
/*            if (typ == 5 && model.GetComponent<BoxCollider>().size.x == 0.5f)
            {
                GameObject newy;
                newy = Instantiate(myShoot.projectile);
                newy.transform.rotation = transform.rotation;
                newy.transform.position = transform.position;
                newy.transform.eulerAngles += Vector3.zero;
                bulletScript bulScript = newy.GetComponent<bulletScript>();
                bulScript.playerNum = playerNum;
                bulScript.speed = gameManager.speed[6];
                bulScript.damage = gameManager.damage[6];
                bulScript.life = 2.9f;
                bulScript.typ = 6;

                bulScript.makeModel(gameManager.bulletModels[6]);
            }*/
            /*            if (myShoot.isAI)
                            myShoot.gameObject.GetComponent<TestAgent>().AddReward(-0.006f);*/
/*            if (willHit && myShoot.aiScript.enemyAgent != null)
            {
                myShoot.aiScript.enemyAgent.GetComponent<TestAgent>().SafeAddReward(0.01f); //strafe
            }*/
            Destroy();
        }
    }
    void FixedUpdate()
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
        //transform.position += velocity;

        Vector3 nextPos = transform.position + velocity;


        // get enemy reference
        enemy = myShoot.aiScript.enemyAgent;

        //enemy.GetComponent<TestAgent>()?.SafeAddReward(-0.001f / Vector3.Distance(transform.position, enemy.transform.position));
        //myShoot.aiScript.SafeAddReward(0.001f / Vector3.Distance(transform.position, enemy.transform.position));

        bool hitPlayer = false;
        Collider hitCol = null;
        if (enemy != null)
        {
            float dist = Vector3.Distance(transform.position, enemy.transform.position);
            if (dist <= 1.0f) //USE 0.9f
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
        //seeable = UnityEngine.Random.value < 0.1f;

    }

    public void bulletCollision(Collider other)
    {
        if (other.gameObject.CompareTag("map") && !thrown)
        {
            if (typ == 5 && model.GetComponent<BoxCollider>().size.x == 0.5f)
            {
                GameObject newy;
                newy = Instantiate(myShoot.projectile);
                newy.transform.rotation = transform.rotation;
                newy.transform.position = transform.position;
                newy.transform.eulerAngles += Vector3.zero;
                bulletScript bulScript = newy.GetComponent<bulletScript>();
                bulScript.playerNum = playerNum;
                bulScript.speed = gameManager.speed[6];
                bulScript.damage = gameManager.damage[6];
                bulScript.life = 2.9f;
                bulScript.typ = 6;

                bulScript.makeModel(gameManager.bulletModels[6]);
            }
            if (typ != 6)
                Destroy();
        }
        shootScript enemyScript;
        if (!(thrown && transform.position.y > 0))
        {
            enemyScript = other.GetComponent<shootScript>();
            if (other.gameObject.CompareTag("enemy") || other.gameObject.CompareTag("player") && enemyScript.team != playerNum)
            {
                if (myShoot.aiTrainingMode && Time.time > nextHit)
                {
                    nextHit = Time.time + 0.5f;
                    //myShoot.GetComponent<TestAgent>().SafeAddReward(0.1f);
                    //other.GetComponent<TestAgent>().SafeAddReward(-0.1f);
                    myShoot.hitSomeone = true;
                    enemyScript.lastHitter = myPlayer;
                    enemyScript.health -= 0 * (int)(dmg * (0.3 + UnityEngine.Random.value * 1f));
                    StartCoroutine(DelayedDestroy(0.5f));
                }
                if (false && Time.time > nextHit)
                {
                    if (other.name.Contains("AIPlayer"))
                    {
                        if (myShoot.aiTrainingMode)
                        {
                            //myShoot.GetComponent<TestAgent>().SafeAddReward(0.01f);
                            //other.GetComponent<TestAgent>().SafeAddReward(-0.01f);
                            myShoot.hitSomeone = true;
                        }
                        if (gameManager.myPlayer != null)
                        {
                            if (playerNum == gameManager.myPlayer.GetComponent<shootScript>().team)
                                shoot.SuperCharge(gameManager.supercharge[typ]);
                        }
                        if (isClient)
                        {
                            gameManager.CmdSetLastAttacker(other.gameObject, myPlayer);
                            gameManager.CmdDamage((uint)other.GetComponent<shootScript>().team, dmg);
                        }
                        else
                        {
                            enemyScript.lastHitter = myPlayer;
                            enemyScript.health -= dmg;
                        }
                        if (typ == 1 && myShoot.firstStarPower)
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
                            else if (enemyScript.gameObject.tag != "enemy" && enemyScript.team == gameManager.myPlayer.GetComponent<shootScript>().team && gameManager.myPlayer.GetComponent<shootScript>().team != 0)
                            {

                                if (typ == 1 && myShoot.firstStarPower)
                                {
                                    gameManager.CmdAddEffect(other.gameObject, 1, 100);
                                }
                                enemyScript.health -= dmg;
                            }
                        }
                    }

                    nextHit = Time.time + 0.5f;

                    if (typ == 5 && model.GetComponent<BoxCollider>().size.x == 0.5f)
                    {
                        GameObject newy;
                        newy = Instantiate(myShoot.projectile);
                        newy.transform.rotation = transform.rotation;
                        newy.transform.position = transform.position;
                        newy.transform.eulerAngles += Vector3.zero;
                        bulletScript bulScript = newy.GetComponent<bulletScript>();
                        bulScript.playerNum = playerNum;
                        bulScript.speed = gameManager.speed[6];
                        bulScript.damage = gameManager.damage[6];
                        bulScript.life = 2.9f;
                        bulScript.typ = 6;

                        bulScript.makeModel(gameManager.bulletModels[6]);
                    }
                    if (typ == 6)
                        nextHit += 0.5f;
                }
                if (typ != 6)
                    StartCoroutine(DelayedDestroy(0.5f));
            }
        }
    }

    private IEnumerator DelayedDestroy(float delay)
    {
        // Stop movement so the bullet stays in place visually
        velocity = Vector3.zero;
        yield return new WaitForSeconds(delay);
        Destroy();
    }

    public void Destroy()
    {
        model.SetActive(false);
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

    public void kms()
    {
        Destroy(gameObject);
    }

    public void makeModel(GameObject m)
    {
        model = Instantiate(m, transform);
    }
}
