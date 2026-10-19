using UnityEngine;

public class KeyPickup : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if(other.tag == "Player")
        {
            Debug.Log("Key Picked up");
            GameManager.instance.Score += 10;
            Destroy(gameObject);
        }
    }
}
