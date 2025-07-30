using Mirror;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AgentIdentity : NetworkBehaviour
{
    void Start()
    {
       GetComponent<TestAgent>().agentIdentity = this;
    }
}
