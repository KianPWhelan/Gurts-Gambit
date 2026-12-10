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

    [Header("Paper Crumple Audio")]
    [Tooltip("Played when the crumple-in (cover screen) animation starts.")]
    public AudioClip crumpleInClip;
    [Tooltip("Played when the crumple-out (reveal scene) animation starts. Falls back to Crumple In Clip if empty.")]
    public AudioClip crumpleOutClip;
    [Range(0f, 1f)] public float crumpleVolume = 1f;
    [Tooltip("Random pitch (min, max) per play so a single clip doesn't sound robotic.")]
    public Vector2 crumplePitchRange = new Vector2(0.92f, 1.08f);
    [Tooltip("Mixer channel for the crumple. SFX means the Volume and SFX sliders control it.")]
    public AudioMixerRoute.Channel crumpleChannel = AudioMixerRoute.Channel.SFX;

    private bool isLoading;
    public static bool IsLoadingActive => Instance != null && Instance.isLoading;
    private AudioSource crumpleSource;
    private Coroutine crumpleFadeRoutine;

    private const float CrumpleFadeOutSeconds = 0.05f;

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

        crumpleSource = gameObject.AddComponent<AudioSource>();
        crumpleSource.playOnAwake = false;
        crumpleSource.loop = false;
        crumpleSource.spatialBlend = 0f;
        crumpleSource.ignoreListenerPause = true;
    }

    private void PlayCrumple(AudioClip clip)
    {
        if (clip == null || crumpleSource == null) return;

        CancelCrumpleFade();

        // Resolved per play: the audio manager may not exist yet when this object wakes up.
        crumpleSource.outputAudioMixerGroup = AudioSettingsManager.GetGroupOrNull(crumpleChannel);
        float min = Mathf.Min(crumplePitchRange.x, crumplePitchRange.y);
        float max = Mathf.Max(crumplePitchRange.x, crumplePitchRange.y);
        crumpleSource.Stop();
        crumpleSource.clip = clip;
        crumpleSource.pitch = Random.Range(min, max);
        crumpleSource.volume = crumpleVolume;
        crumpleSource.Play();
    }

    // Short real-time fade so the cut-off doesn't click.
    private void StopCrumple()
    {
        if (crumpleSource == null || !crumpleSource.isPlaying) return;

        CancelCrumpleFade();
        crumpleFadeRoutine = StartCoroutine(FadeOutCrumple());
    }

    private void CancelCrumpleFade()
    {
        if (crumpleFadeRoutine == null) return;
        StopCoroutine(crumpleFadeRoutine);
        crumpleFadeRoutine = null;
    }

    private IEnumerator FadeOutCrumple()
    {
        float startVolume = crumpleSource.volume;
        for (float t = 0f; t < CrumpleFadeOutSeconds; t += Time.unscaledDeltaTime)
        {
            crumpleSource.volume = Mathf.Lerp(startVolume, 0f, t / CrumpleFadeOutSeconds);
            yield return null;
        }

        crumpleSource.Stop();
        crumpleSource.volume = crumpleVolume;
        crumpleFadeRoutine = null;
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
        PlayCrumple(crumpleInClip);
        for (int i = 0; i < loadingSprites.Length; i++)
        {
            displayImage.sprite = loadingSprites[i];

            yield return frameDelay;
        }
        StopCrumple();

        // Show the chosen 4th image.
        displayImage.sprite = loadingVariants[variantIndex];
        yield return frameDelay;

        // Keep it visible.
        operation.allowSceneActivation = true;
        yield return operation;

        // Play the images backward when loading is done.
        PlayCrumple(crumpleOutClip != null ? crumpleOutClip : crumpleInClip);
        for (int i = loadingSprites.Length - 1; i >= 0; i--)
        {
            displayImage.sprite = loadingSprites[i];
            yield return frameDelay;
        }

        StopCrumple();
        CanvasLoading.SetActive(false);
        isLoading = false;
    }
}
