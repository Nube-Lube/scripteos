using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class modelScript : MonoBehaviour
{
    public movementScript movementScript;
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void startEmote()
    {
        movementScript.startEmote();
    }

    public void endEmote()
    {
        movementScript.endEmote();
    }
}
