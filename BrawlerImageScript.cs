using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BrawlerImageScript : MonoBehaviour
{
    // Start is called before the first frame update
    public int type;
    public LobbyController manager;
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void OnClick()
    {
        manager.brawler = type;
        manager.manager.gameObject.GetComponent<MakeUI>().type = type;
        manager.closeBrawlerMenu();
    }
}
