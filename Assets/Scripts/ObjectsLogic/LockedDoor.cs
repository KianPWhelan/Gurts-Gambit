using Unity.VisualScripting;
using UnityEngine;

public class LockedDoor : MonoBehaviour
{
    [SerializeField] GameObject[] keysRequired;



    private void OnTriggerEnter(Collider other)
    {
        int count = 0;
        if (other.tag == "Player")
        {

            for (int i = 0; i < keysRequired.Length; i++) 
            {
                if (keysRequired[i] == null) 
                {
                    count++;
                }
                   
            }
        }
        if (count >= keysRequired.Length)
            Destroy(gameObject);
    }
}
