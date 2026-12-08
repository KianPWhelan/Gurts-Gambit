using UnityEngine;
using UnityEngine.SceneManagement;

public class InputsUI : MonoBehaviour
{
    [SerializeField] private GameObject pauseMenu;
    [Header("Settings (optional)")]
    [Tooltip("The SettingsPanel inside the pause canvas. If it has a SlidePanel it slides; otherwise it is shown/hidden.")]
    [SerializeField] private GameObject settingsPanel;
    bool isPaused = false;
    public bool canPause = true;
    bool settingsOpen = false;
    SlidePanel slidePanel;
    SettingsMenuUI settingsUI;

    public Canvas winScreen;
    public Canvas loseScreen;

    void Start()
    {
        if (settingsPanel == null) return;
        slidePanel = settingsPanel.GetComponent<SlidePanel>();
        settingsUI = settingsPanel.GetComponentInChildren<SettingsMenuUI>(true);
        if (settingsUI != null) settingsUI.CloseRequested += CloseSettings;
        if (slidePanel == null) settingsPanel.SetActive(false);

        winScreen.enabled = false;
        loseScreen.enabled = false;
    }

    void OnDestroy()
    {
        if (settingsUI != null) settingsUI.CloseRequested -= CloseSettings;
    }

    void Update()
    {
        Inputs();
    }

    private void Inputs()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (!isPaused && canPause && pauseMenu != null) 
            {
                PauseGame();
            }
            else if (settingsOpen)
            {
                // First Esc backs out of settings, second Esc resumes.
                CloseSettings();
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
        CloseSettings(true);
        pauseMenu.SetActive(false);
        Time.timeScale = 1f;
        isPaused = false;

     
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
     }
    public void RestartGame()
    {
        GameManager.instance.ResetGameManager();
        if (LoadingScreenManager.Instance)
        {
            LoadingScreenManager.Instance.LoadScene("Main");
        }
        else
        {
            SceneManager.LoadScene("Main");
        }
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

    public void EndlessMode()
    {
        GameManager.instance.endlessMode = true;
        if (LoadingScreenManager.Instance)
        {
            LoadingScreenManager.Instance.LoadScene("Main");
        }
        else
        {
            SceneManager.LoadScene("Main");
        }

    }
    /// <summary>Hook for the pause menu's Settings button.</summary>
    public void OpenSettings()
    {
        if (settingsPanel == null || settingsOpen) return;
        settingsOpen = true;

        if (slidePanel != null) slidePanel.Show();
        else settingsPanel.SetActive(true);

        if (settingsUI != null) settingsUI.Refresh();
    }

    /// <summary>Closes the settings panel (Close button, Esc and Resume all go through here).</summary>
    public void CloseSettings() => CloseSettings(false);

    private void CloseSettings(bool instant)
    {
        if (settingsPanel == null || !settingsOpen) return;
        settingsOpen = false;

        if (slidePanel != null)
        {
            if (instant) slidePanel.ResetInstant(); else slidePanel.Hide();
        }
        else
        {
            settingsPanel.SetActive(false);
        }
    }
}
