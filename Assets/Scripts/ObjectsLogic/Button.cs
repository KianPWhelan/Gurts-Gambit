using System.Collections;
using Unity.VisualScripting;
using UnityEngine;

public class Button : MonoBehaviour
{
    MeshRenderer mesh;
    MeshRenderer wireMesh;
    Material myMat;
    ButtonDoor door;

    private float buttonTime = 0f;
    public bool isPressed = false;
    private void Start()
    {
        mesh = GetComponentInChildren<MeshRenderer>();
        wireMesh = GetComponentInChildren<WireRouter>().GetComponent<MeshRenderer>();
        myMat = mesh.material;
        door = GetComponentInParent<ButtonDoor>();

        buttonTime = door.timer;
    }
    private void OnTriggerEnter(Collider other)
    {
        
        if (other.tag == "Player" && !isPressed)
        {
            myMat.color = Color.green;
            wireMesh.material.color = Color.green;
            isPressed = true;
            door.CheckButtons();

            StartCoroutine(Timer());
        }
    }


    IEnumerator Timer()
    {
        yield return new WaitForSeconds(buttonTime);
        if (!door.isOpen)
        {
            myMat.color = Color.red;
            wireMesh.material.color = Color.red;
            isPressed = false;
        }
        
    }
    
}
