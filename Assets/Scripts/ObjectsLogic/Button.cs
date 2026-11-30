using UnityEngine;

public class Button : MonoBehaviour
{
    MeshRenderer mesh;
    Material myMat;
    private void Start()
    {
        mesh = GetComponentInChildren<MeshRenderer>();
        myMat = mesh.material;

    }
    private void OnTriggerEnter(Collider other)
    {
        Debug.Log("WHO TZOUCHED ME");
        if (other.tag == "Player")
        {
            myMat.color = Color.green;
            Debug.Log("Button Pressed");
        }
    }
}
