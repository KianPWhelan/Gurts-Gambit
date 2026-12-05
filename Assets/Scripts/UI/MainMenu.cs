using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    private CursorLockMode lockMode = CursorLockMode.None;
    private void Awake()
    {
        lockMode = CursorLockMode.None; // Just in case its locked prior for some reason
    }

    private void Update()
    {
        
        lockMode = CursorLockMode.None;
        Cursor.lockState = CursorLockMode.None;
        
    }
    // User clicks play, it should load the scene where you can play the awesome game.
    public void PlayGame()
    {
        SceneManager.LoadScene("Main");
    }

    // User clicks quit, it should close the awesome game.
    public void QuitGame()
    {
        Application.Quit();
    }
}
