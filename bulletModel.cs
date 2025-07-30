using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class bulletModel : MonoBehaviour
{
    private void OnTriggerStay(Collider other)
    {
        //GetComponentInParent<bulletScript>().bulletCollision(other);
    }
}
