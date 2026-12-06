using UnityEngine;

public class TutorialMenu : MonoBehaviour
{
    public GameObject tutorialPanel;

    private bool isTutorialActive = true;

    public InputsUI pauseScript;

    void Start()
    {
        OpenTutorial();
    }

    void OpenTutorial()
    {
        pauseScript.enabled = false;
        tutorialPanel.SetActive(true);
        Time.timeScale = 0f;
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
