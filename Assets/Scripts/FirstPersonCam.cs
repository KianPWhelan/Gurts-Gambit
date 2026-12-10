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
        Vector2 mouseDelta = GameInput.ReadMouseDelta();
        Vector2 stickDelta = GameInput.ReadLookStick();

        float sensMultiplier = SettingsMenu.CameraSensitivity;
        float mouseX = mouseDelta.x * 0.1f * Time.deltaTime * sensX * sensMultiplier;
        float mouseY = mouseDelta.y * 0.1f * Time.deltaTime * sensY * sensMultiplier;
        float stickX = stickDelta.x * (sensX * 0.45f) * sensMultiplier * Time.deltaTime;
        float stickY = stickDelta.y * (sensY * 0.35f) * sensMultiplier * Time.deltaTime;

        xRot -= mouseY + stickY;
        yRot += mouseX + stickX;
        
        xRot = Mathf.Clamp(xRot, -90f, 90f);
        
        transform.localRotation = Quaternion.Euler(xRot, yRot, 0);
        orientation.localRotation = Quaternion.Euler(0, yRot, 0);
        transform.position = cameraPos.position;    
    }
}
