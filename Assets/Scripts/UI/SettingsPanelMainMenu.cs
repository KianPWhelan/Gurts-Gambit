using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Main menu variant of SlidePanel.
/// Pressing Settings reflows the three buttons from a row into a column on the left
/// (like the in-game menu), shrinks the logo and moves it left, and slides the settings
/// panel in from the right. Pressing it again reverses everything.
///
/// Put this on an object that is ALWAYS ACTIVE (e.g. the Canvas), not on SettingsPanel,
/// and hook the Settings button's OnClick to Toggle().
///
/// Layout rules:
///  - Logo and buttons: leave them in their CLOSED layout in the editor (the row, centered).
///  - SettingsPanel: arrange it in its OPEN layout (where it sits when visible).
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class MainMenuSlide : MonoBehaviour
{
    [Header("Settings panel")]
    [SerializeField] private RectTransform settingsPanel;
    [Tooltip("How far (canvas units) the panel sits off-screen to the right when hidden.")]
    [SerializeField] private float panelHiddenOffsetX = 2000f;
    [Tooltip("Nudges the OPEN position of the panel, added to where it sits in the editor. " +
             "Positive X = further right, negative X = further left.")]
    [SerializeField] private Vector2 panelOpenOffset = Vector2.zero;

    [Header("Buttons (list them top to bottom: Play, Settings, Quit)")]
    [SerializeField] private RectTransform[] buttons;
    [Tooltip("Moves the finished column relative to the center of the closed row. " +
             "X: negative = left. Y: positive = up.")]
    [SerializeField] private Vector2 columnShift = new Vector2(-520f, 0f);
    [Tooltip("Empty space between buttons in the column.")]
    [SerializeField] private float columnGap = 30f;

    [Header("Logo")]
    [SerializeField] private RectTransform logo;
    [Tooltip("Added to the logo's editor position to get its OPEN (left) position. " +
             "X: negative = left. Y: positive = up (use this to correct any up/down drift).")]
    [SerializeField] private Vector2 logoOpenOffset = new Vector2(-520f, 0f);
    [Tooltip("Logo scale while the settings are open, as a fraction of its normal size.")]
    [SerializeField, Range(0.2f, 1f)] private float logoOpenScale = 0.7f;
    [Tooltip("Keeps the logo's visual center fixed while it shrinks, so it doesn't drift " +
             "up or down because of its pivot. Untick to scale around the pivot instead.")]
    [SerializeField] private bool scaleAroundCenter = true;

    [Header("Motion")]
    [SerializeField] private float duration = 0.45f;

    private Vector2 panelOpen, panelClosed;
    private Vector3[] buttonClosed, buttonOpen;
    private Vector2 logoClosed, logoOpen;
    private Vector3 logoScaleClosed;

    private float progress;          // 0 = closed (row, centered), 1 = open (column, settings showing)
    private bool isOpen;
    private Coroutine routine;
    private GameObject previousSelected;

    public bool IsOpen => isOpen;
    public GameObject SettingsPanelObject => settingsPanel != null ? settingsPanel.gameObject : null;

    private void Awake()
    {
        if (settingsPanel != null)
        {
            panelOpen = settingsPanel.anchoredPosition + panelOpenOffset;
            panelClosed = panelOpen + new Vector2(panelHiddenOffsetX, 0f);
        }

        BuildButtonLayout();

        if (logo != null)
        {
            logoClosed = logo.anchoredPosition;
            logoOpen = logoClosed + logoOpenOffset;
            logoScaleClosed = logo.localScale;
        }

        ResetInstant();
    }

    // Closed = wherever the buttons sit in the editor. Open = a vertical column built around
    // the center of that row. Positions are in each button's parent space (localPosition),
    // so it works whatever the buttons' anchors are.
    private void BuildButtonLayout()
    {
        int n = buttons != null ? buttons.Length : 0;
        buttonClosed = new Vector3[n];
        buttonOpen = new Vector3[n];
        if (n == 0) return;

        Vector2 center = Vector2.zero;
        float step = 0f;
        for (int i = 0; i < n; i++)
        {
            buttonClosed[i] = buttons[i].localPosition;
            center += (Vector2)buttonClosed[i];
            step = Mathf.Max(step, buttons[i].rect.height * Mathf.Abs(buttons[i].localScale.y));
        }
        center /= n;
        step += columnGap;

        for (int i = 0; i < n; i++)
        {
            float y = center.y + columnShift.y + ((n - 1) * 0.5f - i) * step;
            buttonOpen[i] = new Vector3(center.x + columnShift.x, y, buttonClosed[i].z);
        }
    }

    public void Toggle()
    {
        if (isOpen) Hide(); else Show();
    }

    public void Show() => SlideTo(true);
    public void Hide() => SlideTo(false);

    /// <summary>Snaps back to the closed (row, centered) layout with no animation.</summary>
    public void ResetInstant()
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }

        isOpen = false;
        progress = 0f;
        Apply(0f);
        if (settingsPanel != null)
        {
            UIControllerNavigation.SetCanvasGroupInteractable(settingsPanel.gameObject, false);
            UIControllerNavigation.EnsureSelectedVisuals(settingsPanel.gameObject);
        }
        SetMainButtonsInteractable(true);
    }

    public void AddAndLayoutExtraButton(RectTransform extraButton, int insertIndex)
    {
        if (extraButton == null) return;

        int existingCount = buttons != null ? buttons.Length : 0;
        for (int i = 0; i < existingCount; i++)
        {
            if (buttons[i] == extraButton) return;
        }

        int clampedIndex = Mathf.Clamp(insertIndex, 0, existingCount);
        RectTransform[] updated = new RectTransform[existingCount + 1];
        for (int i = 0, src = 0; i < updated.Length; i++)
        {
            if (i == clampedIndex)
            {
                updated[i] = extraButton;
            }
            else
            {
                updated[i] = buttons[src++];
            }
        }
        buttons = updated;

        // Match sibling scale/size and re-center both the 4-button row and the Logo evenly together.
        if (buttons.Length == 4)
        {
            if (buttons[0] != null)
            {
                extraButton.localScale = buttons[0].localScale;
                extraButton.sizeDelta = buttons[0].sizeDelta;
            }

            float baseY = buttons[0] != null ? buttons[0].anchoredPosition.y : -118f;
            float step = 136f;
            float rowCenterLocalX = -159f;
            float startX = rowCenterLocalX - step * 1.5f; // Symmetric around rowCenterLocalX (-159 -> Canvas ~ -330)
            for (int i = 0; i < 4; i++)
            {
                if (buttons[i] != null)
                {
                    buttons[i].anchoredPosition = new Vector2(startX + step * i, baseY);
                }
            }

            // Re-center Logo horizontally above the expanded 4-button row and refresh open-slide targets.
            if (logo != null)
            {
                float targetLogoCanvasX = -330f;
                logo.anchoredPosition = new Vector2(targetLogoCanvasX, logo.anchoredPosition.y);
                logoClosed = logo.anchoredPosition;
                logoOpen = logoClosed + logoOpenOffset;
            }
        }

        BuildButtonLayout();
        Apply(progress);
    }

    public void SetMainButtonsInteractable(bool interactable)
    {
        if (buttons == null) return;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != null)
            {
                UIControllerNavigation.SetCanvasGroupInteractable(buttons[i].gameObject, interactable);
            }
        }
    }

    private void SlideTo(bool open)
    {
        isOpen = open;
        SetMainButtonsInteractable(!open);
        if (settingsPanel != null)
        {
            UIControllerNavigation.SetCanvasGroupInteractable(settingsPanel.gameObject, open);
            if (open)
            {
                previousSelected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                UIControllerNavigation.SelectFirstSelectable(settingsPanel.gameObject);
            }
            else
            {
                Selectable preferred = previousSelected != null ? previousSelected.GetComponent<Selectable>() : null;
                UIControllerNavigation.SelectFirstSelectable(gameObject, preferred);
            }
        }
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Animate(open ? 1f : 0f));
    }

    private IEnumerator Animate(float target)
    {
        float from = progress;
        float t = 0f;

        // Scale duration by remaining distance so reversing mid-animation feels consistent.
        float dur = Mathf.Max(0.01f, duration * Mathf.Abs(target - from));

        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / dur;
            progress = Mathf.LerpUnclamped(from, target, EaseOutCubic(Mathf.Clamp01(t)));
            Apply(progress);
            yield return null;
        }

        progress = target;
        Apply(progress);
        routine = null;
    }

    private void Apply(float p)
    {
        if (settingsPanel != null)
            settingsPanel.anchoredPosition = Vector2.LerpUnclamped(panelClosed, panelOpen, p);

        for (int i = 0; i < buttons.Length; i++)
            if (buttons[i] != null)
                buttons[i].localPosition = Vector3.LerpUnclamped(buttonClosed[i], buttonOpen[i], p);

        if (logo != null)
        {
            Vector2 pos = Vector2.LerpUnclamped(logoClosed, logoOpen, p);
            float scale = Mathf.LerpUnclamped(1f, logoOpenScale, p);   // relative to closed scale

            if (scaleAroundCenter)
            {
                // Distance from the logo's pivot to its visual center, so we can cancel
                // the drift that scaling around an off-center pivot causes.
                Vector2 pivotToCenter = Vector2.Scale(new Vector2(0.5f, 0.5f) - logo.pivot, logo.rect.size);
                pos -= Vector2.Scale(pivotToCenter, logoScaleClosed) * (scale - 1f);
            }

            logo.anchoredPosition = pos;
            logo.localScale = logoScaleClosed * scale;
        }
    }

    private static float EaseOutCubic(float x) => 1f - Mathf.Pow(1f - x, 3f);
}