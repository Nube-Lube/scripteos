using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CLSCompliant(false)]
public class MakeUI : MonoBehaviour
{
    public GameObject canvas;
    public GameObject brawler;
    public int gadget, starPower, type, gear1, gear2, team, mode;
    void Start()
    {
        Instantiate(canvas);
        Instantiate(brawler);
    }
}
