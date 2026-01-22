using Mirror;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CLSCompliant(false)]
public class AgentIdentity : NetworkBehaviour
{
    public uint id;
    void Start()
    {
        id = netId;
       GetComponent<TestAgent>().agentIdentity = this;
    }
}
