using UnityEngine;
using UnityEngine.Audio;

public class ButtonDoorRelay : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (other.tag == "Player")
        {
            GetComponentInParent<AudioSource>().Stop();
        }
    }
}
