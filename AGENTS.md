# AGENTS.md — SALVO+

Guide for contributors and AI coding agents working on **SALVO+**, a BepInEx 5 automated back-seat Weapon Systems Officer mod for **Nuclear Option** (`0.35.4+`).

## Project Overview
- **Output:** Single `SALVO.dll` (`netstandard2.1`), zero external runtime assets.
- **Display name:** Always **`SALVO+`** in UI, docs, and HUD callsigns.
- **Offline only:** Zero network calls to external hosts. The optional 2nd-screen MFD web export binds strictly to `127.0.0.1:7842` and is off by default.

## Module Map
| File(s) | Responsibility |
| :--- | :--- |
| `SalvoPlugin.cs` | BepInEx entry point, config bindings, hotkeys, MP client passive gate, update loop. |
| `WsoFireControl*.cs` | Target scoring, observed-only candidate collection, salvo bounds, laser tracking, bomb CCIP, gun fallback (`Gun.cs` includes crippled-airframe assist). |
| `WsoDefense.cs` | Auto-flares, ECM notching, HOJ/non-HOJ radar threat separation, IR throttle-cut cue. |
| `WsoEnergyEW.cs` | Laser PD (yields instantly to incoming missiles), jamming pods, capacitor management. |
| `WsoAdaptiveLearner.cs` | Online salvo/angle learning persisted to `Documents/SALVO/salvo_adaptive_profile.txt`. |
| `WsoPhysicalHud.cs` | Native 3D helmet visor alert cloned onto `PhysicalHMDCenter`. |
| `WsoCombatHud.cs`, `WsoHudUfcStrip.cs`, `WsoHudWheelCallouts.cs`, `WsoHudWorldMarkers.cs` | Pure Unity uGUI combat HUD, borderless top-right status, boresight range ring, circular radial wheel, world markers. |
| `WsoMfdConsole.cs`, `WsoMfdTab*.cs`, `WsoMfdOverlays.cs` | Physical 20-OSB MFD console (`Ordnance`, `Doctrine`, `Defense & AI`, `Settings`, `TAC Scope`, tutorial tour). |
| `WsoFlightRecorder.cs`, `WsoTelemetry.cs` | Local 4 Hz black-box trace and vanilla-rule outcome CSV logging. |

## Core Invariants (Do Not Break)
1. **Fair-play / zero-cheat visibility:** Never draw markers, planned diamonds, or gun locks on unspotted/unobserved enemies (`LiveTracked == false` / `!ti.Observed()`).
2. **Safety locks:** On-ground lock stays strictly `< 4.0 m` AGL (`IsOnGroundSafe`); nuclear drop gate checks friendly units inside blast radius.
3. **Multiplayer passive mode:** When `ac.IsClientOnly == true`, never auto-fire, drop flares, run Laser PD, jam, or drain capacitor.
4. **Pure uGUI, zero IMGUI:** Keep zero `UnityEngine.GUI` / `GUILayout` references. Dirty-check every per-frame HUD text/color update to avoid GC allocations.
5. **Preserve the 20-OSB MFD bezel frame:** Do not strip or replace the physical button bezel layout.
6. **Clean commits:** Never commit player profiles, logs, captures, personal names, or local absolute paths.

## Build Command
```powershell
dotnet build ./SALVO.csproj -c Release -p:GamePath="<path-to-Nuclear-Option>"
```

Output lands at `bin/Release/SALVO.dll`. Copy to `<Nuclear-Option>/BepInEx/plugins/SALVO/SALVO.dll`.

## Local User Data Paths
- `Documents/SALVO/` — `salvo_adaptive_profile.txt`, `salvo_pilot_stats.txt`, `combat_telemetry.csv`, `flight_recorder.csv`
- `BepInEx/config/` — `salvo.nuclearoption.cfg`, `salvo.custom.txt`
