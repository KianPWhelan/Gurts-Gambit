using UnityEngine;
using UnityEngine.SceneManagement;

public class InputsUI : MonoBehaviour
{
    [SerializeField] private GameObject pauseMenu;
    bool isPaused = false;
    void Update()
    {
        Inputs();
    }

    private void Inputs()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (!isPaused) 
            {
                PauseGame();
            }
            else 
            {
                ResumeGame();
            }

            
        }
    }

    public void PauseGame()
  {
        pauseMenu.SetActive(true);
        Time.timeScale = 0f;
        isPaused = true;
        // Show the cursor.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void ResumeGame()
    {
        pauseMenu.SetActive(false);
        Time.timeScale = 1f;
        isPaused = false;

        // Show the cursor.
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
     }

    public void ReturnToMainMenu()
    {
        GameManager.instance.ResetGameManager();
        if (LoadingScreenManager.Instance)
        {
            LoadingScreenManager.Instance.LoadScene("MainMenu");
        }
        else 
        {
            SceneManager.LoadScene("MainMenu");
        } 
    }

    public void QuitGame()
    {
        Application.Quit();
    }

    public void OpenSettings()
    {
        
    }
}
