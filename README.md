<div align="center">

<img src="docs/media/icon-centered.jpg" alt="SALVO+ Logo" width="124" />

# SALVO+

**Your automated co-pilot & WSO for Nuclear Option.**
You fly the aircraft. SALVO+ handles weapon choice, smart salvos, flares, ECM jamming, laser defense, and tactical HUD markers.

[![Version 1.0.9](https://img.shields.io/badge/Version-1.0.9-16a34a?style=flat-square)](#install)
[![Nuclear Option 0.35.4+](https://img.shields.io/badge/Nuclear%20Option-0.35.4%2B-0284c7?style=flat-square)](#install)
[![BepInEx 5](https://img.shields.io/badge/BepInEx-5.x-64748b?style=flat-square)](#install)
[![License: MIT](https://img.shields.io/badge/License-MIT-475569?style=flat-square)](LICENSE)
![Made with Google Anti-Gravity & OpenCode](https://img.shields.io/badge/made%20with-Google%20Anti--Gravity%20%26%20OpenCode-6d28d9?style=flat-square)

**English** · **[Русская версия (RU)](README.ru.md)**

</div>

<details>
<summary><b>Русский (кратко прямо здесь / развернуть)</b></summary>
<br />

**SALVO+** добавляет автоматического второго пилота (WSO) в твой самолёт или вертолёт. Ты пилотируешь и маневрируешь, а мод сам подбирает оружие и залп, отстреливает ЛТЦ, ставит помехи РЭБ, сбивает ракеты лазером и выводит тактические метки прямо в 3D-HUD и на карту.

- **Открыть полную страницу на русском со всеми скриншотами:** [README.ru.md](README.ru.md)
- **Установка:** ставь прямо через **NOMM** или кинь `SALVO.dll` в `BepInEx/plugins/SALVO/SALVO.dll`.
- **Клавиши:** `[2]` боев/безопасный режим (SAFE полностью выключает автоматику), `[3]` круг доктрин, `[4]` смена доктрины, `[5]` зона приоритета, `[6]` консоль MFD, `[7]` скрыть интерфейс, `[F1]` настройки BepInEx.
- **Мультиплеер:** на MP-клиентах автоматика отключена (только пассивный просмотр), в одиночке и у хоста работает всё.

</details>

<br />

<div align="center">
  <img src="docs/media/hero_cockpit_v2.jpg" alt="SALVO+ 3D cockpit HUD and world markers in combat" width="100%" />
  <sub>First-person cockpit view: collimated 3D HUD readouts and live 3D target markers in combat.</sub>
</div>

> Found a bug or have an idea? Open an issue in [GitHub Issues](https://github.com/PlusMinusWow/SALVO/issues).

---

## What It Looks Like in Combat

Everything below is drawn natively inside the game with no external asset packs. Any element can be tuned or turned off inside the MFD (`[6]`) or `[F1]`.

<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/media/crop_3d_hud_v2.jpg" alt="Native 3D cockpit HUD integration" width="100%" /><br />
      <b>Native 3D Visor HUD</b><br />
      <sub>SALVO+ clones the game's own collimated HUD text right above Airspeed, Climbrate, and Bearing (with <code>AUTO 0%</code> below THROTTLE). No floating boxes blocking the glass, works in both 1st-person and 3rd-person view.</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/media/crop_world_markers_v2.jpg" alt="3D world markers and planned target brackets" width="100%" /><br />
      <b>3D World Markers &amp; 8-Slot Target Square</b><br />
      <sub>Live brackets show active locks and salvo sizes (<code>AGM48 x3</code>), blue diamonds mark the next planned target (<code>! LR SAM</code>), and aiming at a distant enemy shows live status &amp; why fire is held (<code>FAR</code>, <code>TURN</code>, <code>ROCK</code>, <code>DOCT</code>).</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/media/crop_killfeed_v2.jpg" alt="Compact kill-feed with weapon silhouettes" width="100%" /><br />
      <b>Compact Kill-Feed</b><br />
      <sub>Sits cleanly right of the minimap with native unit icons and white silhouettes of the exact weapon used. Tracks missile intercepts, allied assists, rare bot upsets, and collapsed nuke/airbase events.</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/media/crop_streak_v2.jpg" alt="Combat streak rank counter under CAPACITOR" width="100%" /><br />
      <b>Combat Streak Counter</b><br />
      <sub>Optional <code>D..SSS</code> rank and decay bar docked right under <code>CAPACITOR</code>. Rewards chaining kills cleanly and can be toggled off anytime in Settings.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/media/crop_minimap_rings_v2.jpg" alt="Minimap AA range rings and hot zones" width="100%" /><br />
      <b>Minimap &amp; 2D Map Overlays</b><br />
      <sub>Draws observed SAM/AA engagement rings, subtle own-aircraft detection rings (small &amp; large targets), combat heat zones, priority target zones, and allied resupply icons on both the corner minimap and the full 2D map.</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/media/crop_radial_wheel.jpg" alt="Radial doctrine selector wheel" width="100%" /><br />
      <b>Quick Doctrine Wheel (<code>[3]</code>)</b><br />
      <sub>Hold <code>[3]</code> mid-fight to switch between <code>AIR</code>, <code>SEAD</code>, <code>HEAVY</code>, <code>ECON</code>, or your <code>CUSTOM</code> preset without opening the full MFD.</sub>
    </td>
  </tr>
</table>

---

## MFD Console (`[6]`)

Press `[6]` anytime to open the 20-button MFD console. Every setting has a short explanation built in, and you can switch between military codes and plain labels (`MILITARY / SIMPLE`) in both English and Russian.

<div align="center">
  <img src="docs/media/mfd_ordnance.jpg" alt="SALVO+ MFD Ordnance Tab" width="92%" />
  <sub>Ordnance tab: per-weapon salvo bounds <code>[MIN..MAX]</code>, auto-fire toggles, and range gates.</sub>
</div>

<details>
<summary><b>More MFD screens (Doctrine, Defense &amp; AI, Radar, Settings)</b></summary>
<br />
<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/media/mfd_doctrine.jpg" alt="Doctrine tab" width="100%" /><br />
      <sub><b>Doctrine</b>: drag target classes to reorder attack priority.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/media/mfd_defense.jpg" alt="Defense and AI tab" width="100%" /><br />
      <sub><b>Defense &amp; AI</b>: flares, IR auto-throttle (jets only, auto-disabled on helicopters), ECM, Laser PD.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/media/mfd_radar.jpg" alt="Radar tab" width="100%" /><br />
      <sub><b>Radar &amp; Map</b>: AA ring modes, resupply icons, priority zones, 2nd-screen USB MFD mirror.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/media/mfd_settings.jpg" alt="Settings tab" width="100%" /><br />
      <sub><b>Settings</b>: EN/RU language, simple labels, HUD scale, 3 audio packs, Streak &amp; Kill-Feed toggles.</sub>
    </td>
  </tr>
</table>
</details>

---

## What SALVO+ Handles for You

- **Smart Salvos & Weapon Choice:** picks the right weapon for the target, respects your min/max salvo limits, leads moving targets with bombs, and skips glide-bomb drops when a ridge or cliff blocks the approach.
- **Cruise Missile Launch Safety:** holds cruise missiles until your aircraft has enough speed and safe altitude/pitch to release them, so they do not fall into the ground.
- **Gun Handoff:** when out of missiles (or closing on a slow target you can catch), automatically highlights the best nose-line gun target so you can pull the trigger manually.
- **Flares, ECM & Laser Defense:** pops flares faster against multiple IR missiles, cuts jet throttle on close IR threats (automatically skipped on helicopters so you never lose lift), helps notch radars, and turns your defensive laser onto incoming missiles instantly.
- **Allied Resupply Tags:** marks low-ammo allies with compact above-unit tags plus icons on both the minimap and full 2D map.
- **Learns Over Time:** remembers what salvo sizes and ranges worked in past sorties and adjusts automatically (toggleable in `[F1]`).

---

## Controls

| Key | Action |
| :--- | :--- |
| `[2]` | Toggle **ARMED / SAFE** — SAFE is a full master switch for all automation (saved across sorties and restarts; locked on the ground below 4 m AGL) |
| `[3]` | Hold for the radial doctrine wheel |
| `[4]` | Cycle active doctrine preset |
| `[5]` | Place priority zone at cursor (hold `[5]` or Middle-Click + scroll `±1 km` on the 2D map; `Shift+5` clears) |
| `[6]` | Open or close the MFD console |
| `[7]` | Hide or show the whole SALVO interface (mod keeps running) |
| `[F1]` | BepInEx Configuration Manager (if installed) for keybinds, audio, and fine tuning |

---

## Install

1. Install directly through **NOMM** (easiest), or install **BepInEx 5.x** into your game folder (`0.35.4+`).
2. Manual install: download `SALVO.dll` from the [latest release](https://github.com/PlusMinusWow/SALVO/releases/latest) and copy it into `BepInEx/plugins/SALVO/SALVO.dll`.
3. Want to build from source?

```powershell
dotnet build ./SALVO.csproj -c Release -p:GamePath="<path-to-Nuclear-Option>"
```

---

## Fair Play, Multiplayer & Local Files

- **Multiplayer:** on MP clients, SALVO+ switches automatically to **passive read-only mode** (no auto-fire, flares, Laser PD, jamming, or battery drain). Full automation runs in singleplayer and when hosting.
- **No wallhacks:** targets, AA rings, heat zones, and EW threats only use contacts your own faction can actually see.
- **100% offline:** zero external connections, zero analytics, zero uploads. The optional 2nd-screen MFD mirror is off by default and binds only to `127.0.0.1:7842`.
- **Self-contained local storage:** all runtime data (`salvo_adaptive_profile.txt`, `salvo_pilot_stats.txt`, `combat_telemetry.csv`, `flight_recorder.csv`) stays inside `<mod folder>/data/` next to `SALVO.dll`. Standard BepInEx config lives in `BepInEx/config/salvo.nuclearoption.cfg`. Delete the mod folder to uninstall cleanly.

Released under the [MIT License](LICENSE). Unofficial community mod, not affiliated with Shockfront Studios.
