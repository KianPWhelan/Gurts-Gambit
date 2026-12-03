using UnityEngine;

// public class PauseManager : MonoBehaviour
// {
//     public GameObject CanvasPause;

//     private bool isPaused = false;

//     public void Start()
//     {
//         CanvasPause.SetActive(false);
//     }

//     public void Update()
//     {
//         if (Input.GetKeyDown(KeyCode.Escape))
//         {
//             if (isPaused)
//             {
//                 ResumeGame();
//             }
//             else
//             {
//                 PauseGame();
//             }
//         }
//     }

//     public void PauseGame()
//     {
//         CanvasPause.setActive(true);
//         Time.timescale = 0f;
//         isPaused = true;

//         // Show the cursor.
//         Cursor.lockState = CursorLockMode.None;
//         Cursor.visible = true;
//     }

//     public void ResumeGame()
//     {
//         CanvasPause.setActive(false);
//         Time.timescale = 1f;
//         isPaused = false;

//         // Show the cursor.
//         Cursor.lockState = CursorLockMode.Locked;
//         Cursor.visible = false;
//     }
// }
