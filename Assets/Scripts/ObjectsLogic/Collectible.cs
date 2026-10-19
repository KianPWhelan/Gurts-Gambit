using UnityEngine;
using UnityEngine.UIElements;

public class Collectible : MonoBehaviour
{
    [SerializeField] private float rotationSpeed = 180f;
    [SerializeField] private int scoreValue = 25;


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
            Destroy(gameObject);
        }
    }
}
