using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using Mirror;
using System;

[CLSCompliant(false)]
public class cameraScript : MonoBehaviour
{
    public Transform target;
    private Vector3 move;
    public float shake;
    public float spd;
    public float dist;
    public bool aiTrainingMode;
    public int team;
    private Transform myCamera;
    // Start is called before the first frame update
    void Start()
    {
        if (aiTrainingMode)
        {
            GETOUT();
            GameObject.Find("NetworkManager").GetComponent<NetworkManager>().StartServer();
            foreach (GameObject g in GameObject.FindGameObjectsWithTag("player"))
            {
                if (g.name.Contains("AIPlayer"))
                {
                    g.GetComponent<movementScript>().enabled = true;
                    g.GetComponent<shootScript>().enabled = true;
                    g.GetComponent<TestAgent>().enabled = true;
                    g.GetComponent<shootScript>().aiTrainingMode = true;
                }
            }
            target = GameObject.Find("AIPlayer").transform;
        }
        else
        {
            foreach (GameObject g in GameObject.FindGameObjectsWithTag("player"))
            {
                if (g.name.Contains("AIPlayer"))
                {
                    g.GetComponent<movementScript>().enabled = false;
                    g.GetComponent<shootScript>().enabled = false;
                    g.GetComponent<TestAgent>().enabled = false;
                    g.tag = "Untagged";
                }
            }
        }
        move = Vector3.zero;
        transform.eulerAngles = Vector3.zero;
        myCamera = GetComponentInChildren<Camera>().GetComponent<Transform>();
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        shake *= -0.9f;
        if (target != null)
        {
            team = target.gameObject.GetComponent<shootScript>().team;
            if (!aiTrainingMode)
                move.x = 0;
            else 
            {
                move.x += (target.position.x - (transform.position.x + 10)) * spd;
            }
                move.y = 0;
            move *= 0.5f;
            move.z += (target.position.z - transform.position.z) * spd;
            if (team == 0)
            {
                myCamera.transform.localPosition = new Vector3(10, 27 * dist, -14 * dist);
                myCamera.transform.eulerAngles = new Vector3(60, 0, 0);
                myCamera.transform.localPosition += new Vector3(shake, 0, shake);
                if (false && transform.position.z < -2 * dist)
                    transform.position = new Vector3(0, 0, -2 * dist);
            }
            else if (team == 1)
            {
                myCamera.transform.localPosition = new Vector3(10, 27 * dist, 14 * dist);
                myCamera.transform.eulerAngles = new Vector3(60, 180, 0);
                myCamera.transform.localPosition += new Vector3(shake, 0, shake);
                if (transform.position.z > 34 * dist)
                    transform.position = new Vector3(0, 0, 34 * dist);
            }
            transform.position += move;
        }
    }
    public void GETOUT()
    {
        while (GameObject.FindWithTag("terrain") != null)
        {
            GameObject.FindWithTag("terrain").SetActive(false);
        }
        while (GameObject.Find("enemyObject") != null)
        {
            GameObject.Find("enemyObject").SetActive(false);
        }
        while (GameObject.Find("Terrain") != null)
        {
            GameObject.Find("Terrain").SetActive(false);
        }
        while (GameObject.Find(";lava") != null)
        {
            GameObject.Find(";lava").SetActive(false);
        }
    }
}
