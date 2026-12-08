using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    [Header("Settings")]
    [Tooltip("The SettingsPanel object. If it has a SlidePanel it slides; otherwise it is simply shown/hidden.")]
    [SerializeField] private GameObject settingsPanel;

    private SlidePanel slidePanel;
    private SettingsMenuUI settingsUI;
    private bool settingsOpen;

    public bool IsSettingsOpen => settingsOpen;

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (GameManager.instance)
        {
            GameManager.instance.ResetGameManager();
        }

        if (settingsPanel != null)
        {
            slidePanel = settingsPanel.GetComponent<SlidePanel>();
            settingsUI = settingsPanel.GetComponentInChildren<SettingsMenuUI>(true);
            if (settingsUI != null) settingsUI.CloseRequested += CloseSettings;

            // A SlidePanel hides itself; a plain panel is hidden here.
            if (slidePanel == null) settingsPanel.SetActive(false);
        }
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
        else settingsPanel.SetActive(true);

        if (settingsUI != null) settingsUI.Refresh();
    }

    /// <summary>Hook for the Close/Back button (SettingsMenuUI calls this automatically).</summary>
    public void CloseSettings()
    {
        if (settingsPanel == null || !settingsOpen) return;
        settingsOpen = false;

        if (slidePanel != null) slidePanel.Hide();
        else settingsPanel.SetActive(false);
    }

    /// <summary>Convenience for a single Settings button that opens and closes the panel.</summary>
    public void ToggleSettings()
    {
        if (settingsOpen) CloseSettings(); else OpenSettings();
    }
}
