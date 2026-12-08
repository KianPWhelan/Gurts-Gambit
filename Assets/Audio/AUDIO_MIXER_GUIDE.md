# Audio Mixer Guide

How audio volume works in Gurt's Gambit and how to extend it.

## Overview

```
AudioSettingsManager (DontDestroyOnLoad singleton)
 ├─ owns  MainAudioMixer.mixer   (Assets/Audio/MainAudioMixer.mixer)
 ├─ saves volumes in PlayerPrefs ("audio.MasterVolume", "audio.MusicVolume", ...)
 └─ API   Set/Get Master | Music | Sfx | Ui Volume, ResetAudioDefaults()

SettingsMenuUI  (on SettingsPanel)  ──sliders──▶ AudioSettingsManager ──dB──▶ Mixer
MainMenu / InputsUI                 ──open/close──▶ SettingsPanel
```

Sliders are **linear 0..1**. The manager converts them to decibels with
`log10(value) * 20` (at or below `0.0001` it sends `-80 dB`, which is silence).

## Mixer groups and exposed parameters

| Group  | Parent | Exposed parameter | C# constant                       |
|--------|--------|-------------------|-----------------------------------|
| Master | none   | `MasterVolume`    | `AudioSettingsManager.MasterVolume` |
| Music  | Master | `MusicVolume`     | `AudioSettingsManager.MusicVolume`  |
| SFX    | Master | `SFXVolume`       | `AudioSettingsManager.SFXVolume`    |
| UI     | Master | `UIVolume`        | `AudioSettingsManager.UIVolume`     |

The parameter names are **case-sensitive** and must match the table. If one is missing, the console logs
`Mixer has no exposed parameter named '...'`.

## Routing an AudioSource to a channel

Pick **one** of these:

1. **Inspector (scene or prefab you own):** set the `AudioSource`'s **Output** to the group (Master, Music, SFX or UI) in the mixer.
2. **`AudioMixerRoute` component (recommended for prefabs):** add it to the same GameObject as the `AudioSource`
   and choose a **Channel**. It routes at runtime, so you don't have to drag the mixer asset anywhere.
   Tick **Include Children** to cover child sources.
3. **Code that creates sources at runtime:**
   ```csharp
   src.outputAudioMixerGroup = AudioSettingsManager.GetGroupOrNull(AudioMixerRoute.Channel.SFX);
   ```
   `GetGroupOrNull` returns `null` when no manager exists, so it is safe to call anywhere.

### `AudioSource.PlayClipAtPoint` cannot be routed

Unity's built-in `PlayClipAtPoint` creates its own source with no mixer group, so the SFX slider doesn't affect it
(only Master does). Use the drop-in replacement instead:

```csharp
AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume);               // SFX
AudioSettingsManager.PlayClipAtPoint(clip, pos, volume, AudioMixerRoute.Channel.UI);  // UI
```

Already routed: `GurtAudio` footsteps and the `LevelManager` Gurt teleport sound (both SFX).
Still on raw `PlayClipAtPoint`: `BouncePad`, `Button`, `ButtonDoor`, `Collectible`, `KeyPickup`, `LockedDoor`.

## Adding a new setting (slider or button)

### Another volume channel
1. In the mixer, add the group, expose its Volume and name it, e.g. `AmbienceVolume`.
2. In `AudioSettingsManager` add: a `const string` for the name, an `AudioMixerGroup` field, a case in `GetGroup`,
   a private float, `Set…/Get…` methods (copy the SFX ones), and include it in `Awake` (load), `ApplyAll` and `ResetAudioDefaults`.
   Add the enum value to `AudioMixerRoute.Channel`.
3. In `SettingsMenuUI` add a `Slider`, an optional `TMP_Text`, and mirror the existing SFX handler and listener lines.
4. Drag the new slider into the `SettingsMenuUI` fields in the Inspector.

### A non-audio setting (e.g. camera sensitivity)
Don't put it in `AudioSettingsManager`. Add a slider field and handler to `SettingsMenuUI`, persist with `PlayerPrefs`,
and use `slider.SetValueWithoutNotify(...)` when syncing in `Refresh()` so opening the menu never writes.
(`SettingsMenu.cs` is an older, unattached script that drives its own volume/SFX keys. Don't put it on the same panel as `SettingsMenuUI`.)

### A button
Add a `Button` field to `SettingsMenuUI`, add/remove its listener in `AddListeners` / `RemoveListeners`, and call the manager from the handler.

## Voice lines and music

Both live on the persistent manager prefab `Assets/Resources/AudioSettingsManager.prefab`, so clips are assigned in one place.

- `VoiceDirector` plays Yo, Gurt and Gurtling lines through the SFX group. Call it from gameplay code, e.g. `VoiceDirector.PlayGurtSpit(transform)`. All calls are null-safe. Cooldowns and speaker priority live in the director, so respawning Gurt never resets them.
- `MusicPlayer` loops the level track through the Music group. It plays in the scenes listed in `playInScenes` (`Main`) and fades out in `stopInScenes` (`MainMenu`). Asking for the clip already playing does nothing, so level reloads don't restart it.
- The Volume (Master) slider scales voices and music; the SFX slider scales voices and SFX only.

## Gotchas

- `AudioMixer.SetFloat` is ignored during `Awake()`, so `AudioSettingsManager` applies saved volumes in `Start()`. Don't move it.
- Only one manager survives: duplicates in later scenes destroy themselves. It's safe to put one in both `MainMenu` and `Main`.
- You can also make a prefab at `Assets/Resources/AudioSettingsManager.prefab`. It is auto-created if the loaded scene has no manager.
- Never use `UnityEditor` APIs in these scripts; they must build.
- Settings save on Close, when the panel is disabled, on pause and on quit.
