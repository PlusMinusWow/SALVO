using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    public sealed partial class WsoFireControl
    {

        private static bool IsPlayerMissile(Missile mi, Aircraft ac) =>
            mi != null && ac != null && (mi.owner == ac || (!ac.persistentID.NotValid && mi.ownerID == ac.persistentID));

        // Runs at 10 Hz even when SAFE or Winchester so 3D world markers stay live and accurate.
        public void RefreshEngagementsOverlay(Aircraft ac)
        {
            if (ac == null || ac.disabled)
            {
                if (_activeEngagements.Count > 0) _activeEngagements.Clear();
                return;
            }
            if (!ReferenceEquals(_lastOverlayAc, null) && !ReferenceEquals(ac, _lastOverlayAc))
            {
                if (_lastOverlayAc != null)
                    CleanupTargetListEntries(_lastOverlayAc);
                _laserLocks.Clear();
                _recentLaunches.Clear();
                _lastWeaponShortByTarget.Clear();
                _lastReasonByTarget.Clear();
                _engagementTagCache.Clear();
                _releasedLaserUntil.Clear();
                _releasedLaserMissileToTarget.Clear();
                _alivePlayerMissileIds.Clear();
                _laserPendingFailUntil.Clear();
                _irSalvo.Clear();
                _heldGunTarget = null;
                _gunUiSelectedTarget = null;
                _gunTargetAdded = false;
                _gunHoldInList = false;
                _gunStation = null;
                _gunWeaponInfo = null;
                _gunHoldOutOfFrontSince = 0f;
                _nextGunRescan = 0f;
                _gunDeselectedId = default;
                _gunDeselectedUntil = 0f;
                IsWinchester = false;
                GunFallbackActive = false;
                _laserLockUpdates.Clear();
                _salvoUntil = 0f;
                _nextBurstShot = 0f;
                _firedTargetThisTick.Clear();
            }
            _lastOverlayAc = ac;
            float now = Time.unscaledTime;
            if (now < _nextOverlayRefresh) return;
            _nextOverlayRefresh = now + 0.10f;

            // The 0.35 s Think pass already rebuilt the same player-inflight maps: reuse them
            // instead of scanning every unit again at 10 Hz (only scan when they are stale).
            if (Time.time - _inflightBuiltAt >= 0.30f)
            {
                _playerInflightCounts.Clear();
                _playerInflightWeaponShort.Clear();
                _playerInflightIsAam.Clear();
                _playerInflightIsLaser.Clear();
                var all = UnitRegistry.allUnits;
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        var u = all[i];
                        if (u is Missile mi && !mi.disabled && IsPlayerMissile(mi, ac))
                        {
                            if (mi.MissedTarget() || mi.LosingGround()) continue;
                            var tid = mi.targetID;
                            if (tid.NotValid && MissileTargetField != null)
                            {
                                if (MissileTargetField.GetValue(mi) is Unit mt && mt != null)
                                    tid = mt.persistentID;
                            }
                            if (tid.NotValid) continue;
                            _playerInflightCounts.TryGetValue(tid, out int pc);
                            _playerInflightCounts[tid] = pc + 1;

                            if (!_playerInflightWeaponShort.ContainsKey(tid))
                            {
                                WeaponInfo mwi = null;
                                try { mwi = mi.GetWeaponInfo(); } catch { }
                                if (mwi != null)
                                {
                                    _playerInflightWeaponShort[tid] = GetCompactWeaponCode(mwi);
                                    _playerInflightIsAam[tid] = IsAam(mwi);
                                    _playerInflightIsLaser[tid] = mwi.laserGuided;
                                }
                            }
                        }
                    }
                }
                _inflightBuiltAt = Time.time;
            }

            float gameNow = Time.time;
            _pruneBuffer.Clear();
            foreach (var kv in _recentLaunches)
            {
                // Zero-GC reverse prune (no per-tick RemoveAll closure/delegate).
                var lst = kv.Value;
                for (int j = lst.Count - 1; j >= 0; j--)
                    if (lst[j] <= gameNow) lst.RemoveAt(j);
                if (lst.Count == 0) _pruneBuffer.Add(kv.Key);
            }
            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                var key = _pruneBuffer[i];
                _recentLaunches.Remove(key);
                if (!_playerInflightCounts.ContainsKey(key) && !IsReleasedLaserPending(key, gameNow))
                    _lastWeaponShortByTarget.Remove(key);
            }

            _pruneBuffer.Clear();
            foreach (var kv in _releasedLaserUntil)
            {
                bool gone = !UnitRegistry.TryGetUnit(kv.Key, out Unit ru) || ru == null || ru.disabled;
                if (kv.Value <= gameNow || gone) _pruneBuffer.Add(kv.Key);
            }
            for (int i = 0; i < _pruneBuffer.Count; i++) _releasedLaserUntil.Remove(_pruneBuffer[i]);

            _pruneBuffer.Clear();
            foreach (var kv in _laserLocks)
            {
                bool targetGone = kv.Value.Target == null || kv.Value.Target.disabled;
                bool expired = IsLaserLockExpired(kv.Value.HasFired, GetPlayerInboundCount(kv.Key), kv.Value.ExpireTime, gameNow);
                if (targetGone || expired)
                {
                    _pruneBuffer.Add(kv.Key);
                    if (!kv.Value.HasFired && expired && !targetGone)
                        _laserPendingFailUntil[kv.Key] = gameNow + 4.0f;
                }
            }
            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                var lk = _pruneBuffer[i];
                if (_laserLocks.TryGetValue(lk, out var le) && le.AddedToTargetList && ac != null && ac.weaponManager != null && le.Target != null)
                {
                    try { ac.weaponManager.RemoveTargetList(le.Target); } catch { }
                    NoteTargetListRemoved(le.Target);
                }
                _laserLocks.Remove(lk);
            }

            RebuildActiveEngagements(ac);
        }

        private void RebuildActiveEngagements(Aircraft ac)
        {
            _activeEngagements.Clear();
            _engagementSeen.Clear();

            // 1. Active laser-locked targets first (highest urgency).
            foreach (var kv in _laserLocks)
            {
                if (_activeEngagements.Count >= 12) break;
                var entry = kv.Value;
                if (entry.Target == null || entry.Target.disabled) continue;
                if (!_engagementSeen.Add(kv.Key)) continue;
                int inbound = GetPlayerInboundCount(kv.Key);
                if (!_playerInflightWeaponShort.TryGetValue(kv.Key, out string wpnShort) || string.IsNullOrEmpty(wpnShort))
                    _lastWeaponShortByTarget.TryGetValue(kv.Key, out wpnShort);
                _playerInflightIsAam.TryGetValue(kv.Key, out bool isAam);
                PriorityReason lockReason = GetRecentReason(kv.Key);
                _activeEngagements.Add(new EngagedTargetView(entry.Target, inbound, true, GetEngagementTag(kv.Key, wpnShort, inbound), isAam, true, false, lockReason));
            }

            // 1b. Held gun target (Winchester fallback) stays highlighted until destroyed.
            if (_heldGunTarget != null && !_heldGunTarget.disabled && _activeEngagements.Count < 12 &&
                _engagementSeen.Add(_heldGunTarget.persistentID))
            {
                PriorityReason gunReason = GetRecentReason(_heldGunTarget.persistentID);
                _activeEngagements.Add(new EngagedTargetView(_heldGunTarget, 0, false, "GUN", false, false, true, gunReason, ShouldShowIgnoreTag(IsLowValueTarget(_heldGunTarget, GetTargetCategory(_heldGunTarget)), true)));
            }

            // 2. Player-owned inbound missiles & fresh launches ONLY (no ally spam!).
            _sortIdsBuffer.Clear();
            foreach (var kv in _playerInflightCounts)
            {
                if (kv.Value > 0 && !_engagementSeen.Contains(kv.Key))
                    _sortIdsBuffer.Add(kv.Key);
            }
            foreach (var kv in _recentLaunches)
            {
                if (kv.Value.Count > 0 && !_engagementSeen.Contains(kv.Key) && !_playerInflightCounts.ContainsKey(kv.Key))
                    _sortIdsBuffer.Add(kv.Key);
            }
            float relNow = Time.time;
            foreach (var kv in _releasedLaserUntil)
            {
                if (kv.Value > relNow && !_engagementSeen.Contains(kv.Key) &&
                    !_playerInflightCounts.ContainsKey(kv.Key) && !_recentLaunches.ContainsKey(kv.Key))
                    _sortIdsBuffer.Add(kv.Key);
            }

            Vector3 acPos = ac != null ? ac.transform.position : Vector3.zero;

            // Allocation-free insertion sort (List.Sort with a capturing lambda allocated
            // a closure + delegate on every Think). Same priority: inbound count, then range.
            for (int i = 1; i < _sortIdsBuffer.Count; i++)
            {
                PersistentID id = _sortIdsBuffer[i];
                int j = i - 1;
                while (j >= 0 && CompareEngagement(_sortIdsBuffer[j], id, ac, acPos) > 0)
                {
                    _sortIdsBuffer[j + 1] = _sortIdsBuffer[j];
                    j--;
                }
                _sortIdsBuffer[j + 1] = id;
            }

            for (int i = 0; i < _sortIdsBuffer.Count && _activeEngagements.Count < 12; i++)
            {
                var tid = _sortIdsBuffer[i];
                if (!UnitRegistry.TryGetUnit(tid, out Unit u) || u == null || u.disabled) continue;
                int inbound = GetPlayerInboundCount(tid);
                if (inbound <= 0) continue;
                _engagementSeen.Add(tid);
                if (!_playerInflightWeaponShort.TryGetValue(tid, out string wpnShort) || string.IsNullOrEmpty(wpnShort))
                    _lastWeaponShortByTarget.TryGetValue(tid, out wpnShort);
                _playerInflightIsAam.TryGetValue(tid, out bool isAam);
                bool isLaser = (_playerInflightIsLaser.TryGetValue(tid, out bool il) && il) || IsReleasedLaserPending(tid, relNow);
                PriorityReason engReason = GetRecentReason(tid);
                _activeEngagements.Add(new EngagedTargetView(u, inbound, false, GetEngagementTag(tid, wpnShort, inbound), isAam, isLaser, false, engReason));
            }
        }

        private int CompareEngagement(PersistentID a, PersistentID b, Aircraft ac, Vector3 acPos)
        {
            int ca = GetPlayerInboundCount(a);
            int cb = GetPlayerInboundCount(b);
            if (ca != cb) return cb.CompareTo(ca);
            if (ac != null && UnitRegistry.TryGetUnit(a, out Unit ua) && ua != null &&
                UnitRegistry.TryGetUnit(b, out Unit ub) && ub != null)
            {
                float da = (ua.transform.position - acPos).sqrMagnitude;
                float db = (ub.transform.position - acPos).sqrMagnitude;
                return da.CompareTo(db);
            }
            return 0;
        }

        private void RebuildInflightCounts(FactionHQ hq, Aircraft ac)
        {
            _inflightCounts.Clear();
            _playerInflightCounts.Clear();
            _playerLaserMinTti.Clear();
            _playerInflightWeaponShort.Clear();
            _playerInflightIsAam.Clear();
            _playerInflightIsLaser.Clear();
            _alivePlayerMissileIds.Clear();
            var all = UnitRegistry.allUnits;
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    var u = all[i];
                    if (u is Missile mi && !mi.disabled)
                    {
                        bool isMine = IsPlayerMissile(mi, ac);
                        bool isSameHq = hq != null && mi.NetworkHQ == hq;
                        if (!isMine && !isSameHq) continue;
                        if (mi.MissedTarget() || mi.LosingGround()) continue;
                        if (isMine)
                            _alivePlayerMissileIds.Add(mi.persistentID);
                        var tid = mi.targetID;
                        if (tid.NotValid && MissileTargetField != null)
                        {
                            if (MissileTargetField.GetValue(mi) is Unit mt && mt != null)
                                tid = mt.persistentID;
                        }
                        if (tid.NotValid) continue;
                        _inflightCounts.TryGetValue(tid, out int c);
                        _inflightCounts[tid] = c + 1;

                        if (isMine)
                        {
                            _playerInflightCounts.TryGetValue(tid, out int pc);
                            _playerInflightCounts[tid] = pc + 1;

                            WeaponInfo mwi = null;
                            try { mwi = mi.GetWeaponInfo(); } catch { }
                            if (mwi != null && !_playerInflightWeaponShort.ContainsKey(tid))
                            {
                                _playerInflightWeaponShort[tid] = GetCompactWeaponCode(mwi);
                                _playerInflightIsAam[tid] = IsAam(mwi);
                                _playerInflightIsLaser[tid] = mwi.laserGuided;
                            }
                            if (mwi != null && mwi.laserGuided)
                            {
                                if (UnitRegistry.TryGetUnit(tid, out Unit ltgt) && ltgt != null)
                                {
                                    float dist = Vector3.Distance(mi.transform.position, ltgt.transform.position);
                                    float spd = mi.speed;
                                    if (spd < 10f && mi.rb != null) spd = mi.rb.linearVelocity.magnitude;
                                    if (spd < 10f) spd = 10f;
                                    float tti = dist / spd;
                                    if (!_playerLaserMinTti.TryGetValue(tid, out float oldTti) || tti < oldTti)
                                        _playerLaserMinTti[tid] = tti;
                                }
                            }
                        }
                    }
                }
            }

            float now = Time.time;
            _pruneBuffer.Clear();
            foreach (var kv in _recentLaunches)
            {
                // Zero-GC reverse prune (RemoveAll allocated a closure + delegate every tick).
                var lst = kv.Value;
                for (int j = lst.Count - 1; j >= 0; j--)
                    if (lst[j] <= now) lst.RemoveAt(j);
                if (lst.Count == 0) _pruneBuffer.Add(kv.Key);
            }
            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                var key = _pruneBuffer[i];
                _recentLaunches.Remove(key);
                if (!_inflightCounts.ContainsKey(key) && !IsReleasedLaserPending(key, now))
                    _lastWeaponShortByTarget.Remove(key);
            }

            // Keep the released-laser protection alive while the actual missile is still flying
            // (even though the game seeker cleared its targetID after lock loss).
            if (_releasedLaserMissileToTarget.Count > 0)
            {
                _pruneBuffer.Clear();
                _deadLaserTargetsBuffer.Clear();
                foreach (var kv in _releasedLaserMissileToTarget)
                {
                    bool missileAlive = _alivePlayerMissileIds.Contains(kv.Key);
                    bool targetGone = !UnitRegistry.TryGetUnit(kv.Value, out Unit rt) || rt == null || rt.disabled;
                    if (missileAlive && !targetGone)
                    {
                        if (!_releasedLaserUntil.TryGetValue(kv.Value, out float oldUntil) || oldUntil < now + 0.5f)
                            _releasedLaserUntil[kv.Value] = now + 0.5f;
                    }
                    else
                    {
                        _pruneBuffer.Add(kv.Key);
                        if (!targetGone && !_deadLaserTargetsBuffer.Contains(kv.Value))
                            _deadLaserTargetsBuffer.Add(kv.Value);
                    }
                }
                for (int i = 0; i < _pruneBuffer.Count; i++) _releasedLaserMissileToTarget.Remove(_pruneBuffer[i]);
                // A released salvo missile that died (impact/intercept) must not keep the target blocked
                // for the rest of the TTI estimate: shorten the window unless another salvo missile still flies.
                for (int i = 0; i < _deadLaserTargetsBuffer.Count; i++)
                {
                    PersistentID dt = _deadLaserTargetsBuffer[i];
                    bool stillFlying = false;
                    foreach (var mk in _releasedLaserMissileToTarget)
                        if (mk.Value == dt && _alivePlayerMissileIds.Contains(mk.Key)) { stillFlying = true; break; }
                    if (!stillFlying && _releasedLaserUntil.TryGetValue(dt, out float until) && until > now + 0.35f)
                        _releasedLaserUntil[dt] = now + 0.35f;
                }
            }

            _pruneBuffer.Clear();
            foreach (var kv in _releasedLaserUntil)
            {
                bool gone = !UnitRegistry.TryGetUnit(kv.Key, out Unit ru) || ru == null || ru.disabled;
                if (kv.Value <= now || gone) _pruneBuffer.Add(kv.Key);
            }
            for (int i = 0; i < _pruneBuffer.Count; i++) _releasedLaserUntil.Remove(_pruneBuffer[i]);

            // Staggered IR salvo state: drop entries for dead/gone targets and old windows.
            if (_irSalvo.Count > 0)
            {
                _pruneBuffer.Clear();
                foreach (var kv in _irSalvo)
                {
                    bool gone = !UnitRegistry.TryGetUnit(kv.Key, out Unit iu) || iu == null || iu.disabled;
                    if (gone || now - kv.Value.LastFireTime > IrSalvoResetSeconds * 4f) _pruneBuffer.Add(kv.Key);
                }
                for (int i = 0; i < _pruneBuffer.Count; i++) _irSalvo.Remove(_pruneBuffer[i]);
            }
            _inflightBuiltAt = Time.time;
        }

        private int GetIrSalvoFired(PersistentID id)
        {
            if (!_irSalvo.TryGetValue(id, out var st)) return 0;
            if (Time.time - st.LastFireTime > IrSalvoResetSeconds)
            {
                _irSalvo.Remove(id);
                return 0;
            }
            return st.Fired;
        }

        private bool FireAt(Aircraft ac, ShotPlan plan, WsoAdaptiveLearner learner, bool inSalvo, bool logDecisions, bool ru)
        {
            Unit target = plan.Target;
            WeaponStation ws = plan.Station;
            bool needsLaser = plan.NeedsLaser;
            bool addedLaserTarget = false;
            bool addedMpTarget = false;
            bool createdLaserLock = false;
            bool hadPrevLaserLock = false;
            LaserLockEntry prevLaserLock = default;
            bool launched = false;
            try
            {
                if (needsLaser)
                {
                    hadPrevLaserLock = _laserLocks.TryGetValue(target.persistentID, out prevLaserLock);
                    if (hadPrevLaserLock && prevLaserLock.HasFired && prevLaserLock.FiredCount >= plan.MaxSalvo)
                        return false;

                    LaserDesignator laser = null;
                    try { laser = ac.GetLaserDesignator(); } catch { }
                    if (laser == null)
                        return false;
                    if (ac.weaponManager != null && !ac.weaponManager.CheckIsTarget(target))
                    {
                        ac.weaponManager.AddTargetList(target);
                        addedLaserTarget = true;
                    }

                    if (!hadPrevLaserLock)
                    {
                        float tSpd = target.rb != null ? target.rb.linearVelocity.magnitude : 0f;
                        bool isStationary = tSpd < LaserStationarySpeedThreshold;
                        _laserLocks[target.persistentID] = new LaserLockEntry
                        {
                            Target = target,
                            LockStartTime = Time.time,
                            ExpireTime = Time.time + LaserPendingTimeoutSeconds,
                            FireTime = 0f,
                            HasFired = false,
                            FiredCount = 0,
                            IsStationary = isStationary,
                            AddedToTargetList = addedLaserTarget
                        };
                        createdLaserLock = true;
                    }

                    // The game's LaserSeeker acquires its target at launch only when the designator
                    // has actually marked it lased (HQ.IsTargetLased). Wait for the 250 ms designator
                    // tick instead of launching blind at an unmarked target.
                    bool lasedNow = false;
                    try { lasedNow = laser != null && laser.IsLased(target); } catch { }
                    if (!lasedNow)
                    {
                        if (!hadPrevLaserLock)
                            LastStatus = ru ? "ЛАЗЕР · НАВЕДЕНИЕ" : "LASER · LOCK";
                        return false;
                    }
                }

                GlobalPosition aimPt = ac.GlobalPosition() + ac.transform.forward * 50000f;
                if (ac.IsClientOnly)
                {
                    // Match the exact human-player MP path: select active station (syncs CmdSetActiveStation),
                    // select the target in weaponManager.targetList, then let ws.LaunchMount -> MountedMissile.Fire
                    // detach the visual store locally, decrement ammo, and send CmdLaunchMissile to the server.
                    try { ac.SetActiveStation(ws.Number); } catch { }
                    if (!needsLaser && ac.weaponManager != null && !ac.weaponManager.CheckIsTarget(target))
                    {
                        try { ac.weaponManager.AddTargetList(target); addedMpTarget = true; } catch { }
                    }
                }
                if (ws.WeaponInfo != null && (ws.WeaponInfo.gun || ws.WeaponInfo.fireInterval == 0f))
                    ws.Fire(ac, target);
                else
                    ws.LaunchMount(ac, target, aimPt);
                if (addedMpTarget && ac.weaponManager != null)
                {
                    try { ac.weaponManager.RemoveTargetList(target); } catch { }
                }
                launched = true;

                SetRecentReason(target.persistentID, plan.Reason);
                if (needsLaser && _laserLocks.TryGetValue(target.persistentID, out var firedLock))
                {
                    float distNow = Vector3.Distance(ac.transform.position, target.transform.position);
                    float spdNow = ws.WeaponInfo != null && ws.WeaponInfo.maxSpeed > 50f ? ws.WeaponInfo.maxSpeed : 280f;
                    float tSpdNow = target.rb != null ? target.rb.linearVelocity.magnitude : 0f;
                    firedLock.HasFired = true;
                    firedLock.FiredCount = Mathf.Max(1, firedLock.FiredCount + 1);
                    firedLock.AddedToTargetList = firedLock.AddedToTargetList || addedLaserTarget;
                    firedLock.FireTime = Time.time;
                    firedLock.LaunchDist = distNow;
                    firedLock.MissileSpeed = Mathf.Max(spdNow, 50f);
                    firedLock.IsStationary = tSpdNow < LaserStationarySpeedThreshold;
                    firedLock.MissileId = FindPlayerLaserMissileId(ac, target);
                    firedLock.ExpireTime = Time.time + Mathf.Clamp(distNow / Mathf.Max(spdNow, 50f) * 1.15f + 4f, 8f, 45f);
                    _laserLocks[target.persistentID] = firedLock;
                    _laserPendingFailUntil.Remove(target.persistentID);
                }

                ws.AccountAmmo();
                float minCd = plan.IsMassBay ? 0.06f : (inSalvo ? 0.14f : 0.30f);
                float cd = ws.WeaponInfo != null ? Mathf.Max(ws.WeaponInfo.fireInterval, minCd) : minCd;
                _stationCooldown[ws.Number] = Time.time + cd;

                if (!_recentLaunches.TryGetValue(target.persistentID, out var list))
                {
                    list = new List<float>(4);
                    _recentLaunches[target.persistentID] = list;
                }
                // Short spawn-grace window (2.0s SP/host, 5.5s MP client for server-spawn RTT) so newly
                // fired ordnance is counted before entering UnitRegistry, without deadlocking laser locks.
                float spawnGrace = ac.IsClientOnly ? 5.5f : LaunchSpawnGraceSeconds;
                list.Add(Time.time + spawnGrace);

                // Convoy salvo cooldown: stamp ALL convoy members only once the planned salvo completes
                // so multi-bomb / custom [3..3] convoy salvos are not hard-capped to 1 shot.
                if (IsClusterCarrier(ws.WeaponInfo) && _convoyOf.TryGetValue(target.persistentID, out int convoyIdx))
                {
                    int sentForTarget = inSalvo ? ((_firedTargetThisTick.TryGetValue(target.persistentID, out int ftt) ? ftt : 0) + 1) : 1;
                    if (plan.AlreadyInbound + sentForTarget >= plan.MaxSalvo)
                    {
                        var convoy = _convoyClusters[convoyIdx];
                        float chold = (ws.WeaponInfo != null && (ws.WeaponInfo.glideBomb || ws.WeaponInfo.bomb)) ? 28f : 15f;
                        float until = Time.time + chold;
                        if (convoy.Members != null)
                        {
                            for (int mi = 0; mi < convoy.Members.Count; mi++)
                                _convoySalvoUntil[convoy.Members[mi]] = until;
                        }
                        else
                        {
                            _convoySalvoUntil[convoy.Key] = until;
                        }
                    }
                }

                float fireDistKm = Vector3.Distance(ac.transform.position, target.transform.position) / 1000f;
                learner?.RecordPlayerShot(ac, target, ws.WeaponInfo, plan.Category, plan.CorridorLayers, plan.OffBoresightDeg, fireDistKm, plan.IsMassBay);

                LastTarget = target;
                LastWeapon = ws.WeaponInfo;
                var meta = GetWeaponMeta(ws.WeaponInfo);
                // Staggered IR salvo: count the shot so the next one waits for this missile's outcome.
                if (meta.IsIrAam && !(target is Missile))
                {
                    _irSalvo.TryGetValue(target.persistentID, out var ist);
                    if (ist.Planned <= 0) ist.Planned = Mathf.Max(1, plan.IrSalvoBudget);
                    ist.Fired++;
                    ist.LastFireTime = Time.time;
                    _irSalvo[target.persistentID] = ist;
                }
                string distStr = fireDistKm.ToString("0.0", CultureInfo.InvariantCulture);
                string wname = ws.WeaponInfo != null ? meta.ShortName : "?";
                _lastWeaponShortByTarget[target.persistentID] = ws.WeaponInfo != null ? GetCompactWeaponCode(ws.WeaponInfo) : wname;
                string statusPrefix = plan.IsMassBay ? (ru ? "КОВЕР " : "CARPET ") : (inSalvo ? (ru ? "ЗАЛП " : "SALVO ") : "");
                LastStatus = statusPrefix + $"{wname} > {target.unitName}";
                learner?.LogLiveDecision($"{(plan.IsMassBay ? "CARPET" : (inSalvo ? "SALVO" : "FIRE"))} {wname} > {target.unitName} ({distStr}km)");

                // Authentic NATO brevity launch callout.
                string brevEn, brevRu;
                if (meta.IsRadarBvrAam) { brevEn = "FOX 3"; brevRu = "ПУСК В-В"; }
                else if (meta.IsIrAam) { brevEn = "FOX 2"; brevRu = "ПУСК ИК"; }
                else if (meta.IsAntiRadar) { brevEn = "MAGNUM"; brevRu = "ПУСК ПРР"; }
                else if (meta.IsAgm99OrAshm300) { brevEn = "BRUISER"; brevRu = "ПУСК ПКР"; }
                else if (plan.IsMassBay) { brevEn = "CARPET"; brevRu = "КОВРОВЫЙ"; }
                else if (ws.WeaponInfo != null && (ws.WeaponInfo.bomb || ws.WeaponInfo.glideBomb || IsFlaglessDispenser(ws.WeaponInfo))) { brevEn = "PICKLE"; brevRu = "СБРОС"; }
                else { brevEn = "RIFLE"; brevRu = "ЗАЛП"; }
                string subLine = $"{wname} -> {target.unitName} ({distStr} km)";
                string subLineRu = $"{wname} -> {target.unitName} ({distStr} км)";
                WsoUiEvents.Push(CalloutKind.Launch, brevEn, brevRu, subLine, subLineRu);

                if (logDecisions)
                    SalvoPlugin.Logger.LogInfo($"[SALVO] {(inSalvo ? "SALVO " : "")}fire {wname} > {target.unitName} @ {distStr}km off={plan.OffBoresightDeg:0.0}deg ({ws.Ammo}/{ws.FullAmmo} left)");
            }
            catch (Exception e)
            {
                if (!launched)
                {
                    if (createdLaserLock && target != null)
                    {
                        if (hadPrevLaserLock) _laserLocks[target.persistentID] = prevLaserLock;
                        else _laserLocks.Remove(target.persistentID);
                    }
                    if (addedLaserTarget && ac != null && ac.weaponManager != null && target != null)
                    {
                        try { ac.weaponManager.RemoveTargetList(target); } catch { }
                    }
                    if (addedMpTarget && ac != null && ac.weaponManager != null && target != null)
                    {
                        try { ac.weaponManager.RemoveTargetList(target); } catch { }
                    }
                }
                LastStatus = (ru ? "ошибка: " : "err: ") + e.Message;
                if (logDecisions) SalvoPlugin.Logger.LogWarning($"[SALVO] fire failed: {e.Message}");
            }
            return launched;
        }

        private static string FormatNearestAirbaseCue(Aircraft ac, FactionHQ hq, bool winchester, int layers, int needSalvo, bool ru)
        {
            if (ac == null || hq == null)
                return winchester ? (ru ? "БК ПУСТ · НА БАЗУ" : "WINCHESTER · RTB") : "";

            Airbase best = null;
            float bestDist = float.MaxValue;
            Vector3 acPos = ac.transform.position;
            try
            {
                var airbases = hq.GetAirbases();
                if (airbases != null)
                {
                    foreach (var ab in airbases)
                    {
                        if (ab == null || ab.disabled || ab.CurrentHQ != hq || ab.center == null) continue;
                        float d = Vector3.Distance(acPos, ab.center.position);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            best = ab;
                        }
                    }
                }
            }
            catch { }
            if (best == null)
                return winchester ? (ru ? "БК ПУСТ · НА БАЗУ" : "WINCHESTER · RTB") : "";
            string km = (bestDist / 1000f).ToString("0.0", CultureInfo.InvariantCulture);
            if (winchester)
                return ru ? $"НА БАЗУ · ПОПОЛНИ БК ({km} км)" : $"RTB · REARM ({km} km)";
            return ru ? $"ПЛОТНОЕ ПВО (x{layers}) · ДОЗАРЯДИСЬ ({km} км)" : $"DENSE AA (x{layers}) · RTB FOR {needSalvo}+ ({km} km)";
        }

        // Compact target label for flight cues: model name instead of the raw long encyclopedia name.
        private static string CueTargetName(Unit target, bool ru)
        {
            if (target == null) return "";
            string n = target.definition != null ? WsoDoctrineStore.UnitModelName(target.definition, ru) : null;
            if (string.IsNullOrEmpty(n)) n = target.unitName ?? "";
            return n;
        }

        private static string PrefixPriorityReason(string cue, PriorityReason reason, bool ru)
        {
            if (string.IsNullOrEmpty(cue) || reason == PriorityReason.None) return cue;
            return "! " + PriorityReasonText.Short(ru, reason) + " · " + cue;
        }

        private static string FormatDeferredCue(
            Aircraft ac,
            int kind,
            Unit target,
            WeaponInfo wpn,
            float dist,
            float targetKm,
            int layers,
            int needSalvo,
            Vector3 toTarget,
            bool ru)
        {
            if (kind <= 0 || target == null) return "";
            string distKmStr = (dist / 1000f).ToString("0.0", CultureInfo.InvariantCulture);
            string tgtName = CueTargetName(target, ru);
            if (kind == 9)
                return ru ? $"НАБОР - РЕЛЬЕФ ({distKmStr} км)" : $"CLIMB - TERRAIN ({distKmStr} km)";
            if (kind == 8)
            {
                string wn = wpn != null ? (string.IsNullOrEmpty(wpn.shortName) ? wpn.weaponName : wpn.shortName) : "BOMB";
                string sfx = targetKm < -1f
                    ? (ru ? $" · недолёт {(-targetKm).ToString("0", CultureInfo.InvariantCulture)} м" : $" · short {(-targetKm).ToString("0", CultureInfo.InvariantCulture)} m")
                    : (targetKm > 1f ? (ru ? $" · перелёт {targetKm.ToString("0", CultureInfo.InvariantCulture)} м" : $" · over {targetKm.ToString("0", CultureInfo.InvariantCulture)} m") : "");
                return ru ? $"СВЕДИ CCIP -> {wn} ({distKmStr} км){sfx}" : $"ALIGN CCIP -> {wn} ({distKmStr} km){sfx}";
            }
            if (kind == 7)
                return ru ? $"НИЖЕ / ДАЛЬШЕ ДЛЯ КР ({distKmStr} км)" : $"DESCEND / STANDOFF FOR CRUISE ({distKmStr} km)";
            if (kind == 6)
                return ru ? $"РЕЛЬЕФ В ПВО · ОБЛЕТИ ПОД КР" : $"RIDGE IN AA · FLANK FOR CRUISE";
            if (kind == 5)
                return ru ? $"ПЛОТНОЕ ПВО (x{layers}) · НУЖЕН ЗАЛП {needSalvo}+" : $"DENSE AA (x{layers}) · NEED SALVO {needSalvo}+";
            if (kind == 3)
                return ru ? $"ЦЕЛЬ БОКОМ ({tgtName}) · ЖДУ ДОВОР." : $"TGT BEAMING ({tgtName}) · HOLD BVR";
            if (kind == 2)
            {
                string wn = wpn != null ? (string.IsNullOrEmpty(wpn.shortName) ? wpn.weaponName : wpn.shortName) : "GLIDE";
                return ru ? $"НАБОР ВЫСОТЫ -> {wn} ({distKmStr} км)" : $"CLIMB / LOFT -> {wn} ({distKmStr} km)";
            }
            if (kind == 1)
            {
                if (targetKm >= 0f)
                {
                    string tk = targetKm.ToString("0.0", CultureInfo.InvariantCulture);
                    return ru ? $"СБЛИЖЕНИЕ ДО {tk} км -> {tgtName}" : $"CLOSE TO {tk} km -> {tgtName}";
                }
                string mk = (-targetKm).ToString("0.0", CultureInfo.InvariantCulture);
                return ru ? $"СЛИШКОМ БЛИЗКО (< {mk} км)" : $"TOO CLOSE (< {mk} km)";
            }
            if (kind == 4 && ac != null)
            {
                Vector3 cueLocal = ac.transform.InverseTransformDirection(toTarget);
                string turnDir;
                float turnDeg;
                if (Mathf.Abs(cueLocal.x) >= Mathf.Abs(cueLocal.y))
                {
                    turnDir = cueLocal.x < 0f ? (ru ? "ВЛЕВО" : "LEFT") : (ru ? "ВПРАВО" : "RIGHT");
                    turnDeg = Mathf.Atan2(Mathf.Abs(cueLocal.x), Mathf.Max(0.01f, cueLocal.z)) * Mathf.Rad2Deg;
                }
                else
                {
                    turnDir = cueLocal.y > 0f ? (ru ? "ВЫШЕ" : "UP") : (ru ? "НИЖЕ" : "DOWN");
                    turnDeg = Mathf.Atan2(Mathf.Abs(cueLocal.y), Mathf.Max(0.01f, new Vector2(cueLocal.x, cueLocal.z).magnitude)) * Mathf.Rad2Deg;
                }
                string degStr = turnDeg.ToString("0", CultureInfo.InvariantCulture);
                return ru ? $"ДОВЕРНИ {turnDir} {degStr}° -> {tgtName} ({distKmStr} км)"
                          : $"TURN {turnDir} {degStr}° -> {tgtName} ({distKmStr} km)";
            }
            return "";
        }
    }
}
