using UnityEngine;

public class ButtonDoor : MonoBehaviour
{
    [SerializeField] private GameObject door;
    public float timer = 10f;
    MeshRenderer doorMesh;
    MeshCollider doorCollider;
    private int buttonCount = 0;
    public bool isOpen = false;
    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;
    private void Start()
    {
        doorMesh = door.GetComponent<MeshRenderer>();
        doorCollider = door.GetComponent<MeshCollider>();
        buttonCount = GetComponentsInChildren<Button>().Length;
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
            AudioSource.PlayClipAtPoint(clip, transform.position, volume);
        }
        else
        {
            doorMesh.enabled = true;
            doorCollider.enabled = true;
            if (isOpen) 
            {
                AudioSource.PlayClipAtPoint(clip, transform.position, volume);
            }   
            isOpen = false;
            
        }
    } 
}
