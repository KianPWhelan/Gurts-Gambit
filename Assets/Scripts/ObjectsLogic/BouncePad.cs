using Unity.VisualScripting;
using UnityEngine;

public class BouncePad : MonoBehaviour
{
    [SerializeField] private float bounceHeight = 25f;
    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;

    private void OnTriggerEnter(Collider other)
    {
        if (other.tag != "Player") return;

        PlayerMovement pm = other.GetComponentInParent<PlayerMovement>();
        if (pm != null) pm.RefreshAerialMovesFromBouncePad();

        Rigidbody rb = other.GetComponentInParent<Rigidbody>();

        float bounceForce = Mathf.Sqrt(2f * -Physics.gravity.y * bounceHeight);

        rb.linearVelocity = transform.up * bounceForce;

        AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
    }

}
