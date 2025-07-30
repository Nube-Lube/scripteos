using Mirror;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Transactions;
using UnityEngine;
using UnityEngine.UI;

[CLSCompliant(false)]
public class HotZoneScript : NetworkBehaviour
{
    [SyncVar]
    public int scoreBlue;
    [SyncVar]
    public int scoreRed;
    public float blueTimer, redTimer;
    public int myTeam;
    public Image friendlyZone, enemyZone;
    public GameManager gameManager;
    // Start is called before the first frame update
    void Start()
    {
        scoreBlue = scoreRed = 0;
        blueTimer = redTimer = 0;
        if (isClientOnly)
        {
            GetComponent<CapsuleCollider>().enabled = false;
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (gameManager == null)
        {
            gameManager = GameObject.FindWithTag("GameManager").GetComponent<GameManager>();
        }
        if (gameManager.makeUI == null || gameManager.mode == 1)
        {
            GetComponent<MeshRenderer>().enabled = false;
            GetComponent<SphereCollider>().enabled = false;
        }
        myTeam = gameManager.team;

        if (transform.position.x < 15)
        {
            if (myTeam == 1)
            {
                friendlyZone.fillAmount = scoreRed / 100.0f;
                enemyZone.fillAmount = scoreBlue / 100.0f;
                GetComponent<Light>().color = Color.Lerp(new Color(0.1765f, 0.30998f, 1), new Color(1, 0.1765f, 0.2f), (scoreBlue + 0.01f) / (scoreRed + 0.01f));
                GetComponent<Light>().intensity = Mathf.Pow(Mathf.Max(scoreRed + scoreBlue) / 100f, 3) * (float)(75 + (UnityEngine.Random.value - 0.5) * (scoreRed + scoreBlue) / 8);
                ParticleSystem.ColorOverLifetimeModule col = GetComponent<ParticleSystem>().colorOverLifetime;
                ParticleSystem.MainModule mainCol = GetComponent<ParticleSystem>().main;
                Gradient grad = new Gradient();
                grad.SetKeys(new GradientColorKey[] { new GradientColorKey(Color.Lerp(new Color(0.1765f, 0.30998f, 1), new Color(1, 0.1765f, 0.2f), (scoreBlue + 0.01f) / (scoreRed + 0.01f)), 0) }, new GradientAlphaKey[] { new GradientAlphaKey(0f, 0.0f), new GradientAlphaKey(1.0f, 0.2f), new GradientAlphaKey(1.0f, 0.7f), new GradientAlphaKey(0.0f, 1.0f) });
                mainCol.startColor = Color.Lerp(new Color(1, 1, 1, 0), Color.Lerp(new Color(0.1765f, 0.30998f, 1), new Color(1, 0.1765f, 0.2f), (scoreBlue + 0.01f) / (scoreRed + 0.01f)), Mathf.Max(scoreRed, scoreBlue) / 200f);
                col.color = grad;
                if (gameManager.mode == 0 && !gameManager.cam.GetComponent<cameraScript>().aiTrainingMode)
                {
                    gameManager.friendlyBountyText.text = scoreRed + "%";
                    gameManager.enemyBountyText.text = scoreBlue + "%";
                }
            }
            else
            {
                friendlyZone.fillAmount = scoreBlue / 100.0f;
                enemyZone.fillAmount = scoreRed / 100.0f;
                GetComponent<Light>().color = Color.Lerp(new Color(0.1765f, 0.30998f, 1), new Color(1, 0.1765f, 0.2f), (scoreRed + 0.01f) / (scoreBlue + 0.01f));
                GetComponent<Light>().intensity = Mathf.Pow(Mathf.Max(scoreRed + scoreBlue) / 100f, 3) * (float)(75 + (UnityEngine.Random.value - 0.5) * (scoreRed + scoreBlue) / 8);
                ParticleSystem.ColorOverLifetimeModule col = GetComponent<ParticleSystem>().colorOverLifetime;
                ParticleSystem.MainModule mainCol = GetComponent<ParticleSystem>().main;
                Gradient grad = new Gradient();
                grad.SetKeys(new GradientColorKey[] { new GradientColorKey(Color.Lerp(new Color(0.1765f, 0.30998f, 1), new Color(1, 0.1765f, 0.2f), (scoreRed + 0.01f) / (scoreBlue + 0.01f)), 0) }, new GradientAlphaKey[] { new GradientAlphaKey(0f, 0.0f), new GradientAlphaKey(1.0f, 0.2f), new GradientAlphaKey(1.0f, 0.7f), new GradientAlphaKey(0.0f, 1.0f) });
                mainCol.startColor = Color.Lerp(new Color(1, 1, 1, 0), Color.Lerp(new Color(0.1765f, 0.30998f, 1), new Color(1, 0.1765f, 0.2f), (scoreRed + 0.01f) / (scoreBlue + 0.01f)), Mathf.Max(scoreRed, scoreBlue) / 200f);
                col.color = grad;
                if (gameManager.mode == 0 && !gameManager.cam.GetComponent<cameraScript>().aiTrainingMode)
                {
                    gameManager.friendlyBountyText.text = scoreBlue + "%";
                    gameManager.enemyBountyText.text = scoreRed + "%";
                }
            }
        }
    }

    [Server]
    private void OnTriggerStay(Collider other)
    {
        if (other.gameObject.CompareTag("player"))
        {
/*            if (other.GetComponent<shootScript>().isAI)
                other.GetComponent<TestAgent>().AddReward(0.1f);*/
            if (other.gameObject.GetComponent<shootScript>().team == 0 && Time.time > blueTimer)
            {
                myTeam = gameManager.team;
                scoreBlue++;
                blueTimer = Time.time + 0.6f;
                if (scoreBlue > 99)
                    gameManager.winBlue();
            } 
            else if (other.gameObject.GetComponent<shootScript>().team == 1 && Time.time > redTimer)
            {
                myTeam = gameManager.team;
                scoreRed++;
                redTimer = Time.time + 0.6f;
                if (scoreRed > 99) 
                    gameManager.winRed();
            }
        }
    }
}
