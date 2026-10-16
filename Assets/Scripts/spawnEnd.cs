using System.Collections;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

public class spawnEnd : MonoBehaviour
{
    [SerializeField] private GameObject goal;
    Camera cam;
    CinemachineCamera cineCam;

    private Transform firstPersonCamera;
    
    private bool isCamSpawned = false;
    
    private void Start()
    {

        StartCoroutine(spawnWithCam());
    }

    IEnumerator spawnWithCam()
    {
        while (!isCamSpawned)
        {
            cineCam = FindAnyObjectByType<CinemachineCamera>();
            if (cineCam != null)
            {
                isCamSpawned = true;
            }
            yield return null;
        }

        yield return new WaitForSeconds(2f);
        if (GameObject.FindGameObjectWithTag("Finish") == null)
        {
            
            GameObject realGoal = Instantiate(goal, this.transform.position, this.transform.rotation);

            LevelComplete lvlComplete = FindAnyObjectByType<LevelComplete>();

            lvlComplete.camera = cineCam;
            
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            Debug.Log(player.name);
            yield return new WaitForSeconds(0.5f); 
            foreach (Transform child in player.transform)
            {
                if (child.name == "CameraPos")
                {
                    lvlComplete.firstPersonPosition = child;
                }

                if (child.name == "Player")
                {
                    foreach (Transform c in child.transform)
                    {
                        if (c.name == "CameraPos")
                        {
                            lvlComplete.firstPersonPosition = c;
                        }
                    }
                }
            }

            lvlComplete.spawnpoint = this.transform;
        }

        yield return null;
    }
    
}