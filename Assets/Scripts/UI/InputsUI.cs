using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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
    bool winScreenWasEnabled = false;
    bool loseScreenWasEnabled = false;
    DevicePromptBar pausePromptBar;
    DevicePromptBar winPromptBar;
    DevicePromptBar losePromptBar;

    public Canvas winScreen;
    public Canvas loseScreen;

    void Start()
    {
        if (pauseMenu != null)
        {
            UIControllerNavigation.EnsureSelectedVisuals(pauseMenu);
            pausePromptBar = DevicePromptBar.Attach(pauseMenu, DevicePromptContext.PauseMenu);
            if (settingsPanel == null)
            {
                slidePanel = pauseMenu.GetComponentInChildren<SlidePanel>(true);
                if (slidePanel != null) settingsPanel = slidePanel.gameObject;
            }
        }

        if (winScreen != null)
        {
            UIControllerNavigation.EnsureSelectedVisuals(winScreen.gameObject);
            winPromptBar = DevicePromptBar.Attach(winScreen.gameObject, DevicePromptContext.MenuButtons);
            winScreenWasEnabled = winScreen.enabled;
        }
        if (loseScreen != null)
        {
            UIControllerNavigation.EnsureSelectedVisuals(loseScreen.gameObject);
            losePromptBar = DevicePromptBar.Attach(loseScreen.gameObject, DevicePromptContext.MenuButtons);
            loseScreenWasEnabled = loseScreen.enabled;
        }

        if (settingsPanel == null) return;
        if (slidePanel == null) slidePanel = settingsPanel.GetComponent<SlidePanel>();
        settingsUI = settingsPanel.GetComponentInChildren<SettingsMenuUI>(true);
        if (settingsUI != null) settingsUI.CloseRequested += CloseSettings;
        if (slidePanel == null) settingsPanel.SetActive(false);

        if (winScreen != null) winScreen.enabled = false;
        if (loseScreen != null) loseScreen.enabled = false;
    }

    void OnDestroy()
    {
        if (settingsUI != null) settingsUI.CloseRequested -= CloseSettings;
    }

    void Update()
    {
        Inputs();
        UpdateMenuNavigation();
    }

    public bool IsPaused => isPaused;
    public bool IsPausedOrSettingsOpen => isPaused || IsSettingsCurrentlyOpen();

    private bool IsSettingsCurrentlyOpen()
    {
        return settingsOpen || (slidePanel != null && slidePanel.IsOpen);
    }

    private void UpdateMenuNavigation()
    {
        if (ControllerBindsMenu.IsOpen) return;

        if (winScreen != null)
        {
            if (winScreen.enabled && !winScreenWasEnabled)
            {
                UIControllerNavigation.SelectFirstSelectable(winScreen.gameObject);
            }
            winScreenWasEnabled = winScreen.enabled;
            if (winScreen.enabled)
            {
                UIControllerNavigation.EnsureSelectionOnNavigate(winScreen.gameObject);
                return;
            }
        }

        if (loseScreen != null)
        {
            if (loseScreen.enabled && !loseScreenWasEnabled)
            {
                UIControllerNavigation.SelectFirstSelectable(loseScreen.gameObject);
            }
            loseScreenWasEnabled = loseScreen.enabled;
            if (loseScreen.enabled)
            {
                UIControllerNavigation.EnsureSelectionOnNavigate(loseScreen.gameObject);
                return;
            }
        }

        if (isPaused && pauseMenu != null && pauseMenu.activeInHierarchy)
        {
            bool settingsCurrentlyOpen = IsSettingsCurrentlyOpen();
            if (pausePromptBar != null)
            {
                pausePromptBar.SetContext(settingsCurrentlyOpen
                    ? DevicePromptContext.SettingsMenu
                    : DevicePromptContext.PauseMenu);
            }
            GameObject activeRoot = settingsCurrentlyOpen && settingsPanel != null ? settingsPanel : pauseMenu;
            UIControllerNavigation.EnsureSelectionOnNavigate(activeRoot);
        }
    }

    private void Inputs()
    {
        if (ControllerBindsMenu.IsOpen) return;

        bool pausePressed = GameInput.WasPausePressedThisFrame();
        bool cancelPressed = !pausePressed && isPaused && GameInput.WasUICancelPressedThisFrame();

        if (pausePressed)
        {
            if (!isPaused && canPause && pauseMenu != null)
            {
                PauseGame();
            }
            else if (IsSettingsCurrentlyOpen())
            {
                // First Esc/Start backs out of settings, second resumes.
                CloseSettings();
            }
            else if (isPaused)
            {
                ResumeGame();
            }
        }
        else if (cancelPressed)
        {
            if (IsSettingsCurrentlyOpen())
            {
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
        UIControllerNavigation.SelectFirstSelectable(pauseMenu);
    }

    public void ResumeGame()
    {
        CloseSettings(true);
        pauseMenu.SetActive(false);
        Time.timeScale = 1f;
        isPaused = false;
        GameInput.SuppressGameplayInputForFrames(1);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        UIControllerNavigation.ClearSelection();
    }
    public void RestartGame()
    {
        bool wasSandbox = GameManager.instance != null && GameManager.instance.sandboxMode;
        if (GameManager.instance != null)
        {
            GameManager.instance.ResetGameManager();
            if (wasSandbox)
            {
                GameManager.instance.BeginSandboxMode();
            }
        }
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
        if (GameManager.instance != null)
        {
            GameManager.instance.FinalizeAndSaveRunStats(wonRun: false, quitEarly: true);
            GameManager.instance.ResetGameManager();
        }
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
        GameManager.instance.BeginEndlessModeContinuation();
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
        else
        {
            settingsPanel.SetActive(true);
            UIControllerNavigation.SelectFirstSelectable(settingsPanel);
        }

        if (settingsUI != null) settingsUI.Refresh();
    }

    /// <summary>Closes the settings panel (Close button, Esc and Resume all go through here).</summary>
    public void CloseSettings() => CloseSettings(false);

    private void CloseSettings(bool instant)
    {
        bool wasOpen = settingsOpen || (slidePanel != null && slidePanel.IsOpen);
        if (settingsPanel == null || !wasOpen) return;
        settingsOpen = false;

        if (slidePanel != null)
        {
            if (instant) slidePanel.ResetInstant(); else slidePanel.Hide();
        }
        else
        {
            settingsPanel.SetActive(false);
            if (!instant && pauseMenu != null && pauseMenu.activeInHierarchy)
            {
                UIControllerNavigation.SelectFirstSelectable(pauseMenu);
            }
        }
    }
}
