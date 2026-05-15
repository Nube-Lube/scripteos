using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class AmmoBar : MonoBehaviour
{
    public Transform target;
    public Camera cam;
    public Slider ammoSlider;
    private Slider cachedSlider;
    private shootScript cachedShootScript;
    
    // Start is called before the first frame update
    void Start()
    {
        ammoSlider = GetComponentInChildren<Slider>();
        cachedSlider = ammoSlider;
        cam = GameObject.FindWithTag("camera").GetComponent<Camera>();
        
        if (target != null)
        {
            cachedShootScript = target.GetComponent<shootScript>();
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (target != null)
        {
            transform.position = new Vector3((cam.WorldToScreenPoint(target.position) + Vector3.up * 70).x, (cam.WorldToScreenPoint(target.position) + Vector3.up * Screen.height / 14).y, 0);
            
            // Use cached references
            if (cachedShootScript == null)
            {
                cachedShootScript = target.GetComponent<shootScript>();
            }
            
            cachedSlider.gameObject.SetActive(!(cachedShootScript != null && cachedShootScript.dead));
        }
    }
}
