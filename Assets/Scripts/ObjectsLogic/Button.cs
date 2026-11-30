using System.Collections;
using Unity.VisualScripting;
using UnityEngine;

public class Button : MonoBehaviour
{
    MeshRenderer mesh;
    Material myMat;
    LineRenderer line;
    ButtonDoor door;

    private float buttonTime = 0f;
    public bool isPressed = false;
    private void Start()
    {
        mesh = GetComponentInChildren<MeshRenderer>();
        line = GetComponentInChildren<LineRenderer>();
        myMat = mesh.material;
        door = GetComponentInParent<ButtonDoor>();

        buttonTime = door.timer;
    }
    private void OnTriggerEnter(Collider other)
    {
        
        if (other.tag == "Player")
        {
            myMat.color = Color.green;
            line.material.color = Color.green;
            isPressed = true;
            door.CheckButtons();
            StartCoroutine(Timer());
        }
    }


    IEnumerator Timer()
    {
        yield return new WaitForSeconds(buttonTime);

        myMat.color = Color.red;
        line.material.color = Color.red;
        isPressed = false;
    }
    
}
