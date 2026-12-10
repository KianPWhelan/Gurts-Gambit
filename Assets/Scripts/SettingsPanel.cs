using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Slides the settings panel in from the right and, in sync, slides the menu
/// (MenuParent) between its centered position and its left-side position.
/// Put this on SettingsPanel and hook the Settings button's OnClick to Toggle().
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class SlidePanel : MonoBehaviour 
{
    [Header("Settings panel (this object)")]
    [Tooltip("How far (canvas pixels) the panel sits off-screen to the right when hidden.")]
    [SerializeField] private float hiddenOffsetX = 1400f;

    [Header("Menu (buttons + jagged background)")]
    [SerializeField] private RectTransform menuParent;
    [Tooltip("Added to MenuParent's editor position to get its CLOSED (centered) position. " +
             "Positive X moves it right. Place MenuParent in its OPEN (left) layout in the editor.")]
    [SerializeField] private Vector2 menuClosedOffset = new Vector2(500f, 0f);
    [Tooltip("Optional. Drag in Resume, Settings and Quit (select all three, drag together). " +
             "When set, the closed position is calculated so the combined bounds of these " +
             "objects sit in the exact center of the canvas, horizontally AND vertically. " +
             "Menu Closed Offset is ignored.")]
    [SerializeField] private RectTransform[] centerTargets;

    [Header("Motion")]
    [SerializeField] private float duration = 0.45f;
    [SerializeField] private bool startHidden = true;

    private RectTransform panel;
    private Vector2 panelOpen, panelClosed;
    private Vector2 menuOpen, menuClosed;
    private float progress;          // 0 = closed, 1 = open
    private Coroutine routine;
    private bool isOpen;
    private GameObject previousSelected;

    public bool IsOpen => isOpen;

    private void Awake()
    {
        panel = GetComponent<RectTransform>();

        // Editor positions are treated as the OPEN layout.
        panelOpen = panel.anchoredPosition;
        panelClosed = panelOpen + new Vector2(hiddenOffsetX, 0f);

        if (menuParent != null)
        {
            menuOpen = menuParent.anchoredPosition;
            menuClosed = menuOpen + (centerTargets != null && centerTargets.Length > 0
                ? CenteringOffset()
                : menuClosedOffset);
        }

        isOpen = !startHidden;
        progress = isOpen ? 1f : 0f;
        Apply(progress);
        UIControllerNavigation.SetCanvasGroupInteractable(gameObject, isOpen);
        UIControllerNavigation.EnsureSelectedVisuals(gameObject);
        SetMainButtonsInteractable(!isOpen);
    }

    // How far MenuParent must move so the combined bounds of centerTargets land on
    // the center of MenuParent's parent (the canvas), measured in the parent's space.
    private Vector2 CenteringOffset()
    {
        Canvas.ForceUpdateCanvases();

        var parent = (RectTransform)menuParent.parent;
        var corners = new Vector3[4];
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);

        foreach (var target in centerTargets)
        {
            if (target == null) continue;
            target.GetWorldCorners(corners);
            foreach (var c in corners)
            {
                Vector3 local = parent.InverseTransformPoint(c);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
        }

        Vector2 boundsCenter = (min + max) * 0.5f;
        return parent.rect.center - boundsCenter;
    }

    // Runs whenever this object or any parent (e.g. CanvasPause) is deactivated,
    // so closing the pause menu snaps everything back to the centered layout.
    private void OnDisable() => ResetInstant();

    /// <summary>Snaps back to the closed (centered) state with no animation.</summary>
    public void ResetInstant()
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }

        isOpen = false;
        progress = 0f;

        if (panel != null) Apply(0f);
        UIControllerNavigation.SetCanvasGroupInteractable(gameObject, false);
        SetMainButtonsInteractable(true);
    }

    public void Toggle()
    {
        if (isOpen) Hide(); else Show();
    }

    public void Show() => SlideTo(true);
    public void Hide() => SlideTo(false);

    private void SetMainButtonsInteractable(bool interactable)
    {
        if (menuParent != null)
        {
            UIControllerNavigation.SetCanvasGroupInteractable(menuParent.gameObject, interactable);
            return;
        }

        if (centerTargets != null)
        {
            for (int i = 0; i < centerTargets.Length; i++)
            {
                if (centerTargets[i] != null)
                {
                    UIControllerNavigation.SetCanvasGroupInteractable(centerTargets[i].gameObject, interactable);
                }
            }
        }
    }

    private void SlideTo(bool open)
    {
        isOpen = open;
        UIControllerNavigation.SetCanvasGroupInteractable(gameObject, open);
        SetMainButtonsInteractable(!open);
        if (open)
        {
            previousSelected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            UIControllerNavigation.SelectFirstSelectable(gameObject);
        }
        else
        {
            Selectable preferred = previousSelected != null ? previousSelected.GetComponent<Selectable>() : null;
            GameObject fallbackRoot = menuParent != null ? menuParent.gameObject : transform.root.gameObject;
            UIControllerNavigation.SelectFirstSelectable(fallbackRoot, preferred);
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
            // unscaledDeltaTime so it still animates when the game is paused.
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
        panel.anchoredPosition = Vector2.LerpUnclamped(panelClosed, panelOpen, p);
        if (menuParent != null)
            menuParent.anchoredPosition = Vector2.LerpUnclamped(menuClosed, menuOpen, p);
    }

    private static float EaseOutCubic(float x) => 1f - Mathf.Pow(1f - x, 3f);
}