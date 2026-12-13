using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

public enum ControlActionId
{
    Jump,
    Dive,
    Crouch,
    Sprint,
    CenterCamera,
    CameraZoom,
    Pause,
    UISubmit,
    UICancel
}

public enum GamepadBrand
{
    None,
    Xbox,
    PlayStation,
    Switch,
    Steam,
    Generic
}

/// <summary>
/// Centralized UnityEngine.InputSystem bindings for gameplay, camera, and pause/UI actions.
/// Supports Xbox One/Series, PlayStation DualSense, Nintendo Switch Pro, and Steam controllers
/// alongside existing keyboard and mouse controls.
/// </summary>
public static class GameInput
{
    private static bool initialized;
    private static bool lastUsedGamepad;
    private static GamepadBrand lastGamepadBrand = GamepadBrand.None;
    private static int suppressGameplayUntilFrame = -1;

    private static InputAction moveAction;
    private static InputAction lookStickAction;
    private static InputAction jumpAction;
    private static InputAction diveAction;
    private static InputAction crouchAction;
    private static InputAction sprintAction;
    private static InputAction centerCameraAction;
    private static InputAction cameraZoomAction;
    private static InputAction pauseAction;
    private static InputAction uiSubmitAction;
    private static InputAction uiCancelAction;

    private static GameSaveData activeBindingsData;
    private static InputActionReference customSubmitRef;
    private static InputActionReference customCancelRef;
    private static InputSystemUIInputModule hookedUIModule;
    private static InputActionReference defaultEventSubmitRef;
    private static InputActionReference defaultEventCancelRef;

    public static int BindingsVersion { get; private set; }
    public static event Action OnBindingsApplied;

    public static bool LastUsedGamepad
    {
        get
        {
            EnsureInitialized();
            return lastUsedGamepad;
        }
    }

    public static GamepadBrand LastGamepadBrand
    {
        get
        {
            EnsureInitialized();
            if (lastGamepadBrand == GamepadBrand.None && Gamepad.current != null)
            {
                return DetectBrand(Gamepad.current);
            }
            return lastGamepadBrand;
        }
    }

    /// <summary>Human-readable UI Confirm/Submit button label for the active input device.</summary>
    public static string GetUISubmitLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.UISubmit, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "Click" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        return GetEffectiveGamepadDisplay(ControlActionId.UISubmit, LastGamepadBrand);
    }

    /// <summary>Human-readable UI Cancel/Back button label for the active input device.</summary>
    public static string GetUICancelLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.UICancel, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "Esc" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        return GetEffectiveGamepadDisplay(ControlActionId.UICancel, LastGamepadBrand);
    }

    /// <summary>Human-readable Pause / Start button label for the active input device.</summary>
    public static string GetPauseLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.Pause, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "Esc" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        return GetEffectiveGamepadDisplay(ControlActionId.Pause, LastGamepadBrand);
    }

    public static string GetJumpLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.Jump, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "Space" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        return GetEffectiveGamepadDisplay(ControlActionId.Jump, LastGamepadBrand);
    }

    public static string GetDiveLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.Dive, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "E" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        return GetEffectiveGamepadDisplay(ControlActionId.Dive, LastGamepadBrand);
    }

    public static string GetSprintLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.Sprint, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "Shift" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        return GetEffectiveGamepadDisplay(ControlActionId.Sprint, LastGamepadBrand);
    }

    public static string GetCrouchLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.Crouch, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "Ctrl" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        string customPad = GetSavedBindingPath(ControlActionId.Crouch, gamepad: true);
        if (!string.IsNullOrEmpty(customPad))
        {
            return FormatBindingDisplay(customPad, LastGamepadBrand);
        }
        switch (LastGamepadBrand)
        {
            case GamepadBrand.PlayStation: return "L2 / R2";
            case GamepadBrand.Switch: return "ZL / ZR";
            case GamepadBrand.Steam: return "LT / RT";
            case GamepadBrand.Xbox:
            default: return "LT / RT";
        }
    }

    public static string GetCenterCameraLabel()
    {
        if (!LastUsedGamepad)
        {
            string custom = GetSavedBindingPath(ControlActionId.CenterCamera, gamepad: false);
            return string.IsNullOrEmpty(custom) ? "R / Middle Click" : FormatBindingDisplay(custom, GamepadBrand.None);
        }
        string customPad = GetSavedBindingPath(ControlActionId.CenterCamera, gamepad: true);
        if (!string.IsNullOrEmpty(customPad))
        {
            return FormatBindingDisplay(customPad, LastGamepadBrand);
        }
        switch (LastGamepadBrand)
        {
            case GamepadBrand.PlayStation: return "L1 / R1 / R3";
            case GamepadBrand.Switch: return "L / R / R-Stick";
            case GamepadBrand.Steam: return "LB / RB / R-Pad Click";
            case GamepadBrand.Xbox:
            default: return "LB / RB / R-Stick";
        }
    }

    public static string GetActionDisplayName(ControlActionId id)
    {
        switch (id)
        {
            case ControlActionId.Jump: return "Jump / Double Jump";
            case ControlActionId.Sprint: return "Sprint / Dash";
            case ControlActionId.Dive: return "Dive";
            case ControlActionId.Crouch: return "Crouch";
            case ControlActionId.CenterCamera: return "Center Camera";
            case ControlActionId.CameraZoom: return "Camera Zoom";
            case ControlActionId.Pause: return "Pause";
            case ControlActionId.UISubmit: return "UI Select / Confirm";
            case ControlActionId.UICancel: return "UI Back / Cancel";
            default: return id.ToString();
        }
    }

    public static string GetDefaultBindingPath(ControlActionId id, bool gamepad)
    {
        if (gamepad)
        {
            switch (id)
            {
                case ControlActionId.Jump: return "<Gamepad>/buttonSouth";
                case ControlActionId.Dive: return "<Gamepad>/buttonWest";
                case ControlActionId.Crouch: return "<Gamepad>/leftTrigger";
                case ControlActionId.Sprint: return "<Gamepad>/buttonEast";
                case ControlActionId.CenterCamera: return "<Gamepad>/leftShoulder";
                case ControlActionId.CameraZoom: return "<Gamepad>/buttonNorth";
                case ControlActionId.Pause: return "<Gamepad>/start";
                case ControlActionId.UISubmit: return "*/{Submit}";
                case ControlActionId.UICancel: return "*/{Cancel}";
                default: return string.Empty;
            }
        }

        switch (id)
        {
            case ControlActionId.Jump: return "<Keyboard>/space";
            case ControlActionId.Dive: return "<Keyboard>/e";
            case ControlActionId.Crouch: return "<Keyboard>/leftCtrl";
            case ControlActionId.Sprint: return "<Keyboard>/leftShift";
            case ControlActionId.CenterCamera: return "<Keyboard>/r";
            case ControlActionId.CameraZoom: return "<Keyboard>/z";
            case ControlActionId.Pause: return "<Keyboard>/escape";
            case ControlActionId.UISubmit: return "<Keyboard>/enter";
            case ControlActionId.UICancel: return "<Keyboard>/escape";
            default: return string.Empty;
        }
    }

    public static string GetSavedOrDefaultGamepadPath(ControlActionId id)
    {
        string path = GetSavedBindingPath(id, gamepad: true);
        if (string.IsNullOrEmpty(path)) path = GetDefaultBindingPath(id, gamepad: true);
        return path;
    }

    public static string GetEffectiveGamepadDisplay(ControlActionId id, GamepadBrand brand)
    {
        string path = GetSavedBindingPath(id, gamepad: true);
        if (string.IsNullOrEmpty(path)) path = GetDefaultBindingPath(id, gamepad: true);
        return FormatBindingDisplay(path, brand);
    }

    public static string FormatBindingDisplay(string path, GamepadBrand brand)
    {
        if (string.IsNullOrEmpty(path)) return "Unbound";

        if (path == "*/{Submit}")
        {
            return brand == GamepadBrand.PlayStation ? "X" : "A";
        }
        if (path == "*/{Cancel}")
        {
            return brand == GamepadBrand.PlayStation ? "Circle" : "B";
        }

        if (path.StartsWith("<Gamepad>/", StringComparison.OrdinalIgnoreCase))
        {
            string control = path.Substring("<Gamepad>/".Length);
            switch (control)
            {
                case "buttonSouth":
                    if (brand == GamepadBrand.PlayStation) return "X";
                    if (brand == GamepadBrand.Switch) return "B";
                    return "A";
                case "buttonEast":
                    if (brand == GamepadBrand.PlayStation) return "Circle";
                    if (brand == GamepadBrand.Switch) return "A";
                    return "B";
                case "buttonWest":
                    if (brand == GamepadBrand.PlayStation) return "Square";
                    if (brand == GamepadBrand.Switch) return "Y";
                    return "X";
                case "buttonNorth":
                    if (brand == GamepadBrand.PlayStation) return "Triangle";
                    if (brand == GamepadBrand.Switch) return "X";
                    return "Y";
                case "leftShoulder":
                    if (brand == GamepadBrand.PlayStation) return "L1";
                    if (brand == GamepadBrand.Switch) return "L";
                    return "LB";
                case "rightShoulder":
                    if (brand == GamepadBrand.PlayStation) return "R1";
                    if (brand == GamepadBrand.Switch) return "R";
                    return "RB";
                case "leftTrigger":
                    if (brand == GamepadBrand.PlayStation) return "L2";
                    if (brand == GamepadBrand.Switch) return "ZL";
                    return "LT";
                case "rightTrigger":
                    if (brand == GamepadBrand.PlayStation) return "R2";
                    if (brand == GamepadBrand.Switch) return "ZR";
                    return "RT";
                case "leftStickPress":
                    return brand == GamepadBrand.PlayStation ? "L3" : "L-Stick";
                case "rightStickPress":
                    if (brand == GamepadBrand.PlayStation) return "R3";
                    if (brand == GamepadBrand.Steam) return "R-Pad Click";
                    return "R-Stick";
                case "start":
                    if (brand == GamepadBrand.PlayStation) return "Options";
                    if (brand == GamepadBrand.Switch) return "+";
                    if (brand == GamepadBrand.Steam) return "Start";
                    return "Menu";
                case "select":
                    if (brand == GamepadBrand.PlayStation) return "Create";
                    if (brand == GamepadBrand.Switch) return "-";
                    if (brand == GamepadBrand.Steam) return "Back";
                    return "View";
                case "dpad/up": return brand == GamepadBrand.Steam ? "L-Pad Up" : "D-Pad Up";
                case "dpad/down": return brand == GamepadBrand.Steam ? "L-Pad Down" : "D-Pad Down";
                case "dpad/left": return brand == GamepadBrand.Steam ? "L-Pad Left" : "D-Pad Left";
                case "dpad/right": return brand == GamepadBrand.Steam ? "L-Pad Right" : "D-Pad Right";
                default: return control;
            }
        }

        if (path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase))
        {
            string key = path.Substring("<Keyboard>/".Length);
            switch (key)
            {
                case "space": return "Space";
                case "enter": return "Enter";
                case "numpadEnter": return "Num Enter";
                case "escape": return "Esc";
                case "leftShift": return "Left Shift";
                case "rightShift": return "Right Shift";
                case "leftCtrl": return "Left Ctrl";
                case "rightCtrl": return "Right Ctrl";
                case "leftAlt": return "Left Alt";
                case "rightAlt": return "Right Alt";
                case "upArrow": return "Up Arrow";
                case "downArrow": return "Down Arrow";
                case "leftArrow": return "Left Arrow";
                case "rightArrow": return "Right Arrow";
                default:
                    return key.Length == 1 ? key.ToUpperInvariant() : char.ToUpperInvariant(key[0]) + key.Substring(1);
            }
        }

        if (path.StartsWith("<Mouse>/", StringComparison.OrdinalIgnoreCase))
        {
            string btn = path.Substring("<Mouse>/".Length);
            switch (btn)
            {
                case "leftButton": return "Left Click";
                case "rightButton": return "Right Click";
                case "middleButton": return "Middle Click";
                default: return btn;
            }
        }

        return path;
    }

    private static string GetSavedBindingPath(ControlActionId id, bool gamepad)
    {
        EnsureInitialized();
        if (activeBindingsData?.controlBindings == null) return null;
        string name = id.ToString();
        for (int i = 0; i < activeBindingsData.controlBindings.Count; i++)
        {
            ActionBindingEntry e = activeBindingsData.controlBindings[i];
            if (e != null && e.actionId == name)
            {
                return gamepad ? e.gamepadPath : e.keyboardMousePath;
            }
        }
        return null;
    }

    private static bool HasCustomBinding(ControlActionId id, bool gamepad)
    {
        return !string.IsNullOrEmpty(GetSavedBindingPath(id, gamepad));
    }

    private static readonly Dictionary<KeyCode, Key> KeyCodeMap = new Dictionary<KeyCode, Key>
    {
        { KeyCode.Space, Key.Space },
        { KeyCode.Return, Key.Enter },
        { KeyCode.KeypadEnter, Key.NumpadEnter },
        { KeyCode.Tab, Key.Tab },
        { KeyCode.Escape, Key.Escape },
        { KeyCode.Backspace, Key.Backspace },
        { KeyCode.LeftShift, Key.LeftShift },
        { KeyCode.RightShift, Key.RightShift },
        { KeyCode.LeftControl, Key.LeftCtrl },
        { KeyCode.RightControl, Key.RightCtrl },
        { KeyCode.LeftAlt, Key.LeftAlt },
        { KeyCode.RightAlt, Key.RightAlt },
        { KeyCode.UpArrow, Key.UpArrow },
        { KeyCode.DownArrow, Key.DownArrow },
        { KeyCode.LeftArrow, Key.LeftArrow },
        { KeyCode.RightArrow, Key.RightArrow },
        { KeyCode.Alpha0, Key.Digit0 },
        { KeyCode.Alpha1, Key.Digit1 },
        { KeyCode.Alpha2, Key.Digit2 },
        { KeyCode.Alpha3, Key.Digit3 },
        { KeyCode.Alpha4, Key.Digit4 },
        { KeyCode.Alpha5, Key.Digit5 },
        { KeyCode.Alpha6, Key.Digit6 },
        { KeyCode.Alpha7, Key.Digit7 },
        { KeyCode.Alpha8, Key.Digit8 },
        { KeyCode.Alpha9, Key.Digit9 },
        { KeyCode.A, Key.A }, { KeyCode.B, Key.B }, { KeyCode.C, Key.C }, { KeyCode.D, Key.D },
        { KeyCode.E, Key.E }, { KeyCode.F, Key.F }, { KeyCode.G, Key.G }, { KeyCode.H, Key.H },
        { KeyCode.I, Key.I }, { KeyCode.J, Key.J }, { KeyCode.K, Key.K }, { KeyCode.L, Key.L },
        { KeyCode.M, Key.M }, { KeyCode.N, Key.N }, { KeyCode.O, Key.O }, { KeyCode.P, Key.P },
        { KeyCode.Q, Key.Q }, { KeyCode.R, Key.R }, { KeyCode.S, Key.S }, { KeyCode.T, Key.T },
        { KeyCode.U, Key.U }, { KeyCode.V, Key.V }, { KeyCode.W, Key.W }, { KeyCode.X, Key.X },
        { KeyCode.Y, Key.Y }, { KeyCode.Z, Key.Z },
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        InputSystem.onAfterUpdate -= UpdateLastUsedDevice;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        DisposeActions();
        initialized = false;
        lastUsedGamepad = false;
        lastGamepadBrand = GamepadBrand.None;
        suppressGameplayUntilFrame = -1;
        activeBindingsData = null;
        hookedUIModule = null;
        defaultEventSubmitRef = null;
        defaultEventCancelRef = null;
        BindingsVersion = 0;
        gamepadZoomStickMovedWhileHeld = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitOnSceneLoad()
    {
        EnsureInitialized();
        SyncEventSystemUIModule();
    }

    private static void HandleSceneLoaded(Scene _, LoadSceneMode __)
    {
        SyncEventSystemUIModule();
    }

    private static void DisposeActions()
    {
        moveAction?.Disable(); moveAction?.Dispose(); moveAction = null;
        lookStickAction?.Disable(); lookStickAction?.Dispose(); lookStickAction = null;
        jumpAction?.Disable(); jumpAction?.Dispose(); jumpAction = null;
        diveAction?.Disable(); diveAction?.Dispose(); diveAction = null;
        crouchAction?.Disable(); crouchAction?.Dispose(); crouchAction = null;
        sprintAction?.Disable(); sprintAction?.Dispose(); sprintAction = null;
        centerCameraAction?.Disable(); centerCameraAction?.Dispose(); centerCameraAction = null;
        cameraZoomAction?.Disable(); cameraZoomAction?.Dispose(); cameraZoomAction = null;
        pauseAction?.Disable(); pauseAction?.Dispose(); pauseAction = null;
        uiSubmitAction?.Disable(); uiSubmitAction?.Dispose(); uiSubmitAction = null;
        uiCancelAction?.Disable(); uiCancelAction?.Dispose(); uiCancelAction = null;
        if (customSubmitRef != null) { UnityEngine.Object.Destroy(customSubmitRef); customSubmitRef = null; }
        if (customCancelRef != null) { UnityEngine.Object.Destroy(customCancelRef); customCancelRef = null; }
    }

    private static void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        InputSystem.onAfterUpdate -= UpdateLastUsedDevice;
        InputSystem.onAfterUpdate += UpdateLastUsedDevice;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        ApplySavedBindings();
    }

    /// <summary>
    /// Reloads persisted bindings from SaveSystem and rebuilds active InputActions and UI navigation bindings.
    /// Deliberately NOT called mid-edit so changes wait until the user saves and exits the binds screen.
    /// </summary>
    public static void ApplySavedBindings()
    {
        initialized = true;
        activeBindingsData = SaveSystem.Load(forceReload: false).Clone();

        DisposeActions();

        moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        moveAction.AddBinding("<Gamepad>/leftStick").WithProcessor("StickDeadzone");
        moveAction.AddBinding("<Gamepad>/dpad");
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/s")
            .With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/a")
            .With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/d")
            .With("Right", "<Keyboard>/rightArrow");
        moveAction.Enable();

        lookStickAction = new InputAction("LookStick", InputActionType.Value, expectedControlType: "Vector2");
        lookStickAction.AddBinding("<Gamepad>/rightStick").WithProcessor("StickDeadzone");
        lookStickAction.Enable();

        jumpAction = BuildButtonAction("Jump", ControlActionId.Jump,
            new[] { "<Gamepad>/buttonSouth" },
            new[] { "<Keyboard>/space" });

        diveAction = BuildButtonAction("Dive", ControlActionId.Dive,
            new[] { "<Gamepad>/buttonWest" },
            new[] { "<Keyboard>/e" });

        crouchAction = BuildButtonAction("Crouch", ControlActionId.Crouch,
            new[] { "<Gamepad>/leftTrigger", "<Gamepad>/rightTrigger" },
            new[] { "<Keyboard>/leftCtrl", "<Keyboard>/c" });

        sprintAction = BuildButtonAction("Sprint", ControlActionId.Sprint,
            new[] { "<Gamepad>/buttonEast" },
            new[] { "<Keyboard>/leftShift" });

        centerCameraAction = BuildButtonAction("CenterCamera", ControlActionId.CenterCamera,
            new[] { "<Gamepad>/leftShoulder", "<Gamepad>/rightShoulder", "<Gamepad>/rightStickPress" },
            new[] { "<Keyboard>/r", "<Mouse>/middleButton" });

        cameraZoomAction = BuildButtonAction("CameraZoom", ControlActionId.CameraZoom,
            new[] { "<Gamepad>/buttonNorth" },
            new[] { "<Keyboard>/z" });

        pauseAction = BuildButtonAction("Pause", ControlActionId.Pause,
            new[] { "<Gamepad>/start" },
            new[] { "<Keyboard>/escape" });

        uiSubmitAction = BuildUIAction("UISubmit", ControlActionId.UISubmit, "*/{Submit}");
        uiCancelAction = BuildUIAction("UICancel", ControlActionId.UICancel, "*/{Cancel}");

        BindingsVersion++;
        SyncEventSystemUIModule();
        OnBindingsApplied?.Invoke();
    }

    private static InputAction BuildButtonAction(string name, ControlActionId id, string[] defaultPadPaths, string[] defaultKbmPaths)
    {
        InputAction action = new InputAction(name, InputActionType.Button);
        string customPad = GetSavedBindingPathFromData(activeBindingsData, id, gamepad: true);
        string customKbm = GetSavedBindingPathFromData(activeBindingsData, id, gamepad: false);

        if (!string.IsNullOrEmpty(customPad))
        {
            AddBindingWithTriggerSupport(action, customPad);
        }
        else if (defaultPadPaths != null)
        {
            for (int i = 0; i < defaultPadPaths.Length; i++)
            {
                AddBindingWithTriggerSupport(action, defaultPadPaths[i]);
            }
        }

        if (!string.IsNullOrEmpty(customKbm))
        {
            AddBindingWithTriggerSupport(action, customKbm);
        }
        else if (defaultKbmPaths != null)
        {
            for (int i = 0; i < defaultKbmPaths.Length; i++)
            {
                AddBindingWithTriggerSupport(action, defaultKbmPaths[i]);
            }
        }

        action.Enable();
        return action;
    }

    private static InputAction BuildUIAction(string name, ControlActionId id, string defaultSystemBinding)
    {
        InputAction action = new InputAction(name, InputActionType.Button);
        string customPad = GetSavedBindingPathFromData(activeBindingsData, id, gamepad: true);
        string customKbm = GetSavedBindingPathFromData(activeBindingsData, id, gamepad: false);

        if (string.IsNullOrEmpty(customPad) && string.IsNullOrEmpty(customKbm))
        {
            action.AddBinding(defaultSystemBinding);
        }
        else
        {
            if (!string.IsNullOrEmpty(customPad))
                AddBindingWithTriggerSupport(action, customPad);
            else
                action.AddBinding(id == ControlActionId.UISubmit ? "<Gamepad>/buttonSouth" : "<Gamepad>/buttonEast");

            if (!string.IsNullOrEmpty(customKbm))
                AddBindingWithTriggerSupport(action, customKbm);
            else
                action.AddBinding(id == ControlActionId.UISubmit ? "<Keyboard>/enter" : "<Keyboard>/escape");
        }

        action.Enable();
        return action;
    }

    private static void AddBindingWithTriggerSupport(InputAction action, string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (path.EndsWith("Trigger", StringComparison.OrdinalIgnoreCase))
        {
            action.AddBinding(path).WithProcessor("Scale(factor=2)");
        }
        else
        {
            action.AddBinding(path);
        }
    }

    private static string GetSavedBindingPathFromData(GameSaveData data, ControlActionId id, bool gamepad)
    {
        if (data?.controlBindings == null) return null;
        string name = id.ToString();
        for (int i = 0; i < data.controlBindings.Count; i++)
        {
            ActionBindingEntry e = data.controlBindings[i];
            if (e != null && e.actionId == name)
            {
                return gamepad ? e.gamepadPath : e.keyboardMousePath;
            }
        }
        return null;
    }

    private static void SyncEventSystemUIModule()
    {
        if (EventSystem.current == null) return;
        InputSystemUIInputModule uiModule = EventSystem.current.GetComponent<InputSystemUIInputModule>();
        if (uiModule == null) return;

        if (hookedUIModule != uiModule)
        {
            hookedUIModule = uiModule;
            defaultEventSubmitRef = uiModule.submit;
            defaultEventCancelRef = uiModule.cancel;
        }

        bool customSubmit = HasCustomBinding(ControlActionId.UISubmit, gamepad: true) ||
                            HasCustomBinding(ControlActionId.UISubmit, gamepad: false);
        if (customSubmit && uiSubmitAction != null)
        {
            if (customSubmitRef == null) customSubmitRef = InputActionReference.Create(uiSubmitAction);
            uiModule.submit = customSubmitRef;
        }
        else if (defaultEventSubmitRef != null)
        {
            uiModule.submit = defaultEventSubmitRef;
        }

        bool customCancel = HasCustomBinding(ControlActionId.UICancel, gamepad: true) ||
                            HasCustomBinding(ControlActionId.UICancel, gamepad: false);
        if (customCancel && uiCancelAction != null)
        {
            if (customCancelRef == null) customCancelRef = InputActionReference.Create(uiCancelAction);
            uiModule.cancel = customCancelRef;
        }
        else if (defaultEventCancelRef != null)
        {
            uiModule.cancel = defaultEventCancelRef;
        }
    }

    private static void UpdateLastUsedDevice()
    {
        if (HasKeyboardOrMouseActivity())
        {
            lastUsedGamepad = false;
            return;
        }

        Gamepad activePad = FindActiveGamepad();
        if (activePad != null)
        {
            lastUsedGamepad = true;
            lastGamepadBrand = DetectBrand(activePad);
        }
    }

    public static GamepadBrand DetectBrand(Gamepad pad)
    {
        if (pad == null) return GamepadBrand.None;

        if (pad is DualShockGamepad) return GamepadBrand.PlayStation;

        string layout = pad.layout ?? string.Empty;
        string name = pad.name ?? string.Empty;
        string displayName = pad.displayName ?? string.Empty;
        string typeName = pad.GetType().Name;
        string manufacturer = pad.description.manufacturer ?? string.Empty;
        string product = pad.description.product ?? string.Empty;
        string interfaceName = pad.description.interfaceName ?? string.Empty;
        string capabilities = pad.description.capabilities ?? string.Empty;

        // Detect Steam Controller / Valve Steam Virtual Gamepad (VID 0x28DE / 10462)
        if (ContainsAnyIgnoreCase(product, "Steam", "Valve", "Neptune") ||
            ContainsAnyIgnoreCase(manufacturer, "Valve", "Steam") ||
            ContainsAnyIgnoreCase(layout, "Steam") ||
            ContainsAnyIgnoreCase(displayName, "Steam") ||
            ContainsAnyIgnoreCase(name, "Steam") ||
            ContainsAnyIgnoreCase(interfaceName, "Steam") ||
            ContainsAnyIgnoreCase(capabilities, "\"vendorId\":10462", "28de"))
        {
            return GamepadBrand.Steam;
        }

        if (typeName.IndexOf("SwitchPro", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layout.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0 ||
            manufacturer.IndexOf("Nintendo", StringComparison.OrdinalIgnoreCase) >= 0 ||
            product.IndexOf("Pro Controller", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return GamepadBrand.Switch;
        }

        if (layout.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layout.IndexOf("DualShock", StringComparison.OrdinalIgnoreCase) >= 0 ||
            manufacturer.IndexOf("Sony", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return GamepadBrand.PlayStation;
        }

        return GamepadBrand.Xbox;
    }

    private static bool ContainsAnyIgnoreCase(string source, params string[] needles)
    {
        if (string.IsNullOrEmpty(source) || needles == null) return false;
        for (int i = 0; i < needles.Length; i++)
        {
            if (!string.IsNullOrEmpty(needles[i]) &&
                source.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasKeyboardOrMouseActivity()
    {
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
            return true;

        if (Mouse.current != null &&
            (Mouse.current.leftButton.wasPressedThisFrame ||
             Mouse.current.rightButton.wasPressedThisFrame ||
             Mouse.current.middleButton.wasPressedThisFrame ||
             Mouse.current.delta.ReadValue().sqrMagnitude > 4f ||
             Mathf.Abs(Mouse.current.scroll.ReadValue().y) > 0.1f))
            return true;

        return false;
    }

    private static Gamepad FindActiveGamepad()
    {
        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            Gamepad pad = pads[i];
            if (pad != null && IsGamepadActive(pad))
            {
                return pad;
            }
        }
        return null;
    }

    private static bool IsGamepadActive(Gamepad pad)
    {
        return pad.buttonSouth.wasPressedThisFrame ||
               pad.buttonEast.wasPressedThisFrame ||
               pad.buttonWest.wasPressedThisFrame ||
               pad.buttonNorth.wasPressedThisFrame ||
               pad.startButton.wasPressedThisFrame ||
               pad.selectButton.wasPressedThisFrame ||
               pad.leftShoulder.wasPressedThisFrame ||
               pad.rightShoulder.wasPressedThisFrame ||
               pad.leftStickButton.wasPressedThisFrame ||
               pad.rightStickButton.wasPressedThisFrame ||
               pad.leftTrigger.isPressed ||
               pad.rightTrigger.isPressed ||
               pad.dpad.ReadValue().sqrMagnitude > 0.1f ||
               pad.leftStick.ReadValue().sqrMagnitude > 0.06f ||
               pad.rightStick.ReadValue().sqrMagnitude > 0.06f;
    }

    public static void SuppressGameplayInputForFrames(int frames = 1)
    {
        suppressGameplayUntilFrame = Mathf.Max(suppressGameplayUntilFrame, Time.frameCount + frames);
    }

    public static bool IsGameplayInputSuppressed()
    {
        return Time.timeScale <= 0f || Time.frameCount <= suppressGameplayUntilFrame;
    }

    public static Vector2 ReadMove()
    {
        if (IsGameplayInputSuppressed()) return Vector2.zero;
        EnsureInitialized();
        return moveAction.ReadValue<Vector2>();
    }

    public static Vector2 ReadLookStick()
    {
        if (IsGameplayInputSuppressed()) return Vector2.zero;
        EnsureInitialized();
        return lookStickAction.ReadValue<Vector2>();
    }

    /// <summary>
    /// Reads raw gamepad right-stick input with configurable radial deadzone and smooth [0, 1] rescaling.
    /// Scans active gamepads so Xbox, DualSense, and Nintendo Switch Pro controllers all report cleanly.
    /// </summary>
    public static Vector2 ReadRawLookStickWithDeadzone(float radialDeadzone, out InputDevice sourceDevice)
    {
        sourceDevice = null;
        if (IsGameplayInputSuppressed()) return Vector2.zero;

        Vector2 best = Vector2.zero;
        float bestSqr = 0f;
        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            Gamepad pad = pads[i];
            if (pad == null) continue;
            Vector2 v = pad.rightStick.ReadValue();
            float sqr = v.sqrMagnitude;
            if (sqr > bestSqr)
            {
                bestSqr = sqr;
                best = v;
                sourceDevice = pad.rightStick.device;
            }
        }

        if (bestSqr <= 0f) return Vector2.zero;

        float dz = Mathf.Clamp(radialDeadzone, 0f, 0.9f);
        float mag = Mathf.Sqrt(bestSqr);
        if (mag <= dz)
        {
            sourceDevice = null;
            return Vector2.zero;
        }

        float normalizedMag = Mathf.Clamp01((mag - dz) / Mathf.Max(0.0001f, 1f - dz));
        return (best / mag) * normalizedMag;
    }

    /// <summary>
    /// Separates pointer delta (frame displacement) from gamepad stick velocity ([-1, 1]) via InputControl.device.
    /// Optionally leverages an explicit InputAction ("Player/Look") without altering its bindings.
    /// </summary>
    public static void ReadSeparatedLook(
        InputAction externalLookAction,
        float gamepadRadialDeadzone,
        out Vector2 mouseDelta,
        out Vector2 gamepadStick,
        out InputDevice activeDevice)
    {
        mouseDelta = Vector2.zero;
        gamepadStick = Vector2.zero;
        activeDevice = null;

        if (IsGameplayInputSuppressed()) return;

        // Read direct Mouse delta cleanly so mouse look never gets velocity-damped or dt^2 scaled.
        if (Mouse.current != null)
        {
            Vector2 delta = Mouse.current.delta.ReadValue();
            if (delta.sqrMagnitude > 0.0001f)
            {
                mouseDelta = delta;
                activeDevice = Mouse.current;
            }
        }

        // Fallback/supplement via existing PlayerInput Look action if a non-Mouse Pointer (trackpad/pen) is active.
        if (mouseDelta.sqrMagnitude <= 0.0001f && externalLookAction != null && externalLookAction.enabled)
        {
            InputControl ctrl = externalLookAction.activeControl;
            if (ctrl != null && (ctrl.device is Pointer || ctrl.device is Mouse))
            {
                Vector2 val = externalLookAction.ReadValue<Vector2>();
                if (val.sqrMagnitude > 0.0001f)
                {
                    mouseDelta = val;
                    activeDevice = ctrl.device;
                }
            }
        }

        gamepadStick = ReadRawLookStickWithDeadzone(gamepadRadialDeadzone, out InputDevice padDevice);
        if (gamepadStick.sqrMagnitude > 0f && activeDevice == null)
        {
            activeDevice = padDevice;
        }
    }

    public static Vector2 ReadMouseDelta()
    {
        if (IsGameplayInputSuppressed()) return Vector2.zero;
        return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
    }

    private static bool gamepadZoomStickMovedWhileHeld;

    public static float ReadScrollWheel()
    {
        if (IsGameplayInputSuppressed()) return 0f;
        return Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
    }

    /// <summary>
    /// Reads camera zoom delta across Mouse Scroll Wheel, Gamepad hold+RightStickY (via rebindable CameraZoom),
    /// and KBM hold+MouseDeltaY (via rebindable CameraZoom). Negative zooms IN; positive zooms OUT.
    /// </summary>
    public static float ReadCameraZoomDelta(
        float scrollStepPerNotch,
        float gamepadZoomSpeed,
        float mouseHoldZoomSensitivity,
        float dt,
        out bool zoomHoldActive,
        out bool gamepadZoomCycleTriggered)
    {
        zoomHoldActive = false;
        gamepadZoomCycleTriggered = false;
        if (IsGameplayInputSuppressed())
        {
            gamepadZoomStickMovedWhileHeld = false;
            return 0f;
        }

        EnsureInitialized();
        float delta = 0f;

        // Retain middle-mouse scroll wheel zoom adjustment at all times.
        if (Mouse.current != null)
        {
            float rawScroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(rawScroll) > 0.01f)
            {
                float notches = Mathf.Clamp(rawScroll / 120f, -3f, 3f);
                if (Mathf.Abs(notches) < 0.15f) notches = Mathf.Sign(rawScroll) * 0.5f;
                delta -= notches * scrollStepPerNotch;
            }
        }

        if (cameraZoomAction != null)
        {
            if (cameraZoomAction.WasPressedThisFrame())
            {
                gamepadZoomStickMovedWhileHeld = false;
            }

            if (cameraZoomAction.IsPressed())
            {
                zoomHoldActive = true;
                bool usedStick = false;

                var pads = Gamepad.all;
                for (int i = 0; i < pads.Count; i++)
                {
                    Gamepad pad = pads[i];
                    if (pad == null) continue;
                    float stickY = pad.rightStick.ReadValue().y;
                    if (Mathf.Abs(stickY) > 0.16f)
                    {
                        usedStick = true;
                        gamepadZoomStickMovedWhileHeld = true;
                        float curved = Mathf.Sign(stickY) * Mathf.Pow(Mathf.Abs(stickY), 1.35f);
                        delta -= curved * gamepadZoomSpeed * dt;
                    }
                }

                // KBM hold-to-zoom: mouse Y movement acts like right stick Y while CameraZoom key/button is held.
                if (!usedStick && Mouse.current != null)
                {
                    float mouseY = Mouse.current.delta.ReadValue().y;
                    if (Mathf.Abs(mouseY) > 0.01f)
                    {
                        gamepadZoomStickMovedWhileHeld = true;
                        delta -= mouseY * mouseHoldZoomSensitivity;
                    }
                }
            }

            if (cameraZoomAction.WasReleasedThisFrame() && !gamepadZoomStickMovedWhileHeld && LastUsedGamepad)
            {
                gamepadZoomCycleTriggered = true;
            }
        }

        return delta;
    }

    public static bool WasJumpPressedThisFrame(KeyCode customKey = KeyCode.Space)
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return jumpAction.WasPressedThisFrame() || (!HasCustomBinding(ControlActionId.Jump, false) && WasCustomKeyPressedThisFrame(customKey));
    }

    public static bool IsJumpHeld(KeyCode customKey = KeyCode.Space)
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return jumpAction.IsPressed() || (!HasCustomBinding(ControlActionId.Jump, false) && IsCustomKeyHeld(customKey));
    }

    public static bool WasDivePressedThisFrame(KeyCode customKey = KeyCode.E)
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return diveAction.WasPressedThisFrame() || (!HasCustomBinding(ControlActionId.Dive, false) && WasCustomKeyPressedThisFrame(customKey));
    }

    public static bool WasCrouchPressedThisFrame(KeyCode customKey = KeyCode.LeftControl)
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return crouchAction.WasPressedThisFrame() || (!HasCustomBinding(ControlActionId.Crouch, false) && WasCustomKeyPressedThisFrame(customKey));
    }

    public static bool IsCrouchHeld(KeyCode customKey = KeyCode.LeftControl)
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return crouchAction.IsPressed() || (!HasCustomBinding(ControlActionId.Crouch, false) && IsCustomKeyHeld(customKey));
    }

    public static bool WasSprintPressedThisFrame(KeyCode customKey = KeyCode.LeftShift)
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return sprintAction.WasPressedThisFrame() || (!HasCustomBinding(ControlActionId.Sprint, false) && WasCustomKeyPressedThisFrame(customKey));
    }

    public static bool IsSprintHeld(KeyCode customKey = KeyCode.LeftShift)
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return sprintAction.IsPressed() || (!HasCustomBinding(ControlActionId.Sprint, false) && IsCustomKeyHeld(customKey));
    }

    public static bool WasCenterCameraPressedThisFrame()
    {
        if (IsGameplayInputSuppressed()) return false;
        EnsureInitialized();
        return centerCameraAction.WasPressedThisFrame();
    }

    public static bool WasPausePressedThisFrame()
    {
        EnsureInitialized();
        return pauseAction.WasPressedThisFrame();
    }

    public static bool WasUISubmitPressedThisFrame()
    {
        EnsureInitialized();
        return uiSubmitAction.WasPressedThisFrame();
    }

    public static bool IsUISubmitHeld()
    {
        EnsureInitialized();
        return uiSubmitAction.IsPressed();
    }

    public static bool WasUICancelPressedThisFrame()
    {
        EnsureInitialized();
        return uiCancelAction.WasPressedThisFrame();
    }

    public static bool WasUISubmitOrClickPressedThisFrame()
    {
        EnsureInitialized();
        bool mouseClick = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        bool keySubmit = Keyboard.current != null &&
                         (Keyboard.current.spaceKey.wasPressedThisFrame ||
                          Keyboard.current.enterKey.wasPressedThisFrame ||
                          Keyboard.current.numpadEnterKey.wasPressedThisFrame);
        bool uiSubmit = uiSubmitAction.WasPressedThisFrame();
        bool gamepadStart = Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
        return mouseClick || keySubmit || uiSubmit || gamepadStart;
    }

    public static bool WasAnyInputPressedThisFrame()
    {
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
            return true;

        if (Mouse.current != null &&
            (Mouse.current.leftButton.wasPressedThisFrame ||
             Mouse.current.rightButton.wasPressedThisFrame ||
             Mouse.current.middleButton.wasPressedThisFrame))
            return true;

        var pads = Gamepad.all;
        for (int i = 0; i < pads.Count; i++)
        {
            Gamepad pad = pads[i];
            if (pad == null) continue;

            if (pad.buttonSouth.wasPressedThisFrame ||
                pad.buttonEast.wasPressedThisFrame ||
                pad.buttonWest.wasPressedThisFrame ||
                pad.buttonNorth.wasPressedThisFrame ||
                pad.startButton.wasPressedThisFrame ||
                pad.selectButton.wasPressedThisFrame ||
                pad.leftShoulder.wasPressedThisFrame ||
                pad.rightShoulder.wasPressedThisFrame ||
                pad.leftStickButton.wasPressedThisFrame ||
                pad.rightStickButton.wasPressedThisFrame)
            {
                return true;
            }
        }

        return false;
    }

    private static bool WasCustomKeyPressedThisFrame(KeyCode keyCode)
    {
        KeyControl control = GetKeyControl(keyCode);
        return control != null && control.wasPressedThisFrame;
    }

    private static bool IsCustomKeyHeld(KeyCode keyCode)
    {
        KeyControl control = GetKeyControl(keyCode);
        return control != null && control.isPressed;
    }

    private static KeyControl GetKeyControl(KeyCode keyCode)
    {
        if (Keyboard.current == null || keyCode == KeyCode.None) return null;
        return KeyCodeMap.TryGetValue(keyCode, out Key key) ? Keyboard.current[key] : null;
    }
}
