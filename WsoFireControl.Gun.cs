using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    public sealed partial class WsoFireControl
    {
        // Manual station hysteresis: a pilot picking a missile/bomb station by hand is not
        // force-switched back to the gun during close intercepts for 6 seconds (unless Winchester).
        private int _lastAutoSelectedStation = -1;
        private int _prevObservedStation = -1;
        private float _manualStationHoldUntil;

        private static bool StationHasAmmo(WeaponStation ws)
        {
            if (ws == null) return false;
            try { ws.AccountAmmo(); } catch { }
            try { if (ws.GetAmmoTotal() > 0) return true; } catch { }
            return ws.Ammo > 0;
        }

        // Delegated to WsoGunFallback.
        internal static float ComputeGunTargetScore(TargetCategory cat, float value, float aimCos, float dist, float gunRangeM)
            => WsoGunFallback.ComputeGunTargetScore(cat, value, aimCos, dist, gunRangeM);

        internal static bool HasGunComponent(WeaponStation ws)
        {
            if (ws == null || ws.Weapons == null) return false;
            for (int i = 0; i < ws.Weapons.Count; i++)
                if (ws.Weapons[i] is Gun) return true;
            return false;
        }

        internal static bool IsGunStation(WeaponStation ws)
        {
            if (ws == null || ws.WeaponInfo == null) return false;
            var info = ws.WeaponInfo;
            if (info.jammer || info.energy) return false;
            return info.gun || HasGunComponent(ws);
        }

        internal static int GetStationGunAmmo(WeaponStation ws)
        {
            if (ws == null) return 0;
            try { ws.AccountAmmo(); } catch { }
            int best = ws.Ammo;
            try
            {
                int total = ws.GetAmmoTotal();
                if (total > best) best = total;
            }
            catch { }
            if (ws.Weapons != null)
            {
                int gunSum = 0;
                for (int i = 0; i < ws.Weapons.Count; i++)
                {
                    if (ws.Weapons[i] is Gun g)
                    {
                        int cur = 0;
                        try { cur = g.GetCurrentAmmo(); } catch { }
                        if (cur <= 0) { try { cur = g.GetAmmoTotal(); } catch { } }
                        if (cur <= 0) { try { cur = g.GetAmmoLoaded(); } catch { } }
                        if (cur > 0) gunSum += cur;
                    }
                }
                if (gunSum > best) best = gunSum;
            }
            return best;
        }

        private static int CountUsableGunAmmo(Aircraft ac)
        {
            if (ac == null || ac.weaponStations == null) return 0;
            int n = 0;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (!IsGunStation(ws)) continue;
                int a = GetStationGunAmmo(ws);
                if (a > 0) n += a;
            }
            return n;
        }

        private static WeaponStation FindBestGunStation(Aircraft ac)
        {
            if (ac == null || ac.weaponStations == null) return null;
            WeaponStation best = null;
            int bestAmmo = 0;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (!IsGunStation(ws)) continue;
                int a = GetStationGunAmmo(ws);
                if (a <= 0) continue;
                if (best == null || a > bestAmmo)
                {
                    best = ws;
                    bestAmmo = a;
                }
            }
            return best;
        }

        // Delegated to WsoGunFallback.
        private static WeaponStation FindGunStationFor(Aircraft ac, Unit target)
            => WsoGunFallback.FindGunStationFor(ac, target);

        private static bool IsGunTargetSelectedInGameUi(Unit target)
        {
            if (target == null) return false;
            try { return CombatHUD.i != null && CombatHUD.i.IsTargetSelected(target); }
            catch { return false; }
        }

        private static void SelectGunTargetInGameUi(Unit target)
        {
            if (target == null) return;
            try
            {
                if (CombatHUD.i != null && !CombatHUD.i.IsTargetSelected(target))
                    CombatHUD.i.SelectUnit(target);
            }
            catch { }
        }

        private static void DeselectGunTargetInGameUi(Unit target)
        {
            if (target == null) return;
            try
            {
                if (CombatHUD.i != null && CombatHUD.i.IsTargetSelected(target))
                    CombatHUD.i.DeSelectUnit(target);
            }
            catch { }
        }

        private void CleanupTargetListEntries(Aircraft ac)
        {
            if (ac == null || ac.weaponManager == null) return;
            if (_gunTargetAdded && _heldGunTarget != null)
            {
                try { ac.weaponManager.RemoveTargetList(_heldGunTarget); } catch { }
                DeselectGunTargetInGameUi(_heldGunTarget);
            }
            foreach (var kv in _laserLocks)
            {
                var e = kv.Value;
                if (e.AddedToTargetList && e.Target != null)
                {
                    try { ac.weaponManager.RemoveTargetList(e.Target); } catch { }
                }
            }
        }

        private void ClearGunHold(Aircraft ac)
        {
            if (_gunTargetAdded && _heldGunTarget != null)
            {
                if (ac != null && ac.weaponManager != null)
                {
                    try { ac.weaponManager.RemoveTargetList(_heldGunTarget); } catch { }
                }
                try
                {
                    if (CombatHUD.i != null && CombatHUD.i.IsTargetSelected(_heldGunTarget))
                        CombatHUD.i.DeSelectUnit(_heldGunTarget);
                }
                catch { }
            }
            _heldGunTarget = null;
            _gunUiSelectedTarget = null;
            _gunTargetAdded = false;
            _gunHoldInList = false;
            _gunHoldOutOfFrontSince = 0f;
        }

        // Called while the WSO is SAFE: nothing may keep the WINCHESTER badge, gun brackets or
        // planned-intent markers alive when fire control is not running.
        public void ClearSafeState(Aircraft ac)
        {
            ClearGunHold(ac);
            if (LastWeapon == _gunWeaponInfo) LastWeapon = null;
            _gunStation = null;
            _gunWeaponInfo = null;
            _gunUiSelectedTarget = null;
            _lastAutoSelectedStation = -1;
            _prevObservedStation = -1;
            _manualStationHoldUntil = 0f;
            IsWinchester = false;
            GunFallbackActive = false;
            GunAmmoCount = 0;
            FlightCue = "";
            FlightCueLevel = 0;
            FlightCueNearCursor = false;
            LastStatus = "";
            PlannedIntent = default;
            ActiveIntentIcon = WsoIntentIcon.None;
            NoseFocus = default;
            _spottedEnemies.Clear();
            if (_activeEngagements.Count > 0) _activeEngagements.Clear();
        }

        // Our own target-list cleanup (laser lock release/prune) must not look like the pilot
        // manually deselecting the held gun target (which would trigger a 30 s deselect ban).
        private void NoteTargetListRemoved(Unit target)
        {
            if (target != null && ReferenceEquals(_heldGunTarget, target))
            {
                _gunHoldInList = false;
                _gunTargetAdded = false;
            }
        }

        private void ClearGunFallback(Aircraft ac)
        {
            ClearGunHold(ac);
            if (LastWeapon == _gunWeaponInfo) LastWeapon = null;
            _gunStation = null;
            _gunWeaponInfo = null;
            GunFallbackActive = false;
        }

        // Winchester fallback: auto-switch the player to the gun station once, then keep the
        // most dangerous enemy ahead selected until it is destroyed (skipping targets that
        // already have one of our missiles inbound).
        private Unit _gunArmorBlockedTarget;
        private float _gunArmorBlockedDist = float.MaxValue;
        public bool GunArmorBlocked => _gunArmorBlockedTarget != null && !_gunArmorBlockedTarget.disabled;

        private void UpdateWinchesterGunFallback(Aircraft ac, bool ru, int gunAmmo)
        {
            _gunArmorBlockedTarget = null;
            _gunArmorBlockedDist = float.MaxValue;
            if (ac == null || ac.disabled) return;

            if (_heldGunTarget != null && (_heldGunTarget.disabled || _heldGunTarget.NetworkHQ == ac.NetworkHQ))
                ClearGunHold(ac);

            if (gunAmmo <= 0)
            {
                ClearGunFallback(ac);
                return;
            }

            Vector3 acPos = ac.transform.position;
            Vector3 acFwd = ac.transform.forward;
            float acSpeed = ac.rb != null ? ac.rb.linearVelocity.magnitude : 0f;
            Vector3 acVel = ac.rb != null ? ac.rb.linearVelocity : acFwd * acSpeed;
            Vector3 acVelDir = (ac.rb != null && acSpeed > 25f) ? (acVel / acSpeed) : acFwd;

            WeaponStation gunStation = _gunStation;
            if (gunStation == null || GetStationGunAmmo(gunStation) <= 0 || !gunStation.Ready())
                gunStation = FindBestGunStation(ac);
            WeaponInfo gunInfo = gunStation != null ? gunStation.WeaponInfo : _gunWeaponInfo;
            float gunRange = gunInfo != null && gunInfo.targetRequirements.maxRange > 100f ? gunInfo.targetRequirements.maxRange : 1800f;

            // "What the pilot is looking at": injected via composition root (no HUD coupling).
            Vector3 aimDir = ResolveAimDirection != null ? ResolveAimDirection(ac, acFwd) : acFwd;

            // Keep holding the chosen target until destroyed; only drop it if it ends up
            // clearly behind the aircraft / far out of gun reach for a sustained moment.
            // The aim direction counts as "in front": a target under the crosshair is kept
            // even when it is behind the nose (camera looking back / off-axis).
            if (_heldGunTarget != null)
            {
                Vector3 ht = _heldGunTarget.transform.position - acPos;
                float hd = ht.magnitude;
                float hcos = hd > 1f
                    ? (IsWinchester
                        ? Mathf.Max(Vector3.Dot(ht / hd, acFwd), Vector3.Dot(ht / hd, acVelDir) * 0.92f)
                        : Mathf.Max(Vector3.Dot(ht / hd, acFwd), Vector3.Dot(ht / hd, aimDir)))
                    : 0f;
                bool heldUnreachable = false;
                if (_heldGunTarget is Missile || _heldGunTarget is Aircraft)
                {
                    Vector3 hVelTgt = _heldGunTarget.rb != null ? _heldGunTarget.rb.linearVelocity : Vector3.zero;
                    heldUnreachable = !WsoGunFallback.CanCatchWithGun(acPos, acVel, acSpeed, _heldGunTarget.transform.position, hVelTgt, gunRange);
                }
                if (hcos < -0.15f || hd > Mathf.Max(12000f, gunRange * 1.35f) || heldUnreachable)
                {
                    if (_gunHoldOutOfFrontSince <= 0f) _gunHoldOutOfFrontSince = Time.time;
                    else if (Time.time - _gunHoldOutOfFrontSince > 1.5f) ClearGunHold(ac);
                }
                else
                {
                    _gunHoldOutOfFrontSince = 0f;
                }
            }

            // Player manually removed the held target from the game target list: respect that
            // choice (do not fight the pilot) and skip that target for a while.
            if (_heldGunTarget != null && _gunHoldInList && ac.weaponManager != null &&
                !ac.weaponManager.CheckIsTarget(_heldGunTarget) &&
                !IsGunTargetSelectedInGameUi(_heldGunTarget))
            {
                _gunDeselectedId = _heldGunTarget.persistentID;
                _gunDeselectedUntil = Time.time + 30f;
                ClearGunHold(ac);
            }

            WeaponStation curStation = ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            bool gunStationActive = IsGunStation(curStation);

            // Re-scan periodically (not only when nothing is held): a far SAM must not lock the
            // gun out of the close target the pilot is actually flying at.
            WeaponStation bestStation = null;
            if (_heldGunTarget == null || Time.time >= _nextGunRescan)
            {
                _nextGunRescan = Time.time + 0.45f;
                Unit best = null;
                float bestScore = float.MinValue;
                float bestAimCos = 0f;
                float bestDist = 0f;
                float bestGunRange = gunRange;
                _gunScanNoGun = _gunScanRange = _gunScanAngle = _gunScanLos = _gunScanInbound = 0;
                for (int ci = 0; ci < _candidates.Count; ci++)
                {
                    var cand = _candidates[ci];
                    Unit t = cand.Unit;
                    if (t == null || t.disabled) continue;
                    // Anti-cheat guard: never lock gun onto enemies not currently observed by sensors.
                    if (!cand.LiveTracked) continue;
                    if (t is Missile gm)
                    {
                        if (gm.MissedTarget()) continue;
                        float mSpd = gm.rb != null ? gm.rb.linearVelocity.magnitude : 0f;
                        // Only subsonic/transonic cruise missiles are catchable with a gun; skip Mach 3+ SAMs/AAMs.
                        if (mSpd >= 420f) continue;
                    }
                    if (t.NetworkHQ == null || t.NetworkHQ == ac.NetworkHQ) continue;
                    if (t.persistentID == _gunDeselectedId && Time.time < _gunDeselectedUntil) continue;
                    // A target that already has our missile inbound is still marked (the pilot may be
                    // diving at it with the gun); it only loses priority to an unengaged target.
                    bool hasInbound = GetPlayerInboundCount(t.persistentID) > 0;
                    if (hasInbound) _gunScanInbound++;
                    // Only targets some available gun station can actually penetrate (MC-260:
                    // the 30mm rotary cannot hurt an MBT, the 127mm railgun can).
                    WeaponStation candGun = FindGunStationFor(ac, t);
                    if (candGun == null)
                    {
                        _gunScanNoGun++;
                        Vector3 bTo = t.transform.position - acPos;
                        float bDist = bTo.magnitude;
                        float bRange = gunRange > 100f ? gunRange : 1800f;
                        if (bDist >= 60f && bDist <= bRange * 1.4f && Vector3.Dot(bTo / bDist, acFwd) >= 0.72f && bDist < _gunArmorBlockedDist)
                        {
                            bool bLos = true;
                            try { bLos = ac.LineOfSight(t.transform.position, bDist); } catch { }
                            if (bLos)
                            {
                                _gunArmorBlockedDist = bDist;
                                _gunArmorBlockedTarget = t;
                            }
                        }
                        continue;
                    }
                    WeaponInfo candGunInfo = candGun.WeaponInfo;
                    float candGunRange = candGunInfo != null && candGunInfo.targetRequirements.maxRange > 100f ? candGunInfo.targetRequirements.maxRange : 1800f;
                    Vector3 to = t.transform.position - acPos;
                    float dist = to.magnitude;
                    // Dive-in window: at least 7 km so the marker appears early in a dive, and up
                    // to 1.25x the real gun reach for long-range guns (MC-260 railgun 20 km -> 25 km).
                    // With missiles still on board the cue is tight: only a target the nose is
                    // actually diving at (a few gun ranges), never a far SAM.
                    float maxScanDist = GunCueMaxDist(IsWinchester, candGunRange);
                    if (dist < 60f || dist > maxScanDist) { _gunScanRange++; continue; }
                    if (t is Missile || t is Aircraft)
                    {
                        Vector3 tgtVel = t.rb != null ? t.rb.linearVelocity : Vector3.zero;
                        if (!WsoGunFallback.CanCatchWithGun(acPos, acVel, acSpeed, t.transform.position, tgtVel, candGunRange))
                        { _gunScanRange++; continue; }
                    }
                    Vector3 dir = dist > 1f ? (to / dist) : acFwd;
                    float noseCos = dist > 1f ? Vector3.Dot(dir, acFwd) : 1f;
                    float velCos = dist > 1f ? Vector3.Dot(dir, acVelDir) : 1f;
                    // Winchester: follow the aircraft nose/flight line directly so a stray off-angle
                    // mouse cursor cannot steal the gun target; with missiles on board blend aimDir.
                    float aimCos = IsWinchester
                        ? Mathf.Max(noseCos, velCos * 0.92f)
                        : Mathf.Max(Mathf.Max(noseCos, velCos), Vector3.Dot(dir, aimDir));
                    if (aimCos < 0.35f) { _gunScanAngle++; continue; }
                    // Stale HQ stamps do not matter for the gun: the unit object is live and real
                    // LOS, range and cone are checked here.
                    bool losOk = true;
                    try { losOk = ac.LineOfSight(t.transform.position, dist); } catch { }
                    if (!losOk) { _gunScanLos++; continue; }

                    float score = ComputeGunTargetScore(cand.Category, t.definition != null ? t.definition.value : 0f, aimCos, dist, candGunRange);
                    if (!cand.LiveTracked) score *= 0.85f;
                    score = ApplyGunInboundPenalty(score, hasInbound);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = t;
                        bestStation = candGun;
                        bestAimCos = aimCos;
                        bestDist = dist;
                        bestGunRange = candGunRange;
                    }
                }

                if (best != null && best != _heldGunTarget)
                {
                    bool take = _heldGunTarget == null;
                    if (!take)
                    {
                        // Switch when the new target is clearly better, or sooner when the pilot is
                        // diving straight at a target inside gun range (a far held SAM must not
                        // keep the gun busy while a close enemy fills the crosshair).
                        Vector3 ht = _heldGunTarget.transform.position - acPos;
                        float hd = ht.magnitude;
                        float hdot = hd > 1f ? Vector3.Dot(ht / hd, acFwd) : 0f;
                        float hvel = hd > 1f ? Vector3.Dot(ht / hd, acVelDir) : 0f;
                        float haim = hd > 1f ? Vector3.Dot(ht / hd, aimDir) : 0f;
                        float hAimCos = IsWinchester ? Mathf.Max(hdot, hvel * 0.92f) : Mathf.Max(hdot, Mathf.Max(hvel, haim));
                        WeaponStation heldGun = FindGunStationFor(ac, _heldGunTarget);
                        if (heldGun == null)
                        {
                            ClearGunHold(ac);
                            take = true;
                        }
                        else
                        {
                            WeaponInfo heldGunInfo = heldGun.WeaponInfo;
                            float heldGunRange = heldGunInfo != null && heldGunInfo.targetRequirements.maxRange > 100f ? heldGunInfo.targetRequirements.maxRange : gunRange;
                            float heldScore = ComputeGunTargetScore(
                                GetTargetCategory(_heldGunTarget),
                                _heldGunTarget.definition != null ? _heldGunTarget.definition.value : 0f,
                                hAimCos, hd, heldGunRange);
                            heldScore = ApplyGunInboundPenalty(heldScore, GetPlayerInboundCount(_heldGunTarget.persistentID) > 0);
                            bool pilotDiving = bestDist <= bestGunRange || (bestAimCos >= 0.85f && bestDist <= bestGunRange * 1.25f);
                            if (bestScore > heldScore * (pilotDiving ? 1.08f : 1.25f)) take = true;
                        }
                    }
                    if (take)
                    {
                        ClearGunHold(ac);
                        _heldGunTarget = best;
                        _gunTargetAdded = false;
                        _gunHoldInList = false;
                        // Add the newly selected gun target to the game list right away and select
                        // it in the native CombatHUD. With missiles on board the physical selection
                        // only happens on a gun station (never fight missile targeting).
                        if (ac.weaponManager != null && _laserLocks.Count == 0)
                        {
                            try
                            {
                                bool added = false;
                                if (!ac.weaponManager.CheckIsTarget(_heldGunTarget))
                                {
                                    ac.weaponManager.AddTargetList(_heldGunTarget);
                                    added = true;
                                }
                                _gunTargetAdded = added;
                                _gunHoldInList = true;
                            }
                            catch { }
                        }
                        if ((IsWinchester || (_laserLocks.Count == 0 && gunStationActive)) &&
                            !ReferenceEquals(_gunUiSelectedTarget, _heldGunTarget))
                        {
                            SelectGunTargetInGameUi(_heldGunTarget);
                            _gunUiSelectedTarget = _heldGunTarget;
                        }
                        bool lowValue = IsLowValueTarget(best, GetTargetCategory(best));
                        SalvoPlugin.Logger.LogInfo("[SALVO] winchester gun target held: " + (best.unitName ?? "?") + (lowValue ? " (ignore)" : ""));
                    }
                }
            }

            // With missiles on board the marker is the whole point: do not edit the game target
            // list while a missile/laser plan is using it.
            if (_heldGunTarget != null && IsWinchester)
            {
                bool alreadyInList = ac.weaponManager != null && ac.weaponManager.CheckIsTarget(_heldGunTarget);
                if (alreadyInList) _gunHoldInList = true;
                else if (!_gunHoldInList && _laserLocks.Count == 0 && ac.weaponManager != null)
                {
                    try
                    {
                        ac.weaponManager.AddTargetList(_heldGunTarget);
                        _gunTargetAdded = true;
                        _gunHoldInList = true;
                    }
                    catch { }
                }
            }

            // Keep the native CombatHUD selection aligned with the held gun target: always at
            // winchester; with missiles on board only while the pilot is on a gun station.
            // Only pushed when the held target changes (SelectUnit every tick was needless).
            if (_heldGunTarget != null && (IsWinchester || (_laserLocks.Count == 0 && gunStationActive)) &&
                !ReferenceEquals(_gunUiSelectedTarget, _heldGunTarget))
            {
                SelectGunTargetInGameUi(_heldGunTarget);
                _gunUiSelectedTarget = _heldGunTarget;
            }

            // Keep the active station on a gun that can actually engage the held target: switch
            // once on entry, again when the current gun runs dry, and when the target needs the
            // stronger gun (MC-260 rotary -> railgun vs MBT). Never fights a manual switch while
            // the chosen gun still fits. The scan's best station is only used when its target was
            // actually taken: otherwise a far better-scoring helicopter would keep re-selecting
            // the rotary gun while the held MBT needs the railgun.
            WeaponStation desiredGun = _heldGunTarget != null ? FindGunStationFor(ac, _heldGunTarget) : bestStation;
            if (desiredGun == null) desiredGun = bestStation;
            if (desiredGun == null) desiredGun = gunStation;
            // Auto-switch to the best gun station:
            // - Always at Winchester (no missiles left)
            // - Whenever WSO has highlighted a close nose-line gun target (ground vehicle, ship,
            //   aircraft, or missile) inside gun range and the pilot's current weapon station
            //   cannot engage that target (e.g. holding an AAM while diving on a tank/truck).
            bool closeGunIntercept = false;
            if (!IsWinchester && _heldGunTarget != null && _laserLocks.Count == 0 && desiredGun != null)
            {
                Vector3 toHeld = _heldGunTarget.transform.position - acPos;
                float heldDist = toHeld.magnitude;
                float heldCos = heldDist > 1f ? Vector3.Dot(toHeld / heldDist, acFwd) : 0f;
                float dRange = desiredGun.WeaponInfo != null && desiredGun.WeaponInfo.targetRequirements.maxRange > 100f
                    ? desiredGun.WeaponInfo.targetRequirements.maxRange : gunRange;
                var activeWs = ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
                bool activeCanHitHeld = activeWs != null && activeWs.WeaponInfo != null &&
                    !activeWs.WeaponInfo.gun && StationHasAmmo(activeWs) &&
                    CanWeaponTargetUnit(activeWs.WeaponInfo, GetWeaponMeta(activeWs.WeaponInfo), _heldGunTarget) &&
                    CanPenetrateArmor(activeWs.WeaponInfo, _heldGunTarget);
                bool queuedForHeld = false;
                for (int qi = 0; qi < _shotQueue.Count; qi++)
                    if (_shotQueue[qi].Target == _heldGunTarget) { queuedForHeld = true; break; }
                if (!queuedForHeld && !activeCanHitHeld && heldDist <= dRange * 1.25f && heldCos >= 0.76f)
                    closeGunIntercept = true;
            }

            // Detect a deliberate pilot station change (edge-triggered) away from what WSO last auto-selected.
            var cur = ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
            int curNum = cur != null ? cur.Number : -1;
            if (!IsWinchester && cur != null && _lastAutoSelectedStation >= 0 &&
                _prevObservedStation >= 0 && curNum != _prevObservedStation &&
                curNum != _lastAutoSelectedStation && StationHasAmmo(cur))
                _manualStationHoldUntil = Time.time + 6.0f;
            _prevObservedStation = curNum;
            bool manualStationHold = !IsWinchester && Time.time < _manualStationHoldUntil;

            if ((IsWinchester || (closeGunIntercept && !manualStationHold)) && desiredGun != null)
            {
                // Compare against the REAL current station: a cached _gunStation equal to desiredGun
                // (e.g. from earlier in the sortie) must not prevent re-selecting the gun after the
                // pilot switched to a bomb/missile station.
                // Keep the cached station/weapon current even when already active (the cache is
                // read by the HUD/gun logic between switches).
                _gunStation = desiredGun;
                _gunWeaponInfo = desiredGun.WeaponInfo;
                _lastAutoSelectedStation = desiredGun.Number;
                _prevObservedStation = desiredGun.Number;
                _manualStationHoldUntil = 0f;
                if (cur == null || cur.Number != desiredGun.Number)
                {
                    try
                    {
                        ac.SetActiveStation(desiredGun.Number);
                        try { if (CombatHUD.i != null) CombatHUD.i.ShowWeaponStation(desiredGun); } catch { }
                        if (_heldGunTarget != null && !ReferenceEquals(_gunUiSelectedTarget, _heldGunTarget))
                        {
                            SelectGunTargetInGameUi(_heldGunTarget);
                            _gunUiSelectedTarget = _heldGunTarget;
                        }
                        SalvoPlugin.Logger.LogInfo("[SALVO] gun auto-switch -> station " + desiredGun.Number + " " + (desiredGun.WeaponInfo != null ? desiredGun.WeaponInfo.weaponName : "?"));
                    }
                    catch (Exception e)
                    {
                        SalvoPlugin.Logger.LogWarning("[SALVO] gun station auto-switch failed: " + e.Message);
                    }
                }
            }

            GunFallbackActive = gunAmmo > 0 && (_heldGunTarget != null || IsWinchester);
        }

        private bool IsUnitObserved(Unit u)
        {
            if (u == null || u.disabled) return false;
            if (u is Missile) return true;
            for (int i = 0; i < _candidates.Count; i++)
            {
                if (_candidates[i].Unit == u)
                    return _candidates[i].LiveTracked || _candidates[i].TrackAge <= 3.5f;
            }
            return false;
        }

        // Keeps gun lead selection alive while flying a critically damaged (disabled) airframe
        // as long as the pilot still has usable gun ammo and an observed enemy in front.
        public void UpdateCrippledGunAssist(Aircraft ac, bool ru)
        {
            if (ac == null) return;
            FactionHQ hq = ac.NetworkHQ;
            if (hq == null || hq.trackingDatabase == null) return;

            int gunAmmo = CountUsableGunAmmo(ac);
            if (gunAmmo <= 0) return;

            Vector3 acPos = ac.transform.position;
            Vector3 acFwd = ac.transform.forward;
            Unit best = null;
            float bestScore = float.MinValue;

            foreach (var kv in hq.trackingDatabase)
            {
                var ti = kv.Value;
                if (ti == null || !ti.Observed()) continue;
                if (!ti.TryGetUnit(out Unit u) || u == null || u.disabled) continue;
                if (u == ac || u.NetworkHQ == null || u.NetworkHQ == hq) continue;
                if (u is Missile gm && gm.MissedTarget()) continue;

                WeaponStation candGun = FindGunStationFor(ac, u);
                if (candGun == null) continue;
                WeaponInfo wi = candGun.WeaponInfo;
                float gunRange = wi != null && wi.targetRequirements.maxRange > 100f ? wi.targetRequirements.maxRange : 1800f;
                Vector3 to = u.transform.position - acPos;
                float dist = to.magnitude;
                if (dist < 40f || dist > gunRange * 1.4f) continue;

                float aimCos = Vector3.Dot(to / dist, acFwd);
                if (aimCos < 0.55f) continue;

                bool losOk = true;
                try { losOk = ac.LineOfSight(u.transform.position, dist); } catch { }
                if (!losOk) continue;

                float score = ComputeGunTargetScore(
                    GetTargetCategory(u),
                    u.definition != null ? u.definition.value : 0f,
                    aimCos,
                    dist,
                    gunRange);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = u;
                }
            }

            if (best != null && best != _heldGunTarget)
            {
                _heldGunTarget = best;
                SelectGunTargetInGameUi(best);
                _gunUiSelectedTarget = best;
            }
        }

        internal static float GunCueMaxDist(bool winchester, float gunRangeM)
            => WsoGunFallback.GunCueMaxDist(winchester, gunRangeM);

        // Delegated to WsoGunFallback.
        internal static float ApplyGunInboundPenalty(float score, bool hasInbound)
            => WsoGunFallback.ApplyGunInboundPenalty(score, hasInbound);
    }
}
