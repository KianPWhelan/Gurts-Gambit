using UnityEngine;

public class Orientation : MonoBehaviour
{
    public Transform orientation;

    public Transform yo;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        yo.rotation = orientation.rotation;
    }
}
