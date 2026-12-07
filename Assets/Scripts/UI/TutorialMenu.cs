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
        pauseScript.enabled = false;
        isTutorialActive = true;
        tutorialPanel.SetActive(true);
        gm.tutorialFlag= true;
        Debug.Log(isTutorialActive);
        Debug.Log(Time.timeScale);
    }

    private void LateUpdate()
    {
        if (isTutorialActive && Input.anyKeyDown)
        {
            Debug.Log("Tutorial Closed");
            CloseTutorial();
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
        settingsClicked = false;
    }

    

}
