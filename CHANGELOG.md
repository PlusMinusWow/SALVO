# Changelog

All notable changes to **SALVO+** are documented in this file.

## [1.0.8]

SALVO+ v1.0.8 — quality-of-life and fair-play update.

**New**
- **Hide Interface** — a new button in the top menu (also the [7] key) hides all SALVO visuals while the mod keeps working.
- **Supply markers** — when you are out of ordnance (or only the gun is left), allied supply vehicles are marked with an icon and their remaining stock in percent: green for ammo, amber for fuel.
- **Out of ammo notice** — a red notice appears in the top bar when your stores run dry.

**Gameplay**
- **Bombs** — free-fall bombs can now be released wherever the real ballistics reach you: high and fast, in a dive, or lobbed over a ridge. Terrain along the flight path is taken into account.
- **Hardened targets** — bunkers and shelters are now engaged with bombs instead of being left to the gun.
- **Missile defense** — interceptors only engage missiles that are actually locked on you, your allies or your buildings; spent or harmless shots are ignored. Laser defense only fires at threats tracked right now.
- **SAFE ([2])** — now a true master switch: in SAFE no automatic systems run. Fresh installs start ARMED.
- **Auto-throttle** — works on aircraft again and never touches helicopters.
- **Gun handling** — the gun station is selected automatically when needed.

**Improved**
- Neon target brackets are no longer clipped at the edges.
- Smoother 3D HUD, cleaner state between sorties and many stability fixes.

**Compatibility**
- Saved settings and your learned pilot profile are carried over unchanged.

**Install**
Drop `SALVO.dll` into `<Nuclear Option>\BepInEx\plugins\SALVO\SALVO.dll` (BepInEx 5.x, Nuclear Option 0.35.4+).

## [1.0.0]

Initial release for **Nuclear Option** (`0.35.4+`, BepInEx 5.x, single DLL, zero external assets).

### Added
- **Native 3D HUD & Helmet Visor Integration (`WsoPhysicalHud.cs`):** clones Nuclear Option's collimated 3D readouts at compact `0.78×` scale directly above **Airspeed** (mode, weapon, `IN/FAR/CLS` range gate), above **Climbrate** (AAM/GUN, EW %, sortie PK / active systems — shortened so it never overlaps the `THROTTLE` arc), above **Bearing** (notch, armor cue, callouts), and below **THROTTLE** (`AUTO 0%` / `АВТО 0%` while cutting throttle for IR) in both 1st-person and 3rd-person views. Includes a `3D HUD / 2D BAR` toggle in **Settings**.
- **Combat Streak, Kill-Feed & Subtle Red Edge Glow:** adds a sleek borderless `D..SSS` combat streak rank + decay bar docked top-right under `CAPACITOR`, a 4-row WoT-style kill-feed right of the minimap (showing player/bot names up to 22 chars and points), and subtle red linear-gradient screen-edge threat strips (`0.10–0.26` alpha) replacing corner brackets. Both streak and kill-feed are toggleable in **Settings**.
- **Smart Auto-Throttle on IR Missiles:** toggleable under `3. DEFENSE & AI -> AUTO-FLARES` gear modal (`AutoThrottleIr = true`). Cuts both `PilotPlayerState.simulatedThrottle` and `inputs.throttle` to `0%` against closing IR missiles above `65 m` AGL, saves the pilot's previous throttle, and restores it cleanly even when the last missile vanishes from MWS. When disabled, displays `THR 0 · IR` on the 3D visor.
- **Smart Fire Control & Combat Physics:** automatic store selection, dynamic range envelopes, AAM Auto Intercept (with no reserve on nuclear/cruise threats and base-under-attack callout), CCIP/glide-bomb lead with moving-target TOF cap, dense-AA synchronous salvos, hard `[MIN..MAX]` salvo bounds, on-ground `4 m` safety lock, nuclear friendly-radius gate, and gun-economy catchability checks.
- **Laser, Winchester & EW Defense:** multi-target laser tracking with early release, active-radar ARAD prioritization, `Winchester -> GUN` handoff, auto-flares (faster cadence vs multiple IR missiles), throttle-cut IR cue, ECM notching with HOJ separation, radar-targeted jamming with terrain line-of-sight checks, and C-75 Laser PD that yields instantly to incoming missiles.
- **Adaptive Learning & Anti-Overlearning Guards:** tracks effective salvo size and release angle from player and allied hits across sorties, discards incomplete laser episodes on player loss, and decays inflated salvo floors after clean kill streaks.
- **Physical 20-OSB MFD Console & Settings:** procedural weapon silhouettes, 5 doctrine presets with drag-to-reorder target classes, `MILITARY / SIMPLE` terminology toggle (EN/RU), 5 accent tokens, 4 world reticle styles, `STREAK / KILLFEED` toggles, `80-120%` scale, opt-in 2nd-screen/hardware USB MFD web export (`127.0.0.1:7842`), compact translucent radial wheel, and a replayable 6-step tutorial tour. Full-frame `1920×1080` MFD showcase screenshots included in `docs/media/`.
- **3 Procedural Sound Packs:** `Tactical`, `Ace Combat`, and `Analog` avionics audio synthesized in code.
- **Flight Recorder & Offline CSV Telemetry:** local 4 Hz state/decision trace (saved locally to your `SALVO` user folder as `flight_recorder.csv`) and vanilla-rule outcome telemetry (`combat_telemetry.csv`) with non-destructive rotation and `FORCE TEL` override.
- **Post-Death Cleanup Guard:** fixed a null-aircraft dereference in `WsoCombatHud.UpdateVisuals` so world markers and overlays clear reliably when the player aircraft is destroyed.
- **Multiplayer Client Passive Mode:** MP clients automatically run read-only (no auto-fire, auto-flares, Laser PD, jamming pods, or battery drain) while keeping the notch cue and MFD viewable.
- **Input-Focus Hotkey Safety:** mod hotkeys yield cleanly when typing in chat or text inputs.
