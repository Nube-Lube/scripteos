using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class HealthBar : MonoBehaviour
{
    public Transform target;
    public Camera cam;
    public Slider healthSlider;
    public TMP_Text text;
    // Start is called before the first frame update
    void Start()
    {
        healthSlider = GetComponentInChildren<Slider>();
        text = GetComponentInChildren<TMP_Text>();
        cam = GameObject.FindWithTag("camera").GetComponent<Camera>();
    }

    // Update is called once per frame
    void Update()
    {
        if (target != null)
        {
            transform.position = new Vector3((cam.WorldToScreenPoint(target.position) + Vector3.up * 70).x, (cam.WorldToScreenPoint(target.position) + Vector3.up * Screen.height / 14).y, 0);
        }
        GetComponentInChildren<Slider>(true).gameObject.SetActive(!(target.GetComponent<shootScript>() != null && target.GetComponent<shootScript>().dead));
    }
}
