using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    [Header("Settings")]
    [Tooltip("The SettingsPanel object. If it has a SlidePanel it slides; otherwise it is simply shown/hidden.")]
    [SerializeField] private GameObject settingsPanel;

    private SlidePanel slidePanel;
    private MainMenuSlide mainMenuSlide;
    private SettingsMenuUI settingsUI;
    private bool settingsOpen;
    private GameObject menuRoot;
    private DevicePromptBar promptBar;

    public bool IsSettingsOpen => settingsOpen || (mainMenuSlide != null && mainMenuSlide.IsOpen);

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (GameManager.instance)
        {
            GameManager.instance.ResetGameManager();
        }

        mainMenuSlide = FindAnyObjectByType<MainMenuSlide>();
        Canvas canvas = GetComponentInParent<Canvas>();
        menuRoot = canvas != null ? canvas.gameObject : (mainMenuSlide != null ? mainMenuSlide.gameObject : gameObject);

        if (settingsPanel == null && mainMenuSlide != null)
        {
            settingsPanel = mainMenuSlide.SettingsPanelObject;
        }

        if (settingsPanel != null)
        {
            slidePanel = settingsPanel.GetComponent<SlidePanel>();
            settingsUI = settingsPanel.GetComponentInChildren<SettingsMenuUI>(true);
            if (settingsUI != null) settingsUI.CloseRequested += CloseSettings;

            // A SlidePanel / MainMenuSlide hides itself; a plain panel is hidden here.
            if (slidePanel == null && mainMenuSlide == null) settingsPanel.SetActive(false);
        }

        UIControllerNavigation.SelectFirstSelectable(menuRoot);
        promptBar = DevicePromptBar.Attach(menuRoot, DevicePromptContext.MenuButtons);
    }

    private void Update()
    {
        if (ControllerBindsMenu.IsOpen) return;

        bool settingsCurrentlyOpen = IsSettingsOpen;
        if (promptBar != null)
        {
            promptBar.SetContext(settingsCurrentlyOpen
                ? DevicePromptContext.SettingsMenu
                : DevicePromptContext.MenuButtons);
        }
        if (settingsCurrentlyOpen && GameInput.WasUICancelPressedThisFrame())
        {
            if (settingsOpen) CloseSettings();
            else if (mainMenuSlide != null && mainMenuSlide.IsOpen) mainMenuSlide.Hide();
            return;
        }

        GameObject activeRoot = settingsCurrentlyOpen && settingsPanel != null ? settingsPanel : menuRoot;
        UIControllerNavigation.EnsureSelectionOnNavigate(activeRoot);
    }

    private void OnDestroy()
    {
        if (settingsUI != null) settingsUI.CloseRequested -= CloseSettings;
    }
    
    // User clicks play, it should load the scene where you can play the awesome game.
    public void PlayGame()
    {
        LoadingScreenManager.Instance.LoadScene("IntroCutscene");
    }

    // User clicks quit, it should close the awesome game.
    public void QuitGame()
    {
        Application.Quit();
    }

    /// <summary>Hook for the Settings button. Opens the settings panel.</summary>
    public void OpenSettings()
    {
        if (settingsPanel == null || settingsOpen) return;
        settingsOpen = true;

        if (slidePanel != null) slidePanel.Show();
        else if (mainMenuSlide != null) mainMenuSlide.Show();
        else
        {
            settingsPanel.SetActive(true);
            UIControllerNavigation.SelectFirstSelectable(settingsPanel);
        }

        if (settingsUI != null) settingsUI.Refresh();
    }

    /// <summary>Hook for the Close/Back button (SettingsMenuUI calls this automatically).</summary>
    public void CloseSettings()
    {
        if (settingsPanel == null || !IsSettingsOpen) return;
        settingsOpen = false;

        if (slidePanel != null) slidePanel.Hide();
        else if (mainMenuSlide != null) mainMenuSlide.Hide();
        else
        {
            settingsPanel.SetActive(false);
            UIControllerNavigation.SelectFirstSelectable(menuRoot);
        }
    }

    /// <summary>Convenience for a single Settings button that opens and closes the panel.</summary>
    public void ToggleSettings()
    {
        if (settingsOpen) CloseSettings(); else OpenSettings();
    }
}
