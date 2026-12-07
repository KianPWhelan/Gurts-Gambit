# Gurt's Gambit — Game State & MVP Report

> **Snapshot:** branch `main`, HEAD `ad8fae6` ("Add player health, knockback, i-frame/slow flashes, and HP bar UI"), Unity 6000.5.4f1, URP 17.5, Cinemachine 3.1.7, Input System 1.19 (`activeInputHandler: 2` = *Both*).
> **Method:** read-only static inspection of every script under `Assets/Scripts` plus the YAML of `EditorBuildSettings`, scenes, prefabs, materials and `ProjectSettings`. **Nothing was compiled or run in Unity for this report.** Anything marked **(verify)** needs a quick Play-Mode check. Line numbers refer to the files as they are at HEAD.

---

## 1. Executive Summary & Current Build Status

**Honest verdict: the core "run through a procedural level while Gurt chases you" loop is playable in the Editor, but the *game loop* is not finished.** You can launch from the Main Menu, play a generated 4-chunk level, take damage, lose HP, die and restart. What you can't do yet is *complete* the loop: finishing a level leads to a card pick and then **back to the Main Menu**, Gurt's four upgrades are never granted by gameplay, and there is no loading/tutorial screen, player/enemy audio or a game-over flow beyond an instant scene reload.

| Area | State | One-line reason |
|---|---|---|
| Main Menu → Main | ✅ Works | `MainMenu.PlayGame` → `LoadScene("Main")` (`UI/MainMenu.cs:9`) |
| Procedural level generation | ✅ Works | 4 random chunks, runtime NavMesh bake + jump-link generation (`LevelManager.cs:41-80`) |
| Player movement kit | ✅ Works (gated) | Base kit is **walk + jump only**; everything else is card-gated |
| Main Gurt chase / jump links / desperation | ✅ Works | Stable AI (`GurtAI.cs`, class `GoblinAI`) |
| Health, i-frames, knockback, HP bar, flashes | ✅ Works (untested in Unity) | Added last session; needs a Play-Mode smoke test |
| Gurt upgrades (Spit/Clone/Speed/Jump) | ⚠️ Only via test toggles | Cards never call `GurtUnlock` (see §5, B8) |
| End-level → card pick → next level | ❌ Broken loop | Card pick ends in `LoadScene(0)` = Main Menu (`CardUpgrade.cs:290-298`) |
| Pause menu | ⚠️ Partially broken | `timeScale` stuck at 0 after Pause → Main Menu → Play; can break card selection |
| Loading screen / Tutorial screen | ❌ Do not exist | No scene, script, prefab or text for either |
| Audio | ❌ Level-object SFX only | No player, Gurt, spit, UI, music or ambience |
| Standalone build | ❌ Will fail to compile | `using UnityEditor;` in runtime scripts (B4) |

**Biggest risks for a demo:** (1) end-of-level flow, (2) frozen game after Pause → Menu → Play, (3) player build compile errors, (4) HUD score text breaking after the first death, (5) silent gameplay.

---

## 2. How to Play the Game (Current State)

### 2.1 Controls

Input uses the **legacy `Input` API** (`Input.GetKey*`, `Input.GetAxis*`) everywhere except `CardUpgrade`, which uses the new `Mouse.current`.

| Action | Key | Unlocked by | Source |
|---|---|---|---|
| Move | **W A S D** (`Horizontal`/`Vertical` axes) | Base kit | `PlayerMovement.cs` `Inputs()` |
| Look / orbit camera | Mouse (Cinemachine `InputAxisController`) | Base kit | `Swivel Cam.prefab` |
| Camera zoom | Mouse wheel | Base kit | `ThirdPersonCam.cs` |
| Jump | **Space** (0.2 s coyote time) | Base kit | `PlayerMovement.cs:213` |
| Sprint | **Left Shift** (hold) | `Ability.Sprint` card | `:214`, unlock `:326` |
| Crouch | **Left Ctrl** (hold) | `Ability.Crouch` — **no card grants it** (B9) | `:215`, unlock `:322` |
| Double jump | Space again in air | `Ability.DoubleJump` card (`JumpCount = 2`) | `:327` |
| Dash | **Double-tap Left Shift** within 0.3 s (3 s cooldown) | `Ability.Dash` card | `:438-452`, unlock `:323` |
| Dive | **E** | `Ability.Dive` card | `:429`, unlock `:324` |
| Wall-run | **Automatic** when airborne within 0.7 m of a `whatIsWallRunnable` wall; **Space** wall-jumps | `Ability.WallRun` card | `WallRunning.cs:109-184`, unlock `:325` |
| Slide | Shift + Ctrl | **Unreachable** — `unlockedSlide` is never set to true | `PlayerMovement.cs:262, 970` |
| Pause / Resume | **Esc** | — | `UI/InputsUI.cs:15` |
| Pick end-level card | **Left mouse click** on a card | — | `CardUpgrade.cs:79-81` |

Movement numbers (from `OldPlayer.prefab`): walk 7, sprint 12, dive 12, dash 30 for 0.2 s, jump force 12, wall-run 8, crouch 5, air multiplier 0.4. Physics gravity is **−35** (`DynamicsManager`), which is why jumps feel snappy and why knockback (22 horizontal / 8 up) travels ≈ **10 m** over ≈ 0.45 s (an earlier estimate of ~17 m assumed normal gravity).

### 2.2 Base kit vs. unlockables

| Ability | Base kit? | How it's obtained |
|---|---|---|
| Walk, Jump | ✅ | always |
| Sprint, Double Jump, Dive, Wall-run, Dash | ❌ | End-level cards (`CardUpgrade.cs:105-160`) or `GameManager` test toggles |
| Crouch | ❌ (**surprise:** locked at spawn) | Only `GameManager.unlockAllAbilities` / testing flags |
| Jump-height bonus | n/a | Card #3 adds `+1` jump force each pick |
| Gurt Spit / Clone / Speed / Jump | n/a | **No gameplay source** — test toggles only |

The unlock flags are re-read from `GameManager` in `PlayerMovement.Start()` (`:322-330`), so they apply on each spawn.

### 2.3 Core loop and objectives

1. **Main Menu → PLAY** loads `Main`.
2. `LevelManager` spawns **4 random chunks** end to end, bakes the NavMesh, spawns Yo at chunk 1's `PlayerSpawn` and Gurt at its `GurtSpawnPoint`.
3. **Run to the End Level Trigger** at the end of chunk 4. Gurt is respawned at the player's current chunk every time the player crosses a chunk boundary (`LevelManager.cs:212-228`).
4. Optional objectives: **Rings** (`Collectible`, +25 score each, HUD "Collectibles: n/total"), **Keys + locked Doors** (Chunk 3: 1 key, Chunk 7: 3 keys, `KeyPickup` +10 score), **Button + timed door** (Chunk 5, Chunk 8).
5. Touching the End Level Trigger destroys Gurt/Mini Gurts, swings the camera to first person, and spawns **3 cards**. Click one → ability granted, Gurt "steals" another card (animation only) → ~8 s later the scene changes (see B1).

### 2.4 Enemy & hazard rules

| Source | Effect | Notes |
|---|---|---|
| **Main Gurt** touch (`catchDistance` 1.35) | 1 damage + knockback (22 h / 8 up) + 3 s i-frames | `GurtAI.cs:612-619`. Ignored while invincible. |
| **Mini Gurt** touch | Slow (40 % for 2 s). **1 damage only if the player was already slowed** and not invincible; Mini Gurt bounces away for ~3 s then resumes | `MiniGurtAI.cs:533-545` |
| **Spit** | Slow only, 0 damage, 0 knockback; passes through triggers and Mini Gurts | `SpitProjectile.cs:39-55` |
| **Lava / `Hazard`** | **Nothing** — `Hazard.cs` only logs to the console | Chunk 8 and Chunk 10 |
| **Falling below y = −5** | Free teleport to chunk 0's spawn, no damage | `LevelManager.cs:116-120` |
| **Death (HP 0)** | `OnDeath` event, then immediate reload of the active scene (new random level); no animation/ragdoll | `PlayerMovement.cs:153-168` |

Defaults: `maxHealth` 3, `invincibilityDuration` 3 s, `reloadSceneOnDeath` true, `deathReloadDelay` 0.

### 2.5 Visual cues currently in the game

- **White flash** on Yo's meshes every 0.12 s while invincible (3 s).
- **Booger-green 50 % tint** every 0.22 s while slowed; white always wins (`PlayerDamageFlash.cs`).
- **HP bar** swaps between 4 sprites (`health-death/low/mid/full`) and shakes for 0.25 s on damage (`PlayerHealthBarUI.cs`).
- Gurt animator states Idle / Chase / Jump / Fall; Button turns red → green; locked Door shows "N more keys needed" for 4 s; rings spin; keys bob and spin.

### 2.6 Testing toggles (what to use, and what *not* to use)

Use the **`GameManager` GameObject in `Main.unity`** (it persists via `DontDestroyOnLoad`). Tick these **before pressing Play** — they are only read in `GameManager.Awake()` (`GameManager.cs:84-103`):

| Toggle | Effect |
|---|---|
| `unlockAllAbilities` | Crouch, Sprint, Double Jump, Dash, Wall-run, Dive |
| `unlockSpecificAbilities` + `abilitiesForTesting` | Chosen player abilities |
| `unlockAllGurtAbilities` | Spit, Clone, Speed, Jump on Gurt |
| `unlockSpecificGurtAbilities` + `gurtAbilitiesForTesting` | Chosen Gurt upgrades |

> ⚠️ Do **not** tick `hasSpitUpgrade` / `hasCloneUpgrade` / `hasSpeedBuff` / `hasJumpBuff` on Gurt. `GoblinAI.ApplyUpgrades()` (`GurtAI.cs:153-176`) overwrites them from `GameManager`, and `OnValidate()` (`:180`) re-runs it on every Inspector edit.
> The Gurt prefab (`GoblinFixedRun.prefab`) already has `spitPrefab`, `spitSpawnPoint` and `miniGurtPrefab` assigned. In `Main.unity` all six GameManager flags are currently **0**, so Gurt has no upgrades by default.

---

## 3. Scene Flow & Architecture Overview

### 3.1 Build settings (`ProjectSettings/EditorBuildSettings.asset`)

| Index | Scene | Enabled |
|---|---|---|
| 0 | `Assets/Scenes/MainMenu.unity` | ✅ |
| 1 | `Assets/Scenes/Main.unity` | ✅ |
| — | `1stScene`, `2ndScene`, `3rdScene`, `LevelChunks` | ❌ disabled (legacy / test scenes) |

Only two scenes ship. `SceneManager.sceneCountInBuildSettings` is therefore **2**, which is what makes the card flow return to the menu.

### 3.2 Player journey

```mermaid
flowchart TD
    A([Launch game]) --> B[MainMenu scene<br/>build index 0]
    B -->|PLAY button<br/>MainMenu.PlayGame| C[Main scene<br/>no loading screen]
    B -->|QUIT button| BQ[/"onClick has NO calls — does nothing"/]
    C --> D["LevelManager.Start<br/>spawn 4 chunks, bake NavMesh,<br/>spawn Yo and Gurt"]
    D --> E{{"Active gameplay<br/>no tutorial overlay"}}
    E -->|Esc| P[Pause: CanvasPause<br/>timeScale = 0]
    P -->|Resume| E
    P -->|button labelled Settings| B
    P -->|Quit| Q([Application.Quit])
    E -->|HP reaches 0| X[Die → ReloadAfterDeath<br/>LoadScene active index]
    X --> D
    E -->|Fall below y = -5| T[Teleport to chunk 0 spawn<br/>no damage]
    T --> E
    E -->|Touch End Level Trigger| F[LevelComplete.OnTriggerEnter<br/>EndLevel destroys Gurt and minis]
    F --> G[Camera to first person<br/>3 cards spawn after 1.2 s]
    G -->|click a card| H[Unlock ability, Gurt grabs a card<br/>about 8 s of animation]
    H --> I["SceneManager.LoadScene(0)<br/>= MainMenu (CardUpgrade.cs:293)"]
    I --> B
```

Notes on the journey:
- **Loading Screen** — not implemented anywhere (`LoadScene` is synchronous, no UI).
- **Tutorial Screen** — not implemented anywhere. `Assets/TutorialInfo` is the Unity template folder, not a game tutorial.
- "Next level / loop" is effectively *card → Main Menu → press PLAY again*. `GameManager` survives (`DontDestroyOnLoad`), so unlocked cards persist into the next run. `ResetGameManager()` is **never called**, so abilities and score also persist after death and across menu trips.

### 3.3 How the managers interact

```mermaid
flowchart LR
    subgraph Persistent
        GM[GameManager<br/>DontDestroyOnLoad singleton]
    end
    subgraph MainScene[Main scene]
        LM[LevelManager]
        LU[LevelUI]
        HB[PlayerHealthBarUI]
        IU[InputsUI + CanvasPause]
        NAV[ScenePathFinding<br/>AutoNavLinkGenerator + 2 NavMeshSurfaces]
    end
    subgraph Spawned[Spawned at runtime]
        CH[LevelChunk prefabs]
        PL[Yo: PlayerMovement, WallRunning, PlayerDamageFlash]
        GU[Gurt: GoblinAI]
        MG[MiniGurtAI x N]
        EL[End Level Trigger: LevelComplete]
        CD[CardsParentObj: CardUpgrade x3]
    end
    LM -->|reads unlockedAbilities<br/>to filter chunk pool| GM
    LM --> CH
    CH -->|spawnPlayer / spawnGurt / spawnEnd| PL & GU & EL
    LM --> NAV
    NAV -->|Humanoid + MiniGurt twin links| GU & MG
    GU -->|ApplyUpgrades reads abilities + bonuses| GM
    GU --> MG
    GU & MG -->|TakeDamage / ApplySlow| PL
    PL -->|Start reads abilities| GM
    EL -->|EndLevel| LM
    EL --> CD
    CD -->|Unlock / Increase*| GM
    GM -->|OnScoreChanged / OnCollectiblesChanged| LU
    PL -->|OnHealthChanged / OnDamaged| HB
```

**Singletons & persistence**
- `GameManager` (`GameManager.cs:5-24, 80-87`): static lazy `instance` (finds or **auto-creates** one), `DontDestroyOnLoad`, duplicates only `Destroy(this)` the *component* (leaves an empty "GameManager" GameObject behind).
- `PlayerPersist` is **unused** (no prefab or scene references it); the player is re-spawned by `LevelChunk.spawnPlayer()` each load.
- There is no level-loader class. "Level loading" = `LevelManager.Start()` in `Main` + raw `SceneManager.LoadScene` calls in `MainMenu`, `InputsUI`, `CardUpgrade` and `PlayerMovement`.

### 3.4 Procedural generation & NavMesh

```
LevelManager.Start (LevelManager.cs:41-80)
 ├─ CreateSpawnableList()                  filter chunkPrefabs by GameManager abilities
 ├─ randomizeStartChunk == 1 in Main.unity → start chunk is a RANDOM pool chunk
 │    (startingChunk = Chunk9 "TheWall" is ignored)
 ├─ for i < levelSize (4): SpawnRandomChunk()  → SpawnSpecificChunk(chunk, isFinal = chunkCount >= levelSize)
 │    each chunk is placed so its startConnection sits at the previous chunk's endConnection
 │    last chunk → LevelChunk.spawnEnd() instantiates "End Level Trigger" at endLevelPoint
 ├─ AutoNavLinkGenerator.ClearGeneratedLinks() + BakeAndGenerateLinks()
 │    builds BOTH NavMeshSurfaces (Humanoid + MiniGurt) then creates JumpLink pairs
 ├─ chunk[0].spawnPlayer() / spawnGurt()
 └─ GoblinAI.UpdateAvailableJumps()  → NavLinkCoordinator
```

- **Chunk pool at a fresh start:** `Chunk2`, `3 (Maze)`, `4 (Pillars)`, `5 (Buttons)`, `6 (Fork)`. Gated: `Chunk7 Showdown` (Sprint+DoubleJump), `Chunk8 Tower` (DoubleJump), `Chunk9 TheWall` (WallRun), `Chunk10 Pit` (WallRun *or* Dive). `KeyChunk1` is **not** in the Main scene's `chunkPrefabs` list.
- **Ability chunks:** once any ability is unlocked, there's a 1-in-3 chance per slot to insert one (once per level) (`LevelManager.cs:125-160`).
- **NavMesh strategy:** one runtime bake of all `NavMeshSurface`s on `ScenePathFinding` (not per chunk), plus generated `NavMeshLink` twins for Agent Types **Humanoid** (height 2) and **MiniGurt** (height 1). `NavForceChunk.cs` (`RuntimeNavMeshBuilder`) is not attached anywhere.
- `NavLinkCoordinator` keeps links enabled for the largest jump limit any live unit needs, partitioned per agent type.

### 3.5 Script interaction tree

```
GameManager (persistent)
 ├── read by : PlayerMovement.Start, GurtAI.ApplyUpgrades, LevelManager (chunk filter + collectible totals),
 │             CardUpgrade (writes), Collectible/KeyPickup (score), LevelUI (events)
 └── writes  : CardUpgrade → Unlock(), IncreaseJump/Sprint/Dive()   [GurtUnlock/GurtIncrease* have NO callers]

LevelManager
 ├── LevelChunk (x4)  → spawnPlayer() → [Player&Cam / Current prefab]
 │                    → spawnGurt()   → GoblinAI (GoblinFixedRun prefab)
 │                    → spawnEnd()    → LevelComplete (End Level Trigger prefab)
 ├── AutoNavLinkGenerator → NavMeshSurface x2, NavMeshLink x2, NavLinkCoordinator, NavAgentTypes
 └── EndLevel() / MoveGurt() → destroys GoblinAI + MiniGurtAI

PlayerMovement (Rigidbody controller)
 ├── WallRunning (same GameObject; sets wallRunning, reads unlockedWallRun)
 ├── PlayerDamageFlash (auto-added in Start) ← OnInvincibilityChanged / OnDeath / IsSlowed
 ├── events OnDamaged / OnHealthChanged / OnInvincibilityChanged / OnDeath → PlayerHealthBarUI, PlayerDamageFlash
 └── Die() → SceneManager.LoadScene(active)

GoblinAI (main Gurt)
 ├── NavMeshAgent (Humanoid), NavLinkCoordinator, NavAgentTypes
 ├── PlayerMovement.TakeDamage(1, pos) on contact
 ├── SpitProjectile.Launch(velocity, ownColliders) → PlayerMovement.ApplySlow()
 └── MiniGurtAI.Init(settings, player, owner) → PlayerMovement.ApplySlow() + conditional TakeDamage

LevelComplete (End Level Trigger)
 ├── LevelManager.EndLevel()
 ├── CinemachineCamera + ThirdPersonCam / OrbitalFollow / RotationComposer / Decollider / InputAxisController (disabled)
 └── instantiates CardsParentObj → CardUpgrade x3 → GameManager.Unlock*, GurtCardGrab animation, SceneManager.LoadScene

UI
 ├── LevelUI          ← GameManager.OnScoreChanged / OnCollectiblesChanged
 ├── PlayerHealthBarUI← PlayerMovement events (auto-finds the player)
 ├── InputsUI         → CanvasPause (Esc / Resume / "Settings" / Quit), SceneManager.LoadScene("MainMenu")
 └── MainMenu         → SceneManager.LoadScene("Main"), Application.Quit

Level objects
 Collectible, KeyPickup → GameManager.Score          LockedDoor → KeyPickup
 Button → ButtonDoor → ButtonDoorRelay               BouncePad → player Rigidbody
 PlatformMover (Chunk5 + KeyChunk1)                  Hazard (stub, logs only)
```

---

## 4. Script Inventory

`Active` = attached to a prefab/scene or called from one. `Partial/WIP` = wired but incomplete or with known defects. `Unused/Legacy` = no references.

### 4.1 Root (`Assets/Scripts`)

| Script | Role | Status |
|---|---|---|
| `Ability.cs` | `[Flags]` enum: Crouch, Sprint, DoubleJump, Dash, WallRun, Dive | Active |
| `GurtAbility.cs` | `[Flags]` enum: Spit, Clone, Speed, Jump | Active |
| `GameManager.cs` | Persistent singleton: score, collectibles, abilities, Gurt bonuses, test toggles | Active |
| `PlayerMovement.cs` | Rigidbody controller + health / damage / knockback / i-frames / slow | Active |
| `WallRunning.cs` | Automatic wall-run + wall-jump | Active (on `OldPlayer.prefab`) |
| `PlayerDamageFlash.cs` | White i-frame flash and green slow flash via `MaterialPropertyBlock` | Active (auto-added at runtime) |
| `ThirdPersonCam.cs` | Orientation and zoom for the Cinemachine third-person cam | Active (`Swivel Cam.prefab`) |
| `FirstPersonCam.cs` (class `PlayerCam`) | Old first-person mouse look | Unused/Legacy (component disabled in `Camera Holder.prefab`) |
| `MoveFirstPersonCam.cs` (class `MoveCam`) | Old first-person camera follow | Unused/Legacy (disabled) |
| `Orientation.cs` | Copies orientation rotation onto Yo | Unused/Legacy (no references) |
| `PlayerPersist.cs` | `DontDestroyOnLoad` player singleton | Unused/Legacy |
| `PlayerHealth.cs` | Teammate health template (`ImageFileMachine` typo, nothing calls it) | **Unused/Legacy** — safe to delete |
| `playermovementStore.cs` | Fully commented-out backup of an old `PlayerMovement` | Unused/Legacy |
| `RemoveAbilityGiveAbility.cs` | Trigger that grants a jump; no scene/prefab uses it | Unused/Legacy |
| `SpawnPlayerIfNone.cs` | Old scene bootstrap (`3rdScene` only); `using UnityEditor` | Unused/Legacy (**build blocker**) |
| `spawnEnd.cs` | Old end-goal spawner (`3rdScene` only); `using UnityEditor` | Unused/Legacy (**build blocker**) |
| `GurtAI.cs` (class `GoblinAI`) | Main Gurt: chase, jump links, Desperation, Spit, Clone, upgrades, contact damage | Active |
| `MiniGurtAI.cs` (+ `MiniGurtSettings`) | Mini Gurt horde: chase, bounce-tumble, desperation | Active |
| `SpitProjectile.cs` | Trigger-based projectile that slows the player | Active |
| `NavAgentTypes.cs` | Resolves the "MiniGurt" agent type id and filters | Active |
| `NavLinkCoordinator.cs` | Static per-agent-type link enable/disable arbiter | Active |
| `NavForceChunk.cs` (class `RuntimeNavMeshBuilder`) | Per-chunk runtime bake | Unused/Legacy (superseded by `AutoNavLinkGenerator`) |
| `LevelComplete.cs` | End Level Trigger: camera swing + card spawn | Partial/WIP |
| `CardUpgrade.cs` | Card pick → ability unlock → scene change | Partial/WIP |

### 4.2 `ProceduralGen`

| Script | Role | Status |
|---|---|---|
| `LevelManager.cs` | Chunk generation, NavMesh bake, player/Gurt spawn, chunk tracking, kill plane, `EndLevel` | Active (has gaps) |
| `LevelChunk.cs` | Per-chunk connection/spawn points + ability gating; `isStartChunk` is written but never read | Active |
| `AutoNavLinkGenerator.cs` | Bakes both surfaces and generates paired Humanoid/MiniGurt jump links | Active |

### 4.3 `ObjectsLogic`

| Script | Role | Status |
|---|---|---|
| `Collectible.cs` | Ring: +25 score, count, SFX | Active |
| `KeyPickup.cs` | Key: +10 score, bob/spin, SFX | Active |
| `LockedDoor.cs` | Door needing N keys; spawns keys at `keySpawnPoints` | Active (Chunk3, Chunk7) |
| `Button.cs` / `ButtonDoor.cs` / `ButtonDoorRelay.cs` / `WireRouter.cs` | Timed button-door puzzle with wire visuals | Active (Chunk5, Chunk8) |
| `BouncePad.cs` | Launches the player upward | Active |
| `PlatformMover.cs` | Moving platforms | Active (Chunk5) |
| `Hazard.cs` | Lava/hazard — **only `Debug.Log`s** | Partial/WIP |

### 4.4 `UI`

| Script | Role | Status |
|---|---|---|
| `InputsUI.cs` | Esc pause/resume, Return to Menu, Quit | Active (has bugs) |
| `MainMenu.cs` | PlayGame / QuitGame (Quit button is **not wired**) | Partial/WIP |
| `LevelUI.cs` | Score and collectibles text | Active (event-leak bug) |
| `PlayerHealthBarUI.cs` | HP bar sprites + shake | Active (on `PanelHealth` in Main) |
| `PauseManager.cs` | Fully commented-out old pause manager | Unused/Legacy |

### 4.5 Outside `Assets/Scripts`

`Assets/UnityPractical/{Pickup,playerController,SceneSwapper}.cs` — Unity tutorial leftovers, unreferenced. Also `Assets/Prefabs/GoblinFixedRunNew.prefab` is an unreferenced duplicate Gurt prefab (chunks use `GoblinFixedRun.prefab`).

---

## 5. Bugs, Gaps & Wiring Issues Found

Severity: **P0** blocks a demo/build, **P1** visibly wrong, **P2** polish/latent.

### 5.1 CRITICAL INVESTIGATION — End Level Trigger → "auto-reset instead of card pick"

**The exact code path (all line numbers verified):**

1. `LevelManager.SpawnSpecificChunk(..., isFinalChunk)` → `LevelChunk.spawnEnd()` (`LevelManager.cs:175-177`, `LevelChunk.cs:38`) places the `End Level Trigger` prefab (tag `End`, 36.9 × 12.6 × 9.4 box trigger, `Card` → `CardsParentObj`).
2. `LevelComplete.OnTriggerEnter` (`LevelComplete.cs:46`): reads `other.transform.parent.gameObject` (**:51**), calls `FindAnyObjectByType<LevelManager>().EndLevel()` only if `other.tag == "Player"` (**:65-68**), disables movement (**:80, :95**), disables the Cinemachine components (**:89-93**), unlocks the cursor (**:99-101**) and starts `MoveCamera`.
3. `LevelManager.EndLevel()` (`LevelManager.cs:230-242`) destroys Gurt and all Mini Gurts and sets `levelFinished` so `MoveGurt` stops respawning him. This was the teammate's fix in commit `4f138e8`; before it Gurt kept chasing and (back then) game-overed the player during the card sequence.
4. `LevelComplete.MoveCamera` (`:108-181`): 1.2 s camera lerp → `yo.SetActive(false)` (**:150**) → `Instantiate(Card, …)` (**:161**) → card colliders re-enabled after 3.19 s (**:177**).
5. `CardUpgrade.Update` (`:79-81`) → click → unlock (`:105-160`) → `AnimateCardRisingThenDestroy` (`:256`) → **`SceneManager.LoadScene` at `:293` / `:297`**.

**What I can and cannot conclude statically.** I found **no code that reloads the scene between the trigger and the click**. The only scene loads in the whole project are: `PlayerMovement.cs:167` (death), `CardUpgrade.cs:293/297` (after the pick), `InputsUI.cs:53` / `MainMenu.cs:9` (menu buttons). So the "reset" you see must be one of these, in order of likelihood:

| # | Candidate | Evidence | Why it looks like a "reset" |
|---|---|---|---|
| 1 | **Death reload (`PlayerMovement.cs:153-168`)** right before/at the finish | Gurt deals 1 dmg per touch with 3 s i-frames and 22/8 knockback; Mini Gurts hurt only when already slowed; HP is 3. The reload is instantaneous (`deathReloadDelay = 0`) and generates a brand-new random level | The level "restarts" before the player can reach the card. Gurt is only destroyed when the *Player-tagged* collider enters the trigger (`LevelComplete.cs:65`), so Gurt can still land the killing hit on the approach. |
| 2 | **Kill-plane teleport (`LevelManager.cs:116-120`)** | `player.position.y < -5` → teleports to **chunk 0**'s spawn, no damage, velocity not zeroed. Chunk 10 "Pit" has 39 platforms over a pit; Chunk 8 has lava | Falling near the end throws you back to the start of the level, which feels like an auto-reset. |
| 3 | **Post-pick scene change (`CardUpgrade.cs:288-298`)** | With 2 scenes in build, `buildIndex + 1 = 2 ≥ sceneCountInBuildSettings` → `LoadScene(0)` = **Main Menu** after ~8 s. If the active scene isn't in the build list, `buildIndex` is −1 → `LoadScene(0)` again | The level "ends and resets" after the animation instead of continuing. This is a **confirmed logic gap** (B1) even if it isn't your symptom. |
| 4 | **Un-guarded `OnTriggerEnter`** | `:51` throws a `NullReferenceException` for any collider with no parent (Gurt, Mini Gurt, spit); a second collider on Yo (Player root capsule plus the Yo model capsule, **verify**) re-runs the whole method, so the player can get **two coroutines and two card sets**; `parent` is a shared field and for the Player-root collider has no child named `Yo`, so `yo.SetActive(false)` (**:150**) can NRE after the camera move | Not a reload, but can leave the player frozen (`movementEnabled = false`, **:80/:95**) with no card. |

**How to pin it down in ~2 minutes (no code changes needed beyond logging):** play to the end with the Console open and check, in order: (a) is there a `Damage player` log (kill plane) or a health→0 sequence (death) right before the reset; (b) a `NullReferenceException` at `LevelComplete.cs:51` / `:150`; (c) how many "Orientation found" logs appear after touching the trigger (2+ ⇒ double trigger). I'd add `Debug.Log` lines in `PlayerMovement.Die`, `LevelManager.Update` (kill plane) and `CardUpgrade.AnimateCardRisingThenDestroy` to make the culprit explicit.

**Recommended fix set (all code):** make `LevelComplete` single-shot (`bool triggered`), require `other.GetComponentInParent<PlayerMovement>() != null` before touching anything else, resolve `yo` from `playerMovement.playerModel`, and replace `CardUpgrade.cs:290-298` with a reload of the level scene (or a proper next-level routine). Also make `Gurt` removal not depend on the tag check.

### 5.2 Prioritized bug list

| ID | Pri | Issue | Where | Fix type |
|---|---|---|---|---|
| **B1** | P0 | Card pick ends at the **Main Menu**, not the next level (see 5.1 #3) | `CardUpgrade.cs:290-298` | Code |
| **B2** | P0 | `Time.timeScale` stays **0** after Pause → "Settings" (really *Return to Main Menu*) → PLAY. Neither `ReturnToMainMenu` nor `PlayGame` resets it, so Main loads frozen until you press Esc twice | `UI/InputsUI.cs:51-54`, `UI/MainMenu.cs:7-10` | Code |
| **B3** | P0 | Pause edge cases: Esc **always** toggles. During the card sequence, Resume re-locks and hides the cursor (`InputsUI.cs:47-48`) so cards can't be clicked; pausing also freezes the `WaitForSeconds`-driven card animation. No guards for dead, tutorial, loading or card state (the latter two don't exist). Pause does not stop `PlayerMovement.Update`, so Space/Ctrl/E can still modify velocity while paused (**verify**) | `UI/InputsUI.cs:15-24, 30-49` | Code |
| **B4** | P0 | **Player builds won't compile**: `using UnityEditor;` in runtime scripts. Also `using NUnit.Framework;` in `LevelChunk.cs:1` and `PlatformMover.cs:1` and `Unity.VisualScripting` / `Unity.VectorGraphics` / `UnityEngine.UIElements` imports (**verify** with a real Build) | `spawnEnd.cs:3`, `SpawnPlayerIfNone.cs:1`; `LevelChunk.cs:1`, `PlatformMover.cs:1`, `CardUpgrade.cs:4`, `LevelComplete.cs:7`, `LevelManager.cs:3`, `Collectible.cs:4`, `LockedDoor.cs:4`, `Button.cs:2`, `ButtonDoor.cs:2,4`, `BouncePad.cs:1` | Code (delete unused usings) |
| **B5** | P0 | Main Menu **QUIT button has no onClick** (0 persistent calls) although `MainMenu.QuitGame` exists | `Scenes/MainMenu.unity` (Quit Button) | Unity Inspector |
| **B6** | P0 | `LevelUI` subscribes to the persistent `GameManager` in `Awake` but never unsubscribes, so after a death-reload the first (destroyed) handler throws `MissingReferenceException` and can stop the new score/collectible text from updating | `UI/LevelUI.cs:9-13` | Code (`OnDestroy` unsubscribe) |
| **B7** | P0 | **No closed-off starter chunk.** Main sets `randomizeStartChunk = 1`, so chunk 1 is a random gameplay chunk; the configured `startingChunk` (`Chunk9 TheWall`, wall-run gated) is ignored and `LevelChunk.isStartChunk` is written (`LevelManager.cs:170`) but never read. The player spawns on the first chunk's `PlayerSpawn` with nothing behind the chunk's start edge. By name, only `Chunk2` and `Chunk3` have `Perimeter` geometry; the other chunks rely on `Walls` groups (back edge not statically verifiable — **verify** in-editor) | `LevelManager.cs:48-64`, `Main.unity` LevelManager | Code + Unity (add a sealed "Start" chunk or a back-wall cap) |
| **B8** | P0 | **Gurt's four upgrades are never granted by gameplay.** `CardUpgrade` computes `gurtRandomAbility` (`:184`) and never uses it; `GurtUnlock` / `GurtIncrease*` have **no callers** outside `GameManager` | `CardUpgrade.cs:184`; `GameManager.cs:149-173` | Code + design |
| **B9** | P1 | `CardUpgrade.unlockedAbilities` is a local property that is always `None` (`:12`), so every "already unlocked → upgrade" branch is dead: Sprint +0.2 and Dive +1 never apply, logs say "Unlocked!" regardless (`:105-160`). `Random.Range(1, 7)` (`:51`) can't produce **Crouch**, which is locked at spawn, so crouch is unobtainable in normal play | `CardUpgrade.cs:12, 51, 105-160`; `PlayerMovement.cs:322` | Code |
| **B10** | P1 | Hazards do nothing: `Hazard.cs` only logs (Chunk 8 Tower, Chunk 10 Pit lava). There is **no fall damage**; falling past y = −5 is a free teleport to chunk 0 (not "the most recent chunk" as the comment says) | `Hazard.cs:5-17`; `LevelManager.cs:116-120` | Code |
| **B11** | P1 | **Cards all look identical** and show no ability: `CardUpgrade` assigns no texture/material by `randomAbility`; `card-dash/dive/double-jump/wall-run.png` are referenced only by `1stScene`; no art exists for Sprint or Jump-height | `Prefabs/CardsParentObj.prefab`; `Art/Gameplay/` | Art + Code |
| **B12** | P1 | `GoblinAI.OnValidate()` re-runs `ApplyUpgrades()` on every Inspector edit and overwrites the `has*` booleans from `GameManager`, so toggles "turn themselves off". In the same method `maxActiveClones += …` and `spitVelocity += …` accumulate on each call (editor-only; each spawn restarts from prefab values) | `GurtAI.cs:153-176, 180-183` | Code |
| **B13** | P1 | Pause menu "**Settings**" button is wired to `ReturnToMainMenu` (no settings exist); Pause "Quit" only works in a build | `Main.unity` CanvasPause overrides; `InputsUI.cs:51-59` | Unity |
| **B14** | P1 | Death is a hard `LoadScene`: no death animation, no ragdoll, no Game Over screen; `GameManager` is **not reset** so abilities/score survive death and menu trips | `PlayerMovement.cs:153-168`; `GameManager.cs:176` (never called) | Code + design |
| **B15** | P1 | **No audio** for jump, hurt, death, Gurt, spit, UI, music or ambience; `Main.unity` has no `AudioSource` and the only `AudioListener` is on the player camera (so none until the player spawns). Existing SFX: ring, key, door, button, bounce pad, tick-tock loop | `Sounds/LevelObjects/*` (6 clips); no `AudioSource` in player/Gurt prefabs | Audio + Code |
| **B16** | P1 | **Pink-material risk:** 5 Gabies key materials use the Built-in *Standard* shader (`Key Simple 02 Eyelets`, `Key Simple 02 Tag`, `Key Simple 03*`), which renders magenta in URP. `Key.prefab` uses the `Simple_02` model, so its eyelets/tag slots are likely affected (**verify**) | `Gabies_Assets/Keys/Materials/*` | Art (Render Pipeline Converter) |
| **B17** | P2 | `LockedDoor` key spawn uses `Random.Range(0, count - 1)` (int, upper-exclusive), so the **last** key spawn point is never used first; Chunk 3 has 4 points and 1 key | `ObjectsLogic/LockedDoor.cs:28` | Code |
| **B18** | P2 | `Debug.Log` spam and per-spawn diagnostics: `LevelManager` "Damage player", `PlayerMovement.Start` mass/drag dump (with `FindObjectsByType`), `Yo found.`, `LockedDoor` key count | `LevelManager.cs:118`, `PlayerMovement.cs:345` | Code |
| **B19** | P2 | Warnings: `CardUpgrade.cs:71` deprecated `FindObjectOfType` (CS0618); unused fields `other` (`CardUpgrade.cs`, `RemoveAbilityGiveAbility.cs`), `LevelComplete.Card/spawnpoint`; `GurtAI.Update` dereferences `animator` without a null check when no player exists (`:227-229`) | see left | Code |
| **B20** | P2 | Tuning mismatches: `GoblinFixedRun.prefab` overrides `maxNavJumpDistance` 20 / `emergencyNavJumpDistance` 35 / `moveSpeed` 5.49 (class defaults are 10 / 25 / 10); Gurt (5.49) is slower than the player's walk (7) | `GoblinFixedRun.prefab` | Design |

### 5.3 UI Canvas scaling audit

| Scene / prefab | Canvas | Scaler | Reference | Verdict |
|---|---|---|---|---|
| `Main.unity` | `Canvas` | **Scale With Screen Size** | 1920 × 1080, match = 0 (width) | ✅ correct |
| `Main.unity` | `CanvasPause` (prefab instance) | Overridden to Scale With Screen Size | 1920 × 1080 | ✅ (override only) |
| `Prefabs/CanvasPause.prefab` | `CanvasPause` | **Constant Pixel Size** | ref 800 × 600 (ignored) | ❌ mismatch — any other scene using it is unscaled |
| `Scenes/MainMenu.unity` | `Canvas` | **Constant Pixel Size** | ref 800 × 600 (ignored) | ❌ **mismatch** — menu won't scale with resolution (and the project default window is 1024 × 768) |
| `Scenes/1stScene.unity`, `LevelChunks.unity` | `Canvas` | Constant Pixel Size | 800 × 600 | ❌ legacy scenes (not in build) |
| `2ndScene`, `3rdScene` | — | no scaler found | — | n/a |

All canvases are Screen Space – Overlay. **Fix:** set `MainMenu` canvas and the `CanvasPause` prefab asset to Scale With Screen Size 1920 × 1080 (Unity Inspector only).

### 5.4 HUD / sprites / materials check

- **HP bar:** `PanelHealth` (Main) has an `Image` + `PlayerHealthBarUI` with all 4 sprites wired (index = current health: 0 death, 1 low, 2 mid, 3 full), `fillSpeed` 3, shake 0.25 s / 12 px. **No missing HP sprites.** `player` / `barImage` / `shakeTarget` are blank on purpose (auto-found). It needs `maxHealth` = 3 to line up with the 4 sprites.
- **Score text:** `Main.unity` still contains a placeholder `Collectibles: 15/10` that `LevelUI` overwrites at runtime.
- **Card visuals:** see B11. **Main menu art:** `logo.png` / `button-card.png` used; `Art/UI/main-menu.png` unused.
- **Shaders:** Yo uses `VertexWarp.shadergraph` (URP Unlit) and `Outline.shadergraph`; lava uses `Lava.shadergraph`; most environment materials are URP Lit. No missing-shader (fileID 0) materials were found in project-owned folders; only the Standard-shader key materials (B16).

### 5.5 Compile / runtime warnings expected

`CS0618` (CardUpgrade:71), unused-field warnings (CS0169/CS0414), `MissingReferenceException` after reload (B6), `NullReferenceException` risk at `LevelComplete.cs:51/150` (5.1), `PlayerMovement.Start` verbose log. No errors are expected in the Editor (the project compiles today); player builds fail on B4.

---

## 6. Final MVP Action Plan

Tags: **[Code]** C# change, **[Unity]** Inspector/prefab/scene wiring, **[Art]**, **[Audio]**, **[Design]** decision needed.

### P0 — Must-fix blockers

- [ ] **[Code]** Make the end-level sequence reliable (5.1): single-shot `LevelComplete`, validate `PlayerMovement` before touching state, resolve `yo` via `playerModel`, no shared `parent` field.
- [ ] **[Code]** Replace `CardUpgrade.cs:290-298` with a real "next level" (reload `Main`, or increment a level counter in `GameManager`) instead of `LoadScene(0)`.
- [ ] **[Code]** Reproduce and log the "auto-reset" (death vs kill-plane vs double trigger) using the Console recipe in 5.1, then fix the actual cause.
- [ ] **[Code]** Reset `Time.timeScale = 1` in `MainMenu.PlayGame` and `InputsUI.ReturnToMainMenu` (and in `Start` of `InputsUI`) (B2).
- [ ] **[Code]** Pause guards: ignore Esc while dead / card sequence is active / (future) tutorial+loading; don't re-lock the cursor when a card pick is pending (B3).
- [ ] **[Code]** Remove `using UnityEditor;` from `spawnEnd.cs` / `SpawnPlayerIfNone.cs` (or delete both legacy scripts), and prune the other unused `using`s; then do a **real player Build** (B4).
- [ ] **[Unity]** Wire the Main Menu **QUIT** button to `MainMenu.QuitGame` (B5).
- [ ] **[Code]** `LevelUI.OnDestroy` unsubscribes from `GameManager` events (B6).
- [ ] **[Code + Unity]** Closed-off starter: add a start chunk with a back wall (or cap the first chunk) and make `LevelManager` use it (B7).
- [ ] **[Design + Code]** Decide how Gurt gets his 4 upgrades (e.g., the card Gurt "grabs" grants a Gurt upgrade via `GameManager.GurtUnlock`), and wire `CardUpgrade` (B8).

### P1 — Core visuals / audio / polish for the demo

- [ ] **[Art + Code]** Card faces that show the ability (use the existing `card-*.png` art, add Sprint / Jump / Crouch art) and a short name label (B11).
- [ ] **[Code]** Fix `CardUpgrade.unlockedAbilities` so the upgrade branches work (read from `GameManager`) and decide where Crouch comes from (B9).
- [ ] **[Code]** Make `Hazard`/lava deal damage (`PlayerMovement.TakeDamage(1)`) and give the kill plane real consequences (damage + nearest-chunk respawn) (B10).
- [ ] **[Code + Unity]** Fix the `GoblinAI.OnValidate` toggle overwrite (manual override flag) and the `+=` accumulation (B12).
- [ ] **[Unity]** Canvas scalers: MainMenu + `CanvasPause` prefab → Scale With Screen Size 1920 × 1080 (5.3).
- [ ] **[Unity]** Rename or rewire the pause "Settings" button (B13).
- [ ] **[Audio + Code]** Minimum audio: jump, hurt, death, Gurt chase/spit, UI click, a music loop and ambience; add an `AudioListener` to the Main scene or confirm the player camera one is enough (B15).
- [ ] **[Code]** Death flow: short delay + simple animation/fade; decide whether `GameManager.ResetGameManager()` runs on death (B14).
- [ ] **[Art]** Run the Render Pipeline Converter on the Gabies key materials (B16).
- [ ] **[Code + Unity]** Add a basic **Tutorial/controls overlay** and a **Loading** fade (both missing).

### P2 — Post-MVP / nice-to-haves

- [ ] **[Code]** `LockedDoor` index bug (B17), remove debug logs (B18), fix warnings (B19).
- [ ] **[Code]** Delete legacy scripts: `PlayerHealth`, `playermovementStore`, `PauseManager`, `PlayerPersist`, `Orientation`, `FirstPersonCam`, `MoveFirstPersonCam`, `RemoveAbilityGiveAbility`, `NavForceChunk`, `SpawnPlayerIfNone`, `spawnEnd`, `UnityPractical/*`, and the `GoblinFixedRunNew` prefab.
- [ ] **[Code]** Re-enable slide (`unlockedSlide`) or remove its dead code; add a real Settings menu.
- [ ] **[Design]** Gurt tuning pass (speed 5.49 vs player 7), card rarity/stacking, Mini Gurt count caps.
- [ ] **[Code]** Migrate to the new Input System / rebindable keys; per-chunk NavMesh baking for moving platforms.

---

## 7. Recorded Presentation / Demo Readiness Checklist

### ✅ Reliable to showcase right now (in the Editor)
- Main Menu → PLAY → procedural level with random chunk order and rings/score HUD.
- Movement feel: walk, jump, coyote time, knockback; with `unlockAllAbilities` also sprint, dash, dive, double jump and **auto wall-running**.
- **Gurt chase** with NavMesh jump links, Desperation leaps, animations; pressure scales when chunks change.
- With `unlockAllGurtAbilities` ticked on the **GameManager**: **Spit** (slow), **Mini Gurt horde** (bounce-tumble, slow-then-damage), speed/jump buffs.
- **Damage feedback:** HP bar sprites + shake, white i-frame flash, green slow flash, knockback.
- Puzzles: key + locked door (Chunks 3/7), button + timed door (Chunk 5/8), bounce pads.
- Death → instant restart (acceptable as a "retry" if you don't mind no animation).

### ❌ Will visibly break or look unfinished on camera unless fixed first
| Risk | What the viewer sees | Fix |
|---|---|---|
| End-of-level flow (5.1, B1) | Level resets, or after the card pick the game dumps to the Main Menu | P0 |
| Pause → "Settings" → PLAY (B2) | Game loads **frozen** | P0 |
| Pausing during the card pick (B3) | Cursor disappears, can't click cards | P0 |
| QUIT button (B5) | Does nothing | P0 |
| Death, then collecting a ring (B6) | Score/collectibles text stops updating, red errors in Console | P0 |
| First seconds of a run (B7) | Player may spawn at an open edge, or on a wall-run-gated chunk without the ability | P0 |
| Gurt upgrades (B8) | Gurt never gets spit/clones in a normal playthrough | P0/Design |
| Identical blank cards (B11) | Viewer can't tell what's being picked | P1 |
| Lava and pits (B10) | Walk through lava with no effect; falling teleports you back to the start | P1 |
| Silence (B15) | No footsteps/jump/hurt/music; only ring/key/door/button sounds | P1 |
| Controls undiscoverable | No tutorial; Crouch unobtainable; ability keys unexplained | P1 |
| Window/menu scaling (5.3) | Main Menu looks different at 1920 × 1080 vs the 1024 × 768 default | P1 |
| Standalone build (B4) | Build fails — record from the Editor until fixed | P0 |

**Safest demo script today:** tick `unlockAllAbilities` + `unlockAllGurtAbilities` on the `Main.unity` GameManager, press Play from `MainMenu`, don't open Pause, and stop recording after the End Level Trigger (or after fixing B1).

---

*Report generated from a read-only inspection. Only this file was created; no `.cs`, `.unity`, `.prefab`, `.mat` or `.asset` file was modified.*

