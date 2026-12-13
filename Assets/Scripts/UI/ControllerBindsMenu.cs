using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// <summary>
/// Two-stage input rebinding menu accessible from Settings:
/// 1) Prompts the player to press an input on the device they want to edit.
/// 2) Opens the binds editor for that device, staging all edits in memory so none
///    take effect until saved and the screen is closed.
/// </summary>
public class ControllerBindsMenu : MonoBehaviour
{
    private enum PageState
    {
        Closed,
        DetectDevice,
        EditBinds,
        ListeningForInput,
        ConfirmExit
    }

    private static readonly ControlActionId[] EditableActions =
    {
        ControlActionId.Jump,
        ControlActionId.Sprint,
        ControlActionId.Dive,
        ControlActionId.Crouch,
        ControlActionId.CenterCamera,
        ControlActionId.CameraZoom,
        ControlActionId.Pause,
        ControlActionId.UISubmit,
        ControlActionId.UICancel
    };

    private static ControllerBindsMenu activeInstance;
    public static bool IsOpen => activeInstance != null && activeInstance.state != PageState.Closed;

    private const float CancelHoldDuration = 0.65f;

    private PageState state = PageState.Closed;
    private GameSaveData draftData;
    private bool hasUnsavedChanges;
    private bool savedInSession;

    private bool editingGamepad;
    private GamepadBrand detectedBrand = GamepadBrand.None;
    private Gamepad targetGamepad;
    private ControlActionId listeningAction;
    private float inputReadyUnscaledTime;
    private bool waitingForReleaseBeforeArming;
    private bool holdingCancelControl;
    private float cancelHoldElapsed;
    private string activeGamepadCancelPath = "<Gamepad>/buttonEast";
    private bool prevLeftTriggerDown;
    private bool prevRightTriggerDown;

    private GameObject owningSettingsPanel;
    private Selectable returnSelectable;
    private TMP_FontAsset uiFont;

    private GameObject overlayCanvasObj;
    private GameObject detectPageObj;
    private UnityEngine.UI.Button detectCancelButton;

    private GameObject editPageObj;
    private TMP_Text editHeaderText;
    private TMP_Text disclosureText;
    private readonly List<ActionRowUI> actionRows = new List<ActionRowUI>();
    private readonly List<(UnityEngine.UI.Button button, Outline outline)> focusOutlines = new List<(UnityEngine.UI.Button, Outline)>();
    private UnityEngine.UI.Button saveButton;
    private UnityEngine.UI.Button saveAndExitButton;
    private UnityEngine.UI.Button exitWithoutSavingButton;
    private UnityEngine.UI.Button resetDefaultsButton;

    private GameObject listenModalObj;
    private TMP_Text listenPromptText;
    private UnityEngine.UI.Button listenCancelButton;

    private GameObject confirmModalObj;
    private TMP_Text confirmMessageText;
    private UnityEngine.UI.Button confirmYesButton;
    private UnityEngine.UI.Button confirmNoButton;

    private struct ActionRowUI
    {
        public ControlActionId actionId;
        public UnityEngine.UI.Button button;
        public TMP_Text actionLabel;
        public TMP_Text bindingLabel;
    }

    public static ControllerBindsMenu Open(GameObject settingsPanelRoot, Selectable sourceButton, TMP_FontAsset font = null)
    {
        if (activeInstance == null)
        {
            GameObject host = new GameObject("ControllerBindsMenuHost");
            DontDestroyOnLoad(host);
            activeInstance = host.AddComponent<ControllerBindsMenu>();
        }

        activeInstance.ShowInternal(settingsPanelRoot, sourceButton, font);
        return activeInstance;
    }

    private void Awake()
    {
        if (activeInstance != null && activeInstance != this)
        {
            Destroy(gameObject);
            return;
        }
        activeInstance = this;
    }

    private void OnDestroy()
    {
        if (activeInstance == this)
        {
            activeInstance = null;
        }
        if (overlayCanvasObj != null)
        {
            Destroy(overlayCanvasObj);
            overlayCanvasObj = null;
        }
    }

    private void ShowInternal(GameObject settingsPanelRoot, Selectable sourceButton, TMP_FontAsset font)
    {
        owningSettingsPanel = settingsPanelRoot;
        returnSelectable = sourceButton;
        if (font != null) uiFont = font;
        else if (uiFont == null && settingsPanelRoot != null)
        {
            TMP_Text t = settingsPanelRoot.GetComponentInChildren<TMP_Text>(true);
            if (t != null) uiFont = t.font;
        }

        draftData = SaveSystem.Load(forceReload: true).Clone();
        hasUnsavedChanges = false;
        savedInSession = false;

        EnsureUI();
        overlayCanvasObj.SetActive(true);
        if (owningSettingsPanel != null)
        {
            UIControllerNavigation.SetCanvasGroupInteractable(owningSettingsPanel, false);
        }

        SetPage(PageState.DetectDevice);
    }

    private void SetPage(PageState next)
    {
        state = next;
        detectPageObj.SetActive(next == PageState.DetectDevice);
        editPageObj.SetActive(next == PageState.EditBinds || next == PageState.ListeningForInput || next == PageState.ConfirmExit);
        listenModalObj.SetActive(next == PageState.ListeningForInput);
        confirmModalObj.SetActive(next == PageState.ConfirmExit);

        inputReadyUnscaledTime = Time.unscaledTime + 0.22f;
        SyncPreviousTriggers(targetGamepad);

        switch (next)
        {
            case PageState.DetectDevice:
                UIControllerNavigation.SelectFirstSelectable(detectPageObj, detectCancelButton);
                break;

            case PageState.EditBinds:
                RefreshEditHeaderAndDisclosure();
                RefreshActionRows();
                UIControllerNavigation.SetCanvasGroupInteractable(editPageObj, true);
                UIControllerNavigation.SelectFirstSelectable(editPageObj,
                    actionRows.Count > 0 ? actionRows[0].button : saveAndExitButton);
                break;

            case PageState.ListeningForInput:
                UIControllerNavigation.SetCanvasGroupInteractable(editPageObj, false);
                waitingForReleaseBeforeArming = true;
                holdingCancelControl = false;
                cancelHoldElapsed = 0f;
                string savedCancel = GameInput.GetSavedOrDefaultGamepadPath(ControlActionId.UICancel);
                string defaultCancelPath = detectedBrand == GamepadBrand.Switch
                    ? "<Gamepad>/buttonSouth"
                    : "<Gamepad>/buttonEast";
                activeGamepadCancelPath = (string.IsNullOrEmpty(savedCancel) || savedCancel == "*/{Cancel}")
                    ? defaultCancelPath
                    : savedCancel;
                UpdateListenPromptText(0f);
                // Keep nothing selected so pressing UI Select (e.g. 'A') can be rebound instead of activating Cancel.
                UIControllerNavigation.ClearSelection();
                break;

            case PageState.ConfirmExit:
                UIControllerNavigation.SetCanvasGroupInteractable(editPageObj, false);
                confirmMessageText.text = hasUnsavedChanges
                    ? "Are you sure you want to exit without saving?\n\nUnsaved input changes will be discarded."
                    : "Are you sure you want to exit without saving?";
                UIControllerNavigation.SelectFirstSelectable(confirmModalObj, confirmNoButton);
                break;

            case PageState.Closed:
                if (overlayCanvasObj != null) overlayCanvasObj.SetActive(false);
                if (owningSettingsPanel != null)
                {
                    UIControllerNavigation.SetCanvasGroupInteractable(owningSettingsPanel, true);
                    UIControllerNavigation.SelectFirstSelectable(owningSettingsPanel, returnSelectable);
                }
                break;
        }
    }

    private void Update()
    {
        if (state == PageState.Closed) return;

        RefreshFocusOutlines();

        if (Time.unscaledTime < inputReadyUnscaledTime)
        {
            SyncPreviousTriggers(targetGamepad);
            return;
        }

        switch (state)
        {
            case PageState.DetectDevice:
                UpdateDetectDevice();
                break;

            case PageState.EditBinds:
                if (GameInput.WasUICancelPressedThisFrame() ||
                    (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame))
                {
                    OnExitWithoutSavingClicked();
                    return;
                }
                UIControllerNavigation.EnsureSelectionOnNavigate(editPageObj,
                    actionRows.Count > 0 ? actionRows[0].button : saveAndExitButton);
                break;

            case PageState.ListeningForInput:
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                {
                    UIControllerNavigation.ClearSelection();
                }
                UpdateListenForBind();
                break;

            case PageState.ConfirmExit:
                UIControllerNavigation.EnsureSelectionOnNavigate(confirmModalObj, confirmNoButton);
                break;
        }
    }

    private void UpdateDetectDevice()
    {
        // Escape / Cancel button exits cleanly back to Settings without treating Esc as choosing Keyboard.
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CloseWithoutApplyingUnsaved();
            return;
        }

        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            Gamepad pad = pads[i];
            if (pad != null && HasNewGamepadPress(pad))
            {
                editingGamepad = true;
                targetGamepad = pad;
                detectedBrand = GameInput.DetectBrand(pad);
                SetPage(PageState.EditBinds);
                return;
            }
        }

        bool kbmPressed = HasNewKeyboardNonEscapePress();
        if (!kbmPressed && Mouse.current != null)
        {
            bool anyMouseBtn = Mouse.current.leftButton.wasPressedThisFrame ||
                               Mouse.current.rightButton.wasPressedThisFrame ||
                               Mouse.current.middleButton.wasPressedThisFrame;
            if (anyMouseBtn && !IsPointerOverButton(detectCancelButton))
            {
                kbmPressed = true;
            }
        }

        if (kbmPressed)
        {
            editingGamepad = false;
            detectedBrand = GamepadBrand.None;
            targetGamepad = null;
            SetPage(PageState.EditBinds);
        }
    }

    private void UpdateListenPromptText(float cancelProgress)
    {
        if (listenPromptText == null) return;
        string devLabel = GetDeviceTitle();
        string actLabel = GameInput.GetActionDisplayName(listeningAction);

        if (!editingGamepad)
        {
            listenPromptText.text =
                $"Press any key or mouse button for:\n<b>{actLabel}</b>\n\n" +
                "<size=18><color=#CCCCCC>Click Cancel Rebind to abort.\nChanges will not take place until saved.</color></size>";
            return;
        }

        string cancelBtnName = GameInput.FormatBindingDisplay(activeGamepadCancelPath, detectedBrand);
        string holdStatus = cancelProgress > 0.01f
            ? $"<color=#FFCC44>Cancelling... {Mathf.RoundToInt(cancelProgress * 100f)}%</color>"
            : $"Hold <b>{cancelBtnName}</b> to cancel (tap to bind {cancelBtnName}), or click Cancel / press Esc.";

        listenPromptText.text =
            $"Press any button on <b>{devLabel}</b> for:\n<b>{actLabel}</b>\n\n" +
            $"<size=18><color=#CCCCCC>{holdStatus}\nChanges will not take place until saved.</color></size>";
    }

    private void UpdateListenForBind()
    {
        if (editingGamepad)
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                SetPage(PageState.EditBinds);
                return;
            }

            Gamepad pad = targetGamepad != null && targetGamepad.added ? targetGamepad : Gamepad.current;
            if (pad == null) return;

            if (waitingForReleaseBeforeArming)
            {
                if (!IsAnyGamepadInputHeld(pad))
                {
                    waitingForReleaseBeforeArming = false;
                    SyncPreviousTriggers(pad);
                }
                return;
            }

            bool cancelDown = IsGamepadControlPathHeld(pad, activeGamepadCancelPath);
            if (cancelDown)
            {
                holdingCancelControl = true;
                cancelHoldElapsed += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(cancelHoldElapsed / CancelHoldDuration);
                UpdateListenPromptText(progress);
                if (cancelHoldElapsed >= CancelHoldDuration)
                {
                    SetPage(PageState.EditBinds);
                }
                SyncPreviousTriggers(pad);
                return;
            }
            else if (holdingCancelControl)
            {
                // Released Cancel button before the hold threshold: treat it as a normal tap and bind it!
                holdingCancelControl = false;
                cancelHoldElapsed = 0f;
                StageBindingChange(listeningAction, activeGamepadCancelPath);
                SetPage(PageState.EditBinds);
                return;
            }

            if (TryCaptureGamepadBinding(pad, activeGamepadCancelPath, out string capturedPadPath))
            {
                StageBindingChange(listeningAction, capturedPadPath);
                SetPage(PageState.EditBinds);
            }
            SyncPreviousTriggers(pad);
            return;
        }

        if (waitingForReleaseBeforeArming)
        {
            bool anyMouseDown = Mouse.current != null &&
                                (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed || Mouse.current.middleButton.isPressed);
            bool anyKeyDown = Keyboard.current != null && Keyboard.current.anyKey.isPressed;
            if (!anyMouseDown && !anyKeyDown)
            {
                waitingForReleaseBeforeArming = false;
            }
            return;
        }

        if (TryCaptureKeyboardOrMouseBinding(out string capturedKbmPath))
        {
            StageBindingChange(listeningAction, capturedKbmPath);
            SetPage(PageState.EditBinds);
        }
    }

    private void StageBindingChange(ControlActionId actionId, string newBindingPath)
    {
        ActionBindingEntry entry = SaveSystem.FindOrCreateBinding(draftData, actionId.ToString());
        if (entry == null) return;

        if (editingGamepad)
            entry.gamepadPath = newBindingPath;
        else
            entry.keyboardMousePath = newBindingPath;

        hasUnsavedChanges = true;
    }

    private void OnActionRowClicked(ControlActionId actionId)
    {
        if (state != PageState.EditBinds) return;
        listeningAction = actionId;
        SetPage(PageState.ListeningForInput);
    }

    private void OnSaveClicked()
    {
        SaveSystem.Save(draftData);
        hasUnsavedChanges = false;
        savedInSession = true;
        RefreshEditHeaderAndDisclosure();
        RefreshActionRows();
    }

    private void OnSaveAndExitClicked()
    {
        SaveSystem.Save(draftData);
        hasUnsavedChanges = false;
        savedInSession = true;
        GameInput.ApplySavedBindings();
        SetPage(PageState.Closed);
    }

    private void OnExitWithoutSavingClicked()
    {
        SetPage(PageState.ConfirmExit);
    }

    private void OnResetDefaultsClicked()
    {
        if (draftData?.controlBindings != null)
        {
            for (int i = 0; i < draftData.controlBindings.Count; i++)
            {
                ActionBindingEntry e = draftData.controlBindings[i];
                if (e == null) continue;
                if (editingGamepad) e.gamepadPath = string.Empty;
                else e.keyboardMousePath = string.Empty;
            }
        }
        hasUnsavedChanges = true;
        RefreshEditHeaderAndDisclosure();
        RefreshActionRows();
    }

    private void CloseWithoutApplyingUnsaved()
    {
        hasUnsavedChanges = false;
        if (savedInSession)
        {
            // Only changes explicitly persisted via Save earlier take effect on exit.
            GameInput.ApplySavedBindings();
        }
        SetPage(PageState.Closed);
    }

    private string GetDeviceTitle()
    {
        if (!editingGamepad) return "Keyboard & Mouse";
        switch (detectedBrand)
        {
            case GamepadBrand.PlayStation: return "PlayStation DualSense";
            case GamepadBrand.Switch: return "Nintendo Switch Pro";
            case GamepadBrand.Steam: return "Steam Controller";
            case GamepadBrand.Xbox:
            default: return "Xbox Controller";
        }
    }

    private void RefreshEditHeaderAndDisclosure()
    {
        if (editHeaderText != null)
        {
            editHeaderText.text = $"{GetDeviceTitle()} Binds";
        }

        if (disclosureText != null)
        {
            if (hasUnsavedChanges)
            {
                disclosureText.text = "Changes will not take place until saved.  (Unsaved changes pending)";
                disclosureText.color = new Color(1f, 0.85f, 0.3f, 1f);
            }
            else if (savedInSession)
            {
                disclosureText.text = "Saved to file! Changes will not take place until this screen is closed.";
                disclosureText.color = new Color(0.45f, 0.95f, 0.55f, 1f);
            }
            else
            {
                disclosureText.text = "Changes will not take place until saved.";
                disclosureText.color = new Color(1f, 0.85f, 0.3f, 1f);
            }
        }
    }

    private void RefreshActionRows()
    {
        GameSaveData currentlyActive = SaveSystem.Load(forceReload: false);
        for (int i = 0; i < actionRows.Count; i++)
        {
            ActionRowUI row = actionRows[i];
            string stagedPath = GetDraftPath(row.actionId);
            string activePath = GetPathFromSave(currentlyActive, row.actionId);
            string effectiveStaged = string.IsNullOrEmpty(stagedPath)
                ? GameInput.GetDefaultBindingPath(row.actionId, editingGamepad)
                : stagedPath;

            string display = GameInput.FormatBindingDisplay(effectiveStaged, editingGamepad ? detectedBrand : GamepadBrand.None);
            bool modified = !string.Equals(stagedPath ?? string.Empty, activePath ?? string.Empty, StringComparison.Ordinal);

            row.bindingLabel.text = modified ? $"{display}  *" : display;
            row.bindingLabel.color = modified
                ? new Color(1f, 0.88f, 0.32f, 1f)
                : Color.white;
        }
    }

    private string GetDraftPath(ControlActionId actionId) => GetPathFromSave(draftData, actionId);

    private string GetPathFromSave(GameSaveData data, ControlActionId actionId)
    {
        if (data?.controlBindings == null) return string.Empty;
        string name = actionId.ToString();
        for (int i = 0; i < data.controlBindings.Count; i++)
        {
            ActionBindingEntry e = data.controlBindings[i];
            if (e != null && e.actionId == name)
            {
                return editingGamepad ? (e.gamepadPath ?? string.Empty) : (e.keyboardMousePath ?? string.Empty);
            }
        }
        return string.Empty;
    }

    private bool HasNewGamepadPress(Gamepad pad)
    {
        if (pad.buttonSouth.wasPressedThisFrame ||
            pad.buttonEast.wasPressedThisFrame ||
            pad.buttonWest.wasPressedThisFrame ||
            pad.buttonNorth.wasPressedThisFrame ||
            pad.startButton.wasPressedThisFrame ||
            pad.selectButton.wasPressedThisFrame ||
            pad.leftShoulder.wasPressedThisFrame ||
            pad.rightShoulder.wasPressedThisFrame ||
            pad.leftStickButton.wasPressedThisFrame ||
            pad.rightStickButton.wasPressedThisFrame ||
            pad.dpad.up.wasPressedThisFrame ||
            pad.dpad.down.wasPressedThisFrame ||
            pad.dpad.left.wasPressedThisFrame ||
            pad.dpad.right.wasPressedThisFrame)
        {
            return true;
        }

        if (pad.leftTrigger.ReadValue() >= 0.55f || pad.rightTrigger.ReadValue() >= 0.55f)
        {
            return true;
        }

        return false;
    }

    private static bool HasNewKeyboardNonEscapePress()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || !kb.anyKey.wasPressedThisFrame) return false;
        foreach (KeyControl key in kb.allKeys)
        {
            if (key != null && key != kb.escapeKey && key.wasPressedThisFrame)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsAnyGamepadInputHeld(Gamepad pad)
    {
        if (pad == null) return false;
        return pad.buttonSouth.isPressed ||
               pad.buttonEast.isPressed ||
               pad.buttonWest.isPressed ||
               pad.buttonNorth.isPressed ||
               pad.leftShoulder.isPressed ||
               pad.rightShoulder.isPressed ||
               pad.leftStickButton.isPressed ||
               pad.rightStickButton.isPressed ||
               pad.startButton.isPressed ||
               pad.selectButton.isPressed ||
               pad.dpad.up.isPressed ||
               pad.dpad.down.isPressed ||
               pad.dpad.left.isPressed ||
               pad.dpad.right.isPressed ||
               pad.leftTrigger.ReadValue() >= 0.55f ||
               pad.rightTrigger.ReadValue() >= 0.55f;
    }

    private static bool IsGamepadControlPathHeld(Gamepad pad, string path)
    {
        if (pad == null || string.IsNullOrEmpty(path)) return false;
        switch (path)
        {
            case "<Gamepad>/buttonSouth": return pad.buttonSouth.isPressed;
            case "<Gamepad>/buttonEast": return pad.buttonEast.isPressed;
            case "<Gamepad>/buttonWest": return pad.buttonWest.isPressed;
            case "<Gamepad>/buttonNorth": return pad.buttonNorth.isPressed;
            case "<Gamepad>/leftShoulder": return pad.leftShoulder.isPressed;
            case "<Gamepad>/rightShoulder": return pad.rightShoulder.isPressed;
            case "<Gamepad>/leftStickPress": return pad.leftStickButton.isPressed;
            case "<Gamepad>/rightStickPress": return pad.rightStickButton.isPressed;
            case "<Gamepad>/start": return pad.startButton.isPressed;
            case "<Gamepad>/select": return pad.selectButton.isPressed;
            case "<Gamepad>/dpad/up": return pad.dpad.up.isPressed;
            case "<Gamepad>/dpad/down": return pad.dpad.down.isPressed;
            case "<Gamepad>/dpad/left": return pad.dpad.left.isPressed;
            case "<Gamepad>/dpad/right": return pad.dpad.right.isPressed;
            case "<Gamepad>/leftTrigger": return pad.leftTrigger.ReadValue() >= 0.55f;
            case "<Gamepad>/rightTrigger": return pad.rightTrigger.ReadValue() >= 0.55f;
            default: return false;
        }
    }

    private bool TryCaptureGamepadBinding(Gamepad pad, string excludedHoldPath, out string path)
    {
        path = null;
        if (pad == null) return false;

        if (excludedHoldPath != "<Gamepad>/buttonSouth" && pad.buttonSouth.wasPressedThisFrame) { path = "<Gamepad>/buttonSouth"; return true; }
        if (excludedHoldPath != "<Gamepad>/buttonEast" && pad.buttonEast.wasPressedThisFrame) { path = "<Gamepad>/buttonEast"; return true; }
        if (excludedHoldPath != "<Gamepad>/buttonWest" && pad.buttonWest.wasPressedThisFrame) { path = "<Gamepad>/buttonWest"; return true; }
        if (excludedHoldPath != "<Gamepad>/buttonNorth" && pad.buttonNorth.wasPressedThisFrame) { path = "<Gamepad>/buttonNorth"; return true; }
        if (excludedHoldPath != "<Gamepad>/leftShoulder" && pad.leftShoulder.wasPressedThisFrame) { path = "<Gamepad>/leftShoulder"; return true; }
        if (excludedHoldPath != "<Gamepad>/rightShoulder" && pad.rightShoulder.wasPressedThisFrame) { path = "<Gamepad>/rightShoulder"; return true; }
        if (excludedHoldPath != "<Gamepad>/leftStickPress" && pad.leftStickButton.wasPressedThisFrame) { path = "<Gamepad>/leftStickPress"; return true; }
        if (excludedHoldPath != "<Gamepad>/rightStickPress" && pad.rightStickButton.wasPressedThisFrame) { path = "<Gamepad>/rightStickPress"; return true; }
        if (excludedHoldPath != "<Gamepad>/start" && pad.startButton.wasPressedThisFrame) { path = "<Gamepad>/start"; return true; }
        if (excludedHoldPath != "<Gamepad>/select" && pad.selectButton.wasPressedThisFrame) { path = "<Gamepad>/select"; return true; }
        if (excludedHoldPath != "<Gamepad>/dpad/up" && pad.dpad.up.wasPressedThisFrame) { path = "<Gamepad>/dpad/up"; return true; }
        if (excludedHoldPath != "<Gamepad>/dpad/down" && pad.dpad.down.wasPressedThisFrame) { path = "<Gamepad>/dpad/down"; return true; }
        if (excludedHoldPath != "<Gamepad>/dpad/left" && pad.dpad.left.wasPressedThisFrame) { path = "<Gamepad>/dpad/left"; return true; }
        if (excludedHoldPath != "<Gamepad>/dpad/right" && pad.dpad.right.wasPressedThisFrame) { path = "<Gamepad>/dpad/right"; return true; }

        bool ltDown = pad.leftTrigger.ReadValue() >= 0.55f;
        if (excludedHoldPath != "<Gamepad>/leftTrigger" && ltDown && !prevLeftTriggerDown)
        {
            path = "<Gamepad>/leftTrigger";
            return true;
        }

        bool rtDown = pad.rightTrigger.ReadValue() >= 0.55f;
        if (excludedHoldPath != "<Gamepad>/rightTrigger" && rtDown && !prevRightTriggerDown)
        {
            path = "<Gamepad>/rightTrigger";
            return true;
        }

        return false;
    }

    private void SyncPreviousTriggers(Gamepad pad)
    {
        prevLeftTriggerDown = pad != null && pad.leftTrigger.ReadValue() >= 0.55f;
        prevRightTriggerDown = pad != null && pad.rightTrigger.ReadValue() >= 0.55f;
    }

    private bool TryCaptureKeyboardOrMouseBinding(out string path)
    {
        path = null;
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.anyKey.wasPressedThisFrame)
        {
            foreach (KeyControl key in kb.allKeys)
            {
                if (key == null || !key.wasPressedThisFrame) continue;
                // Ignore Fn/PrintScreen or Windows system keys that shouldn't lock controls.
                if (key == kb.leftMetaKey || key == kb.rightMetaKey) continue;
                path = $"<Keyboard>/{key.name}";
                return true;
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame && !IsPointerOverButton(listenCancelButton))
            {
                path = "<Mouse>/leftButton";
                return true;
            }
            if (mouse.rightButton.wasPressedThisFrame)
            {
                path = "<Mouse>/rightButton";
                return true;
            }
            if (mouse.middleButton.wasPressedThisFrame)
            {
                path = "<Mouse>/middleButton";
                return true;
            }
        }

        return false;
    }

    private static bool IsPointerOverButton(UnityEngine.UI.Button button)
    {
        if (button == null || !button.gameObject.activeInHierarchy || Mouse.current == null) return false;
        RectTransform rt = button.GetComponent<RectTransform>();
        return rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, Mouse.current.position.ReadValue(), null);
    }

    private void EnsureUI()
    {
        if (overlayCanvasObj != null) return;

        overlayCanvasObj = new GameObject("ControllerBindsCanvas");
        DontDestroyOnLoad(overlayCanvasObj);

        Canvas canvas = overlayCanvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 250;

        CanvasScaler scaler = overlayCanvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        overlayCanvasObj.AddComponent<GraphicRaycaster>();

        // Full-screen dimmer backdrop
        GameObject backdrop = CreatePanel("Backdrop", overlayCanvasObj.transform, new Color(0f, 0f, 0f, 0.78f));
        StretchFull(backdrop.GetComponent<RectTransform>());

        BuildDetectDevicePage(backdrop.transform);
        BuildEditBindsPage(backdrop.transform);
        BuildListeningModal(backdrop.transform);
        BuildConfirmExitModal(backdrop.transform);
    }

    private void RefreshFocusOutlines()
    {
        GameObject current = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        for (int i = 0; i < focusOutlines.Count; i++)
        {
            var item = focusOutlines[i];
            if (item.button == null || item.outline == null) continue;
            bool selected = item.button.gameObject == current;
            if (item.outline.enabled != selected) item.outline.enabled = selected;
        }
    }

    private void RegisterFocusOutline(UnityEngine.UI.Button button)
    {
        if (button == null) return;
        Outline outline = button.GetComponent<Outline>();
        if (outline == null) outline = button.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 0.88f, 0.25f, 1f);
        outline.effectDistance = new Vector2(3f, -3f);
        outline.enabled = false;
        focusOutlines.Add((button, outline));
    }

    private void BuildDetectDevicePage(Transform parent)
    {
        detectPageObj = CreatePanel("DetectDevicePage", parent, new Color(0.11f, 0.11f, 0.14f, 0.97f));
        RectTransform rt = detectPageObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(820f, 0f);

        VerticalLayoutGroup layout = detectPageObj.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(40, 40, 36, 36);
        layout.spacing = 20f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = detectPageObj.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TMP_Text title = CreateText("Title", detectPageObj.transform, "Controls", 36f, FontStyles.Bold, Color.white);
        title.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

        TMP_Text prompt = CreateText("Prompt", detectPageObj.transform,
            "Press any button or key on the input device you want to edit...", 26f, FontStyles.Normal, new Color(1f, 0.9f, 0.45f, 1f));
        prompt.gameObject.AddComponent<LayoutElement>().preferredHeight = 74f;

        TMP_Text supported = CreateText("Supported", detectPageObj.transform,
            "Supports Xbox, PlayStation DualSense, Nintendo Switch Pro, Steam Controller, and Keyboard / Mouse", 19f, FontStyles.Normal, new Color(0.78f, 0.78f, 0.82f, 1f));
        supported.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;

        detectCancelButton = CreateButton("CancelButton", detectPageObj.transform, "Cancel (Esc)", 240f, 52f,
            new Color(0.32f, 0.32f, 0.38f, 1f), CloseWithoutApplyingUnsaved);
    }

    private void BuildEditBindsPage(Transform parent)
    {
        editPageObj = CreatePanel("EditBindsPage", parent, new Color(0.10f, 0.10f, 0.13f, 0.98f));
        editPageObj.AddComponent<CanvasGroup>();
        RectTransform rt = editPageObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(980f, 0f);

        VerticalLayoutGroup rootLayout = editPageObj.AddComponent<VerticalLayoutGroup>();
        rootLayout.padding = new RectOffset(34, 34, 24, 24);
        rootLayout.spacing = 12f;
        rootLayout.childAlignment = TextAnchor.UpperCenter;
        rootLayout.childControlWidth = true;
        rootLayout.childControlHeight = true;
        rootLayout.childForceExpandWidth = true;
        rootLayout.childForceExpandHeight = false;

        ContentSizeFitter editFitter = editPageObj.AddComponent<ContentSizeFitter>();
        editFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        editFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        editHeaderText = CreateText("Header", editPageObj.transform, "Controls", 32f, FontStyles.Bold, Color.white);
        editHeaderText.gameObject.AddComponent<LayoutElement>().preferredHeight = 42f;

        // Disclosure banner
        GameObject bannerObj = CreatePanel("DisclosureBanner", editPageObj.transform, new Color(0.22f, 0.17f, 0.06f, 0.95f));
        bannerObj.AddComponent<LayoutElement>().preferredHeight = 44f;
        disclosureText = CreateText("DisclosureText", bannerObj.transform, "Changes will not take place until saved.", 20f, FontStyles.Bold, new Color(1f, 0.85f, 0.3f, 1f));
        StretchFull(disclosureText.rectTransform);

        // Actions list
        GameObject listObj = new GameObject("ActionsList", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        listObj.transform.SetParent(editPageObj.transform, false);
        float listHeight = EditableActions.Length * 44f + Mathf.Max(0, EditableActions.Length - 1) * 6f;
        listObj.GetComponent<LayoutElement>().preferredHeight = listHeight;
        VerticalLayoutGroup listLayout = listObj.GetComponent<VerticalLayoutGroup>();
        listLayout.spacing = 6f;
        listLayout.childControlWidth = true;
        listLayout.childControlHeight = true;
        listLayout.childForceExpandWidth = true;
        listLayout.childForceExpandHeight = false;

        actionRows.Clear();
        for (int i = 0; i < EditableActions.Length; i++)
        {
            ControlActionId actId = EditableActions[i];
            ActionRowUI row = CreateActionRow(listObj.transform, actId);
            actionRows.Add(row);
        }

        // Single clean non-overlapping footer bar: Reset Defaults | Save | Save and Exit | Exit without Saving
        GameObject footerObj = new GameObject("FooterButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        footerObj.transform.SetParent(editPageObj.transform, false);
        footerObj.GetComponent<LayoutElement>().preferredHeight = 58f;
        HorizontalLayoutGroup footerLayout = footerObj.GetComponent<HorizontalLayoutGroup>();
        footerLayout.spacing = 16f;
        footerLayout.childAlignment = TextAnchor.MiddleCenter;
        footerLayout.childControlWidth = true;
        footerLayout.childControlHeight = true;
        footerLayout.childForceExpandWidth = false;
        footerLayout.childForceExpandHeight = false;

        resetDefaultsButton = CreateButton("ResetDefaultsButton", footerObj.transform, "Reset Defaults", 195f, 52f,
            new Color(0.32f, 0.25f, 0.25f, 1f), OnResetDefaultsClicked);
        saveButton = CreateButton("SaveButton", footerObj.transform, "Save", 170f, 52f,
            new Color(0.20f, 0.45f, 0.25f, 1f), OnSaveClicked);
        saveAndExitButton = CreateButton("SaveAndExitButton", footerObj.transform, "Save and Exit", 225f, 52f,
            new Color(0.18f, 0.56f, 0.30f, 1f), OnSaveAndExitClicked);
        exitWithoutSavingButton = CreateButton("ExitWithoutSavingButton", footerObj.transform, "Exit without Saving", 255f, 52f,
            new Color(0.48f, 0.22f, 0.22f, 1f), OnExitWithoutSavingClicked);

        WireEditPageNavigation();
    }

    private ActionRowUI CreateActionRow(Transform parent, ControlActionId actionId)
    {
        GameObject rowObj = CreatePanel($"Row_{actionId}", parent, new Color(0.18f, 0.19f, 0.24f, 1f));
        rowObj.AddComponent<LayoutElement>().preferredHeight = 44f;

        UnityEngine.UI.Button btn = rowObj.AddComponent<UnityEngine.UI.Button>();
        ConfigureSelectableColors(btn, new Color(0.18f, 0.19f, 0.24f, 1f), new Color(0.28f, 0.31f, 0.40f, 1f), new Color(0.85f, 0.65f, 0.18f, 1f));
        RegisterFocusOutline(btn);
        ControlActionId captured = actionId;
        btn.onClick.AddListener(() => OnActionRowClicked(captured));

        HorizontalLayoutGroup rowLayout = rowObj.AddComponent<HorizontalLayoutGroup>();
        rowLayout.padding = new RectOffset(22, 22, 4, 4);
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = true;
        rowLayout.childForceExpandHeight = true;

        TMP_Text leftText = CreateText("ActionName", rowObj.transform, GameInput.GetActionDisplayName(actionId), 22f, FontStyles.Bold, Color.white);
        leftText.alignment = TextAlignmentOptions.Left;

        TMP_Text rightText = CreateText("BindingValue", rowObj.transform, "-", 22f, FontStyles.Normal, Color.white);
        rightText.alignment = TextAlignmentOptions.Right;

        return new ActionRowUI
        {
            actionId = actionId,
            button = btn,
            actionLabel = leftText,
            bindingLabel = rightText
        };
    }

    private void WireEditPageNavigation()
    {
        UnityEngine.UI.Button firstRow = actionRows.Count > 0 ? actionRows[0].button : null;
        UnityEngine.UI.Button lastRow = actionRows.Count > 0 ? actionRows[actionRows.Count - 1].button : null;

        for (int i = 0; i < actionRows.Count; i++)
        {
            Navigation nav = new Navigation { mode = Navigation.Mode.Explicit };
            nav.selectOnUp = i > 0 ? actionRows[i - 1].button : saveAndExitButton;
            nav.selectOnDown = i < actionRows.Count - 1 ? actionRows[i + 1].button : saveAndExitButton;
            actionRows[i].button.navigation = nav;
        }

        Navigation resetNav = new Navigation { mode = Navigation.Mode.Explicit };
        resetNav.selectOnUp = lastRow;
        resetNav.selectOnDown = firstRow;
        resetNav.selectOnLeft = exitWithoutSavingButton;
        resetNav.selectOnRight = saveButton;
        resetDefaultsButton.navigation = resetNav;

        Navigation saveNav = new Navigation { mode = Navigation.Mode.Explicit };
        saveNav.selectOnUp = lastRow;
        saveNav.selectOnDown = firstRow;
        saveNav.selectOnLeft = resetDefaultsButton;
        saveNav.selectOnRight = saveAndExitButton;
        saveButton.navigation = saveNav;

        Navigation saveExitNav = new Navigation { mode = Navigation.Mode.Explicit };
        saveExitNav.selectOnUp = lastRow;
        saveExitNav.selectOnDown = firstRow;
        saveExitNav.selectOnLeft = saveButton;
        saveExitNav.selectOnRight = exitWithoutSavingButton;
        saveAndExitButton.navigation = saveExitNav;

        Navigation exitNav = new Navigation { mode = Navigation.Mode.Explicit };
        exitNav.selectOnUp = lastRow;
        exitNav.selectOnDown = firstRow;
        exitNav.selectOnLeft = saveAndExitButton;
        exitNav.selectOnRight = resetDefaultsButton;
        exitWithoutSavingButton.navigation = exitNav;
    }

    private void BuildListeningModal(Transform parent)
    {
        listenModalObj = CreatePanel("ListeningModal", parent, new Color(0.08f, 0.09f, 0.12f, 0.98f));
        RectTransform rt = listenModalObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(680f, 0f);

        VerticalLayoutGroup layout = listenModalObj.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(32, 32, 30, 30);
        layout.spacing = 22f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = listenModalObj.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        listenPromptText = CreateText("ListenPrompt", listenModalObj.transform, "Press any button...", 25f, FontStyles.Normal, Color.white);
        listenPromptText.gameObject.AddComponent<LayoutElement>().preferredHeight = 135f;

        listenCancelButton = CreateButton("CancelListenButton", listenModalObj.transform, "Cancel Rebind", 240f, 50f,
            new Color(0.35f, 0.35f, 0.42f, 1f), () => SetPage(PageState.EditBinds));
        listenCancelButton.navigation = new Navigation { mode = Navigation.Mode.None };
    }

    private void BuildConfirmExitModal(Transform parent)
    {
        confirmModalObj = CreatePanel("ConfirmExitModal", parent, new Color(0.11f, 0.09f, 0.11f, 0.99f));
        RectTransform rt = confirmModalObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(640f, 0f);

        VerticalLayoutGroup layout = confirmModalObj.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(34, 34, 30, 30);
        layout.spacing = 22f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = confirmModalObj.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        confirmMessageText = CreateText("ConfirmMessage", confirmModalObj.transform,
            "Are you sure you want to exit without saving?", 25f, FontStyles.Bold, Color.white);
        confirmMessageText.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;

        GameObject row = new GameObject("ConfirmButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(confirmModalObj.transform, false);
        row.GetComponent<LayoutElement>().preferredHeight = 58f;
        HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 24f;
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        confirmYesButton = CreateButton("ConfirmYesButton", row.transform, "Yes, Exit", 220f, 54f,
            new Color(0.55f, 0.22f, 0.22f, 1f), CloseWithoutApplyingUnsaved);
        confirmNoButton = CreateButton("ConfirmNoButton", row.transform, "No, Go Back", 220f, 54f,
            new Color(0.24f, 0.42f, 0.28f, 1f), () => SetPage(PageState.EditBinds));

        Navigation yesNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirmNoButton, selectOnLeft = confirmNoButton };
        confirmYesButton.navigation = yesNav;
        Navigation noNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = confirmYesButton, selectOnRight = confirmYesButton };
        confirmNoButton.navigation = noNav;
    }

    private GameObject CreatePanel(string objName, Transform parent, Color bgColor)
    {
        GameObject obj = new GameObject(objName, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        Image img = obj.GetComponent<Image>();
        img.color = bgColor;
        return obj;
    }

    private TMP_Text CreateText(string objName, Transform parent, string text, float fontSize, FontStyles style, Color color)
    {
        GameObject obj = new GameObject(objName, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) tmp.font = uiFont;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        return tmp;
    }

    private UnityEngine.UI.Button CreateButton(string objName, Transform parent, string label, float width, float height, Color baseColor, UnityEngine.Events.UnityAction onClick)
    {
        GameObject btnObj = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button), typeof(LayoutElement));
        btnObj.transform.SetParent(parent, false);

        RectTransform rt = btnObj.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);

        LayoutElement le = btnObj.GetComponent<LayoutElement>();
        le.preferredWidth = width;
        le.preferredHeight = height;

        UnityEngine.UI.Button btn = btnObj.GetComponent<UnityEngine.UI.Button>();
        ConfigureSelectableColors(btn, baseColor, baseColor * 1.25f, new Color(0.95f, 0.72f, 0.20f, 1f));
        RegisterFocusOutline(btn);
        btn.onClick.AddListener(onClick);

        TMP_Text tmp = CreateText("Label", btnObj.transform, label, 20f, FontStyles.Bold, Color.white);
        StretchFull(tmp.rectTransform);

        return btn;
    }

    private static void ConfigureSelectableColors(Selectable sel, Color normal, Color hover, Color selected)
    {
        sel.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = sel.colors;
        cb.normalColor = normal;
        cb.highlightedColor = hover;
        cb.selectedColor = selected;
        cb.pressedColor = normal * 0.85f;
        cb.colorMultiplier = 1f;
        sel.colors = cb;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
    }
}
