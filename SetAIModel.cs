using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Barracuda;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using UnityEngine;

[CLSCompliant(false)]
public class SetAIModel : Agent
{
    public override void Initialize()
    {
        var shoot = GetComponent<shootScript>();
        var behaviorParameters = GetComponent<BehaviorParameters>();
        if (shoot.team == 0)
        {
            behaviorParameters.Model = null;
        } else
        {
            behaviorParameters.Model = Resources.Load<NNModel>("shusshybaka/is15yea");
        }
    }
}