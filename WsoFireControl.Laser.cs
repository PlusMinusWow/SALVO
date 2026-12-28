using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    public sealed partial class WsoFireControl
    {

        // Laser rockets must obey the weapon's real alignment (AGR-18/24/37: 8 deg), not 18-34 deg.
        internal static float LaserConeBase(WeaponInfo info)
        {
            if (info == null) return 8f;
            float align = info.targetRequirements.minAlignment;
            if (align > 0.5f) return Mathf.Clamp(align, 5f, 34f); // honor the weapon's real launch alignment
            return info.laserGuided ? 8f : 18f;
        }

        // Learner may only tighten a laser rocket cone below the weapon's base alignment.
        internal static float ResolveLaserCone(float baseLim, float learnedDeg)
        {
            float lim = baseLim;
            if (learnedDeg >= 5f) lim = Mathf.Min(baseLim, Mathf.Clamp(learnedDeg, 5f, 34f));
            return lim;
        }

        // Delegated to WsoLaserTrackManager.
        internal static bool IsLaserEarlyRelease(bool stationary, float flight, float tti, bool manuallyDropped)
            => WsoLaserTrackManager.IsLaserEarlyRelease(stationary, flight, tti, manuallyDropped);

        internal static bool IsLaserLockExpired(bool hasFired, int inboundCount, float expireTime, float now)
            => WsoLaserTrackManager.IsLaserLockExpired(hasFired, inboundCount, expireTime, now);

        internal static float ExtendLaserExpireTime(float now, float tti)
            => WsoLaserTrackManager.ExtendLaserExpireTime(now, tti);

        internal static bool IsLaserLostRelease(bool terminal, float flight, bool lasedNow, float notLasedSince, float now)
            => WsoLaserTrackManager.IsLaserLostRelease(terminal, flight, lasedNow, notLasedSince, now);

        // Anti-flicker cue hold: keep the previous cue only briefly, never hide a more urgent level,
        // and switch immediately when a clearly better-ranked or much closer target appears.
        internal static bool ShouldHoldPreviousCue(
            float sinceSwitch,
            int bestLevel,
            int prevLevel,
            float bestRank,
            float prevRank,
            float bestDist,
            float prevDist)
        {
            if (sinceSwitch >= 0.9f) return false;
            if (bestLevel > prevLevel) return false;
            if (bestLevel == prevLevel && bestRank >= prevRank * 1.12f) return false;
            if (bestDist <= prevDist * 0.72f) return false;
            return true;
        }

        // The priority zone belongs to the mission it was placed in (the HUD draws it).
        private void PruneLaserLocks(Aircraft ac)
        {
            if (_laserLocks.Count == 0) return;
            float now = Time.time;
            _pruneBuffer.Clear();
            foreach (var kv in _laserLocks)
            {
                var e = kv.Value;
                bool targetGone = e.Target == null || e.Target.disabled;
                bool expired = IsLaserLockExpired(e.HasFired, GetPlayerInboundCount(kv.Key), e.ExpireTime, now);
                if (targetGone || expired)
                {
                    _pruneBuffer.Add(kv.Key);
                    if (!e.HasFired && expired && !targetGone)
                        _laserPendingFailUntil[kv.Key] = now + 4.0f;
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                var key = _pruneBuffer[i];
                var entry = _laserLocks[key];
                _laserLocks.Remove(key);
                // Free the LaserDesignator channel immediately for the next target, but never
                // remove a target the player had already selected manually.
                if (entry.AddedToTargetList && ac != null && ac.weaponManager != null && entry.Target != null)
                {
                    try { ac.weaponManager.RemoveTargetList(entry.Target); } catch { }
                    NoteTargetListRemoved(entry.Target);
                }
            }
        }

        // Counts designator channels actually in use: our own locks + any targets the player
        // manually lased that are still present in the game's target list (stale entries in the
        // designator's 250 ms snapshot are ignored so a released channel frees immediately).
        private int CountActiveLaserChannels(Aircraft ac, LaserDesignator laser)
        {
            int channels = _laserLocks.Count;
            if (laser == null) return channels;
            try
            {
                var lased = laser.GetLasedTargets();
                if (lased == null) return channels;
                var wm = ac != null ? ac.weaponManager : null;
                for (int i = 0; i < lased.Count; i++)
                {
                    var u = lased[i];
                    if (u == null || u.disabled) continue;
                    if (wm != null && !wm.CheckIsTarget(u)) continue;
                    if (_laserLocks.ContainsKey(u.persistentID)) continue;
                    channels++;
                }
            }
            catch { }
            return channels;
        }

        // Early release of laser locks: stationary targets dead-reckon onto their fixed position
        // once the seeker loses the laser, so once ~2 s of flight remain (terminal TTI <= 2 s)
        // the designator channel moves to the next target. Moving targets stay lased until impact;
        // every lock also releases once its missile is gone. The laser is never dropped before
        // LaserMinGuidanceSeconds so very close rockets can acquire and turn onto the spot.
        private void UpdateLaserLocks(Aircraft ac, LaserDesignator laser)
        {
            _laserLockUpdates.Clear();
            if (_laserLocks.Count == 0) return;
            float now = Time.time;
            _pruneBuffer.Clear();
            foreach (var kv in _laserLocks)
            {
                var e = kv.Value;
                bool release = false;
                bool earlyWhileFlying = false;
                bool pendingTimedOut = false;
                string releaseReason = null;
                bool targetGone = e.Target == null || e.Target.disabled;
                bool expired = now >= e.ExpireTime;
                if (targetGone)
                {
                    release = true;
                    releaseReason = "expired";
                }
                else if (expired && e.HasFired && GetPlayerInboundCount(kv.Key) > 0)
                {
                    // Never drop the laser while our missile is still inbound (slow missiles and
                    // long TOFs used to time out before impact and lose the spot on moving targets).
                    float ttiExt = _playerLaserMinTti.TryGetValue(kv.Key, out float ltExt) ? ltExt : float.PositiveInfinity;
                    if (float.IsInfinity(ttiExt) && e.MissileSpeed > 10f && e.LaunchDist > 1f)
                        ttiExt = Mathf.Max(0f, e.LaunchDist / e.MissileSpeed - (now - e.FireTime));
                    float extended = ExtendLaserExpireTime(now, ttiExt);
                    if (extended > e.ExpireTime)
                    {
                        e.ExpireTime = extended;
                        _laserLockUpdates.Add(new LaserLockUpdate { Key = kv.Key, Entry = e });
                    }
                }
                else if (expired)
                {
                    release = true;
                    releaseReason = "expired";
                }
                else if (!e.HasFired)
                {
                    bool inList = ac != null && ac.weaponManager != null && ac.weaponManager.CheckIsTarget(e.Target);
                    if (!inList)
                    {
                        release = true;
                    }
                    else if (now - e.LockStartTime > LaserPendingTimeoutSeconds)
                    {
                        release = true;
                        pendingTimedOut = true;
                    }
                }
                else
                {
                    float flight = now - e.FireTime;
                    float tti = _playerLaserMinTti.TryGetValue(kv.Key, out float lt) ? lt : float.PositiveInfinity;
                    if (float.IsInfinity(tti) && e.MissileSpeed > 10f && e.LaunchDist > 1f)
                        tti = Mathf.Max(0f, e.LaunchDist / e.MissileSpeed - flight);
                    bool manuallyDropped = ac != null && ac.weaponManager != null && !ac.weaponManager.CheckIsTarget(e.Target);
                    bool terminal = IsLaserEarlyRelease(e.IsStationary, flight, tti, false);

                    // Debounce lost-lase: IsLased reads the designator's 250 ms snapshot, so a single
                    // false sample must not drop the designator while a missile is still guiding.
                    bool lasedNow = true;
                    if (laser != null)
                    {
                        try { lasedNow = laser.IsLased(e.Target); } catch { lasedNow = true; }
                    }
                    if (lasedNow)
                    {
                        if (e.NotLasedSince > 0f)
                        {
                            e.NotLasedSince = 0f;
                            _laserLockUpdates.Add(new LaserLockUpdate { Key = kv.Key, Entry = e });
                        }
                    }
                    else if (e.NotLasedSince <= 0f)
                    {
                        e.NotLasedSince = now;
                        _laserLockUpdates.Add(new LaserLockUpdate { Key = kv.Key, Entry = e });
                    }
                    bool lostLase = IsLaserLostRelease(terminal, flight, lasedNow, e.NotLasedSince, now);
                    if (manuallyDropped || terminal)
                    {
                        release = true;
                        earlyWhileFlying = true;
                        releaseReason = manuallyDropped ? "manual" : "terminal";
                    }
                    else if (lostLase)
                    {
                        // Target moved out of the designator cone/range for longer than the grace
                        // window: keeping the lock only blocks the channel while the missile can no
                        // longer see the spot.
                        release = true;
                        earlyWhileFlying = true;
                        releaseReason = "lost-lase";
                    }
                    else if (GetPlayerInboundCount(kv.Key) == 0 && flight >= 0.5f)
                    {
                        release = true;
                        releaseReason = "impact";
                    }

                    if (release && earlyWhileFlying && GetPlayerInboundCount(kv.Key) > 0)
                    {
                        float remain;
                        if (!float.IsInfinity(tti) && tti < 60f)
                            remain = Mathf.Max(0.75f, tti);
                        else
                            remain = 8f;
                        float until = now + remain + LaserPostReleaseMarginSeconds;
                        if (!_releasedLaserUntil.TryGetValue(kv.Key, out float oldUntil) || until > oldUntil)
                            _releasedLaserUntil[kv.Key] = until;
                        TrackReleasedLaserMissiles(ac, kv.Key, e.MissileId, e.Target);
                    }
                }

                if (pendingTimedOut)
                    _laserPendingFailUntil[kv.Key] = now + 4.0f;
                if (release)
                {
                    if (e.HasFired && earlyWhileFlying && e.Target != null)
                    {
                        float flightLog = now - e.FireTime;
                        float ttiLog = _playerLaserMinTti.TryGetValue(kv.Key, out float ltLog) ? ltLog : -1f;
                        SalvoPlugin.Logger.LogInfo($"[SALVO] laser release {e.Target.unitName} (stationary={e.IsStationary}, flight={flightLog:0.0}s, tti={(ttiLog >= 0f ? ttiLog.ToString("0.0", CultureInfo.InvariantCulture) + "s" : "?")}, reason={releaseReason ?? "?"})");
                    }
                    _pruneBuffer.Add(kv.Key);
                }
            }

            // Apply deferred lock writes AFTER the enumeration: writing _laserLocks inside the
            // foreach bumped its version and threw "Collection was modified" every time a lock
            // changed lase state or was extended, aborting the whole fire-control tick.
            for (int i = 0; i < _laserLockUpdates.Count; i++)
            {
                var u = _laserLockUpdates[i];
                _laserLocks[u.Key] = u.Entry;
            }
            _laserLockUpdates.Clear();

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                var key = _pruneBuffer[i];
                if (!_laserLocks.TryGetValue(key, out var entry)) continue;
                _laserLocks.Remove(key);
                if (entry.AddedToTargetList && ac != null && ac.weaponManager != null && entry.Target != null)
                {
                    try { ac.weaponManager.RemoveTargetList(entry.Target); } catch { }
                    NoteTargetListRemoved(entry.Target);
                }
            }

            if (_laserPendingFailUntil.Count > 0)
            {
                _pruneBuffer.Clear();
                foreach (var kv in _laserPendingFailUntil)
                    if (kv.Value <= now) _pruneBuffer.Add(kv.Key);
                for (int i = 0; i < _pruneBuffer.Count; i++) _laserPendingFailUntil.Remove(_pruneBuffer[i]);
            }
        }

        private static PersistentID FindPlayerLaserMissileId(Aircraft ac, Unit target)
        {
            if (ac == null || target == null) return default;
            var all = UnitRegistry.allUnits;
            if (all == null) return default;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] is Missile mi && !mi.disabled && IsPlayerMissile(mi, ac) && !mi.MissedTarget() && !mi.LosingGround())
                {
                    WeaponInfo mwi = null;
                    try { mwi = mi.GetWeaponInfo(); } catch { }
                    if (mwi == null || !mwi.laserGuided) continue;
                    PersistentID tid = mi.targetID;
                    if (tid.NotValid && MissileTargetField != null && MissileTargetField.GetValue(mi) is Unit mt && mt != null)
                        tid = mt.persistentID;
                    if (tid == target.persistentID)
                        return mi.persistentID;
                }
            }
            return default;
        }

        private void TrackReleasedLaserMissiles(Aircraft ac, PersistentID targetId, PersistentID storedMissileId, Unit target)
        {
            if (ac == null) return;

            // 1. Missile ID captured at launch (survives seeker clearing targetID).
            if (!storedMissileId.NotValid && _alivePlayerMissileIds.Contains(storedMissileId))
                _releasedLaserMissileToTarget[storedMissileId] = targetId;

            var all = UnitRegistry.allUnits;
            if (all == null) return;

            // 2. Live laser-guided missiles whose targetID still points at this target (salvo of 2 rockets -> map both).
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] is Missile mi && !mi.disabled && IsPlayerMissile(mi, ac) && !mi.MissedTarget() && !mi.LosingGround())
                {
                    PersistentID tid = mi.targetID;
                    if (tid.NotValid && MissileTargetField != null && MissileTargetField.GetValue(mi) is Unit mt && mt != null)
                        tid = mt.persistentID;
                    if (tid != targetId) continue;
                    WeaponInfo lwi = null;
                    try { lwi = mi.GetWeaponInfo(); } catch { }
                    if (lwi != null && lwi.laserGuided)
                        _releasedLaserMissileToTarget[mi.persistentID] = targetId;
                }
            }

            // 3. Fallback: the seeker already cleared targetID (SetTarget(null)). Match every unmapped
            //    player laser missile flying directly at this target.
            if (target != null && !target.disabled)
            {
                Vector3 tgtPos = target.transform.position;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] is Missile mi && !mi.disabled && IsPlayerMissile(mi, ac) && !mi.MissedTarget() && !mi.LosingGround())
                    {
                        if (_releasedLaserMissileToTarget.ContainsKey(mi.persistentID)) continue;
                        PersistentID tid = mi.targetID;
                        if (tid.NotValid && MissileTargetField != null && MissileTargetField.GetValue(mi) is Unit mt && mt != null)
                            tid = mt.persistentID;
                        if (!tid.NotValid) continue; // still linked to some other target
                        WeaponInfo mwi = null;
                        try { mwi = mi.GetWeaponInfo(); } catch { }
                        if (mwi == null || !mwi.laserGuided) continue;
                        Vector3 to = tgtPos - mi.transform.position;
                        float dist = to.magnitude;
                        if (dist < 1f || dist > 30000f) continue;
                        float cos = Vector3.Dot(to / dist, mi.transform.forward);
                        if (cos > 0.5f)
                            _releasedLaserMissileToTarget[mi.persistentID] = targetId;
                    }
                }
            }
        }

        private bool IsReleasedLaserPending(PersistentID targetId, float now)
        {
            return _releasedLaserUntil.TryGetValue(targetId, out float until) && until > now;
        }

        private int CountActiveRecentLaunches(PersistentID targetId, float now)
        {
            if (!_recentLaunches.TryGetValue(targetId, out var list) || list == null) return 0;
            int count = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] > now) count++;
            }
            return count;
        }

        private int CountReleasedLaserInbound(PersistentID targetId, float now, out int mapped)
        {
            mapped = 0;
            if (_releasedLaserMissileToTarget.Count > 0)
            {
                foreach (var kv in _releasedLaserMissileToTarget)
                    if (kv.Value == targetId && _alivePlayerMissileIds.Contains(kv.Key)) mapped++;
            }
            if (mapped > 0) return mapped;
            return IsReleasedLaserPending(targetId, now) ? 1 : 0;
        }

        private int GetPlayerInboundCount(PersistentID targetId)
        {
            float now = Time.time;
            _playerInflightCounts.TryGetValue(targetId, out int live);
            int recent = CountActiveRecentLaunches(targetId, now);
            int released = CountReleasedLaserInbound(targetId, now, out _);
            // Max (not live + recent): a freshly launched missile is tracked in BOTH _recentLaunches
            // (2 s LaunchSpawnGraceSeconds) and _inflightCounts once it spawns; summing would double-count
            // and suppress legitimate follow-up salvos. Max() still closes the spawn-latency gap.
            return Mathf.Max(Mathf.Max(live, recent), released);
        }

        private int GetInboundCount(PersistentID targetId)
        {
            float now = Time.time;
            _inflightCounts.TryGetValue(targetId, out int live);
            int recent = CountActiveRecentLaunches(targetId, now);
            int released = CountReleasedLaserInbound(targetId, now, out int mappedReleased);
            // Any released laser salvo missile still coasting to impact blocks re-engagement of this
            // target regardless of salvo size (Wave 12 rule: never re-target a target with a rocket in flight).
            if (mappedReleased > 0) released = WsoDoctrineStore.SalvoHardCap;
            // Max (not live + recent): same launch already counted live and in the 2 s spawn grace.
            return Mathf.Max(Mathf.Max(live, recent), released);
        }
    }
}
