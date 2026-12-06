using UnityEngine;

public class TutorialMenu : MonoBehaviour
{
    public GameObject tutorialPanel;

    private bool isTutorialActive = true;

    public InputsUI pauseScript;
    
    private GameManager gm;
    void Start()
    {
        gm = GameManager.instance;
        
        if (!gm.tutorialFlag)
        {
            OpenTutorial();
        }
        else
        {
            CloseTutorial();
        }
        
    }

    void OpenTutorial()
    {
        pauseScript.enabled = false;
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
        pauseScript.enabled = true;
        isTutorialActive = false;
        tutorialPanel.SetActive(false);
        Time.timeScale = 1f;
    }

    

}
