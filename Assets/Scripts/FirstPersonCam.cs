using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class PlayerCam : MonoBehaviour
{

    public float sensX;
    public float sensY;

    public Transform orientation;
    public Transform cameraPos;

    private float xRot;
    private float yRot;

    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // Update is called once per frame
    void Update()
    {
        float mouseX = Input.GetAxis("Mouse X")* Time.deltaTime*sensX;
        float mouseY = Input.GetAxis("Mouse Y") * Time.deltaTime * sensY;
        xRot -= mouseY;
        yRot += mouseX;
        
        xRot = Mathf.Clamp(xRot, -90f, 90f);
        
        transform.localRotation = Quaternion.Euler(xRot, yRot, 0);
        orientation.localRotation = Quaternion.Euler(0, yRot, 0);
        transform.position = cameraPos.position;    
    }
}
