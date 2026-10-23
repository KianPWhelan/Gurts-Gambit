using UnityEngine;
using UnityEngine.SceneManagement;

public class InputsUI : MonoBehaviour
{
    //THIS SCRIPT IS MOST LIKELY TEMPORARY (for prototype)
    void Update()
    {
        Inputs();
    }

    private void Inputs()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Application.Quit();
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
