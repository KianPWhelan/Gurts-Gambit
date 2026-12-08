using UnityEngine;

public class KeyPickup : MonoBehaviour
{
    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;

    public float height = 0.25f;   // how far up/down it moves
    public float speed = 2f;       // how fast it bobs
    public float spinSpeed = 90f; // degrees per second (set to 0 for no spin)

    Vector3 startPos;

    void Start()
    {
        startPos = transform.localPosition;
    }

    void Update()
    {
        float offset = Mathf.Sin(Time.time * speed) * height;
        transform.localPosition = startPos + Vector3.up * offset;
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
    }
    private void OnTriggerEnter(Collider other)
    {
        if(other.tag == "Player")
        {
            GameManager.instance.Score += 10;
            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
            Destroy(gameObject);
        }
    }
}
