using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    // Native Point-Defense Laser & Offensive EW Jamming Pod Controller (v3.1.0).
    // - Point-Defense Lasers (info.energy):
    //     * Tier 1 (CRITICAL): missiles targeting YOU or nuclear/ballistic missiles (Piledriver/Tusko/Nuke) -> burn down to minCharge!
    //     * Tier 2 (HIGH): enemy missiles targeting friendly aircraft/ships/SAMs -> engage when charge >= 42% (hold down to 28%),
    //       always keeping ~30% capacitor reserve ready for an imminent self/ballistic threat!
    //     * Tier 3 (OPPORTUNISTIC): cruise/glide ordnance passing nearby when charge >= 72%.
    // - Offensive Jamming Pods (info.jammer - e.g. EW-25 Medusa / Aryx SmallJammingPod):
    //     * Continuous HOLD-to-jam (~25 Hz) aimed at enemy radars/SAMs/fighters currently shooting at you first,
    //       then front-sector SAM radars/ships within 42 km, respecting battery reserve and yielding power to Tier-1 laser!
    public sealed class WsoEnergyEW
    {
        private static readonly FieldInfo AcPowerSupplyField =
            typeof(Aircraft).GetField("powerSupply", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LaserMaxAngleField =
            typeof(Laser).GetField("maxAngle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LaserPowerField =
            typeof(Laser).GetField("power", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LaserPowerRatioField =
            typeof(Laser).GetField("powerRatio", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo SupplyAtChargeField =
            typeof(PowerSupply).GetField("supplyAtCharge", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo MaxPowerField =
            typeof(PowerSupply).GetField("maxPower", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo MissileTargetField =
            typeof(Missile).GetField("target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LaserMinChargeField =
            typeof(Laser).GetField("minCharge", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LaserFireTimeField =
            typeof(Laser).GetField("fireTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo TurretTraverseRateField =
            typeof(Turret).GetField("traverseRate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo TurretElevationRateField =
            typeof(Turret).GetField("elevationRate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo TurretOnTargetField =
            typeof(Turret).GetField("onTarget", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo PowerMaxChargeField =
            typeof(PowerSupply).GetField("maxCharge", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo PowerExtraCapField =
            typeof(PowerSupply).GetField("extraCapacitance", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo JamPodPowerField =
            typeof(JammingPod).GetField("power", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo TurretTargetField =
            typeof(Turret).GetField("target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LaserFireCommandedField =
            typeof(Laser).GetField("fireCommanded", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        // Typed field getters: FieldInfo.GetValue boxes a float on every call and these run per
        // frame. Delegates are created once; null when the field is absent (guarded at use).
        private static readonly Func<PowerSupply, float> PowerMaxChargeGet = FloatGetter<PowerSupply>(PowerMaxChargeField);
        private static readonly Func<PowerSupply, float> PowerExtraCapGet = FloatGetter<PowerSupply>(PowerExtraCapField);
        private static readonly Func<Laser, float> LaserMaxAngleGet = FloatGetter<Laser>(LaserMaxAngleField);
        private static readonly Func<JammingPod, float> JamPodPowerGet = FloatGetter<JammingPod>(JamPodPowerField);
        private static readonly Func<Laser, float> LaserMinChargeGet = CreateFloatGetter<Laser>(LaserMinChargeField);
        private static readonly Func<Laser, float> LaserPowerGet = CreateFloatGetter<Laser>(LaserPowerField);
        private static readonly Func<Turret, float> TurretTraverseRateGet = CreateFloatGetter<Turret>(TurretTraverseRateField);
        private static readonly Func<Turret, float> TurretElevationRateGet = CreateFloatGetter<Turret>(TurretElevationRateField);

        private static Func<T, float> CreateFloatGetter<T>(FieldInfo fi) where T : class
        {
            if (fi == null || fi.FieldType != typeof(float)) return null;
            try
            {
                var o = System.Linq.Expressions.Expression.Parameter(typeof(T), "o");
                var body = System.Linq.Expressions.Expression.Field(o, fi);
                return System.Linq.Expressions.Expression.Lambda<Func<T, float>>(body, o).Compile();
            }
            catch
            {
                // Compiled getter unavailable: keep the (boxing) reflection path - still correct.
                return obj => (float)fi.GetValue(obj);
            }
        }

        private static Func<T, float> FloatGetter<T>(FieldInfo fi) where T : class
        {
            return CreateFloatGetter<T>(fi);
        }

        private struct LosCacheEntry
        {
            public bool Ok;
            public float Expire;
        }

        private readonly Dictionary<PersistentID, LosCacheEntry> _laserLosCache = new Dictionary<PersistentID, LosCacheEntry>(64);
        private readonly Dictionary<PersistentID, LosCacheEntry> _jamLosCache = new Dictionary<PersistentID, LosCacheEntry>(192);
        private float _prevChargeKJ;
        private float _prevChargeSampleT;
        private float _idleRechargeKW;
        private float _maxChargeKJ;
        private static readonly FieldInfo SarhDetectorUnitField =
            typeof(SARHSeeker).GetField("detectorUnit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo SarhRadarSourceField =
            typeof(SARHSeeker).GetField("radarSource", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo TdAttachedUnitField =
            typeof(TargetDetector).GetField("attachedUnit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static bool _reflectionChecked;

        private struct DefFlags
        {
            public TargetCategory Category;
            public bool HasPointDefense;
        }

        private struct LaserCandidate
        {
            public Missile Missile;
            public int Tier;
            public int GateTier; // Real self/nuke=1, ally=2, other=3 for capacitor reserve protection.
            public float Score;
            public float Dist;
            public float Tti;
        }

        // Zero-GC sort: self first, then allies, then opportunistic; danger inside each tier.
        private static readonly Comparison<LaserCandidate> LaserCandidateComparer = (a, b) =>
        {
            int cmp = a.Tier.CompareTo(b.Tier);
            return cmp != 0 ? cmp : b.Score.CompareTo(a.Score);
        };

        private struct JamTargetEntry
        {
            public Unit Unit;
            public bool IsArh;
            public bool IsSarhSource;
            public int PriorityTier; // 1 = SelfThreat, 2 = AllyThreat, 3 = Proactive
        }

        private readonly Dictionary<UnitDefinition, DefFlags> _defCache = new Dictionary<UnitDefinition, DefFlags>(64);
        private readonly List<Missile> _cachedThreatMissiles = new List<Missile>(48);
        private readonly HashSet<PersistentID> _threatMissileSeen = new HashSet<PersistentID>();
        private readonly List<LaserCandidate> _laserCandidates = new List<LaserCandidate>(32);
        private readonly Aircraft[] _offTopAc = new Aircraft[6];
        private readonly float[] _offTopScore = new float[6];
        private int _offTopCount;
        private readonly List<WeaponStation> _laserStations = new List<WeaponStation>(4);
        private readonly List<JammingPod> _jamPods = new List<JammingPod>(8);
        private readonly List<WeaponStation> _jamPodStations = new List<WeaponStation>(8);
        private readonly List<JamTargetEntry> _jamTargets = new List<JamTargetEntry>(16);
        private readonly List<JamLinkView> _activeJamLinks = new List<JamLinkView>(4);
        private readonly HashSet<PersistentID> _jamSeen = new HashSet<PersistentID>();
        private readonly List<Missile> _arhThreats = new List<Missile>(16);
        private readonly List<Unit> _sarhSources = new List<Unit>(8);
        private readonly List<float> _sarhSourceDists = new List<float>(8);
        private readonly List<Missile> _allyArhThreats = new List<Missile>(16);
        private readonly List<Unit> _allySarhSources = new List<Unit>(8);
        private readonly List<float> _allySarhSourceDists = new List<float>(8);
        private readonly List<Unit> _proactiveUnits = new List<Unit>(16);
        private readonly List<float> _proactiveScores = new List<float>(16);

        private Aircraft _cachedPsAc;
        private Aircraft _loggedHardwareAc;
        private PowerSupply _cachedPs;

        private float _nextMissileScan;
        private float _nextLaserSelect;
        private float _lastLaserFireT;
        private float _nextJamTargetScan;
        private float _laserCriticalHoldUntil;
        private float _laserTier1ChargeHoldUntil;
        private float _nextLowPowerAlert;
        private float _nextDiagLog;
        private int _diagLaserSeen;
        private int _diagLaserRange;
        private int _diagLaserCone;
        private int _diagLaserLosTried;
        private int _diagLaserLosOk;
        private float _optimalChargeRatio = 0.5f;
        private float _nextChargeEval;

        private Missile _selectedLaserTarget;
        private int _selectedLaserTier = 3;
        private int _selectedLaserGateTier = 3;
        private float _selectedLaserTti = float.MaxValue;
        private Unit _prevLaserTarget;
        private string _prevLaserTargetName = "";
        private int _prevJamLinkCount;
        private int _jamPodTier = 3;
        private int _jamSummaryLinks = -1;
        private bool _jamSummaryArh;
        private bool _jamSummarySarh;
        private string _jamSummaryTarget;
        private string _cachedJamPodSummary = "";

        private bool _laserEngagedTier1;
        private bool _laserEngagedTier2;
        private bool _laserEngagedTier3;
        private bool _laserEngagedTier4;
        private Unit _selectedOffensiveLaserAc;
        private float _nextOffensiveScan;
        private bool _jamEngagedProactive;
        private bool _laserOffensiveBurn = true;
        private JamPodScope _jamPodScope = JamPodScope.AllRadars;

        public bool HasLaser { get; private set; }
        public bool HasJamPod { get; private set; }
        public bool LaserActive { get; private set; }
        public bool JamPodActive { get; private set; }
        public string LaserTargetName { get; private set; } = "";
        public string JamPodTargetName { get; private set; } = "";
        public string JamPodSummary { get; private set; } = "";
        public float PowerCharge01 { get; private set; } = 1f;
        public float ChargeKJ { get; private set; }
        public bool HasPowerSupply { get; private set; }
        public bool SuggestRadarOffForCharge { get; private set; }

        public Action<Aircraft, Unit, string> OnLaserKill;
        public Unit LaserTargetRef { get; private set; }
        public int LaserTier { get; private set; }
        public bool LaserCriticalBusy { get; private set; }
        public bool LaserChargingForTier1 { get; private set; }
        public IReadOnlyList<JamLinkView> ActiveJamLinks => _activeJamLinks;

        public void Reset()
        {
            if (LaserActive) StopAllLaserOutput();
            if (JamPodActive) StopAllJamPodOutput();
            HasLaser = false;
            HasJamPod = false;
            LaserActive = false;
            JamPodActive = false;
            LaserTargetName = "";
            JamPodTargetName = "";
            JamPodSummary = "";
            PowerCharge01 = 1f;
            ChargeKJ = 0f;
            HasPowerSupply = false;
            SuggestRadarOffForCharge = false;
            LaserTargetRef = null;
            LaserTier = 0;
            LaserCriticalBusy = false;
            LaserChargingForTier1 = false;
            _cachedPsAc = null;
            _cachedPs = null;
            ResetTransientState();
            _lastLaserFireT = 0f;
            _prevChargeKJ = 0f;
            _prevChargeSampleT = 0f;
            _idleRechargeKW = 0f;
            _maxChargeKJ = 0f;
        }

        private void ResetTransientState()
        {
            _defCache.Clear();
            _cachedThreatMissiles.Clear();
            _laserCandidates.Clear();
            Array.Clear(_offTopAc, 0, _offTopAc.Length);
            _offTopCount = 0;
            _laserStations.Clear();
            _jamPods.Clear();
            _jamPodStations.Clear();
            _jamTargets.Clear();
            _activeJamLinks.Clear();
            _jamSeen.Clear();
            _arhThreats.Clear();
            _sarhSources.Clear();
            _sarhSourceDists.Clear();
            _allyArhThreats.Clear();
            _allySarhSources.Clear();
            _allySarhSourceDists.Clear();
            _proactiveUnits.Clear();
            _proactiveScores.Clear();
            _laserLosCache.Clear();
            _jamLosCache.Clear();
            _laserEngagedTier1 = false;
            _laserEngagedTier2 = false;
            _laserEngagedTier3 = false;
            _laserEngagedTier4 = false;
            _selectedOffensiveLaserAc = null;
            _nextMissileScan = 0f;
            _nextLaserSelect = 0f;
            _nextJamTargetScan = 0f;
            _nextOffensiveScan = 0f;
            _nextChargeEval = 0f;
            _nextDiagLog = 0f;
            _diagLaserSeen = 0;
            _diagLaserRange = 0;
            _diagLaserCone = 0;
            _diagLaserLosTried = 0;
            _diagLaserLosOk = 0;
            _jamEngagedProactive = false;
            _laserCriticalHoldUntil = 0f;
            _laserTier1ChargeHoldUntil = 0f;
            _nextLowPowerAlert = 0f;
            _selectedLaserTarget = null;
            _selectedLaserTier = 3;
            _selectedLaserGateTier = 3;
            _selectedLaserTti = float.MaxValue;
            _optimalChargeRatio = 0.5f;
            _prevLaserTarget = null;
            _prevLaserTargetName = "";
            _prevJamLinkCount = 0;
            _jamPodTier = 3;
            _jamSummaryLinks = -1;
            _jamSummaryArh = false;
            _jamSummarySarh = false;
            _jamSummaryTarget = null;
            _cachedJamPodSummary = "";
            _loggedHardwareAc = null;
        }

        // Sample live capacitor charge before Defense.Update runs so both Defense and EW
        // operate on the exact same frame's kJ / charge01 / recharge rate.
        public void SamplePower(Aircraft ac)
        {
            HasPowerSupply = false;
            PowerCharge01 = 1f;
            ChargeKJ = 0f;
            if (ac == null || ac.disabled) return;

            if (_cachedPsAc != ac)
            {
                if (LaserActive) StopAllLaserOutput();
                if (JamPodActive) StopAllJamPodOutput();
                ResetTransientState();
                _cachedPsAc = ac;
                _cachedPs = AcPowerSupplyField != null ? AcPowerSupplyField.GetValue(ac) as PowerSupply : ac.GetComponent<PowerSupply>();
                _prevChargeKJ = 0f;
                _prevChargeSampleT = 0f;
                _idleRechargeKW = 0f;
                _maxChargeKJ = 0f;
                _lastLaserFireT = -1f;
            }

            if (_cachedPs != null)
            {
                HasPowerSupply = true;
                try { PowerCharge01 = Mathf.Clamp01(_cachedPs.GetCharge()); } catch { PowerCharge01 = 1f; }
                try { ChargeKJ = _cachedPs.GetChargeKJ(); } catch { ChargeKJ = 0f; }

                float maxChargeField = 0f;
                float extraCap = 0f;
                try { if (PowerMaxChargeGet != null) maxChargeField = PowerMaxChargeGet(_cachedPs); } catch { }
                try { if (PowerExtraCapGet != null) extraCap = PowerExtraCapGet(_cachedPs); } catch { }
                float liveMax = maxChargeField + extraCap;
                if (liveMax > 1f) _maxChargeKJ = liveMax;
                else if (PowerCharge01 > 0.02f) _maxChargeKJ = ChargeKJ / PowerCharge01;

                if (!LaserActive && !JamPodActive)
                {
                    float dt = Time.time - _prevChargeSampleT;
                    if (dt >= 0.08f && _prevChargeSampleT > 0f)
                    {
                        float deltaKW = (ChargeKJ - _prevChargeKJ) / dt;
                        if (deltaKW > 0.5f && deltaKW < 50000f)
                            _idleRechargeKW = _idleRechargeKW <= 0.1f ? deltaKW : Mathf.Lerp(_idleRechargeKW, deltaKW, 0.25f);
                        _prevChargeKJ = ChargeKJ;
                        _prevChargeSampleT = Time.time;
                    }
                    else if (_prevChargeSampleT <= 0f)
                    {
                        _prevChargeKJ = ChargeKJ;
                        _prevChargeSampleT = Time.time;
                    }
                }
                else
                {
                    _prevChargeSampleT = 0f;
                    _prevChargeKJ = ChargeKJ;
                }

                if (Time.time >= _nextChargeEval)
                {
                    _nextChargeEval = Time.time + 1.0f;
                    _optimalChargeRatio = ComputeOptimalCharge(_cachedPs);
                }
            }
            else
            {
                _prevChargeSampleT = 0f;
                _prevChargeKJ = 0f;
                _idleRechargeKW = 0f;
                _maxChargeKJ = 0f;
            }
        }

        public void Update(Aircraft ac, WsoDefense defense, WsoAdaptiveLearner learner, bool autoLaserPd, bool autoJamPod, LaserPriorityMode laserPriority = LaserPriorityMode.SelfFirst, bool laserOffensiveBurn = true, JamPodScope jamPodScope = JamPodScope.AllRadars)
        {
            _laserOffensiveBurn = laserOffensiveBurn;
            _jamPodScope = jamPodScope;
            if (!_reflectionChecked)
            {
                _reflectionChecked = true;
                var missing = new List<string>(4);
                if (AcPowerSupplyField == null) missing.Add("Aircraft.powerSupply");
                if (LaserMaxAngleField == null) missing.Add("Laser.maxAngle");
                if (LaserPowerField == null) missing.Add("Laser.power");
                if (LaserPowerRatioField == null) missing.Add("Laser.powerRatio");
                if (SupplyAtChargeField == null) missing.Add("PowerSupply.supplyAtCharge");
                if (MaxPowerField == null) missing.Add("PowerSupply.maxPower");
                if (MissileTargetField == null) missing.Add("Missile.target");
                if (LaserMinChargeField == null) missing.Add("Laser.minCharge");
                if (LaserFireTimeField == null) missing.Add("Laser.fireTime");
                if (TurretTraverseRateField == null) missing.Add("Turret.traverseRate");
                if (TurretElevationRateField == null) missing.Add("Turret.elevationRate");
                if (TurretOnTargetField == null) missing.Add("Turret.onTarget");
                if (PowerMaxChargeField == null) missing.Add("PowerSupply.maxCharge");
                if (PowerExtraCapField == null) missing.Add("PowerSupply.extraCapacitance");
                if (JamPodPowerField == null) missing.Add("JammingPod.power");
                if (TurretTargetField == null) missing.Add("Turret.target");
                if (SarhDetectorUnitField == null) missing.Add("SARHSeeker.detectorUnit");
                if (SarhRadarSourceField == null) missing.Add("SARHSeeker.radarSource");
                if (TdAttachedUnitField == null) missing.Add("TargetDetector.attachedUnit");
                if (missing.Count > 0)
                    SalvoPlugin.Logger.LogWarning("[SALVO][WARN] WsoEnergyEW missing reflected field(s): " + string.Join(", ", missing));
            }

            // Detect completed laser intercept before clearing this tick's state.
            if (_prevLaserTarget != null && _prevLaserTarget.disabled)
            {
                bool wasMissile = _prevLaserTarget is Missile;
                string tgtName = !string.IsNullOrEmpty(_prevLaserTargetName) ? _prevLaserTargetName : (wasMissile ? "MSL" : "AIR");
                WsoUiEvents.Push(CalloutKind.Intercept,
                    wasMissile ? "PD KILL" : "LASER KILL",
                    wasMissile ? "ПЕРЕХВАТ" : "ЛАЗЕР: СБИТ",
                    tgtName, tgtName);
                try { OnLaserKill?.Invoke(ac, _prevLaserTarget, "LASER"); } catch { }
                _prevLaserTarget = null;
                _prevLaserTargetName = "";
            }

            bool prevLaserActive = LaserActive;
            bool prevJamActive = JamPodActive;
            LaserActive = false;
            JamPodActive = false;
            LaserTargetName = "";
            JamPodTargetName = "";
            JamPodSummary = "";
            LaserTargetRef = null;
            LaserTier = 0;
            HasLaser = false;
            HasJamPod = false;
            SuggestRadarOffForCharge = false;
            _activeJamLinks.Clear();

            // SAFE / feature off / aircraft gone: explicitly release any hardware that was firing
            // last frame (only on transition, so idle frames stay allocation- and call-free).
            bool hardStop = ac == null || ac.disabled || ac.weaponStations == null || Time.timeScale <= 0f;
            if (prevLaserActive && (!autoLaserPd || hardStop))
                StopAllLaserOutput();
            if (prevJamActive && (!autoJamPod || hardStop))
                StopAllJamPodOutput();
            if (!autoLaserPd)
            {
                _selectedLaserTarget = null;
                _selectedLaserTier = 3;
                _selectedLaserGateTier = 3;
                _selectedLaserTti = float.MaxValue;
                _prevLaserTarget = null;
                _prevLaserTargetName = "";
                _selectedOffensiveLaserAc = null;
                _laserEngagedTier1 = _laserEngagedTier2 = _laserEngagedTier3 = _laserEngagedTier4 = false;
                _laserCriticalHoldUntil = 0f;
                _laserTier1ChargeHoldUntil = 0f;
            }
            if (!autoJamPod)
            {
                _jamEngagedProactive = false;
                _jamTargets.Clear();
            }

            if (hardStop)
            {
                LaserCriticalBusy = false;
                LaserChargingForTier1 = false;
                _prevJamLinkCount = 0;
                _laserEngagedTier1 = _laserEngagedTier2 = _laserEngagedTier3 = _laserEngagedTier4 = false;
                return;
            }

            if (_cachedPsAc != ac)
                SamplePower(ac);
            float chargeKJ = ChargeKJ;

            // Locate ALL Laser stations & EVERY individual JammingPod by inspecting ws.Weapons directly.
            // On EW-25 Medusa, Radar Jamming Pod sets WeaponInfo.energy=true (uses PowerSupply),
            // so branching on WeaponInfo.energy before jammer swallowed all pods into _laserStations!
            _laserStations.Clear();
            _jamPods.Clear();
            _jamPodStations.Clear();
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (ws == null || ws.WeaponInfo == null) continue;
                bool safetyOn = ws.SafetyIsOn(ac);

                if (ws.Weapons != null && ws.Weapons.Count > 0)
                {
                    bool stHasLaser = false;
                    for (int w = 0; w < ws.Weapons.Count; w++)
                    {
                        var wp = ws.Weapons[w];
                        if (wp is JammingPod jp && jp != null)
                        {
                            HasJamPod = true;
                            if (!safetyOn)
                            {
                                _jamPods.Add(jp);
                                _jamPodStations.Add(ws);
                            }
                        }
                        else if (wp is Laser)
                        {
                            HasLaser = true;
                            stHasLaser = true;
                        }
                    }
                    if (stHasLaser && !safetyOn)
                        _laserStations.Add(ws);
                }
                else if (ws.WeaponInfo.energy && !ws.WeaponInfo.jammer)
                {
                    HasLaser = true;
                    if (!safetyOn)
                        _laserStations.Add(ws);
                }
            }

            if (_loggedHardwareAc != ac && (HasLaser || HasJamPod))
            {
                _loggedHardwareAc = ac;
                SalvoPlugin.Logger.LogInfo(
                    $"[SALVO][EW] Hardware detected on {ac.unitName}: {_laserStations.Count} laser station(s), {_jamPods.Count} jamming pod(s) (HasLaser={HasLaser}, HasJamPod={HasJamPod}).");
            }

            if (!HasLaser && !HasJamPod)
            {
                LaserCriticalBusy = false;
                LaserChargingForTier1 = false;
                _prevJamLinkCount = 0;
                _laserEngagedTier1 = _laserEngagedTier2 = _laserEngagedTier3 = _laserEngagedTier4 = false;
                return;
            }

            bool laserCriticalNow = false;
            bool laserChargingTier1Now = false;
            bool hasTurretAny = false;
            float bestErrDeg = 999f;
            float laserMinChargeKJ = 0f;
            float laserPowerKW = 0f;

            // 1. POINT-DEFENSE LASERS (all safe-off laser stations, top power priority for Tier-1 threats!)
            if (autoLaserPd && _laserStations.Count > 0)
            {
                laserMinChargeKJ = GetLaserMinChargeKJ();
                laserPowerKW = GetLaserPowerKW();
                if (Time.time >= _nextMissileScan)
                {
                    _nextMissileScan = Time.time + 0.22f;
                    // Scan as far as the aircraft's real laser can reach (C-75 Mercator ~80 km),
                    // never a fixed 12 km bubble.
                    float laserScanRange = 0f;
                    for (int s = 0; s < _laserStations.Count; s++)
                    {
                        var lws = _laserStations[s];
                        if (lws != null && lws.WeaponInfo != null && lws.WeaponInfo.targetRequirements.maxRange > laserScanRange)
                            laserScanRange = lws.WeaponInfo.targetRequirements.maxRange;
                    }
                    if (laserScanRange < 500f) laserScanRange = 12000f;
                    RefreshThreatMissileCache(ac, laserScanRange);
                }

                // Throttle selection to 12 Hz, validating cached target between refreshes.
                // Keep burning the locked missile mid-burst unless it died/missed/lost tier priority.
                bool midBurstHold = (_laserEngagedTier1 || _laserEngagedTier2) &&
                                    _selectedLaserTarget != null &&
                                    !_selectedLaserTarget.disabled &&
                                    !_selectedLaserTarget.MissedTarget();
                if (Time.time >= _nextLaserSelect || _selectedLaserTarget == null || _selectedLaserTarget.disabled || _selectedLaserTarget.MissedTarget())
                {
                    _nextLaserSelect = Time.time + 0.083f;
                    Missile picked = SelectBestLaserTarget(ac, _laserStations, defense, laserPriority, chargeKJ, laserMinChargeKJ, laserPowerKW, out int pickedTier, out int pickedGateTier, out float pickedTti);
                    if (midBurstHold && picked != null && picked != _selectedLaserTarget &&
                        pickedTier >= _selectedLaserTier && pickedGateTier >= _selectedLaserGateTier)
                    {
                        bool urgentPreempt = pickedTti <= 4.5f || pickedTti < _selectedLaserTti * 0.45f;
                        // Keep current missile only if not preempted, still valid in _laserCandidates, and still has LOS.
                        bool curStillValid = false;
                        if (!urgentPreempt)
                        {
                            for (int ci = 0; ci < _laserCandidates.Count; ci++)
                            {
                                if (_laserCandidates[ci].Missile == _selectedLaserTarget)
                                {
                                    _selectedLaserTti = _laserCandidates[ci].Tti;
                                    curStillValid = true;
                                    break;
                                }
                            }
                            if (curStillValid)
                            {
                                PersistentID curId = _selectedLaserTarget.persistentID;
                                bool curLos;
                                if (_laserLosCache.TryGetValue(curId, out var lc) && Time.time < lc.Expire)
                                {
                                    curLos = lc.Ok;
                                }
                                else
                                {
                                    curLos = true;
                                    try
                                    {
                                        float curDist = Vector3.Distance(ac.transform.position, _selectedLaserTarget.transform.position);
                                        curLos = ac.LineOfSight(_selectedLaserTarget.transform.position, curDist);
                                    }
                                    catch { }
                                    if (_laserLosCache.Count > 192) _laserLosCache.Clear();
                                    _laserLosCache[curId] = new LosCacheEntry { Ok = curLos, Expire = Time.time + 0.4f };
                                }
                                if (!curLos) curStillValid = false;
                            }
                        }
                        if (!curStillValid)
                        {
                            _selectedLaserTarget = picked;
                            _selectedLaserTier = pickedTier;
                            _selectedLaserGateTier = pickedGateTier;
                            _selectedLaserTti = pickedTti;
                        }
                    }
                    else
                    {
                        _selectedLaserTarget = picked;
                        _selectedLaserTier = pickedTier;
                        _selectedLaserGateTier = pickedGateTier;
                        _selectedLaserTti = pickedTti;
                    }
                }

                Missile bestM = _selectedLaserTarget;
                int tier = _selectedLaserTier;
                int gateTier = _selectedLaserGateTier;
                bool chargeOk = false;

                if (bestM != null)
                {
                    // Missiles ALWAYS preempt the Tier-4 offensive laser burn immediately.
                    _laserEngagedTier4 = false;
                    _selectedOffensiveLaserAc = null;
                    bool wasEngaged = gateTier == 1 ? _laserEngagedTier1
                        : (gateTier == 2 ? _laserEngagedTier2
                        : (gateTier == 3 ? _laserEngagedTier3 : false));
                    chargeOk = EvaluateLaserChargeGate(
                        gateTier,
                        _selectedLaserTti,
                        HasPowerSupply,
                        PowerCharge01,
                        chargeKJ,
                        _maxChargeKJ,
                        laserMinChargeKJ,
                        laserPowerKW,
                        _optimalChargeRatio,
                        wasEngaged);

                    if (gateTier == 1)
                    {
                        _laserEngagedTier1 = chargeOk;
                        _laserEngagedTier2 = false;
                        _laserEngagedTier3 = false;
                        laserCriticalNow = chargeOk;
                        laserChargingTier1Now = true;
                    }
                    else if (gateTier == 2)
                    {
                        _laserEngagedTier1 = false;
                        _laserEngagedTier2 = chargeOk;
                        _laserEngagedTier3 = false;
                    }
                    else if (gateTier == 3)
                    {
                        _laserEngagedTier1 = false;
                        _laserEngagedTier2 = false;
                        _laserEngagedTier3 = chargeOk;
                    }
                    else
                    {
                        _laserEngagedTier1 = false;
                        _laserEngagedTier2 = false;
                        _laserEngagedTier3 = false;
                    }

                    LaserActive = chargeOk;
                    if (chargeOk)
                    {
                        LaserTargetRef = bestM;
                        LaserTier = tier;
                        LaserTargetName = bestM.unitName ?? "MSL";
                        _prevLaserTarget = bestM;
                        _prevLaserTargetName = LaserTargetName;
                    }

                    // Aim every frame. Laser.LateUpdate drops fireCommanded (and disables the beam)
                    // unless Fire() is re-issued within 0.2 s, and FixedUpdate throttles output to
                    // power*0.1f while fireTime < 0.2f. SetTarget keeps the mount slewing without power.
                    if (Time.deltaTime > 0f && Time.timeSinceLevelLoad > _lastLaserFireT)
                    {
                        _lastLaserFireT = Time.timeSinceLevelLoad;
                        for (int ls = 0; ls < _laserStations.Count; ls++)
                        {
                            var laserStation = _laserStations[ls];
                            try
                            {
                                bool hasTurret = laserStation.HasTurret();
                                if (hasTurret)
                                {
                                    hasTurretAny = true;
                                    if (chargeOk)
                                    {
                                        int turretCount = laserStation.TurretCount();
                                        for (int ti = 0; ti < turretCount; ti++)
                                            laserStation.SetStationTurretTarget((byte)ti, bestM.persistentID);
                                    }
                                    else
                                    {
                                        ClearTurretTargets(laserStation);
                                    }
                                }

                                float minErrDeg = 999f;
                                float laserMaxAngle = 2f;
                                if (laserStation.Weapons != null)
                                {
                                    for (int w = 0; w < laserStation.Weapons.Count; w++)
                                    {
                                        if (!(laserStation.Weapons[w] is Laser lz) || lz == null) continue;
                                        try { if (!lz.enabled) lz.enabled = true; } catch { }
                                        lz.SetTarget(bestM);
                                        float ma = LaserMaxAngleGet != null ? LaserMaxAngleGet(lz) : 0f;
                                        if (ma > 0f) laserMaxAngle = Mathf.Max(laserMaxAngle, ma);
                                        float errDeg = Vector3.Angle(lz.transform.forward, bestM.transform.position - lz.transform.position);
                                        if (errDeg < minErrDeg) minErrDeg = errDeg;
                                    }
                                }
                                if (minErrDeg < bestErrDeg) bestErrDeg = minErrDeg;

                                // Fire only when charged AND (no turret OR the mount is inside its
                                // cone): a slow C-75 turret must not have power dumped while slewing.
                                if (chargeOk && (!hasTurret || minErrDeg <= Mathf.Max(laserMaxAngle, 2f)))
                                    laserStation.Fire(ac, bestM);
                            }
                            catch { }
                        }
                    }
                    else if (!chargeOk)
                    {
                        for (int ls = 0; ls < _laserStations.Count; ls++)
                        {
                            try
                            {
                                var laserStation = _laserStations[ls];
                                if (laserStation != null && laserStation.HasTurret())
                                    ClearTurretTargets(laserStation);
                            }
                            catch { }
                        }
                    }
                }
                else
                {
                    _laserEngagedTier1 = false;
                    _laserEngagedTier2 = false;
                    _laserEngagedTier3 = false;

                    // Tier-4 offensive burn ONLY when genuinely safe (no tracked incoming missiles anywhere,
                    // even outside the laser cone or between scans) and enabled by the pilot.
                    bool safeForOffensive = _laserOffensiveBurn && (defense == null || !defense.UnderAttack) && _cachedThreatMissiles.Count == 0;
                    bool offChargeOk = safeForOffensive && EvaluateOffensiveLaserGate(
                        HasPowerSupply,
                        chargeKJ,
                        _maxChargeKJ,
                        laserMinChargeKJ,
                        laserPowerKW,
                        _laserEngagedTier4);

                    if (offChargeOk)
                    {
                        // Validate the held aircraft target, or re-scan at 4 Hz.
                        bool needScan = Time.time >= _nextOffensiveScan ||
                                        _selectedOffensiveLaserAc == null ||
                                        _selectedOffensiveLaserAc.disabled;
                        if (!needScan)
                        {
                            var hqNow = ac.NetworkHQ;
                            if (_selectedOffensiveLaserAc.NetworkHQ == null ||
                                _selectedOffensiveLaserAc.NetworkHQ == hqNow ||
                                (hqNow != null && !hqNow.IsTargetBeingTracked(_selectedOffensiveLaserAc)))
                                needScan = true;
                        }
                        if (needScan)
                        {
                            _nextOffensiveScan = Time.time + 0.25f;
                            _selectedOffensiveLaserAc = SelectBestOffensiveLaserAircraft(ac, _laserStations);
                        }
                    }
                    else
                    {
                        _selectedOffensiveLaserAc = null;
                    }

                    if (offChargeOk && _selectedOffensiveLaserAc != null)
                    {
                        _laserEngagedTier4 = true;
                        _laserEngagedTier1 = false;
                        _laserEngagedTier2 = false;
                        _laserEngagedTier3 = false;
                        LaserActive = true;
                        LaserTargetRef = _selectedOffensiveLaserAc;
                        LaserTier = 4;
                        LaserTargetName = _selectedOffensiveLaserAc.unitName ?? "AIR";
                        _prevLaserTarget = _selectedOffensiveLaserAc;
                        _prevLaserTargetName = LaserTargetName;

                        // Command turret & fire every frame with the same cone check as missile PD.
                        if (Time.deltaTime > 0f && Time.timeSinceLevelLoad > _lastLaserFireT)
                        {
                            _lastLaserFireT = Time.timeSinceLevelLoad;
                            for (int ls = 0; ls < _laserStations.Count; ls++)
                            {
                                var laserStation = _laserStations[ls];
                                try
                                {
                                    bool hasTurret = laserStation.HasTurret();
                                    if (hasTurret)
                                    {
                                        hasTurretAny = true;
                                        int turretCount = laserStation.TurretCount();
                                        for (int ti = 0; ti < turretCount; ti++)
                                            laserStation.SetStationTurretTarget((byte)ti, _selectedOffensiveLaserAc.persistentID);
                                    }

                                    float minErrDeg = 999f;
                                    float laserMaxAngle = 2f;
                                    if (laserStation.Weapons != null)
                                    {
                                        for (int w = 0; w < laserStation.Weapons.Count; w++)
                                        {
                                            if (!(laserStation.Weapons[w] is Laser lz) || lz == null) continue;
                                            try { if (!lz.enabled) lz.enabled = true; } catch { }
                                            lz.SetTarget(_selectedOffensiveLaserAc);
                                            if (LaserMaxAngleGet != null)
                                            {
                                                float ma = LaserMaxAngleGet(lz);
                                                if (ma > 0f) laserMaxAngle = Mathf.Max(laserMaxAngle, ma);
                                            }
                                            float errDeg = Vector3.Angle(lz.transform.forward, _selectedOffensiveLaserAc.transform.position - lz.transform.position);
                                            if (errDeg < minErrDeg) minErrDeg = errDeg;
                                        }
                                    }
                                    if (minErrDeg < bestErrDeg) bestErrDeg = minErrDeg;

                                    if (!hasTurret || minErrDeg <= Mathf.Max(laserMaxAngle, 2f))
                                        laserStation.Fire(ac, _selectedOffensiveLaserAc);
                                }
                                catch { }
                            }
                        }
                    }
                    else
                    {
                        _laserEngagedTier4 = false;
                        _laserEngagedTier1 = false;
                        _laserEngagedTier2 = false;
                        _laserEngagedTier3 = false;
                        for (int ls = 0; ls < _laserStations.Count; ls++)
                        {
                            try
                            {
                                var laserStation = _laserStations[ls];
                                if (laserStation != null && laserStation.HasTurret())
                                    ClearTurretTargets(laserStation);
                            }
                            catch { }
                        }
                    }
                }
            }

            if (laserCriticalNow)
                _laserCriticalHoldUntil = Time.time + 0.6f;
            if (laserChargingTier1Now)
                _laserTier1ChargeHoldUntil = Time.time + 0.45f;
            LaserCriticalBusy = laserCriticalNow || Time.time < _laserCriticalHoldUntil;
            LaserChargingForTier1 = laserChargingTier1Now || Time.time < _laserTier1ChargeHoldUntil;

            bool radarOn = false;
            try { radarOn = ac.radar != null && ac.radar.activated; } catch { }
            SuggestRadarOffForCharge = HasLaser && laserMinChargeKJ > 0f && HasPowerSupply && chargeKJ < laserMinChargeKJ * 1.25f && _selectedLaserTarget != null && radarOn;

            // 2. OFFENSIVE EW JAMMING PODS
            //    Active SARH illuminators and ARH threats run SIMULTANEOUSLY with Laser PD (when charge >= 24%)
            //    so blinding the guiding SAM radar cuts off the root cause instead of relying purely on laser battery!
            if (autoJamPod && _jamPods.Count > 0)
            {
                if (Time.time >= _nextJamTargetScan)
                {
                    _nextJamTargetScan = Time.time + 0.20f;
                    BuildJamTargets(ac, defense);
                    int maxJamTier = _jamPodScope == JamPodScope.SelfOnly ? 1
                        : (_jamPodScope == JamPodScope.AlliesAndSelf ? 2 : 3);
                    for (int t = _jamTargets.Count - 1; t >= 0; t--)
                        if (_jamTargets[t].PriorityTier > maxJamTier) _jamTargets.RemoveAt(t);
                }

                if (_jamTargets.Count > 0)
                {
                    int tier1Count = 0, tier2Count = 0;
                    for (int t = 0; t < _jamTargets.Count; t++)
                    {
                        int pt = _jamTargets[t].PriorityTier;
                        if (pt == 1) tier1Count++;
                        else if (pt == 2) tier2Count++;
                    }

                    // Closest incoming radar threat: pods only need to run inside its
                    // engagement window. A 27 km / 276 s TTI shot must not drain the
                    // capacitor that a break-lock burst or the laser needs.
                    float closestThreatDist = float.MaxValue, closestThreatTti = float.MaxValue;
                    if (defense != null && defense.IncomingRadarCount > 0)
                    {
                        closestThreatDist = defense.UrgentRadarDist;
                        closestThreatTti = defense.UrgentRadarTti;
                    }

                    bool chargeOk;
                    bool onlyThreatTargets = false;
                    bool protectLaser = LaserCriticalBusy || LaserChargingForTier1;
                    if (tier1Count > 0)
                    {
                        // Self threats always win the capacitor: pods focus on them first.
                        bool inPodWindow = closestThreatDist <= 22000f || closestThreatTti <= 16f || PowerCharge01 >= 0.85f;
                        float minCh = LaserCriticalBusy ? 0.24f : ((LaserChargingForTier1 || closestThreatTti > 8f) ? 0.35f : 0.18f);
                        chargeOk = !HasPowerSupply || (inPodWindow && PowerCharge01 >= minCh);
                        onlyThreatTargets = true;
                        _jamEngagedProactive = false;
                    }
                    else if (tier2Count > 0)
                    {
                        // Ally-bound threats: only jam when the laser is not critically busy or charging for Tier-1.
                        chargeOk = !protectLaser && (!HasPowerSupply || PowerCharge01 >= 0.30f);
                        onlyThreatTargets = true;
                        _jamEngagedProactive = false;
                    }
                    else if (!protectLaser)
                    {
                        float totalPodPowerKW = 0f;
                        for (int p = 0; p < _jamPods.Count; p++)
                        {
                            float podKw = 30f;
                            try
                            {
                                if (JamPodPowerGet != null && _jamPods[p] != null)
                                    podKw = JamPodPowerGet(_jamPods[p]);
                            }
                            catch { podKw = 30f; }
                            if (podKw < 1f) podKw = 30f;
                            totalPodPowerKW += podKw;
                        }

                        float laserReserveKJ = (HasLaser && laserMinChargeKJ > 0f) ? laserMinChargeKJ * 1.35f : 0f;
                        bool energySurplus = _idleRechargeKW > 1f && _idleRechargeKW >= totalPodPowerKW * 1.08f;
                        chargeOk = EvaluateProactiveJamGate(
                            HasPowerSupply,
                            PowerCharge01,
                            chargeKJ,
                            laserReserveKJ,
                            energySurplus,
                            _jamEngagedProactive);
                        _jamEngagedProactive = chargeOk;
                    }
                    else
                    {
                        chargeOk = false;
                        _jamEngagedProactive = false;
                    }

                    if (chargeOk)
                    {
                        // Hysteresis on activePods battery tiers (prevents flickering around 32% / 60%)
                        if (!HasPowerSupply)
                        {
                            _jamPodTier = 3;
                        }
                        else if (_jamPodTier == 1)
                        {
                            if (PowerCharge01 >= 0.71f) _jamPodTier = 3;
                            else if (PowerCharge01 >= 0.41f) _jamPodTier = 2;
                        }
                        else if (_jamPodTier == 2)
                        {
                            if (PowerCharge01 >= 0.71f) _jamPodTier = 3;
                            else if (PowerCharge01 < 0.32f) _jamPodTier = 1;
                        }
                        else
                        {
                            if (PowerCharge01 < 0.32f) _jamPodTier = 1;
                            else if (PowerCharge01 < 0.60f) _jamPodTier = 2;
                        }

                        int activePods = _jamPods.Count;
                        if (_jamPodTier == 1) activePods = 1;
                        else if (_jamPodTier == 2) activePods = Mathf.Max(1, _jamPods.Count / 2);
                        // Self threats always get the full pod set when the capacitor allows;
                        // spare pods then cover ally threats by list order (Tier 1 before Tier 2).
                        if (tier1Count > 0 && !protectLaser && PowerCharge01 >= 0.28f)
                            activePods = _jamPods.Count;
                        else if (tier2Count > 0 && !protectLaser && PowerCharge01 >= 0.30f)
                            activePods = Mathf.Min(_jamPods.Count, Mathf.Max(activePods, tier2Count));

                        int eligibleCount = _jamTargets.Count;
                        if (onlyThreatTargets)
                        {
                            // Strictly count the leading entries: Tier 2 only joins when the
                            // capacitor has enough headroom to keep jamming self threats too.
                            int maxEligibleTier = tier1Count > 0 ? (PowerCharge01 >= 0.36f ? 2 : 1) : 2;
                            eligibleCount = 0;
                            for (int t = 0; t < _jamTargets.Count; t++)
                            {
                                if (_jamTargets[t].PriorityTier > maxEligibleTier) break;
                                eligibleCount++;
                            }
                        }

                        if (eligibleCount > 0)
                        {
                            Vector3 inheritedVel = ac.rb != null ? ac.rb.linearVelocity : Vector3.zero;
                            bool anyFired = false;

                            for (int p = 0; p < activePods && p < _jamPods.Count; p++)
                            {
                                var jp = _jamPods[p];
                                if (jp == null) continue;

                                // JammingPod.FixedUpdate calls Unit.Jam on every unit regardless of
                                // antiAir (IL-verified), so every pod can jam the target assigned to it.
                                var podStation = p < _jamPodStations.Count ? _jamPodStations[p] : null;
                                JamTargetEntry entry = _jamTargets[p % eligibleCount];
                                Unit jt = entry.Unit;
                                if (jt == null || jt.disabled) continue;
                                try
                                {
                                    if (!jp.enabled) jp.enabled = true;
                                    jp.SetTarget(jt);
                                    jp.Fire(ac, jt, inheritedVel, podStation, default(GlobalPosition));
                                    if (!anyFired)
                                    {
                                        anyFired = true;
                                        JamPodActive = true;
                                        JamPodTargetName = jt.unitName ?? "RADAR";
                                    }
                                    if (_activeJamLinks.Count < 4)
                                        _activeJamLinks.Add(new JamLinkView(jt, p, entry.IsArh, entry.IsSarhSource));
                                }
                                catch { }
                            }
                        }
                    }
                }
                else
                {
                    _jamEngagedProactive = false;
                }
            }

            // Compact ASCII-safe HUD summary of the active jam links; rebuilt only on change
            // so the hot path stays allocation-free while the link set holds steady.
            if (JamPodActive && _activeJamLinks.Count > 0)
            {
                var firstLink = _activeJamLinks[0];
                if (_cachedJamPodSummary.Length == 0 ||
                    _jamSummaryLinks != _activeJamLinks.Count ||
                    _jamSummaryArh != firstLink.IsArh ||
                    _jamSummarySarh != firstLink.IsSarhSource ||
                    _jamSummaryTarget != JamPodTargetName)
                {
                    _jamSummaryLinks = _activeJamLinks.Count;
                    _jamSummaryArh = firstLink.IsArh;
                    _jamSummarySarh = firstLink.IsSarhSource;
                    _jamSummaryTarget = JamPodTargetName;
                    string raw = firstLink.IsSarhSource
                        ? $"JAM SARH - {JamPodTargetName}"
                        : firstLink.IsArh
                            ? $"JAM ARH - {JamPodTargetName}"
                            : $"JAM x{_activeJamLinks.Count} - {JamPodTargetName}";
                    _cachedJamPodSummary = WsoTheme.SanitizeAscii(raw);
                }
                JamPodSummary = _cachedJamPodSummary;
            }

            if (_prevJamLinkCount == 0 && _activeJamLinks.Count > 0)
            {
                int n = _activeJamLinks.Count;
                string sub = JamPodTargetName;
                WsoUiEvents.Push(CalloutKind.Jam, $"JAM x{n}", $"ПОМЕХА x{n}", sub, sub);
            }
            _prevJamLinkCount = _activeJamLinks.Count;

            if ((LaserActive || JamPodActive) && HasPowerSupply && PowerCharge01 < 0.18f && Time.time >= _nextLowPowerAlert)
            {
                _nextLowPowerAlert = Time.time + 12f;
                WsoUiEvents.Push(CalloutKind.LowPower, "LOW POWER", "НИЗКИЙ ЗАРЯД", "EW RESERVE", "РЕЗЕРВ РЭБ");
            }

            // Throttled decision report: shows exactly which laser gate fails.
            if (Time.time >= _nextDiagLog && (HasLaser || HasJamPod))
            {
                _nextDiagLog = Time.time + 2.5f;
                string lt = _selectedLaserTarget != null ? (_selectedLaserTarget.unitName ?? "MSL") : "-";
                string ltti = _selectedLaserTti < 900f ? _selectedLaserTti.ToString("0.0", CultureInfo.InvariantCulture) : "-";
                string jt = _jamTargets.Count > 0 && _jamTargets[0].Unit != null ? (_jamTargets[0].Unit.unitName ?? "?") : "-";
                float psMaxPower = 0f, curve1 = 0f;
                try
                {
                    if (_cachedPs != null)
                    {
                        if (MaxPowerField != null) psMaxPower = (float)MaxPowerField.GetValue(_cachedPs);
                        if (SupplyAtChargeField != null && SupplyAtChargeField.GetValue(_cachedPs) is AnimationCurve sc)
                            curve1 = sc.Evaluate(1f);
                    }
                }
                catch { }

                float lPower = 0f, lRatio = 0f, lFireTime = 0f;
                try
                {
                    if (_laserStations.Count > 0 && _laserStations[0].Weapons != null)
                    {
                        for (int w = 0; w < _laserStations[0].Weapons.Count; w++)
                        {
                            if (_laserStations[0].Weapons[w] is Laser lz && lz != null)
                            {
                                if (LaserPowerField != null) lPower = (float)LaserPowerField.GetValue(lz);
                                if (LaserPowerRatioField != null) lRatio = (float)LaserPowerRatioField.GetValue(lz);
                                if (LaserFireTimeField != null) lFireTime = (float)LaserFireTimeField.GetValue(lz);
                                break;
                            }
                        }
                    }
                }
                catch { }

                bool diagTurretOn = false;
                try
                {
                    if (_laserStations.Count > 0 && _laserStations[0].HasTurret())
                    {
                        var diagTurret = _laserStations[0].GetTurret();
                        if (diagTurret != null && TurretOnTargetField != null)
                            diagTurretOn = (bool)TurretOnTargetField.GetValue(diagTurret);
                    }
                }
                catch { }

                SalvoPlugin.Logger.LogInfo(
                    "[SALVO][EWDIAG] charge=" + PowerCharge01.ToString("0.00", CultureInfo.InvariantCulture) +
                    " kj=" + chargeKJ.ToString("0", CultureInfo.InvariantCulture) +
                    " maxKJ=" + _maxChargeKJ.ToString("0", CultureInfo.InvariantCulture) +
                    " minChKJ=" + laserMinChargeKJ.ToString("0", CultureInfo.InvariantCulture) +
                    " idleKW=" + _idleRechargeKW.ToString("0.0", CultureInfo.InvariantCulture) +
                    " laserPow=" + lPower.ToString("0.00", CultureInfo.InvariantCulture) +
                    " ratio=" + lRatio.ToString("0.00", CultureInfo.InvariantCulture) +
                    " fireTime=" + lFireTime.ToString("0.00", CultureInfo.InvariantCulture) +
                    " psMax=" + psMaxPower.ToString("0", CultureInfo.InvariantCulture) +
                    " curve1=" + curve1.ToString("0.00", CultureInfo.InvariantCulture) +
                    " opt=" + _optimalChargeRatio.ToString("0.00", CultureInfo.InvariantCulture) +
                    " laserSt=" + _laserStations.Count +
                    " hasTurret=" + hasTurretAny + " turretOn=" + diagTurretOn +
                    " errDeg=" + bestErrDeg.ToString("0.0", CultureInfo.InvariantCulture) +
                    " laser=" + LaserActive + " tier=" + LaserTier + " tgt=" + lt + " tti=" + ltti +
                    " gates(seen=" + _diagLaserSeen + ",range=" + _diagLaserRange + ",cone=" + _diagLaserCone +
                    ",los=" + _diagLaserLosOk + "/" + _diagLaserLosTried + ")" +
                    " pods=" + _jamPods.Count + " jam=" + JamPodActive +
                    " podTargets=" + _jamTargets.Count + " podTarget=" + jt +
                    " radOff=" + SuggestRadarOffForCharge);
            }
        }

        internal static bool EvaluateLaserChargeGate(
            int tier,
            float ttiSec,
            bool hasPowerSupply,
            float charge01,
            float chargeKJ,
            float maxChargeKJ,
            float minChargeKJ,
            float laserPowerKW,
            float optimalChargeRatio,
            bool wasEngaged)
        {
            if (!hasPowerSupply) return true;

            // HARD FLOOR (EVEN FOR Tier-1 critical tti <= 4.5s!):
            // Laser.FixedUpdate zeroes powerRatio below minCharge, so firing there only drains the battery.
            if (minChargeKJ > 0f && chargeKJ <= minChargeKJ * 1.03f) return false;

            bool useKJ = minChargeKJ > 0f && maxChargeKJ > 1f;
            float engage = Mathf.Clamp(optimalChargeRatio, 0.15f, 0.90f);
            // Full kill-burst energy (~2.2s continuous beam above 1.20*minCharge so C-75 finishes
            // a missile in ONE uninterrupted burn instead of stuttering 0.5s on / off).
            float killBurstKJ = useKJ
                ? Mathf.Min(maxChargeKJ * 0.85f, minChargeKJ * 1.20f + Mathf.Min(laserPowerKW * 2.2f, maxChargeKJ * 0.35f))
                : 0f;

            if (tier == 1)
            {
                if (ttiSec <= 4.5f)
                {
                    if (useKJ)
                    {
                        float emergEngageKJ = Mathf.Min(maxChargeKJ * 0.85f, minChargeKJ * 1.20f + Mathf.Min(laserPowerKW * 0.9f, maxChargeKJ * 0.15f));
                        return wasEngaged ? (chargeKJ > minChargeKJ * 1.03f) : (chargeKJ >= emergEngageKJ);
                    }
                    return charge01 >= 0.08f;
                }

                // Non-critical Tier 1: engage only when enough kJ for a full kill burst.
                if (useKJ)
                    return wasEngaged ? (chargeKJ >= minChargeKJ * 1.08f) : (chargeKJ >= killBurstKJ);
                return wasEngaged ? charge01 >= Mathf.Max(0.10f, engage * 0.60f) : charge01 >= engage;
            }

            if (tier == 2)
            {
                // Ally-bound enemy missiles: on high-cap laser platforms (C-75) gate by real kJ
                // instead of 42% (8.6 MJ), keeping a full emergency self-defense reserve.
                if (useKJ)
                {
                    float allyEngageKJ = Mathf.Min(maxChargeKJ * 0.85f, killBurstKJ + Mathf.Min(laserPowerKW * 1.0f, maxChargeKJ * 0.10f));
                    float allyHoldKJ = Mathf.Min(allyEngageKJ, minChargeKJ * 1.20f + Mathf.Min(laserPowerKW * 0.8f, maxChargeKJ * 0.08f));
                    return wasEngaged ? (chargeKJ >= allyHoldKJ) : (chargeKJ >= allyEngageKJ);
                }
                return wasEngaged ? charge01 >= 0.26f : charge01 >= 0.42f;
            }

            // Tier 3 (opportunistic): real kJ headroom on C-75 instead of 72% (14.7 MJ).
            if (useKJ)
            {
                float oppEngageKJ = Mathf.Min(maxChargeKJ * 0.85f, Mathf.Max(killBurstKJ * 1.5f, maxChargeKJ * 0.38f));
                return wasEngaged ? (chargeKJ >= killBurstKJ) : (chargeKJ >= oppEngageKJ);
            }
            // Hold hysteresis at ~60% so the Tier-3 beam does not flicker around 72%.
            return wasEngaged ? charge01 >= 0.60f : charge01 >= 0.72f;
        }

        internal static bool EvaluateProactiveJamGate(
            bool hasPowerSupply,
            float charge01,
            float chargeKJ,
            float laserReserveKJ,
            bool energySurplus,
            bool wasEngaged)
        {
            if (!hasPowerSupply) return true;
            if (laserReserveKJ > 0f && chargeKJ < (wasEngaged ? laserReserveKJ * 0.90f : laserReserveKJ))
                return false;
            if (energySurplus)
                return wasEngaged ? charge01 >= 0.36f : charge01 >= 0.48f;
            return wasEngaged ? charge01 >= 0.58f : charge01 >= 0.74f;
        }

        // Tier-4 offensive anti-aircraft burn: needs a real laser (>= 400 kW) or a big
        // capacitor (>= 10 MJ), engages at >= 15 MJ (or 78% of max), holds down to 10 MJ.
        internal static bool EvaluateOffensiveLaserGate(
            bool hasPowerSupply,
            float chargeKJ,
            float maxChargeKJ,
            float minChargeKJ,
            float laserPowerKW,
            bool wasEngaged)
        {
            if (laserPowerKW < 400f && maxChargeKJ < 10000f) return false;
            if (!hasPowerSupply) return false;
            if (minChargeKJ > 0f && chargeKJ <= minChargeKJ * 1.03f) return false;
            float holdKJ = Mathf.Max(10000f, minChargeKJ * 2.0f);
            float engageKJ = Mathf.Max(holdKJ, Mathf.Min(15000f, Mathf.Max(10000f, maxChargeKJ * 0.78f)));
            return wasEngaged ? (chargeKJ >= holdKJ) : (chargeKJ >= engageKJ);
        }

        private static void ClearTurretTargets(WeaponStation ws)
        {
            if (ws == null || !ws.HasTurret() || ws.Turrets == null) return;
            for (int ti = 0; ti < ws.Turrets.Count; ti++)
            {
                var tur = ws.Turrets[ti];
                if (tur == null) continue;
                try
                {
                    object cur = TurretTargetField != null ? TurretTargetField.GetValue(tur) : null;
                    if (TurretTargetField == null || cur != null)
                        ws.SetStationTurretTarget((byte)ti, PersistentID.None);
                }
                catch { }
            }
        }

        private void StopAllLaserOutput()
        {
            for (int ls = 0; ls < _laserStations.Count; ls++)
            {
                var ws = _laserStations[ls];
                if (ws == null) continue;
                try { if (ws.HasTurret()) ClearTurretTargets(ws); } catch { }
                if (ws.Weapons == null) continue;
                for (int w = 0; w < ws.Weapons.Count; w++)
                {
                    if (!(ws.Weapons[w] is Laser lz) || lz == null) continue;
                    try { lz.SetTarget(null); } catch { }
                    try
                    {
                        if (LaserFireCommandedField != null) LaserFireCommandedField.SetValue(lz, false);
                    }
                    catch { }
                }
            }
        }

        private void StopAllJamPodOutput()
        {
            for (int p = 0; p < _jamPods.Count; p++)
            {
                var jp = _jamPods[p];
                if (jp == null) continue;
                try { jp.SetTarget(null); } catch { }
            }
        }

        private float GetLaserMinChargeKJ()
        {
            if (LaserMinChargeGet == null) return 0f;
            try
            {
                for (int ls = 0; ls < _laserStations.Count; ls++)
                {
                    var ws = _laserStations[ls];
                    if (ws == null || ws.Weapons == null) continue;
                    for (int w = 0; w < ws.Weapons.Count; w++)
                    {
                        if (ws.Weapons[w] is Laser lz && lz != null)
                            return LaserMinChargeGet(lz);
                    }
                }
            }
            catch { }
            return 0f;
        }

        private float GetLaserPowerKW()
        {
            if (LaserPowerGet == null) return 0f;
            try
            {
                for (int ls = 0; ls < _laserStations.Count; ls++)
                {
                    var ws = _laserStations[ls];
                    if (ws == null || ws.Weapons == null) continue;
                    for (int w = 0; w < ws.Weapons.Count; w++)
                    {
                        if (ws.Weapons[w] is Laser lz && lz != null)
                            return LaserPowerGet(lz);
                    }
                }
            }
            catch { }
            return 0f;
        }

        private static float ComputeOptimalCharge(PowerSupply ps)
        {
            try
            {
                if (SupplyAtChargeField == null || ps == null) return 0.5f;
                if (!(SupplyAtChargeField.GetValue(ps) is AnimationCurve curve) || curve == null) return 0.5f;

                float max = 0f;
                for (float x = 0.05f; x <= 1.001f; x += 0.05f)
                    max = Mathf.Max(max, curve.Evaluate(x));
                if (max <= 0.0001f) return 0.5f;

                for (float x = 0.05f; x <= 1.001f; x += 0.05f)
                    if (curve.Evaluate(x) >= max * 0.90f) return x;
            }
            catch { }
            return 0.5f;
        }

        private void RefreshThreatMissileCache(Aircraft ac, float scanRangeM)
        {
            _cachedThreatMissiles.Clear();
            _threatMissileSeen.Clear();
            var hq = ac.NetworkHQ;
            if (hq == null) return;

            Vector3 acPos = ac.transform.position;
            float maxScanR2 = scanRangeM * scanRangeM;

            var mws = ac.GetMissileWarningSystem();
            if (mws != null && mws.knownMissiles != null)
            {
                var known = mws.knownMissiles;
                for (int i = 0; i < known.Count; i++)
                {
                    var mi = known[i];
                    if (mi == null || mi.disabled) continue;
                    if (mi.NetworkHQ == null || mi.NetworkHQ == hq) continue;
                    if ((mi.transform.position - acPos).sqrMagnitude > maxScanR2) continue;
                    if (_threatMissileSeen.Add(mi.persistentID))
                        _cachedThreatMissiles.Add(mi);
                }
            }

            if (hq.trackingDatabase != null)
            {
                foreach (var kv in hq.trackingDatabase)
                {
                    var ti = kv.Value;
                    if (ti == null || !ti.Observed()) continue;
                    if (!ti.TryGetUnit(out Unit u) || !(u is Missile mi) || mi.disabled || mi.NetworkHQ == null || mi.NetworkHQ == hq) continue;
                    if ((mi.transform.position - acPos).sqrMagnitude > maxScanR2) continue;
                    if (_threatMissileSeen.Add(mi.persistentID))
                        _cachedThreatMissiles.Add(mi);
                }
            }

            if (_selectedLaserTarget != null)
            {
                bool trackedByHq = hq.IsTargetBeingTracked(_selectedLaserTarget);
                bool inMws = false;
                if (!trackedByHq && mws != null && mws.knownMissiles != null)
                    inMws = mws.knownMissiles.Contains(_selectedLaserTarget);
                if (!trackedByHq && !inMws)
                {
                    _selectedLaserTarget = null;
                    LaserTargetRef = null;
                    LaserActive = false;
                    LaserTargetName = "";
                }
            }
        }

        private DefFlags GetDefFlags(Unit u)
        {
            if (u == null) return default;
            var def = u.definition;
            if (def != null && _defCache.TryGetValue(def, out var cached))
                return cached;
            var flags = new DefFlags
            {
                Category = WsoDoctrineStore.Classify(u),
                HasPointDefense = WsoDoctrineStore.HasPointDefense(u)
            };
            if (def != null) _defCache[def] = flags;
            return flags;
        }

        // Verified in Assembly-CSharp: JammingPod rotates directionTransform 360 deg with NO cone check.
        // Its only hard gate is HQ tracking + unobstructed terrain Linecast to radar scan point.
        private bool HasJamLos(Vector3 acPos, Unit target)
        {
            if (target == null || target.disabled) return false;

            PersistentID pid = target.persistentID;
            if (_jamLosCache.TryGetValue(pid, out var cached) && Time.time < cached.Expire)
                return cached.Ok;

            bool ok = true;
            try
            {
                Transform pt = target.radar != null ? target.radar.GetScanPoint() : target.transform;
                if (pt == null) pt = target.transform;
                ok = !Physics.Linecast(acPos, pt.position, out _, PhysicsLayers.StaticsMask);
            }
            catch
            {
                ok = true;
            }

            if (_jamLosCache.Count > 192) _jamLosCache.Clear();
            _jamLosCache[pid] = new LosCacheEntry { Ok = ok, Expire = Time.time + 0.35f };
            return ok;
        }

        private static Unit ResolveSarhIlluminator(Missile mi)
        {
            if (mi == null) return null;
            try
            {
                var sarh = mi.GetComponent<SARHSeeker>();
                if (sarh != null)
                {
                    if (SarhDetectorUnitField != null && SarhDetectorUnitField.GetValue(sarh) is Unit det && det != null && !det.disabled)
                        return det;
                    if (SarhRadarSourceField != null && SarhRadarSourceField.GetValue(sarh) is TargetDetector td && td != null)
                    {
                        Unit att = td.GetAttachedUnit();
                        if (att == null && TdAttachedUnitField != null)
                            att = TdAttachedUnitField.GetValue(td) as Unit;
                        if (att != null && !att.disabled)
                            return att;
                    }
                }
            }
            catch { }

            try
            {
                if (mi.owner != null && !mi.owner.disabled && mi.owner.HasRadarEmission())
                    return mi.owner;
            }
            catch { }
            return null;
        }

        private static bool IsTargetInLaserStationCone(WeaponStation ws, Vector3 acFwd, Vector3 toTarget, out float slewTime)
        {
            slewTime = 0f;
            Vector3 aimDir = acFwd;
            float maxCone = 75f;
            try
            {
                if (ws.HasTurret())
                {
                    Turret turret = ws.Turrets != null && ws.Turrets.Count > 0 ? ws.Turrets[0] : ws.GetTurret();
                    if (ws.GetFiringConeDirection(out Vector3 cd, out float ca) && ca > 1f)
                    {
                        // Trust the turret's real FiringCone: never overwrite it with acFwd/90 deg!
                        aimDir = cd;
                        maxCone = ca;
                    }
                    else
                    {
                        float tr = ws.TurretTraverseRange();
                        if (tr >= 170f)
                        {
                            // Full 360-degree roof turret (C-75 Mercator): can engage beam/rear missiles too.
                            aimDir = toTarget;
                            maxCone = 180f;
                        }
                        else
                        {
                            aimDir = turret != null ? turret.transform.forward : acFwd;
                            maxCone = tr > 1f ? Mathf.Max(tr, 90f) : 90f;
                        }
                    }

                    // Slew estimate from real turret rates (deg/s).
                    float rateDegPerSec = 0f;
                    if (turret != null)
                    {
                        float trRate = TurretTraverseRateGet != null ? TurretTraverseRateGet(turret) : 0f;
                        float erRate = TurretElevationRateGet != null ? TurretElevationRateGet(turret) : 0f;
                        rateDegPerSec = Mathf.Max(trRate, erRate);
                    }
                    if (rateDegPerSec <= 0.1f) rateDegPerSec = 5f;
                    slewTime = Vector3.Angle(turret != null ? turret.transform.forward : aimDir, toTarget) / rateDegPerSec;
                }
                else
                {
                    if (ws.GetFiringConeDirection(out Vector3 cd, out float ca) && ca > 1f)
                    {
                        aimDir = cd;
                        maxCone = ca;
                    }
                    if (ws.Weapons != null)
                    {
                        for (int w = 0; w < ws.Weapons.Count; w++)
                        {
                            if (ws.Weapons[w] is Laser lz && lz != null)
                            {
                                float ma = LaserMaxAngleGet != null ? LaserMaxAngleGet(lz) : 0f;
                                if (ma > maxCone)
                                {
                                    maxCone = ma;
                                    aimDir = lz.transform.forward;
                                }
                                break;
                            }
                        }
                    }
                    slewTime = 0f;
                }
            }
            catch { }
            return maxCone >= 179f || Vector3.Angle(aimDir, toTarget) <= maxCone;
        }

        // Policy 4: a missile is visible only if the HQ has an observed track for it or our MWS sees it.
        private static bool IsMissileObservedNow(Aircraft ac, Missile mi)
        {
            if (ac == null || mi == null) return false;
            var hq = ac.NetworkHQ;
            if (hq != null && hq.trackingDatabase != null &&
                hq.trackingDatabase.TryGetValue(mi.persistentID, out var ti) &&
                ti != null && ti.Observed()) return true;
            try
            {
                var mws = ac.GetMissileWarningSystem();
                if (mws != null && mws.knownMissiles != null && mws.knownMissiles.Contains(mi)) return true;
            }
            catch { }
            return false;
        }

        private Missile SelectBestLaserTarget(Aircraft ac, List<WeaponStation> laserStations, WsoDefense defense, LaserPriorityMode laserPriority, float chargeKJ, float laserMinChargeKJ, float laserPowerKW, out int bestTier, out int bestGateTier, out float bestTti)
        {
            bestTier = 3;
            bestGateTier = 3;
            bestTti = float.MaxValue;
            if (_cachedThreatMissiles.Count == 0 || laserStations.Count == 0) return null;

            Vector3 acPos = ac.transform.position;
            Vector3 acFwd = ac.transform.forward;

            // Compute the union envelope across all safe-off laser stations from their REAL max range
            // (no 10.5 km cap: the C-75 Mercator laser reaches much further).
            float maxRange = 0f;
            for (int s = 0; s < laserStations.Count; s++)
            {
                var ws = laserStations[s];
                if (ws != null && ws.WeaponInfo != null && ws.WeaponInfo.targetRequirements.maxRange > 500f)
                {
                    float r = ws.WeaponInfo.targetRequirements.maxRange;
                    if (r > maxRange) maxRange = r;
                }
            }
            if (maxRange < 500f) maxRange = 8500f;

            _laserCandidates.Clear();
            _diagLaserSeen = _cachedThreatMissiles.Count;
            _diagLaserRange = 0;
            _diagLaserCone = 0;
            _diagLaserLosTried = 0;
            _diagLaserLosOk = 0;

            for (int i = 0; i < _cachedThreatMissiles.Count; i++)
            {
                var mi = _cachedThreatMissiles[i];
                if (mi == null || mi.disabled || mi.MissedTarget()) continue;

                // Policy 4: only engage missiles the aircraft can actually see right now
                // (observed HQ track or MWS known missile), never a stale/unobserved track.
                if (!IsMissileObservedNow(ac, mi)) continue;

                Vector3 toM = mi.transform.position - acPos;
                float dist = toM.magnitude;
                if (dist < 60f || dist > maxRange) continue;
                _diagLaserRange++;

                bool inAnyCone = false;
                float bestSlewTime = float.MaxValue;
                for (int s = 0; s < laserStations.Count; s++)
                {
                    if (!IsTargetInLaserStationCone(laserStations[s], acFwd, toM, out float slewTime)) continue;
                    inAnyCone = true;
                    if (slewTime < bestSlewTime) bestSlewTime = slewTime;
                }
                if (!inAnyCone) continue;
                _diagLaserCone++;

                WeaponInfo wi = mi.GetWeaponInfo();
                bool isNukeOrBallistic = wi != null && (wi.nuclear || wi.strategic || wi.overHorizon);

                // targetID can be invalid while the missile is still guiding: fall back to the
                // real Missile.target field so a missile aimed at US is never mistaken for an ally's.
                Unit mt = null;
                if (!mi.targetID.NotValid) UnitRegistry.TryGetUnit(mi.targetID, out mt);
                if (mt == null && MissileTargetField != null)
                    mt = MissileTargetField.GetValue(mi) as Unit;

                bool targetsMe = (mt == ac);
                bool targetsAlly = (mt != null && !targetsMe && mt.NetworkHQ == ac.NetworkHQ);

                // Do not burn laser charge on a missile that threatens nobody on our side
                // (still guiding on its own enemy target, already spent, or a decoy).
                if (!targetsMe && !targetsAlly && !isNukeOrBallistic) continue;

                // Who is actually in more danger? Rank by time-to-impact on the
                // missile's own target (self or ally), not by a fixed self-first tier.
                float ttiToTarget;
                if (mt != null)
                {
                    float mDist = Vector3.Distance(mi.transform.position, mt.transform.position);
                    float mSpd = mi.rb != null ? mi.rb.linearVelocity.magnitude : 400f;
                    ttiToTarget = mDist / Mathf.Max(mSpd, 100f);
                }
                else
                {
                    float mSpd = mi.rb != null ? mi.rb.linearVelocity.magnitude : 400f;
                    ttiToTarget = dist / Mathf.Max(mSpd, 100f);
                }

                int gateTier = (targetsMe || isNukeOrBallistic) ? 1 : (targetsAlly ? 2 : 3);
                int tier;
                float score = (1f / (ttiToTarget + 1f)) * 1000f;
                if (isNukeOrBallistic) score *= 4f;
                if (mt != null && mt.definition != null)
                    score *= 1f + Mathf.Clamp(mt.definition.value, 0f, 200f) / 200f * 0.35f;

                if (laserPriority == LaserPriorityMode.AlliesFirst)
                {
                    if (isNukeOrBallistic || targetsAlly)
                    {
                        tier = 1;
                    }
                    else if (targetsMe)
                    {
                        // Smart geometry override: even under AlliesFirst, a missile directly threatening
                        // us right now or sitting in front of the turret gets promoted to Tier 1!
                        bool urgentSelf = ttiToTarget <= 5.5f || (bestSlewTime <= 0.6f && dist <= 12000f);
                        tier = urgentSelf ? 1 : 2;
                        if (urgentSelf) score *= 1.45f;
                    }
                    else
                    {
                        tier = 3;
                    }
                }
                else if (laserPriority == LaserPriorityMode.Balanced)
                {
                    tier = (isNukeOrBallistic || targetsMe || targetsAlly) ? 1 : 3;
                    if (targetsMe && ttiToTarget <= 6.0f) score *= 1.35f;
                }
                else // SelfFirst
                {
                    tier = gateTier;
                }
                if (tier == 3) score *= 0.15f;

                // Account for a slow turret: prefer targets the mount can actually reach in time.
                if (bestSlewTime < float.MaxValue && bestSlewTime > 0.01f)
                    score *= 1f / (1f + bestSlewTime * 0.5f);

                // When perpendicular (notched 90 deg) with built-in RadarJammer actively firing,
                // let cheap ECM break the lock on incoming radar missiles instead of burning the
                // high-wattage laser (even at >= 72% cap). Re-escalate when impact <= 5.0s or nuke/ballistic.
                if (targetsMe && defense != null && defense.JammerActive &&
                    defense.Notch.Active && defense.Notch.IsNotched &&
                    mi == defense.UrgentRadarThreat &&
                    !WsoDefense.IsIrSeeker(mi) && ttiToTarget > 5.0f && !isNukeOrBallistic)
                {
                    continue;
                }

                _laserCandidates.Add(new LaserCandidate { Missile = mi, Tier = tier, GateTier = gateTier, Score = score, Dist = dist, Tti = ttiToTarget });
            }

            if (_laserCandidates.Count == 0) return null;

            // Self first, then allies, then opportunistic; danger inside each tier.
            _laserCandidates.Sort(LaserCandidateComparer);

            // Check LOS deeper than 4: with terrain masking, the top-4 by score can all be
            // hidden while a lower-ranked missile is perfectly visible to the laser.
            if (_laserLosCache.Count > 192) _laserLosCache.Clear();

            int losLimit = Mathf.Min(10, _laserCandidates.Count);
            for (int i = 0; i < losLimit; i++)
            {
                var c = _laserCandidates[i];
                PersistentID mid = c.Missile.persistentID;

                // 0.4 s LOS cache: at 12 Hz selection this caps raycasts per missile
                // instead of flooding Physics.Linecast and causing frame drops.
                bool los;
                if (_laserLosCache.TryGetValue(mid, out var lc) && Time.time < lc.Expire)
                {
                    los = lc.Ok;
                }
                else
                {
                    los = true;
                    try { los = ac.LineOfSight(c.Missile.transform.position, c.Dist); } catch { }
                    _laserLosCache[mid] = new LosCacheEntry { Ok = los, Expire = Time.time + 0.4f };
                }
                _diagLaserLosTried++;
                if (los)
                {
                    // Skip unaffordable ally/opportunistic candidates when capacitor is in reserve band
                    // so an affordable self-defense threat (gateTier=1) is never starved by AlliesFirst/Balanced!
                    bool wasEng = c.GateTier == 1 ? _laserEngagedTier1
                        : (c.GateTier == 2 ? _laserEngagedTier2
                        : (c.GateTier == 3 ? _laserEngagedTier3 : false));
                    bool canAfford = EvaluateLaserChargeGate(
                        c.GateTier, c.Tti, HasPowerSupply, PowerCharge01,
                        chargeKJ, _maxChargeKJ, laserMinChargeKJ, laserPowerKW,
                        _optimalChargeRatio, wasEng);
                    if (!canAfford && c.GateTier > 1) continue;
                    _diagLaserLosOk++;
                    bestTier = c.Tier;
                    bestGateTier = c.GateTier;
                    bestTti = c.Tti;
                    return c.Missile;
                }
            }
            return null;
        }

        // Tier-4 offensive anti-aircraft target: enemy aircraft tracked by our own HQ,
        // inside laser range/cone, highest value & closest first. Top-6 by score, LOS-gated.
        private Aircraft SelectBestOffensiveLaserAircraft(Aircraft ac, List<WeaponStation> laserStations)
        {
            if (ac == null || laserStations == null || laserStations.Count == 0) return null;
            var hq = ac.NetworkHQ;
            if (hq == null || hq.trackingDatabase == null) return null;

            Vector3 acPos = ac.transform.position;
            Vector3 acFwd = ac.transform.forward;

            float maxRange = 0f;
            for (int s = 0; s < laserStations.Count; s++)
            {
                var ws = laserStations[s];
                if (ws != null && ws.WeaponInfo != null && ws.WeaponInfo.targetRequirements.maxRange > 500f)
                {
                    float r = ws.WeaponInfo.targetRequirements.maxRange;
                    if (r > maxRange) maxRange = r;
                }
            }
            if (maxRange < 500f) maxRange = 8500f;

            _offTopCount = 0;
            foreach (var kv in hq.trackingDatabase)
            {
                var ti = kv.Value;
                if (ti == null || !ti.Observed()) continue;
                if (ti == null || !ti.TryGetUnit(out Unit u) || u == null || u.disabled) continue;
                if (!(u is Aircraft enemyAc) || enemyAc.disabled) continue;
                if (enemyAc.NetworkHQ == null || enemyAc.NetworkHQ == hq) continue;
                if (!hq.IsTargetBeingTracked(enemyAc)) continue;

                Vector3 toE = enemyAc.transform.position - acPos;
                float dist = toE.magnitude;
                if (dist < 60f || dist > maxRange) continue;

                bool inAnyCone = false;
                for (int s = 0; s < laserStations.Count; s++)
                {
                    if (!IsTargetInLaserStationCone(laserStations[s], acFwd, toE, out _)) continue;
                    inAnyCone = true;
                    break;
                }
                if (!inAnyCone) continue;

                float val = enemyAc.definition != null ? Mathf.Clamp(enemyAc.definition.value, 0f, 200f) : 0f;
                float score = (1f + val * 0.02f) * (maxRange - dist + 1f);

                if (_offTopCount < 6)
                {
                    _offTopAc[_offTopCount] = enemyAc;
                    _offTopScore[_offTopCount] = score;
                    _offTopCount++;
                }
                else
                {
                    int minIdx = 0;
                    for (int k = 1; k < 6; k++)
                        if (_offTopScore[k] < _offTopScore[minIdx]) minIdx = k;
                    if (score > _offTopScore[minIdx])
                    {
                        _offTopAc[minIdx] = enemyAc;
                        _offTopScore[minIdx] = score;
                    }
                }
            }

            if (_offTopCount == 0) return null;

            // Sort descending by score.
            for (int i = 0; i < _offTopCount; i++)
            {
                int best = i;
                for (int j = i + 1; j < _offTopCount; j++)
                    if (_offTopScore[j] > _offTopScore[best]) best = j;
                if (best != i)
                {
                    var ta = _offTopAc[i]; _offTopAc[i] = _offTopAc[best]; _offTopAc[best] = ta;
                    float ts = _offTopScore[i]; _offTopScore[i] = _offTopScore[best]; _offTopScore[best] = ts;
                }
            }

            // 0.4 s LOS cache: same zero-flood guard as missile selection.
            if (_laserLosCache.Count > 192) _laserLosCache.Clear();
            for (int i = 0; i < _offTopCount; i++)
            {
                var cand = _offTopAc[i];
                if (cand == null || cand.disabled) continue;
                PersistentID aid = cand.persistentID;
                bool los;
                if (_laserLosCache.TryGetValue(aid, out var lc) && Time.time < lc.Expire)
                {
                    los = lc.Ok;
                }
                else
                {
                    los = true;
                    try { los = ac.LineOfSight(cand.transform.position, Vector3.Distance(acPos, cand.transform.position)); } catch { }
                    _laserLosCache[aid] = new LosCacheEntry { Ok = los, Expire = Time.time + 0.4f };
                }
                if (los) return cand;
            }
            return null;
        }

        // Priority: ALL active SARH illuminators -> non-HOJ ARH missiles (1 pod each) -> proactive radars (360 deg + LOS).
        private void BuildJamTargets(Aircraft ac, WsoDefense defense)
        {
            _jamTargets.Clear();
            _jamSeen.Clear();
            _arhThreats.Clear();
            _sarhSources.Clear();
            _sarhSourceDists.Clear();
            _allyArhThreats.Clear();
            _allySarhSources.Clear();
            _allySarhSourceDists.Clear();
            if (ac == null || ac.disabled) return;

            Vector3 acPos = ac.transform.position;
            var hq = ac.NetworkHQ;
            var mws = ac.GetMissileWarningSystem();

            if (mws != null && mws.knownMissiles != null)
            {
                Vector3 acVel = ac.rb != null ? ac.rb.linearVelocity : Vector3.zero;
                for (int i = 0; i < mws.knownMissiles.Count; i++)
                {
                    var mi = mws.knownMissiles[i];
                    if (mi == null || mi.disabled) continue;
                    Vector3 toAc = acPos - mi.transform.position;
                    float miDist = toAc.magnitude;
                    Vector3 miVel = mi.rb != null ? mi.rb.linearVelocity : mi.transform.forward * 400f;
                    float closing = miDist > 1f ? Vector3.Dot(miVel - acVel, toAc / miDist) : 0f;
                    if (!WsoDefense.ShouldTrackRadarMissile(mi.disabled, mi.MissedTarget(), mi.LosingGround(), closing, miDist))
                        continue;

                    WsoDefense.SeekerKind seekerKind = WsoDefense.GetSeekerKind(mi);
                    if (seekerKind == WsoDefense.SeekerKind.ArhNoHoj)
                    {
                        bool trackedMissile = hq == null || hq.IsTargetBeingTracked(mi);
                        if (trackedMissile && HasJamLos(acPos, mi))
                            _arhThreats.Add(mi);
                    }
                    else if (seekerKind == WsoDefense.SeekerKind.ArhHoj)
                    {
                        Unit ow = mi.owner;
                        if (ow != null && !ow.disabled && ow.NetworkHQ != hq &&
                            (hq == null || hq.IsTargetBeingTracked(ow)) &&
                            HasJamLos(acPos, ow))
                        {
                            RecordSarhSource(ow, miDist);
                        }
                    }
                    else if (seekerKind == WsoDefense.SeekerKind.Sarh || (seekerKind == WsoDefense.SeekerKind.Unknown && !WsoDefense.IsIrSeeker(mi)))
                    {
                        Unit illum = ResolveSarhIlluminator(mi);
                        bool addedIllum = false;
                        if (illum != null && !illum.disabled && illum.NetworkHQ != hq &&
                            (hq == null || hq.IsTargetBeingTracked(illum)) &&
                            HasJamLos(acPos, illum))
                        {
                            RecordSarhSource(illum, miDist);
                            addedIllum = true;
                        }

                        // If launcher/illuminator wasn't the same unit and launcher also emits radar, add it as backup.
                        Unit ow = mi.owner;
                        if (ow != null && ow != illum && !ow.disabled && ow.NetworkHQ != hq &&
                            (hq == null || hq.IsTargetBeingTracked(ow)) &&
                            HasJamLos(acPos, ow))
                        {
                            bool owRadar = false;
                            try { owRadar = ow.HasRadarEmission(); } catch { }
                            if (owRadar || !addedIllum)
                            {
                                RecordSarhSource(ow, miDist + (owRadar ? 100f : 5000f));
                                addedIllum = true;
                            }
                        }

                        if (!addedIllum && (hq == null || hq.IsTargetBeingTracked(mi)) && HasJamLos(acPos, mi))
                            _arhThreats.Add(mi);
                    }
                }
            }

            // TIER 2: ally-bound threats. One fast pass over all units, inside the 5 Hz throttle.
            var all = UnitRegistry.allUnits;
            if (all != null)
            {
                float maxPodRange = 0f;
                for (int s = 0; s < _jamPodStations.Count; s++)
                {
                    var ws = _jamPodStations[s];
                    if (ws != null && ws.WeaponInfo != null && ws.WeaponInfo.targetRequirements.maxRange > maxPodRange)
                        maxPodRange = ws.WeaponInfo.targetRequirements.maxRange;
                }
                if (maxPodRange < 55000f) maxPodRange = 55000f;
                float maxPodRange2 = maxPodRange * maxPodRange;

                for (int i = 0; i < all.Count; i++)
                {
                    if (!(all[i] is Missile mi) || mi.disabled) continue;
                    if (mi.NetworkHQ == hq) continue;
                    if (mi.MissedTarget() || mi.LosingGround()) continue;
                    if (WsoDefense.IsIrSeeker(mi)) continue;
                    if (!IsMissileObservedNow(ac, mi)) continue;
                    if ((mi.transform.position - acPos).sqrMagnitude > maxPodRange2) continue;

                    Unit mt = null;
                    if (!mi.targetID.NotValid) UnitRegistry.TryGetUnit(mi.targetID, out mt);
                    if (mt == null && MissileTargetField != null)
                        mt = MissileTargetField.GetValue(mi) as Unit;
                    if (mt == null || mt.disabled || mt == ac || mt.NetworkHQ != hq) continue;

                    float miDist = (mi.transform.position - acPos).magnitude;
                    WsoDefense.SeekerKind seekerKind = WsoDefense.GetSeekerKind(mi);
                    if (seekerKind == WsoDefense.SeekerKind.ArhNoHoj)
                    {
                        bool trackedMissile = hq == null || hq.IsTargetBeingTracked(mi);
                        if (trackedMissile && HasJamLos(acPos, mi))
                            _allyArhThreats.Add(mi);
                    }
                    else if (seekerKind == WsoDefense.SeekerKind.ArhHoj)
                    {
                        Unit ow = mi.owner;
                        if (ow != null && !ow.disabled && ow.NetworkHQ != hq &&
                            (hq == null || hq.IsTargetBeingTracked(ow)) &&
                            HasJamLos(acPos, ow))
                        {
                            RecordAllySarhSource(ow, miDist);
                        }
                    }
                    else if (seekerKind == WsoDefense.SeekerKind.Sarh || (seekerKind == WsoDefense.SeekerKind.Unknown && !WsoDefense.IsIrSeeker(mi)))
                    {
                        Unit illum = ResolveSarhIlluminator(mi);
                        bool addedIllum = false;
                        if (illum != null && !illum.disabled && illum.NetworkHQ != hq &&
                            (hq == null || hq.IsTargetBeingTracked(illum)) &&
                            HasJamLos(acPos, illum))
                        {
                            RecordAllySarhSource(illum, miDist);
                            addedIllum = true;
                        }

                        Unit ow = mi.owner;
                        if (ow != null && ow != illum && !ow.disabled && ow.NetworkHQ != hq &&
                            (hq == null || hq.IsTargetBeingTracked(ow)) &&
                            HasJamLos(acPos, ow))
                        {
                            bool owRadar = false;
                            try { owRadar = ow.HasRadarEmission(); } catch { }
                            if (owRadar || !addedIllum)
                            {
                                RecordAllySarhSource(ow, miDist + (owRadar ? 100f : 5000f));
                                addedIllum = true;
                            }
                        }

                        if (!addedIllum && (hq == null || hq.IsTargetBeingTracked(mi)) && HasJamLos(acPos, mi))
                            _allyArhThreats.Add(mi);
                    }
                }
            }

            // Append strictly by PriorityTier: 1 (self threats) -> 2 (ally threats) -> 3 (proactive).
            AppendSortedSarhSources(_sarhSources, _sarhSourceDists, 1);
            AppendSortedArhThreats(_arhThreats, acPos, 1);
            AppendSortedSarhSources(_allySarhSources, _allySarhSourceDists, 2);
            AppendSortedArhThreats(_allyArhThreats, acPos, 2);

            AddProactiveRadarTargets(ac, defense);
        }

        private void AppendSortedSarhSources(List<Unit> sources, List<float> dists, int priorityTier)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                int best = i;
                for (int j = i + 1; j < dists.Count; j++)
                {
                    if (dists[j] < dists[best]) best = j;
                }
                if (best != i)
                {
                    var tu = sources[i]; sources[i] = sources[best]; sources[best] = tu;
                    float td = dists[i]; dists[i] = dists[best]; dists[best] = td;
                }
                AddJamTarget(sources[i], false, true, priorityTier);
            }
        }

        private void AppendSortedArhThreats(List<Missile> threats, Vector3 acPos, int priorityTier)
        {
            for (int i = 0; i < threats.Count; i++)
            {
                int best = i;
                float bestD = (threats[i].transform.position - acPos).sqrMagnitude;
                for (int j = i + 1; j < threats.Count; j++)
                {
                    float d = (threats[j].transform.position - acPos).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = j; }
                }
                if (best != i)
                {
                    var tmp = threats[i];
                    threats[i] = threats[best];
                    threats[best] = tmp;
                }
                AddJamTarget(threats[i], true, false, priorityTier);
            }
        }

        private void RecordSarhSource(Unit src, float missileDist)
        {
            for (int i = 0; i < _sarhSources.Count; i++)
            {
                if (_sarhSources[i] == src)
                {
                    if (missileDist < _sarhSourceDists[i]) _sarhSourceDists[i] = missileDist;
                    return;
                }
            }
            _sarhSources.Add(src);
            _sarhSourceDists.Add(missileDist);
        }

        private void RecordAllySarhSource(Unit src, float missileDist)
        {
            for (int i = 0; i < _allySarhSources.Count; i++)
            {
                if (_allySarhSources[i] == src)
                {
                    if (missileDist < _allySarhSourceDists[i]) _allySarhSourceDists[i] = missileDist;
                    return;
                }
            }
            _allySarhSources.Add(src);
            _allySarhSourceDists.Add(missileDist);
        }

        // Conservative three-state read: if the field is missing/unreadable we treat the
        // ARH as home-on-jam, so a pod never gifts it our position by jamming it directly.
        private static bool IsHomeOnJam(Missile mi)
        {
            if (mi == null) return true;
            var kind = WsoDefense.GetSeekerKind(mi);
            if (kind == WsoDefense.SeekerKind.ArhHoj) return true;
            if (kind == WsoDefense.SeekerKind.ArhNoHoj) return false;
            return false;
        }

        private void AddJamTarget(Unit u, bool isArh, bool isSarhSource, int priorityTier = 3)
        {
            if (u == null || u.disabled) return;
            if (!_jamSeen.Add(u.persistentID)) return;
            _jamTargets.Add(new JamTargetEntry { Unit = u, IsArh = isArh, IsSarhSource = isSarhSource, PriorityTier = priorityTier });
        }

        // Single-pass top-12 proactive radar selection (360 deg), then LOS-gated to top 4.
        private void AddProactiveRadarTargets(Aircraft ac, WsoDefense defense)
        {
            var hq = ac.NetworkHQ;
            if (hq == null || hq.trackingDatabase == null) return;

            Vector3 acPos = ac.transform.position;
            float maxRange = 55000f;
            if (_jamPodStations.Count > 0)
            {
                var ws = _jamPodStations[0];
                if (ws != null && ws.WeaponInfo != null && ws.WeaponInfo.targetRequirements.maxRange > 5000f)
                    maxRange = Mathf.Max(55000f, ws.WeaponInfo.targetRequirements.maxRange);
            }

            bool incomingRadar = defense != null && defense.IncomingRadarCount > 0;
            _proactiveUnits.Clear();
            _proactiveScores.Clear();

            foreach (var kv in hq.trackingDatabase)
            {
                var ti = kv.Value;
                if (ti == null || !ti.Observed()) continue;
                if (ti == null || !ti.TryGetUnit(out Unit u) || u == null || u.disabled) continue;
                if (u.NetworkHQ == null || u.NetworkHQ == hq || u is Missile) continue;
                if (_jamSeen.Contains(u.persistentID)) continue;
                if (!hq.trackingDatabase.TryGetValue(u.persistentID, out var obsTi) || obsTi == null || !obsTi.Observed()) continue;

                var def = u.definition;
                bool hasEmission = false;
                try { hasEmission = u.HasRadarEmission(); } catch { }

                Vector3 toU = u.transform.position - acPos;
                float d = toU.magnitude;
                if (d < 400f || d > maxRange) continue;

                float roleW;
                if (u is Ship)
                {
                    // Ships are radar/SAM platforms: jam them even when their emitter is quiet.
                    roleW = 3.5f;
                }
                else if (u is Aircraft)
                {
                    // Enemy aircraft & helicopters: only real radar emitters / actively radiating airframes.
                    if (!(hasEmission || (u.radar != null && u.radar.activated))) continue;
                    roleW = hasEmission ? 3.4f : 3.0f;
                }
                else
                {
                    // Strict real-radar-only filter for ground units: IR-only Linebreaker SAM /
                    // optical SPAAG must never be falsely jammed.
                    if (!hasEmission && u.radar == null && !(def != null && def.typeIdentity.radar > 0.2f)) continue;
                    var flags = GetDefFlags(u);
                    roleW = hasEmission ? 3.2f
                        : ((def != null && def.typeIdentity.radar > 0.25f) ? 3.0f
                        : (flags.Category == TargetCategory.SamRadarAA ? 2.4f : 1.2f));
                }

                float score = roleW * (maxRange - d + 1f);
                // Disrupt hostile lock-on when the radar aircraft is close.
                if (u is Aircraft && d <= 25000f) score *= 1.3f;
                if (incomingRadar && (hasEmission || u.radar != null || (def != null && def.typeIdentity.radar > 0.2f)))
                    score *= 2.5f;

                int ins = _proactiveScores.Count;
                if (ins < 12)
                {
                    _proactiveUnits.Add(u);
                    _proactiveScores.Add(score);
                }
                else
                {
                    int minIdx = 0;
                    for (int k = 1; k < 12; k++)
                        if (_proactiveScores[k] < _proactiveScores[minIdx]) minIdx = k;
                    if (score > _proactiveScores[minIdx])
                    {
                        _proactiveUnits[minIdx] = u;
                        _proactiveScores[minIdx] = score;
                    }
                }
            }

            // Sort descending by score, then accept up to 4 with terrain LOS.
            int count = _proactiveUnits.Count;
            int added = 0;
            for (int i = 0; i < count && added < 4; i++)
            {
                int best = i;
                for (int j = i + 1; j < count; j++)
                    if (_proactiveScores[j] > _proactiveScores[best]) best = j;
                if (best != i)
                {
                    var tu = _proactiveUnits[i]; _proactiveUnits[i] = _proactiveUnits[best]; _proactiveUnits[best] = tu;
                    float ts = _proactiveScores[i]; _proactiveScores[i] = _proactiveScores[best]; _proactiveScores[best] = ts;
                }
                if (HasJamLos(acPos, _proactiveUnits[i]))
                {
                    AddJamTarget(_proactiveUnits[i], false, false, 3);
                    added++;
                }
            }
        }
    }
}
