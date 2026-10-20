using Unity.VisualScripting;
using UnityEngine;

public class BouncePad : MonoBehaviour
{
    [SerializeField] private float bounceHeight = 25f;

    private void OnTriggerEnter(Collider other)
    {
        if (other.tag != "Player") return;

        Rigidbody rb = other.GetComponentInParent<Rigidbody>();

        float bounceForce = Mathf.Sqrt(2f * -Physics.gravity.y * bounceHeight);

        rb.linearVelocity = transform.up * bounceForce;
    }

}
