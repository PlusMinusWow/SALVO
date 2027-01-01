<div align="center">

# SALVO+

**Back-seat Weapon Systems Officer for Nuclear Option: smart salvos, EW jamming, Laser PD, and a live MFD console.**

[![Nuclear Option 0.35.4](https://img.shields.io/badge/Nuclear_Option-0.35.4-1f2937?style=flat-square)](https://store.steampowered.com/app/2168680/Nuclear_Option/)
[![BepInEx 5](https://img.shields.io/badge/BepInEx-5.x-2ea44f?style=flat-square)](https://github.com/BepInEx/BepInEx)
[![Version 1.0.8](https://img.shields.io/badge/Version-1.0.8-16a34a?style=flat-square)](#install--build)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg?style=flat-square)](LICENSE)
[![C# / .NET](https://img.shields.io/badge/C%23-%2F_.NET_Standard_2.1-2563eb?style=flat-square)](#install--build)
[![Author: PlusMinus](https://img.shields.io/badge/Author-PlusMinus-111827?style=flat-square)](https://github.com/PlusMinusWow)
![Built with Google Antigravity & OpenCode](https://img.shields.io/badge/Built_with-Google_Antigravity_%26_OpenCode-4285f4?style=flat-square)

<br>

<img src="docs/media/mfd_ordnance.jpg" alt="SALVO+ MFD Ordnance Console" width="100%">

<br>

*Full automation in singleplayer and host; passive read-only mode on MP clients. One DLL, zero external assets.*

</div>

> [!NOTE]
> **Early public release — active development.** `v1.0.8` is an early build that will be updated frequently as player feedback comes in.
>
> Found a bug or have an idea? Please open a report in **[GitHub Issues](https://github.com/PlusMinusWow/SALVO/issues)** using the structured template (aircraft, weapon/mode, what happened vs. what you expected, plus screenshots or `BepInEx/LogOutput.log` / `flight_recorder.csv` if available). Clear reports help us reproduce and fix issues fast.

## Showcase

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/media/mfd_radar.jpg" alt="SALVO+ TAC Scope & Live Telemetry" width="100%"><br>
      <b>TAC Scope &amp; Live Telemetry</b><br>
      <sub>Interactive range rings, threat tags, gun-economy cues, and live rule counters.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/media/mfd_doctrine.jpg" alt="SALVO+ Doctrine & Target Priorities" width="100%"><br>
      <b>Doctrine &amp; Target Order</b><br>
      <sub>5 presets with per-weapon priority overrides and drag-to-reorder classes.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/media/mfd_defense.jpg" alt="SALVO+ Defense, EW & Learning Matrix" width="100%"><br>
      <b>Defense, EW &amp; Learning Matrix</b><br>
      <sub>Auto-flares, Laser PD, ECM notch, SAM rings, and online PK tracking.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/media/mfd_settings.jpg" alt="SALVO+ Settings, Reticles & Modes" width="100%"><br>
      <b>Themes, Reticles &amp; Modes</b><br>
      <sub>5 accent tokens, 4 reticles, <code>3D HUD / 2D BAR</code>, <code>STREAK / KILLFEED</code> toggles, and MFD export.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/media/hud_combat.jpg" alt="SALVO+ Radial Doctrine Wheel & Combat HUD" width="100%"><br>
      <b>Radial Wheel &amp; Combat HUD</b><br>
      <sub>Compact translucent radial wheel, <code>MAGNUM x2</code> callout, and live sortie PK stats.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/media/mfd_tour.jpg" alt="SALVO+ Interactive 6-Step Tour" width="100%"><br>
      <b>Interactive 6-Step Tour</b><br>
      <sub>Spotlight onboarding inside the MFD console, replayable anytime in EN/RU.</sub>
    </td>
  </tr>
  <tr>
    <td colspan="2" align="center">
      <img src="docs/media/menu_entry.jpg" alt="SALVO+ Main Menu Entry Pill" width="38%"><br>
      <b>Main Menu Entry</b><br>
      <sub>Unobtrusive <code>SALVO+ [6]</code> launch pill right on the title screen.</sub>
    </td>
  </tr>
</table>

## At a Glance

| System | Highlights |
| :--- | :--- |
| **Fire Control & Salvo `[MIN..MAX]`** | Automatic store selection, dynamic range envelopes (AAM Auto Intercept scales envelope to 80% of AAM range; no reserve on nuclear/cruise threats, with base-under-attack callout), CCIP/glide-bomb lead on moving targets, and hard `[MIN..MAX]` salvo bounds. |
| **Laser, Winchester & CCIP Cues** | Laser multi-target tracking with early release, `Winchester -> GUN` handoff (+ close-nose `GUN` marker even with missiles aboard), and CCIP short/over hint. |
| **Adaptive Learning & Telemetry** | Learns effective salvo size and release angle from player and allied hits across sorties, persisted with CSV combat telemetry. |
| **Defensive EW / Laser PD / Notch** | Auto-flares, ECM notching, radar-targeted jamming (with terrain LOS checks), and Laser PD (C-75 offensive mode yields instantly to missiles). |
| **Native 3D HUD &amp; Visor** | Clones Nuclear Option's collimated 3D readouts directly above **Airspeed** (mode, weapon, `IN/FAR/CLS`), above **Climbrate** (AAM/GUN, EW %, sortie PK or systems), above **Bearing** (notch, callouts), and below **THROTTLE** (`AUTO 0%` during IR cut). Includes compact 3D scaling, subtle red screen-edge missile glow, and a `3D HUD / 2D BAR` toggle. |
| **Smart Auto-Throttle on IR** | Toggleable under `3. DEFENSE & AI -> AUTO-FLARES` gear modal (`AutoThrottleIr = true`). Cuts throttle to `0%` (via both `simulatedThrottle` and inputs) while an IR missile closes above `65 m` AGL, then restores your previous throttle once clear. |
| **Combat Streak &amp; Kill-Feed** | Optional borderless ULTRAKILL-style rank/decay streak under `CAPACITOR` (`D..SSS`) and a compact 4-row kill-feed right of the minimap with native unit icons, right-facing transparent weapon silhouettes, missile intercepts, two-way player events, soft-cyan `ASSIST` rows for allied bot finishes, gold/violet bot upsets, and collapsed nuke/airbase summary rows. Toggleable in **Settings** (`STREAK / KILLFEED / GAME FEED`). |
| **Blueprint MFD &amp; Labels** | Physical 20-OSB MFD console with weapon silhouettes, `MILITARY / SIMPLE` terminology mode, `NOW` filter, `80-120%` scale, opt-in 2nd-screen/USB MFD export (`127.0.0.1:7842`), 6-step replayable tour, and `Tactical`, `Ace Combat`, and `Analog` audio packs. |
| **Flight Recorder** | Local 4 Hz state/decision trace + sortie events saved locally to your `SALVO` user folder (`flight_recorder.csv`; rotation never deletes). |

## Quick Start

- **Casual auto-flares:** press `[2]` to switch from `SAFE` to `ARMED`; auto-flares, ECM, Laser PD and IR auto-throttle then run automatically with no MFD setup needed. `SAFE` (`[2]`) is a full master kill-switch for all active logic — flares, ECM, Laser PD, jamming pods and auto-throttle do not work while SAFE. Once you configure `[2]` `ARMED / SAFE` or any MFD setting, your choice persists across sorties, restarts, and mod updates without resetting tutorial progress.
- **Quiet / minimal HUD:** press `[7]` to hide the whole SALVO interface (mod logic keeps running; same as `HIDE INTERFACE` in the MFD top menu), press `SKIP` or `Esc` on the tour, toggle `STREAK` / `KILLFEED` off in `4. SETTINGS`, disable `ShowPanel` / `ShowSortieStats` / `HudEffects` in `[F1]`, and pick the `Tactical` or `Analog` sound pack.
- **Performance & troubleshooting:** raise `ThinkInterval` (`0.5-0.8s`) in huge battles; `LogDecisions` is `false` by default (enable in `[F1]` for troubleshooting) to see `rej(...)` gate reasons in `BepInEx/LogOutput.log`.

## Controls

| Key | Action |
| :--- | :--- |
| `[2]` | Toggle **ARMED / SAFE** (`SAFE` = master kill-switch for all active WSO logic; remembered across sorties and restarts) |
| `[3]` | Hold for the radial doctrine wheel |
| `[4]` | Cycle active doctrine preset |
| `[5]` | Place priority zone at cursor (hold `[5]` or Middle-Click + scroll `±1 km` on 2D map; `Shift+5` clears) |
| `[6]` | Open or close the **SALVO+** MFD console |
| `[7]` | Hide / show the entire SALVO interface (same as `HIDE INTERFACE` in the MFD top menu) |
| `[F1]` | BepInEx Configuration Manager (external plugin required; keys, audio, tuning) |

## Install & Build

1. Install **BepInEx 5.x** into your **Nuclear Option** (`0.35.4+`) directory.
2. Copy `SALVO.dll` into `BepInEx/plugins/SALVO/SALVO.dll`.
3. To build from source, set `NUCLEAR_OPTION_DIR` or pass `-p:GamePath`:

```powershell
dotnet build ./SALVO.csproj -c Release -p:GamePath="<path-to-Nuclear-Option>"
```

## Local Data & Safety

**100% offline — zero external network connections, zero analytics, zero uploads.** (The opt-in 2nd-screen / USB MFD mirror is **OFF by default**, binds strictly to local loopback `127.0.0.1:7842`, and never leaves your PC.) All files stay strictly on your own PC in two standard folders (created automatically wherever your Windows user profile and game are installed):

- **Your user data folder** (`SALVO`, created automatically in your local Windows user folder): `salvo_adaptive_profile.txt` (learned salvo/range profile), `salvo_pilot_stats.txt` (sortie stats), `combat_telemetry.csv`, and `flight_recorder.csv` (4 Hz state/decision trace + sortie events; rotation never deletes).
- **Your game's `BepInEx/config/` folder**: `salvo.nuclearoption.cfg` (BepInEx settings) and `salvo.custom.txt` (custom doctrine overrides).

**Telemetry rules:** `combat_telemetry.csv` records on vanilla rules/settings (visual/QoL mods and weapon packs tagged `WEAPON_PACK` are allowed; recording auto-pauses on active cheat mods or altered mission rules). Disable anytime via `[F1]` -> `RecordCombatTelemetry = false`, or override with `FORCE TEL` in **Settings**.

**Uninstall / reset:** delete `SALVO.dll` from your game's `BepInEx/plugins/SALVO/` folder to uninstall; optionally remove your local `SALVO` user folder and `BepInEx/config/salvo.*` to wipe all saved data and settings (mod updates preserve your settings, tutorial completion, and learned profiles intact).

## Multiplayer, Privacy & License

> **Multiplayer / Host:** MP clients automatically run in **passive read-only mode** (no auto-fire, auto-flares, Laser PD, jamming pods, or battery drain; the notch cue and MFD stay viewable). `JammingPod.FixedUpdate` is a base-game server-side limitation.

**Fair-play design:** SALVO+ strictly operates on faction-observed contacts (`ti.Observed()` / MWS) and never reveals unspotted enemies.

**Open-source & disclaimer:** Released under the [MIT License](LICENSE), provided as-is without warranty. All source code is publicly auditable with zero obfuscation, zero external binaries, and zero personal developer data shipped in the build or repo. Unofficial community mod — not affiliated with or endorsed by Shockfront Studios.

**Mod compatibility:** custom aircraft and weapon packs (like ARYX) work generically via `WeaponInfo` stats. A few specialty behaviors (cruise terrain-masking, cluster drop credit) use vanilla role cues.

## Credits

Created by **[PlusMinus](https://github.com/PlusMinusWow)** · Built with **Google Antigravity** &amp; **OpenCode** · Contributor guide: [AGENTS.md](AGENTS.md).
