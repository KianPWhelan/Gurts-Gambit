using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Helpers for controller UI focus and selection visibility across menus and panels.
/// </summary>
public static class UIControllerNavigation
{
    private static readonly Color DefaultSelectedTint = new Color(1f, 0.85f, 0.35f, 1f);
    private static readonly List<Selectable> SelectableBuffer = new List<Selectable>();

    /// <summary>
    /// Ensures every Selectable under <paramref name="root"/> has a visible Selected state
    /// (e.g., copying SpriteSwap highlightedSprite when selectedSprite is unset, and tinting ColorTint sliders/toggles).
    /// </summary>
    public static void EnsureSelectedVisuals(GameObject root)
    {
        if (root == null) return;

        root.GetComponentsInChildren(true, SelectableBuffer);
        for (int i = 0; i < SelectableBuffer.Count; i++)
        {
            Selectable s = SelectableBuffer[i];
            if (s == null) continue;

            if (s.transition == Selectable.Transition.SpriteSwap)
            {
                SpriteState state = s.spriteState;
                if (state.selectedSprite == null && state.highlightedSprite != null)
                {
                    state.selectedSprite = state.highlightedSprite;
                    s.spriteState = state;
                }
            }
            else if (s.transition == Selectable.Transition.ColorTint)
            {
                ColorBlock colors = s.colors;
                if (ColorsNearlyEqual(colors.selectedColor, colors.normalColor) ||
                    ColorsNearlyEqual(colors.selectedColor, colors.highlightedColor))
                {
                    colors.selectedColor = DefaultSelectedTint;
                    s.colors = colors;
                }
            }
        }
    }

    /// <summary>
    /// Selects <paramref name="preferred"/> if active and interactable, otherwise the first active interactable
    /// Selectable under <paramref name="root"/>.
    /// </summary>
    public static Selectable SelectFirstSelectable(GameObject root, Selectable preferred = null)
    {
        if (EventSystem.current == null || root == null) return null;

        EnsureSelectedVisuals(root);

        if (IsSelectableValid(preferred))
        {
            EventSystem.current.SetSelectedGameObject(preferred.gameObject);
            return preferred;
        }

        root.GetComponentsInChildren(false, SelectableBuffer);
        for (int i = 0; i < SelectableBuffer.Count; i++)
        {
            Selectable s = SelectableBuffer[i];
            if (IsSelectableValid(s))
            {
                EventSystem.current.SetSelectedGameObject(s.gameObject);
                return s;
            }
        }

        return null;
    }

    public static void ClearSelection()
    {
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    /// <summary>
    /// Re-acquires UI focus under <paramref name="root"/> if nothing valid is currently selected
    /// and the user presses a controller/keyboard navigation or submit input.
    /// </summary>
    public static void EnsureSelectionOnNavigate(GameObject root, Selectable preferred = null)
    {
        if (EventSystem.current == null || root == null || !root.activeInHierarchy) return;

        GameObject current = EventSystem.current.currentSelectedGameObject;
        if (current != null && current.activeInHierarchy)
        {
            Selectable currentSel = current.GetComponent<Selectable>();
            if (IsSelectableValid(currentSel))
            {
                return;
            }
        }

        if (IsNavigationInputActive())
        {
            SelectFirstSelectable(root, preferred);
        }
    }

    public static void SetCanvasGroupInteractable(GameObject root, bool interactable)
    {
        if (root == null) return;
        CanvasGroup cg = root.GetComponent<CanvasGroup>();
        if (cg == null) cg = root.AddComponent<CanvasGroup>();
        cg.interactable = interactable;
        cg.blocksRaycasts = interactable;
    }

    private static bool IsSelectableValid(Selectable s)
    {
        return s != null && s.gameObject.activeInHierarchy && s.IsInteractable() &&
               s.navigation.mode != Navigation.Mode.None;
    }

    private static bool IsNavigationInputActive()
    {
        if (GameInput.WasUISubmitPressedThisFrame())
        {
            return true;
        }

        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            Gamepad pad = pads[i];
            if (pad != null &&
                (pad.leftStick.ReadValue().sqrMagnitude > 0.2f ||
                 pad.dpad.ReadValue().sqrMagnitude > 0.2f))
            {
                return true;
            }
        }

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.upArrowKey.wasPressedThisFrame ||
                kb.downArrowKey.wasPressedThisFrame ||
                kb.leftArrowKey.wasPressedThisFrame ||
                kb.rightArrowKey.wasPressedThisFrame ||
                kb.tabKey.wasPressedThisFrame)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ColorsNearlyEqual(Color a, Color b)
    {
        return Mathf.Abs(a.r - b.r) < 0.06f &&
               Mathf.Abs(a.g - b.g) < 0.06f &&
               Mathf.Abs(a.b - b.b) < 0.06f;
    }
}
