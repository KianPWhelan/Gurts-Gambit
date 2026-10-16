using UnityEditor;
using UnityEngine;

public class SpawnPlayerIfNone : MonoBehaviour
{
    [SerializeField] private GameObject player;
    [SerializeField] private GameObject goal;
    void Start()
    {
        if (GameObject.FindGameObjectWithTag("Player") == null)
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
            Instantiate(player, this.transform.position, this.transform.rotation);

            foreach (Transform child in player.transform.parent)
            {
                child.transform.parent = null;
            } 
        }
    }
}
