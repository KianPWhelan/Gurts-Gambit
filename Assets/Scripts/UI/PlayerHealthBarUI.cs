using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Drives the player's HP bar from PlayerMovement's health events and shakes it when damage is taken.
// Add it to the HP bar Image (or assign the references below).
public class PlayerHealthBarUI : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Optional. Found automatically if left empty.")]
    [SerializeField] private PlayerMovement player;
    [Tooltip("The bar image. Defaults to the Image on this object.")]
    [SerializeField] private Image barImage;
    [Tooltip("What shakes. Defaults to this object's RectTransform.")]
    [SerializeField] private RectTransform shakeTarget;
    [Tooltip("Optional: one sprite per health value (index = current health), e.g. heart art. When set, the sprite is swapped instead of filling the bar.")]
    [SerializeField] private Sprite[] healthSprites;

    [Header("Fill")]
    [Tooltip("How fast the bar catches up to the real health, in fill-fractions per second. 0 = instant.")]
    [SerializeField] private float fillSpeed = 3f;

    [Header("Shake")]
    [SerializeField] private float shakeDuration = 0.25f;
    [Tooltip("Maximum offset in UI pixels.")]
    [SerializeField] private float shakeMagnitude = 12f;

    private Vector2 restPosition;
    private Coroutine shakeRoutine;
    private float targetFill = 1f;
    private bool subscribed;

    private void Awake()
    {
        if (barImage == null) barImage = GetComponent<Image>();
        if (shakeTarget == null) shakeTarget = transform as RectTransform;
        if (shakeTarget != null) restPosition = shakeTarget.anchoredPosition;

        if (barImage != null && (healthSprites == null || healthSprites.Length == 0) && barImage.type != Image.Type.Filled)
        {
            barImage.type = Image.Type.Filled;
            barImage.fillMethod = Image.FillMethod.Horizontal;
            barImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        }
    }

    private void OnEnable()
    {
        TryBind();
    }

    private void OnDisable()
    {
        Unbind();
        StopShake();
    }

    private void Update()
    {
        // The player can be spawned or replaced after this UI loads.
        if (player == null || !subscribed) TryBind();
        if (barImage == null || UsesSprites) return;

        float current = barImage.fillAmount;
        barImage.fillAmount = fillSpeed <= 0f
            ? targetFill
            : Mathf.MoveTowards(current, targetFill, fillSpeed * Time.unscaledDeltaTime);
    }

    private bool UsesSprites => healthSprites != null && healthSprites.Length > 0;

    private void TryBind()
    {
        if (player == null) player = FindAnyObjectByType<PlayerMovement>();
        if (player == null || subscribed) return;

        player.OnHealthChanged += HandleHealthChanged;
        player.OnDamaged += HandleDamaged;
        subscribed = true;

        HandleHealthChanged(player.health, player.maxHealth);
        // Start the bar at the real value instead of animating in from full.
        if (barImage != null && !UsesSprites) barImage.fillAmount = targetFill;
    }

    private void Unbind()
    {
        if (player != null && subscribed)
        {
            player.OnHealthChanged -= HandleHealthChanged;
            player.OnDamaged -= HandleDamaged;
        }
        subscribed = false;
    }

    private void HandleHealthChanged(int current, int max)
    {
        targetFill = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;

        if (UsesSprites && barImage != null)
        {
            barImage.sprite = healthSprites[Mathf.Clamp(current, 0, healthSprites.Length - 1)];
        }
    }

    private void HandleDamaged(int amount)
    {
        if (shakeTarget == null || !isActiveAndEnabled) return;
        StopShake();
        shakeRoutine = StartCoroutine(Shake());
    }

    private IEnumerator Shake()
    {
        float elapsed = 0f;
        while (elapsed < shakeDuration)
        {
            float fade = 1f - elapsed / shakeDuration;
            shakeTarget.anchoredPosition = restPosition + Random.insideUnitCircle * (shakeMagnitude * fade);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        shakeTarget.anchoredPosition = restPosition;
        shakeRoutine = null;
    }

    private void StopShake()
    {
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        shakeRoutine = null;
        if (shakeTarget != null) shakeTarget.anchoredPosition = restPosition;
    }
}
