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
            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
            door.CheckButtons();
            door.StartTimer();
        }
    }


    public void Reset()
    {
        myMat.color = Color.red;
        wireMesh.material.color = Color.red;
        isPressed = false;
        AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
    }
    
}
