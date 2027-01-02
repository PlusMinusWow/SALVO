using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    public sealed partial class WsoFireControl
    {

        // Skip an enemy aircraft only briefly after our hit (7s) or if it is already crashing.
        private readonly Dictionary<PersistentID, float> _damagedAircraftSince = new Dictionary<PersistentID, float>(16);

        private bool ShouldSkipDamagedAircraft(Unit t, Aircraft ac, float now)
        {
            if (t == null || ac == null || !IsAlreadyDamagedByMe(t, ac)) return false;
            if (t.rb != null && t.rb.linearVelocity.y < -35f && t.radarAlt < 400f) return true;
            if (!_damagedAircraftSince.TryGetValue(t.persistentID, out float firstHit))
            {
                _damagedAircraftSince[t.persistentID] = now;
                return true;
            }
            return (now - firstHit) < 7.0f;
        }

        // True when the target's radar is actively emitting right now.
        private static bool IsActivelyEmittingRadar(Unit target)
        {
            if (target == null) return false;
            try { if (target.HasRadarEmission()) return true; } catch { }
            try { if (target.radar != null && target.radar.activated) return true; } catch { }
            return false;
        }

        // Keep nuclear weapons safe from friendly fire and low-altitude free-fall self-blast.
        internal static bool IsNuclearDropSafe(
            Aircraft ac,
            FactionHQ hq,
            WeaponInfo info,
            Vector3 targetPos,
            float acAlt,
            out bool blockedByAlly)
        {
            blockedByAlly = false;
            if (info == null || !info.nuclear) return true;
            if (info.bomb && !info.glideBomb && acAlt < 280f) return false;

            float safeRadius = (info.overHorizon || info.strategic) ? 1800f : 1200f;
            float safeSqr = safeRadius * safeRadius;
            var all = UnitRegistry.allUnits;
            if (all != null && hq != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    var u = all[i];
                    if (u == null || u.disabled || u == ac || u is Missile) continue;
                    if (u.NetworkHQ != hq) continue;
                    if ((u.transform.position - targetPos).sqrMagnitude <= safeSqr)
                    {
                        blockedByAlly = true;
                        return false;
                    }
                }
            }
            return true;
        }

        // Pure TOF cap for glide bombs against moving surface targets (ships/convoys).
        internal static float ComputeMovingGlideCapMeters(float targetHorizSpeed, float acSpeed)
        {
            if (targetHorizSpeed <= 5.0f) return float.MaxValue;
            float estGlideSpeed = Mathf.Max(160f, acSpeed * 0.85f);
            return Mathf.Clamp(estGlideSpeed * 42f, 6500f, 16000f);
        }

        // True when the aircraft is on the ground/runway (4 m AGL limit so low skimming still fires).
        internal static bool IsOnGroundSafe(bool isLanded, float radarAltMeters, float speedMps)
        {
            return isLanded || (radarAltMeters < 4.0f && speedMps < 55f);
        }

        // Under dense AA (2+ layers), ignore lone allied missiles that cannot break the umbrella alone.
        internal static int ResolveEffectiveInbound(bool isGroundOrShip, int effectiveLayers, int ownInbound, int totalInbound)
        {
            if (isGroundOrShip && effectiveLayers >= 2 && (totalInbound - ownInbound) < (effectiveLayers + 1))
                return ownInbound;
            return totalInbound;
        }

        // True when this unit already carries OUR damage credit: we hit it once, one air-to-air
        // missile hit is usually fatal, so do not spend a second one on the same target.
        private static bool IsAlreadyDamagedByMe(Unit t, Aircraft ac)
        {
            if (t == null || ac == null || DamageCreditField == null) return false;
            try
            {
                if (DamageCreditField.GetValue(t) is System.Collections.IDictionary dc && dc.Count > 0)
                {
                    var id = ac.persistentID;
                    if (!id.NotValid && dc.Contains(id)) return true;
                }
            }
            catch { }
            return false;
        }

        // Shared eligibility gate for a weapon vs a concrete unit (also enforces the AGM/ATGM/AGR
        // slow-air rule: only helicopters / aircraft slower than 200 km/h, never fast jets).
        private static bool CanWeaponTargetUnit(WeaponInfo info, in WeaponMeta meta, Unit t)
        {
            if (info == null || t == null) return false;
            // HARD air-target exclusion: no bomb, glide bomb, free-fall bomb, cluster carrier /
            // flagless dispenser, or any weapon with no meaningful anti-air/anti-missile/anti-radar
            // effectiveness may ever be planned or fired at an Aircraft or a Missile (including
            // parked / hovering aircraft). Bombs stay strictly surface ordnance.
            if (t is Aircraft || t is Missile)
            {
                if (IsGroundOnlyOrdnance(info)) return false;
                if (info.effectiveness.antiAir <= 0.05f &&
                    info.effectiveness.antiMissile <= 0.05f &&
                    info.effectiveness.antiRadar <= 0.5f) return false;
            }
            if (meta.IsAam && !(t is Aircraft || t is Missile)) return false;
            if (!meta.IsAam && !IsGroundOnlyOrdnance(info))
            {
                if (t is Missile tm)
                {
                    WeaponInfo tmwi = null;
                    try { tmwi = tm.GetWeaponInfo(); } catch { }
                    bool isHeavyOrCruise = tmwi != null && (tmwi.nuclear || tmwi.strategic || tmwi.overHorizon);
                    if (isHeavyOrCruise)
                    {
                        if (info.effectiveness.antiMissile < 0.05f && info.effectiveness.antiAir < 0.40f) return false;
                    }
                    else if (info.effectiveness.antiMissile < 0.25f) return false;
                }
                if (t is Aircraft)
                {
                    bool antiRadar = info.effectiveness.antiRadar > 0.5f;
                    if (antiRadar)
                    {
                        // ARAD homes on radar emissions: only radar-emitting aircraft are valid.
                        if (t.definition == null || t.definition.typeIdentity.radar <= 0.25f) return false;
                    }
                    else
                    {
                        // AGM / ATGM / laser-guided missiles: only slow aircraft (helicopters, props, drones) under 200 km/h.
                        if (!WsoDoctrineStore.IsSlowAirCapableMissile(info)) return false;
                        float spd = 0f;
                        try { spd = t.rb != null ? t.rb.linearVelocity.magnitude : 0f; } catch { }
                        if (spd > 55.6f) return false; // > 200 km/h
                    }
                }
            }
            return true;
        }

        // ---- Wave 18: 3-band distance weighting (Close / Mid / Far) ----
        internal static int GetDistanceBand(float distM)
        {
            if (distM < 6000f) return 0;
            if (distM <= 18000f) return 1;
            return 2;
        }

        internal static float ComputeBandWeaponFit(WeaponInfo info, float distM)
        {
            if (info == null) return 1f;
            switch (GetDistanceBand(distM))
            {
                case 0:
                    // Close: favor guns / short-range IR / rockets, discount huge standoff cruise.
                    if (info.targetRequirements.maxRange >= 40000f) return 0.82f;
                    if (info.gun || info.targetRequirements.maxRange <= 8000f) return 1.08f;
                    return 1.0f;
                case 2:
                    // Far: favor standoff/glide/cruise/ARAD/BVR weapons.
                    if (info.overHorizon || info.strategic || info.glideBomb ||
                        info.effectiveness.antiRadar > 0.5f || info.targetRequirements.maxRange >= 25000f)
                        return 1.18f;
                    return 1.0f;
                default:
                    return 1.0f;
            }
        }

        public bool IsUnitEmptyEnemy(Unit u)
        {
            return u != null && _emptyEnemies.Contains(u.persistentID);
        }

        // Fair-play: enemy ammo is not observed, so the "empty enemy" marker stays off.
        private bool RefreshEmptyEnemyTracking()
        {
            _emptyEnemies.Clear();
            return false;
        }

        // The game's own target-selection rule (CombatHUD.TargetSelect -> CombatAI.AnalyzeTarget
        // with zero optimism): a weapon can only destroy a target whose armor tier it penetrates.
        // AGR-18 (5.1) cannot kill a Type-12 MBT (6.0); the 25mm gun (4.0) cannot either.
        internal static bool CanPenetrateArmor(float armorTierEffectiveness, float targetArmorTier)
        {
            if (targetArmorTier <= 0f) return true;
            return armorTierEffectiveness >= targetArmorTier;
        }

        internal static bool CanPenetrateArmor(WeaponInfo info, Unit target)
        {
            if (target == null) return false;
            if (target is Missile) return true;
            var def = target.definition;
            if (def == null) return true;
            if (info == null) return true; // unknown weapon: never hard-block on missing data
            return CanPenetrateArmor(EffectiveArmorTierEffectiveness(info), def.armorTier);
        }

        // Cluster carriers release submunitions (CBO-400 -> 8x GS25 shaped-charge bomblets,
        // armEff 7.0): the carrier's own armorTierEffectiveness (4.0) must not veto a target the
        // submunitions can destroy. Non-cluster weapons just use their own armor effectiveness.
        internal static float EffectiveArmorTierEffectiveness(WeaponInfo info)
        {
            if (info == null) return 0f;
            if (EffectiveArmorCache.TryGetValue(info, out float cached)) return cached;
            float eff = info.armorTierEffectiveness;
            if (IsClusterCarrier(info) && info.weaponPrefab != null && SubmunitionTypeField != null)
            {
                try
                {
                    var comps = info.weaponPrefab.GetComponentsInChildren<MonoBehaviour>(true);
                    for (int i = 0; i < comps.Length; i++)
                    {
                        var disp = comps[i] as SubmunitionDispenser;
                        if (disp == null) continue;
                        if (SubmunitionTypeField.GetValue(disp) is WeaponInfo sub && sub.armorTierEffectiveness > eff)
                            eff = sub.armorTierEffectiveness;
                    }
                }
                catch { }
            }
            EffectiveArmorCache[info] = eff;
            return eff;
        }

        // "Trash" / low-value targets: the WSO will not spend scarce ordnance on them, but the
        // HUD labels them so the pilot understands why (and the gun may still finish them).
        internal static bool IsLowValueCategory(TargetCategory cat, bool isMissile, bool isAircraft)
        {
            if (isMissile || isAircraft) return false;
            return cat == TargetCategory.LogisticsOther;
        }

        internal static bool IsLowValueTarget(Unit u, TargetCategory cat)
        {
            if (u == null) return false;
            return IsLowValueCategory(cat, u is Missile, u is Aircraft);
        }

        // Conservative harmless marker: only unarmed low-value support ground/naval-free units.
        // Armed low-value vehicles (LCV25 AA/AT, Hexhound, MRAP, fire-control) never get ⊘.
        public static bool IsHarmlessUnit(Unit u)
        {
            if (u == null || u.disabled) return false;
            if (u is Missile || u is Aircraft || u is Ship) return false;
            if (!(u is GroundVehicle || u is Building)) return false;
            if (!IsLowValueTarget(u, GetTargetCategory(u))) return false;
            if (WsoDoctrineStore.HasPointDefense(u)) return false;
            var def = u.definition;
            if (def == null) return false;
            var role = def.roleIdentity;
            if (role.antiAir > 0.01f || role.antiSurface > 0.01f || role.antiMissile > 0.01f || role.antiRadar > 0.01f)
                return false;
            if (def.typeIdentity.radar > 0.05f || def.typeIdentity.air > 0.05f || def.typeIdentity.missile > 0.05f)
                return false;
            return true;
        }

        public bool IsHarmlessEnemy(Unit u)
        {
            if (u == null || u.disabled) return false;
            return IsUnitEmptyEnemy(u) || IsHarmlessUnit(u);
        }

        // Real interceptor average speed from the missile prefab (same source the game uses:
        // WeaponInfo.GetMaxSpeed -> Missile.GetTopSpeed(0, 0)); safe fallback 850 m/s.
        private static float ResolveInterceptorSpeed(WeaponInfo info, in WeaponMeta meta)
        {
            float top = meta.PrefabTopSpeed;
            if (!(top > 100f) || float.IsNaN(top) || float.IsInfinity(top))
            {
                if (info != null && info.maxSpeed > 100f && !float.IsNaN(info.maxSpeed) && !float.IsInfinity(info.maxSpeed))
                    top = info.maxSpeed;
                else
                    return 850f;
            }
            return Mathf.Clamp(top, 450f, 1400f) * 0.78f;
        }

        // Cruise / strategic missiles need enough launch airspeed and ground clearance: their
        // motor spools up ~1.3-1.6 s after release, so a slow or low/diving launch drops into terrain.
        internal const float CruiseConservativeMinLaunchSpeed = 150f; // game's own ALM-C450/ALND-4 minOwnerSpeed
        private const float CruiseMinLaunchAltM = 60f;
        private const float CruiseMinDiveAltM = 150f;

        private static bool IsCruiseLaunchWeapon(WeaponInfo info, in WeaponMeta meta)
        {
            if (info == null || meta.IsAam) return false;
            if (info.bomb || info.glideBomb || IsFlaglessDispenser(info)) return false;
            return info.overHorizon || info.strategic || meta.IsCruiseMissile;
        }

        private static bool CanSafelyLaunchCruise(WeaponInfo info, in WeaponMeta meta, float acSpeed, float acAlt, Vector3 acVelDir)
        {
            if (!IsCruiseLaunchWeapon(info, meta)) return true;
            float minSpeed = info.targetRequirements.minOwnerSpeed;
            if (!(minSpeed > 1f)) minSpeed = CruiseConservativeMinLaunchSpeed;
            if (acSpeed < minSpeed) return false;
            // Low and level / low and diving: the release drop can reach the ground or sea.
            if (acAlt < CruiseMinLaunchAltM && acVelDir.y <= 0.05f) return false;
            if (acAlt < CruiseMinDiveAltM && acVelDir.y < -0.15f) return false;
            return true;
        }

        // Delegated to WsoBombBallistics (Phase 1 Clean Architecture split).
        internal static bool EstimateBombCcip(
            Vector3 acPos,
            Vector3 acVel,
            Vector3 acFwd,
            float acAltAsl,
            float targetY,
            WeaponInfo info,
            Missile prefabM,
            out Vector3 impactPos,
            out float tof,
            float cachedMass = 250f,
            float cachedFinArea = 0.15f)
            => WsoBombBallistics.EstimateBombCcip(acPos, acVel, acFwd, acAltAsl, targetY, info, prefabM, out impactPos, out tof, cachedMass, cachedFinArea);

        // ---- Wave 15: weapon-aware proximity, gaze cone, priority reason & laser helpers ----


        // Close-threat / distance scale in metres. Bombs use their real release envelope
        // (ballistic time-of-flight at current speed or glide reach), not a fixed 1 km rule.
        internal static float ComputeNearScaleMeters(
            WeaponInfo info,
            bool isGlideBomb,
            bool isBombOrDispenser,
            float physicalRangeM,
            float acSpeed,
            float tof,
            float glideReachM)
        {
            if (isGlideBomb)
            {
                float reach = glideReachM > 500f ? glideReachM : physicalRangeM;
                return Mathf.Clamp(reach * 0.45f, 1500f, 15000f);
            }
            if (isBombOrDispenser)
            {
                float fall = tof > 0.2f ? tof : 4f;
                return Mathf.Clamp(Mathf.Max(0f, acSpeed) * fall + 1000f, 2000f, 6500f);
            }
            return Mathf.Clamp(physicalRangeM * 0.35f, 1200f, 10000f);
        }

        // Forward gaze/nose cone multiplier (max at >= ~26 deg from nose, min behind).
        internal static float ComputeForwardMult(float aimCos, float maxMult)
        {
            if (aimCos >= 0.90f) return maxMult;
            if (aimCos >= 0.50f) return Mathf.Lerp(1.0f, maxMult, (aimCos - 0.50f) / 0.40f);
            if (aimCos >= 0.0f) return Mathf.Lerp(0.55f, 1.0f, aimCos / 0.50f);
            return Mathf.Lerp(0.20f, 0.55f, Mathf.Clamp01(aimCos + 1f));
        }

        // Close forward threat boost: only inside the forward cone (>= ~69 deg), never behind.
        internal static float ComputeProximityMult(float aimCos, float dist, float nearScaleM, bool isMissile)
        {
            if (isMissile || aimCos < 0.35f || nearScaleM <= 1f) return 1f;
            float prox = Mathf.Clamp01(1f - dist / nearScaleM);
            return 1f + 1.5f * prox * prox;
        }

        internal static float ComputeProximity01(float dist, float nearScaleM)
        {
            return nearScaleM > 1f ? Mathf.Clamp01(1f - dist / nearScaleM) : 0f;
        }

        internal static float ComputeZoneMult(float zoneDist, float zoneRadius)
        {
            float t = zoneRadius > 1f ? Mathf.Clamp01(1f - zoneDist / zoneRadius) : 0f;
            return Mathf.Lerp(2.0f, 4.5f, t);
        }

        // Single resolver for the explicit "! <reason>" important-target marker.
        internal static PriorityReason ResolvePriorityReason(
            bool isMissile,
            bool inPriorityZone,
            bool urgentCounterFire,
            bool isSamAa,
            float tgtOwnAaRange,
            bool closeForward,
            float targetVal)
        {
            if (isMissile) return PriorityReason.Incoming;
            if (inPriorityZone) return PriorityReason.Zone;
            if (urgentCounterFire) return PriorityReason.Urgent;
            if (isSamAa || tgtOwnAaRange >= 12000f) return PriorityReason.LrSam;
            if (closeForward) return PriorityReason.CloseFwd;
            if (targetVal >= 25f) return PriorityReason.HighValue; // radar stations, ships, large aircraft/buildings (VEH max = 22)
            return PriorityReason.None;
        }

        // Planned-intent reason: a low-value ("ignore") target right ahead is not a priority
        // threat, so CloseFwd is dropped and the HUD shows the plain ИГН note instead.
        internal static PriorityReason ResolvePlanReason(
            bool isMissile,
            bool inPriorityZone,
            bool urgentCounterFire,
            bool isSamAa,
            float tgtOwnAaRange,
            bool closeForward,
            float targetVal,
            bool isLowValue)
        {
            PriorityReason r = ResolvePriorityReason(isMissile, inPriorityZone, urgentCounterFire, isSamAa, tgtOwnAaRange, closeForward, targetVal);
            if (isLowValue && r == PriorityReason.CloseFwd) return PriorityReason.None;
            return r;
        }

        private void SetRecentReason(PersistentID id, PriorityReason reason)
        {
            _lastReasonByTarget[id] = new ReasonStamp { Reason = reason, Time = Time.time };
        }

        private PriorityReason GetRecentReason(PersistentID id)
        {
            if (_lastReasonByTarget.TryGetValue(id, out var rs) && Time.time - rs.Time <= 8f) return rs.Reason;
            return PriorityReason.None;
        }

        private string GetEngagementTag(PersistentID id, string wcode, int n)
        {
            wcode = wcode ?? "";
            if (_engagementTagCache.TryGetValue(id, out var t) && t.Count == n && string.Equals(t.Wcode, wcode, StringComparison.Ordinal))
                return t.Tag ?? "";
            string tag = n > 1 ? (wcode.Length > 0 ? wcode + " x" + n : "x" + n) : wcode;
            _engagementTagCache[id] = new EngagementTagCache { Wcode = wcode, Count = n, Tag = tag };
            return tag;
        }

        internal static bool IsCcipOutOfForwardReach(float alongErr, float forwardPullM)
            => WsoBombBallistics.IsCcipOutOfForwardReach(alongErr, forwardPullM);

        // Strict Per-Weapon Range Gate:
        // Honors user's Min..Max km sliders (or smart per-class defaults) from WsoDoctrineStore.
        // Includes off-boresight turn energy loss, steep hang-time rejection for glide bombs, and real CCIP for free-fall bombs!
        private static bool InOptimalKillZone(
            Aircraft ac,
            WsoDoctrineStore store,
            string activePresetId,
            WeaponInfo info,
            in WeaponMeta meta,
            Unit target,
            Vector3 toTarget,
            Vector3 acVelDir,
            float dist,
            float acAlt,
            float acSpeed,
            int pdNearby,
            bool urgentCounterFire,
            float learnedRangeScale,
            out bool rejectedBeaming,
            out bool rejectedCcip,
            out bool rejectedLowAlt,
            out float glideReachM,
            out float practicalRangeM,
            out float ccipShortM,
            AamInterceptMode aamIntercept = AamInterceptMode.Auto,
            bool logCcip = false,
            float bombTolScale = 1.0f)
        {
            rejectedBeaming = false;
            rejectedCcip = false;
            rejectedLowAlt = false;
            glideReachM = 0f;
            practicalRangeM = 0f;
            ccipShortM = 0f;
            store.GetWeaponRangeKm(activePresetId, info, out float minKm, out float maxKm, out _, out float capKm, out bool isCustom);
            float reqMin = info.targetRequirements.minRange;
            float minM = Mathf.Max(reqMin, minKm * 1000f);
            float baseMaxKm = urgentCounterFire
                ? (capKm > 0f ? Mathf.Min(capKm, maxKm * 1.35f) : maxKm * 1.35f)
                : Mathf.Max(minKm + 0.3f, maxKm * learnedRangeScale);
            float effectiveMaxKm = capKm > 0f
                ? Mathf.Min(baseMaxKm, Mathf.Max(capKm, minKm))
                : baseMaxKm;
            effectiveMaxKm = Mathf.Max(effectiveMaxKm, minKm);
            bool isFreeFallOrDisp = info.bomb || IsFlaglessDispenser(info);
            float maxM = (isFreeFallOrDisp && !isCustom) ? Mathf.Max(effectiveMaxKm, capKm) * 1000f : effectiveMaxKm * 1000f;
            float physRangeScale = Mathf.Min(1.0f, learnedRangeScale);

            if (target is Missile mi)
            {
                bool broad = aamIntercept == AamInterceptMode.AlliesAndSelf || aamIntercept == AamInterceptMode.Auto;
                // Real kinematic reachability: never launch an AAM at a missile that is already
                // outrunning us or will hit its target before our interceptor can get there.
                if (dist < 50f) return false;
                bool isLongFlight = false;
                try
                {
                    WeaponInfo mwi = mi.GetWeaponInfo();
                    isLongFlight = mwi != null && (mwi.nuclear || mwi.strategic || mwi.overHorizon);
                }
                catch { }

                Vector3 mVel = mi.rb != null ? mi.rb.linearVelocity : Vector3.zero;
                float mSpd = mVel.magnitude;
                Vector3 acVel = ac.rb != null ? ac.rb.linearVelocity : acVelDir * acSpeed;
                Vector3 toDir = dist > 1f ? (toTarget / dist) : acVelDir;
                float closing = Vector3.Dot(acVel - mVel, toDir); // positive = closing, negative = receding

                float aamSpd = ResolveInterceptorSpeed(info, meta);
                if (!isLongFlight && closing < -aamSpd * 0.30f) return false;

                float baseCap = info != null
                    ? Mathf.Clamp(info.targetRequirements.maxRange * 0.72f, 3500f, broad ? 16000f : 10000f)
                    : (broad ? 16000f : 10000f);
                float kinScale = Mathf.Clamp(1f + closing / (aamSpd * 1.6f), 0.35f, 1.15f);
                float reachM = baseCap * kinScale;
                if (dist > reachM) return false;

                float ourTti = dist / Mathf.Max(280f, aamSpd + closing * 0.5f);
                if (!isLongFlight && ourTti > 16f) return false;

                if (mSpd > 40f)
                {
                    Unit mt = null;
                    if (!mi.targetID.NotValid) UnitRegistry.TryGetUnit(mi.targetID, out mt);
                    if (mt == null && MissileTargetField != null)
                    {
                        try { mt = MissileTargetField.GetValue(mi) as Unit; } catch { }
                    }
                    if (mt != null && !mt.disabled)
                    {
                        Vector3 toTargetPos = mt.transform.position - mi.transform.position;
                        float tgtDist = toTargetPos.magnitude;
                        Vector3 mtVel = mt.rb != null ? mt.rb.linearVelocity : Vector3.zero;
                        Vector3 dirToTarget = tgtDist > 1f ? (toTargetPos / tgtDist) : (mVel.sqrMagnitude > 1f ? mVel.normalized : toDir);
                        float missileClosing = Vector3.Dot(mVel - mtVel, dirToTarget);
                        if (missileClosing > 20f)
                        {
                            float missileTti = tgtDist / missileClosing;
                            if (ourTti > missileTti * 0.85f) return false;
                        }
                    }
                }
                return true;
            }

            bool isAnyBomb = info != null && (info.bomb || info.glideBomb || IsFlaglessDispenser(info));
            if (dist < minM || dist > maxM)
            {
                // Bombs have no artificial minimum distance: real ballistic/glide reach + terrain clearance decides.
                if (isAnyBomb)
                {
                    if (info.glideBomb && dist > maxM) return false;
                }
                else return false;
            }

            float acAltAsl = ac.GlobalPosition().y;
            float tgtAltAsl = target.GlobalPosition().y;
            Missile prefabM = GetPrefabMissile(info);

            // Physical reach sanity check so WSO never drops a bomb/missile beyond physical reach
            if (info.glideBomb)
            {
                // GBM-500LR class carriers dispense their submunitions ~2.5 km short of the
                // target: releasing inside that dispense point sprays bomblets behind it.
                if (IsClusterCarrier(info) && !urgentCounterFire && !isCustom && dist < 3000f)
                    return false;

                float altGain = Mathf.Max(0f, acAltAsl - tgtAltAsl);
                // Glide bomb inherits aircraft velocity vector: compute raw aerodynamic reach first,
                // then scale smoothly by off-boresight turn energy instead of a rigid 31 deg cutoff.
                Vector3 toDir = dist > 1f ? (toTarget / dist) : acVelDir;
                // Horizontal-only turn angle: pitching up 30-45 deg to loft a glide bomb must NEVER
                // fail the turnCos gate (3D dot used to collapse on every lofted release).
                Vector2 acVelXZ = new Vector2(acVelDir.x, acVelDir.z);
                Vector2 toTgtXZ = new Vector2(toTarget.x, toTarget.z);
                float turnCos = (acVelXZ.sqrMagnitude > 0.001f && toTgtXZ.sqrMagnitude > 0.01f)
                    ? Mathf.Clamp(Vector2.Dot(acVelXZ.normalized, toTgtXZ.normalized), 0f, 1f)
                    : Mathf.Clamp(Vector3.Dot(acVelDir, toDir), 0f, 1f);

                // Use Nuclear Option's REAL HUDMissileState aerodynamic glide CalcRange (matches HUD 50+ km!)
                float rawGlideRange = 0f;
                if (prefabM != null)
                {
                    try
                    {
                        float relSpd = 0f;
                        if (target.rb != null && dist > 1f)
                            relSpd = Mathf.Max(0f, Vector3.Dot(target.rb.linearVelocity, toDir));
                        float kin = prefabM.CalcRange(acSpeed, acAltAsl, tgtAltAsl, dist, relSpd, out _);
                        if (kin > 500f && !float.IsNaN(kin) && !float.IsInfinity(kin))
                            rawGlideRange = kin;
                    }
                    catch { }
                }
                if (rawGlideRange < 500f)
                {
                    float forwardVel = acSpeed * Mathf.Max(turnCos, 0.35f);
                    float pitchBonus = Mathf.Max(0f, acVelDir.y) * forwardVel * 6.5f;
                    rawGlideRange = altGain * 6.5f + forwardVel * 14f + pitchBonus + 1800f;
                }
                // Lofted release: climbing flight converts into extra glide range.
                if (acVelDir.y > 0.10f)
                    rawGlideRange *= 1f + Mathf.Clamp(acVelDir.y, 0f, 0.75f) * 0.35f;

                // Allow up to 60 deg (turnCos >= 0.50), or up to 75 deg (turnCos >= 0.25) when inside 35% kinetic reserve.
                bool insideCloseReserve = dist < rawGlideRange * 0.35f;
                if (turnCos < (insideCloseReserve ? 0.25f : 0.50f)) return false;

                float turnFactor = Mathf.Lerp(0.35f, 1.0f, turnCos);
                float realGlideRange = rawGlideRange * turnFactor;
                glideReachM = realGlideRange;
                practicalRangeM = realGlideRange;

                float physMax = realGlideRange * (isCustom ? 1.02f : (IsClusterCarrier(info) ? 0.85f : 0.88f)) * physRangeScale;
                if (!isCustom && target.rb != null)
                {
                    float tgtSpdH = new Vector2(target.rb.linearVelocity.x, target.rb.linearVelocity.z).magnitude;
                    float movingCap = ComputeMovingGlideCapMeters(tgtSpdH, acSpeed);
                    if (movingCap < physMax) physMax = movingCap;
                }
                if (physMax <= 100f) return false;
                maxM = Mathf.Min(maxM, physMax);
                return dist <= maxM;
            }
            if (info.bomb || IsFlaglessDispenser(info))
            {
                Vector3 acPos = ac.transform.position;
                Vector3 acVel = ac.rb != null ? ac.rb.linearVelocity : ac.transform.forward * acSpeed;
                Vector3 targetPos = target.transform.position;

                // Free-fall cluster dispensers need real altitude for the submunitions to
                // separate and stabilize before impact.
                if (((info.bomb && IsClusterCarrier(info)) || IsFlaglessDispenser(info)) && acAlt < 220f)
                {
                    rejectedLowAlt = true;
                    return false;
                }

                if (!EstimateBombCcip(acPos, acVel, ac.transform.forward, acAltAsl, targetPos.y, info, meta.PrefabMissile, out Vector3 ccipPos, out float tof, meta.PrefabMass, meta.PrefabFinArea))
                {
                    rejectedCcip = true;
                    return false;
                }

                Vector3 leadPos = targetPos + (target.rb != null ? target.rb.linearVelocity * (tof * 0.65f) : Vector3.zero);

                // Horizontal XZ release geometry: alongErr < 0 means the ballistic CCIP still lands
                // SHORT of the target (a guided bomb must glide forward to reach it).
                Vector2 tH = new Vector2(leadPos.x - acPos.x, leadPos.z - acPos.z);
                Vector2 cH = new Vector2(ccipPos.x - acPos.x, ccipPos.z - acPos.z);
                float tDistH = tH.magnitude;
                Vector2 cRel = cH - tH;
                float alongErr;
                float latErr;
                if (tDistH > 1f)
                {
                    Vector2 tDir = tH / tDistH;
                    alongErr = Vector2.Dot(cRel, tDir);
                    latErr = Mathf.Abs(cRel.x * (-tDir.y) + cRel.y * tDir.x);
                }
                else
                {
                    alongErr = cRel.magnitude;
                    latErr = cRel.magnitude;
                }

                float dx = ccipPos.x - leadPos.x;
                float dz = ccipPos.z - leadPos.z;
                float ccipErr = Mathf.Sqrt(dx * dx + dz * dz);
                float ccipTravelM = new Vector2(ccipPos.x - acPos.x, ccipPos.z - acPos.z).magnitude;
                // Signed along-track miss (negative = the CCIP still falls short): shown next
                // to the bomb cue so the pilot sees how far the release still is.
                ccipShortM = alongErr;

                // A bomb is "guided" only when it really is: laser-guided flag, glide flag, or a
                // real seeker on its prefab. The old name-token guess (pab/gpo/pgm/cbo/gs25) treated
                // plain free-fall bombs as guided and released them kilometres early.
                bool isGuidedBomb = info.laserGuided || info.glideBomb || meta.PrefabHasGuidanceSeeker;
                float releaseTol = 0f;

                float tolScale = Mathf.Clamp(bombTolScale, 0.75f, 1.85f);
                if (isGuidedBomb)
                {
                    // Guided bombs: tight baseline scaled by adaptive hit-rate learning (widens when hits succeed).
                    float tol = Mathf.Clamp((45f + tof * 14f) * tolScale, 55f, 360f);
                    releaseTol = tol;
                    practicalRangeM = ccipTravelM + tol;
                    if (IsCcipOutOfForwardReach(alongErr, tol))
                    {
                        rejectedCcip = false;
                        return false;
                    }
                    if (alongErr > tol || latErr > tol * 1.8f)
                    {
                        rejectedCcip = true;
                        return false;
                    }
                }
                else
                {
                    // Unguided free-fall / parabolic-toss bombs: start around a tight ~20m ballistic
                    // margin and let adaptive learning widen it when hits are confirmed (or tighten on misses).
                    float tol = Mathf.Clamp((20f + tof * 6f) * tolScale, 22f, 165f);
                    releaseTol = tol;
                    practicalRangeM = ccipTravelM + tol;
                    if (IsCcipOutOfForwardReach(alongErr, tol))
                    {
                        rejectedCcip = false;
                        return false;
                    }
                    if (ccipErr > tol)
                    {
                        rejectedCcip = true;
                        return false;
                    }
                }

                if (logCcip && Time.time >= _nextBombLog)
                {
                    _nextBombLog = Time.time + 1f;
                    SalvoPlugin.Logger.LogInfo(
                        $"[SALVO] bomb ccip: {meta.ShortName} alt={acAlt:0} m asl={acAltAsl:0} spd={acSpeed:0} d={dist:0} tof={tof:0.0}s along={alongErr:0} m lat={latErr:0} m tol={releaseTol:0} m guided={isGuidedBomb}");
                }

                return true;
            }

            if (prefabM != null)
            {
                try
                {
                    float relSpd = 0f;
                    if (target.rb != null && dist > 1f)
                    {
                        Vector3 dir = (target.transform.position - ac.transform.position) / dist;
                        relSpd = Mathf.Max(0f, Vector3.Dot(target.rb.linearVelocity, dir));
                    }
                    float kin = prefabM.CalcRange(acSpeed, acAltAsl, tgtAltAsl, dist, relSpd, out float nez);
                    if (kin > 500f && !float.IsNaN(kin) && !float.IsInfinity(kin))
                    {
                        float physMax = kin * (isCustom ? 1.08f : 0.94f) * physRangeScale;
                        if (physMax <= minM) return false;
                        maxM = Mathf.Min(maxM, physMax);
                    }

                    // Radar BVR aspect gate: a beaming (70-110 deg) or cold target can
                    // notch/outrun the missile, so only shoot inside the real NEZ.
                    if (target is Aircraft && meta.IsRadarBvrAam &&
                        target.rb != null && target.rb.linearVelocity.sqrMagnitude > 2500f)
                    {
                        if (float.IsNaN(nez) || float.IsInfinity(nez) || nez < 0f) nez = 0f;
                        Vector3 tVel = target.rb.linearVelocity;
                        Vector3 toUs = (ac.transform.position - target.transform.position).normalized;
                        float aspectDot = Vector3.Dot(tVel.normalized, toUs);
                        bool hasNez = nez > 1f;
                        float beamLimit = hasNez ? Mathf.Max(nez * 0.62f, 800f) : 4500f;
                        float coldLimit = hasNez ? Mathf.Max(nez * 0.95f, 800f) : 4000f;
                        if (Mathf.Abs(aspectDot) < 0.34f)
                        {
                            if (dist > beamLimit) { rejectedBeaming = true; return false; }
                        }
                        else if (aspectDot <= -0.34f)
                        {
                            if (dist > coldLimit) return false;
                        }
                    }
                }
                catch { }
            }

            return dist <= maxM;
        }

        private static WsoIntentIcon ResolveIdleIntentIcon(int totalReadyAmmo, int bestCueKind, int rejAngle, int rejSalvo, int rejLaser, int rejRange, int rejIr = 0, int rejSpeed = 0)
        {
            if (totalReadyAmmo <= 0) return WsoIntentIcon.RtbWinchester;
            if (bestCueKind == 2 || bestCueKind == 9) return WsoIntentIcon.ClimbLoft;
            if (bestCueKind == 4 || bestCueKind == 8) return WsoIntentIcon.AlignNose;
            if (bestCueKind == 10) return WsoIntentIcon.ClosingRange;
            if (bestCueKind == 5) return WsoIntentIcon.HoldSalvo;
            if (bestCueKind == 1 || bestCueKind == 3) return WsoIntentIcon.ClosingRange;
            if (rejAngle > 0) return WsoIntentIcon.AlignNose;
            if (rejSpeed > 0) return WsoIntentIcon.ClosingRange;
            if (rejSalvo > 0 || rejLaser > 0 || rejIr > 0) return WsoIntentIcon.HoldSalvo;
            if (rejRange > 0) return WsoIntentIcon.ClosingRange;
            return WsoIntentIcon.Standby;
        }

        private static void OfferCue(ref string text, ref int level, ref float rank, int lvl, float rankVal, string txt)
        {
            if (lvl < level) return;
            if (lvl == level && rankVal <= rank) return;
            text = txt;
            level = lvl;
            rank = rankVal;
        }

        private static int CheckAngleAndKinematics(
            WeaponStation ws,
            WeaponInfo info,
            in WeaponMeta meta,
            Unit target,
            TargetCategory cat,
            int effectiveLayers,
            WsoAdaptiveLearner learner,
            Vector3 toTarget,
            Vector3 acFwd,
            Vector3 acVelDir,
            float acSpeed,
            float acAlt,
            bool learnAngle,
            out float offBoresightDeg)
        {
            offBoresightDeg = 0f;
            var req = info.targetRequirements;
            // Cruise/strategic missiles: real game minOwnerSpeed (ALM-C450/ALND-4 = 150 m/s) or
            // conservative cruise floor, plus low-altitude / low-dive release safety.
            if (!CanSafelyLaunchCruise(info, meta, acSpeed, acAlt, acVelDir)) return 4;
            if (req.minOwnerSpeed > 0.5f && acSpeed < req.minOwnerSpeed) return 4;

            float tgtAlt = target.radarAlt;
            if (req.minAltitude > 0.1f && tgtAlt < req.minAltitude) return 3;
            if (req.maxAltitude > 1f && tgtAlt > req.maxAltitude) return 3;
            if (req.maxSpeed > 1f && target.rb != null && target.rb.linearVelocity.magnitude > req.maxSpeed) return 3;

            Vector3 aimDir = acFwd;
            float coneLimit = 180f;
            if (ws.GetFiringConeDirection(out Vector3 coneDir, out float coneAngle) && coneAngle > 1f)
            {
                aimDir = coneDir;
                coneLimit = coneAngle;
            }

            float angleDeg = Vector3.Angle(toTarget, aimDir);
            float velAngle = Vector3.Angle(toTarget, acVelDir);
            Vector3 toTargetXZ = new Vector3(toTarget.x, 0f, toTarget.z);
            Vector3 velDirXZ = new Vector3(acVelDir.x, 0f, acVelDir.z);
            Vector3 aimDirXZ = new Vector3(aimDir.x, 0f, aimDir.z);
            float horizVelAngle = (toTargetXZ.sqrMagnitude > 0.01f && velDirXZ.sqrMagnitude > 0.01f)
                ? Vector3.Angle(toTargetXZ, velDirXZ)
                : velAngle;
            float horizAimAngle = (toTargetXZ.sqrMagnitude > 0.01f && aimDirXZ.sqrMagnitude > 0.01f)
                ? Vector3.Angle(toTargetXZ, aimDirXZ)
                : angleDeg;
            offBoresightDeg = (info.glideBomb || info.bomb || IsFlaglessDispenser(info)) ? horizVelAngle : angleDeg;
            string wk = meta.Key;

            if (info.glideBomb)
            {
                float distKm = toTarget.magnitude * 0.001f;
                float baseLim = Mathf.Lerp(11f, 28f, Mathf.Clamp01((distKm - 1.5f) / 10f));
                float lim = (learner != null && learnAngle) ? learner.AdjustMaxAngle(wk, cat, effectiveLayers, baseLim) : baseLim;
                if (horizVelAngle > lim || horizAimAngle > lim + 5f) return 1;
                if (acAlt < 140f) return 3;
                return 0;
            }
            if (info.laserGuided)
            {
                // Laser rockets have limited maneuverability and the game's own launch rule is
                // "aim at the target" (AGR-18/24 align = 8 deg). Never widen this to 18-34 deg:
                // the learner may only tighten it further after real misses.
                float baseLim = LaserConeBase(info);
                float learned = (learner != null && learnAngle) ? learner.GetLearnedMaxAngle(wk, cat, effectiveLayers) : 0f;
                float lim = ResolveLaserCone(baseLim, learned);
                if (angleDeg > lim) return 1;
                return 0;
            }
            if (req.minAlignment > 0.5f)
            {
                float lim = (learner != null && learnAngle) ? learner.AdjustMaxAngle(wk, cat, effectiveLayers, req.minAlignment) : req.minAlignment;
                // Heat-seekers use the game's real alignment: flare/evasion misses must not
                // narrow the cone. Long-range BVR keeps a wide minimum cone so far shots are
                // not blocked by one off-axis miss.
                if (meta.IsIrAam) lim = req.minAlignment;
                else if (info.targetRequirements.maxRange >= 25000f) lim = Mathf.Max(lim, 22f);
                if (angleDeg > lim) return 1;
            }
            else if (info.boresight)
            {
                float lim = (learner != null && learnAngle) ? learner.AdjustMaxAngle(wk, cat, effectiveLayers, 20f) : 20f;
                if (angleDeg > lim) return 1;
            }
            else if ((info.bomb && !info.glideBomb) || IsFlaglessDispenser(info))
            {
                float distKm = toTarget.magnitude * 0.001f;
                float fallT = Mathf.Sqrt(2f * Mathf.Max(100f, acAlt) / 9.81f);
                bool guidedOrCluster = info.laserGuided || IsClusterCarrier(info) || IsFlaglessDispenser(info) || GetPrefabMissile(info) != null;
                float baseLim = guidedOrCluster
                    ? Mathf.Clamp(12f + distKm * 2.4f + fallT * 0.55f, 14f, 34f)
                    : Mathf.Clamp(6f + distKm * 2.2f + fallT * 0.45f, 9f, 28f);
                float lim = (learner != null && learnAngle) ? learner.AdjustMaxAngle(wk, cat, effectiveLayers, baseLim) : baseLim;
                if (guidedOrCluster) lim = Mathf.Max(lim, 16f);
                if (horizVelAngle > lim) return 1;
                float minBombAlt = IsClusterCarrier(info) ? 220f : 120f;
                if (acAlt < minBombAlt) return 3;
            }
            else if (!info.overHorizon)
            {
                float defLim = Mathf.Min(coneLimit, 75f);
                float lim = (learner != null && learnAngle) ? learner.AdjustMaxAngle(wk, cat, effectiveLayers, defLim) : defLim;
                if (meta.IsIrAam) lim = defLim;
                else if (info.targetRequirements.maxRange >= 25000f) lim = Mathf.Max(lim, 22f);
                if (angleDeg > lim) return 1;
            }

            return 0;
        }

        private static bool IsCruiseMissile(WeaponInfo info)
        {
            if (info == null || info.glideBomb || info.bomb || info.effectiveness.antiRadar > 0.5f) return false;
            string wk = WsoDoctrineStore.WeaponKey(info).ToLowerInvariant();
            if (wk.Contains("piledriver") || wk.Contains("tusko") || wk.Contains("scimitar") || wk.Contains("scythe")) return false;
            return wk.Contains("agm-99") || wk.Contains("ashm-300") || wk.Contains("alm-c450") ||
                   (info.overHorizon && info.targetRequirements.maxRange >= 40000f && !IsAam(info));
        }

        // 14-point Terrain-Masking & Valley-Descent Corridor Analyzer for Low-Altitude Cruise Missiles:
        // Cached every 2.0s per target -> near-zero CPU cost, huge boost to AGM-99 / AShM-300 / ALM-C450 survivability!
        private CruiseCorridorEval EvaluateCruiseCorridor(Vector3 fromPos, Unit target, IReadOnlyList<WsoMapOverlay.ThreatBubble> bubbles)
        {
            float now = Time.time;
            Vector3 toPos = target.transform.position;
            Vector3 seg = toPos - fromPos;
            float totalDist = Mathf.Max(100f, new Vector2(seg.x, seg.z).magnitude);

            // Cache freshness scales with the actual flight path (8% drift), not a fixed metre count.
            float maxDrift = totalDist * 0.08f;
            if (_cruiseCorridorCache.TryGetValue(target.persistentID, out var cached) &&
                (now - cached.Timestamp) < 2.0f &&
                (cached.EvalFromPos - fromPos).sqrMagnitude < maxDrift * maxDrift)
            {
                return cached;
            }
            // Cap corridor raycast evaluations at max 2 per tick.
            if (_corridorEvalsThisTick >= 2)
            {
                return new CruiseCorridorEval { Quality = 1.0f, Deferred = true };
            }
            _corridorEvalsThisTick++;
            float seaY = Datum.LocalSeaY;
            float acAltAsl = Mathf.Max(0f, fromPos.y - seaY);
            int mask = PhysicsLayers.StaticsMask;

            const int N = 14;
            float maxAaElev = 0f;
            float minAaElev = 9999f;
            float prevElev = -1f;
            float aaRoughAccum = 0f;
            int aaSamples = 0;

            float earlyElevSum = 0f;
            int earlySamples = 0;
            float earlyMinElev = 9999f;
            float midRidgeElev = 0f;

            float firstAaDist = totalDist * 0.72f;
            bool foundAaOnPath = false;

            for (int i = 1; i <= N; i++)
            {
                float t = i / (float)(N + 1);
                float sx = fromPos.x + seg.x * t;
                float sz = fromPos.z + seg.z * t;
                float distAlong = totalDist * t;

                float elev = 0f;
                Vector3 topPt = new Vector3(sx, seaY + 3500f, sz);
                Vector3 botPt = new Vector3(sx, seaY - 25f, sz);
                if (Physics.Linecast(topPt, botPt, out RaycastHit hit, mask))
                    elev = Mathf.Max(0f, hit.point.y - seaY);

                bool inAa = false;
                if (bubbles != null && bubbles.Count > 0)
                {
                    for (int b = 0; b < bubbles.Count; b++)
                    {
                        var bb = bubbles[b];
                        if (bb.Unit == null || bb.Unit.disabled) continue;
                        float r = bb.InterceptRangeMeters;
                        if (r < 1f) continue;
                        Vector3 bp = bb.Unit.transform.position;
                        float dx = sx - bp.x;
                        float dz = sz - bp.z;
                        if (dx * dx + dz * dz <= r * r)
                        {
                            inAa = true;
                            if (!foundAaOnPath)
                            {
                                foundAaOnPath = true;
                                firstAaDist = distAlong;
                            }
                            break;
                        }
                    }
                }

                if (t <= 0.45f)
                {
                    earlyElevSum += elev;
                    earlySamples++;
                    if (elev < earlyMinElev) earlyMinElev = elev;
                }
                else if (t <= 0.75f && elev > midRidgeElev)
                {
                    midRidgeElev = elev;
                }

                if (inAa || t >= 0.45f)
                {
                    if (elev > maxAaElev) maxAaElev = elev;
                    if (elev < minAaElev) minAaElev = elev;
                    if (prevElev >= 0f) aaRoughAccum += Mathf.Abs(elev - prevElev);
                    aaSamples++;
                }
                prevElev = elev;
            }

            float avgEarlyElev = earlySamples > 0 ? (earlyElevSum / earlySamples) : 0f;
            float aaRough = aaSamples > 1 ? (aaRoughAccum / (aaSamples - 1)) : 0f;

            // Valley / Ravine Drop Detection: early corridor dips into a low valley/sea behind higher terrain
            bool hasValley = (earlyMinElev < avgEarlyElev - 75f) ||
                             (midRidgeElev > earlyMinElev + 110f && maxAaElev < 180f);

            // Descent Run-in: can the cruise missile drop from aircraft altitude down to sea-skim BEFORE hitting outer AA?
            float altToLose = Mathf.Max(0f, acAltAsl - (avgEarlyElev + 45f));
            float neededDescentDist = altToLose * 4.5f;
            float descentRatio = neededDescentDist > 100f ? (firstAaDist / neededDescentDist) : 2.0f;

            bool ridgeExposed = maxAaElev > 240f || (maxAaElev > 150f && aaRough > 90f);
            bool tooHighForAa = foundAaOnPath && altToLose > 450f && descentRatio < 0.55f;

            // Corridor quality multiplier (rewards flat sea-skimming & ravine masking, penalizes exposed hills)
            float quality = 1.0f;
            if (maxAaElev < 45f && aaRough < 25f) quality = 1.40f;          // Flat sea / plain -> 6-10m sea-skimming!
            else if (maxAaElev < 110f && aaRough < 55f) quality = 1.15f;    // Gentle low terrain
            else if (ridgeExposed) quality = 0.50f;                         // High ridge pops missile up to 300-500m!
            else quality = 0.85f;

            if (hasValley) quality *= 1.20f;
            if (tooHighForAa && !hasValley) quality *= 0.60f;
            quality = Mathf.Clamp(quality, 0.45f, 1.50f);

            var eval = new CruiseCorridorEval
            {
                Timestamp = now,
                EvalFromPos = fromPos,
                Quality = quality,
                RidgeExposed = ridgeExposed,
                TooHighForAa = tooHighForAa,
                HasValleyMask = hasValley
            };
            if (_cruiseCorridorCache.Count > 128)
            {
                // Prune expired / oldest entries instead of clearing the entire cache at once.
                _pruneBuffer.Clear();
                foreach (var kv in _cruiseCorridorCache)
                {
                    if ((now - kv.Value.Timestamp) > 6.0f)
                        _pruneBuffer.Add(kv.Key);
                }
                for (int i = 0; i < _pruneBuffer.Count; i++)
                    _cruiseCorridorCache.Remove(_pruneBuffer[i]);

                // If still over cap, evict oldest entries down to ~96.
                while (_cruiseCorridorCache.Count > 96)
                {
                    PersistentID oldestKey = default;
                    float oldestTs = float.MaxValue;
                    bool found = false;
                    foreach (var kv in _cruiseCorridorCache)
                    {
                        if (kv.Value.Timestamp < oldestTs)
                        {
                            oldestTs = kv.Value.Timestamp;
                            oldestKey = kv.Key;
                            found = true;
                        }
                    }
                    if (!found) break;
                    _cruiseCorridorCache.Remove(oldestKey);
                }
            }
            _cruiseCorridorCache[target.persistentID] = eval;
            return eval;
        }

        // Zero-alloc 6-segment sampled trajectory terrain clearance for glide bombs and
        // cluster carriers (incl. flagless dispensers). Models the true shallow glide slope
        // down to target elevation (+10 m) plus a dedicated terminal cliff check so ridges
        // directly in front of the target block release.
        // Cached 1.0 s per target (600 m drift guard), hard-capped at 4 evals per tick.
        // Real ballistic path samples for free-fall / lobbed bombs (see WsoBombBallistics.SampleBombPath).
        private readonly Vector3[] _ballisticPathSamples = new Vector3[24];
        private readonly List<(PersistentID, int)> _trajPruneBuffer = new List<(PersistentID, int)>(32);

        private bool CheckTrajectoryTerrainClearance(
            Vector3 acPos,
            Vector3 acVel,
            Vector3 targetPos,
            WeaponInfo info,
            PersistentID targetId,
            out bool deferred,
            Missile prefabMissile = null,
            float prefabMass = 0f,
            float prefabFinArea = 0f,
            Vector3 acFwd = default,
            float acAltAsl = float.NaN,
            Unit targetUnit = null)
        {
            deferred = false;
            float now = Time.time;
            bool glide = info != null && info.glideBomb;
            // Key by target AND weapon instance so two different bomb stations never share clearance.
            var cacheKey = (targetId, info != null ? info.GetInstanceID() : 0);
            bool hasExisting = _trajClearanceCache.TryGetValue(cacheKey, out var cached) &&
                               (now - cached.Timestamp) < 1.0f &&
                               (cached.FromPos - acPos).sqrMagnitude < 600f * 600f;
            if (hasExisting)
            {
                if (glide && cached.HasGlide) return cached.ClearGlide;
                if (!glide && cached.HasBallistic) return cached.ClearBallistic;
            }

            // Budget exhausted: defer the candidate (skip it this tick, no terrain reject,
            // and never cache the skipped result).
            if (_trajEvalsThisTick >= 4)
            {
                deferred = true;
                return true;
            }
            _trajEvalsThisTick++;

            // Free-fall / dispenser: follow the REAL ballistic trajectory (real drag, lob apex,
            // altitude/speed/dive) so a bomb lobbed over a ridge is accepted when the arc clears
            // and rejected when it flies into the ridge.
            if (!glide)
            {
                int maskB = PhysicsLayers.StaticsMask;
                if (acFwd.sqrMagnitude < 0.01f) acFwd = acVel.sqrMagnitude > 1f ? acVel.normalized : Vector3.up;
                float altAsl = float.IsNaN(acAltAsl) ? acPos.y : acAltAsl;
                // Impact altitude lifted above target ground so the last sample never sits inside
                // the terrain surface itself; the target's own colliders are ignored (bomb is FOR it).
                int n = WsoBombBallistics.SampleBombPath(
                    acPos, acVel, acFwd, altAsl, targetPos.y, info, prefabMissile,
                    _ballisticPathSamples, prefabMass, prefabFinArea);
                bool clearB = true;
                if (n >= 2)
                {
                    Vector3 prevB = _ballisticPathSamples[0] + Vector3.up * 4f;
                    for (int i = 1; i < n; i++)
                    {
                        Vector3 nextB = _ballisticPathSamples[i] + Vector3.up * 4f;
                        if (Physics.Linecast(prevB, nextB, out RaycastHit hitB, maskB))
                        {
                            Unit hitUnit = hitB.collider != null ? hitB.collider.GetComponentInParent<Unit>() : null;
                            bool ownTargetHit = targetUnit != null && hitUnit == targetUnit;
                            if (!ownTargetHit && hitB.collider != null &&
                                (hitB.point - targetPos).sqrMagnitude < 625f &&
                                hitB.collider.GetComponentInParent<Building>() != null)
                                ownTargetHit = true;
                            if (!ownTargetHit)
                            {
                                clearB = false;
                                break;
                            }
                        }
                        prevB = nextB;
                    }
                }
                StoreTrajCache(cacheKey, hasExisting, cached, now, acPos, glide, clearB);
                return clearB;
            }

            Vector3 p0 = acPos + Vector3.up * 12f;
            Vector3 p1 = new Vector3(targetPos.x, targetPos.y, targetPos.z);

            // Free-fall / dispenser: mild ballistic apex proportional to upward release velocity.
            // Glide: real shallow glide slope (only mild climb if aircraft is pitching up; never a fake +420 m loft).
            float ballisticApex = Mathf.Max(0f, acVel.y) * 1.5f + 25f;
            float glideClimb = glide ? Mathf.Clamp(acVel.y * 1.2f, 0f, 55f) : 0f;

            int mask = PhysicsLayers.StaticsMask;
            Vector3 prev = p0;
            bool clear = true;
            RaycastHit hit;
            for (int i = 0; i < 6; i++)
            {
                float t = (i + 1) / 6f;
                Vector3 pt = Vector3.Lerp(p0, p1, t);
                if (glide)
                    pt.y += glideClimb * Mathf.Sin(Mathf.PI * t);
                else
                    pt.y += ballisticApex * Mathf.Sin(Mathf.PI * t);

                if (Physics.Linecast(prev, pt, out hit, mask))
                {
                    clear = false;
                    break;
                }
                prev = pt;
            }

            // Terminal cliff/ridge check for glide bombs: verify the final 15% approach directly into target + 6 m.
            if (clear && glide)
            {
                Vector3 finalApproach = Vector3.Lerp(p0, p1, 0.85f);
                finalApproach.y = Mathf.Max(finalApproach.y, targetPos.y + 18f);
                Vector3 impactPt = new Vector3(targetPos.x, targetPos.y, targetPos.z);
                if (Physics.Linecast(finalApproach, impactPt, out hit, mask))
                {
                    Unit hitUnit = hit.collider != null ? hit.collider.GetComponentInParent<Unit>() : null;
                    bool ownTargetHit = targetUnit != null && hitUnit == targetUnit;
                    if (!ownTargetHit && hit.collider != null &&
                        (hit.point - targetPos).sqrMagnitude < 625f &&
                        hit.collider.GetComponentInParent<Building>() != null)
                        ownTargetHit = true;
                    if (!ownTargetHit) clear = false;
                }
            }

            StoreTrajCache(cacheKey, hasExisting, cached, now, acPos, glide, clear);
            return clear;
        }

        private void StoreTrajCache((PersistentID, int) cacheKey, bool hasExisting, TrajClearanceCache cached, float now, Vector3 acPos, bool glide, bool clear)
        {
            if (_trajClearanceCache.Count > 128)
            {
                _trajPruneBuffer.Clear();
                foreach (var kv in _trajClearanceCache)
                    if ((now - kv.Value.Timestamp) > 4.0f) _trajPruneBuffer.Add(kv.Key);
                for (int i = 0; i < _trajPruneBuffer.Count; i++) _trajClearanceCache.Remove(_trajPruneBuffer[i]);
                if (_trajClearanceCache.Count > 160) _trajClearanceCache.Clear();
            }
            TrajClearanceCache entry = hasExisting ? cached : new TrajClearanceCache { Timestamp = now, FromPos = acPos };
            if (glide) { entry.HasGlide = true; entry.ClearGlide = clear; }
            else { entry.HasBallistic = true; entry.ClearBallistic = clear; }
            entry.Timestamp = now;
            entry.FromPos = acPos;
            _trajClearanceCache[cacheKey] = entry;
        }

        // Dynamic Salvo Sizing: small weapons start at a minimum of 2 (GS25 always 2), everything else at 1,
        // then scales up adaptively via WsoAdaptiveLearner while strictly honoring any per-weapon [min, max] rule.
        private int ComputeMaxSalvo(Unit target, TargetCategory cat, WeaponInfo info, in WeaponMeta meta, int aaSalvoBonus, int tgtOverlaps, int pathLayers, bool isMassBay, WsoAdaptiveLearner learner, WsoDoctrineStore store, string activePresetId)
        {
            if (target is Missile) return 2;

            int defaultMin = WsoDoctrineStore.GetDefaultMinSalvo(info);
            int minSalvo = defaultMin;
            int maxSalvoCap = WsoDoctrineStore.DefaultMaxSalvo;
            bool isCustomSalvo = false;
            if (store != null)
                store.GetWeaponSalvo(activePresetId, info, out minSalvo, out maxSalvoCap, out isCustomSalvo);

            // Laser-guided rockets/bombs: one missile per target at a time (sequential lasing, Wave 12),
            // except small laser rockets (defaultMin 2) or an explicit custom [min, max] rule.
            if (info != null && info.laserGuided && !isCustomSalvo && defaultMin <= 1)
                return 1;

            if (!isCustomSalvo && cat == TargetCategory.LogisticsOther)
            {
                if (!isMassBay && info != null && info.costPerRound > 0.5f) return 0;
                return defaultMin;
            }

            int layers = Mathf.Max(tgtOverlaps, pathLayers);
            int salvo;

            if (isCustomSalvo)
            {
                // Persistent user [min, max] rule: start at minSalvo, allow AI to scale up only inside [min, max].
                salvo = minSalvo;
                if (learner != null && LearnSalvoEnabled && maxSalvoCap > minSalvo)
                    salvo = learner.AdjustSalvo(meta.Key, cat, layers, salvo, isMassBay, minSalvo, maxSalvoCap);
                return Mathf.Clamp(salvo, minSalvo, maxSalvoCap);
            }

            // Smart default floor (2 for small weapons, 1 for everything else); AI may scale up on misses/interceptions.
            salvo = defaultMin;
            int cap = isMassBay ? WsoDoctrineStore.SalvoHardCap : maxSalvoCap;
            if (learner != null && LearnSalvoEnabled)
                salvo = learner.AdjustSalvo(meta.Key, cat, layers, salvo, isMassBay, defaultMin, cap);

            if (IsClusterCarrier(info))
            {
                int clusterCap = layers >= 2 ? 2 : 1;
                if (clusterCap < defaultMin) clusterCap = defaultMin;
                if (salvo > clusterCap) salvo = clusterCap;
            }
            return Mathf.Clamp(salvo, defaultMin, Mathf.Max(cap, defaultMin));
        }

        // Minimum combined salvo required before committing into an AA umbrella (prevents futile 1-2 missile trickling)
        private static int ComputeMinCommitSalvo(TargetCategory cat, WeaponInfo info, in WeaponMeta meta, int effectiveLayers, int maxSalvo)
        {
            Missile pm = GetPrefabMissile(info);
            float rcs = (pm != null && pm.definition != null) ? pm.definition.radarSize : 0.05f;
            bool stealthOrExo = rcs <= 0.005f || meta.IsPiledriver;

            if (stealthOrExo)
                return effectiveLayers >= 4 ? 3 : (cat == TargetCategory.SamRadarAA || cat == TargetCategory.Ship ? 2 : 1);

            if (effectiveLayers >= 4) return Mathf.Min(maxSalvo, 5);
            if (effectiveLayers == 3) return Mathf.Min(maxSalvo, 4);
            if (effectiveLayers == 2) return Mathf.Min(maxSalvo, 3);
            if (cat == TargetCategory.SamRadarAA || cat == TargetCategory.Ship) return 2;
            return 1;
        }

        // Role-based weapon specialty matching (straight from Nuclear Option 0.35 weapon descriptions!)
        private static float ComputeWeaponRoleSpecialty(WeaponInfo info, in WeaponMeta meta, Unit target, TargetCategory cat, int nearbyCluster)
        {
            if (info == null || target == null) return 1f;
            var def = target.definition;

            // ARAD-45 / ARAD-116 -> prioritize actively emitting radars; save ARAD when radar is dark.
            if (meta.IsAntiRadar)
            {
                if (IsActivelyEmittingRadar(target)) return 2.8f;
                if (def != null && def.typeIdentity.radar > 0.25f) return 0.75f;
                return 0.45f;
            }
            // Dedicated Anti-Ship missiles (AGM-99, AShM-300) -> Ships
            if (meta.IsAgm99OrAshm300)
            {
                if (target is Ship) return 2.6f;
                return 0.65f;
            }
            // Bunker buster (GPO-2P Auger) -> Hardened shelters/bunkers (armor >= 7)
            if (meta.IsAuger)
            {
                if (def != null && def.armorTier >= 7f) return 2.6f;
                if (target is Building) return 1.6f;
                return 0.6f;
            }
            // Cluster munitions (any carrier detected by prefab/submunitions) -> grouped convoys
            if (IsClusterCarrier(info))
            {
                if (nearbyCluster >= 4) return 2.6f;
                if (nearbyCluster == 3) return 2.2f;
                if (nearbyCluster == 2) return 1.5f;
            }
            // Anti-armor specialists (ATP-1, AGM-68, PAB-250) -> Heavy MBTs
            if (cat == TargetCategory.HeavyArmor && meta.IsAntiArmorSpecialist)
                return 1.7f;

            return 1f;
        }

        // Dynamic convoy clustering from real unit footprints (obstacleRadius/maxRadius), not a fixed metre radius.
        // Greedy proximity clusters with a physical span cap: a chain of vehicles can never merge the whole
        // front line or a base into one "convoy" (which would starve them of cluster bombs).
        private void BuildConvoyClusters(IReadOnlyList<WsoMapOverlay.ThreatBubble> bubbles)
        {
            _convoyClusters.Clear();
            _convoyOf.Clear();
            _convoyUnits.Clear();

            for (int i = 0; i < _candidates.Count; i++)
                if (_candidates[i].LiveTracked && _candidates[i].Unit is GroundVehicle)
                    _convoyUnits.Add(_candidates[i].Unit);

            for (int i = 0; i < _convoyUnits.Count; i++)
            {
                Unit u = _convoyUnits[i];
                Vector3 pos = u.transform.position;
                float r = Mathf.Max(u.obstacleRadius, u.maxRadius);
                float val = u.definition != null ? u.definition.value : 1f;

                int best = -1;
                float bestDist = float.MaxValue;
                for (int c = 0; c < _convoyClusters.Count; c++)
                {
                    var cc = _convoyClusters[c];
                    float avgR = cc.RadiusSum / Mathf.Max(1, cc.Count);
                    float link = (r + avgR) * 4f;
                    if (link < 1f) continue;
                    float d = Vector3.Distance(pos, cc.Centroid);
                    if (d > link) continue;
                    if (cc.Span > link * 5f) continue; // physical span cap stops runaway chaining
                    if (d < bestDist) { bestDist = d; best = c; }
                }

                if (best < 0)
                {
                    int poolIdx = _convoyClusters.Count;
                    while (_convoyMemberPool.Count <= poolIdx)
                        _convoyMemberPool.Add(new List<PersistentID>(8));
                    var members = _convoyMemberPool[poolIdx];
                    members.Clear();
                    members.Add(u.persistentID);

                    _convoyClusters.Add(new ConvoyCluster
                    {
                        Count = 1,
                        Centroid = pos,
                        TotalValue = val,
                        Lead = u,
                        LeadValue = val,
                        Category = GetTargetCategory(u),
                        Key = u.persistentID,
                        RadiusSum = r,
                        Span = r,
                        Members = members
                    });
                    _convoyOf[u.persistentID] = poolIdx;
                }
                else
                {
                    var c = _convoyClusters[best];
                    int newCount = c.Count + 1;
                    Vector3 newCentroid = (c.Centroid * c.Count + pos) / newCount;
                    c.Span = Mathf.Max(c.Span, Vector3.Distance(pos, newCentroid) + r);
                    c.Count = newCount;
                    c.Centroid = newCentroid;
                    c.TotalValue += val;
                    c.RadiusSum += r;
                    c.Members.Add(u.persistentID);
                    if (val > c.LeadValue)
                    {
                        c.Lead = u;
                        c.LeadValue = val;
                    }
                    _convoyClusters[best] = c;
                    _convoyOf[u.persistentID] = best;
                }
            }

            for (int c = 0; c < _convoyClusters.Count; c++)
            {
                var cc = _convoyClusters[c];
                cc.AaDensity = CountAaCovering(cc.Centroid, bubbles);
                _convoyClusters[c] = cc;
            }

            if (_convoySalvoUntil.Count > 64)
            {
                _pruneBuffer.Clear();
                foreach (var kv in _convoySalvoUntil)
                    if (kv.Value <= Time.time) _pruneBuffer.Add(kv.Key);
                for (int i = 0; i < _pruneBuffer.Count; i++) _convoySalvoUntil.Remove(_pruneBuffer[i]);
            }
        }

        private bool IsConvoyOnCooldown(in ConvoyCluster convoy)
        {
            if (convoy.Members == null)
                return _convoySalvoUntil.TryGetValue(convoy.Key, out float u0) && Time.time < u0;

            float now = Time.time;
            for (int i = 0; i < convoy.Members.Count; i++)
            {
                if (_convoySalvoUntil.TryGetValue(convoy.Members[i], out float until) && now < until)
                    return true;
            }
            return false;
        }

        private static int CountAaCovering(Vector3 pos, IReadOnlyList<WsoMapOverlay.ThreatBubble> bubbles)
        {
            if (bubbles == null) return 0;
            int count = 0;
            for (int i = 0; i < bubbles.Count; i++)
            {
                var b = bubbles[i];
                if (b.Unit == null || b.Unit.disabled) continue;
                float r = b.InterceptRangeMeters;
                if (r < 1f) continue;
                if ((b.Unit.transform.position - pos).sqrMagnitude <= r * r) count++;
            }
            return count;
        }

        // One convoy salvo: 1-3 carrier bombs scaled by real AA density, then personalized by the learner.
        private int ComputeConvoySalvo(ConvoyCluster convoy, WsoAdaptiveLearner learner, WeaponInfo info, int aaSalvoBonus)
        {
            int salvo = Mathf.Clamp(1 + convoy.AaDensity + aaSalvoBonus / 2, 1, 3);
            int floorMin = WsoDoctrineStore.GetDefaultMinSalvo(info);
            if (learner != null && LearnSalvoEnabled)
                salvo = learner.AdjustSalvo(WsoDoctrineStore.WeaponKey(info), convoy.Category, convoy.AaDensity, salvo, true, floorMin, 3);
            return Mathf.Clamp(salvo, 1, 3);
        }

        // Detect cluster carriers by prefab components/fields first, then description as a fallback.
        public static bool IsClusterCarrier(WeaponInfo info)
        {
            if (info == null) return false;
            if (ClusterCarrierCache.TryGetValue(info, out bool cached)) return cached;

            // Single GS-25 submunitions (GS25, Tiny Instrument of Death) are individual small glide bombs,
            // not cluster carriers: their own name/description mentions GS-25 and must not trigger convoy logic.
            string ownKey = (WsoDoctrineStore.WeaponKey(info) ?? "").ToLowerInvariant();
            string ownName = ((info.shortName ?? "") + " " + (info.weaponName ?? "")).ToLowerInvariant();
            if (ownKey.Contains("gs25") || ownKey.Contains("gs-25") || ownName.Contains("gs25") || ownName.Contains("gs-25") ||
                ownName.Contains("tiny instrument") || ownName.Contains("tiod"))
            {
                ClusterCarrierCache[info] = false;
                return false;
            }

            bool result = false;
            try
            {
                if (info.weaponPrefab != null)
                {
                    var comps = info.weaponPrefab.GetComponentsInChildren<MonoBehaviour>(true);
                    for (int i = 0; i < comps.Length; i++)
                    {
                        if (comps[i] == null) continue;
                        string tn = comps[i].GetType().Name.ToLowerInvariant();
                        if (tn.Contains("submun") || tn.Contains("cluster") || tn.Contains("dispenser"))
                        {
                            result = true;
                            break;
                        }
                    }

                    if (!result)
                    {
                        var mi = info.weaponPrefab.GetComponent<Missile>();
                        if (mi != null)
                        {
                            var fields = typeof(Missile).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            for (int i = 0; i < fields.Length; i++)
                            {
                                string fn = fields[i].Name.ToLowerInvariant();
                                if (!(fn.Contains("submun") || fn.Contains("cluster") || fn.Contains("dispens"))) continue;
                                object val = fields[i].GetValue(mi);
                                bool hasClusterVal =
                                    val is bool b ? b :
                                    val is int n ? n > 0 :
                                    val is float f ? f > 0f :
                                    val is System.Collections.ICollection col ? col.Count > 0 :
                                    val != null;
                                if (hasClusterVal) { result = true; break; }
                            }
                        }
                    }
                }
            }
            catch { }

            if (!result && !IsAam(info) && !info.cargo && !info.mountedUnit)
            {
                string text = ((info.description ?? "") + " " + (info.weaponName ?? "") + " " + (info.shortName ?? "")).ToLowerInvariant();
                result = text.Contains("submun") || text.Contains("cluster") ||
                         text.Contains("gbm") || text.Contains("gblr") ||
                         text.Contains("gs25") || text.Contains("gs-25") ||
                         text.Contains("bomblet");
            }

            ClusterCarrierCache[info] = result;
            return result;
        }

        public static bool IsGroundOnlyOrdnance(WeaponInfo info)
        {
            return info != null && (info.bomb || info.glideBomb || IsFlaglessDispenser(info) || IsClusterCarrier(info));
        }

        // Flagless submunition dispenser (e.g. ASD-16 on FS-3 Ternion): a cluster carrier
        // that the game does NOT flag as missile / bomb / glide bomb, so every bomb-specific
        // delivery rule (CCIP, horizontal-only azimuth, sequential drops) must treat it as
        // a free-fall bomb, and its salvo must stay a cluster salvo.
        public static bool IsFlaglessDispenser(WeaponInfo info)
        {
            return info != null && IsClusterCarrier(info) && !info.missile && !info.bomb && !info.glideBomb;
        }

        private static int CountCombinedReadyAmmoForTarget(
            Aircraft ac,
            WsoDoctrineStore store,
            string activePresetId,
            Doctrine doctrine,
            TargetCategory cat,
            Unit target,
            float dist,
            bool hasLaser)
        {
            int total = 0;
            if (ac == null || ac.weaponStations == null || target == null) return 0;
            float tgtVal = target.definition != null ? target.definition.value : 0f;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (ws == null || ws.WeaponInfo == null) continue;
                var info = ws.WeaponInfo;
                var meta = GetWeaponMeta(info);
                if (!meta.IsUsable || !store.IsWeaponAllowed(activePresetId, info)) continue;
                if (ws.SafetyIsOn(ac)) continue;
                if (store.GetWeight(doctrine, activePresetId, cat, info) <= 0.001f) continue;
                if (!CanWeaponTargetUnit(info, meta, target)) continue;
                if (!CanPenetrateArmor(info, target)) continue;
                if (info.laserGuided && !hasLaser) continue;
                if (info.targetRequirements.minValue > 0.5f && target.definition != null && tgtVal < info.targetRequirements.minValue) continue;
                ws.AccountAmmo();
                if (ws.Ammo <= 0) continue;
                float opp = target.definition != null ? target.definition.GetOpportunity(info.effectiveness) : 0f;
                if (opp > 0.05f) total += ws.Ammo;
            }
            return total;
        }

        private void CollectCandidates(Aircraft ac, FactionHQ hq)
        {
            _candidates.Clear();
            _seenBuffer.Clear();

            var mws = ac.GetMissileWarningSystem();
            if (mws != null && mws.knownMissiles != null)
            {
                Vector3 acPos = ac.transform.position;
                for (int i = 0; i < mws.knownMissiles.Count; i++)
                {
                    var mi = mws.knownMissiles[i];
                    if (mi == null || mi.disabled || mi.MissedTarget()) continue;
                    if (IsPlayerMissile(mi, ac) || (hq != null && mi.NetworkHQ == hq)) continue;
                    WeaponInfo mwi = null;
                    try { mwi = mi.GetWeaponInfo(); } catch { }
                    bool isHeavy = mwi != null && (mwi.nuclear || mwi.strategic || mwi.overHorizon);
                    float miDist = Vector3.Distance(mi.transform.position, acPos);
                    if (mi.LosingGround() && !isHeavy && miDist >= 3500f) continue;
                    if (_seenBuffer.Add(mi.persistentID))
                    {
                        _candidates.Add(new Candidate
                        {
                            Unit = mi,
                            LiveTracked = true,
                            TrackAge = 0f,
                            Category = TargetCategory.IncomingMissile,
                            IsPointDefense = false
                        });
                    }
                }
            }

            if (hq.trackingDatabase != null)
            {
                foreach (var kv in hq.trackingDatabase)
                {
                    var ti = kv.Value;
                    if (ti == null) continue;
                    if (!ti.TryGetUnit(out Unit u) || u == null || u.disabled) continue;
                    if (u is PilotDismounted) continue;
                    if (u == ac || u.NetworkHQ == null || u.NetworkHQ == hq) continue;
                    if (u is Missile trackedMi)
                    {
                        if (trackedMi.MissedTarget() || IsPlayerMissile(trackedMi, ac)) continue;
                        if (_seenBuffer.Add(trackedMi.persistentID))
                        {
                            _candidates.Add(new Candidate
                            {
                                Unit = trackedMi,
                                LiveTracked = ti.Observed(),
                                TrackAge = Mathf.Max(0f, Time.timeSinceLevelLoad - ti.lastSpottedTime),
                                Category = TargetCategory.IncomingMissile,
                                IsPointDefense = false
                            });
                        }
                        continue;
                    }
                    if (_seenBuffer.Add(u.persistentID))
                    {
                        var cat = GetTargetCategory(u);
                        _candidates.Add(new Candidate
                        {
                            Unit = u,
                            LiveTracked = ti.Observed(),
                            // lastSpottedTime lives on Time.timeSinceLevelLoad (see game TrackingInfo.UpdateInfo);
                            // mixing clocks here made TrackAge huge after every scene load and blocked all stale tracks.
                            TrackAge = Mathf.Max(0f, Time.timeSinceLevelLoad - ti.lastSpottedTime),
                            Category = cat,
                            IsPointDefense = WsoDoctrineStore.HasPointDefense(u)
                        });
                    }
                }
            }
        }

        // Counts AA units whose REAL weapon envelope actually covers the target
        // (each bubble radius comes from WeaponInfo.targetRequirements.maxRange).
        private static int CountNearbyPointDefense(Unit target, IReadOnlyList<WsoMapOverlay.ThreatBubble> bubbles)
        {
            if (target == null || bubbles == null) return 0;
            int count = 0;
            Vector3 p = target.transform.position;
            for (int i = 0; i < bubbles.Count; i++)
            {
                var b = bubbles[i];
                if (b.Unit == null || b.Unit.disabled || b.Unit == target) continue;
                float r = b.InterceptRangeMeters;
                if (r < 1f) continue;
                if ((b.Unit.transform.position - p).sqrMagnitude <= r * r) count++;
            }
            return count;
        }

        private static int CountMassBombAmmo(Aircraft ac, WsoDoctrineStore store, string activePresetId)
        {
            int n = 0;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (ws != null && ws.WeaponInfo != null && ws.Ammo > 0 &&
                    (ws.WeaponInfo.glideBomb || ws.WeaponInfo.bomb || IsFlaglessDispenser(ws.WeaponInfo)) &&
                    IsUsableWeapon(ws.WeaponInfo) && store.IsWeaponAllowed(activePresetId, ws.WeaponInfo))
                    n += ws.Ammo;
            }
            return n;
        }

        private static int CountTotalUsableAmmo(Aircraft ac, WsoDoctrineStore store, string activePresetId)
        {
            int n = 0;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (ws == null || ws.WeaponInfo == null) continue;
                ws.AccountAmmo();
                if (ws.Ammo > 0 && IsUsableWeapon(ws.WeaponInfo) && store.IsWeaponAllowed(activePresetId, ws.WeaponInfo))
                    n += ws.Ammo;
            }
            return n;
        }

        private static bool CanEngageStaleTrack(WeaponInfo info, Unit target, float distM, float trackAge)
        {
            // Fair-play: never auto-fire on stale/unobserved tracks using live coordinates.
            return false;
        }

        private void UpdateRangeBand(WsoDoctrineStore store, string activePresetId, WeaponInfo wpn, float distM)
        {
            if (wpn == null || distM <= 0f)
            {
                ActiveTargetDistKm = 0f;
                ActiveWeaponMinKm = 0f;
                ActiveWeaponMaxKm = 0f;
                ActiveWeaponCapKm = 0f;
                return;
            }
            store.GetWeaponRangeKm(activePresetId, wpn, out float minKm, out float maxKm, out _, out float capKm, out _);
            ActiveTargetDistKm = distM / 1000f;
            ActiveWeaponMinKm = minKm;
            ActiveWeaponMaxKm = maxKm;
            ActiveWeaponCapKm = capKm;
        }

        // Heat-seeking (IR) AAM classification shared with the adaptive learner and selftests.
        public static bool IsHeatSeekerWeapon(WeaponInfo info)
        {
            if (info == null) return false;
            return GetWeaponMeta(info).IsIrAam;
        }

        // Delegated to WsoMissileIntercept.
        internal static int ComputeIrStaggerPlanned(int plannedSalvo)
            => WsoMissileIntercept.ComputeIrStaggerPlanned(plannedSalvo);

        // The ИГН plate is only actionable when nothing of ours is already on the target:
        // never on the gun-held target (the pilot is already flying at it) or on a target
        // that already has our missile inbound.
        internal static bool ShouldShowIgnoreTag(bool lowValue, bool isEngaged)
        {
            return lowValue && !isEngaged;
        }
    }
}
