using TMPro;
using Unity.VectorGraphics;
using UnityEngine;
using UnityEngine.SceneManagement;

public class TutorialMenu : MonoBehaviour
{
    public GameObject tutorialPanel;

    private bool isTutorialActive = true;

    public InputsUI pauseScript;
    
    public bool settingsClicked = false;
    public bool inMainMenu = false;
    
    private GameManager gm;

    private TMP_Text startingMovesText;
    private TMP_Text unlockableMovesText;
    private TMP_Text continuePromptText;
    private bool tutorialTextsSearched;
    private bool? lastTutorialGamepad;
    private GamepadBrand lastTutorialBrand = GamepadBrand.None;
    private int lastTutorialBindingsVersion = -1;

    private void Start()
    { 
        inMainMenu = SceneManager.GetActiveScene().name == "MainMenu";
        gm = GameManager.instance;
        
        if (!inMainMenu && !gm.tutorialFlag)
        {
            Debug.Log("Tutorial Menu");
            OpenTutorial();
        }
        else if(settingsClicked)
        {
            OpenTutorial();
            
        } 
        else
        {
            Debug.Log("Tutorial closing");
            CloseTutorial();
        }
        
    }

    public void OpenTutorial()
    {
        Debug.Log("Tutorial Opened");
        Time.timeScale = 0f;
        if (pauseScript) pauseScript.enabled = false;
        isTutorialActive = true;
        tutorialPanel.SetActive(true);
        gm.tutorialFlag= true;
        RefreshControlTexts(force: true);
        Debug.Log(isTutorialActive);
        Debug.Log(Time.timeScale);
    }

    private void LateUpdate()
    {
        if (!isTutorialActive) return;

        RefreshControlTexts(force: false);

        if (GameInput.WasAnyInputPressedThisFrame())
        {
            Debug.Log("Tutorial Closed");
            CloseTutorial();
        }
    }

    private void RefreshControlTexts(bool force)
    {
        if (tutorialPanel == null) return;

        if (!tutorialTextsSearched)
        {
            tutorialTextsSearched = true;
            foreach (TMP_Text txt in tutorialPanel.GetComponentsInChildren<TMP_Text>(true))
            {
                string n = txt.gameObject.name;
                if (n.IndexOf("Starting", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    txt.text.IndexOf("Starting moves", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    startingMovesText = txt;
                }
                else if (n.IndexOf("Unlockable", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                         txt.text.IndexOf("Unlockable Moves", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    unlockableMovesText = txt;
                }
                else if (txt.text.IndexOf("continue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continuePromptText = txt;
                }
            }
        }

        bool usingGamepad = GameInput.LastUsedGamepad;
        GamepadBrand brand = usingGamepad ? GameInput.LastGamepadBrand : GamepadBrand.None;
        if (!force &&
            lastTutorialGamepad.HasValue &&
            lastTutorialGamepad.Value == usingGamepad &&
            (!usingGamepad || lastTutorialBrand == brand) &&
            lastTutorialBindingsVersion == GameInput.BindingsVersion)
        {
            return;
        }

        lastTutorialGamepad = usingGamepad;
        lastTutorialBrand = brand;
        lastTutorialBindingsVersion = GameInput.BindingsVersion;

        if (startingMovesText != null)
        {
            string moveLabel = usingGamepad
                ? (brand == GamepadBrand.Steam ? "Left Stick / L-Pad" : "Left Stick / D-Pad")
                : "WASD";
            string jumpLabel = GameInput.GetJumpLabel();
            string centerLabel = GameInput.GetCenterCameraLabel();
            startingMovesText.text =
                $"Starting moves:\nMove: {moveLabel}\nJump: {jumpLabel}\nCenter Cam: {centerLabel}";
        }

        if (unlockableMovesText != null)
        {
            string crouchLabel = GameInput.GetCrouchLabel();
            string sprintLabel = GameInput.GetSprintLabel();
            string diveLabel = GameInput.GetDiveLabel();
            unlockableMovesText.text =
                $"Unlockable Moves:\nCrouch: {crouchLabel}\nSprint: {sprintLabel}\nDash: Double tap {sprintLabel}\nDive: {diveLabel}\nWall Run: Jump into any wall runnable surface";
        }

        if (continuePromptText != null)
        {
            continuePromptText.text = usingGamepad
                ? "Press any button to continue."
                : "Press any key to continue.";
        }
    }

    private void CloseTutorial()
    {
        if (pauseScript)
        {
            pauseScript.enabled = true;
        }
        isTutorialActive = false;
        tutorialPanel.SetActive(false);
        Time.timeScale = 1f;
        GameInput.SuppressGameplayInputForFrames(1);
        settingsClicked = false;
    }

    

}
