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

    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;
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
            AudioSource.PlayClipAtPoint(clip, transform.position, volume);
            door.CheckButtons();

            StartCoroutine(Timer());
        }
    }


    IEnumerator Timer()
    {
        yield return new WaitForSeconds(buttonTime);
       
        myMat.color = Color.red;
        wireMesh.material.color = Color.red;
        isPressed = false;
        AudioSource.PlayClipAtPoint(clip, transform.position, volume);
        door.CheckButtons();
     
        
    }
    
}
