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
    void Start()
    { 
        inMainMenu = SceneManager.GetActiveScene().name == "MainMenu";
        gm = GameManager.instance;
        
        if (!gm.tutorialFlag && !inMainMenu)
        {
            OpenTutorial();
        }
        else
        {
            CloseTutorial();
        }

        if (settingsClicked)
        {
            OpenTutorial();
        }
        else
        {
            CloseTutorial();
        }
        
    }

    public void OpenTutorial()
    {
        pauseScript.enabled = false;
        isTutorialActive = true;
        tutorialPanel.SetActive(true);
        Time.timeScale = 0f;
        gm.tutorialFlag= true;
    }

    void Update()
    {
        if (isTutorialActive && Input.anyKeyDown)
        {
            CloseTutorial();
        }
    }

    void CloseTutorial()
    {
        if (pauseScript)
        {
            pauseScript.enabled = true;
        }
        isTutorialActive = false;
        tutorialPanel.SetActive(false);
        Time.timeScale = 1f;
        settingsClicked = false;
    }

    

}
