using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Full-page navigable Move Guide overlay opened from the Main Menu's Guide button.
/// Shows an index grid of every player move; selecting a move opens a detail view
/// with dynamic input hints, tips, move synergies, the required card visual slot,
/// and a black Placeholder video preview slot.
/// </summary>
public class MoveGuideUI : MonoBehaviour
{
    public event Action CloseRequested;

    private enum PageState
    {
        Closed,
        MoveList,
        MoveDetail
    }

    private enum CardRequirementKind
    {
        NoneBaseMove,
        CrouchCard,
        SprintCard,
        DoubleJumpCard,
        DashCard,
        WallRunCard,
        DiveCard
    }

    private struct MoveGuideEntry
    {
        public string id;
        public string displayName;
        public string cardLabel;
        public CardRequirementKind cardKind;
        public bool hiddenForNow;
        public Func<string> getInputHint;
        public Func<string> getTips;
        public Func<string> getSynergies;
    }

    private static MoveGuideEntry[] cachedVisibleMoves;
    private static MoveGuideEntry[] VisibleMoves
    {
        get
        {
            if (cachedVisibleMoves == null)
            {
                List<MoveGuideEntry> list = new List<MoveGuideEntry>(AllMoves.Length);
                for (int i = 0; i < AllMoves.Length; i++)
                {
                    if (!AllMoves[i].hiddenForNow) list.Add(AllMoves[i]);
                }
                cachedVisibleMoves = list.ToArray();
            }
            return cachedVisibleMoves;
        }
    }

    private const int GridColumns = 3;
    private const float CardAspectRatio = 2048f / 3191f;
    private const float VideoPreviewAspectRatio = 16f / 9f;

    private TMP_FontAsset uiFont;
    private CardLibrary cardLibrary;
    private GameObject panelRoot;
    private GameObject listPage;
    private GameObject detailPage;
    private PageState pageState = PageState.Closed;
    private int currentMoveIndex;

    // List page UI
    private readonly List<MoveGridButtonUI> gridButtons = new List<MoveGridButtonUI>();
    private UnityEngine.UI.Button listBackButton;

    // Detail page UI
    private TextMeshProUGUI detailTitleText;
    private TextMeshProUGUI detailControlsBadge;
    private TextMeshProUGUI detailCardHeaderLabel;
    private RawImage detailCardRawImage;
    private GameObject detailBaseCardBadge;
    private TextMeshProUGUI detailBaseCardBadgeText;
    private TextMeshProUGUI detailCardFooterLabel;
    private TextMeshProUGUI detailTipsBody;
    private TextMeshProUGUI detailSynergiesBody;
    private UnityEngine.UI.Button prevMoveButton;
    private UnityEngine.UI.Button backToListButton;
    private UnityEngine.UI.Button nextMoveButton;
    private UnityEngine.UI.Button closeGuideButton;

    // Focus outline tracking (consistent with ControllerBindsMenu)
    private readonly List<(UnityEngine.UI.Button button, Outline outline)> focusOutlines =
        new List<(UnityEngine.UI.Button, Outline)>();

    // Track device / binding changes so control hints stay live
    private bool? lastUsingGamepad;
    private GamepadBrand lastGamepadBrand = GamepadBrand.None;
    private int lastBindingsVersion = -1;

    private struct MoveGridButtonUI
    {
        public int index;
        public UnityEngine.UI.Button button;
        public TextMeshProUGUI hintLabel;
    }

    private static readonly MoveGuideEntry[] AllMoves =
    {
        new MoveGuideEntry
        {
            id = "Jump",
            displayName = "Jump",
            cardLabel = "Base Move",
            cardKind = CardRequirementKind.NoneBaseMove,
            getInputHint = () => $"Press / Hold {GameInput.GetJumpLabel()}",
            getTips = () =>
                $"• Press <b>{GameInput.GetJumpLabel()}</b> while grounded to jump.\n" +
                $"• <b>Variable Jump Height:</b> Hold <b>{GameInput.GetJumpLabel()}</b> for full jump height, or tap and release early for a short hop.\n" +
                $"• <b>Coyote Time:</b> You can still jump for a brief 0.25s window after walking off a ledge—watch the Coyote Time dial on your HUD.",
            getSynergies = () =>
                $"• <b>Dive / Double Jump / Wall Jump:</b> Any valid jump refreshes your mid-air Dive token so you can chain Jump -> Dive -> Double Jump or Wall Jump -> Dive.\n" +
                $"• <b>Jump Chain:</b> Once Double Jump is unlocked, landing 3 directional ground jumps in rhythm upgrades the 3rd into a Triple Jump.\n" +
                $"• <b>Crouch Combos:</b> Hold Crouch then press {GameInput.GetJumpLabel()} to Backflip, or tap Crouch while moving then {GameInput.GetJumpLabel()} to Long Jump."
        },
        new MoveGuideEntry
        {
            id = "DoubleJump",
            displayName = "Double Jump",
            cardLabel = "Card: Lightweight",
            cardKind = CardRequirementKind.DoubleJumpCard,
            getInputHint = () => $"Press {GameInput.GetJumpLabel()} in mid-air",
            getTips = () =>
                $"• Unlocked by picking the <b>Lightweight</b> card (picking duplicates increases jump force), which also unlocks <b>Wall Jump</b> and <b>Jump Chain</b>.\n" +
                $"• Press <b>{GameInput.GetJumpLabel()}</b> once while airborne to perform a second jump and recover height or change direction.",
            getSynergies = () =>
                $"• <b>Dive Cancel:</b> Press {GameInput.GetJumpLabel()} during a Dive to cancel into a Double Jump while refreshing your Dive token.\n" +
                $"• <b>Wall Jump Synergy:</b> Wall Jumping does NOT consume Double Jump, and consuming your Double Jump in mid-air resets the same-wall Wall Jump restriction so you can jump off that wall again.\n" +
                $"• <b>Long Jump Cancel:</b> Double-jumping out of a Long Jump carries the Long Jump's horizontal momentum cleanly.\n" +
                $"• <b>Wall Run Refresh:</b> Starting a Wall Run restores your Double Jump. Note: Double-jumping resets the grounded Jump Chain."
        },
        new MoveGuideEntry
        {
            id = "WallJump",
            displayName = "Wall Jump",
            cardLabel = "Card: Lightweight",
            cardKind = CardRequirementKind.DoubleJumpCard,
            getInputHint = () => $"Press {GameInput.GetJumpLabel()} against a wall",
            getTips = () =>
                $"• Unlocked alongside <b>Double Jump (Lightweight)</b>.\n" +
                $"• Press <b>{GameInput.GetJumpLabel()}</b> while airborne against a wall (when not Wall-Running—release <b>{GameInput.GetSprintLabel()}</b> or approach at <= 45° head-on slant on wall-runnable walls) to kick away cleanly.\n" +
                $"• <b>Same-Wall Rule:</b> You cannot Wall Jump twice off the same wall unless you Wall Jump off an opposing wall at an acute angle, touch the ground, or consume your Double Jump.\n" +
                $"• <b>Direction Lock:</b> Locks your movement direction away from the wall until just before the jump's peak.",
            getSynergies = () =>
                $"• <b>Double Jump Preserved:</b> Wall Jumping does NOT consume your Double Jump—use Double Jump mid-air to adjust, climb, or reset your same-wall restriction.\n" +
                $"• <b>Wall Jump -> Turn Around -> Dive:</b> As soon as the direction lock releases just before the jump peak, turn toward the wall and press <b>{GameInput.GetDiveLabel()}</b> to clear the top.\n" +
                $"• <b>Wall Run Separation:</b> Wall-Running requires holding <b>{GameInput.GetSprintLabel()}</b> and approaching at > 45° slant; otherwise, you stay ready to Wall Jump."
        },
        new MoveGuideEntry
        {
            id = "JumpChain",
            displayName = "Jump Chain",
            cardLabel = "Card: Lightweight",
            cardKind = CardRequirementKind.DoubleJumpCard,
            getInputHint = () => $"3x {GameInput.GetJumpLabel()} while moving",
            getTips = () =>
                $"• Unlocked alongside <b>Double Jump (Lightweight)</b>.\n" +
                $"• Move forward and press <b>{GameInput.GetJumpLabel()}</b> upon landing three times in a row (within ~0.25s of each touchdown and in roughly the same direction).\n" +
                $"• The 3rd jump launches a high-arc <b>Triple Jump</b> with a forward speed burst and spin.",
            getSynergies = () =>
                $"• <b>Preserve the Chain:</b> Using Double Jump, Crouch, Dive, Dash, Ground Pound, or Wall Run between steps breaks the chain—save aerial moves until after the 3rd jump launches.\n" +
                $"• <b>Triple Jump -> Dive:</b> Follow the Triple Jump apex with <b>{GameInput.GetDiveLabel()}</b> (or Double Jump) to cover massive distance."
        },
        new MoveGuideEntry
        {
            id = "Sprint",
            displayName = "Sprint",
            cardLabel = "Card: New Shoes",
            cardKind = CardRequirementKind.SprintCard,
            getInputHint = () => $"Hold {GameInput.GetSprintLabel()}",
            getTips = () =>
                $"• Unlocked by picking the <b>New Shoes</b> card (duplicates increase sprint speed).\n" +
                $"• Hold <b>{GameInput.GetSprintLabel()}</b> while moving on the ground to run significantly faster than walking speed.",
            getSynergies = () =>
                $"• <b>Long Jump & Jump Chain:</b> Higher sprint speed carries directly into Long Jumps and Triple Jumps.\n" +
                $"• <b>Dash & Wall Run:</b> Double-tap {GameInput.GetSprintLabel()} to Dash (once unlocked), and Wall Run speed scales with your sprint speed."
        },
        new MoveGuideEntry
        {
            id = "Dash",
            displayName = "Dash",
            cardLabel = "Card: Gassy",
            cardKind = CardRequirementKind.DashCard,
            getInputHint = () => $"Double-tap {GameInput.GetSprintLabel()}",
            getTips = () =>
                $"• Unlocked by picking the <b>Gassy</b> card (duplicates increase dash speed).\n" +
                $"• Double-tap <b>{GameInput.GetSprintLabel()}</b> quickly (within 0.3s) to burst horizontally in your movement direction—works both on the ground and in mid-air.\n" +
                $"• Has a short cooldown after touching the ground.",
            getSynergies = () =>
                $"• <b>Backflip Refresh:</b> Performing a Backflip immediately resets Dash so you can Dash again right after.\n" +
                $"• <b>Ledge Wall Jump Refresh:</b> Jumping off a grabbed ledge resets Dash cooldown.\n" +
                $"• <b>Long Jump Combo:</b> Dash remains available mid-air after a Long Jump.\n" +
                $"• Cannot be started while Crouching, Diving, or Ground Pounding."
        },
        new MoveGuideEntry
        {
            id = "Dive",
            displayName = "Dive",
            cardLabel = "Card: Ballsy",
            cardKind = CardRequirementKind.DiveCard,
            getInputHint = () => $"Press {GameInput.GetDiveLabel()}",
            getTips = () =>
                $"• Unlocked by picking the <b>Ballsy</b> card (duplicates increase dive speed).\n" +
                $"• Press <b>{GameInput.GetDiveLabel()}</b> to lunge forward with a quick upward pop.\n" +
                $"• Can only be used once per airtime until refreshed by landing, jumping, wall-running, wall-jumping, or ledge-jumping.",
            getSynergies = () =>
                $"• <b>Dive -> Ground Pound:</b> Press <b>{GameInput.GetCrouchLabel()}</b> at any point mid-Dive (including while falling) to cancel immediately into a Ground Pound (does not restore your Dive token unless refreshed by Double Jump, Wall Jump, or landing).\n" +
                $"• <b>Dive -> Jump / Double Jump / Wall Jump:</b> Press <b>{GameInput.GetJumpLabel()}</b> mid-Dive to cancel into a jump (refreshing your Dive!).\n" +
                $"• <b>Ground Pound -> Dive:</b> Cancel a Ground Pound with <b>{GameInput.GetDiveLabel()}</b> if your Dive token has not been spent this airtime."
        },
        new MoveGuideEntry
        {
            id = "Crouch",
            displayName = "Crouch",
            cardLabel = "Card: Knee Surgery",
            cardKind = CardRequirementKind.CrouchCard,
            getInputHint = () => $"Hold {GameInput.GetCrouchLabel()}",
            getTips = () =>
                $"• Unlocked by picking the <b>Knee Surgery</b> card (duplicates increase crouch speed).\n" +
                $"• Hold <b>{GameInput.GetCrouchLabel()}</b> on the ground to shrink Yo and slip under tight spaces.\n" +
                $"• Unlocking Knee Surgery also unlocks <b>Backflip</b> and <b>Long Jump</b>.",
            getSynergies = () =>
                $"• <b>Backflip Setup:</b> Hold {GameInput.GetCrouchLabel()} on the ground for ~0.22s, then press <b>{GameInput.GetJumpLabel()}</b>.\n" +
                $"• <b>Long Jump Setup:</b> While moving, tap {GameInput.GetCrouchLabel()} and quickly press <b>{GameInput.GetJumpLabel()}</b>.\n" +
                $"• <b>Mid-Air Ground Pound:</b> Pressing {GameInput.GetCrouchLabel()} in the air triggers Ground Pound."
        },
        new MoveGuideEntry
        {
            id = "Slide",
            displayName = "Slide",
            cardLabel = "Card: Knee Surgery",
            cardKind = CardRequirementKind.CrouchCard,
            hiddenForNow = true,
            getInputHint = () => $"Hold {GameInput.GetCrouchLabel()} while fast / on slope",
            getTips = () =>
                $"• Unlocked alongside <b>Crouch (Knee Surgery)</b>.\n" +
                $"• Hold <b>{GameInput.GetCrouchLabel()}</b> while moving faster than walk speed, moving down a slope, or landing from air momentum.\n" +
                $"• Builds speed downhill, slows gradually on flat ground, brakes uphill, and shrinks your hitbox cleanly without squashing Yo.",
            getSynergies = () =>
                $"• <b>Dive -> Slide:</b> Hold {GameInput.GetCrouchLabel()} while landing from a Dive to chain straight into a high-speed Slide.\n" +
                $"• <b>Slide -> Jump:</b> Press <b>{GameInput.GetJumpLabel()}</b> mid-Slide to launch with your carried slide speed.\n" +
                $"• <b>Slide -> Dive:</b> Press <b>{GameInput.GetDiveLabel()}</b> during a Slide to pop out into a Dive."
        },
        new MoveGuideEntry
        {
            id = "Backflip",
            displayName = "Backflip",
            cardLabel = "Card: Knee Surgery",
            cardKind = CardRequirementKind.CrouchCard,
            getInputHint = () => $"Hold {GameInput.GetCrouchLabel()} -> {GameInput.GetJumpLabel()}",
            getTips = () =>
                $"• Unlocked alongside <b>Crouch (Knee Surgery)</b>.\n" +
                $"• Hold <b>{GameInput.GetCrouchLabel()}</b> on the ground for ~0.22s (until Backflip lights up on the HUD), then press <b>{GameInput.GetJumpLabel()}</b>.\n" +
                $"• Launches Yo backward in a high arc (1.32x regular jump height)—ideal for scaling high ledges.",
            getSynergies = () =>
                $"• <b>Aerial Cooldown Reset:</b> Backflip immediately refreshes <b>Dash</b>, <b>Dive</b>, and <b>Ground Pound</b>, and keeps <b>Double Jump</b> ready.\n" +
                $"• <b>Backflip -> Dive / Dash:</b> Reach high vertical ledges by backflipping up, then Diving or Dashing forward onto the platform."
        },
        new MoveGuideEntry
        {
            id = "LongJump",
            displayName = "Long Jump",
            cardLabel = "Card: Knee Surgery",
            cardKind = CardRequirementKind.CrouchCard,
            getInputHint = () => $"Move + {GameInput.GetCrouchLabel()} + {GameInput.GetJumpLabel()}",
            getTips = () =>
                $"• Unlocked alongside <b>Crouch (Knee Surgery)</b>.\n" +
                $"• While running on the ground, tap <b>{GameInput.GetCrouchLabel()}</b> and press <b>{GameInput.GetJumpLabel()}</b> right after (within ~0.22s) or at the same time.\n" +
                $"• Launches Yo forward at high horizontal speed in a low, far-reaching arc.",
            getSynergies = () =>
                $"• <b>Long Jump -> Double Jump:</b> Cancel mid-air into Double Jump while carrying your Long Jump speed into the jump.\n" +
                $"• <b>Long Jump -> Dive / Dash / Ground Pound:</b> All remain available mid-air to extend distance, adjust landing, or slam down."
        },
        new MoveGuideEntry
        {
            id = "WallRun",
            displayName = "Wall Run",
            cardLabel = "Card: Parkour",
            cardKind = CardRequirementKind.WallRunCard,
            getInputHint = () => $"Hold {GameInput.GetSprintLabel()} + > 45° slant on wall ({GameInput.GetJumpLabel()} to leap off)",
            getTips = () =>
                $"• Unlocked by picking the <b>Parkour</b> card (duplicates increase wall-run speed).\n" +
                $"• <b>Hold {GameInput.GetSprintLabel()}</b> while airborne and approach a wall-runnable wall at a slant greater than <b>45 degrees</b> to attach and run along it.\n" +
                $"• Releasing {GameInput.GetSprintLabel()} or approaching head-on (<= 45°) prevents accidental Wall Runs so you can <b>Wall Jump</b> instead.\n" +
                $"• <b>Air Limit:</b> You can perform at most <b>2 Wall Runs per airtime</b>, and the second must be on a <b>different wall</b>. Touching the ground resets this.",
            getSynergies = () =>
                $"• <b>Resource Reset:</b> Starting a Wall Run refreshes your <b>Double Jump</b> and <b>Dive</b> token (leaping off also resets Dive).\n" +
                $"• <b>Wall Run -> Wall Jump / Dive / Dash:</b> Chain a Wall Run into a Wall Jump on an opposing wall, or Dive/Air Dash across wide gaps.\n" +
                $"• <b>Ledge Grab:</b> Grabbing a ledge and Ledge Wall Jumping resets your Wall Run air limit."
        },
        new MoveGuideEntry
        {
            id = "GroundPound",
            displayName = "Ground Pound",
            cardLabel = "Base Move",
            cardKind = CardRequirementKind.NoneBaseMove,
            getInputHint = () => $"Press {GameInput.GetCrouchLabel()} in mid-air (or mid-Dive)",
            getTips = () =>
                $"• Available from the start—no card required.\n" +
                $"• Press <b>{GameInput.GetCrouchLabel()}</b> while airborne (including mid-Dive) to pause briefly in a flip, then plummet straight down.\n" +
                $"• Great for stopping horizontal momentum precisely over small platforms.",
            getSynergies = () =>
                $"• <b>Dive -> Ground Pound:</b> Cancel a Dive directly into a Ground Pound (does not restore your spent Dive token unless you Double Jump, Wall Jump, or land).\n" +
                $"• <b>Ground Pound -> Dive:</b> If your Dive token wasn't spent yet, press <b>{GameInput.GetDiveLabel()}</b> during windup or fall for a boosted forward-upward Dive.\n" +
                $"• <b>Ground Pound -> Jump:</b> Press <b>{GameInput.GetJumpLabel()}</b> if you still have jumps left to abort the plummet.\n" +
                $"• <b>Refreshes:</b> Backflip, Long Jump, Wall Run, Wall Jump, and Ledge Wall Jump reset Ground Pound."
        },
        new MoveGuideEntry
        {
            id = "LedgeGrab",
            displayName = "Ledge Grab & Mantle",
            cardLabel = "Base Move",
            cardKind = CardRequirementKind.NoneBaseMove,
            getInputHint = () => $"Auto-grab ledge | Forward: Mantle | {GameInput.GetJumpLabel()}: Ledge Jump",
            getTips = () =>
                $"• Available from the start—no card required.\n" +
                $"• Automatically grabs onto reachable ledges when falling or descending near an edge.\n" +
                $"• While hanging: push <b>Forward</b> to Mantle up, press <b>{GameInput.GetCrouchLabel()}</b> / Back to Drop, or press <b>{GameInput.GetJumpLabel()}</b> for a Ledge Jump.",
            getSynergies = () =>
                $"• <b>Full Cooldown Reset:</b> Performing a <b>Ledge Jump</b> immediately resets cooldowns for <b>Dash</b>, <b>Dive</b>, <b>Wall Run</b>, and <b>Ground Pound</b>.\n" +
                $"• <b>Save Botched Jumps:</b> Even if you barely miss a jump after Diving, Dashing, or Wall Jumping, grabbing the ledge lets you recover or Ledge Jump higher."
        }
    };

    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

    public static MoveGuideUI CreateOrFind(Transform canvasRoot, TMP_FontAsset font = null, CardLibrary library = null)
    {
        if (canvasRoot == null) return null;
        MoveGuideUI existing = canvasRoot.GetComponentInChildren<MoveGuideUI>(true);
        if (existing != null)
        {
            if (font != null && existing.uiFont == null) existing.uiFont = font;
            if (library != null && existing.cardLibrary == null) existing.cardLibrary = library;
            return existing;
        }

        GameObject host = new GameObject("MoveGuideOverlay", typeof(RectTransform));
        host.transform.SetParent(canvasRoot, false);
        RectTransform rt = host.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        host.transform.SetAsLastSibling();

        MoveGuideUI ui = host.AddComponent<MoveGuideUI>();
        ui.uiFont = font;
        ui.cardLibrary = library;
        ui.BuildUI();
        ui.Close(instant: true);
        return ui;
    }

    public void SetCardLibrary(CardLibrary library)
    {
        if (library != null) cardLibrary = library;
    }

    public void Open()
    {
        if (panelRoot == null) BuildUI();
        transform.SetAsLastSibling();
        panelRoot.SetActive(true);
        ShowListPage(preferredMoveIndex: 0);
    }

    public void Close(bool instant = false)
    {
        pageState = PageState.Closed;
        if (panelRoot != null) panelRoot.SetActive(false);
        if (!instant)
        {
            CloseRequested?.Invoke();
        }
    }

    private void Update()
    {
        if (!IsOpen) return;

        RefreshFocusOutlines();
        RefreshDynamicInputHints(force: false);

        if (GameInput.WasUICancelPressedThisFrame())
        {
            if (pageState == PageState.MoveDetail)
            {
                ShowListPage(currentMoveIndex);
            }
            else
            {
                Close();
            }
            return;
        }

        GameObject activeRoot = pageState == PageState.MoveDetail ? detailPage : listPage;
        Selectable fallback = pageState == PageState.MoveDetail
            ? (Selectable)backToListButton
            : (gridButtons.Count > 0 ? gridButtons[0].button : listBackButton);
        UIControllerNavigation.EnsureSelectionOnNavigate(activeRoot, fallback);
    }

    private void ShowListPage(int preferredMoveIndex = 0)
    {
        pageState = PageState.MoveList;
        listPage.SetActive(true);
        detailPage.SetActive(false);
        RefreshDynamicInputHints(force: true);

        Selectable target = listBackButton;
        if (preferredMoveIndex >= 0 && preferredMoveIndex < gridButtons.Count)
        {
            target = gridButtons[preferredMoveIndex].button;
        }
        UIControllerNavigation.SelectFirstSelectable(listPage, target);
    }

    private void ShowMoveDetail(int moveIndex)
    {
        MoveGuideEntry[] moves = VisibleMoves;
        if (moveIndex < 0 || moveIndex >= moves.Length) return;
        currentMoveIndex = moveIndex;
        pageState = PageState.MoveDetail;
        listPage.SetActive(false);
        detailPage.SetActive(true);

        PopulateDetailPage(moves[moveIndex]);
        RefreshDynamicInputHints(force: true);
        UIControllerNavigation.SelectFirstSelectable(detailPage, backToListButton);
    }

    private void PopulateDetailPage(MoveGuideEntry entry)
    {
        if (detailTitleText != null)
        {
            detailTitleText.text = entry.displayName.ToUpperInvariant();
        }

        if (detailControlsBadge != null)
        {
            string hint = entry.getInputHint != null ? entry.getInputHint() : string.Empty;
            detailControlsBadge.text = $"{entry.cardLabel}   |   Controls: <color=#FFD859>{hint}</color>";
        }

        if (detailTipsBody != null)
        {
            detailTipsBody.text = entry.getTips != null ? entry.getTips() : string.Empty;
        }

        if (detailSynergiesBody != null)
        {
            detailSynergiesBody.text = entry.getSynergies != null ? entry.getSynergies() : string.Empty;
        }

        Texture2D cardTex = ResolveCardTexture(entry.cardKind);
        bool hasCardTexture = entry.cardKind != CardRequirementKind.NoneBaseMove && cardTex != null;

        if (detailCardHeaderLabel != null)
        {
            detailCardHeaderLabel.text = entry.cardKind == CardRequirementKind.NoneBaseMove
                ? "UNLOCK REQUIREMENT"
                : "REQUIRED CARD";
        }

        if (detailCardRawImage != null)
        {
            detailCardRawImage.gameObject.SetActive(hasCardTexture);
            detailCardRawImage.texture = cardTex;
        }

        if (detailBaseCardBadge != null)
        {
            detailBaseCardBadge.SetActive(!hasCardTexture);
        }

        if (detailBaseCardBadgeText != null && !hasCardTexture)
        {
            detailBaseCardBadgeText.text = entry.cardKind == CardRequirementKind.NoneBaseMove
                ? "BASE MOVE\n\nNo Card Required\n(Always Unlocked)"
                : $"{entry.cardLabel}\n\n(Card Preview Unavailable)";
        }

        if (detailCardFooterLabel != null)
        {
            detailCardFooterLabel.text = entry.cardKind == CardRequirementKind.NoneBaseMove
                ? "Available from the start of every run"
                : entry.cardLabel;
        }
    }

    private void RefreshDynamicInputHints(bool force)
    {
        bool usingGamepad = GameInput.LastUsedGamepad;
        GamepadBrand brand = usingGamepad ? GameInput.LastGamepadBrand : GamepadBrand.None;
        if (!force &&
            lastUsingGamepad.HasValue &&
            lastUsingGamepad.Value == usingGamepad &&
            (!usingGamepad || lastGamepadBrand == brand) &&
            lastBindingsVersion == GameInput.BindingsVersion)
        {
            return;
        }

        lastUsingGamepad = usingGamepad;
        lastGamepadBrand = brand;
        lastBindingsVersion = GameInput.BindingsVersion;

        MoveGuideEntry[] moves = VisibleMoves;
        for (int i = 0; i < gridButtons.Count; i++)
        {
            MoveGridButtonUI item = gridButtons[i];
            if (item.hintLabel != null && item.index >= 0 && item.index < moves.Length)
            {
                MoveGuideEntry entry = moves[item.index];
                string hint = entry.getInputHint != null ? entry.getInputHint() : string.Empty;
                item.hintLabel.text = $"{entry.cardLabel}\n<color=#8BE0FF>{hint}</color>";
            }
        }

        if (pageState == PageState.MoveDetail && currentMoveIndex >= 0 && currentMoveIndex < moves.Length)
        {
            PopulateDetailPage(moves[currentMoveIndex]);
        }
    }

    private Texture2D ResolveCardTexture(CardRequirementKind kind)
    {
        CardLibrary lib = EnsureCardLibrary();
        if (lib == null) return null;

        switch (kind)
        {
            case CardRequirementKind.CrouchCard: return lib.crouchCard;
            case CardRequirementKind.SprintCard: return lib.sprintCard;
            case CardRequirementKind.DoubleJumpCard: return lib.doubleJumpCard;
            case CardRequirementKind.DashCard: return lib.dashCard;
            case CardRequirementKind.WallRunCard: return lib.wallRunCard;
            case CardRequirementKind.DiveCard: return lib.diveCard;
            default: return null;
        }
    }

    private CardLibrary EnsureCardLibrary()
    {
        if (cardLibrary != null) return cardLibrary;

        cardLibrary = Resources.Load<CardLibrary>("CardLibrary");
        if (cardLibrary != null) return cardLibrary;

#if UNITY_EDITOR
        cardLibrary = UnityEditor.AssetDatabase.LoadAssetAtPath<CardLibrary>("Assets/Scripts/ObjectsLogic/CardLibrary.asset");
#endif
        return cardLibrary;
    }

    private void BuildUI()
    {
        if (uiFont == null)
        {
            TextMeshProUGUI existingTmp = transform.root.GetComponentInChildren<TextMeshProUGUI>(true);
            if (existingTmp != null) uiFont = existingTmp.font;
        }

        focusOutlines.Clear();

        panelRoot = CreatePanel("GuideBackdrop", transform, Vector2.zero, Vector2.one,
            new Color(0.03f, 0.04f, 0.07f, 0.94f));

        GameObject frame = CreatePanel("GuideFrame", panelRoot.transform,
            new Vector2(0.07f, 0.055f), new Vector2(0.93f, 0.945f),
            new Color(0.08f, 0.10f, 0.16f, 0.98f));

        BuildListPage(frame.transform);
        BuildDetailPage(frame.transform);

        UIControllerNavigation.EnsureSelectedVisuals(panelRoot);
    }

    private void BuildListPage(Transform parent)
    {
        listPage = new GameObject("MoveListPage", typeof(RectTransform));
        listPage.transform.SetParent(parent, false);
        StretchRect(listPage.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);

        TextMeshProUGUI header = CreateTMP("GuideHeader", listPage.transform, "MOVE GUIDE", 34f, FontStyles.Bold,
            new Color(1f, 0.85f, 0.35f, 1f), TextAlignmentOptions.Center);
        StretchRect(header.rectTransform, new Vector2(0.03f, 0.905f), new Vector2(0.97f, 0.985f));

        TextMeshProUGUI subtitle = CreateTMP("GuideSubtitle", listPage.transform,
            "Select any move to view what it does, combos with other moves, its unlock card, and a preview.",
            17f, FontStyles.Normal, new Color(0.78f, 0.85f, 0.96f, 1f), TextAlignmentOptions.Center);
        StretchRect(subtitle.rectTransform, new Vector2(0.04f, 0.855f), new Vector2(0.96f, 0.91f));

        GameObject gridPanel = CreatePanel("MoveGridContainer", listPage.transform,
            new Vector2(0.03f, 0.115f), new Vector2(0.97f, 0.845f),
            new Color(0.10f, 0.12f, 0.19f, 0.92f));

        gridButtons.Clear();
        MoveGuideEntry[] moves = VisibleMoves;
        int total = moves.Length;
        int totalRows = Mathf.CeilToInt(total / (float)GridColumns);
        float padX = 0.015f;
        float padY = 0.02f;
        float gapX = 0.012f;
        float gapY = 0.018f;
        float cellW = (1f - padX * 2f - gapX * (GridColumns - 1)) / GridColumns;
        float cellH = (1f - padY * 2f - gapY * (totalRows - 1)) / totalRows;

        for (int i = 0; i < total; i++)
        {
            int row = i / GridColumns;
            int col = i % GridColumns;
            float xMin = padX + col * (cellW + gapX);
            float xMax = xMin + cellW;
            float yMax = 1f - padY - row * (cellH + gapY);
            float yMin = yMax - cellH;

            MoveGuideEntry entry = moves[i];
            int capturedIndex = i;

            bool isBase = entry.cardKind == CardRequirementKind.NoneBaseMove;
            Color cardBg = isBase
                ? new Color(0.14f, 0.21f, 0.31f, 1f)
                : new Color(0.14f, 0.17f, 0.26f, 1f);

            GameObject btnObj = CreatePanel($"MoveBtn_{entry.id}", gridPanel.transform,
                new Vector2(xMin, yMin), new Vector2(xMax, yMax), cardBg);
            UnityEngine.UI.Button btn = ConfigureStyledButton(btnObj);
            btn.onClick.AddListener(() => ShowMoveDetail(capturedIndex));
            RegisterFocusOutline(btn);

            TextMeshProUGUI nameTxt = CreateTMP("MoveTitle", btnObj.transform, entry.displayName,
                21f, FontStyles.Bold, new Color(1f, 0.90f, 0.45f, 1f), TextAlignmentOptions.Left);
            StretchRect(nameTxt.rectTransform, new Vector2(0.05f, 0.50f), new Vector2(0.95f, 0.92f));

            TextMeshProUGUI hintTxt = CreateTMP("MoveHint", btnObj.transform, string.Empty,
                14f, FontStyles.Normal, new Color(0.84f, 0.89f, 0.97f, 1f), TextAlignmentOptions.TopLeft);
            hintTxt.textWrappingMode = TextWrappingModes.Normal;
            StretchRect(hintTxt.rectTransform, new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.50f));

            gridButtons.Add(new MoveGridButtonUI
            {
                index = i,
                button = btn,
                hintLabel = hintTxt
            });
        }

        listBackButton = CreateButton("GuideBackButton", listPage.transform, "Back",
            new Vector2(0.75f, 0.022f), new Vector2(0.97f, 0.095f),
            new Color(0.18f, 0.29f, 0.48f, 1f), out _);
        listBackButton.onClick.AddListener(() => Close());
        RegisterFocusOutline(listBackButton);

        WireListGridNavigation(totalRows);
    }

    private void WireListGridNavigation(int totalRows)
    {
        int total = gridButtons.Count;
        for (int i = 0; i < total; i++)
        {
            int row = i / GridColumns;
            int col = i % GridColumns;
            Navigation nav = new Navigation { mode = Navigation.Mode.Explicit };

            if (col > 0) nav.selectOnLeft = gridButtons[i - 1].button;
            if (col < GridColumns - 1 && i + 1 < total) nav.selectOnRight = gridButtons[i + 1].button;

            int upIndex = (row - 1) * GridColumns + col;
            if (row > 0 && upIndex >= 0 && upIndex < total)
            {
                nav.selectOnUp = gridButtons[upIndex].button;
            }

            int downIndex = (row + 1) * GridColumns + col;
            if (row + 1 < totalRows)
            {
                if (downIndex < total)
                {
                    nav.selectOnDown = gridButtons[downIndex].button;
                }
                else
                {
                    nav.selectOnDown = listBackButton;
                }
            }
            else
            {
                nav.selectOnDown = listBackButton;
            }

            gridButtons[i].button.navigation = nav;
        }

        if (listBackButton != null && total > 0)
        {
            Navigation backNav = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = gridButtons[total - 1].button
            };
            listBackButton.navigation = backNav;
        }
    }

    private void BuildDetailPage(Transform parent)
    {
        detailPage = new GameObject("MoveDetailPage", typeof(RectTransform));
        detailPage.transform.SetParent(parent, false);
        StretchRect(detailPage.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);

        // Top Header
        detailTitleText = CreateTMP("DetailTitle", detailPage.transform, "MOVE", 34f, FontStyles.Bold,
            new Color(1f, 0.85f, 0.35f, 1f), TextAlignmentOptions.Center);
        StretchRect(detailTitleText.rectTransform, new Vector2(0.03f, 0.905f), new Vector2(0.97f, 0.985f));

        detailControlsBadge = CreateTMP("DetailControlsBadge", detailPage.transform, string.Empty, 17f, FontStyles.Bold,
            new Color(0.84f, 0.91f, 0.98f, 1f), TextAlignmentOptions.Center);
        StretchRect(detailControlsBadge.rectTransform, new Vector2(0.03f, 0.852f), new Vector2(0.97f, 0.905f));

        // Left Column Top: Card Visual Slot
        GameObject cardSlotPanel = CreatePanel("CardVisualSlot", detailPage.transform,
            new Vector2(0.03f, 0.44f), new Vector2(0.39f, 0.84f),
            new Color(0.11f, 0.14f, 0.21f, 0.96f));

        detailCardHeaderLabel = CreateTMP("CardHeader", cardSlotPanel.transform, "REQUIRED CARD", 16f, FontStyles.Bold,
            new Color(1f, 0.84f, 0.32f, 1f), TextAlignmentOptions.Center);
        StretchRect(detailCardHeaderLabel.rectTransform, new Vector2(0.04f, 0.87f), new Vector2(0.96f, 0.97f));

        GameObject cardFrame = CreatePanel("CardImageFrame", cardSlotPanel.transform,
            new Vector2(0.08f, 0.14f), new Vector2(0.92f, 0.86f),
            new Color(0.06f, 0.08f, 0.13f, 0.95f));

        GameObject rawObj = new GameObject("CardRawImage", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        rawObj.transform.SetParent(cardFrame.transform, false);
        StretchRect(rawObj.GetComponent<RectTransform>(), new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f));
        detailCardRawImage = rawObj.GetComponent<RawImage>();
        detailCardRawImage.raycastTarget = false;
        AspectRatioFitter fitter = rawObj.GetComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = CardAspectRatio;

        detailBaseCardBadge = CreatePanel("BaseMoveCardBadge", cardFrame.transform,
            new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f),
            new Color(0.13f, 0.19f, 0.30f, 1f));
        detailBaseCardBadgeText = CreateTMP("BaseBadgeText", detailBaseCardBadge.transform,
            "BASE MOVE\n\nNo Card Required", 19f, FontStyles.Bold,
            new Color(0.75f, 0.93f, 1f, 1f), TextAlignmentOptions.Center);
        detailBaseCardBadgeText.textWrappingMode = TextWrappingModes.Normal;
        StretchRect(detailBaseCardBadgeText.rectTransform, new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f));

        detailCardFooterLabel = CreateTMP("CardFooter", cardSlotPanel.transform, string.Empty, 15f, FontStyles.Bold,
            new Color(0.84f, 0.90f, 0.98f, 1f), TextAlignmentOptions.Center);
        StretchRect(detailCardFooterLabel.rectTransform, new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.13f));

        // Left Column Bottom: Video Preview Slot (16:9 black box with "Placeholder" text inside)
        GameObject videoPanel = CreatePanel("VideoPreviewSlot", detailPage.transform,
            new Vector2(0.03f, 0.115f), new Vector2(0.39f, 0.42f),
            new Color(0.11f, 0.14f, 0.21f, 0.96f));

        TextMeshProUGUI videoHeader = CreateTMP("VideoHeader", videoPanel.transform, "IN-GAME PREVIEW", 16f, FontStyles.Bold,
            new Color(0.45f, 0.85f, 1f, 1f), TextAlignmentOptions.Center);
        StretchRect(videoHeader.rectTransform, new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.97f));

        GameObject videoFrame = new GameObject("VideoPreviewFrame", typeof(RectTransform));
        videoFrame.transform.SetParent(videoPanel.transform, false);
        StretchRect(videoFrame.GetComponent<RectTransform>(), new Vector2(0.05f, 0.07f), new Vector2(0.95f, 0.82f));

        GameObject blackBox = CreatePanel("VideoPlaceholderBox", videoFrame.transform,
            Vector2.zero, Vector2.one,
            Color.black);
        AspectRatioFitter videoFitter = blackBox.AddComponent<AspectRatioFitter>();
        videoFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        videoFitter.aspectRatio = VideoPreviewAspectRatio;

        TextMeshProUGUI placeholderTxt = CreateTMP("PlaceholderText", blackBox.transform, "Placeholder", 22f, FontStyles.Bold,
            new Color(0.82f, 0.85f, 0.90f, 1f), TextAlignmentOptions.Center);
        StretchRect(placeholderTxt.rectTransform, Vector2.zero, Vector2.one);

        // Right Column Top: What It Does & Tips
        GameObject tipsCard = CreatePanel("TipsPanel", detailPage.transform,
            new Vector2(0.41f, 0.48f), new Vector2(0.97f, 0.84f),
            new Color(0.11f, 0.14f, 0.21f, 0.95f));

        TextMeshProUGUI tipsHeader = CreateTMP("TipsHeader", tipsCard.transform, "WHAT IT DOES & TIPS", 20f, FontStyles.Bold,
            new Color(1f, 0.84f, 0.32f, 1f), TextAlignmentOptions.Left);
        StretchRect(tipsHeader.rectTransform, new Vector2(0.035f, 0.84f), new Vector2(0.965f, 0.965f));

        detailTipsBody = CreateTMP("TipsBody", tipsCard.transform, string.Empty, 17f, FontStyles.Normal,
            new Color(0.93f, 0.95f, 0.98f, 1f), TextAlignmentOptions.TopLeft);
        detailTipsBody.textWrappingMode = TextWrappingModes.Normal;
        StretchRect(detailTipsBody.rectTransform, new Vector2(0.035f, 0.05f), new Vector2(0.965f, 0.82f));

        // Right Column Bottom: How It Works With Other Moves
        GameObject synCard = CreatePanel("SynergiesPanel", detailPage.transform,
            new Vector2(0.41f, 0.115f), new Vector2(0.97f, 0.46f),
            new Color(0.11f, 0.14f, 0.21f, 0.95f));

        TextMeshProUGUI synHeader = CreateTMP("SynergiesHeader", synCard.transform, "HOW IT WORKS WITH OTHER MOVES", 20f, FontStyles.Bold,
            new Color(0.45f, 0.85f, 1f, 1f), TextAlignmentOptions.Left);
        StretchRect(synHeader.rectTransform, new Vector2(0.035f, 0.84f), new Vector2(0.965f, 0.965f));

        detailSynergiesBody = CreateTMP("SynergiesBody", synCard.transform, string.Empty, 17f, FontStyles.Normal,
            new Color(0.93f, 0.95f, 0.98f, 1f), TextAlignmentOptions.TopLeft);
        detailSynergiesBody.textWrappingMode = TextWrappingModes.Normal;
        StretchRect(detailSynergiesBody.rectTransform, new Vector2(0.035f, 0.05f), new Vector2(0.965f, 0.82f));

        // Bottom Navigation Bar
        prevMoveButton = CreateButton("PrevMoveButton", detailPage.transform, "< Previous Move",
            new Vector2(0.03f, 0.022f), new Vector2(0.24f, 0.095f),
            new Color(0.16f, 0.22f, 0.36f, 1f), out _);
        prevMoveButton.onClick.AddListener(() =>
        {
            int count = VisibleMoves.Length;
            int prev = (currentMoveIndex - 1 + count) % count;
            ShowMoveDetail(prev);
        });
        RegisterFocusOutline(prevMoveButton);

        nextMoveButton = CreateButton("NextMoveButton", detailPage.transform, "Next Move >",
            new Vector2(0.26f, 0.022f), new Vector2(0.47f, 0.095f),
            new Color(0.16f, 0.22f, 0.36f, 1f), out _);
        nextMoveButton.onClick.AddListener(() =>
        {
            int count = VisibleMoves.Length;
            int next = (currentMoveIndex + 1) % count;
            ShowMoveDetail(next);
        });
        RegisterFocusOutline(nextMoveButton);

        backToListButton = CreateButton("AllMovesButton", detailPage.transform, "All Moves",
            new Vector2(0.55f, 0.022f), new Vector2(0.76f, 0.095f),
            new Color(0.20f, 0.33f, 0.54f, 1f), out _);
        backToListButton.onClick.AddListener(() => ShowListPage(currentMoveIndex));
        RegisterFocusOutline(backToListButton);

        closeGuideButton = CreateButton("CloseGuideButton", detailPage.transform, "Close",
            new Vector2(0.78f, 0.022f), new Vector2(0.97f, 0.095f),
            new Color(0.34f, 0.16f, 0.20f, 1f), out _);
        closeGuideButton.onClick.AddListener(() => Close());
        RegisterFocusOutline(closeGuideButton);

        prevMoveButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = nextMoveButton };
        nextMoveButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = prevMoveButton, selectOnRight = backToListButton };
        backToListButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = nextMoveButton, selectOnRight = closeGuideButton };
        closeGuideButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = backToListButton };

        detailPage.SetActive(false);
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

    private static UnityEngine.UI.Button ConfigureStyledButton(GameObject obj)
    {
        UnityEngine.UI.Button btn = obj.AddComponent<UnityEngine.UI.Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        cb.selectedColor = new Color(1f, 0.85f, 0.35f, 1f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        btn.colors = cb;
        return btn;
    }

    private GameObject CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        StretchRect(rt, anchorMin, anchorMax);
        obj.GetComponent<Image>().color = color;
        return obj;
    }

    private TextMeshProUGUI CreateTMP(string name, Transform parent, string text, float size, FontStyles style, Color color, TextAlignmentOptions align)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
        if (uiFont != null) tmp.font = uiFont;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 11f;
        tmp.fontSizeMax = size;
        tmp.raycastTarget = false;
        return tmp;
    }

    private UnityEngine.UI.Button CreateButton(string name, Transform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Color bgColor, out TextMeshProUGUI tmpLabel)
    {
        GameObject obj = CreatePanel(name, parent, anchorMin, anchorMax, bgColor);
        UnityEngine.UI.Button btn = ConfigureStyledButton(obj);

        tmpLabel = CreateTMP("Label", obj.transform, label, 19f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
        StretchRect(tmpLabel.rectTransform, new Vector2(0.05f, 0.1f), new Vector2(0.95f, 0.9f));
        return btn;
    }

    private static void StretchRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
