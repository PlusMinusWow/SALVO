# Changelog

All notable changes to **SALVO+** are documented in this file.

## [1.0.8]

Master-safe, HUD visibility and bombing/defense correctness update.

### Changed
- **Master `SAFE` kill-switch (`[2]`):** `SAFE` now stops all active logic — auto-flares, ECM/jammer, Laser PD, jamming pods, IR auto-throttle and fire control — and MFD defense tiles show `MASTER SAFE` instead of a misleading `ON`. Disarming clears the `WINCHESTER` badge, gun brackets and planned-intent markers; Defense state and throttle are reset cleanly on SAFE/disable.
- **Hide interface (`[7]` / `HIDE INTERFACE`):** added a master visual toggle that hides every SALVO HUD element (native 3D HUD, world markers, maps, panels) while all mod logic keeps running. Listed in the Controls table.
- **Bombs & terrain:** free-fall bombs and dispensers now follow a real 24-sample ballistic path (drag, altitude, speed, dive/lob) for terrain clearance; glide bombs keep the 6-segment path plus a terminal cliff/ridge check. The target's own colliders and nearby building colliders are ignored, and a deferred per-tick raycast budget is no longer cached as clear.
- **Resupply providers with ammo %:** when out of ordnance, allied `Refueler` / `Rearmer` vehicles are marked with fuel/ammo kind and remaining ammo stock percent (`БК 78%` / `AMMO 78%`), sorted by distance/stock and crowding-checked in world markers.
- **Exact-target missile interception:** a missile is treated as a self-threat only while its real current target is the player (no guessed self-threats); stale/unseen missiles are skipped and Laser PD never burns charge on a missile threatening nobody on our side.
- **Gun fallback & jamming fixes:** gun auto-switch now recognizes the real `Gun` component, keeps the cached gun station/weapon updated even when already selected, selects the UI target only on target change, and cleans up added MP target-list entries on launch exceptions. Offensive jam pod/Laser output is explicitly stopped when disabled or SAFE.
- **Stability & performance:** cached 3D HUD strings (no per-frame allocations), throttled the 10 Hz inflight scan, disposed `SALVO_3D_*` HUD clones, clean companion-server stop with Host gate, background/cached telemetry manifest line counts using the real `BepInEx/config/salvo.custom.txt` path, cached resupply component lookups, and removed dead resupply/MWS branches.
- **Version:** bumped to `1.0.8`.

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
