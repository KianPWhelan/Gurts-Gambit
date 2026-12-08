using System.Collections;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.ProBuilder.Shapes;

public class ButtonDoor : MonoBehaviour
{
    [SerializeField] private GameObject door;
    public float timer = 10f;
    MeshRenderer doorMesh;
    MeshCollider doorCollider;
    public AudioSource audioSource;
    private int buttonCount = 0;
    private bool timerRunning = false;
    public bool isOpen = false;
    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;
    private void Start()
    {
        doorMesh = door.GetComponent<MeshRenderer>();
        doorCollider = door.GetComponent<MeshCollider>();
        buttonCount = GetComponentsInChildren<Button>().Length;
        audioSource = GetComponent<AudioSource>();
    }

    public void CheckButtons()
    {
        int counter = 0;
        foreach (Button button in GetComponentsInChildren<Button>())
        {
            if (button.isPressed)
            {
                counter++;
            }
        }

        if (counter >= buttonCount)
        {
            doorMesh.enabled = false;
            doorCollider.enabled = false;
            isOpen = true;
            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
        }
    }

    public void StartTimer()
    {
        if (!timerRunning)
        {
            StartCoroutine(Timer());
        }
    }
    IEnumerator Timer()
    {
        audioSource.Play();
        timerRunning = true;
        yield return new WaitForSeconds(timer);
        audioSource.Stop();
        foreach (Button button in GetComponentsInChildren<Button>())
        {
            button.Reset();
        }
        doorMesh.enabled = true;
        doorCollider.enabled = true;
        if (isOpen)
        {
            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
        }
        isOpen = false;
        timerRunning = false;
    }
  
}
