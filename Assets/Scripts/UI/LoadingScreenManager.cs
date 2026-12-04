using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;
using System.Reflection;

public class LoadingScreenManager : MonoBehaviour
{
    public static LoadingScreenManager Instance;

    // UI refs.
    public GameObject CanvasLoading;
    public Image displayImage;

    public Sprite[] loadingSprites; // Loading screen 1, 2, 3 in order.
    public Sprite[] loadingVariants; // 4th image loading variants.
    public float frameRate = 0.15f;

    private bool isLoading;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        CanvasLoading.SetActive(false);
    }

    public void LoadScene(string sceneName)
    {
        if (isLoading)
        {
            return;
        }

        // Debug lines can go here but im too lazy.

        isLoading = true;
        StartCoroutine(LoadSceneSequence(sceneName));
    }

    private IEnumerator LoadSceneSequence(string sceneName)
    {
        var frameDelay = new WaitForSecondsRealtime(frameRate);
        int variantIndex = Random.Range(0, loadingVariants.Length);
        
        CanvasLoading.SetActive(true);

        // Load in the background.
        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
        operation.allowSceneActivation = false;

        // Play 1, 2, then 3.
        for (int i = 0; i < loadingSprites.Length; i++)
        {
            displayImage.sprite = loadingSprites[i];

            yield return frameDelay;
        }

        // Show the chosen 4th image.
        displayImage.sprite = loadingVariants[variantIndex];
        yield return frameDelay;

        // Keep it visible.
        operation.allowSceneActivation = true;
        yield return operation;

        // Play the images backward when loading is done.
        for (int i = loadingSprites.Length - 1; i >= 0; i--)
        {
            displayImage.sprite = loadingSprites[i];
            yield return frameDelay;
        }

        CanvasLoading.SetActive(false);
        isLoading = false;
    }
}
