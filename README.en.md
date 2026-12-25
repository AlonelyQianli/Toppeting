# Toppeting

[简体中文](README.md) | English | [日本語](README.ja.md)

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-0078D4)
![Version](https://img.shields.io/badge/version-1.0-2ea44f)
![License](https://img.shields.io/badge/license-Source--Available%20(Non--Commercial)-orange)

A free 3D desktop companion. Bring your own models and motions to your desktop: it reacts to clicks, can be dragged around, turns to look at your cursor, and dances to music.

## Download

- Official website: <https://www.toppeting.cn>
- Installer: `Toppeting_win64_setup_v1.0.exe` (Windows 10 / 11, 64-bit)
- Installs into the current user folder, no administrator rights required; updates can be checked inside the app
- The first launch shows the user agreement and an intro; after agreeing you can start with the built-in character

## Features

### Models

- PMX / PMD / VRM, detected automatically on import
- Outlines and toon shading are configured automatically, no material tweaking needed
- Model list with preview images; switch, delete or reset at any time
- Ships with a built-in character, ready on first launch
- Configurable cache size for loaded characters to reduce switching time

### Motions and expressions

- Import VMD motions, with duration shown in the list
- Separate single-loop and list-loop settings
- Idle motions switch automatically, with an adjustable interval
- Expression manager: expression mapping, presets, preview and reset
- Click interactions step aside while a motion or drag is in progress

### Interaction

- Click for a reaction, hold and drag the window, release and it wobbles back into place
- Mouse tracking: the head follows the cursor, and the hands follow when the cursor is close
- Idle movement: wanders across the desktop after a configurable idle time
- Dance to music: detects system audio and uses the built-in dance or your own motion list
- Click effects and menu sounds, with adjustable volume

### Desktop

- Transparent borderless window; clicking outside the character does not block apps underneath
- Always on top, can be toggled
- Mouse click-through: the character stops capturing clicks while the UI stays usable; turn it off from the tray menu
- Screen-edge hiding and edge peek: drag to an edge to hide, move the cursor near to bring it back
- Sit on the taskbar or a window, with a fine-tune offset
- Scroll to resize the character, right-click for the menu
- Immersive mode: hide to the system tray with minimal usage; double-click the tray icon to restore
- Launch at startup, free camera / fixed camera

### Appearance

- Wallpaper: switch, add, delete
- Custom text color; warnings and status text keep their own colors
- Light / dark theme
- Menu scaling and dragging, window size scales with the UI

### Graphics and performance

- Graphics presets: Low Power / Smooth / High / Ultra
- Adjustable frame rate and shadow quality
- Model brightness compensation for different models and scenes

### Extensions

- Multiple characters: show several characters at once, each running independently
- Local plugins: drop a folder into `Plugins/` and it appears in the right-click menu; see the [plugin development guide](docs/PluginDevelopment.md)

### Languages and updates

- UI languages: Simplified Chinese / English / Japanese / Traditional Chinese
- Check for updates inside the app; updates install from the package
- The About page provides the version log, credits, user agreement and bug report

## System requirements

| Item | Requirement |
| --- | --- |
| OS | Windows 10 / Windows 11, 64-bit |
| GPU | DirectX 11 capable (integrated graphics supported) |
| Memory | 4 GB or more recommended |
| Disk | See the installer |
| Network | Used only for update checks and feedback you submit; fully usable offline |
| Runtime | Bundled with the installer, nothing else to install |

## Resource usage

| Metric | Usage | Notes |
| --- | --- | --- |
| CPU | 3–5% | Daily use, one character |
| Memory | About 100 MB | One character |
| GPU | 5–30% | Depends on the graphics preset; lowest on Low Power |

Measured with a single character in daily use. Actual usage varies with polygon count, materials, motion count and graphics preset.

## Support

Core features are free forever. Sponsorship is optional and does not affect any feature.

- Afdian: <https://afdian.com/a/toppeting>
- Official website: <https://www.toppeting.cn>
- Supporter names are shown in the app under About → Credits

## About this repository

> This repository contains only some of the scripts. It is not a complete project and cannot be built or run as-is. For the full application, use the installer from the official website.

| Included | Not included |
| --- | --- |
| Windows window, tray and click-through wrappers | Unity project, scenes, prefabs |
| Settings storage and path helpers | Models, motions, materials, textures, UI, fonts, audio, effects, shaders |
| VMD / AQClip parsing and data models | Motion playback, character import and rendering |
| License | Third-party components and commercial plugins |

| Folder | Contents |
| --- | --- |
| `src/Base` | Window settings, click-through, system tray, Win32 structs, window scaling and paths |
| `src/Settings` | `setting.json` read/write and defaults |
| `src/Motion` | AQClip data model and JSON parsing, VMD binary parsing, Shift-JIS encoding, coordinate and easing helpers |

The repository contains only some of the scripts and may reference classes that are not included (character management, motion players). Those references mark the integration points with the application.

## Reading the source

- Requires Unity 2022.3 LTS with URP
- `src/Motion/AQClipJson.cs` depends on Newtonsoft.Json
- VRMA parsing is not included (it depends on UniVRM); this repository covers the parsing layer only, not the motion driver

## FAQ

| Symptom | What to do |
| --- | --- |
| The character cannot be clicked | Mouse click-through is on; open the UI from the tray menu and turn it off |
| An imported model does not appear | Check the format and that the file is complete; see the message and feedback log for the reason |
| It keeps staying on top | Turn off "Keep Character on Top" in settings |
| How to quit completely | Use the right-click or tray menu to exit; immersive mode only hides it to the tray |

## License and third-party components

- License: [LICENSE](LICENSE.md). Source-available, for personal study, education and non-commercial use only
- The third-party component list ships with the installer under `StreamingAssets/ThirdPartyNotices/`
- This software is only a model and motion player. It does not bundle any third-party model, motion or audio. Imported content remains the property of its authors; follow their licenses

## Feedback

- In-app Bug Report
- GitHub Issues: <https://github.com/AlonelyQianli/Toppeting/issues>
- Website: <https://www.toppeting.cn>

## Credits

Unity, UniVRM, lilToon, MagicaCloth2, Newtonsoft.Json, LibMMD / UnityPMXAutoImporter and others. See `StreamingAssets/ThirdPartyNotices/` in the installer for the full list and license texts.
