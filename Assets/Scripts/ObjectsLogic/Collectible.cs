using UnityEngine;
using UnityEngine.UIElements;

public class Collectible : MonoBehaviour
{
    [SerializeField] private float rotationSpeed = 180f;


    // Update is called once per frame
    void Update()
    {
        transform.Rotate(0f, rotationSpeed * Time.deltaTime, 0f, Space.World);
    }


}
