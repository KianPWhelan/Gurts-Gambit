using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    // User clicks play, it should load the scene where you can play the awesome game.
    public void PlayGame()
    {
        LoadingScreenManager.Instance.LoadScene("Main");
    }

    // User clicks quit, it should close the awesome game.
    public void QuitGame()
    {
        Application.Quit();
    }
}
