using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class playerExplosionParticle : MonoBehaviour
{
    public Animation anim;
    public Vector3 pos;
    // Start is called before the first frame update
    void Start()
    {
        transform.position = pos + new Vector3(0, 0.5f, 0);
        anim.Play();
        Invoke("kys", 1.5f);
    }

    public void kys()
    {
        Destroy(gameObject);
    }

    // Update is called once per frame
    void Update()
    {
        if (!anim.isPlaying)
            Destroy(gameObject);
    }
}
