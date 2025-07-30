using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Mirror;
using Mirror.BouncyCastle.Asn1.Mozilla;
using TMPro;
using UnityEngine.UI;
using Mirror.SimpleWeb;
using System;

[CLSCompliant(false)]
public class LobbyController : MonoBehaviour
{
    public NetworkRoomManager manager;
    public NetworkManagerHUD hud;
    public NetworkRoomPlayer myPlayer;
    public TMP_InputField addressBar, portBar;
    public TMP_Text status, playersFound, wssText, LoreText, gamemodeText;
    public Image cancelImage, prawnReadyImage, gadgetButton, spButton, gadgetBuildButton, spBuildButton, gadSel1, gadSel2, spSel1, spSel2, gear1Button, gear2Button;
    public GameObject helpPanel, buildPanel, menuPlayer, spMenu, gadgetMenu, gearMenu, menuBrawlerModel, brawlerImage, brawlerImagePanel, selectBrawlerButton, gamemodePanel;
    public int playersFoundNum, playersReadyNum, gad, sp, gear1, gear2, brawler, newBrawlerType, lastGearChanged;
    public List<GameObject> brawlerModels;
    public List<Sprite> brawlerImages;
    public List<Sprite> gadImages;
    public List<Sprite> spImages;
    public List<Sprite> gearImages;
    public List<string> gadLore;
    public List<string> spLore;
    public List<string> gearLore;
    public List<string> gamemodes;

    // Start is called before the first frame update
    void Start()
    {
        newBrawlerType = brawler;
        GetComponent<Canvas>().worldCamera = Camera.main;
        manager = GameObject.FindWithTag("NetworkRoomManager").GetComponent<NetworkRoomManager>();
        hud = manager.GetComponent<NetworkManagerHUD>();
        addressBar = GameObject.FindWithTag("addressBar").GetComponent<TMP_InputField>();
        portBar = GameObject.FindWithTag("portBar").GetComponent<TMP_InputField>();
        status = GameObject.FindWithTag("statusText").GetComponent<TMP_Text>();
        cancelImage = GameObject.FindWithTag("cancelButton").GetComponent<Image>();
        prawnReadyImage = GameObject.FindWithTag("readyButton").GetComponent<Image>();
        wssText = GameObject.FindWithTag("wssButton").GetComponentInChildren<TMP_Text>();
        playersFound = GameObject.FindWithTag("playersFoundText").gameObject.GetComponent<TMP_Text>();
        helpPanel = GameObject.FindWithTag("helpPanel");
        menuPlayer = GameObject.FindWithTag("player");
        gadSel1 = GameObject.FindWithTag("GadgetSelect1").GetComponent<Image>();
        gadSel2 = GameObject.FindWithTag("GadgetSelect2").GetComponent<Image>();
        spSel1 = GameObject.FindWithTag("SPSelect1").GetComponent<Image>();
        spSel2 = GameObject.FindWithTag("SPSelect2").GetComponent<Image>();
        LoreText = GameObject.FindWithTag("LoreText").GetComponent<TMP_Text>();
        gamemodeText = GameObject.FindWithTag("GamemodeButton").GetComponentInChildren<TMP_Text>();
        gamemodePanel = GameObject.FindWithTag("GamemodePanel");
        //buildPanel = GameObject.FindWithTag("outerBuildPanel");
        menuBrawlerModel = Instantiate(brawlerModels[brawler], menuPlayer.transform);
        brawlerImagePanel = GameObject.FindWithTag("SelectBrawlerPanel");
        selectBrawlerButton = GameObject.FindWithTag("SelectBrawlerButton");
        brawlerImagePanel.SetActive(false);
        helpPanel.SetActive(false);
        buildPanel.SetActive(false);
        gamemodePanel.SetActive(false);
        spSel1.transform.parent.gameObject.SetActive(false);
        wssText.text = "Use Wss (OFF)";
        addressBar.text = "localhost";
        portBar.text = "7777";
    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Screen.fullScreen = !Screen.fullScreen;
        }
        if (myPlayer == null)
        {
            foreach (GameObject a in GameObject.FindGameObjectsWithTag("RoomPlayer"))
            {
                if (a.GetComponent<NetworkIdentity>().isLocalPlayer)
                {
                    myPlayer = a.GetComponent<NetworkRoomPlayer>();
                    myPlayer.CmdChangeReadyState(false);
                    cancelImage.color = new Color(0.63f, 0.63f, 0.63f);
                    prawnReadyImage.color = new Color(1, 0.868332f, 0);
                }
            }
        }

        doStatus();
    }

    public void openBrawlerMenu()
    {
        GameObject f;
        brawlerImagePanel.SetActive(true);
        menuBrawlerModel.SetActive(false);
        for (int i = 0; i < brawlerImages.Count; i++)
        {
            f = Instantiate(brawlerImage, brawlerImagePanel.transform);
            f.GetComponentInChildren<BrawlerImageScript>().gameObject.GetComponent<Image>().sprite = brawlerImages[i];
            f.GetComponentInChildren<BrawlerImageScript>().type = i;
            f.GetComponentInChildren<BrawlerImageScript>().manager = this;
            f.transform.position = new Vector3(140 + (i % 3) * 80, 180 - (i / 3) * 12, f.transform.position.z);
        }
    }

    public void closeBrawlerMenu()
    {
        menuBrawlerModel.SetActive(true);
        foreach (GameObject g in GameObject.FindGameObjectsWithTag("BrawlerImage"))
        {
            Destroy(g.transform.parent.gameObject);
        }
        if (brawler != newBrawlerType)
        {
            Destroy(menuBrawlerModel);
            menuBrawlerModel = Instantiate(brawlerModels[brawler], menuPlayer.transform);
            gadSel1.sprite = gadImages[brawler * 2];
            gadSel2.sprite = gadImages[brawler * 2 + 1];
            spSel1.sprite = spImages[brawler * 2];
            spSel2.sprite = spImages[brawler * 2 + 1];
            if (sp == 0)
                SelectSP1();
            else
                SelectSP2();
            if (gad == 0)
                SelectGad1();
            else
                SelectGad2();
            newBrawlerType = brawler;
        }
        brawlerImagePanel.SetActive(false);
    }
    private void doStatus()
    {
        GameObject[] found = GameObject.FindGameObjectsWithTag("RoomPlayer");
        playersFoundNum = found.Length;
        playersReadyNum = 0;
        foreach (GameObject a in found)
        {
            if (a.GetComponent<NetworkRoomPlayer>().readyToBegin)
                playersReadyNum++;
        }
        string textito = "Connection status: \n";
        string textois = "";
        if (NetworkServer.active && NetworkClient.active)
        {
            textito += $"Host running at {manager.networkAddress} using {Transport.active}";

        }
        else if (NetworkServer.active)
        {
            textito += $"Server running at {manager.networkAddress} using {Transport.active}";
        }
        else if (NetworkClient.isConnected)
        {
            textito += $"Client connected to {manager.networkAddress} using {Transport.active}";
        }
        if (NetworkClient.isConnected)
        {
            textois = $"Players found: {playersFoundNum}\n";
            textois += $"Players ready: {playersReadyNum}";
        }
        else
        {
            textois = "Not connected! Join an existing server on a client or host your own!";
        }
        status.text = textito;
        playersFound.text = textois;
    }

    public void ToggleHelp()
    {
        if (helpPanel.activeInHierarchy)
        {
            helpPanel.SetActive(false);
            menuBrawlerModel.SetActive(true);
        }
        else
        {
            helpPanel.SetActive(true);
            menuBrawlerModel.SetActive(false);
        }
    }

    public void SelectGad1()
    {
        gad = 0;
        manager.GetComponent<MakeUI>().gadget = 0;
        gadgetButton.sprite = gadImages[brawler * 2];
        gadgetBuildButton.sprite = gadImages[brawler * 2];
        LoreText.text = gadLore[brawler * 2];
    }

    public void SelectGad2()
    {
        gad = 1;
        manager.GetComponent<MakeUI>().gadget = 1;
        gadgetButton.sprite = gadImages[brawler * 2 + 1];
        gadgetBuildButton.sprite = gadImages[brawler * 2 + 1];
        LoreText.text = gadLore[brawler * 2 + 1];
    }
    public void SelectSP1()
    {
        sp = 0;
        manager.GetComponent<MakeUI>().starPower = 0;
        spButton.sprite = spImages[brawler * 2];
        spBuildButton.sprite = spImages[brawler * 2];
        LoreText.text = spLore[brawler * 2];
    }

    public void SelectSP2()
    {
        sp = 1;
        manager.GetComponent<MakeUI>().starPower = 1;
        spButton.sprite = spImages[brawler * 2 + 1];
        spBuildButton.sprite = spImages[brawler * 2 + 1];
        LoreText.text = spLore[brawler * 2 + 1];
    }

    public void SelectGear(int g)
    {
        if (lastGearChanged == 0)
        {
            if (gear2 == g)
                return;
            gear2 = g;
            manager.GetComponent<MakeUI>().gear2 = g;
            gear2Button.sprite = gearImages[g];
        }
        else
        {
            if (gear1 == g)
                return;
            gear1 = g;
            manager.GetComponent<MakeUI>().gear1 = g;
            gear1Button.sprite = gearImages[g];
        }
        LoreText.text = gearLore[brawler * 2 + g];
    }

    public void OpenGamemode()
    {
        gamemodePanel.SetActive(true);
    }

    public void SelectGamemode(int m)
    {
        manager.GetComponent<MakeUI>().mode = m;
        gamemodeText.text = "Gamemode: \n" + gamemodes[m];
        gamemodePanel.SetActive(false);
    }

    public void OpenBuild()
    {
        selectBrawlerButton.SetActive(false);
        menuPlayer.transform.position = new Vector3(165, 85, -83.5f);
        buildPanel.SetActive(true);
    }


    public void CloseBuild()
    {
        selectBrawlerButton.SetActive(true);
        menuPlayer.transform.position = new Vector3(194, 75, -83.5f);
        buildPanel.SetActive(false);
    }

    public void SPMenu()
    {
        gearMenu.SetActive(false);
        gadgetMenu.SetActive(false);
        spMenu.SetActive(true);
    }

    public void GadgetMenu()
    {
        gearMenu.SetActive(false);
        gadgetMenu.SetActive(true);
        spMenu.SetActive(false);
    }
    public void GearMenu()
    {
        gearMenu.SetActive(true);
        gadgetMenu.SetActive(false);
        spMenu.SetActive(false);
    }

    public void ToggleWss()
    {
        if ((manager.transport as SimpleWebTransport).clientUseWss)
        {
            (manager.transport as SimpleWebTransport).clientUseWss = false;
            wssText.text = "Use Wss (OFF)";
        }
        else
        {
            (manager.transport as SimpleWebTransport).clientUseWss = true;
            wssText.text = "Use Wss (ON)";
        }
    }
    public void updateAddress()
    {
        manager.networkAddress = addressBar.text;
    }

    public void updatePort()
    {
        if (Transport.active is PortTransport portTransport)
        {
            // use TryParse in case someone tries to enter non-numeric characters
            if (ushort.TryParse(portBar.text, out ushort port))
                portTransport.Port = port;
        }
    }
    public void ReadyUp()
    {
        if (!myPlayer.readyToBegin)
        {
            myPlayer.CmdChangeReadyState(true);
            cancelImage.color = new Color(1, 0.6084906f, 0.6084906f);
            prawnReadyImage.color = new Color(0.63f, 0.63f, 0.63f);
        }
    }

    public void Unready()
    {
        if (myPlayer.readyToBegin)
        {
            myPlayer.CmdChangeReadyState(false);
            cancelImage.color = new Color(0.63f, 0.63f, 0.63f);
            prawnReadyImage.color = new Color(1, 0.868332f, 0);
        }
    }
    public void ClientReady()
    {
        if (NetworkClient.isConnected && !NetworkClient.ready)
        {
            // client ready
            Debug.Log(NetworkClient.Ready());
            if (NetworkClient.localPlayer == null)
                NetworkClient.AddPlayer();
        }
    }

    public void HostStart()
    {
        if (!NetworkClient.active && !NetworkClient.isConnected && !NetworkServer.active)
            manager.StartHost();
    }

    public void ClientStart()
    {
        if (!NetworkClient.active && !NetworkClient.isConnected && !NetworkServer.active)
            manager.StartClient();
    }

    public void ServerStart()
    {
        if (!NetworkClient.active && !NetworkClient.isConnected && !NetworkServer.active)
            manager.StartServer();
    }

    public void Cancel()
    {
        if (NetworkClient.active && !NetworkClient.isConnected && !NetworkServer.active)
            manager.StopClient();
    }
    /*    private void OnGUI()
        {
            if (!NetworkClient.isConnected && !NetworkServer.active)
                StartButtons();
            else
                StatusLabels();

            if (NetworkClient.isConnected && !NetworkClient.ready)
            {
                if (clientReady)
                {
                    // client ready
                    NetworkClient.Ready();
                    if (NetworkClient.localPlayer == null)
                        NetworkClient.AddPlayer();
                }
            }
        }*/


    private void StartButtons()
    {
        if (!NetworkClient.active)
        {
#if UNITY_WEBGL
                // cant be a server in webgl build
                if (GUILayout.Button("Single Player"))
                {
                    NetworkServer.dontListen = true;
                    manager.StartHost();
                }
#else
            // Server + Client
#endif

            // Client + IP (+ PORT)
            GUILayout.BeginHorizontal();


            manager.networkAddress = GUILayout.TextField(manager.networkAddress);
            // only show a port field if we have a port transport
            // we can't have "IP:PORT" in the address field since this only
            // works for IPV4:PORT.
            // for IPV6:PORT it would be misleading since IPV6 contains ":":
            // 2001:0db8:0000:0000:0000:ff00:0042:8329
            if (Transport.active is PortTransport portTransport)
            {
                // use TryParse in case someone tries to enter non-numeric characters
                if (ushort.TryParse(GUILayout.TextField(portTransport.Port.ToString()), out ushort port))
                    portTransport.Port = port;
            }

            GUILayout.EndHorizontal();

            // Server Only
#if UNITY_WEBGL
                // cant be a server in webgl build
                GUILayout.Box("( WebGL cannot be server )");
#else

#endif
        }
        else
        {
            // Connecting
            GUILayout.Label($"Connecting to {manager.networkAddress}..");
            if (GUILayout.Button("Cancel Connection Attempt"))
                manager.StopClient();
        }
    }

    private void StatusLabels()
    {

    }
}