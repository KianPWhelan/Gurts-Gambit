using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenu : MonoBehaviour
{
    [Header("Settings")]
    [Tooltip("The SettingsPanel object. If it has a SlidePanel it slides; otherwise it is simply shown/hidden.")]
    [SerializeField] private GameObject settingsPanel;

    private SlidePanel slidePanel;
    private MainMenuSlide mainMenuSlide;
    private SettingsMenuUI settingsUI;
    private bool settingsOpen;
    private GameObject menuRoot;
    private DevicePromptBar promptBar;

    // Stats Menu & Quit Confirmation UI
    private StatsMenuUI statsMenuUI;
    private UnityEngine.UI.Button statsButton;
    private UnityEngine.UI.Button quitButton;
    private GameObject quitConfirmModal;
    private UnityEngine.UI.Button quitConfirmCancelButton;
    private UnityEngine.UI.Button quitConfirmYesButton;

    public bool IsSettingsOpen => settingsOpen || (mainMenuSlide != null && mainMenuSlide.IsOpen);
    public bool IsStatsOpen => statsMenuUI != null && statsMenuUI.IsOpen;
    public bool IsQuitConfirmOpen => quitConfirmModal != null && quitConfirmModal.activeSelf;

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (GameManager.instance)
        {
            GameManager.instance.ResetGameManager();
        }

        mainMenuSlide = FindAnyObjectByType<MainMenuSlide>();
        Canvas canvas = GetComponentInParent<Canvas>();
        menuRoot = canvas != null ? canvas.gameObject : (mainMenuSlide != null ? mainMenuSlide.gameObject : gameObject);

        if (settingsPanel == null && mainMenuSlide != null)
        {
            settingsPanel = mainMenuSlide.SettingsPanelObject;
        }

        if (settingsPanel != null)
        {
            slidePanel = settingsPanel.GetComponent<SlidePanel>();
            settingsUI = settingsPanel.GetComponentInChildren<SettingsMenuUI>(true);
            if (settingsUI != null) settingsUI.CloseRequested += CloseSettings;

            // A SlidePanel / MainMenuSlide hides itself; a plain panel is hidden here.
            if (slidePanel == null && mainMenuSlide == null) settingsPanel.SetActive(false);
        }

        EnsureStatsButtonAndPage();
        EnsureQuitConfirmDialog();

        UIControllerNavigation.SelectFirstSelectable(menuRoot);
        promptBar = DevicePromptBar.Attach(menuRoot, DevicePromptContext.MenuButtons);
    }

    private void Update()
    {
        if (ControllerBindsMenu.IsOpen) return;

        if (IsQuitConfirmOpen)
        {
            if (promptBar != null) promptBar.SetContext(DevicePromptContext.MenuButtons);
            if (GameInput.WasUICancelPressedThisFrame())
            {
                CloseQuitConfirm();
                return;
            }
            UIControllerNavigation.EnsureSelectionOnNavigate(quitConfirmModal, quitConfirmCancelButton);
            return;
        }

        if (IsStatsOpen)
        {
            if (promptBar != null) promptBar.SetContext(DevicePromptContext.SettingsMenu);
            return;
        }

        bool settingsCurrentlyOpen = IsSettingsOpen;
        if (promptBar != null)
        {
            promptBar.SetContext(settingsCurrentlyOpen
                ? DevicePromptContext.SettingsMenu
                : DevicePromptContext.MenuButtons);
        }
        if (settingsCurrentlyOpen && GameInput.WasUICancelPressedThisFrame())
        {
            if (settingsOpen) CloseSettings();
            else if (mainMenuSlide != null && mainMenuSlide.IsOpen) mainMenuSlide.Hide();
            return;
        }

        GameObject activeRoot = settingsCurrentlyOpen && settingsPanel != null ? settingsPanel : menuRoot;
        UIControllerNavigation.EnsureSelectionOnNavigate(activeRoot);
    }

    private void OnDestroy()
    {
        if (settingsUI != null) settingsUI.CloseRequested -= CloseSettings;
        if (statsMenuUI != null) statsMenuUI.CloseRequested -= HandleStatsClosed;
    }

    // User clicks play, it should load the scene where you can play the awesome game.
    public void PlayGame()
    {
        LoadingScreenManager.Instance.LoadScene("IntroCutscene");
    }

    // User clicks quit on Main Menu: open "Are you sure?" confirmation prompt instead of closing immediately.
    public void QuitGame()
    {
        OpenQuitConfirm();
    }

    public void ConfirmQuitToDesktop()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    public void OpenStats()
    {
        if (IsStatsOpen) return;
        if (IsSettingsOpen) CloseSettings();
        if (IsQuitConfirmOpen) CloseQuitConfirm();

        if (statsMenuUI == null) EnsureStatsButtonAndPage();
        if (statsMenuUI == null) return;

        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(false);
        statsMenuUI.Open();
    }

    private void HandleStatsClosed()
    {
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(true);
        UIControllerNavigation.SelectFirstSelectable(menuRoot, statsButton);
    }

    public void OpenQuitConfirm()
    {
        if (quitConfirmModal == null) EnsureQuitConfirmDialog();
        if (quitConfirmModal == null)
        {
            ConfirmQuitToDesktop();
            return;
        }

        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(false);
        quitConfirmModal.transform.SetAsLastSibling();
        quitConfirmModal.SetActive(true);
        UIControllerNavigation.SelectFirstSelectable(quitConfirmModal, quitConfirmCancelButton);
    }

    public void CloseQuitConfirm()
    {
        if (quitConfirmModal != null) quitConfirmModal.SetActive(false);
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(true);
        UIControllerNavigation.SelectFirstSelectable(menuRoot, quitButton);
    }

    /// <summary>Hook for the Settings button. Opens the settings panel.</summary>
    public void OpenSettings()
    {
        if (settingsPanel == null || settingsOpen) return;
        settingsOpen = true;

        if (slidePanel != null) slidePanel.Show();
        else if (mainMenuSlide != null) mainMenuSlide.Show();
        else
        {
            settingsPanel.SetActive(true);
            UIControllerNavigation.SelectFirstSelectable(settingsPanel);
        }

        if (settingsUI != null) settingsUI.Refresh();
    }

    /// <summary>Hook for the Close/Back button (SettingsMenuUI calls this automatically).</summary>
    public void CloseSettings()
    {
        if (settingsPanel == null || !IsSettingsOpen) return;
        settingsOpen = false;

        if (slidePanel != null) slidePanel.Hide();
        else if (mainMenuSlide != null) mainMenuSlide.Hide();
        else
        {
            settingsPanel.SetActive(false);
            UIControllerNavigation.SelectFirstSelectable(menuRoot);
        }
    }

    /// <summary>Convenience for a single Settings button that opens and closes the panel.</summary>
    public void ToggleSettings()
    {
        if (settingsOpen) CloseSettings(); else OpenSettings();
    }

    private void EnsureStatsButtonAndPage()
    {
        Transform container = menuRoot != null ? menuRoot.transform : transform;
        UnityEngine.UI.Button templateBtn = null;

        foreach (UnityEngine.UI.Button b in container.GetComponentsInChildren<UnityEngine.UI.Button>(true))
        {
            if (b == null) continue;
            if (b.gameObject.name.IndexOf("Quit", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                quitButton = b;
            }
            if (templateBtn == null &&
                (b.gameObject.name.IndexOf("Settings", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 b.gameObject.name.IndexOf("Play", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                templateBtn = b;
            }
        }

        TMP_FontAsset font = templateBtn != null
            ? templateBtn.GetComponentInChildren<TextMeshProUGUI>(true)?.font
            : container.GetComponentInChildren<TextMeshProUGUI>(true)?.font;

        statsMenuUI = StatsMenuUI.CreateOrFind(container, font);
        if (statsMenuUI != null)
        {
            statsMenuUI.CloseRequested -= HandleStatsClosed;
            statsMenuUI.CloseRequested += HandleStatsClosed;
        }

        if (statsButton == null && templateBtn != null)
        {
            GameObject cloneObj = Instantiate(templateBtn.gameObject, templateBtn.transform.parent);
            cloneObj.name = "Stats Button";
            cloneObj.transform.SetSiblingIndex(templateBtn.transform.GetSiblingIndex() + 1);

            statsButton = cloneObj.GetComponent<UnityEngine.UI.Button>();
            if (statsButton != null)
            {
                // Replace persistent Play/Settings onClick listeners with OpenStats cleanly.
                statsButton.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
                statsButton.onClick.AddListener(OpenStats);
            }

            TextMeshProUGUI label = cloneObj.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
            {
                label.text = "Stats";
            }

            if (mainMenuSlide != null)
            {
                mainMenuSlide.AddAndLayoutExtraButton(cloneObj.GetComponent<RectTransform>(), 2);
            }
            else if (quitButton != null)
            {
                RectTransform statsRt = cloneObj.GetComponent<RectTransform>();
                RectTransform quitRt = quitButton.GetComponent<RectTransform>();
                if (statsRt != null && quitRt != null)
                {
                    statsRt.anchoredPosition = quitRt.anchoredPosition + new Vector2(140f, 0f);
                }
            }
        }
    }

    private void EnsureQuitConfirmDialog()
    {
        if (quitConfirmModal != null) return;
        Transform container = menuRoot != null ? menuRoot.transform : transform;
        TMP_FontAsset font = container.GetComponentInChildren<TextMeshProUGUI>(true)?.font;

        quitConfirmModal = new GameObject("QuitConfirmModal", typeof(RectTransform), typeof(Image));
        quitConfirmModal.transform.SetParent(container, false);
        RectTransform overlayRt = quitConfirmModal.GetComponent<RectTransform>();
        overlayRt.anchorMin = Vector2.zero;
        overlayRt.anchorMax = Vector2.one;
        overlayRt.offsetMin = Vector2.zero;
        overlayRt.offsetMax = Vector2.zero;
        quitConfirmModal.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.06f, 0.86f);

        GameObject box = new GameObject("ConfirmCard", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(quitConfirmModal.transform, false);
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(460f, 220f);
        box.GetComponent<Image>().color = new Color(0.09f, 0.11f, 0.18f, 0.98f);

        GameObject titleObj = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObj.transform.SetParent(box.transform, false);
        RectTransform titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.06f, 0.62f);
        titleRt.anchorMax = new Vector2(0.94f, 0.90f);
        titleRt.offsetMin = Vector2.zero;
        titleRt.offsetMax = Vector2.zero;
        TextMeshProUGUI titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
        if (font != null) titleTmp.font = font;
        titleTmp.text = "QUIT GAME?";
        titleTmp.fontSize = 26f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.color = new Color(1f, 0.85f, 0.35f, 1f);
        titleTmp.alignment = TextAlignmentOptions.Center;

        GameObject msgObj = new GameObject("Message", typeof(RectTransform), typeof(TextMeshProUGUI));
        msgObj.transform.SetParent(box.transform, false);
        RectTransform msgRt = msgObj.GetComponent<RectTransform>();
        msgRt.anchorMin = new Vector2(0.06f, 0.38f);
        msgRt.anchorMax = new Vector2(0.94f, 0.64f);
        msgRt.offsetMin = Vector2.zero;
        msgRt.offsetMax = Vector2.zero;
        TextMeshProUGUI msgTmp = msgObj.GetComponent<TextMeshProUGUI>();
        if (font != null) msgTmp.font = font;
        msgTmp.text = "Are you sure you want to close Gurt's Gambit?";
        msgTmp.fontSize = 18f;
        msgTmp.color = new Color(0.88f, 0.91f, 0.97f, 1f);
        msgTmp.alignment = TextAlignmentOptions.Center;

        quitConfirmYesButton = BuildConfirmButton("YesQuitButton", box.transform, "Yes, Quit", font,
            new Vector2(0.08f, 0.10f), new Vector2(0.46f, 0.32f), new Color(0.65f, 0.18f, 0.18f, 1f));
        quitConfirmYesButton.onClick.AddListener(ConfirmQuitToDesktop);

        quitConfirmCancelButton = BuildConfirmButton("CancelQuitButton", box.transform, "Cancel", font,
            new Vector2(0.54f, 0.10f), new Vector2(0.92f, 0.32f), new Color(0.20f, 0.30f, 0.48f, 1f));
        quitConfirmCancelButton.onClick.AddListener(CloseQuitConfirm);

        Navigation yesNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = quitConfirmCancelButton };
        Navigation cancelNav = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = quitConfirmYesButton };
        quitConfirmYesButton.navigation = yesNav;
        quitConfirmCancelButton.navigation = cancelNav;

        UIControllerNavigation.EnsureSelectedVisuals(quitConfirmModal);
        quitConfirmModal.SetActive(false);
    }

    private static UnityEngine.UI.Button BuildConfirmButton(
        string name, Transform parent, string label, TMP_FontAsset font,
        Vector2 anchorMin, Vector2 anchorMax, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        obj.GetComponent<Image>().color = color;

        UnityEngine.UI.Button btn = obj.GetComponent<UnityEngine.UI.Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        cb.selectedColor = new Color(1f, 0.85f, 0.35f, 1f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        btn.colors = cb;

        GameObject txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform txtRt = txtObj.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;
        TextMeshProUGUI tmp = txtObj.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = label;
        tmp.fontSize = 18f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return btn;
    }
}
