using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class Credits : MonoBehaviour
{
    [SerializeField] private Image background;
    [SerializeField] private Sprite backgroundMain;
    [SerializeField] private Sprite backgroundAlt;
    [SerializeField] private float boilInterval = 0.2f;

    [SerializeField] private RectTransform creditsContent;
    [SerializeField] private float scrollSpeed = 80f;
    [SerializeField] private float fastMultiplier = 4f;
    [SerializeField] private float startDelay = 1f;
    [SerializeField] private float endDelay = 1f;

    [SerializeField] private string nextSceneName = "MainMenu";
    [SerializeField] private Canvas winScreen;

    private RectTransform area;
    private CanvasGroup contentGroup;
    private float boilTimer;
    private bool showingAlt;
    private float timer;
    private float endY;
    private bool ready;
    private bool finished;

    private IEnumerator Start()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (background != null && backgroundMain != null)
            background.sprite = backgroundMain;

        area = creditsContent.parent as RectTransform;

        // Hide the credits until they are measured and placed.
        contentGroup = creditsContent.GetComponent<CanvasGroup>();
        if (contentGroup == null) contentGroup = creditsContent.gameObject.AddComponent<CanvasGroup>();
        contentGroup.alpha = 0f;

        // Anchor to the bottom-center so the top of the credits sits at the bottom edge of the screen.
        creditsContent.anchorMin = new Vector2(0.5f, 0f);
        creditsContent.anchorMax = new Vector2(0.5f, 0f);
        creditsContent.pivot = new Vector2(0.5f, 1f);
        creditsContent.anchoredPosition = Vector2.zero;

        // Wait a frame so TextMeshPro and the layout have their real size.
        yield return null;
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(creditsContent);

        creditsContent.anchoredPosition = Vector2.zero;

        // Finished once the bottom of the credits has gone past the top of the screen.
        endY = area.rect.height + creditsContent.rect.height;

        contentGroup.alpha = 1f;
        ready = true;
    }

    private void Update()
    {
        if (finished) return;

        // Boil the background.
        boilTimer += Time.unscaledDeltaTime;
        if (boilTimer >= boilInterval && background != null && backgroundMain != null)
        {
            boilTimer = 0f;
            showingAlt = !showingAlt;
            background.sprite = (showingAlt && backgroundAlt != null) ? backgroundAlt : backgroundMain;
        }

        // Skip.
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Finish();
            return;
        }

        if (!ready) return;

        // Wait a moment before rolling.
        timer += Time.unscaledDeltaTime;
        if (timer < startDelay) return;

        // Roll upward; hold Space or the mouse button to speed up.
        bool fast = Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0);
        float speed = scrollSpeed * (fast ? fastMultiplier : 1f);

        Vector2 pos = creditsContent.anchoredPosition;
        pos.y += speed * Time.unscaledDeltaTime;
        creditsContent.anchoredPosition = pos;

        if (pos.y >= endY)
        {
            finished = true;
            Invoke(nameof(Finish), endDelay);
        }
    }

    private void Finish()
    {
        finished = true;
        CancelInvoke();

        winScreen.enabled = true;

        //if (LoadingScreenManager.Instance != null)
        //    LoadingScreenManager.Instance.LoadScene(nextSceneName);
        //else
        //    UnityEngine.SceneManagement.SceneManager.LoadScene(nextSceneName);
    }
}