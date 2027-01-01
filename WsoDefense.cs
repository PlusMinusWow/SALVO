using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    public struct NotchGuidance
    {
        public bool Active;
        public Vector3 WorldNotchDir;
        public float DegreesToNotch;
        public float NoseDegreesToNotch;
        public bool IsNotched;
        public bool JammerFiring;
    }

    public struct IncomingThreatView
    {
        public Missile Missile;
        public float DistMeters;
        public float Tti;
        public bool IsIr;
        public string Tag;
    }

    public sealed class WsoDefense
    {
        public enum SeekerKind { Unknown = 0, Ir = 1, Sarh = 2, ArhNoHoj = 3, ArhHoj = 4 }

        private static readonly Dictionary<WeaponInfo, SeekerKind> SeekerKindCache = new Dictionary<WeaponInfo, SeekerKind>(64);
        private static readonly Dictionary<WeaponInfo, string> ThreatTagCache = new Dictionary<WeaponInfo, string>(64);
        private static readonly Comparison<IncomingThreatView> ThreatTtiComparer = (a, b) => a.Tti.CompareTo(b.Tti);
        private static readonly FieldInfo ArhHomeOnJamField = typeof(ARHSeeker).GetField("homeOnJam", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public NotchGuidance Notch;
        public int FlareAmmo;
        public bool HasJammer;
        public bool JammerActive;
        public int IncomingIrCount;
        public int IncomingRadarCount;
        public bool UnderAttack => IncomingIrCount > 0 || IncomingRadarCount > 0;
        public float ClosestThreatDist = float.MaxValue;

        public Missile UrgentIrThreat { get; private set; }
        public float UrgentIrTti { get; private set; } = float.MaxValue;
        public Missile UrgentRadarThreat { get; private set; }
        public float UrgentRadarTti { get; private set; } = float.MaxValue;
        public float UrgentRadarDist { get; private set; } = float.MaxValue;

        public string LastThreatName { get; private set; } = "";
        public string LastThreatOwnerName { get; private set; } = "";
        public float LastThreatTime { get; private set; } = -999f;

        private readonly List<IncomingThreatView> _incomingThreats = new List<IncomingThreatView>(8);
        // Per-missile SARH seeker lookup cache (GetComponent every frame was costly).
        private Missile _sarhCacheMissile;
        private SARHSeeker _sarhCacheSeeker;
        public IReadOnlyList<IncomingThreatView> IncomingThreats => _incomingThreats;

        private struct EcmTrack
        {
            public string Key;
            public float MinDist;
            public bool Fired;
        }

        private readonly Dictionary<PersistentID, EcmTrack> _ecmTracks = new Dictionary<PersistentID, EcmTrack>(16);

        private readonly HashSet<PersistentID> _alertedThreats = new HashSet<PersistentID>();
        private readonly Dictionary<PersistentID, string> _trackedThreatMissiles = new Dictionary<PersistentID, string>(16);
        private readonly List<PersistentID> _currentThreatIds = new List<PersistentID>(16);
        private readonly List<PersistentID> _pruneAlertIds = new List<PersistentID>(16);
        private static readonly FieldInfo SarhRadarSourcePointField =
            typeof(SARHSeeker).GetField("radarSourcePoint", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private bool _lastNotchUsedRadarSource;
        public bool SuggestCutThrottleForIr { get; private set; }
        public bool AutoThrottleActive { get; private set; }
        private bool _hasSavedIrThrottle;
        private float _savedIrThrottle;
        private float _irThrottleHoldUntil;
        private Aircraft _cachedRotorAc;
        private bool _cachedIsRotorcraft;

        // Cached per-aircraft rotorcraft check: helicopters/tiltrotors must never drop collective/throttle to 0% on IR alerts.
        internal static bool LooksLikeRotorcraftName(string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            string lo = n.ToLowerInvariant();
            return lo.Contains("chicane") || lo.Contains("ibis") || lo.Contains("tarantula") || lo.Contains("heli");
        }

        private bool IsRotorcraft(Aircraft ac)
        {
            if (ac == null) return false;
            if (ReferenceEquals(_cachedRotorAc, ac)) return _cachedIsRotorcraft;
            _cachedRotorAc = ac;
            bool isRotor = false;
            try
            {
                if (ac.GetComponentInChildren<RotorShaft>(true) != null ||
                    ac.GetComponentInChildren<SwashRotor>(true) != null ||
                    ac.GetComponentInChildren<SoftBodyRotor>(true) != null)
                    isRotor = true;
            }
            catch { }
            if (!isRotor)
            {
                string n = (ac.definition != null && !string.IsNullOrEmpty(ac.definition.unitName)
                    ? ac.definition.unitName
                    : ac.name) ?? "";
                isRotor = LooksLikeRotorcraftName(n);
            }
            _cachedIsRotorcraft = isRotor;
            return isRotor;
        }
        private PersistentID _notchLockId;
        private float _notchLockUntil;
        private Aircraft _lastAc;
        private bool _wasNotched;
        private float _nextFlareTime;
        private float _lastJamFireT = -1f;
        private float _lastJamFireTime;
        private float _nextDiagLog;

        private void ResetPerTick()
        {
            Notch = default;
            FlareAmmo = 0;
            HasJammer = false;
            JammerActive = false;
            IncomingIrCount = 0;
            IncomingRadarCount = 0;
            ClosestThreatDist = float.MaxValue;
            UrgentIrThreat = null;
            UrgentIrTti = float.MaxValue;
            UrgentRadarThreat = null;
            UrgentRadarTti = float.MaxValue;
            UrgentRadarDist = float.MaxValue;
            SuggestCutThrottleForIr = false;
            _incomingThreats.Clear();
        }

        public void Reset()
        {
            if (AutoThrottleActive)
                ReleaseAutoThrottle(_lastAc);
            ResetPerTick();
            AutoThrottleActive = false;
            _hasSavedIrThrottle = false;
            _savedIrThrottle = 0f;
            _irThrottleHoldUntil = 0f;
            _lastAc = null;
            _ecmTracks.Clear();
            _alertedThreats.Clear();
            _trackedThreatMissiles.Clear();
            _wasNotched = false;
            _mpFlareTriggerHeld = false;
            _mpJamTriggerHeld = false;
            _lastJamFireT = -1f;
            _lastJamFireTime = -999f;
            _nextFlareTime = 0f;
            _notchLockId = default;
            _notchLockUntil = 0f;
            _cachedRotorAc = null;
            _cachedIsRotorcraft = false;
            LastThreatName = "";
            LastThreatOwnerName = "";
            LastThreatTime = -999f;
        }

        private static readonly FieldInfo FieldSimulatedThrottle =
            typeof(PilotPlayerState).GetField("simulatedThrottle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo FieldCollective =
            typeof(PilotPlayerState).GetField("collective", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo FieldCmStations =
            typeof(CountermeasureManager).GetField("countermeasureStations", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static FieldInfo _fieldCmStationList;

        private static bool SendMpCountermeasures(Aircraft ac, bool active, byte idx)
        {
            if (ac == null || ac.disabled) return false;
            try
            {
                // Official public Aircraft.Countermeasures sets local activeIndex + NetworkcountermeasureTrigger
                // AND sends CmdCountermeasures(active, idx) to the server (exact human-player path).
                ac.Countermeasures(active, idx);
                return true;
            }
            catch { return false; }
        }

        private float _mpFlareReleaseAt;
        private byte _mpFlareIdx;
        private bool _mpFlareTriggerHeld;
        private bool _mpJamTriggerHeld;
        private byte _mpJamIdx;

        private static bool TryGetCountermeasureStationIndex(Aircraft ac, bool wantJammer, out byte stationIndex)
        {
            stationIndex = 0;
            if (ac == null || ac.countermeasureManager == null || FieldCmStations == null) return false;
            try
            {
                if (!(FieldCmStations.GetValue(ac.countermeasureManager) is System.Collections.IList stations)) return false;
                for (int i = 0; i < stations.Count && i <= byte.MaxValue; i++)
                {
                    object st = stations[i];
                    if (st == null) continue;
                    if (_fieldCmStationList == null)
                        _fieldCmStationList = st.GetType().GetField("countermeasures", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (_fieldCmStationList == null) return false;
                    if (!(_fieldCmStationList.GetValue(st) is System.Collections.IList cms)) continue;
                    for (int j = 0; j < cms.Count; j++)
                    {
                        if (wantJammer ? (cms[j] is RadarJammer) : (cms[j] is FlareEjector))
                        {
                            stationIndex = (byte)i;
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private void ReleaseMpCountermeasures(Aircraft ac)
        {
            if (ac == null || ac.disabled || !ac.IsClientOnly)
            {
                _mpFlareTriggerHeld = false;
                _mpJamTriggerHeld = false;
                return;
            }
            if (_mpFlareTriggerHeld && Time.time >= _mpFlareReleaseAt)
            {
                _mpFlareTriggerHeld = false;
                try { SendMpCountermeasures(ac, false, _mpFlareIdx); } catch { }
            }
        }

        private static PilotPlayerState TryGetPlayerState(Aircraft ac)
        {
            if (ac == null || ac.pilots == null) return null;
            for (int i = 0; i < ac.pilots.Length; i++)
            {
                var p = ac.pilots[i];
                if (p == null) continue;
                var pps = (p.currentState as PilotPlayerState) ?? p.playerState;
                if (pps != null) return pps;
            }
            return null;
        }

        private static float ComputeZeroSimThrottle(PilotPlayerState pps)
        {
            bool useNeg = PlayerSettings.throttleUseNegative;
            bool invCol = false;
            try
            {
                invCol = pps != null && FieldCollective != null && (bool)FieldCollective.GetValue(pps) && PlayerSettings.invertCollective;
            }
            catch { }
            return invCol ? 1f : (useNeg ? -1f : 0f);
        }

        private static void ApplyThrottleValue(Aircraft ac, PilotPlayerState pps, float simVal, float inputVal)
        {
            try
            {
                if (pps != null && FieldSimulatedThrottle != null)
                    FieldSimulatedThrottle.SetValue(pps, simVal);
            }
            catch { }
            try
            {
                var inputs = ac != null ? ac.GetInputs() : null;
                if (inputs != null) inputs.throttle = inputVal;
            }
            catch { }
        }

        public void EnforceAutoThrottle(Aircraft ac)
        {
            if (!AutoThrottleActive || ac == null || ac.disabled) return;
            if (IsRotorcraft(ac))
            {
                ReleaseAutoThrottle(ac);
                return;
            }
            var pps = TryGetPlayerState(ac);
            ApplyThrottleValue(ac, pps, ComputeZeroSimThrottle(pps), 0f);
        }

        private void ReleaseAutoThrottle(Aircraft ac)
        {
            if (!AutoThrottleActive) return;
            if (ac != null && !ac.disabled && _hasSavedIrThrottle)
            {
                var pps = TryGetPlayerState(ac);
                float restoredInput = PlayerSettings.throttleUseNegative
                    ? Mathf.Clamp01(0.5f * (_savedIrThrottle + 1f))
                    : Mathf.Clamp01(_savedIrThrottle);
                ApplyThrottleValue(ac, pps, _savedIrThrottle, restoredInput);
            }
            AutoThrottleActive = false;
            _hasSavedIrThrottle = false;
            _savedIrThrottle = 0f;
            _irThrottleHoldUntil = 0f;
        }

        // Radar-threat tracking gate: a burned-out SAM can still coast at Mach 3+ in thin
        // high-altitude air, so only drop a missile that is truly receding or already gone.
        internal static bool ShouldTrackRadarMissile(
            bool disabled,
            bool missed,
            bool losingGround,
            float closingSpeed,
            float distMeters)
        {
            if (disabled || missed || losingGround) return false;
            if (closingSpeed < -150f && distMeters > 1500f) return false;
            return true;
        }

        // Strict kinematic lethality check:
        // Returns TRUE only if the incoming missile has the closing speed AND remaining energy/range
        // to ACTUALLY catch and destroy our aircraft. Ignores spent missiles or weak missiles we are outrunning!
        public static bool IsRealThreat(Missile mi, Aircraft ac, out float dist, out float closingSpeed, out float tti)
        {
            dist = float.MaxValue;
            closingSpeed = 0f;
            tti = float.MaxValue;
            if (mi == null || mi.disabled || ac == null) return false;
            if (mi.MissedTarget() || mi.LosingGround()) return false;

            Vector3 toAc = ac.transform.position - mi.transform.position;
            dist = toAc.magnitude;
            if (dist < 1f) return false;

            Vector3 dirToAc = toAc / dist;
            Vector3 acVel = ac.rb != null ? ac.rb.linearVelocity : Vector3.zero;
            Vector3 miVel = mi.rb != null ? mi.rb.linearVelocity : mi.transform.forward * 400f;
            float miSpeed = miVel.magnitude;
            closingSpeed = Vector3.Dot(miVel - acVel, dirToAc);

            // 1. Not closing fast enough -> we are outrunning it or it is flying past us
            if (closingSpeed < 45f && dist > 650f) return false;

            // 2. Check missile's remaining energy (delta-V + coasting speed vs distance)
            try
            {
                float remDv = mi.GetRemainingDeltaV();
                float remBurn = mi.GetRemainingBurnTime();
                // Burned out (remDv < 15): only reject a TRULY slow spent missile.
                // High-altitude SAMs coast at Mach 2-4 in thin air and still kill.
                if (remDv < 15f && remBurn <= 0.1f)
                {
                    if (miSpeed < 190f && dist > 3500f) return false;
                    if (closingSpeed < 100f && dist > 1500f && miSpeed < 220f) return false;
                }

                // Check weapon's own max effective range (e.g. IRM-S1 = 5km -> won't catch a fast jet beyond 4.8km).
                // Keep coasting high-altitude Mach 2-4 SAMs as real threats even past nominal maxRange.
                var info = mi.GetWeaponInfo();
                if (info != null && info.targetRequirements.maxRange > 500f)
                {
                    if (dist > info.targetRequirements.maxRange * 1.05f && remDv < 50f && miSpeed < 220f)
                        return false;
                }
            }
            catch { }

            tti = closingSpeed > 0f ? dist / Mathf.Max(closingSpeed, 100f) : float.MaxValue;
            // Ignore extremely distant missiles with > 45s TTI (not an immediate lethal threat yet)
            if (tti > 45f && dist > 22000f) return false;
            return true;
        }

        public static SeekerKind GetSeekerKind(Missile mi)
        {
            if (mi == null) return SeekerKind.Unknown;

            WeaponInfo wi = null;
            try { wi = mi.GetWeaponInfo(); } catch { }
            if (wi != null && SeekerKindCache.TryGetValue(wi, out var cached))
                return cached;

            SeekerKind kind = SeekerKind.Unknown;
            bool threw = false;
            try
            {
                if (mi.GetComponent<IRSeeker>() != null)
                {
                    kind = SeekerKind.Ir;
                }
                else if (mi.GetComponent<SARHSeeker>() != null)
                {
                    kind = SeekerKind.Sarh;
                }
                else if (mi.GetComponent<ARHSeeker>() is ARHSeeker arh && arh != null)
                {
                    // Conservative: if field missing or throws, treat as ArhHoj so we never gift position to a HOJ missile.
                    if (ArhHomeOnJamField == null)
                    {
                        kind = SeekerKind.ArhHoj;
                    }
                    else
                    {
                        try
                        {
                            object v = ArhHomeOnJamField.GetValue(arh);
                            kind = (v is bool b && b) ? SeekerKind.ArhHoj : SeekerKind.ArhNoHoj;
                        }
                        catch
                        {
                            kind = SeekerKind.ArhHoj;
                            threw = true;
                        }
                    }
                }
                else
                {
                    kind = SeekerKind.Unknown;
                }
            }
            catch
            {
                kind = SeekerKind.Unknown;
                threw = true;
            }

            if (wi != null && !threw) SeekerKindCache[wi] = kind;
            return kind;
        }

        // Token-boundary match so "AIR", "WIRE", "DIRECT" etc. never falsely classify as IR.
        // Zero string allocations (no Substring/ToLower); bounded by start/end/non-letter.
        private static bool HasBoundedToken(string s, string token)
        {
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(token)) return false;
            int tlen = token.Length;
            int idx = 0;
            while ((idx = s.IndexOf(token, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                int end = idx + tlen;
                if ((idx == 0 || !char.IsLetter(s[idx - 1])) && (end >= s.Length || !char.IsLetter(s[end])))
                    return true;
                idx++;
            }
            return false;
        }

        private static bool HasIrToken(string s)
        {
            return HasBoundedToken(s, "IR") ||
                   HasBoundedToken(s, "IIR") ||
                   HasBoundedToken(s, "INFRARED");
        }

        public static bool IsIrSeeker(Missile mi)
        {
            if (mi == null) return false;

            SeekerKind kind = GetSeekerKind(mi);
            if (kind == SeekerKind.Ir) return true;
            if (kind == SeekerKind.Sarh || kind == SeekerKind.ArhNoHoj || kind == SeekerKind.ArhHoj) return false;

            // Fallback for Unknown (modded missiles without seeker components / name-based heuristics).
            WeaponInfo wi = null;
            try { wi = mi.GetWeaponInfo(); } catch { }

            bool result = false;
            bool resolved = false;
            bool threw = false;

            string seeker = "";
            try { seeker = mi.GetSeekerType() ?? ""; } catch { threw = true; }
            if (HasIrToken(seeker) ||
                seeker.IndexOf("THERM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                seeker.IndexOf("HEAT", StringComparison.OrdinalIgnoreCase) >= 0) { result = true; resolved = true; }
            else if (seeker.IndexOf("ARH", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     seeker.IndexOf("SARH", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     seeker.IndexOf("RADAR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     seeker.IndexOf("ARM", StringComparison.OrdinalIgnoreCase) >= 0) { result = false; resolved = true; }

            if (!resolved)
            {
                string mn = mi.unitName ?? "";
                result = mn.IndexOf("irm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         mn.StartsWith("ir-", StringComparison.OrdinalIgnoreCase) ||
                         mn.IndexOf(" ir-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         mn.IndexOf("-ir-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         mn.IndexOf("irm-s1", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         mn.EndsWith("-s1", StringComparison.OrdinalIgnoreCase) ||
                         mn.IndexOf("-s1 ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         mn.IndexOf("-s1-", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            if (wi != null && !threw && kind == SeekerKind.Unknown && result)
            {
                // Upgrade cache when fallback resolves to IR; never permanently cache Unknown or exceptions.
                SeekerKindCache[wi] = SeekerKind.Ir;
            }

            return result;
        }

        public void FlushDisabledAircraft(Aircraft ac, WsoAdaptiveLearner learner)
        {
            if (ac == null || !ac.disabled || _ecmTracks.Count == 0) return;
            foreach (var kv in _ecmTracks)
            {
                if (kv.Value.Fired && kv.Value.MinDist < 1200f)
                    learner?.RecordEcmOutcome(kv.Value.Key, false, kv.Value.MinDist);
            }
            _ecmTracks.Clear();
        }

        // Allow jamming when closest threat isn't HOJ, or when a non-HOJ threat hits noticeably sooner.
        internal static bool CanJamRadarThreat(bool urgentIsHoj, float urgentTti, bool hasJammable, float jammableTti)
        {
            if (!urgentIsHoj) return true;
            return hasJammable && (jammableTti + 1.5f < urgentTti);
        }

        internal static bool EvaluateEcmFireWindow(
            bool isNotched,
            float degToNotch,
            float distM,
            float ttiS,
            float ecmTrigDist,
            float ecmTrigTti,
            float charge01,
            float chargeKJ,
            bool reserveForLaser)
        {
            bool hasEcmCharge = chargeKJ >= 500f || charge01 >= 0.10f;
            bool notchedBoost = isNotched && hasEcmCharge;
            bool inWindow = notchedBoost
                ? (distM <= Mathf.Max(ecmTrigDist, 35000f) || ttiS <= Mathf.Max(ecmTrigTti, 32f))
                : (distM <= ecmTrigDist || ttiS <= ecmTrigTti);
            bool alignedOrClose = degToNotch <= 48f || distM <= 3800f || ttiS <= 4.5f;
            bool yieldToLaser = !isNotched && reserveForLaser && charge01 < 0.20f && chargeKJ < 1500f;
            return inWindow && alignedOrClose && !yieldToLaser;
        }

        internal static void GetFlareTimings(
            FlareProfile profile,
            out float urgentTti,
            out float urgentDist,
            out float urgentCd,
            out float midTti,
            out float midClosing,
            out float midDist,
            out float midCd)
        {
            switch (profile)
            {
                case FlareProfile.Conservative:
                    urgentTti = 2.3f; urgentDist = 850f; urgentCd = 0.55f;
                    midTti = 3.8f; midClosing = 110f; midDist = 1600f; midCd = 0.95f;
                    return;
                case FlareProfile.Aggressive:
                    urgentTti = 4.2f; urgentDist = 1500f; urgentCd = 0.14f;
                    midTti = 7.0f; midClosing = 70f; midDist = 3000f; midCd = 0.35f;
                    return;
                default: // Balanced
                    urgentTti = 3.0f; urgentDist = 1100f; urgentCd = 0.28f;
                    midTti = 5.2f; midClosing = 90f; midDist = 2200f; midCd = 0.65f;
                    return;
            }
        }

        public void Update(Aircraft ac, bool autoFlares, bool autoJammer, bool showNotch, float powerCharge01 = 1f, float chargeKJ = 0f, bool reserveForLaser = false, WsoAdaptiveLearner learner = null, FlareProfile flareProfile = FlareProfile.Balanced, EcmWindowProfile ecmProfile = EcmWindowProfile.Balanced, bool autoThrottleIr = true, bool allowMpClientActive = false)
        {
            ResetPerTick();
            if (ac != null && _lastAc != ac)
            {
                AutoThrottleActive = false;
                _hasSavedIrThrottle = false;
                _savedIrThrottle = 0f;
                _irThrottleHoldUntil = 0f;
                _mpFlareTriggerHeld = false;
                _mpJamTriggerHeld = false;
                _lastAc = ac;
                LastThreatName = "";
                LastThreatOwnerName = "";
                LastThreatTime = -999f;
                _wasNotched = false;
                _lastJamFireT = -1f;
                _lastJamFireTime = -999f;
                _nextFlareTime = 0f;
                _notchLockId = default;
                _notchLockUntil = 0f;
                _alertedThreats.Clear();
                _trackedThreatMissiles.Clear();
                _ecmTracks.Clear();
            }
            if (ac == null || ac.disabled)
            {
                AutoThrottleActive = false;
                _hasSavedIrThrottle = false;
                _savedIrThrottle = 0f;
                _irThrottleHoldUntil = 0f;
                // A hit on us resolves every ECM engagement still in flight: learn the
                // window that failed (only missiles we actually jammed, inside 1.2 km).
                if (ac != null && ac.disabled && _ecmTracks.Count > 0)
                {
                    foreach (var kv in _ecmTracks)
                    {
                        if (kv.Value.Fired && kv.Value.MinDist < 1200f)
                            learner?.RecordEcmOutcome(kv.Value.Key, false, kv.Value.MinDist);
                    }
                    _ecmTracks.Clear();
                }
                _alertedThreats.Clear();
                _wasNotched = false;
                return;
            }

            FlareEjector flareEjector = null;
            RadarJammer radarJammer = null;
            if (ac.countermeasureManager != null)
            {
                ac.countermeasureManager.TryGetFlareEjector(out flareEjector);
                ac.countermeasureManager.TryGetRadarJammer(out radarJammer);
            }

            if (flareEjector != null) FlareAmmo = flareEjector.GetAmmo();
            HasJammer = radarJammer != null;

            var mws = ac.GetMissileWarningSystem();
            if (mws == null || mws.knownMissiles == null || mws.knownMissiles.Count == 0)
            {
                ReleaseMpCountermeasures(ac);
                if (ac.IsClientOnly && _mpJamTriggerHeld)
                {
                    _mpJamTriggerHeld = false;
                    try { SendMpCountermeasures(ac, false, _mpJamIdx); } catch { }
                }
                if (AutoThrottleActive)
                {
                    bool safeHold = false;
                    try { safeHold = ac.radarAlt > 65f && !ac.IsLanded(); } catch { }
                    if (!autoThrottleIr || (ac.IsClientOnly && !allowMpClientActive) || !safeHold || Time.time >= _irThrottleHoldUntil)
                    {
                        ReleaseAutoThrottle(ac);
                    }
                    else
                    {
                        var pps = TryGetPlayerState(ac);
                        ApplyThrottleValue(ac, pps, ComputeZeroSimThrottle(pps), 0f);
                    }
                }
                _alertedThreats.Clear();
                _wasNotched = false;
                PruneDeadTrackedMissiles();
                PruneDeadEcmTracks();
                return;
            }

            Missile urgentIr = null;
            float urgentIrTti = float.MaxValue;
            float urgentIrDist = float.MaxValue;
            float urgentIrClosing = 0f;

            Missile urgentRadar = null;
            float urgentRadarTti = float.MaxValue;
            float urgentRadarDist = float.MaxValue;
            Missile urgentJammable = null;
            float urgentJammableTti = float.MaxValue;
            float urgentJammableDist = float.MaxValue;

            _currentThreatIds.Clear();

            for (int i = 0; i < mws.knownMissiles.Count; i++)
            {
                var mi = mws.knownMissiles[i];
                if (mi == null) continue;
                if (mi.disabled)
                {
                    // Destroyed while we are still alive (laser PD, ally, terrain): it never hit us,
                    // so drop its ECM ledger entry now instead of teaching a false hit on our death.
                    if (_ecmTracks.Count > 0) _ecmTracks.Remove(mi.persistentID);
                    continue;
                }
                if (mi.MissedTarget() || mi.LosingGround())
                {
                    if (_ecmTracks.TryGetValue(mi.persistentID, out var ecmTr))
                    {
                        if (ecmTr.Fired) learner?.RecordEcmOutcome(ecmTr.Key, true, ecmTr.MinDist);
                        _ecmTracks.Remove(mi.persistentID);
                    }
                    if (_trackedThreatMissiles.TryGetValue(mi.persistentID, out string evadedTag))
                    {
                        WsoUiEvents.Push(CalloutKind.ThreatEvaded, "EVADED", "УКЛОНЕНИЕ", evadedTag, evadedTag);
                        _trackedThreatMissiles.Remove(mi.persistentID);
                    }
                    continue;
                }

                bool real = IsRealThreat(mi, ac, out float dist, out float closing, out float tti);

                if (IsIrSeeker(mi))
                {
                    // Flares stay strictly lethal-window only.
                    if (!real) continue;
                    if (dist < ClosestThreatDist) ClosestThreatDist = dist;
                    IncomingIrCount++;
                    _currentThreatIds.Add(mi.persistentID);
                    _trackedThreatMissiles[mi.persistentID] = "IR";
                    _incomingThreats.Add(new IncomingThreatView
                    {
                        Missile = mi,
                        DistMeters = dist,
                        Tti = tti,
                        IsIr = true,
                        Tag = "IR"
                    });
                    if (tti < urgentIrTti)
                    {
                        urgentIrTti = tti;
                        urgentIrDist = dist;
                        urgentIrClosing = closing;
                        urgentIr = mi;
                    }
                }
                else
                {
                    // Radar-guided (ARH/SARH/ARM): keep tracking every active incoming radar missile
                    // so turning 90 deg early activates ECM immediately. A burned-out SAM coasting at
                    // Mach 3 in thin high-altitude air is still lethal: never drop it as "spent".
                    if (!ShouldTrackRadarMissile(mi.disabled, mi.MissedTarget(), mi.LosingGround(), closing, dist)) continue;
                    if (dist < ClosestThreatDist) ClosestThreatDist = dist;
                    IncomingRadarCount++;
                    _currentThreatIds.Add(mi.persistentID);
                    string threatTag = GetMissileThreatTag(mi, false);
                    _trackedThreatMissiles[mi.persistentID] = threatTag;

                    // ECM engagement ledger: remember the closest approach and whether
                    // we actually jammed this missile, so the outcome can be learned.
                    string ecmKey = GetEcmMissileKey(mi);
                    if (_ecmTracks.TryGetValue(mi.persistentID, out var ecmTrack))
                    {
                        ecmTrack.Key = ecmKey;
                        if (dist < ecmTrack.MinDist) ecmTrack.MinDist = dist;
                        _ecmTracks[mi.persistentID] = ecmTrack;
                    }
                    else
                    {
                        _ecmTracks[mi.persistentID] = new EcmTrack { Key = ecmKey, MinDist = dist, Fired = false };
                    }

                    float radarTti = tti < float.MaxValue ? tti : (closing > 0f ? dist / Mathf.Max(closing, 100f) : float.MaxValue);
                    _incomingThreats.Add(new IncomingThreatView
                    {
                        Missile = mi,
                        DistMeters = dist,
                        Tti = radarTti,
                        IsIr = false,
                        Tag = threatTag
                    });
                    if (radarTti < urgentRadarTti)
                    {
                        urgentRadarTti = radarTti;
                        urgentRadarDist = dist;
                        urgentRadar = mi;
                    }
                    if (GetSeekerKind(mi) != SeekerKind.ArhHoj && radarTti < urgentJammableTti)
                    {
                        urgentJammableTti = radarTti;
                        urgentJammableDist = dist;
                        urgentJammable = mi;
                    }
                }
            }

            if (_incomingThreats.Count > 1)
                _incomingThreats.Sort(ThreatTtiComparer);
            if (_incomingThreats.Count > 12)
                _incomingThreats.RemoveRange(12, _incomingThreats.Count - 12);

            UrgentIrThreat = urgentIr;
            UrgentIrTti = urgentIrTti;
            UrgentRadarThreat = urgentRadar;
            UrgentRadarTti = urgentRadarTti;
            UrgentRadarDist = urgentRadarDist;

            Missile mostUrgent = null;
            if (urgentRadar != null && urgentIr != null)
                mostUrgent = urgentIrTti <= urgentRadarTti ? urgentIr : urgentRadar;
            else
                mostUrgent = urgentRadar != null ? urgentRadar : urgentIr;
            if (mostUrgent != null)
            {
                LastThreatName = mostUrgent.unitName ?? "";
                LastThreatOwnerName = mostUrgent.owner != null ? (mostUrgent.owner.unitName ?? "") : "";
                LastThreatTime = Time.time;
            }

            // Prune destroyed/gone missiles from evasion tracker without firing false evades.
            PruneDeadTrackedMissiles();

            // Drop destroyed ECM ledger entries while we are alive: a missile killed by laser PD,
            // an ally or terrain never hit us, so it must not be taught as a hit if we die later.
            // (Update only runs while our aircraft is alive; the death path is FlushDisabledAircraft.)
            PruneDeadEcmTracks();

            // Prune cleared threats and alert once per newly detected incoming missile.
            if (_alertedThreats.Count > 0)
            {
                _pruneAlertIds.Clear();
                foreach (var oldId in _alertedThreats)
                {
                    if (!_currentThreatIds.Contains(oldId))
                        _pruneAlertIds.Add(oldId);
                }
                for (int i = 0; i < _pruneAlertIds.Count; i++)
                    _alertedThreats.Remove(_pruneAlertIds[i]);
            }

            bool newThreatDetected = false;
            for (int i = 0; i < _currentThreatIds.Count; i++)
            {
                if (_alertedThreats.Add(_currentThreatIds[i]))
                    newThreatDetected = true;
            }
            if (newThreatDetected)
            {
                if (urgentRadar != null)
                    WsoUiEvents.Push(CalloutKind.Alert, "MISSILE ALERT", "ПУСК ПО НАМ", "BREAK 90", "ОТВОРОТ 90");
                if (autoFlares && urgentIr != null)
                    WsoUiEvents.Push(CalloutKind.Alert, "INCOMING IR", "ИК РАКЕТА", "AUTO-FLARES", "АВТО-ЛТЦ", isIrAlert: true);
            }

            // Smart IR auto-throttle: cuts throttle to 0% while an IR missile is closing above 65 m AGL,
            // saves the pilot's previous throttle, and restores it smoothly after threat clears (0.6 s hold).
            // Never active on helicopters/rotorcraft (cutting collective/throttle drops lift instead of cooling jets).
            bool isRotorcraft = IsRotorcraft(ac);
            bool irUrgent = !isRotorcraft && urgentIr != null && urgentIrTti <= 6.0f;
            bool safeToCut = false;
            try { safeToCut = !isRotorcraft && ac.radarAlt > 65f && !ac.IsLanded(); } catch { }
            if (!isRotorcraft && autoThrottleIr && (!ac.IsClientOnly || allowMpClientActive))
            {
                SuggestCutThrottleForIr = false;
                if (irUrgent && safeToCut)
                {
                    try
                    {
                        var pps = TryGetPlayerState(ac);
                        var inputs = ac.GetInputs();
                        if (pps != null || inputs != null)
                        {
                            if (!AutoThrottleActive)
                            {
                                float curSim;
                                if (pps != null && FieldSimulatedThrottle != null)
                                {
                                    curSim = Mathf.Clamp((float)FieldSimulatedThrottle.GetValue(pps), -1f, 1f);
                                }
                                else
                                {
                                    float raw = inputs != null ? Mathf.Clamp01(inputs.throttle) : 0f;
                                    curSim = PlayerSettings.throttleUseNegative ? (raw * 2f - 1f) : raw;
                                }
                                _savedIrThrottle = curSim;
                                _hasSavedIrThrottle = true;
                                AutoThrottleActive = true;
                            }
                            ApplyThrottleValue(ac, pps, ComputeZeroSimThrottle(pps), 0f);
                            _irThrottleHoldUntil = Time.time + 0.6f;
                        }
                    }
                    catch { }
                }
                else if (AutoThrottleActive && (!safeToCut || Time.time >= _irThrottleHoldUntil))
                {
                    ReleaseAutoThrottle(ac);
                }
            }
            else
            {
                ReleaseAutoThrottle(ac);
                SuggestCutThrottleForIr = irUrgent;
            }

            // 1. IR Flares: configurable Conservative / Balanced / Aggressive cadence; faster burst vs 2+ IR missiles.
            ReleaseMpCountermeasures(ac);
            if (autoFlares && urgentIr != null && flareEjector != null && FlareAmmo > 0 && Time.time >= _nextFlareTime)
            {
                GetFlareTimings(flareProfile,
                    out float fUrgentTti, out float fUrgentDist, out float fUrgentCd,
                    out float fMidTti, out float fMidClosing, out float fMidDist, out float fMidCd);
                float multiIrScale = IncomingIrCount >= 2 ? 0.65f : 1.0f;
                float fireCd = -1f;
                if (urgentIrTti <= fUrgentTti || urgentIrDist <= fUrgentDist)
                    fireCd = fUrgentCd * multiIrScale;
                else if (urgentIrTti <= fMidTti && urgentIrClosing >= fMidClosing && urgentIrDist <= fMidDist)
                    fireCd = fMidCd * multiIrScale;

                if (fireCd > 0f)
                {
                    try
                    {
                        if (ac.IsClientOnly && TryGetCountermeasureStationIndex(ac, false, out byte fIdx))
                        {
                            SendMpCountermeasures(ac, true, fIdx);
                            _mpFlareIdx = fIdx;
                            _mpFlareTriggerHeld = true;
                            _mpFlareReleaseAt = Time.time + 0.16f;
                        }
                        else
                        {
                            flareEjector.Fire();
                        }
                        _nextFlareTime = Time.time + fireCd;
                    }
                    catch { }
                }
            }

            // 2. Radar Jammer (ECM): pick stable notch target (0.8s hysteresis) and avoid gifting position to a closer HOJ threat.
            float ecmTrigDist = 7500f;
            float ecmTrigTti = 8f;
            Missile notchTarget = urgentRadar;
            if (urgentRadar != null && !_notchLockId.NotValid && Time.time < _notchLockUntil && urgentRadar.persistentID != _notchLockId)
            {
                for (int i = 0; i < _incomingThreats.Count; i++)
                {
                    var tv = _incomingThreats[i];
                    if (!tv.IsIr && tv.Missile != null && tv.Missile.persistentID == _notchLockId && urgentRadarTti >= tv.Tti * 0.65f)
                    {
                        notchTarget = tv.Missile;
                        break;
                    }
                }
            }
            if (notchTarget != null)
            {
                if (_notchLockId != notchTarget.persistentID)
                {
                    _notchLockId = notchTarget.persistentID;
                    _notchLockUntil = Time.time + 0.8f;
                }
                ComputeNotch3D(ac, notchTarget);
            }
            else
            {
                _notchLockId = default;
            }
            if (urgentRadar != null && (showNotch || autoJammer))
            {
                if (autoJammer && radarJammer != null)
                {
                    Missile jamTarget = CanJamRadarThreat(GetSeekerKind(urgentRadar) == SeekerKind.ArhHoj, urgentRadarTti, urgentJammable != null, urgentJammableTti)
                        ? (GetSeekerKind(urgentRadar) == SeekerKind.ArhHoj ? urgentJammable : urgentRadar)
                        : null;
                    float jamDist = jamTarget == urgentJammable ? urgentJammableDist : urgentRadarDist;
                    float jamTti = jamTarget == urgentJammable ? urgentJammableTti : urgentRadarTti;

                    if (jamTarget != null && learner != null)
                        learner.GetEcmTriggerWindow(GetEcmMissileKey(jamTarget), out ecmTrigDist, out ecmTrigTti);
                    float ecmScale = ecmProfile == EcmWindowProfile.Earlier ? 1.35f
                        : (ecmProfile == EcmWindowProfile.Later ? 0.72f : 1.0f);
                    ecmTrigDist *= ecmScale;
                    ecmTrigTti *= ecmScale;

                    bool shouldJam = jamTarget != null &&
                        EvaluateEcmFireWindow(
                            Notch.Active && Notch.IsNotched,
                            Notch.DegreesToNotch,
                            jamDist,
                            jamTti,
                            ecmTrigDist,
                            ecmTrigTti,
                            powerCharge01,
                            chargeKJ,
                            reserveForLaser);

                    bool fireFailed = false;
                    if (shouldJam && Time.deltaTime > 0f && Time.timeSinceLevelLoad > _lastJamFireT)
                    {
                        _lastJamFireT = Time.timeSinceLevelLoad;
                        try
                        {
                            if (ac.IsClientOnly && TryGetCountermeasureStationIndex(ac, true, out byte jIdx))
                            {
                                if (!_mpJamTriggerHeld || _mpJamIdx != jIdx)
                                {
                                    SendMpCountermeasures(ac, true, jIdx);
                                    _mpJamIdx = jIdx;
                                    _mpJamTriggerHeld = true;
                                }
                            }
                            else
                            {
                                radarJammer.Fire();
                            }
                            _lastJamFireTime = Time.time;
                            if (_ecmTracks.TryGetValue(jamTarget.persistentID, out var fireTrack))
                            {
                                fireTrack.Fired = true;
                                _ecmTracks[jamTarget.persistentID] = fireTrack;
                            }
                        }
                        catch
                        {
                            fireFailed = true;
                        }
                    }
                    else if (!shouldJam && ac.IsClientOnly && _mpJamTriggerHeld)
                    {
                        _mpJamTriggerHeld = false;
                        try { SendMpCountermeasures(ac, false, _mpJamIdx); } catch { }
                    }
                    JammerActive = !fireFailed && shouldJam && (Time.time - _lastJamFireTime < 0.12f);
                    Notch.JammerFiring = JammerActive;
                }
                else
                {
                    if (ac.IsClientOnly && _mpJamTriggerHeld)
                    {
                        _mpJamTriggerHeld = false;
                        try { SendMpCountermeasures(ac, false, _mpJamIdx); } catch { }
                    }
                    JammerActive = false;
                    Notch.JammerFiring = false;
                }
            }
            else if (ac.IsClientOnly && _mpJamTriggerHeld)
            {
                _mpJamTriggerHeld = false;
                try { SendMpCountermeasures(ac, false, _mpJamIdx); } catch { }
            }

            // Throttled ECM report: the next log states the exact blocker (hardware/charge/target).
            if (Time.time >= _nextDiagLog && (radarJammer != null || IncomingRadarCount > 0))
            {
                _nextDiagLog = Time.time + 2.5f;
                string rj = radarJammer == null ? "NO-HARDWARE" : (JammerActive ? "FIRING" : "IDLE");
                string urg = urgentRadar != null ? (urgentRadar.unitName ?? "MSL") : "-";
                string tti = urgentRadarTti < 900f ? urgentRadarTti.ToString("0.0", CultureInfo.InvariantCulture) : "-";
                string d = urgentRadar != null ? urgentRadarDist.ToString("0", CultureInfo.InvariantCulture) : "-";
                string nt = Notch.Active ? Notch.DegreesToNotch.ToString("0", CultureInfo.InvariantCulture) : "-";
                SalvoPlugin.Logger.LogInfo(
                    "[SALVO][ECM] rj=" + rj +
                    " charge=" + powerCharge01.ToString("0.00", CultureInfo.InvariantCulture) +
                    " kj=" + chargeKJ.ToString("0", CultureInfo.InvariantCulture) +
                    " src=" + (_lastNotchUsedRadarSource ? "RADAR" : "MSL") +
                    " radar=" + IncomingRadarCount +
                    " urgent=" + urg + " dist=" + d + " tti=" + tti + " notch=" + nt +
                    " trigD=" + ecmTrigDist.ToString("0", CultureInfo.InvariantCulture) +
                    " trigT=" + ecmTrigTti.ToString("0.0", CultureInfo.InvariantCulture));
            }

            bool isNotchedNow = Notch.Active && Notch.IsNotched;
            if (isNotchedNow && !_wasNotched && JammerActive && autoJammer)
                WsoUiEvents.Push(CalloutKind.Notched, "NOTCHED", "СРЫВ ЗАХВАТА", "ECM ACTIVE", "РЭБ АКТИВНА");
            _wasNotched = isNotchedNow;
        }

        private void ComputeNotch3D(Aircraft ac, Missile radarMissile)
        {
            // Full 3D geometry matching RadarParams.GetSignalStrength & SARHSeeker.GetTrackingStrength:
            // for SARH missiles, Doppler is measured relative to radarSourcePoint (the ground illuminator),
            // NOT the missile body!
            Vector3 emitterPos = radarMissile.transform.position;
            _lastNotchUsedRadarSource = false;
            try
            {
                if (SarhRadarSourcePointField != null)
                {
                    // GetComponent every frame is costly: cache per missile instance.
                    if (!ReferenceEquals(_sarhCacheMissile, radarMissile))
                    {
                        _sarhCacheMissile = radarMissile;
                        _sarhCacheSeeker = radarMissile.GetComponent<SARHSeeker>();
                    }
                    var sarh = _sarhCacheSeeker;
                    if (sarh != null)
                    {
                        var rsp = SarhRadarSourcePointField.GetValue(sarh) as Transform;
                        if (rsp != null)
                        {
                            emitterPos = rsp.position;
                            _lastNotchUsedRadarSource = true;
                        }
                    }
                }
            }
            catch { }

            Vector3 toMissile = emitterPos - ac.transform.position;
            if (toMissile.sqrMagnitude < 1f) return;
            toMissile.Normalize();

            Vector3 vel = ac.rb != null && ac.rb.linearVelocity.sqrMagnitude > 25f
                ? ac.rb.linearVelocity
                : ac.transform.forward;
            if (vel.sqrMagnitude < 0.01f) vel = ac.transform.forward;
            vel.Normalize();

            Vector3 perpA = Vector3.Cross(Vector3.up, toMissile);
            if (perpA.sqrMagnitude < 0.001f) perpA = Vector3.Cross(Vector3.forward, toMissile);
            perpA.Normalize();
            Vector3 perpB = -perpA;
            Vector3 bestNotch = Vector3.Dot(vel, perpA) >= Vector3.Dot(vel, perpB) ? perpA : perpB;

            float absAngleVel = Vector3.Angle(vel, toMissile);
            float degVel = Mathf.Abs(90f - absAngleVel);

            Vector3 fwd = ac.transform.forward;
            float degNose = fwd.sqrMagnitude > 0.01f ? Mathf.Abs(90f - Vector3.Angle(fwd.normalized, toMissile)) : degVel;

            // Doppler notch depends strictly on velocity vector relative to the emitter;
            // nose angle alone must never falsely trigger IsNotched while closing head-on.
            Notch = new NotchGuidance
            {
                Active = true,
                WorldNotchDir = bestNotch,
                DegreesToNotch = degVel,
                NoseDegreesToNotch = degNose,
                IsNotched = degVel <= 22f,
                JammerFiring = false
            };
        }

        private void PruneDeadTrackedMissiles()
        {
            if (_trackedThreatMissiles.Count == 0) return;
            _pruneAlertIds.Clear();
            foreach (var kv in _trackedThreatMissiles)
            {
                if (!UnitRegistry.TryGetUnit(kv.Key, out Unit mu) || mu == null || mu.disabled)
                    _pruneAlertIds.Add(kv.Key);
            }
            for (int i = 0; i < _pruneAlertIds.Count; i++)
                _trackedThreatMissiles.Remove(_pruneAlertIds[i]);
        }

        private void PruneDeadEcmTracks()
        {
            if (_ecmTracks.Count == 0) return;
            _pruneAlertIds.Clear();
            foreach (var kv in _ecmTracks)
            {
                if (!UnitRegistry.TryGetUnit(kv.Key, out Unit eu) || eu == null || eu.disabled)
                    _pruneAlertIds.Add(kv.Key);
            }
            for (int i = 0; i < _pruneAlertIds.Count; i++)
                _ecmTracks.Remove(_pruneAlertIds[i]);
        }

        // Shared key for the learned ECM window: both the ledger write and the trigger lookup
        // must use the exact same string, or learning never applies.
        private static string GetEcmMissileKey(Missile mi)
        {
            if (mi == null) return "MSL";
            if (!string.IsNullOrEmpty(mi.unitName)) return mi.unitName;
            return GetMissileThreatTag(mi, false);
        }

        private static string GetMissileThreatTag(Missile mi, bool isIr)
        {
            if (isIr) return "IR";
            if (mi == null) return "MSL";
            WeaponInfo wi = null;
            try { wi = mi.GetWeaponInfo(); } catch { }
            if (wi != null && ThreatTagCache.TryGetValue(wi, out string cached))
                return cached;

            string tag = "MSL";
            try
            {
                SeekerKind kind = GetSeekerKind(mi);
                if (kind == SeekerKind.ArhHoj || kind == SeekerKind.ArhNoHoj) tag = "ARH";
                else if (kind == SeekerKind.Sarh) tag = "SARH";
                else if (kind == SeekerKind.Ir) tag = "IR";
                else
                {
                    string st = (mi.GetSeekerType() ?? "").ToUpperInvariant();
                    if (st.Contains("ARH")) tag = "ARH";
                    else if (st.Contains("SARH")) tag = "SARH";
                }
            }
            catch { }

            if (wi != null) ThreatTagCache[wi] = tag;
            return tag;
        }
    }
}
