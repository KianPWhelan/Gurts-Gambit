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

    [Header("Guide")]
    [Tooltip("CardLibrary asset used to display card visuals inside the Move Guide.")]
    [SerializeField] private CardLibrary cardLibrary;

    private SlidePanel slidePanel;
    private MainMenuSlide mainMenuSlide;
    private SettingsMenuUI settingsUI;
    private bool settingsOpen;
    private GameObject menuRoot;
    private DevicePromptBar promptBar;

    // Stats Menu, Move Guide & Quit Confirmation UI
    private StatsMenuUI statsMenuUI;
    private MoveGuideUI moveGuideUI;
    private UnityEngine.UI.Button playButton;
    private UnityEngine.UI.Button statsButton;
    private UnityEngine.UI.Button guideButton;
    private UnityEngine.UI.Button quitButton;
    private GameObject playMenuModal;
    private RectTransform playMenuCardRt;
    private UnityEngine.UI.Button startRunButton;
    private UnityEngine.UI.Button tutorialButton;
    private UnityEngine.UI.Button sandboxButton;
    private UnityEngine.UI.Button wednesdayModeButton;
    private UnityEngine.UI.Button playMenuBackButton;
    private GameObject unlockPopupModal;
    private UnityEngine.UI.Button unlockPopupOkButton;
    private GameObject tutorialWipModal;
    private UnityEngine.UI.Button tutorialWipOkButton;
    private GameObject quitConfirmModal;
    private UnityEngine.UI.Button quitConfirmCancelButton;
    private UnityEngine.UI.Button quitConfirmYesButton;
    private int guideClosedFrame = -1;

    public bool IsSettingsOpen => settingsOpen || (mainMenuSlide != null && mainMenuSlide.IsOpen);
    public bool IsPlayMenuOpen => playMenuModal != null && playMenuModal.activeSelf;
    public bool IsUnlockPopupOpen => unlockPopupModal != null && unlockPopupModal.activeSelf;
    public bool IsTutorialWipOpen => tutorialWipModal != null && tutorialWipModal.activeSelf;
    public bool IsStatsOpen => statsMenuUI != null && statsMenuUI.IsOpen;
    public bool IsGuideOpen => moveGuideUI != null && moveGuideUI.IsOpen;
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
        EnsureGuideButtonAndPage();
        EnsurePlayMiniMenu();
        EnsureQuitConfirmDialog();
        EnsureFirstCompletionPopup();
        EnsureTutorialWipPopup();

        UIControllerNavigation.SelectFirstSelectable(menuRoot);
        promptBar = DevicePromptBar.Attach(menuRoot, DevicePromptContext.MenuButtons);

        if (SaveSystem.HasPendingFirstCompletionPopup && SaveSystem.HasCompletedGame)
        {
            OpenUnlockPopup();
        }
    }

    private void Update()
    {
        if (ControllerBindsMenu.IsOpen) return;

        if (IsUnlockPopupOpen)
        {
            if (promptBar != null) promptBar.SetContext(DevicePromptContext.MenuButtons);
            if (GameInput.WasUICancelPressedThisFrame())
            {
                CloseUnlockPopup();
                return;
            }
            UIControllerNavigation.EnsureSelectionOnNavigate(unlockPopupModal, unlockPopupOkButton);
            return;
        }

        if (IsTutorialWipOpen)
        {
            if (promptBar != null) promptBar.SetContext(DevicePromptContext.MenuButtons);
            if (GameInput.WasUICancelPressedThisFrame())
            {
                CloseTutorialWipPopup();
                return;
            }
            UIControllerNavigation.EnsureSelectionOnNavigate(tutorialWipModal, tutorialWipOkButton);
            return;
        }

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

        if (IsPlayMenuOpen)
        {
            if (promptBar != null) promptBar.SetContext(DevicePromptContext.MenuButtons);
            if (GameInput.WasUICancelPressedThisFrame())
            {
                ClosePlayMenu();
                return;
            }
            UIControllerNavigation.EnsureSelectionOnNavigate(playMenuModal, startRunButton);
            return;
        }

        if (IsStatsOpen)
        {
            if (promptBar != null) promptBar.SetContext(DevicePromptContext.SettingsMenu);
            return;
        }

        if (IsGuideOpen)
        {
            if (promptBar != null) promptBar.SetContext(DevicePromptContext.GuideMenu);
            return;
        }

        bool settingsCurrentlyOpen = IsSettingsOpen;
        if (promptBar != null)
        {
            promptBar.SetContext(settingsCurrentlyOpen
                ? DevicePromptContext.SettingsMenu
                : DevicePromptContext.MenuButtons);
        }
        if (settingsCurrentlyOpen && Time.frameCount != guideClosedFrame && GameInput.WasUICancelPressedThisFrame())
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
        if (moveGuideUI != null) moveGuideUI.CloseRequested -= HandleGuideClosed;
    }

    // User clicks Play: open the Play mode selection mini-menu.
    public void PlayGame()
    {
        OpenPlayMenu();
    }

    public void OpenPlayMenu()
    {
        if (playMenuModal == null) EnsurePlayMiniMenu();
        if (playMenuModal == null)
        {
            StartRegularRun();
            return;
        }

        if (IsSettingsOpen) CloseSettings();
        if (IsStatsOpen) statsMenuUI.Close(instant: true);
        if (IsQuitConfirmOpen) CloseQuitConfirm();

        RefreshPlayMenuLayout();
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(false);
        playMenuModal.transform.SetAsLastSibling();
        playMenuModal.SetActive(true);
        UIControllerNavigation.SelectFirstSelectable(playMenuModal, startRunButton);
    }

    public void ClosePlayMenu()
    {
        if (playMenuModal != null) playMenuModal.SetActive(false);
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(true);
        UIControllerNavigation.SelectFirstSelectable(menuRoot, playButton);
    }

    public void StartRegularRun() => LaunchRun(wednesdayMode: false);

    public void StartWednesdayRun()
    {
        if (!SaveSystem.HasCompletedGame) return;
        LaunchRun(wednesdayMode: true);
    }

    private void LaunchRun(bool wednesdayMode)
    {
        GameManager.SetPendingSandboxMode(false);
        GameManager.SetStaticWednesdayMode(wednesdayMode);
        if (GameManager.instance != null)
        {
            GameManager.instance.ResetGameManager();
        }
        if (playMenuModal != null) playMenuModal.SetActive(false);

        if (LoadingScreenManager.Instance != null)
            LoadingScreenManager.Instance.LoadScene("IntroCutscene");
        else
            SceneManager.LoadScene("IntroCutscene");
    }

    public void StartSandboxMode()
    {
        GameManager.SetPendingSandboxMode(true);
        if (GameManager.instance != null)
        {
            GameManager.instance.BeginSandboxMode();
        }
        if (playMenuModal != null) playMenuModal.SetActive(false);

        if (LoadingScreenManager.Instance != null)
            LoadingScreenManager.Instance.LoadScene("Main");
        else
            SceneManager.LoadScene("Main");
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

    public void OpenGuide()
    {
        if (IsGuideOpen) return;
        if (IsStatsOpen) statsMenuUI.Close(instant: true);
        if (IsQuitConfirmOpen) CloseQuitConfirm();

        if (moveGuideUI == null) EnsureGuideButtonAndPage();
        if (moveGuideUI == null) return;

        if (settingsPanel != null) UIControllerNavigation.SetCanvasGroupInteractable(settingsPanel, false);
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(false);
        moveGuideUI.SetCardLibrary(cardLibrary);
        moveGuideUI.Open();
    }

    private void HandleGuideClosed()
    {
        guideClosedFrame = Time.frameCount;
        bool settingsOpenNow = IsSettingsOpen;
        if (settingsPanel != null) UIControllerNavigation.SetCanvasGroupInteractable(settingsPanel, settingsOpenNow);
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(!settingsOpenNow);
        GameObject focusRoot = settingsOpenNow && settingsPanel != null ? settingsPanel : menuRoot;
        UIControllerNavigation.SelectFirstSelectable(focusRoot, guideButton);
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

    private void EnsureGuideButtonAndPage()
    {
        Transform container = menuRoot != null ? menuRoot.transform : transform;
        TMP_FontAsset font = container.GetComponentInChildren<TextMeshProUGUI>(true)?.font;

        if (guideButton == null)
        {
            foreach (UnityEngine.UI.Button b in container.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                if (b == null) continue;
                string btnName = b.gameObject.name;
                if (btnName.IndexOf("Tutorial", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    btnName.IndexOf("Guide", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    guideButton = b;
                    break;
                }
            }
        }

        if (guideButton != null)
        {
            TextMeshProUGUI label = guideButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
            {
                label.text = "Guide";
                if (font == null) font = label.font;
            }

            guideButton.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
            guideButton.onClick.AddListener(OpenGuide);
        }

        moveGuideUI = MoveGuideUI.CreateOrFind(container, font, cardLibrary);
        if (moveGuideUI != null)
        {
            moveGuideUI.CloseRequested -= HandleGuideClosed;
            moveGuideUI.CloseRequested += HandleGuideClosed;
        }
    }

    private void EnsurePlayMiniMenu()
    {
        if (playMenuModal != null) return;
        Transform container = menuRoot != null ? menuRoot.transform : transform;
        TMP_FontAsset font = container.GetComponentInChildren<TextMeshProUGUI>(true)?.font;

        if (playButton == null)
        {
            foreach (UnityEngine.UI.Button b in container.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                if (b != null && b.gameObject.name.IndexOf("Play", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    playButton = b;
                    if (font == null) font = b.GetComponentInChildren<TextMeshProUGUI>(true)?.font;
                    break;
                }
            }
        }

        playMenuModal = new GameObject("PlayMiniMenuModal", typeof(RectTransform), typeof(Image));
        playMenuModal.transform.SetParent(container, false);
        RectTransform overlayRt = playMenuModal.GetComponent<RectTransform>();
        overlayRt.anchorMin = Vector2.zero;
        overlayRt.anchorMax = Vector2.one;
        overlayRt.offsetMin = Vector2.zero;
        overlayRt.offsetMax = Vector2.zero;
        playMenuModal.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.06f, 0.86f);

        GameObject box = new GameObject("PlayMenuCard", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(playMenuModal.transform, false);
        playMenuCardRt = box.GetComponent<RectTransform>();
        playMenuCardRt.anchorMin = new Vector2(0.5f, 0.5f);
        playMenuCardRt.anchorMax = new Vector2(0.5f, 0.5f);
        playMenuCardRt.sizeDelta = new Vector2(440f, 360f);
        box.GetComponent<Image>().color = new Color(0.09f, 0.11f, 0.18f, 0.98f);

        GameObject titleObj = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObj.transform.SetParent(box.transform, false);
        RectTransform titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.06f, 1f);
        titleRt.anchorMax = new Vector2(0.94f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -18f);
        titleRt.sizeDelta = new Vector2(0f, 44f);
        TextMeshProUGUI titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
        if (font != null) titleTmp.font = font;
        titleTmp.text = "SELECT MODE";
        titleTmp.fontSize = 26f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.color = new Color(1f, 0.85f, 0.35f, 1f);
        titleTmp.alignment = TextAlignmentOptions.Center;

        startRunButton = BuildConfirmButton("StartRunButton", box.transform, "Start a Run", font,
            Vector2.zero, Vector2.one, new Color(0.18f, 0.42f, 0.24f, 1f));
        startRunButton.onClick.AddListener(StartRegularRun);

        tutorialButton = BuildConfirmButton("TutorialButton", box.transform, "Tutorial", font,
            Vector2.zero, Vector2.one, new Color(0.20f, 0.30f, 0.48f, 1f));
        tutorialButton.onClick.AddListener(OpenTutorialWipPopup);

        sandboxButton = BuildConfirmButton("SandboxButton", box.transform, "Sandbox", font,
            Vector2.zero, Vector2.one, new Color(0.45f, 0.30f, 0.14f, 1f));
        sandboxButton.onClick.AddListener(StartSandboxMode);

        wednesdayModeButton = BuildWednesdayButton(box.transform, font);
        wednesdayModeButton.onClick.AddListener(StartWednesdayRun);

        playMenuBackButton = BuildConfirmButton("PlayMenuBackButton", box.transform, "Back", font,
            Vector2.zero, Vector2.one, new Color(0.28f, 0.18f, 0.22f, 1f));
        playMenuBackButton.onClick.AddListener(ClosePlayMenu);

        RefreshPlayMenuLayout();
        UIControllerNavigation.EnsureSelectedVisuals(playMenuModal);
        playMenuModal.SetActive(false);
    }

    private static UnityEngine.UI.Button BuildWednesdayButton(Transform parent, TMP_FontAsset font)
    {
        GameObject obj = new GameObject("WednesdayModeButton", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button));
        obj.transform.SetParent(parent, false);
        obj.GetComponent<Image>().color = new Color(0.26f, 0.03f, 0.05f, 0.98f);

        Outline outline = obj.AddComponent<Outline>();
        outline.effectColor = new Color(0.95f, 0.14f, 0.16f, 0.98f);
        outline.effectDistance = new Vector2(2f, -2f);

        UnityEngine.UI.Button btn = obj.GetComponent<UnityEngine.UI.Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.24f, 0.88f, 0.88f, 1f);
        cb.selectedColor = new Color(1f, 0.36f, 0.32f, 1f);
        cb.pressedColor = new Color(0.72f, 0.55f, 0.55f, 1f);
        btn.colors = cb;

        GameObject txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform txtRt = txtObj.GetComponent<RectTransform>();
        txtRt.anchorMin = new Vector2(0.06f, 0.05f);
        txtRt.anchorMax = new Vector2(0.94f, 0.95f);
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;
        TextMeshProUGUI label = txtObj.GetComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = "WEDNESDAY MODE";
        label.fontSize = 19f;
        label.fontStyle = FontStyles.Bold | FontStyles.Italic;
        label.color = new Color(1f, 0.22f, 0.22f, 1f);
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;

        return btn;
    }

    private void RefreshPlayMenuLayout()
    {
        if (playMenuModal == null || playMenuCardRt == null) return;

        bool completed = SaveSystem.HasCompletedGame;
        if (sandboxButton != null)
        {
            sandboxButton.gameObject.SetActive(completed);
        }
        if (wednesdayModeButton != null)
        {
            wednesdayModeButton.gameObject.SetActive(completed);
        }

        var ordered = new System.Collections.Generic.List<UnityEngine.UI.Button>(5)
        {
            startRunButton
        };
        if (completed && wednesdayModeButton != null)
        {
            ordered.Add(wednesdayModeButton);
        }
        ordered.Add(tutorialButton);
        if (completed && sandboxButton != null)
        {
            ordered.Add(sandboxButton);
        }
        ordered.Add(playMenuBackButton);

        const float topPadding = 76f;
        const float bottomPadding = 24f;
        const float buttonHeight = 52f;
        const float spacing = 14f;

        float totalHeight = topPadding + bottomPadding + ordered.Count * buttonHeight + Mathf.Max(0, ordered.Count - 1) * spacing;
        playMenuCardRt.sizeDelta = new Vector2(440f, totalHeight);

        for (int i = 0; i < ordered.Count; i++)
        {
            UnityEngine.UI.Button btn = ordered[i];
            if (btn == null) continue;
            RectTransform rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.10f, 1f);
            rt.anchorMax = new Vector2(0.90f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -(topPadding + i * (buttonHeight + spacing)));
            rt.sizeDelta = new Vector2(0f, buttonHeight);

            Navigation nav = new Navigation { mode = Navigation.Mode.Explicit };
            if (i > 0) nav.selectOnUp = ordered[i - 1];
            if (i < ordered.Count - 1) nav.selectOnDown = ordered[i + 1];
            btn.navigation = nav;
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

    private void EnsureFirstCompletionPopup()
    {
        if (unlockPopupModal != null) return;
        unlockPopupModal = BuildNoticePopup(
            "FirstCompletionUnlockModal",
            "UnlockCard",
            "NEW MODES UNLOCKED!",
            "Congratulations on completing your first run!\n\n" +
            "You've unlocked <color=#FF3B3B><b>Wednesday Mode</b></color> and <color=#FFA94D><b>Sandbox Mode</b></color>.\n" +
            "Select either mode anytime inside the <color=#FFD859><b>Play</b></color> menu.",
            "Awesome!",
            new Vector2(540f, 320f),
            new Color(1f, 0.80f, 0.25f, 0.85f),
            CloseUnlockPopup,
            out unlockPopupOkButton);
    }

    private void EnsureTutorialWipPopup()
    {
        if (tutorialWipModal != null) return;
        tutorialWipModal = BuildNoticePopup(
            "TutorialWipModal",
            "TutorialWipCard",
            "TUTORIAL",
            "Work in Progress, Sorry!",
            "OK",
            new Vector2(440f, 220f),
            new Color(0.35f, 0.65f, 1f, 0.85f),
            CloseTutorialWipPopup,
            out tutorialWipOkButton);
    }

    private GameObject BuildNoticePopup(
        string modalName,
        string cardName,
        string titleText,
        string messageText,
        string buttonLabel,
        Vector2 cardSize,
        Color outlineColor,
        UnityEngine.Events.UnityAction onConfirm,
        out UnityEngine.UI.Button okButton)
    {
        Transform container = menuRoot != null ? menuRoot.transform : transform;
        TMP_FontAsset font = container.GetComponentInChildren<TextMeshProUGUI>(true)?.font;

        GameObject modal = new GameObject(modalName, typeof(RectTransform), typeof(Image));
        modal.transform.SetParent(container, false);
        RectTransform overlayRt = modal.GetComponent<RectTransform>();
        overlayRt.anchorMin = Vector2.zero;
        overlayRt.anchorMax = Vector2.one;
        overlayRt.offsetMin = Vector2.zero;
        overlayRt.offsetMax = Vector2.zero;
        modal.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.06f, 0.88f);

        GameObject box = new GameObject(cardName, typeof(RectTransform), typeof(Image));
        box.transform.SetParent(modal.transform, false);
        RectTransform boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.5f, 0.5f);
        boxRt.anchorMax = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = cardSize;
        box.GetComponent<Image>().color = new Color(0.09f, 0.11f, 0.18f, 0.98f);
        Outline boxOutline = box.AddComponent<Outline>();
        boxOutline.effectColor = outlineColor;
        boxOutline.effectDistance = new Vector2(2f, -2f);

        GameObject titleObj = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObj.transform.SetParent(box.transform, false);
        RectTransform titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.06f, 0.70f);
        titleRt.anchorMax = new Vector2(0.94f, 0.92f);
        titleRt.offsetMin = Vector2.zero;
        titleRt.offsetMax = Vector2.zero;
        TextMeshProUGUI titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
        if (font != null) titleTmp.font = font;
        titleTmp.text = titleText;
        titleTmp.fontSize = 26f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.color = new Color(1f, 0.85f, 0.35f, 1f);
        titleTmp.alignment = TextAlignmentOptions.Center;

        GameObject msgObj = new GameObject("Message", typeof(RectTransform), typeof(TextMeshProUGUI));
        msgObj.transform.SetParent(box.transform, false);
        RectTransform msgRt = msgObj.GetComponent<RectTransform>();
        msgRt.anchorMin = new Vector2(0.07f, 0.30f);
        msgRt.anchorMax = new Vector2(0.93f, 0.69f);
        msgRt.offsetMin = Vector2.zero;
        msgRt.offsetMax = Vector2.zero;
        TextMeshProUGUI msgTmp = msgObj.GetComponent<TextMeshProUGUI>();
        if (font != null) msgTmp.font = font;
        msgTmp.text = messageText;
        msgTmp.fontSize = 18f;
        msgTmp.color = new Color(0.90f, 0.93f, 0.98f, 1f);
        msgTmp.alignment = TextAlignmentOptions.Center;
        msgTmp.textWrappingMode = TextWrappingModes.Normal;

        okButton = BuildConfirmButton("ConfirmPopupButton", box.transform, buttonLabel, font,
            new Vector2(0.30f, 0.08f), new Vector2(0.70f, 0.24f), new Color(0.20f, 0.42f, 0.26f, 1f));
        if (onConfirm != null) okButton.onClick.AddListener(onConfirm);

        UIControllerNavigation.EnsureSelectedVisuals(modal);
        modal.SetActive(false);
        return modal;
    }

    public void OpenTutorialWipPopup()
    {
        if (tutorialWipModal == null) EnsureTutorialWipPopup();
        if (tutorialWipModal == null) return;
        if (playMenuModal != null) UIControllerNavigation.SetCanvasGroupInteractable(playMenuModal, false);
        tutorialWipModal.transform.SetAsLastSibling();
        tutorialWipModal.SetActive(true);
        UIControllerNavigation.SelectFirstSelectable(tutorialWipModal, tutorialWipOkButton);
    }

    public void CloseTutorialWipPopup()
    {
        if (tutorialWipModal != null) tutorialWipModal.SetActive(false);
        if (IsPlayMenuOpen)
        {
            UIControllerNavigation.SetCanvasGroupInteractable(playMenuModal, true);
            UIControllerNavigation.SelectFirstSelectable(playMenuModal, tutorialButton);
        }
        else
        {
            if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(true);
            UIControllerNavigation.SelectFirstSelectable(menuRoot, playButton);
        }
    }

    private void OpenUnlockPopup()
    {
        if (unlockPopupModal == null) EnsureFirstCompletionPopup();
        if (unlockPopupModal == null) return;
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(false);
        unlockPopupModal.transform.SetAsLastSibling();
        unlockPopupModal.SetActive(true);
        UIControllerNavigation.SelectFirstSelectable(unlockPopupModal, unlockPopupOkButton);
    }

    public void CloseUnlockPopup()
    {
        SaveSystem.ClearFirstCompletionPopup();
        if (unlockPopupModal != null) unlockPopupModal.SetActive(false);
        if (mainMenuSlide != null) mainMenuSlide.SetMainButtonsInteractable(true);
        UIControllerNavigation.SelectFirstSelectable(menuRoot, playButton);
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
