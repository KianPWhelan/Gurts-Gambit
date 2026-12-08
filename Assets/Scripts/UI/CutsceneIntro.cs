using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CutsceneIntro : MonoBehaviour
{
    [Serializable]
    public class Slide
    {
        public Sprite main;
        public Sprite alt;
        [TextArea(2, 4)]
        public string text;
    }

    [SerializeField] private Slide[] slides;

    [SerializeField] private Image slideImage;
    [SerializeField] private GameObject textPanel;
    [SerializeField] private TMP_Text captionText;

    [SerializeField] private Image bubbleImage;
    [SerializeField] private Sprite bubbleMain;
    [SerializeField] private Sprite bubbleAlt;

    [SerializeField] private float boilInterval = 0.2f;
    [SerializeField] private float charactersPerSecond = 40f;
    [SerializeField] private string nextSceneName = "Main";
    [SerializeField] private LoadingScreenManager loadingScreenPrefab;

    private const string SeenKey = "IntroSeen";
    public static bool HasSeenIntro => PlayerPrefs.GetInt(SeenKey, 0) == 1;

    private int index;
    private float boilTimer;
    private bool showingAlt;
    private float typeProgress;
    private bool finished;

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (slides == null || slides.Length == 0)
        {
            Finish();
            return;
        }

        ShowSlide(0);
    }

    private void Update()
    {
        if (finished) return;

        // Boil: flip the drawing and the text bubble between main and alt.
        boilTimer += Time.unscaledDeltaTime;
        if (boilTimer >= boilInterval)
        {
            boilTimer = 0f;
            showingAlt = !showingAlt;
            ApplyBoilFrame();
        }

        // Typewriter text.
        if (captionText != null && !TextFullyShown())
        {
            typeProgress += charactersPerSecond * Time.unscaledDeltaTime;
            captionText.maxVisibleCharacters = Mathf.FloorToInt(typeProgress);
        }

        // Advance on click, Space or Enter.
        if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
        {
            Advance();
        }
    }

    private void ApplyBoilFrame()
    {
        Slide s = slides[index];
        slideImage.sprite = (showingAlt && s.alt != null) ? s.alt : s.main;

        if (bubbleImage != null && bubbleMain != null)
        {
            bubbleImage.sprite = (showingAlt && bubbleAlt != null) ? bubbleAlt : bubbleMain;
        }
    }

    private void Advance()
    {
        // First press finishes the typing; the next press goes to the next slide.
        if (captionText != null && !TextFullyShown())
        {
            captionText.maxVisibleCharacters = int.MaxValue;
            typeProgress = float.MaxValue;
            return;
        }

        if (index + 1 < slides.Length) ShowSlide(index + 1);
        else Finish();
    }

    private void ShowSlide(int i)
    {
        index = i;
        boilTimer = 0f;
        showingAlt = false;
        ApplyBoilFrame();

        Slide s = slides[i];
        bool hasText = !string.IsNullOrEmpty(s.text);
        if (textPanel != null) textPanel.SetActive(hasText);

        if (captionText != null)
        {
            captionText.text = hasText ? s.text : "";
            typeProgress = charactersPerSecond > 0f ? 0f : float.MaxValue;
            captionText.maxVisibleCharacters = charactersPerSecond > 0f ? 0 : int.MaxValue;
        }
    }

    private bool TextFullyShown()
    {
        return typeProgress >= captionText.text.Length;
    }

    // Hook this to a Skip button's On Click.
    public void Skip()
    {
        Finish();
    }

    private void Finish()
    {
        if (finished) return;
        finished = true;

        PlayerPrefs.SetInt(SeenKey, 1);
        PlayerPrefs.Save();

        // Make sure a loading screen exists (e.g. when testing this scene directly).
        if (LoadingScreenManager.Instance == null && loadingScreenPrefab != null)
        {
            Instantiate(loadingScreenPrefab);
        }

        if (LoadingScreenManager.Instance != null)
            LoadingScreenManager.Instance.LoadScene(nextSceneName);
        else
            UnityEngine.SceneManagement.SceneManager.LoadScene(nextSceneName);
    }
}