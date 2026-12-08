using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

public class Collectible : MonoBehaviour
{
    [SerializeField] private float rotationSpeed = 180f;
    [SerializeField] private int scoreValue = 25;
    [SerializeField][Range(0f, 1f)] public float volume = 1f;
    [SerializeField] private AudioClip clip;


    // Update is called once per frame
    void Update()
    {
        transform.Rotate(0f, rotationSpeed * Time.deltaTime, 0f, Space.World);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.tag == "Player")
        {
            GameManager.instance.Score += scoreValue;
            GameManager.instance.CollectiblesFound++;
            GameManager.instance.collectiblesFoundTotal++;

            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);

            Destroy(gameObject);
        }
    }
}
