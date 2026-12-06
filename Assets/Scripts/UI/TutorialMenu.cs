using UnityEngine;

public class TutorialMenu : MonoBehaviour
{
    public GameObject tutorialPanel;

    private bool isTutorialActive = true;

    void Start()
    {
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
        isTutorialActive = false;
        tutorialPanel.SetActive(false);

        Time.timeScale = 1f;
    }
}
