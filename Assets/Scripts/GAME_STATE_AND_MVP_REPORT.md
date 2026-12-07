# Gurt's Gambit â€” Game State & MVP Report (re-audit)

> **Snapshot:** `main` after the 34-commit pull (HEAD `427dab7`), Unity 6000.5.4f1, URP 17.5.
> **Method:** read-only static inspection (code, scene/prefab YAML, `git diff ad8fae6..HEAD`). **Nothing was compiled or run in Unity.** Items marked *(verify)* need a Play-Mode check. Line numbers are as of this HEAD.
> **Delta vs. the previous report:** new `YoRagdoll`, `LoadingScreenManager`, `TutorialMenu`; cards now grant Gurt upgrades; end-of-level now reloads `Main`; death now ragdolls then returns to the Main Menu; `Hazard`/kill-plane now deal damage.

---

## 1. Executive Summary & Current Build Status

**The full loop now exists and is much closer to demo-ready:** Menu â†’ loading screen â†’ tutorial â†’ procedural level â†’ end trigger â†’ card pick (Yo + Gurt upgrade) â†’ next level; death â†’ ragdoll â†’ loading â†’ menu. Remaining blockers are mostly *robustness* (HUD event leak after scene reload, pause edge cases, player-build compile errors) and *polish* (audio, unwired buttons).

| Area | State | Note |
|---|---|---|
| Main Menu â†’ Loading â†’ Main | âœ… | `MainMenu.cs:22` â†’ `LoadingScreenManager.LoadScene("Main")` |
| Tutorial overlay (first level only) | âœ… | `TutorialMenu.cs`; pauses, any key closes |
| Procedural level + NavMesh + Gurt | âœ… | unchanged, stable |
| Health / i-frames / flashes / HP bar | âœ… | `PlayerMovement.cs`, `PlayerDamageFlash.cs` |
| Death: ragdoll â†’ 5 s â†’ Menu | âœ… *(verify)* | `YoRagdoll.cs`, `PlayerMovement.cs:166-188` |
| End level â†’ card pick â†’ next level | âœ… *(verify)* | `CardUpgrade.cs:355-368` reloads `Main` (old "goes to menu" bug fixed) |
| Gurt upgrades via cards | âœ… | `CardUpgrade.cs:171-205` |
| HUD (score/collectibles) after reload | âŒ | `LevelUI` event leak (B1) â€” now hit every level |
| Pause menu | âš ï¸ | no guards (dead / cards / loading) (B2) |
| Settings | âŒ | buttons exist, do nothing (B4) |
| Standalone build | âŒ | `using UnityEditor;` in 2 runtime scripts (B3) |
| Audio | âŒ | level-object SFX only |

---

## 2. How to Play the Game (Current State)

### 2.1 Controls (legacy `Input` API; cards use `Mouse.current`)

| Action | Key | Unlocked by | Source |
|---|---|---|---|
| Move | **W A S D** | Base | `PlayerMovement.cs` |
| Look / zoom | Mouse / wheel | Base | `ThirdPersonCam.cs` |
| Jump | **Space** (coyote time) | Base | `PlayerMovement.cs:233` |
| Sprint | **Left Shift** (hold) | Sprint card | `:234`, flag `:346` |
| Crouch | **Left Ctrl** (hold) | Crouch card *(now in card pool)* | `:235`, `:342` |
| Double jump | Space in air | DoubleJump card (`JumpCount=2`) | `:347` |
| Dash | **Double-tap Shift** (0.3 s window, 3 s cooldown) | Dash card | `:460`, `:343` |
| Dive | **E** | Dive card | `:236`, `:344` |
| Wall-run | **Auto** near wall; Space = wall-jump | WallRun card | `WallRunning.cs`, `:345` |
| Slide | **Shift + Ctrl** | âš ï¸ `unlockedSlide` now defaults `true` and is never overwritten (`:282`) â†’ available from the start *(verify intent)* | `:467` |
| Pause | **Esc** | â€” | `InputsUI.cs:15` |
| Pick card | **Left click** | â€” | `CardUpgrade.cs:97` |
| Close tutorial | **Any key** | â€” | `TutorialMenu.cs:37` |

Numbers: walk 7, sprint 12, dive 12, dash 30 (0.2 s), jump 12, wall-run 8, crouch 5, air mult 0.4, gravity âˆ’35. HP 3, i-frames 3 s, knockback 22 h / 8 up.

### 2.2 Base kit vs. unlocks

| Ability | Base? | Source |
|---|---|---|
| Walk, Jump | âœ… | always |
| Slide | âœ… (see above) | default flag |
| Crouch, Sprint, DoubleJump, Dash, Dive, WallRun | âŒ | **Cards** (`CardUpgrade.cs:122-155`) or `GameManager` test toggles |
| Bonus jump / sprint / dive / crouch | âŒ | repeat card of an owned ability |
| Gurt Spit / Clone / Speed / Jump | âŒ | **Gurt's card pick** (`CardUpgrade.cs:171-205`); `None` card = Jump++ & Speed++ |

### 2.3 Core loop

```mermaid
flowchart LR
  A[Main Menu] -->|PLAY| L1[Loading screen]
  L1 --> M[Main scene]
  M --> T{first run?}
  T -->|yes| TUT[Tutorial overlay<br/>timeScale 0, any key]
  T -->|no| G
  TUT --> G[Gameplay: 4 chunks, Gurt chases]
  G -->|touch End Trigger| C[Cards x3<br/>Yo pick + Gurt steals one]
  C -->|~8 s| L2[Loading screen] --> M
  G -->|HP 0| R[Ragdoll 5 s] --> L3[Loading screen] --> A
  G -->|Esc| P[Pause] -->|Resume| G
  P -->|Main Menu| L3
```

Objectives: rings (+25), keys (+10) & locked doors, button-timed doors. Gurt is respawned at the player's chunk on chunk change.

### 2.4 Enemy & hazard rules

| Source | Effect | Source |
|---|---|---|
| Main Gurt touch | 1 dmg + knockback + 3 s i-frames (ignored while invincible) | `GurtAI.cs:612` |
| Mini Gurt touch | Slow; **1 dmg only if already slowed**; bounces away ~3 s | `MiniGurtAI.cs` |
| Spit | Slow only | `SpitProjectile.cs` |
| `Hazard` (lava) | 1 dmg via `TakeDamage(1, transform.up)` âš ï¸ passes a *direction* as a *position* | `Hazard.cs:9,17` |
| Fall (y < chunk start âˆ’ 10) | 1 dmg, then teleport to **previous** chunk spawn (if alive) | `LevelManager.cs:118-127` |
| HP 0 | `OnDeath` â†’ `YoRagdoll` â†’ 5 s â†’ `ResetGameManager` â†’ Menu | `PlayerMovement.cs:155-188` |

Visual cues: white flash (invincible, 0.12 s), 50 % green flash (slowed, 0.22 s), HP bar sprites + shake.

### 2.5 Testing toggles
Set on the **`GameManager` GameObject in `Main.unity` before Play** (read in `Awake`, `GameManager.cs:77`): `unlockAllAbilities`, `unlockSpecificAbilities`+list, `unlockAllGurtAbilities`, `unlockSpecificGurtAbilities`+list. All currently **0**. Don't use Gurt's own `has*` checkboxes. (`OnValidate` re-apply is now commented out, `GurtAI.cs:180-183`, so editing them no longer reverts but they are still overwritten by `ApplyUpgrades` on spawn.)
Note: `ResetGameManager()` (`GameManager.cs:176`) clears abilities; test toggles won't re-apply after a death/menu trip until the editor is restarted *(verify)*.

---

## 3. Scene Flow & Architecture Overview

**Enabled build scenes** (`ProjectSettings/EditorBuildSettings.asset`): `MainMenu` (0), `Main` (1). `1stScene`, `2ndScene`, `3rdScene`, `LevelChunks` are disabled.

```mermaid
flowchart TD
  MM[MainMenu scene<br/>MainMenu, LoadingScreenManager DDOL] -->|PlayGame| LS((LoadingScreenManager))
  LS --> MA[Main scene<br/>GameManager DDOL, LevelManager, UI Inputs,<br/>TutorialMenu, LevelUI, PanelHealth]
  MA -->|End trigger + card pick: LoadScene Main| LS
  MA -->|Death / Pauseâ†’Main Menu: LoadScene MainMenu| LS
  LS --> MM
```

`LoadingScreenManager` lives only in `MainMenu` (DDOL singleton). If `Main` is opened directly in the Editor, `Instance` is null and scripts fall back to plain `SceneManager.LoadScene` (death fallback loads `buildIndex - 1`).

**Managers:**
- `GameManager` (DDOL): score, collectibles, abilities, Gurt bonuses, `tutorialFlag`; duplicates destroy only the component.
- `LevelManager`: spawns chunks, bakes NavMesh, spawns Yo & Gurt, kill plane, `EndLevel()`.
- Player is **not** persistent: a fresh Yo is spawned per level; abilities come back from `GameManager` in `PlayerMovement.Start` (`:317`).

### Script interaction tree

```
GameManager (DDOL) â”€â”€ read by PlayerMovement.Start, GoblinAI.ApplyUpgrades, LevelManager, LevelUI, TutorialMenu
        â–² writes: CardUpgrade (Unlock/Increase*/GurtUnlock/GurtIncrease*), Collectible/KeyPickup (score)
        â”” ResetGameManager â† MainMenu.Start, InputsUI.ReturnToMainMenu, PlayerMovement.ReloadAfterDeath

LoadingScreenManager â† MainMenu.PlayGame, InputsUI.ReturnToMainMenu, PlayerMovement.ReloadAfterDeath, CardUpgrade.(end)

LevelManager â”€ LevelChunk x4 â”€ spawnPlayer â†’ Current.prefab (Yo)  / spawnGurt â†’ GoblinAI / spawnEnd â†’ LevelComplete
             â”€ AutoNavLinkGenerator â†’ NavMeshSurface x2, NavLinkCoordinator, NavAgentTypes
             â”€ EndLevel() destroys Gurt + minis ; kill plane â†’ PlayerMovement.TakeDamage

Current.prefab (Yo)
 â”œâ”€ PlayerMovement â”€â”€ WallRunning, PlayerDamageFlash (auto-added)
 â”‚     events OnDamaged/OnHealthChanged/OnInvincibilityChanged/OnDeath â†’ PlayerHealthBarUI, PlayerDamageFlash
 â””â”€ YoRagdoll â”€â”€ polls PlayerMovement.IsDead â†’ ActivateRagdoll (movement off, animator off, camera unparent)
                 â””â”€ GoblinAI.targetPlayer = null

GoblinAI â”€ PlayerMovement.TakeDamage â”€ SpitProjectile â†’ ApplySlow â”€ MiniGurtAI â†’ ApplySlow + TakeDamage (if was slowed)

LevelComplete â”€ LevelManager.EndLevel â”€ cameras â”€ spawns CardsParentObj â†’ UpgradeCard x3 (CardUpgrade)
 CardUpgrade â”€ GameManager.Unlock/Gurt* â”€ GurtGrabCard anim â”€ LoadingScreenManager.LoadScene("Main")

UI: LevelUI â† GameManager events | PlayerHealthBarUI â† PlayerMovement | InputsUI (Esc/pause) | TutorialMenu â†’ InputsUI.enabled
    MainMenu â†’ LoadingScreenManager
Level objects: Collectible/KeyPickup â†’ score Â· LockedDoor â† KeyPickup Â· Buttonâ†’ButtonDoorâ†’ButtonDoorRelay Â· BouncePad Â· PlatformMover Â· Hazard â†’ TakeDamage
```

**NavMesh:** one runtime bake of both surfaces (`Humanoid` h=2, `MiniGurt` h=1) in `LevelManager.Start` via `AutoNavLinkGenerator`; twin Humanoid/MiniGurt links; `NavLinkCoordinator` arbitrates per agent type. `NavForceChunk` unused.

---

## 4. Script Inventory (45 `.cs` under `Assets/Scripts` + `UnityPractical`)

| Script | Role | Status |
|---|---|---|
| `GameManager.cs` | DDOL singleton: score, abilities, Gurt bonuses, `tutorialFlag`, test toggles | Active |
| `Ability.cs`, `GurtAbility.cs` | `[Flags]` enums | Active |
| `PlayerMovement.cs` | Rigidbody controller + health/knockback/i-frames/slow/death reload | Active |
| `WallRunning.cs` | Auto wall-run | Active |
| `PlayerDamageFlash.cs` | White/green flash via `MaterialPropertyBlock` | Active |
| `YoRagdoll.cs` **(new)** | Death ragdoll, camera detach, Gurt target clear | Active / WIP (`rootFinder()` scene-walk every frame until bone found, log spam `:118-140`) |
| `ThirdPersonCam.cs` | Orbit cam | Active |
| `GurtAI.cs` (`GoblinAI`) | Main Gurt | Active |
| `MiniGurtAI.cs` | Mini Gurts | Active |
| `SpitProjectile.cs` | Slow projectile | Active |
| `NavAgentTypes.cs`, `NavLinkCoordinator.cs` | Agent type / link arbitration | Active |
| `LevelComplete.cs` | End trigger â†’ camera â†’ cards | Active (fragile `:51`, `:151`) |
| `CardUpgrade.cs` | Card pick â†’ ability + Gurt upgrade â†’ reload | Active (card text via TMP) |
| `ProceduralGen/LevelManager.cs` | Chunk gen, spawn, kill plane | Active |
| `ProceduralGen/LevelChunk.cs` | Chunk connections + gating (`isStartChunk` never read) | Active |
| `ProceduralGen/AutoNavLinkGenerator.cs` | Bake + links | Active |
| `ObjectsLogic/Collectible, KeyPickup, LockedDoor, Button, ButtonDoor, ButtonDoorRelay, WireRouter, BouncePad, PlatformMover` | Level objects | Active |
| `ObjectsLogic/Hazard.cs` | Now deals 1 damage | Active (direction-as-position bug) |
| `UI/MainMenu.cs` | PlayGame; resets time/cursor/GameManager in `Start` | Partial (Quit/Settings unwired) |
| `UI/InputsUI.cs` | Pause, Return to Menu, Quit, `OpenSettings` (empty) | Partial (no guards) |
| `UI/LoadingScreenManager.cs` **(new)** | Loading sprites sequence + async load | Active |
| `UI/TutorialMenu.cs` **(new)** | First-run tutorial overlay | Active |
| `UI/LevelUI.cs` | Score/collectibles text | Active (event leak) |
| `UI/PlayerHealthBarUI.cs` | HP bar + shake | Active |
| `PlayerHealth.cs`, `playermovementStore.cs`, `PauseManager.cs` | Old health template / commented backups | **Unused/Legacy** |
| `PlayerPersist.cs`, `Orientation.cs`, `FirstPersonCam.cs`, `MoveFirstPersonCam.cs`, `RemoveAbilityGiveAbility.cs`, `NavForceChunk.cs` | Old systems | **Unused/Legacy** |
| `spawnEnd.cs`, `SpawnPlayerIfNone.cs` | Old `3rdScene` bootstrap, `using UnityEditor;` | **Unused/Legacy â€” build blockers** |
| `Assets/UnityPractical/*`, `GoblinFixedRunNew.prefab` | Tutorial leftovers / duplicate prefab | Unused/Legacy |

---

## 5. Bugs, Gaps & Wiring Issues Found

### 5.1 End-level trigger (previous critical investigation) â€” status
- **Fixed:** card pick no longer falls through to `LoadScene(0)`; it loads `Main` via the loading screen (`CardUpgrade.cs:361-367`). Trigger now disables its collider (`LevelComplete.cs:68`) so it fires once.
- **Kill-plane no longer teleports to chunk 0 / ignores finished levels:** guarded by `!levelFinished` (`LevelManager.cs:118`).
- **Still fragile:** `other.transform.parent.gameObject` unguarded (`LevelComplete.cs:51`); `yo.SetActive(false)` can NRE if `yo` isn't found (`:151`); `LevelManager.cs:121-122` `if (p) â€¦ p.health` NREs when `p` is null. If it still "resets" on your machine, check the Console: death (`PlayerMovement.cs:166`), fall damage (`LevelManager.cs:118`), or an NRE from the lines above.

### 5.2 Prioritized list

| # | Pri | Issue | Where | Fix type |
|---|---|---|---|---|
| B1 | **P0** | `LevelUI` subscribes to DDOL `GameManager` events in `Awake` and never unsubscribes. `Main` now reloads **every level**, so the destroyed handler throws `MissingReferenceException` and can stop the new HUD updating *(verify)* | `UI/LevelUI.cs:9-13` | Code (`OnDestroy` unsubscribe) |
| B2 | **P0** | Esc always toggles pause: can pause while **dead**, during **card selection** (Resume re-locks/hides cursor â†’ can't click cards), or mid-**loading**; Resume sets `timeScale=1` over the tutorial/death | `InputsUI.cs:15-26, 29-47` | Code |
| B3 | **P0** | `using UnityEditor;` in runtime scripts â†’ player build fails | `spawnEnd.cs:3`, `SpawnPlayerIfNone.cs:1` (+ check NUnit/VisualScripting usings in `LevelChunk.cs`, `PlatformMover.cs` with a real Build) | Code (delete/guard) |
| B4 | P1 | MainMenu **Quit** has 0 onClick calls; **Settings** buttons (MainMenu + pause) do nothing â€” `InputsUI.OpenSettings` is empty; pause "Settings/Quit" mapping should be re-checked (prefab overrides: `ReturnToMainMenu`, `ResumeGame`, `ReturnToMainMenu`) | `MainMenu.unity`, `CanvasPause`, `InputsUI.cs:69` | Inspector + code |
| B5 | P1 | `Hazard` passes `transform.up` (a direction) as `sourcePosition` â†’ knockback direction wrong; `GetComponent<PlayerMovement>` may be null | `Hazard.cs:9,17` | Code |
| B6 | P1 | Death always returns to **Main Menu** (not retry); `tutorialFlag` never reset (tutorial once per app session) | `PlayerMovement.cs:177`, `GameManager.cs:176` | Design |
| B7 | P1 | **Spawn void:** `randomizeStartChunk = 1` in `Main` â†’ `startingChunk` (now Chunk11 Sky Maze) is ignored; `LevelChunk.isStartChunk` is written but never read; no closed starter chunk guaranteed *(verify in Play)* | `LevelManager.cs:12,49,170` | Code/art |
| B8 | P1 | `YoRagdoll.Update` calls `rootFinder()` (full scene walk + log) every frame until the bone is found | `YoRagdoll.cs:118-140` | Code |
| B9 | P1 | Slide unlocked at start (`unlockedSlide = true`, never gated) | `PlayerMovement.cs:282` | Design |
| B10 | P2 | Card copy: "Unlock dash/wall run" shown even if owned; Dash/WallRun have no upgrade; `CardUpgrade` still uses deprecated `FindObjectOfType` (`:87`) | `CardUpgrade.cs:235-255` | Code |
| B11 | P2 | `LockedDoor` `Random.Range(0, count-1)` never picks last point first | `LockedDoor.cs:28` | Code |
| B12 | P2 | `maxActiveClones` clamped 2â€“7 on every `ApplyUpgrades` (OK) but `+=` stacks if called repeatedly | `GurtAI.cs:171` | Code |
| B13 | P2 | Gabies key materials use Built-in Standard (may be pink in URP) | `Assets/Materials` | Art |
| B14 | P2 | Gurt upgrades/abilities reset on death â€” intended for run-based, but `Main` direct-launch skips `LoadingScreenManager` (null `Instance`) | â€” | Info |

### 5.3 Canvas scaling audit

| Canvas | Scale mode | Result |
|---|---|---|
| `Main` â†’ Canvas (HUD) | Scale With Screen Size 1920Ã—1080, match 0 | âœ… |
| `Main` â†’ CanvasPause (prefab instance) | overridden to Scale With Screen 1920Ã—1080 | âœ… (prefab asset itself is Constant Pixel Size) |
| `Main` â†’ **CanvasTutorial** (new) | **Constant Pixel Size, 800Ã—600** | âŒ mismatch |
| `MainMenu` â†’ CanvasLoading | Scale With Screen 1920Ã—1080, match 1 | âš ï¸ match differs |
| `MainMenu` â†’ Canvas | **Constant Pixel Size** | âŒ mismatch |
| `SettingsPanel.prefab` | no scaler (child of a canvas) | check in context |

### 5.4 HUD / sprites / materials
`PanelHealth` has `PlayerHealthBarUI` with 4 sprites wired. `UpgradeCard.prefab` has `playerText`/`gurtTextMesh` assigned. New art: loading screens Ã—3 + variants, pause/banner/logo. Ability card art `card-*.png` is still only used by `1stScene`.

### 5.5 Warnings expected
Unused-using warnings (`CardUpgrade.cs` adds `System.Diagnostics`, `Unity.VectorGraphics`); `if (gm.HasAbility(Ability.Dash)); // â€¦` empty statements (`CardUpgrade.cs:~132,~149`) â†’ CS0642 warning; ambiguous `Debug` handled with `UnityEngine.Debug`.

---

## 6. Final MVP Action Plan

### P0 â€” Must-fix blockers
- [ ] **Code:** `LevelUI.OnDestroy` unsubscribe (B1)
- [ ] **Code:** Pause guards: ignore Esc while dead / card sequence / loading / tutorial; don't re-lock cursor during cards (B2)
- [ ] **Code:** Remove/guard `using UnityEditor;` in `spawnEnd.cs`, `SpawnPlayerIfNone.cs`, then do a real **Build** (B3)
- [ ] **Code:** Null-guard `LevelComplete.cs:51,151` and `LevelManager.cs:121-122`
- [ ] **Unity:** Play-Mode smoke test: menu â†’ level â†’ end trigger â†’ card â†’ next level â†’ die â†’ menu

### P1 â€” Demo polish
- [ ] **Inspector:** Wire MainMenu Quit â†’ `MainMenu.QuitGame`; implement or hide Settings buttons (B4)
- [ ] **Code:** `Hazard` knockback source fix (B5); `YoRagdoll` perf/log cleanup (B8)
- [ ] **Code/art:** Guarantee a closed starter chunk (B7)
- [ ] **Inspector:** Canvas scaler 1920Ã—1080 for `CanvasTutorial` and MainMenu `Canvas` (Â§5.3)
- [ ] **Design:** Death â†’ retry vs. menu (B6); slide gating (B9)
- [ ] **Audio (art/Inspector+code):** jump, hurt, death, card pick, UI click, music, ambience

### P2 â€” Post-MVP
- [ ] Settings panel functionality; card text/upgrade polish (B10); `LockedDoor` fix (B11); fix key materials (B13)
- [ ] Delete legacy scripts/prefabs (`PlayerHealth`, `playermovementStore`, `PauseManager`, `PlayerPersist`, `NavForceChunk`, `GoblinFixedRunNew.prefab`, `UnityPractical`)
- [ ] Persist run progress / score; difficulty scaling past level 1

---

## 7. Recorded Presentation / Demo Readiness Checklist

### âœ… Reliable to showcase (in the Editor, launched from `MainMenu`)
- Menu â†’ animated loading screen â†’ first-run tutorial
- Procedural level, Gurt chase + jump links, Mini Gurts, spit slow
- HP bar, knockback, white/green flashes, lava/fall damage
- Death ragdoll â†’ loading â†’ menu
- End trigger â†’ 3 cards with readable text â†’ Gurt gets an upgrade â†’ next level

### âŒ Will visibly break / look unfinished if not fixed first
- HUD score/collectibles possibly frozen after the first level reload (B1)
- Pressing Esc during cards/death (B2)
- Quit and Settings buttons do nothing (B4)
- Silent gameplay (no SFX/music)
- Tutorial/MainMenu UI scaling on non-1080p screens (Â§5.3)
- Standalone **build** will not compile until B3 is fixed
