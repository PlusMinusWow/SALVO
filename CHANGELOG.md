# Changelog

All notable changes to **SALVO+** are documented in this file.

## [1.0.9]

SALVO+ v1.0.9 — smarter missile defense, accurate 2D map overlays, own-aircraft sensor rings, cleaner markers, and ECM/bomb physics improvements.

**New**
- **Own-aircraft detection rings** — two thin, low-glare rings around your aircraft on the minimap and 2D map show your real visual ground-spotting reach (~5 km) and radar range, with compact labels on the full map, a live readout on the Radar tab, and a `SENSOR` toggle in Settings.
- **Convoy framing & harmless-enemy marks** — active locks on enemy convoys now frame the entire observed group with one frame per convoy (`CONVOY xN`), plain green dots are replaced with crisp hollow avionics markers, and unarmed low-threat enemies show a dedicated muted `⊘` mark (armed AA/AT vehicles are never marked harmless; documented in the MFD Icon Legend and Tutorial).
- **Supply vehicles on the map** — when you are out of ordnance, allied ammo (green) and fuel (amber) supply vehicles appear on both the minimap and the 2D map and take priority on 3D tags.

**Gameplay**
- **Bombs stay surface-only & physics-driven** — bombs, glide bombs, and cluster dispensers never target airborne aircraft or missiles, have no artificial minimum release distance, support parabolic toss drops over ridges, and adapt release tolerance from real hits and misses.
- **Smarter missile interception** — interceptors check real weapon speed, closing geometry, and time-to-intercept before firing, ignore decoyed or off-course missiles aimed at you or your allies, and cap salvos to 1 interceptor per ordinary missile (up to 2 for cruise or nuclear threats).
- **Better ECM timing & Laser recovery** — radar jamming no longer burns capacitor 20–35 km out before it can break lock, and switching to `[2]` SAFE or pausing the game no longer disables Laser PD or jamming pods for the rest of the sortie.
- **Gun auto-switch & manual respect** — auto-gun now switches cleanly onto highlighted close-range ground and naval targets too, while manual weapon changes hold your chosen station for 6 seconds.
- **Cruise missile launch safety** — cruise and long-range missiles wait until your aircraft has enough speed and safe altitude/pitch to launch them, showing a `SPEED` / `СКОРОСТЬ` hold reason instead of dropping them into the ground.
- **Fair play & multiplayer** — offensive lasers and jamming pods only engage targets observed right now, and multiplayer clients stay strictly passive read-only.

**Improved**
- **Accurate 2D map zones** — priority zones, AA rings, and heat zones line up cleanly on both the minimap and the zoomed 2D map; the priority zone stays visible even when AA rings are off.
- **Crisp world markers & opaque MFD backdrop** — redesigned 64px brackets never clip or double-box, bright labels gain a clean dark outline for readability over clouds, 8-slot hold reasons are tracked strictly per target (no false `LASER` tags), and all MFD screens now sit on a dark dimmed backdrop so cockpit glare never bleeds through.

**Compatibility**
- Saved settings and your learned pilot profile are carried over unchanged.

## [1.0.8]

**New**
- **Hide Interface** — a new button in the top menu (also the [7] key) hides all SALVO visuals while the mod keeps working.
- **Supply markers** — when you are out of ordnance (or only the gun is left), allied supply vehicles are marked with an icon (green with remaining ammo %, amber for fuel).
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

## [1.0.7]

Map-overlay stutter fix, glide-bomb cliff clearance, 8-slot nose-focus target markers, and MFD layout polish.

### Fixed
- **Eliminated `DynamicMap` canvas stutters (`WsoMapOverlay.cs`):** removed per-tick `SetAsLastSibling()` hierarchy churn across pooled resupply map icons, cached the native TMP font once instead of scanning assets per slot, and gated position/layout writes to actual changes.
- **Glide-bomb cliff & ridge clearance (`WsoFireControl.Scoring.cs`):** lowered trajectory clearance target endpoint from `+120 m` to `+10 m`, removed the synthetic `+420 m` glide loft, added a dedicated terminal 15% cliff check into `target + 6 m`, and stopped blindly releasing when the per-tick raycast budget is hit.
- **MFD layout fixes (`WsoMfdTabSettings.cs`, `WsoMfdTabOrdnance.cs`, `WsoMfdTabRadar.cs`):** fixed `UiScaleCard` right-column width math, widened Ordnance weapon titles and the Salvo Reset pill for Russian labels, and raised sub-11px radar range-ring labels for crisp 1080p readability.

### Added
- **8-slot Nose-Focus Target Square (`WsoFireControl.cs`, `WsoHudWorldMarkers.cs`):** looking or flying toward a distant observed enemy displays a compact 8-slot corner/edge bracket showing live WSO status (`SEEN / NEXT / RDY`), hold reason (`FAR / TURN / ROCK / DOCT / NO AMMO / ARMOR`), selected weapon, EW jam status, and distance — using only active cues.
- **2-page MFD Icon Legend (`WsoMfdOverlays.cs`):** added a visual 8-slot target square diagram page explaining every corner/side slot and hold code in EN + RU (including Plain/Simple labels).

## [1.0.6]

Documentation updates.

### Changed
- **Documentation alignment:** updated `README.md` to document the `<mod folder>/data/` storage path accurately.

## [1.0.5]

Self-contained local storage inside the mod's own folder.

### Changed
- **Mod-local data directory (`SalvoPlugin.GetModDataDir`):** moved default local storage for `WsoAdaptiveLearner`, `WsoFlightRecorder`, `WsoPilotStats`, and `WsoTelemetry` into `<mod folder>/data/` (next to `SALVO.dll`, with fallback to `BepInEx/plugins/SALVO/data/`) instead of writing outside the mod folder.

## [1.0.4]

Helicopter IR-defense fix and cleaner allied resupply visibility in 3D, on the corner minimap, and on the maximized 2D map.

### Fixed
- **No IR auto-throttle on helicopters & rotorcraft (`WsoDefense.cs`):** automatically detects rotorcraft (`RotorShaft` component + Chicane/Ibis/Tarantula fallback, cached per aircraft) and disables both automatic IR throttle cut and the `THR 0 · IR` HUD cue so collective/lift is never dropped during an IR alert. Auto-flares continue working normally.

### Changed
- **Compact above-unit allied resupply badges (`WsoCombatHud.cs`, `WsoHudWorldMarkers.cs`):** replaced full target-selection brackets around low-ammo allies with clean borderless icon + `%` tags positioned above each unit (`+24 px`) with `28 px` cluster deduplication so dense formations stay readable.
- **Minimap & 2D map resupply icons (`WsoMapOverlay.cs`, `SalvoPlugin.cs`):** added native `DynamicMap.i.infoLayer` resupply icons above low-ammo allies on both the corner minimap (compact icon, `14 px` dedup) and the maximized 2D map (icon + `%` / `AMMO` label, `22 px` dedup). Works independently of AA range rings whenever `ShowResupplyMarkers` is enabled.

## [1.0.3]

Full fair-play audit hardening across EW, fire control, gun targeting, MP-client passive mode, and the local MFD companion server.

### Fixed
- **Strict sensor-only missile threat cache (`WsoEnergyEW.cs`):** replaced the `UnitRegistry.allUnits` enemy-missile scan in `RefreshThreatMissileCache` with strictly observed sources (`ac.GetMissileWarningSystem().knownMissiles` + `hq.trackingDatabase` with `ti.Observed()`), and immediately clears `_selectedLaserTarget` when no longer tracked by HQ or MWS.
- **Zero stale-track auto-fire (`WsoFireControl.Scoring.cs`):** `CanEngageStaleTrack` now strictly returns `false` so weapons never auto-fire on unobserved tracks using live coordinates.
- **No hidden enemy ammo inspection (`WsoFireControl.Scoring.cs`):** removed enemy `weaponStations`/`Ammo` polling in `RefreshEmptyEnemyTracking`.
- **Gun targeting strictly live-tracked (`WsoFireControl.Gun.cs`):** removed the `!(t is Missile)` bypass so gun target selection requires `cand.LiveTracked` for all targets including missiles.
- **Local-only CORS & Origin gate (`WsoMfdCompanionServer.cs`):** replaced `Access-Control-Allow-Origin: *` with `http://127.0.0.1:7842` and added a `403 Forbidden` gate rejecting any non-local `Origin` header before dispatching requests.
- **Strict MP-client passive guards (`WsoAdaptiveLearner.cs`, `SalvoPlugin.cs`):** moved `PollAirbaseAndNukeEvents()` and `SaveIfDirty()` behind the `!enabled || localAc == null || localAc.IsClientOnly` guard, guarded `ZONE_SET`/`ZONE_CLEAR` recorder events against MP clients, and cleared `SpottedEnemies` on mission changes and MP-client transitions.

## [1.0.2]

Fair-play tracking compliance, resupply marker accuracy, and dense-battle marker decluttering.

### Fixed
- **Strict faction-tracked combat heat zones (fair-play fix):** `WsoMapOverlay.ScanHeat` now reads enemy missiles exclusively from `hq.trackingDatabase` with `ti.Observed()` and anchors to the tracked missile itself (removed the `UnitRegistry.allUnits` enemy-missile scan so undetected missiles are never revealed on the map, including on MP clients). Added matching `ti.Observed()` / `IsTargetBeingTracked` guards in `ScanEnemyAA`, `WsoFireControl.Scoring`, `WsoAdvisor`, and `WsoAdaptiveLearner`.
- **No more fake `0%` ammo resupply markers:** `WsoResupply` now filters strictly to truly rearmable consumable weapon stations (`!energy`, `rearmGround`/`rearmShip`, `Rearmable == true`) instead of counting energy/laser/EW stations with `FullAmmo = 1, Ammo = 0`. On MP clients, uses only the replicated `RearmMissionController.UnitsNeedingRearm` list and shows a clean `AMMO` / `БК` label without fabricated `0%` figures.
- **No missiles wasted on ejected pilots or own ordnance:** filtered `PilotDismounted` and own/allied missiles out of fire-control target candidates.

### Changed
- **5-tier dense-marker decluttering & `+N` overflow badge:** prioritizes incoming threats (`Tier 0`, staggered vertically when colliding) > active locks/Laser PD (`Tier 1`, max 8) > EW jam links (`Tier 2`, max 3) > resupply (`Tier 3`, auto-hidden during incoming threats) > observed mini-dots (`Tier 4`, spatially deduplicated). In dense 36 px clusters, secondary brackets collapse cleanly to icon-only, and overflowing sectors show a compact zero-GC `+N` badge.

## [1.0.1]

Kill-Feed visual & clarity update based on player feedback.

### Changed
- **Compact, centered Kill-Feed:** shifted right of the minimap edge, scaled cleanly (`22px` rows), and vertically centered along one line.
- **Right-facing transparent weapon silhouettes:** replaced the `->` text arrow with the exact weapon's clean transparent silhouette (mirrored right, bright white contrast; rare modded weapons without an icon fall back cleanly to their short code).
- **Native icons, two-way kills, upsets & nuke/base events:** switched attacker and target icons to Nuclear Option's built-in unit icons, added destroyed **missile** intercepts (Laser PD, AAM, Gun), two-way player events (including when a bot/SAM shoots down a player), **gold/violet underdog bot upsets** (`David vs Goliath`), and collapsed **nuclear strikes / destroyed airbases** into a single summary row instead of blast spam. Regular bot-vs-bot kills stay in the vanilla feed.
- **Vanilla game feed toggle (`4. SETTINGS`):** added `GAME FEED: ON/OFF` to cleanly hide Nuclear Option's built-in kill-feed lines without touching chat or mission objectives.
- **Brighter neon world markers & cluster-safe layout:** boosted all `World*` marker hues (vivid orange `#FFB81A`), fixed SDF reticle glow, and moved marker tags to a 6-slot 2D right-side layout that clears vanilla top/bottom text and collapses dense 5–10 target clusters cleanly.
- **IR Auto-Throttle fix:** properly handles `PlayerSettings.throttleUseNegative` (`-1..+1` scale) and enforces the cut in `FixedUpdate()` so throttle truly drops to `0%` and restores cleanly afterward.
- **Honest Assist & Splash-Weapon Attribution:** resolves the true top-damage killer so enemy kills finished by an allied bot after you damaged them appear as soft-cyan `ASSIST` / `АССИСТ` rows (never falsely credited as `GUN` or inflating kills/Combat Streak), while bomb and missile splash kills resolve to the actual detonated weapon silhouette.
- **Persistent `ARMED` & Upgrade-Safe Settings:** remembers your manual `ARMED / SAFE` (`[2]`) state across sorties and restarts (still safely locked `< 4 m` AGL on the ground and passive on MP clients), reinforces IR auto-throttle in `LateUpdate()` against accidental throttle nudges, and flushes `Config.Save()` cleanly without resetting existing settings or tutorial completion on mod updates.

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
- **Flight Recorder & Offline CSV Telemetry:** local 4 Hz state/decision trace (saved inside `<mod folder>/data/flight_recorder.csv`) and vanilla-rule outcome telemetry (`combat_telemetry.csv`) with non-destructive rotation and `FORCE TEL` override.
- **Post-Death Cleanup Guard:** fixed a null-aircraft dereference in `WsoCombatHud.UpdateVisuals` so world markers and overlays clear reliably when the player aircraft is destroyed.
- **Multiplayer Client Passive Mode:** MP clients automatically run read-only (no auto-fire, auto-flares, Laser PD, jamming pods, or battery drain) while keeping the notch cue and MFD viewable.
- **Input-Focus Hotkey Safety:** mod hotkeys yield cleanly when typing in chat or text inputs.
