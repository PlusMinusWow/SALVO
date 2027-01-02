using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    public sealed partial class WsoFireControl
    {
        private static readonly FieldInfo WeaponIndexField =
            typeof(WeaponStation).GetField("weaponIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        // Typed getter: GetValue boxes the int on every (candidate x station) pair.
        private static readonly Func<WeaponStation, int> WeaponIndexGet = CreateIntGetter<WeaponStation>(WeaponIndexField);

        private static Func<T, int> CreateIntGetter<T>(FieldInfo fi) where T : class
        {
            if (fi == null || fi.FieldType != typeof(int)) return null;
            try
            {
                var o = System.Linq.Expressions.Expression.Parameter(typeof(T), "o");
                var body = System.Linq.Expressions.Expression.Field(o, fi);
                return System.Linq.Expressions.Expression.Lambda<Func<T, int>>(body, o).Compile();
            }
            catch
            {
                return obj => (int)fi.GetValue(obj);
            }
        }
        private static readonly FieldInfo MissileTargetField =
            typeof(Missile).GetField("target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo DamageCreditField =
            typeof(Unit).GetField("damageCredit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        public Func<Aircraft, Vector3, Vector3> ResolveAimDirection;

        private static readonly FieldInfo MissileFinAreaField =
            typeof(Missile).GetField("finArea", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LaserRangeField =
            typeof(LaserDesignator).GetField("range", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo SubmunitionTypeField =
            typeof(SubmunitionDispenser).GetField("submunitionType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly Dictionary<WeaponInfo, Missile> PrefabMissileCache = new Dictionary<WeaponInfo, Missile>();
        private static readonly Dictionary<WeaponInfo, float> EffectiveArmorCache = new Dictionary<WeaponInfo, float>(64);

        // Pre-allocated collections (ZERO per-tick GC allocations -> no lag/stutter!)
        private readonly Dictionary<byte, float> _stationCooldown = new Dictionary<byte, float>(16);
        private const float LaunchSpawnGraceSeconds = 2.0f;
        // Laser targets can be released in the terminal window: once ~2 s of flight remain the
        // seeker has a solid lock, so the channel can immediately lase the next target.
        private const float LaserTerminalReleaseTtiSeconds = 2.0f;
        private const float LaserMinGuidanceSeconds = 1.2f; // never drop the laser before the rocket can acquire/turn
        private const float LaserLostGraceSeconds = 0.5f;   // debounce IsLased snapshot (250 ms tick) before lost-lase release
        private const float LaserPendingTimeoutSeconds = 1.5f;
        private const float LaserPostReleaseMarginSeconds = 1.5f;
        private const float LaserStationarySpeedThreshold = 0.8f;

        private readonly Dictionary<PersistentID, List<float>> _recentLaunches = new Dictionary<PersistentID, List<float>>(32);
        private readonly Dictionary<PersistentID, int> _inflightCounts = new Dictionary<PersistentID, int>(32);
        private readonly Dictionary<PersistentID, int> _playerInflightCounts = new Dictionary<PersistentID, int>(32);
        private readonly Dictionary<PersistentID, float> _playerLaserMinTti = new Dictionary<PersistentID, float>(16);
        private readonly Dictionary<PersistentID, string> _playerInflightWeaponShort = new Dictionary<PersistentID, string>(32);
        private readonly Dictionary<PersistentID, bool> _playerInflightIsAam = new Dictionary<PersistentID, bool>(32);
        private readonly Dictionary<PersistentID, bool> _playerInflightIsLaser = new Dictionary<PersistentID, bool>(32);
        // Released laser shots keep flying on dead-reckoning after their targetID is cleared by
        // the game's seeker; remember them until ETA so markers stay visible and the same target
        // is never lased/fired at a second time while the first missile is still inbound.
        private readonly Dictionary<PersistentID, float> _releasedLaserUntil = new Dictionary<PersistentID, float>(16);
        private readonly Dictionary<PersistentID, PersistentID> _releasedLaserMissileToTarget = new Dictionary<PersistentID, PersistentID>(8);
        private readonly HashSet<PersistentID> _alivePlayerMissileIds = new HashSet<PersistentID>();
        private readonly Dictionary<PersistentID, float> _laserPendingFailUntil = new Dictionary<PersistentID, float>(16);
        private static readonly Dictionary<WeaponInfo, string> CompactCodeCache = new Dictionary<WeaponInfo, string>(64);
        private readonly List<PersistentID> _sortIdsBuffer = new List<PersistentID>(32);
        private float _nextOverlayRefresh;
        private readonly Dictionary<PersistentID, LaserLockEntry> _laserLocks = new Dictionary<PersistentID, LaserLockEntry>(8);
        private readonly List<LaserLockUpdate> _laserLockUpdates = new List<LaserLockUpdate>(8);
        private readonly HashSet<PersistentID> _seenBuffer = new HashSet<PersistentID>();
        private readonly HashSet<PersistentID> _losChecked = new HashSet<PersistentID>();
        private readonly Dictionary<PersistentID, ReasonStamp> _lastReasonByTarget = new Dictionary<PersistentID, ReasonStamp>(32);
        private readonly Dictionary<PersistentID, EngagementTagCache> _engagementTagCache = new Dictionary<PersistentID, EngagementTagCache>(32);

        // Per-target fire-hold record for the nose-focus 8-slot marker: cleared each Think(),
        // struct-valued so there are zero per-frame dictionary-value allocations.
        private struct TargetFireHold
        {
            public TargetHoldReason Reason;
            public int Priority;
            public string WeaponCode;
            public bool ArmorBlocked;
        }
        private readonly Dictionary<PersistentID, TargetFireHold> _fireHoldByTarget = new Dictionary<PersistentID, TargetFireHold>(64);

        private static void RecordFireHold(ref TargetFireHold h, TargetHoldReason reason, int priority, WeaponInfo info)
        {
            if (info != null && priority >= h.Priority)
                h.WeaponCode = GetCompactWeaponCode(info);
            if (priority > h.Priority)
            {
                h.Priority = priority;
                h.Reason = reason;
            }
        }

        private readonly HashSet<byte> _firedStationsBuffer = new HashSet<byte>();
        private readonly Dictionary<PersistentID, int> _firedTargetThisTick = new Dictionary<PersistentID, int>(8);
        private readonly List<PersistentID> _pruneBuffer = new List<PersistentID>(32);
        private readonly List<PersistentID> _deadLaserTargetsBuffer = new List<PersistentID>(8);

        // Heat-seeker (IR) staggered salvo: one missile in flight at a time; the next one only
        // after the previous stopped tracking (decoyed by flares / missed / intercepted).
        private struct IrSalvoState
        {
            public int Planned;   // sequential budget for this engagement window
            public int Fired;     // IR missiles already fired at this target in the window
            public float LastFireTime;
        }
        private readonly Dictionary<PersistentID, IrSalvoState> _irSalvo = new Dictionary<PersistentID, IrSalvoState>(16);
        private const float IrSalvoResetSeconds = 15f;
        private const int IrSalvoMinPlanned = 2; // one shot + one immediate follow-up if the first fails
        // Last gun-fallback scan reject counters (written into the winchester diagnostic line).
        private int _gunScanNoGun, _gunScanRange, _gunScanAngle, _gunScanLos, _gunScanInbound;
        private static float _nextBombLog;
        private static Aircraft _aamCacheAc;
        private static string _aamCachePreset;
        private static int _aamCacheCount;
        private static float _aamCacheTime;
        private float _inflightBuiltAt = -999f;
        private readonly List<Candidate> _candidates = new List<Candidate>(128);
        private readonly List<Unit> _spottedEnemies = new List<Unit>(64);
        private readonly HashSet<PersistentID> _emptyEnemies = new HashSet<PersistentID>(64);
        private readonly List<ShotPlan> _shotQueue = new List<ShotPlan>(64);
        private readonly Dictionary<PersistentID, CruiseCorridorEval> _cruiseCorridorCache = new Dictionary<PersistentID, CruiseCorridorEval>(32);
        private readonly Dictionary<(PersistentID, int), TrajClearanceCache> _trajClearanceCache = new Dictionary<(PersistentID, int), TrajClearanceCache>(64);

        private struct TrajClearanceCache
        {
            public bool HasGlide;
            public bool ClearGlide;
            public bool HasBallistic;
            public bool ClearBallistic;
            public float Timestamp;
            public Vector3 FromPos;
        }

        private struct ConvoyCluster
        {
            public int Count;
            public Vector3 Centroid;
            public float TotalValue;
            public int AaDensity;
            public Unit Lead;
            public float LeadValue;
            public TargetCategory Category;
            public PersistentID Key; // stable identity: first member ID
            public float RadiusSum;
            public float Span;
            public List<PersistentID> Members;
        }

        private struct WeaponMeta
        {
            public string Key;
            public string KeyLower;
            public string ShortName;
            public bool IsUsable;
            public bool IsAam;
            public bool IsRadarBvrAam;
            public bool IsIrAam;
            public bool IsCruiseMissile;
            public bool IsPiledriver;
            public bool IsTuskoOrAshm;
            public bool IsAgm99OrAshm300;
            public bool IsAuger;
            public bool IsAntiArmorSpecialist;
            public bool IsAntiRadar;
            // Cached once per WeaponInfo: hot loops must never touch GetComponent / prefab reflection again.
            public Missile PrefabMissile;
            public float PrefabMass;
            public float PrefabFinArea;
            public float PrefabTopSpeed;
            public bool PrefabHasActiveOrIrSeeker;
            public bool PrefabHasGuidanceSeeker;
        }

        private static readonly Dictionary<WeaponInfo, WeaponMeta> WeaponMetaCache = new Dictionary<WeaponInfo, WeaponMeta>(64);
        private static readonly Dictionary<UnitDefinition, TargetCategory> UnitDefCategoryCache = new Dictionary<UnitDefinition, TargetCategory>(64);

        private readonly List<ConvoyCluster> _convoyClusters = new List<ConvoyCluster>(16);
        private readonly List<List<PersistentID>> _convoyMemberPool = new List<List<PersistentID>>(16);
        private readonly Dictionary<PersistentID, int> _convoyOf = new Dictionary<PersistentID, int>(128);
        private readonly List<Unit> _convoyUnits = new List<Unit>(128);
        private readonly Dictionary<PersistentID, float> _convoySalvoUntil = new Dictionary<PersistentID, float>(32);
        private readonly Dictionary<PersistentID, string> _lastWeaponShortByTarget = new Dictionary<PersistentID, string>(32);
        private readonly List<EngagedTargetView> _activeEngagements = new List<EngagedTargetView>(12);
        private readonly HashSet<PersistentID> _engagementSeen = new HashSet<PersistentID>();
        private readonly HashSet<WeaponInfo> _loggedUnusable = new HashSet<WeaponInfo>();
        private Aircraft _loggedLoadoutAc;
        private Aircraft _lastOverlayAc;
        private SelfLearnApplyMode _learnApplyMode = SelfLearnApplyMode.All;
        private bool LearnSalvoEnabled => _learnApplyMode == SelfLearnApplyMode.All || _learnApplyMode == SelfLearnApplyMode.SalvoOnly;
        private bool LearnAngleEnabled => _learnApplyMode == SelfLearnApplyMode.All || _learnApplyMode == SelfLearnApplyMode.AngleOnly;
        private bool LearnRangeEnabled => _learnApplyMode == SelfLearnApplyMode.All;
        private bool LearnPreferenceEnabled => _learnApplyMode != SelfLearnApplyMode.Observe;
        private static readonly Dictionary<WeaponInfo, bool> ClusterCarrierCache = new Dictionary<WeaponInfo, bool>();

        private struct CruiseCorridorEval
        {
            public float Timestamp;
            public Vector3 EvalFromPos;
            public float Quality;       // 0.45 (bad bumpy/exposed) .. 1.50 (flat sea-skim or valley-masked)
            public bool RidgeExposed;   // High ridge inside enemy AA bubble forces missile up into radar LOS
            public bool TooHighForAa;   // Aircraft too high & too close to outer AA bubble to descend in time
            public bool HasValleyMask;  // Early valley/ravine allows rapid descent & terrain masking
            public bool Deferred;       // True if skipped this tick due to corridor eval budget
        }

        private struct Candidate
        {
            public Unit Unit;
            public bool LiveTracked;
            public float TrackAge;
            public TargetCategory Category;
            public bool IsPointDefense;
        }

        private struct ReasonStamp
        {
            public PriorityReason Reason;
            public float Time;
        }

        private struct LaserLockUpdate
        {
            public PersistentID Key;
            public LaserLockEntry Entry;
        }

        private struct EngagementTagCache
        {
            public string Wcode;
            public int Count;
            public string Tag;
        }

        private struct LaserLockEntry
        {
            public Unit Target;
            public float LockStartTime;
            public float ExpireTime;
            public float FireTime;
            public float LaunchDist;
            public float MissileSpeed;
            public PersistentID MissileId;
            public bool HasFired;
            public int FiredCount;
            public bool IsStationary;
            public bool AddedToTargetList;
            public float NotLasedSince;
        }

        private struct ShotPlan
        {
            public Unit Target;
            public WeaponStation Station;
            public TargetCategory Category;
            public float Score;
            public float Dist;
            public float OffBoresightDeg;
            public int PdNearby;
            public int CorridorLayers;
            public int MaxSalvo;
            public int AlreadyInbound;
            public bool NeedsLaser;
            public bool NeedsLosCheck;
            public bool IsMassBay;
            public PriorityReason Reason;
            public int IrSalvoBudget; // staggered IR salvo: sequential budget for this engagement (0 = not IR)
        }

        // Pre-allocated comparator: _shotQueue.Sort(lambda) allocated a fresh delegate every tick.
        private static readonly Comparison<ShotPlan> ShotPlanScoreDesc = (a, b) => b.Score.CompareTo(a.Score);

        public bool HasPriorityZone { get; private set; }
        public GlobalPosition PriorityZonePos { get; private set; }
        public float PriorityZoneRadius = 4000f;

        public Unit LastTarget { get; private set; }
        public WeaponInfo LastWeapon { get; private set; }
        public string LastStatus { get; private set; } = "";

        // Live tactical flight cue: 0=none, 1=cyan info, 2=amber action, 3=teal firing.
        public string FlightCue { get; private set; } = "";
        public int FlightCueLevel { get; private set; }
        // True for piloting commands (turn / align CCIP / climb / dive): HUD shows them next to the aim cursor.
        public bool FlightCueNearCursor { get; private set; }

        public bool SalvoBurstActive => _salvoUntil > Time.time;

        public enum TargetHoldReason
        {
            None = 0,
            Range,
            Angle,
            Terrain,
            Reload,
            Doctrine,
            NoAmmo,
            Salvo,
            Laser,
            Armor,
            Speed
        }

        public struct NoseFocusView
        {
            public Unit Target;
            public TargetHoldReason HoldReason;
            public string WeaponCode;
            public float DistKm;
            public bool ReadyToFire;
            public bool Switching;
        }

        public IReadOnlyList<EngagedTargetView> ActiveEngagements => _activeEngagements;
        public IReadOnlyList<Unit> SpottedEnemies => _spottedEnemies;

        // Stable convoy identity for HUD frame dedup (one frame per convoy, never on JAM marks).
        public bool TryGetConvoyId(PersistentID id, out int convoyId)
        {
            convoyId = -1;
            if (!_convoyOf.TryGetValue(id, out int cid) || cid < 0 || cid >= _convoyClusters.Count) return false;
            if (_convoyClusters[cid].Members == null || _convoyClusters[cid].Members.Count < 2) return false;
            convoyId = cid;
            return true;
        }

        private bool IsCandidateLiveTracked(PersistentID id)
        {
            for (int i = 0; i < _candidates.Count; i++)
            {
                Unit cu = _candidates[i].Unit;
                if (cu != null && cu.persistentID == id)
                    return _candidates[i].LiveTracked;
            }
            return false;
        }

        // Zero-GC live member copy for whole-convoy HUD framing: only currently observed members,
        // never stale track coordinates.
        public int CopyConvoyMembers(PersistentID id, List<Unit> dest)
        {
            dest.Clear();
            if (!_convoyOf.TryGetValue(id, out int cid) || cid < 0 || cid >= _convoyClusters.Count) return 0;
            var members = _convoyClusters[cid].Members;
            if (members == null || members.Count < 2) return 0;
            for (int i = 0; i < members.Count; i++)
            {
                if (UnitRegistry.TryGetUnit(members[i], out Unit u) && u != null && !u.disabled &&
                    IsCandidateLiveTracked(members[i]))
                    dest.Add(u);
            }
            return dest.Count;
        }

        public void ClearSpottedEnemies()
        {
            _spottedEnemies.Clear();
            NoseFocus = default;
        }
        public NoseFocusView NoseFocus { get; private set; }
        public PlannedIntentView PlannedIntent { get; private set; }
        public WsoIntentIcon ActiveIntentIcon { get; private set; }
        public float ActiveTargetDistKm { get; private set; }
        public float ActiveWeaponMinKm { get; private set; }
        public float ActiveWeaponMaxKm { get; private set; }
        public float ActiveWeaponCapKm { get; private set; }
        public int ActiveKillChancePct { get; private set; }
        public bool LastStandActive { get; private set; }
        public bool IsWinchester { get; private set; }
        public bool GunFallbackActive { get; private set; }
        public int GunAmmoCount { get; private set; }
        public Unit HeldGunTarget => _heldGunTarget;

        private Unit _heldGunTarget;
        private Unit _gunUiSelectedTarget;
        private WeaponStation _gunStation;
        private WeaponInfo _gunWeaponInfo;
        private bool _gunTargetAdded;
        private bool _gunHoldInList;
        private float _gunHoldOutOfFrontSince;
        private float _nextGunRescan;
        private PersistentID _gunDeselectedId;
        private float _gunDeselectedUntil;

        private Aircraft _prevAmmoAc;
        private int _prevTotalReadyAmmo = -1;
        private float _salvoUntil;
        private float _nextBurstShot;
        private float _lastNoTargetLog;
        private int _corridorEvalsThisTick;
        private int _trajEvalsThisTick;
        private Unit _prevPlannedTarget;
        private float _prevPlannedSwitchTime;

        public void SetPriorityZone(GlobalPosition pos)
        {
            PriorityZonePos = pos;
            HasPriorityZone = true;
        }

        public void ClearPriorityZone()
        {
            HasPriorityZone = false;
            PriorityZonePos = default;
        }

        private void UpdateNoseFocus(
            Aircraft ac,
            int totalReadyAmmo,
            Unit activeShotTarget = null,
            string activeShotWpn = null,
            bool activeShotReady = false)
        {
            if (ac == null || ac.disabled || _candidates.Count == 0)
            {
                NoseFocus = default;
                return;
            }

            Vector3 acPos = ac.transform.position;
            Vector3 fwd = ac.transform.forward;
            float bestAng = 14f;
            int bestIdx = -1;
            float bestDist = 0f;

            for (int i = 0; i < _candidates.Count; i++)
            {
                var c = _candidates[i];
                if (!c.LiveTracked || c.Unit == null || c.Unit.disabled) continue;
                Vector3 to = c.Unit.transform.position - acPos;
                float dist = to.magnitude;
                if (dist < 150f || dist > 45000f) continue;
                float ang = Vector3.Angle(fwd, to / dist);
                if (ang < bestAng)
                {
                    bestAng = ang;
                    bestIdx = i;
                    bestDist = dist;
                }
            }

            if (bestIdx < 0)
            {
                NoseFocus = default;
                return;
            }

            var focus = _candidates[bestIdx];
            Unit u = focus.Unit;
            bool isPlanned = PlannedIntent.Target == u || activeShotTarget == u;
            bool ready = activeShotReady && activeShotTarget == u;
            string wpnCode = (activeShotTarget == u && !string.IsNullOrEmpty(activeShotWpn))
                ? activeShotWpn
                : (PlannedIntent.Target == u ? PlannedIntent.WeaponCode : (_heldGunTarget == u ? "GUN" : ""));

            TargetHoldReason reason = TargetHoldReason.None;
            if (!ready)
            {
                if (totalReadyAmmo <= 0)
                {
                    reason = _heldGunTarget == u ? TargetHoldReason.None : TargetHoldReason.NoAmmo;
                }
                else if (_fireHoldByTarget.TryGetValue(u.persistentID, out var hold))
                {
                    // Truthful per-target hold reason & weapon code recorded during this Think():
                    // never a frame-wide counter, never a bomb code on an air target, and LASER
                    // only for a laser-guided store that passed CanWeaponTargetUnit for THIS unit.
                    reason = hold.Reason;
                    if (string.IsNullOrEmpty(wpnCode)) wpnCode = hold.WeaponCode ?? "";
                }
                else
                {
                    reason = TargetHoldReason.Doctrine;
                }
            }

            NoseFocus = new NoseFocusView
            {
                Target = u,
                HoldReason = reason,
                WeaponCode = wpnCode ?? "",
                DistKm = bestDist * 0.001f,
                ReadyToFire = ready,
                Switching = isPlanned && !ready
            };
        }

        // One plain-language line for the HUD: the dominant gate that is holding fire right now
        // (the same counters the idle log prints). Null when nothing is holding.
        internal static string DominantWaitReason(bool ru, int rejRange, int rejAngle, int rejSpeed, int rejSalvo, int rejLaser, int rejIr, int rejArmor, int rejAmmo, int rejAllow, int rejVal, int rejOpp)
        {
            if (rejRange > 0) return ru ? "ЖДУ · ДАЛЬНОСТЬ" : "WAIT · RANGE";
            if (rejAngle > 0) return ru ? "ЖДУ · УГОЛ" : "WAIT · ANGLE";
            if (rejSpeed > 0) return ru ? "ЖДУ · СКОРОСТЬ" : "WAIT · SPEED";
            if (rejSalvo > 0) return ru ? "ЖДУ · ЗАЛП" : "WAIT · SALVO";
            if (rejIr > 0) return ru ? "ЖДУ · ИК-ЗАЛП" : "WAIT · IR";
            if (rejLaser > 0) return ru ? "ЖДУ · ЛАЗЕР" : "WAIT · LASER";
            if (rejArmor > 0) return ru ? "ЖДУ · БРОНЯ" : "WAIT · ARMOR";
            if (rejAmmo > 0) return ru ? "ЖДУ · БК" : "WAIT · AMMO";
            if (rejAllow > 0) return ru ? "ЖДУ · ДОКТРИНА" : "WAIT · DOCTRINE";
            if (rejVal > 0) return ru ? "ЖДУ · ЦЕННОСТЬ" : "WAIT · VALUE";
            if (rejOpp > 0) return ru ? "ЖДУ · ЭФФЕКТ" : "WAIT · EFFECT";
            return null;
        }

        // Rate limit for the "base under attack" callout: once per missile per 10 s.
        private readonly Dictionary<PersistentID, float> _announcedHeavy = new Dictionary<PersistentID, float>(16);

        private bool ShouldAnnounceHeavy(PersistentID id)
        {
            float now = Time.time;
            if (_announcedHeavy.TryGetValue(id, out float until) && now < until) return false;
            if (_announcedHeavy.Count > 64) _announcedHeavy.Clear();
            _announcedHeavy[id] = now + 10f;
            return true;
        }

        // Last-resort guard for a long-flight cruise/nuclear missile whose targetID was cleared:
        // only treat it as a live threat if its velocity genuinely closes on a friendly base/HQ unit.
        private static bool IsLongFlightHeadingToFriendly(Missile mi, FactionHQ hq)
        {
            if (mi == null || hq == null || mi.rb == null) return false;
            Vector3 mVel = mi.rb.linearVelocity;
            float mSpd = mVel.magnitude;
            if (mSpd < 40f) return false;
            Vector3 mDir = mVel / mSpd;
            Vector3 mPos = mi.transform.position;
            var all = UnitRegistry.allUnits;
            if (all == null) return false;
            for (int i = 0; i < all.Count; i++)
            {
                Unit u = all[i];
                if (u == null || u.disabled || u.NetworkHQ != hq) continue;
                if (!(u is Building || u is Ship)) continue;
                if (u.definition != null && u.definition.value < 10f) continue;
                Vector3 toU = u.transform.position - mPos;
                float d = toU.magnitude;
                if (d < 200f || d > 25000f) continue;
                if (Vector3.Dot(mDir, toU / d) > 0.90f) return true;
            }
            return false;
        }

        // Loud degradation report after a game patch: features depending on a missing private
        // game field keep working degraded, but the player/developer sees it in the log once.
        internal static void LogReflectionHealth()
        {
            try
            {
                if (WeaponIndexField == null) SalvoPlugin.Logger.LogWarning("[SALVO] degraded: Unit.weaponIndex reflection missing (salvo attribution off)");
                if (MissileTargetField == null) SalvoPlugin.Logger.LogWarning("[SALVO] degraded: Missile.target reflection missing (incoming-missile attribution reduced)");
                if (DamageCreditField == null) SalvoPlugin.Logger.LogWarning("[SALVO] degraded: Unit.damageCredit reflection missing (already-damaged check off)");
                if (MissileFinAreaField == null) SalvoPlugin.Logger.LogWarning("[SALVO] degraded: Missile.finArea reflection missing (IR cone fallback)");
                if (LaserRangeField == null) SalvoPlugin.Logger.LogWarning("[SALVO] degraded: LaserDesignator range reflection missing (default laser range)");
                if (SubmunitionTypeField == null) SalvoPlugin.Logger.LogWarning("[SALVO] degraded: submunition type reflection missing (cluster armor uses carrier value)");
            }
            catch { }
        }







        public void Think(
            Aircraft ac,
            WsoDoctrineStore store,
            WsoDefense defense,
            WsoMapOverlay mapOverlay,
            WsoAdaptiveLearner learner,
            Doctrine doctrine,
            string activePresetId,
            float maxEngageRange,
            int reserveAam,
            int aaSalvoBonus,
            bool logDecisions,
            bool ru,
            AamInterceptMode aamIntercept = AamInterceptMode.Auto,
            SelfLearnApplyMode learnApply = SelfLearnApplyMode.All)
        {
            _learnApplyMode = learnApply;
            _fireHoldByTarget.Clear();
            if (ac == null || ac.disabled || ac.weaponStations == null)
            {
                PlannedIntent = default;
                ActiveIntentIcon = WsoIntentIcon.None;
                GunAmmoCount = 0;
                _spottedEnemies.Clear();
                return;
            }
            var hq = ac.NetworkHQ;
            if (hq == null)
            {
                PlannedIntent = default;
                ActiveIntentIcon = WsoIntentIcon.None;
                GunAmmoCount = 0;
                _spottedEnemies.Clear();
                return;
            }

            FlightCue = "";
            FlightCueLevel = 0;
            FlightCueNearCursor = false;
            PlannedIntent = default;
            ActiveIntentIcon = WsoIntentIcon.Standby;
            int bestCueKind = 0; // 0=none, 1=close, 2=climb, 3=beaming, 4=angle, 5=denseAA, 6=cruiseRidge, 7=cruiseAlt, 8=ccip, 9=terrain, 10=speed/alt
            int bestCueLevel = 0;
            float bestCueRank = float.MinValue;
            Unit armorRejectTarget = null;
            float armorRejectRank = float.MinValue;
            Unit bestCueTarget = null;
            WeaponInfo bestCueWpn = null;
            float bestCueDist = 0f;
            float bestCueTargetKm = 0f;
            int bestCueLayers = 0;
            int bestCueNeedSalvo = 0;
            Vector3 bestCueToTarget = Vector3.zero;
            PriorityReason bestCueReason = PriorityReason.None;
            bool prevCueValid = false;
            int prevCueKind = 0;
            int prevCueLevel = 0;
            float prevCueRank = float.MinValue;
            WeaponInfo prevCueWpn = null;
            float prevCueDist = 0f;
            float prevCueTargetKm = 0f;
            int prevCueLayers = 0;
            int prevCueNeedSalvo = 0;
            Vector3 prevCueToTarget = Vector3.zero;
            PriorityReason prevCueReason = PriorityReason.None;

            Vector3 acPos = ac.transform.position;
            Vector3 acFwd = ac.transform.forward;
            float acSpeed = ac.rb != null ? ac.rb.linearVelocity.magnitude : 0f;
            Vector3 acVelDir = (ac.rb != null && acSpeed > 25f) ? (ac.rb.linearVelocity / acSpeed) : acFwd;
            float acAlt = ac.radarAlt;
            float fallT = Mathf.Sqrt(2f * Mathf.Max(100f, acAlt) / 9.81f);

            int totalReadyAmmo = CountTotalUsableAmmo(ac, store, activePresetId);
            int gunAmmo = CountUsableGunAmmo(ac);
            GunAmmoCount = gunAmmo;
            if (_prevAmmoAc != ac)
            {
                Aircraft oldAc = _prevAmmoAc;
                if (oldAc != null) CleanupTargetListEntries(oldAc);
                _prevAmmoAc = ac;
                _prevTotalReadyAmmo = totalReadyAmmo;
                ClearMissionCaches();
            }
            else
            {
                if (_prevTotalReadyAmmo > 0 && totalReadyAmmo == 0)
                {
                    // Red transient notice replacing the game's out-of-ammo caption; the ribbon fades out on its own.
                    if (gunAmmo > 0)
                        WsoUiEvents.Push(CalloutKind.Winchester, "OUT OF AMMO", "НЕТ ПРИПАСОВ", "GUN ONLY", "ТОЛЬКО ПУШКА");
                    else
                        WsoUiEvents.Push(CalloutKind.Winchester, "OUT OF AMMO", "НЕТ ПРИПАСОВ", "RTB TO REARM", "НА БАЗУ ЗА БК");
                }
                else if (_prevTotalReadyAmmo >= 0 && totalReadyAmmo >= _prevTotalReadyAmmo + 2)
                    WsoUiEvents.Push(CalloutKind.Rearmed, "REARMED", "ПЕРЕЗАРЯДКА", $"{totalReadyAmmo} READY", $"{totalReadyAmmo} ГОТОВО");
                _prevTotalReadyAmmo = totalReadyAmmo;
            }
            // Prune AFTER a possible aircraft switch: on the switch tick the old aircraft's
            // target-list entries must still be visible to CleanupTargetListEntries(oldAc).
            PruneLaserLocks(ac);
            if (Time.time < _nextBurstShot) return;
            IsWinchester = totalReadyAmmo <= 0;
            // The gun remains the last-resort weapon at winchester, but a close enemy filling the
            // nose gets a gun cue even while missiles are still on board (no tunnel vision).
            GunFallbackActive = gunAmmo > 0 && (IsWinchester || _heldGunTarget != null);
            if (_lastReasonByTarget.Count > 256) _lastReasonByTarget.Clear();
            if (_engagementTagCache.Count > 256) _engagementTagCache.Clear();

            // Long-range weapons must never be blocked by the global EngageRange:
            // the effective range is at least the farthest launch range of an allowed weapon.
            float maxWeaponRangeM = 0f;
            if (ac.weaponStations != null)
            {
                for (int i = 0; i < ac.weaponStations.Count; i++)
                {
                    var sws = ac.weaponStations[i];
                    if (sws == null || sws.WeaponInfo == null || !IsUsableWeapon(sws.WeaponInfo)) continue;
                    if (!store.IsWeaponAllowed(activePresetId, sws.WeaponInfo)) continue;
                    store.GetWeaponRangeKm(activePresetId, sws.WeaponInfo, out _, out float wMaxKm, out _, out _, out _);
                    if (wMaxKm * 1000f > maxWeaponRangeM) maxWeaponRangeM = wMaxKm * 1000f;
                }
            }
            float effectiveEngageRange = Mathf.Max(maxEngageRange, maxWeaponRangeM);

            RebuildInflightCounts(hq, ac);
            CollectCandidates(ac, hq);
            _spottedEnemies.Clear();
            for (int ci = 0; ci < _candidates.Count && _spottedEnemies.Count < 64; ci++)
            {
                // Anti-cheat guard: only expose enemies actively observed by faction sensors.
                if (!_candidates[ci].LiveTracked) continue;
                Unit su = _candidates[ci].Unit;
                if (su == null || su.disabled || su is Missile) continue;
                _spottedEnemies.Add(su);
            }
            bool hasArmedEnemy = RefreshEmptyEnemyTracking();
            BuildConvoyClusters(mapOverlay != null ? mapOverlay.Bubbles : null);
            LogLoadoutOnce(ac, logDecisions);

            LaserDesignator laser = null;
            int maxLaserTargets = 0;
            float laserRangeM = 0f;
            try
            {
                laser = ac.GetLaserDesignator();
                if (laser != null)
                {
                    maxLaserTargets = laser.GetMaxTargets();
                    if (LaserRangeField != null)
                    {
                        object rv = LaserRangeField.GetValue(laser);
                        if (rv is float rf && rf > 0f) laserRangeM = rf;
                    }
                }
            }
            catch { }

            // On-ground safety lock (4 m AGL so low skimming helicopters/jets still fire).
            bool isLanded = false;
            try { isLanded = ac.IsLanded(); } catch { }
            if (IsOnGroundSafe(isLanded, acAlt, acSpeed))
            {
                PlannedIntent = default;
                ActiveIntentIcon = WsoIntentIcon.Standby;
                LastStatus = ru ? "НА ЗЕМЛЕ" : "ON GROUND";
                RebuildActiveEngagements(ac);
                return;
            }

            // Free laser channels before target evaluation so a stationary target whose missile is
            // already coasting to impact releases the designator for the next target in this tick.
            UpdateLaserLocks(ac, laser);
            if (gunAmmo > 0)
                UpdateWinchesterGunFallback(ac, ru, gunAmmo);

            _shotQueue.Clear();
            _corridorEvalsThisTick = 0;
            _trajEvalsThisTick = 0;
            int rejRange = 0, rejAngle = 0, rejSpeed = 0, rejLos = 0, rejStale = 0;
            int rejAmmo = 0, rejSafe = 0, rejCd = 0, rejAllow = 0, rejLaser = 0, rejSalvo = 0, rejVal = 0, rejOpp = 0, rejArmor = 0;
            int rejLaserNo = 0, rejLaserRng = 0, rejLaserPend = 0, rejLaserCh = 0, rejIr = 0;
            bool nukeBlockedByAlly = false;

            Vector3 zoneLocal = HasPriorityZone ? (PriorityZonePos.AsVector3() + Datum.originPosition) : Vector3.zero;
            int totalPureAam = CountAam(ac, store, activePresetId);
            int totalAamNow = totalPureAam;
            int totalMassBombAmmo = CountMassBombAmmo(ac, store, activePresetId);

            // Farthest launch reach of a usable air-to-air missile on board: the missile-intercept
            // envelope scales with it (a 35 km AAM should not be capped at a fixed 4.8 km).
            float maxAamReachM = 0f;
            if (ac.weaponStations != null)
            {
                for (int i = 0; i < ac.weaponStations.Count; i++)
                {
                    var sws = ac.weaponStations[i];
                    if (sws == null || sws.WeaponInfo == null) continue;
                    var wi = sws.WeaponInfo;
                    if (!IsAam(wi) || !IsUsableWeapon(wi)) continue;
                    sws.AccountAmmo();
                    if (sws.Ammo <= 0) continue;
                    if (wi.targetRequirements.maxRange > maxAamReachM) maxAamReachM = wi.targetRequirements.maxRange;
                }
            }

            bool hasFlares = defense != null && defense.FlareAmmo > 0;
            bool underAttack = defense != null && defense.UnderAttack;
            bool imminentThreat = defense != null && defense.UnderAttack && (defense.UrgentRadarTti <= 9.5f || defense.UrgentIrTti <= 6.5f || defense.ClosestThreatDist <= 5500f);
            bool lowAltThreat = defense != null && defense.UnderAttack && acAlt < 140f;
            LastStandActive = imminentThreat || lowAltThreat;
            bool hasLaser = laser != null && maxLaserTargets > 0;

            for (int ci = 0; ci < _candidates.Count; ci++)
            {
                var cand = _candidates[ci];
                Unit t = cand.Unit;
                Vector3 toTarget = t.transform.position - acPos;
                float dist = toTarget.magnitude;
                float minFloorDist = (t is Missile) ? 10f : 40f;
                if (dist < minFloorDist || dist > effectiveEngageRange) continue;

                // Forward-axis / nose-cone priority along aircraft nose or flight vector.
                Vector3 toTargetDir = dist > 1f ? (toTarget / dist) : acFwd;
                float aimCos = Mathf.Max(Vector3.Dot(toTargetDir, acFwd), Vector3.Dot(toTargetDir, acVelDir));
                float fireForwardMult = ComputeForwardMult(aimCos, 1.65f);
                float cueForwardMult = ComputeForwardMult(aimCos, 1.70f);

                // Smart incoming missile intercept filter (configurable: SelfOnly / AlliesAndSelf / Off)
                float aamInterceptFactor = 1f;
                bool miAtMe = false;
                bool miHeavy = false;
                if (t is Missile mi)
                {
                    if (aamIntercept == AamInterceptMode.Off) continue;
                    if (mi.disabled || mi.MissedTarget()) continue;
                    Unit mt = null;
                    if (!mi.targetID.NotValid) UnitRegistry.TryGetUnit(mi.targetID, out mt);
                    if (mt == null && MissileTargetField != null) mt = MissileTargetField.GetValue(mi) as Unit;
                    WeaponInfo mwi = null;
                    try { mwi = mi.GetWeaponInfo(); } catch { }
                    // Long-flight = cruise/strategic/nuclear weapon: it can erase a base, not just a plane.
                    bool isLongFlight = mwi != null && (mwi.nuclear || mwi.strategic || mwi.overHorizon);
                    // Terrain-following cruise/strategic/nuclear missiles dip momentarily; never reject
                    // them for losing ground while they are still a real base threat.
                    if (!isLongFlight && mi.LosingGround()) continue;
                    // Lost lock / spent / flare-decoyed: never waste an AAM on a missile aimed at
                    // nobody, unless a long-flight weapon is genuinely closing on a friendly base/HQ.
                    if (mt == null || mt.disabled)
                    {
                        if (!isLongFlight || !IsLongFlightHeadingToFriendly(mi, hq)) continue;
                    }
                    // Exact lock fact only: a missile is a self-threat only while its REAL current
                    // target is us. A missile that now targets nobody (spent / lost lock) or someone
                    // else is never assumed to be flying at us.
                    bool targetsMe = (mt == ac);
                    bool targetsAlly = (mt != null && !targetsMe && mt.NetworkHQ == hq);
                    Vector3 mVel = mi.rb != null ? mi.rb.linearVelocity : Vector3.zero;
                    float mSpd = mVel.magnitude;
                    // Verify the missile is genuinely threatening its resolved target (both self and
                    // ally): compare its heading against the predicted lead intercept point so a
                    // real proportional-navigation lead shot is never falsely rejected, while a
                    // notched / flare-decoyed missile veering off-course is cleanly skipped.
                    if (mt != null && !mt.disabled && mSpd > 30f)
                    {
                        Vector3 toMt = mt.transform.position - mi.transform.position;
                        float distToMt = toMt.magnitude;
                        if (distToMt > 150f)
                        {
                            Vector3 mDir = mVel / mSpd;
                            Vector3 mtVel = mt.rb != null ? mt.rb.linearVelocity : Vector3.zero;
                            float leadT = Mathf.Clamp(distToMt / mSpd, 0f, 12f);
                            Vector3 toLead = (mt.transform.position + mtVel * leadT) - mi.transform.position;
                            float distToLead = toLead.magnitude;
                            float cosNow = Vector3.Dot(mDir, toMt / distToMt);
                            float cosLead = distToLead > 50f ? Vector3.Dot(mDir, toLead / distToLead) : cosNow;
                            if (!isLongFlight && Mathf.Max(cosNow, cosLead) < 0.45f) continue;
                            float missLead = distToLead > 50f
                                ? (toLead - mDir * Vector3.Dot(toLead, mDir)).magnitude
                                : 0f;
                            float missNow = (toMt - mDir * Vector3.Dot(toMt, mDir)).magnitude;
                            float bestMiss = Mathf.Min(missNow, missLead);
                            if (!isLongFlight && distToMt < 4000f && bestMiss > Mathf.Max(260f, mt.maxRadius * 4f + 140f)) continue;
                        }
                    }
                    miAtMe = targetsMe;
                    miHeavy = isLongFlight;
                    // Announce a heavy weapon aimed at our side (base/ally) with a bearing to fly -
                    // even in SelfOnly mode, and especially when we cannot intercept it.
                    if ((targetsAlly || (isLongFlight && (mt == null || mt.disabled))) && isLongFlight && ShouldAnnounceHeavy(mi.persistentID))
                    {
                        float compass = (Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg + 360f) % 360f;
                        float rel = Mathf.DeltaAngle(ac.transform.eulerAngles.y, compass);
                        float relAbs = Mathf.Abs(rel);
                        string whereEn = relAbs < 20f ? "AHEAD" : ((rel >= 0f ? "RIGHT " : "LEFT ") + relAbs.ToString("0", CultureInfo.InvariantCulture) + "\u00B0");
                        string whereRu = relAbs < 20f ? "ВПЕРЁД" : ((rel >= 0f ? "СПРАВА " : "СЛЕВА ") + relAbs.ToString("0", CultureInfo.InvariantCulture) + "\u00B0");
                        string km = (dist * 0.001f).ToString("0.0", CultureInfo.InvariantCulture);
                        bool canHit = totalAamNow > 0 && dist <= Mathf.Clamp(maxAamReachM * 0.8f, 4800f, 20000f);
                        string mnm = mwi != null ? (string.IsNullOrEmpty(mwi.shortName) ? mwi.weaponName : mwi.shortName) : (mi.unitName ?? "MISSILE");
                        WsoUiEvents.Push(CalloutKind.Alert,
                            canHit ? "HEAVY INCOMING" : "BASE UNDER ATTACK",
                            canHit ? "ТЯЖЁЛАЯ РАКЕТА" : "БАЗА ПОД УДАРОМ",
                            $"{whereEn} \u00B7 {km} km \u00B7 {mnm}" + (canHit ? "" : " \u00B7 FLY"),
                            $"{whereRu} \u00B7 {km} км \u00B7 {mnm}" + (canHit ? "" : " \u00B7 ЛЕТИ"));
                    }
                    // Envelope follows the interceptor's real reach instead of a fixed 4.8 / 9.5 km.
                    float selfCap = Mathf.Clamp(maxAamReachM * 0.8f, 4800f, 12000f);
                    float allyCap = Mathf.Clamp(maxAamReachM * 0.8f, 9500f, 20000f);
                    if (aamIntercept == AamInterceptMode.SelfOnly && !targetsMe) continue;
                    // Auto: allies/base only for a heavy weapon, or with AAMs to spare above the reserve.
                    if (aamIntercept == AamInterceptMode.Auto && !targetsMe && !isLongFlight && totalAamNow <= reserveAam + 2) continue;
                    if (targetsMe)
                    {
                        if (dist > selfCap) continue;
                        if (!WsoDefense.IsRealThreat(mi, ac, out _, out _, out _)) continue;
                        if (WsoDefense.IsIrSeeker(mi) && hasFlares && dist > 2500f) continue;
                        // Smart ally priority: radar-guided missile aimed at us that our ECM/notch
                        // already handles gets a lower AAM priority, so an ally threat can be saved first.
                        if (!WsoDefense.IsIrSeeker(mi) && defense != null &&
                            defense.Notch.Active && (defense.Notch.IsNotched || defense.JammerActive))
                            aamInterceptFactor = 0.22f;
                    }
                    else
                    {
                        // Area/ally defense: keep a defensive reserve for ordinary threats, but for a
                        // cruise/strategic/nuclear weapon spend everything - losing the base is worse.
                        int reserveForThis = isLongFlight ? 0 : reserveAam + 2;
                        if (totalAamNow <= reserveForThis) continue;
                        if (!targetsAlly && !isLongFlight) continue;
                        if (dist > allyCap) continue;
                        if (mSpd > 1400f && !isLongFlight) continue;
                        // Allow tail-chase on subsonic cruise/heavy missiles flying toward our base (Mach 3-4 AAMs catch them).
                        bool tailChaseCruise = isLongFlight && mSpd < 450f && dist <= allyCap * 0.85f;
                        if (!tailChaseCruise && mSpd > 50f && dist >= 3500f && Vector3.Dot(toTarget / dist, mVel / mSpd) >= 0.70f) continue;
                    }
                }

                bool isWeakTarget = cand.Category == TargetCategory.LogisticsOther;
                Vector3 zd = t.transform.position - zoneLocal;
                float zoneDist = HasPriorityZone ? new Vector2(zd.x, zd.z).magnitude : float.MaxValue;
                bool inPriorityZone = HasPriorityZone && zoneDist <= PriorityZoneRadius;
                float targetVal = t.definition != null ? t.definition.value : 0f;

                int totalInbound = GetInboundCount(t.persistentID);
                int ownInbound = GetPlayerInboundCount(t.persistentID);
                int pdNearby = 0;
                int tgtOverlaps = 0;
                int pathLayers = 0;
                int blockingBeforeTarget = 0;
                float tgtOwnAaRange = 0f;
                int nearbyCluster = 0;
                if (t is GroundVehicle || t is Ship || t is Building)
                {
                    pdNearby = CountNearbyPointDefense(t, mapOverlay != null ? mapOverlay.Bubbles : null);
                    WsoMapOverlay.EvaluateCorridorThreat(
                        mapOverlay != null ? mapOverlay.Bubbles : null,
                        acPos, t.transform.position, t,
                        out tgtOverlaps, out pathLayers, out blockingBeforeTarget, out tgtOwnAaRange);
                    if (pdNearby > tgtOverlaps) tgtOverlaps = pdNearby;
                    nearbyCluster = _convoyOf.TryGetValue(t.persistentID, out int convoyId)
                        ? _convoyClusters[convoyId].Count
                        : 0;
                }
                int targetLayersNow = Mathf.Max(tgtOverlaps, pathLayers);
                bool isSurfaceTarget = t is GroundVehicle || t is Ship || t is Building;
                int alreadyInbound = ResolveEffectiveInbound(isSurfaceTarget, targetLayersNow, ownInbound, totalInbound);

                // Briefly skip an aircraft we just hit (7s) or that is already crashing; re-engage survivors.
                if (t is Aircraft && ShouldSkipDamagedAircraft(t, ac, Time.time)) { rejVal++; continue; }

                // Combined compatible ready ammo across ALL stations for this target
                // (enables mixed saturation waves: ARAD + AGM-68 + PAB-80LR firing together!)
                int combinedReadyForTarget = CountCombinedReadyAmmoForTarget(ac, store, activePresetId, doctrine, cand.Category, t, dist, hasLaser);
                // Target-only values: hoisted out of the station loop (were recomputed per station).
                float valWeight = t.definition != null ? Mathf.Log(2.5f + Mathf.Max(0f, t.definition.value)) : 1f;
                int laserChannelsNow = hasLaser ? CountActiveLaserChannels(ac, laser) : 0;
                bool targetIsEmpty = _emptyEnemies.Contains(t.persistentID);
                // Gun-economy: only save missiles for cheap aircraft when the gun can actually catch them ahead.
                WeaponStation econGun = null;
                bool gunCanKillAircraft = false;
                if (t is Aircraft && !LastStandActive && !miAtMe && targetVal <= 22f && aimCos >= 0.72f)
                {
                    econGun = FindGunStationFor(ac, t);
                    if (econGun != null)
                    {
                        float eGunRng = econGun.WeaponInfo != null && econGun.WeaponInfo.targetRequirements.maxRange > 100f
                            ? econGun.WeaponInfo.targetRequirements.maxRange : 1800f;
                        Vector3 acVelNow = ac.rb != null ? ac.rb.linearVelocity : acFwd * acSpeed;
                        Vector3 tVelNow = t.rb != null ? t.rb.linearVelocity : Vector3.zero;
                        gunCanKillAircraft = dist <= Mathf.Max(2600f, eGunRng * 1.45f) &&
                            WsoGunFallback.CanCatchWithGun(acPos, acVelNow, acSpeed, t.transform.position, tVelNow, eGunRng);
                    }
                }

                TargetFireHold hold = new TargetFireHold { Priority = -1 };
                for (int si = 0; si < ac.weaponStations.Count; si++)
                {
                    var ws = ac.weaponStations[si];
                    if (ws == null || ws.WeaponInfo == null) continue;
                    var info = ws.WeaponInfo;
                    var meta = GetWeaponMeta(info);
                    if (!meta.IsUsable) { LogUnusableOnce(info, logDecisions); continue; }
                    bool isDisp = IsFlaglessDispenser(info);
                    bool isBombLike = info.bomb || isDisp;
                    float physRangeM = info.targetRequirements.maxRange > 200f ? info.targetRequirements.maxRange : 0f;
                    float nearScaleM = ComputeNearScaleMeters(info, info.glideBomb, isBombLike, physRangeM, acSpeed, fallT, 0f);
                    float prox01 = ComputeProximity01(dist, nearScaleM);
                    float proxMult = ComputeProximityMult(aimCos, dist, nearScaleM, t is Missile);
                    if (!store.IsWeaponAllowed(activePresetId, info))
                    {
                        rejAllow++;
                        RecordFireHold(ref hold, TargetHoldReason.Doctrine, 2, null);
                        continue;
                    }
                    if (ws.SafetyIsOn(ac)) { rejSafe++; continue; }
                    if (info.nuclear && !IsNuclearDropSafe(ac, hq, info, t.transform.position, acAlt, out bool allyNear))
                    {
                        if (allyNear) nukeBlockedByAlly = true;
                        rejSafe++;
                        continue;
                    }
                    // Weapon/target domain first: an AAM pointed at a tank is a domain mismatch,
                    // not an armor problem (the armor cue must not name an MBT for it).
                    // Incompatible stations NEVER contribute a weapon code or a LASER reason.
                    if (!CanWeaponTargetUnit(info, meta, t)) { rejAllow++; continue; }
                    // Unkillable armor: AGR-18 (5.1) cannot destroy a Type-12 MBT (6.0) — do not
                    // waste rockets or plan cues on targets this weapon cannot penetrate.
                    if (!CanPenetrateArmor(info, t))
                    {
                        rejArmor++;
                        hold.ArmorBlocked = true;
                        RecordFireHold(ref hold, TargetHoldReason.Armor, 4, info);
                        float arRank = cueForwardMult * 1000f / (1000f + dist);
                        if (arRank > armorRejectRank)
                        {
                            armorRejectRank = arRank;
                            armorRejectTarget = t;
                        }
                        continue;
                    }

                    // Gun-economy gate: leave cheap close aircraft to the gun instead of a missile.
                    if (gunCanKillAircraft && !info.gun) { rejVal++; continue; }
                    // Winchester-enemy tracking: do not waste missiles/bombs on an enemy with no ammo
                    // left while armed enemies still exist; gun cues stay allowed.
                    if (targetIsEmpty && hasArmedEnemy && !miAtMe && !info.gun) { rejVal++; continue; }

                    float doctrineWeight = store.GetWeight(doctrine, activePresetId, cand.Category, info);
                    if (t is Missile && aamIntercept != AamInterceptMode.Off)
                        doctrineWeight = Mathf.Max(doctrineWeight, 1.0f);
                    if (doctrineWeight <= 0.001f) { rejAllow++; continue; }

                    ws.AccountAmmo();
                    if (ws.Ammo <= 0) { rejAmmo++; continue; }
                    if (WeaponIndexGet != null && (ws.Weapons == null || WeaponIndexGet(ws) >= ws.Weapons.Count)) { rejAmmo++; continue; }
                    if (_stationCooldown.TryGetValue(ws.Number, out float cd) && Time.time < cd)
                    { rejCd++; RecordFireHold(ref hold, TargetHoldReason.Reload, 8, info); continue; }
                    if (!ws.Ready())
                    { rejCd++; RecordFireHold(ref hold, TargetHoldReason.Reload, 8, info); continue; }

                    if (meta.IsAam && !(t is Missile) && reserveAam > 0 && totalPureAam <= reserveAam)
                    { rejAllow++; RecordFireHold(ref hold, TargetHoldReason.Doctrine, 2, info); continue; }

                    bool needsLaser = info.laserGuided;
                    // LASER is recorded ONLY for an eligible laser-guided store that passed
                    // CanWeaponTargetUnit for THIS target.
                    if (needsLaser)
                    {
                        if (!hasLaser) { rejLaser++; rejLaserNo++; RecordFireHold(ref hold, TargetHoldReason.Laser, 4, info); continue; }
                        if (laserRangeM > 0f && dist > laserRangeM) { rejLaser++; rejLaserRng++; RecordFireHold(ref hold, TargetHoldReason.Laser, 4, info); continue; }
                        if (_laserPendingFailUntil.TryGetValue(t.persistentID, out float laseFailUntil) && laseFailUntil > Time.time)
                        { rejLaser++; rejLaserPend++; RecordFireHold(ref hold, TargetHoldReason.Laser, 4, info); continue; }
                        bool alreadyLased = _laserLocks.ContainsKey(t.persistentID) || laser.IsLased(t);
                        if (!alreadyLased && laserChannelsNow >= maxLaserTargets)
                        {
                            rejLaser++;
                            rejLaserCh++;
                            RecordFireHold(ref hold, TargetHoldReason.Laser, 4, info);
                            continue;
                        }
                    }

                    if (!cand.LiveTracked)
                    {
                        if (!CanEngageStaleTrack(info, t, dist, cand.TrackAge)) { rejStale++; continue; }
                    }

                    // Scalpel vs Mass-Saturation Loadout Mode:
                    // - Scarce missiles ("Scalpel"): precision strikes only on high-value threats.
                    // - Deep bomb bay (e.g. Darkreach with 16-64 glide/guided bombs): massive base saturation!
                    //   Hit deadliest SAMs/ships/tanks first, then spill surplus onto destroyable buildings & soft units!
                    bool isMassBay = (info.glideBomb || info.bomb || IsFlaglessDispenser(info)) && (ws.Ammo >= 10 || totalMassBombAmmo >= 16);

                    // Ensure buildings/armored targets are ACTUALLY destroyable by this weapon!
                    if (t is Building)
                    {
                        float needed = 999f;
                        try { needed = info.CalcAttacksNeeded(t); } catch { }
                        // Bombs on hardened buildings (bunkers, shelters): judge by this station's
                        // own carried bombs so a 2-bomb rack doesn't borrow another bay's ammo.
                        float needCap = isMassBay ? 14f : 6f;
                        if (info != null && (info.bomb || info.glideBomb || IsFlaglessDispenser(info)))
                            needCap = Mathf.Max(needCap, Mathf.Min(32f, (float)ws.Ammo));
                        if (float.IsNaN(needed) || float.IsInfinity(needed) || needed > needCap)
                        { rejOpp++; RecordFireHold(ref hold, TargetHoldReason.Armor, 4, info); continue; }
                    }

                    // Respect Nuclear Option's official minValue so scarce expensive missiles never waste ammo on val=0/1 trucks.
                    // Mass bomb bays may spill surplus onto val>=1 soft units & destroyable buildings AFTER primary threats!
                    if (!isMassBay && t.definition != null && info.targetRequirements.minValue > 0.5f && t.definition.value < info.targetRequirements.minValue)
                    { rejVal++; continue; }

                    // Don't waste scarce guided bombs/expensive missiles on val<=1 soft recon/MRAP unless Priority Zone or Mass Bomb Bay
                    if (isWeakTarget && !inPriorityZone && !isMassBay && (info.costPerRound >= 0.1f || info.glideBomb || info.overHorizon || info.strategic))
                    { rejVal++; continue; }

                    // Cost-vs-value: in Economy, strictly forbid spending $1.4M+ ordnance on cheap targets.
                    // In all other doctrines, allow it ONLY as a low-priority fallback (soft penalty x0.08)
                    // so juicy targets (Ifrit, C-75, Darkreach, AB-4, Medusa) ALWAYS come first!
                    float cheapMismatchPenalty = 1f;
                    if (!inPriorityZone && !(t is Missile) && info.costPerRound >= 1.4f)
                    {
                        bool cheapAir = (t is Aircraft && targetVal < 45f);
                        bool cheapGnd = ((t is GroundVehicle || t is Ship || t is Building) && targetVal < 12f);
                        if (cheapAir || cheapGnd)
                        {
                            if (doctrine == Doctrine.Economy) { rejVal++; continue; }
                            cheapMismatchPenalty = 0.08f;
                        }
                    }

                    float opp = t.definition != null ? t.definition.GetOpportunity(info.effectiveness) : 0f;
                    if (t is Missile)
                        opp = Mathf.Max(opp, Mathf.Max(info.effectiveness.antiMissile, info.effectiveness.antiAir * 0.70f));
                    if (opp <= 0.02f) { rejOpp++; RecordFireHold(ref hold, TargetHoldReason.Armor, 4, info); continue; }

                    bool urgentCounterFire = underAttack && (cand.Category == TargetCategory.SamRadarAA || cand.Category == TargetCategory.Ship);
                    // Weapon-aware proximity + forward gaze cone + priority zone drive the cue rank.
                    float cueRankVal = opp * nearScaleM / (nearScaleM + dist);
                    if (!(inPriorityZone || t is Missile))
                        cueRankVal *= cueForwardMult;
                    cueRankVal *= proxMult;
                    if (inPriorityZone) cueRankVal *= 1.6f;
                    bool closeForward = aimCos >= 0.70f && prox01 >= 0.35f;
                    bool isSamAa = cand.Category == TargetCategory.SamRadarAA;
                    PriorityReason planReason = ResolvePlanReason(t is Missile, inPriorityZone, urgentCounterFire, isSamAa, tgtOwnAaRange, closeForward, targetVal, IsLowValueTarget(t, cand.Category));

                    int effectiveLayers = Mathf.Max(tgtOverlaps, pathLayers);
                    int maxSalvo = ComputeMaxSalvo(t, cand.Category, info, meta, aaSalvoBonus, tgtOverlaps, pathLayers, isMassBay, learner, store, activePresetId);
                    // Anti-spam AAM cap: never dump multiple interceptors at one ordinary incoming
                    // missile (heavy cruise/nuclear threats get at most two).
                    if (t is Missile)
                    {
                        int miCap = miHeavy ? 2 : 1;
                        maxSalvo = Mathf.Min(maxSalvo, miCap);
                        if (totalInbound >= miCap) { rejSalvo++; RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info); continue; }
                    }

                    // Laser lock already fired its planned salvo at this target: never exceed it while the lock lives.
                    if (needsLaser && _laserLocks.TryGetValue(t.persistentID, out var existingLaser) &&
                        existingLaser.HasFired && existingLaser.FiredCount >= maxSalvo)
                    { rejSalvo++; RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info); continue; }

                    // Heat-seeking missiles vs aircraft: NEVER ripple-fire. The first IR missile
                    // makes the target pop flares, so an instant second missile flies into the
                    // decoys. Fire ONE; the next launches only when the previous one is no longer
                    // tracking the target (decoyed / missed / intercepted) and it is still alive.
                    int irBudget = 0;
                    bool irStagger = meta.IsIrAam && !(t is Missile);
                    if (irStagger)
                    {
                        // An explicit per-weapon [min,max] rule wins over the built-in 2-shot floor.
                        bool irCustom = store != null && store.HasCustomSalvo(activePresetId, meta.Key);
                        irBudget = irCustom ? Mathf.Max(1, maxSalvo) : ComputeIrStaggerPlanned(maxSalvo);
                        maxSalvo = 1; // one missile in flight at a time
                        if (GetIrSalvoFired(t.persistentID) >= irBudget)
                        { rejIr++; RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info); continue; }
                    }

                    // Cluster munitions: ONE convoy = ONE target. Only the convoy lead gets a plan,
                    // and the whole salvo is capped at 1-4 carrier bombs (not per vehicle!).
                    if (IsClusterCarrier(info) && _convoyOf.TryGetValue(t.persistentID, out int clusterId))
                    {
                        var convoy = _convoyClusters[clusterId];
                        if (convoy.Count >= 2)
                        {
                            if (convoy.Lead != t) { rejSalvo++; RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info); continue; }
                            // Check ALL convoy member IDs against cooldown so a lead switch never re-salvos.
                            if (IsConvoyOnCooldown(convoy)) { rejSalvo++; RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info); continue; }
                            if (store == null || !store.HasCustomSalvo(activePresetId, meta.Key))
                            {
                                int convoySalvo = ComputeConvoySalvo(convoy, learner, info, aaSalvoBonus);
                                if (convoySalvo <= 0) { rejSalvo++; RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info); continue; }
                                maxSalvo = Mathf.Min(maxSalvo, convoySalvo);
                            }
                        }
                    }

                    if (maxSalvo <= 0 || alreadyInbound >= maxSalvo)
                    { rejSalvo++; RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info); continue; }

                    // SALVO COMMITMENT GATE (No Suicide Trickling into Overlapping AA Umbrellas!):
                    // Never trickle 1-2 doomed missiles into a dense multi-layer AA umbrella (e.g. 3-5 overlapping SAMs/CIWS).
                    // Require enough combined compatible ammo on board (+ already inbound) to saturate the umbrella!
                    bool defendedGroundOrShip = (t is GroundVehicle || t is Ship || t is Building) &&
                        (cand.Category == TargetCategory.SamRadarAA || cand.Category == TargetCategory.Ship || effectiveLayers >= 2);
                    if (defendedGroundOrShip && !inPriorityZone)
                    {
                        int minToCommit = Mathf.Min(ComputeMinCommitSalvo(cand.Category, info, meta, effectiveLayers, maxSalvo), maxSalvo);
                        if (combinedReadyForTarget + alreadyInbound < minToCommit)
                        {
                            if (1 > bestCueLevel || (1 == bestCueLevel && cueRankVal > bestCueRank))
                            {
                                bestCueLevel = 1;
                                bestCueRank = cueRankVal;
                                bestCueKind = 5;
                                bestCueTarget = t;
                                bestCueWpn = info;
                                bestCueDist = dist;
                                bestCueLayers = effectiveLayers;
                                bestCueNeedSalvo = minToCommit;
                                bestCueReason = planReason;
                            }
                            if (t == _prevPlannedTarget && (1 > prevCueLevel || (1 == prevCueLevel && cueRankVal > prevCueRank)))
                            {
                                prevCueValid = true;
                                prevCueLevel = 1;
                                prevCueRank = cueRankVal;
                                prevCueKind = 5;
                                prevCueWpn = info;
                                prevCueDist = dist;
                                prevCueTargetKm = 0f;
                                prevCueLayers = effectiveLayers;
                                prevCueNeedSalvo = minToCommit;
                                prevCueToTarget = Vector3.zero;
                                prevCueReason = planReason;
                            }
                            rejSalvo++;
                            RecordFireHold(ref hold, TargetHoldReason.Salvo, 7, info);
                            continue;
                        }
                    }

                    // PER-WEAPON, PER-PRESET SLIDER RANGE GATE
                    // Reactive Self-Defense: when enemy SAM/AA is actively shooting at us (underAttack),
                    // allow immediate counter-fire against SAM/AA up to +35% beyond slider max (capped at weapon physical max)!
                    float learnedRangeScale = (learner != null && LearnRangeEnabled)
                        ? learner.GetRangeScale(meta.Key, cand.Category, effectiveLayers, WsoAdaptiveLearner.RangeScaleFloor(meta.IsIrAam, info.targetRequirements.maxRange))
                        : 1.0f;
                    float bombTolScale = (learner != null && LearnRangeEnabled) ? learner.GetBombToleranceScale(meta.Key, cand.Category, effectiveLayers) : 1.0f;
                    if (!InOptimalKillZone(ac, store, activePresetId, info, meta, t, toTarget, acVelDir, dist, acAlt, acSpeed, pdNearby, urgentCounterFire, learnedRangeScale, out bool rejectedBeaming, out bool rejectedCcip, out bool rejectedLowAlt, out float glideReachM, out float practicalRangeM, out float ccipShortM, aamIntercept, logDecisions, bombTolScale))
                    {
                        int cLvl = (rejectedBeaming || rejectedCcip || rejectedLowAlt) ? 2 : 1;
                        bool winsBestCue = cLvl > bestCueLevel || (cLvl == bestCueLevel && cueRankVal > bestCueRank);
                        bool winsPrevCue = t == _prevPlannedTarget && (cLvl > prevCueLevel || (cLvl == prevCueLevel && cueRankVal > prevCueRank));
                        if (winsBestCue || winsPrevCue)
                        {
                            int cueKind = 0;
                            float cueTargetKm = 0f;
                            if (rejectedBeaming)
                            {
                                cueKind = 3;
                            }
                            else if (rejectedCcip)
                            {
                                cueKind = 8;
                                cueTargetKm = ccipShortM; // metres: negative = still short
                            }
                            else if (rejectedLowAlt)
                            {
                                cueKind = 2;
                            }
                            else
                            {
                                store.GetWeaponRangeKm(activePresetId, info, out float cueMinKm, out float cueMaxKm, out _, out _, out _);
                                float cueLimitM = cueMaxKm * 1000f;
                                if (practicalRangeM > 500f) cueLimitM = Mathf.Min(cueLimitM, practicalRangeM);
                                if (info.glideBomb && dist <= cueMaxKm * 1000f && dist >= cueMinKm * 1000f)
                                    cueKind = 2;
                                else
                                {
                                    cueKind = 1;
                                    cueTargetKm = dist > cueLimitM + 250f ? cueLimitM * 0.001f : -cueMinKm;
                                }
                            }

                            if (winsBestCue)
                            {
                                bestCueLevel = cLvl;
                                bestCueRank = cueRankVal;
                                bestCueTarget = t;
                                bestCueWpn = info;
                                bestCueDist = dist;
                                bestCueLayers = effectiveLayers;
                                bestCueNeedSalvo = maxSalvo;
                                bestCueKind = cueKind;
                                bestCueTargetKm = cueTargetKm;
                                bestCueToTarget = Vector3.zero;
                                bestCueReason = planReason;
                            }
                            if (winsPrevCue)
                            {
                                prevCueValid = true;
                                prevCueLevel = cLvl;
                                prevCueRank = cueRankVal;
                                prevCueWpn = info;
                                prevCueDist = dist;
                                prevCueLayers = effectiveLayers;
                                prevCueNeedSalvo = maxSalvo;
                                prevCueKind = cueKind;
                                prevCueTargetKm = cueTargetKm;
                                prevCueToTarget = Vector3.zero;
                                prevCueReason = planReason;
                            }
                        }
                        rejRange++;
                        RecordFireHold(ref hold, TargetHoldReason.Range, 3, info);
                        continue;
                    }
                    // Glide bombs know their real kinetic reach only after the kill-zone check:
                    // refine the close-threat radius so standoff glide shots keep their curve.
                    if (info.glideBomb && glideReachM > 500f)
                    {
                        nearScaleM = ComputeNearScaleMeters(info, true, false, physRangeM, acSpeed, fallT, glideReachM);
                        prox01 = ComputeProximity01(dist, nearScaleM);
                        proxMult = ComputeProximityMult(aimCos, dist, nearScaleM, t is Missile);
                        closeForward = aimCos >= 0.70f && prox01 >= 0.35f;
                        planReason = ResolvePlanReason(t is Missile, inPriorityZone, urgentCounterFire, isSamAa, tgtOwnAaRange, closeForward, targetVal, IsLowValueTarget(t, cand.Category));
                        cueRankVal = opp * nearScaleM / (nearScaleM + dist);
                        if (!(inPriorityZone || t is Missile)) cueRankVal *= cueForwardMult;
                        cueRankVal *= proxMult;
                        if (inPriorityZone) cueRankVal *= 1.6f;
                    }

                    // Cheap geometry/angle check FIRST (NO Physics.Raycast yet!)
                    int envFail = CheckAngleAndKinematics(ws, info, meta, t, cand.Category, effectiveLayers, learner, toTarget, acFwd, acVelDir, acSpeed, acAlt, LearnAngleEnabled, out float offBoresightDeg);
                    if (envFail != 0)
                    {
                        if (envFail == 1)
                        {
                            rejAngle++;
                            RecordFireHold(ref hold, TargetHoldReason.Angle, 5, info);
                            if (2 > bestCueLevel || (2 == bestCueLevel && cueRankVal > bestCueRank))
                            {
                                bestCueLevel = 2;
                                bestCueRank = cueRankVal;
                                bestCueKind = 4;
                                bestCueTarget = t;
                                bestCueWpn = info;
                                bestCueDist = dist;
                                bestCueLayers = effectiveLayers;
                                bestCueNeedSalvo = maxSalvo;
                                bestCueToTarget = toTarget;
                                bestCueReason = planReason;
                            }
                            if (t == _prevPlannedTarget && (2 > prevCueLevel || (2 == prevCueLevel && cueRankVal > prevCueRank)))
                            {
                                prevCueValid = true;
                                prevCueLevel = 2;
                                prevCueRank = cueRankVal;
                                prevCueKind = 4;
                                prevCueWpn = info;
                                prevCueDist = dist;
                                prevCueTargetKm = 0f;
                                prevCueLayers = effectiveLayers;
                                prevCueNeedSalvo = maxSalvo;
                                prevCueToTarget = toTarget;
                                prevCueReason = planReason;
                            }
                        }
                        else if (envFail == 4)
                        {
                            rejSpeed++;
                            RecordFireHold(ref hold, TargetHoldReason.Speed, 5, info);
                            if (2 > bestCueLevel || (2 == bestCueLevel && cueRankVal > bestCueRank))
                            {
                                bestCueLevel = 2;
                                bestCueRank = cueRankVal;
                                bestCueKind = 10;
                                bestCueTarget = t;
                                bestCueWpn = info;
                                bestCueDist = dist;
                                bestCueLayers = effectiveLayers;
                                bestCueNeedSalvo = maxSalvo;
                                bestCueToTarget = Vector3.zero;
                                bestCueReason = planReason;
                            }
                            if (t == _prevPlannedTarget && (2 > prevCueLevel || (2 == prevCueLevel && cueRankVal > prevCueRank)))
                            {
                                prevCueValid = true;
                                prevCueLevel = 2;
                                prevCueRank = cueRankVal;
                                prevCueKind = 10;
                                prevCueWpn = info;
                                prevCueDist = dist;
                                prevCueTargetKm = 0f;
                                prevCueLayers = effectiveLayers;
                                prevCueNeedSalvo = maxSalvo;
                                prevCueToTarget = Vector3.zero;
                                prevCueReason = planReason;
                            }
                        }
                        else
                        {
                            rejRange++;
                            RecordFireHold(ref hold, TargetHoldReason.Range, 3, info);
                        }
                        continue;
                    }

                    // Protect the last 2 defensive IR AAMs (IRM-S1 / IRM-S2) for missile defense.
                    // With more than 2 on board they may be used at their full physical range:
                    // the old 5.5 km cap made IRM-S2 (10 km) refuse every long-range shot.
                    if (meta.IsIrAam && info.effectiveness.antiMissile >= 0.35f && t is Aircraft)
                    {
                        if (totalAamNow <= 2 && (dist > 3200f || offBoresightDeg > 16f)) { rejVal++; continue; }
                    }

                    // CRUISE MISSILE TERRAIN-MASKING & DESCENT CORRIDOR CHECK (AGM-99 / AShM-300 / ALM-C450):
                    float cruiseCorridorFactor = 1f;
                    if (meta.IsCruiseMissile && (t is GroundVehicle || t is Ship || t is Building))
                    {
                        var corr = EvaluateCruiseCorridor(acPos, t, mapOverlay != null ? mapOverlay.Bubbles : null);
                        if (corr.Deferred)
                        {
                            rejLos++;
                            RecordFireHold(ref hold, TargetHoldReason.Terrain, 6, info);
                            continue;
                        }
                        cruiseCorridorFactor = corr.Quality;
                        if (!inPriorityZone && !urgentCounterFire && effectiveLayers >= 1 && (corr.RidgeExposed || corr.TooHighForAa) && !corr.HasValleyMask)
                        {
                            int cKind = corr.TooHighForAa ? 7 : 6;
                            if (1 > bestCueLevel || (1 == bestCueLevel && cueRankVal > bestCueRank))
                            {
                                bestCueLevel = 1;
                                bestCueRank = cueRankVal;
                                bestCueKind = cKind;
                                bestCueTarget = t;
                                bestCueWpn = info;
                                bestCueDist = dist;
                                bestCueLayers = effectiveLayers;
                                bestCueNeedSalvo = maxSalvo;
                                bestCueReason = planReason;
                            }
                            if (t == _prevPlannedTarget && (1 > prevCueLevel || (1 == prevCueLevel && cueRankVal > prevCueRank)))
                            {
                                prevCueValid = true;
                                prevCueLevel = 1;
                                prevCueRank = cueRankVal;
                                prevCueKind = cKind;
                                prevCueWpn = info;
                                prevCueDist = dist;
                                prevCueTargetKm = 0f;
                                prevCueLayers = effectiveLayers;
                                prevCueNeedSalvo = maxSalvo;
                                prevCueToTarget = Vector3.zero;
                                prevCueReason = planReason;
                            }
                            rejLos++;
                            RecordFireHold(ref hold, TargetHoldReason.Terrain, 6, info);
                            continue;
                        }
                    }

                    float econFactor = (doctrine == Doctrine.Economy && info.costPerRound > 0.05f)
                        ? 1f / (1f + info.costPerRound * 0.15f)
                        : 1f;

                    float stalePenalty = cand.LiveTracked ? 1f : 0.65f;
                    float weakPenalty = (isWeakTarget && !inPriorityZone) ? (isMassBay ? 0.22f : 0.12f) : 1f;
                    float distFactor;
                    if (info.glideBomb && glideReachM > 2000f)
                    {
                        // Standoff preference for glide bombs: peak near 60-90% of real kinetic reach
                        // so we deliver from maximum standoff instead of flying into SAMs!
                        float ratio = Mathf.Clamp01(dist / glideReachM);
                        distFactor = Mathf.Lerp(0.45f, 1.60f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.20f, 0.85f, ratio)));
                    }
                    else
                    {
                        // Weapon-aware proximity scale: 1-2 km hyperbola replaced by the weapon's
                        // practical close-threat radius (bomb release envelope, rocket/missile fraction).
                        distFactor = nearScaleM / (nearScaleM + dist);
                    }
                    float score = opp * doctrineWeight * valWeight * distFactor * econFactor * stalePenalty * weakPenalty * cheapMismatchPenalty * cruiseCorridorFactor * aamInterceptFactor;
                    score *= proxMult;
                    // 3-band distance weighting (Close / Mid / Far): gentle weapon-fit tactical multiplier.
                    if (!(t is Missile)) score *= ComputeBandWeaponFit(info, dist);
                    // An enemy with no ammo left stays strictly lowest priority even without armed enemies.
                    if (targetIsEmpty) score *= 0.08f;
                    // Double priority: specific unit type order inside the category (1.28x top .. 0.72x bottom).
                    score *= store.GetTargetPriorityFactor(doctrine, activePresetId, cand.Category, info, t);

                    // Mass-bomb waterfall: keep deadliest threats (SAM/Ship/MBT/Production) firmly at top of queue
                    // so they absorb the first wave, and surplus bombs spill onto weaker units & buildings!
                    if (isMassBay)
                    {
                        if (cand.Category == TargetCategory.SamRadarAA || cand.Category == TargetCategory.Ship) score *= 2.8f;
                        else if (cand.Category == TargetCategory.HeavyArmor || cand.Category == TargetCategory.ProductionBuilding) score *= 1.65f;
                    }

                    // Smooth cost-efficiency preference (strongest in Economy): cheap
                    // missiles win on cheap targets, expensive ones on high-value targets.
                    float costMatch = (targetVal + 8f) / (8f + info.costPerRound * (doctrine == Doctrine.Economy ? 18f : 7f));
                    score *= Mathf.Clamp(costMatch, 0.25f, 3.0f);

                    // Weapon-role specialty matching (ARAD vs radars, AShM/AGM-99 vs ships, Auger vs bunkers, cluster vs convoys)
                    score *= ComputeWeaponRoleSpecialty(info, meta, t, cand.Category, nearbyCluster);

                    // Personal adaptive weapon preference (Bayesian win-rate learned from YOUR real sorties!)
                    if (learner != null && LearnPreferenceEnabled)
                        score *= learner.GetPreferenceMultiplier(meta.Key, cand.Category, effectiveLayers);

                    // STRICT Front-to-Back Peel-Outer SEAD Law:
                    // NEVER dump 6 bombs through a live enemy base AA wall onto a deep rear target while front-edge SAMs live!
                    if (t is GroundVehicle || t is Ship || t is Building)
                    {
                        if (blockingBeforeTarget > 0)
                        {
                            score /= (1f + blockingBeforeTarget * 3.8f);
                            if (blockingBeforeTarget >= 2 && !inPriorityZone)
                                score *= 0.18f;
                        }
                        else if (pathLayers >= 2)
                        {
                            score /= (1f + (pathLayers - 1) * 0.55f);
                        }
                    }

                    if (t is Missile)
                    {
                        score *= 8f;
                        // Threat-value priority inside missiles: one aimed at me first, then a
                        // strategic/nuclear/cruise weapon that can erase the whole base.
                        if (miAtMe) score *= 1.6f;
                        if (miHeavy) score *= 1.8f;
                    }
                    if (urgentCounterFire) score *= 3.5f;
                    // Long-range SAMs (>= 12 km: Stratolance, Boltstrike, Argus, Dynamo) are the #1 threat -> kill first!
                    if (tgtOwnAaRange >= 12000f) score *= 2.2f;
                    // Priority zone is strong but no longer a blind x10: closer to the zone centre wins,
                    // and a very close forward threat outside the zone can still overtake a far zone target.
                    if (inPriorityZone) score *= ComputeZoneMult(zoneDist, PriorityZoneRadius);
                    if (!(t is Missile || urgentCounterFire))
                    {
                        float fwdMult = fireForwardMult;
                        if (inPriorityZone && fwdMult < 0.65f) fwdMult = 0.65f;
                        score *= fwdMult;
                    }
                    if (alreadyInbound > 0) score *= 0.45f;

                    // Deadliest AA directly ahead in the flight path: neutralize it first.
                    if (cand.Category == TargetCategory.SamRadarAA && dist < 18000f &&
                        Vector3.Dot(toTarget / dist, acFwd) > 0.55f)
                        score *= 1.55f;

                    // Radar BVR vs a hot (head-on) target is the ideal intercept.
                    if (t is Aircraft && meta.IsRadarBvrAam && t.rb != null && t.rb.linearVelocity.sqrMagnitude > 2500f)
                    {
                        float hotAspect = Vector3.Dot(t.rb.linearVelocity.normalized, (acPos - t.transform.position).normalized);
                        if (hotAspect >= 0.55f) score *= 1.45f;
                    }

                    // Zero-alloc 6-segment sampled trajectory terrain clearance for glide bombs
                    // and cluster carriers. Never use a straight-line LOS gate:
                    // only a real terrain intersection along the ballistic/glide flight arc rejects.
                    bool trajDeferred = false;
                    bool trajClear = true;
                    if (info.glideBomb || IsClusterCarrier(info) || (info.bomb && !info.glideBomb))
                        trajClear = CheckTrajectoryTerrainClearance(acPos, ac.rb != null ? ac.rb.linearVelocity : acVelDir * acSpeed, t.transform.position, info, t.persistentID,
                            out trajDeferred, meta.PrefabMissile, meta.PrefabMass, meta.PrefabFinArea,
                            ac.transform.forward, ac.GlobalPosition().y, t);
                    if (trajDeferred) continue;
                    if (!trajClear)
                    {
                        RecordFireHold(ref hold, TargetHoldReason.Terrain, 6, info);
                        if (1 > bestCueLevel || (1 == bestCueLevel && cueRankVal > bestCueRank))
                        {
                            bestCueLevel = 1;
                            bestCueRank = cueRankVal;
                            bestCueKind = 9;
                            bestCueTarget = t;
                            bestCueWpn = info;
                            bestCueDist = dist;
                            bestCueLayers = effectiveLayers;
                            bestCueNeedSalvo = maxSalvo;
                            bestCueReason = planReason;
                        }
                        if (t == _prevPlannedTarget && (1 > prevCueLevel || (1 == prevCueLevel && cueRankVal > prevCueRank)))
                        {
                            prevCueValid = true;
                            prevCueLevel = 1;
                            prevCueRank = cueRankVal;
                            prevCueKind = 9;
                            prevCueWpn = info;
                            prevCueDist = dist;
                            prevCueTargetKm = 0f;
                            prevCueLayers = effectiveLayers;
                            prevCueNeedSalvo = maxSalvo;
                            prevCueToTarget = Vector3.zero;
                            prevCueReason = planReason;
                        }
                        rejLos++;
                        continue;
                    }

                    bool needsLos = !(t is Missile)
                                    && (info.targetRequirements.lineOfSight || (!info.overHorizon && !info.strategic && info.laserGuided))
                                    && !info.overHorizon && !info.glideBomb && !info.bomb && !IsFlaglessDispenser(info);

                    hold.Priority = 99;
                    hold.Reason = TargetHoldReason.None;
                    hold.WeaponCode = GetCompactWeaponCode(info);
                    _shotQueue.Add(new ShotPlan
                    {
                        Target = t,
                        Station = ws,
                        Category = cand.Category,
                        Score = score,
                        Dist = dist,
                        OffBoresightDeg = offBoresightDeg,
                        PdNearby = pdNearby,
                        CorridorLayers = effectiveLayers,
                        MaxSalvo = maxSalvo,
                        AlreadyInbound = alreadyInbound,
                        NeedsLaser = needsLaser,
                        NeedsLosCheck = needsLos,
                        IsMassBay = isMassBay,
                        Reason = planReason,
                        IrSalvoBudget = irBudget
                    });
                }
                if (hold.Priority < 0)
                    hold.Reason = hold.ArmorBlocked ? TargetHoldReason.Armor : TargetHoldReason.Doctrine;
                else if (hold.Priority == 99)
                    hold.Reason = TargetHoldReason.None;
                _fireHoldByTarget[t.persistentID] = hold;
            }

            // Laser locks already release early inside UpdateLaserLocks (stationary targets release
            // after ~1s or at terminal TTI) so a waiting target gets the channel on the next pass.

            // Situational Last Stand / Emergency Trade-Up Override:
            // When death is imminent and normal doctrine/salvo gates left the queue empty,
            // fire any physically reachable shot (bypassing salvo commitment gate & relaxing minKm to 350m).
            bool usedLastStand = false;
            if (LastStandActive && _shotQueue.Count == 0 && totalReadyAmmo > 0)
            {
                for (int ci = 0; ci < _candidates.Count; ci++)
                {
                    var cand = _candidates[ci];
                    Unit t = cand.Unit;
                    bool lsHeavy = false;
                    Vector3 toTarget = t.transform.position - acPos;
                    float dist = toTarget.magnitude;
                    if (dist < 350f || dist > effectiveEngageRange) continue;
                    Vector3 lsToDir0 = dist > 1f ? (toTarget / dist) : acFwd;
                    float lsAimCos = Mathf.Max(Vector3.Dot(lsToDir0, acFwd), Vector3.Dot(lsToDir0, acVelDir));
                    float lsCueFwd = ComputeForwardMult(lsAimCos, 1.70f);
                    Vector3 lsd = t.transform.position - zoneLocal;
                    bool lsInZone = HasPriorityZone && new Vector2(lsd.x, lsd.z).magnitude <= PriorityZoneRadius;
                    float lsZoneDist = lsInZone ? new Vector2(lsd.x, lsd.z).magnitude : float.MaxValue;
                    float lsTargetVal = t.definition != null ? t.definition.value : 0f;
                    float lsOwnAaRange = 0f;
                    if (t is GroundVehicle || t is Ship || t is Building)
                    {
                        WsoMapOverlay.EvaluateCorridorThreat(
                            mapOverlay != null ? mapOverlay.Bubbles : null,
                            acPos, t.transform.position, t,
                            out _, out _, out _, out lsOwnAaRange);
                    }

                    if (t is Missile mi)
                    {
                        if (aamIntercept == AamInterceptMode.Off) continue;
                        if (mi.disabled || mi.MissedTarget()) continue;
                        Unit mt = null;
                        if (!mi.targetID.NotValid) UnitRegistry.TryGetUnit(mi.targetID, out mt);
                        if (mt == null && MissileTargetField != null) mt = MissileTargetField.GetValue(mi) as Unit;
                        if (mt != ac || dist > 4800f) continue;
                        try
                        {
                            WeaponInfo mwi = mi.GetWeaponInfo();
                            lsHeavy = mwi != null && (mwi.nuclear || mwi.strategic || mwi.overHorizon);
                        }
                        catch { }
                        if (!lsHeavy && mi.LosingGround()) continue;
                        if (!WsoDefense.IsRealThreat(mi, ac, out _, out _, out _)) continue;
                    }

                    int alreadyInbound = GetInboundCount(t.persistentID);
                    float lsPrio = 1.0f;
                    if (t is Missile) lsPrio = 5.0f;
                    else if (cand.Category == TargetCategory.SamRadarAA) lsPrio = 4.0f;
                    else if (cand.Category == TargetCategory.Aircraft) lsPrio = 3.2f;
                    else if (cand.Category == TargetCategory.Ship) lsPrio = 2.8f;
                    else if (cand.Category == TargetCategory.HeavyArmor) lsPrio = 1.5f;

                    for (int si = 0; si < ac.weaponStations.Count; si++)
                    {
                        var ws = ac.weaponStations[si];
                        if (ws == null || ws.WeaponInfo == null) continue;
                        var info = ws.WeaponInfo;
                        var meta = GetWeaponMeta(info);
                        if (!meta.IsUsable) { LogUnusableOnce(info, logDecisions); continue; }
                        if (!store.IsWeaponAllowed(activePresetId, info)) continue;
                        if (ws.SafetyIsOn(ac)) continue;
                        if (!CanWeaponTargetUnit(info, meta, t)) continue;
                        if (!CanPenetrateArmor(info, t)) continue;

                        float doctrineWeight = store.GetWeight(doctrine, activePresetId, cand.Category, info);
                        if (doctrineWeight <= 0.001f) continue;

                        ws.AccountAmmo();
                        if (ws.Ammo <= 0) continue;
                        if (WeaponIndexGet != null && (ws.Weapons == null || WeaponIndexGet(ws) >= ws.Weapons.Count)) continue;
                        if (_stationCooldown.TryGetValue(ws.Number, out float cd) && Time.time < cd) continue;
                        if (!ws.Ready()) continue;

                        bool needsLaser = info.laserGuided;
                        if (needsLaser)
                        {
                            if (!hasLaser) continue;
                            if (laserRangeM > 0f && dist > laserRangeM) continue;
                            if (_laserPendingFailUntil.TryGetValue(t.persistentID, out float laseFailUntil) && laseFailUntil > Time.time) continue;
                            bool alreadyLased = _laserLocks.ContainsKey(t.persistentID) || laser.IsLased(t);
                            int activeChannels = CountActiveLaserChannels(ac, laser);
                            if (!alreadyLased && activeChannels >= maxLaserTargets) continue;
                        }

                        if (!cand.LiveTracked && !CanEngageStaleTrack(info, t, dist, cand.TrackAge)) continue;

                        float opp = t.definition != null ? t.definition.GetOpportunity(info.effectiveness) : 0f;
                        if (opp <= 0.02f) continue;
                        bool lsDisp = IsFlaglessDispenser(info);
                        float lsPhys = info.targetRequirements.maxRange > 200f ? info.targetRequirements.maxRange : 0f;
                        float lsNear = ComputeNearScaleMeters(info, info.glideBomb, info.bomb || lsDisp, lsPhys, acSpeed, fallT, 0f);
                        float lsProx01 = ComputeProximity01(dist, lsNear);
                        float lsProxMult = ComputeProximityMult(lsAimCos, dist, lsNear, t is Missile);
                        bool lsUrgent = underAttack && (cand.Category == TargetCategory.SamRadarAA || cand.Category == TargetCategory.Ship);
                        PriorityReason lsReason = ResolvePlanReason(t is Missile, lsInZone, lsUrgent, cand.Category == TargetCategory.SamRadarAA, lsOwnAaRange, lsAimCos >= 0.70f && lsProx01 >= 0.35f, lsTargetVal, IsLowValueTarget(t, cand.Category));

                        float reqMin = info.targetRequirements.minRange;
                        float lsMinM = (t is Missile) ? 50f : Mathf.Max(reqMin, 350f);
                        store.GetWeaponRangeKm(activePresetId, info, out _, out float wMaxKm, out _, out float wCapKm, out _);
                        float lsMaxM = Mathf.Max(wMaxKm, wCapKm) * 1000f;
                        if (info.targetRequirements.maxRange > 200f)
                            lsMaxM = Mathf.Min(lsMaxM, info.targetRequirements.maxRange);
                        if (dist < lsMinM || dist > lsMaxM) continue;

                        if (info.glideBomb)
                        {
                            float lsAcAltAsl = ac.GlobalPosition().y;
                            float lsTgtAltAsl = t.GlobalPosition().y;
                            float lsAltGain = Mathf.Max(0f, lsAcAltAsl - lsTgtAltAsl);
                            Vector3 lsToDir = dist > 1f ? (toTarget / dist) : acVelDir;
                            Vector2 lsAcVelXZ = new Vector2(acVelDir.x, acVelDir.z);
                            Vector2 lsToTgtXZ = new Vector2(toTarget.x, toTarget.z);
                            float lsTurnCos = (lsAcVelXZ.sqrMagnitude > 0.001f && lsToTgtXZ.sqrMagnitude > 0.01f)
                                ? Mathf.Clamp(Vector2.Dot(lsAcVelXZ.normalized, lsToTgtXZ.normalized), 0f, 1f)
                                : Mathf.Clamp(Vector3.Dot(acVelDir, lsToDir), 0f, 1f);
                            if (lsTurnCos < 0.25f) continue;

                            float lsRawGlide = 0f;
                            Missile lsPm = meta.PrefabMissile ?? GetPrefabMissile(info);
                            if (lsPm != null)
                            {
                                try
                                {
                                    float lsRelSpd = (t.rb != null && dist > 1f)
                                        ? Mathf.Max(0f, Vector3.Dot(t.rb.linearVelocity, lsToDir))
                                        : 0f;
                                    float lsKin = lsPm.CalcRange(acSpeed, lsAcAltAsl, lsTgtAltAsl, dist, lsRelSpd, out _);
                                    if (lsKin > 500f && !float.IsNaN(lsKin) && !float.IsInfinity(lsKin))
                                        lsRawGlide = lsKin;
                                }
                                catch { }
                            }
                            if (lsRawGlide < 500f)
                            {
                                float lsFwdVel = acSpeed * Mathf.Max(lsTurnCos, 0.35f);
                                float lsPitchBonus = Mathf.Max(0f, acVelDir.y) * lsFwdVel * 6.5f;
                                lsRawGlide = lsAltGain * 6.5f + lsFwdVel * 14f + lsPitchBonus + 1800f;
                            }
                            if (acVelDir.y > 0.10f)
                                lsRawGlide *= 1f + Mathf.Clamp(acVelDir.y, 0f, 0.75f) * 0.35f;
                            float lsRealGlide = lsRawGlide * Mathf.Lerp(0.35f, 1.0f, lsTurnCos);
                            if (dist > lsRealGlide * 0.92f) continue;
                        }
                        else if (info.bomb || IsFlaglessDispenser(info))
                        {
                            Vector3 lsAcVel = ac.rb != null ? ac.rb.linearVelocity : acFwd * acSpeed;
                            float lsAcAltAsl = ac.GlobalPosition().y;
                            if (!EstimateBombCcip(acPos, lsAcVel, acFwd, lsAcAltAsl, t.transform.position.y, info, meta.PrefabMissile, out Vector3 lsCcip, out float lsTof, meta.PrefabMass, meta.PrefabFinArea))
                                continue;
                            Vector3 lsLead = t.transform.position + (t.rb != null ? t.rb.linearVelocity * (lsTof * 0.65f) : Vector3.zero);
                            bool lsGuided = info.laserGuided || info.glideBomb || meta.PrefabHasGuidanceSeeker;
                            Vector2 lsTH = new Vector2(lsLead.x - acPos.x, lsLead.z - acPos.z);
                            Vector2 lsCH = new Vector2(lsCcip.x - acPos.x, lsCcip.z - acPos.z);
                            float lsTDistH = lsTH.magnitude;
                            Vector2 lsCRel = lsCH - lsTH;
                            float lsAlongErr;
                            float lsLatErr;
                            if (lsTDistH > 1f)
                            {
                                Vector2 lsTDir = lsTH / lsTDistH;
                                lsAlongErr = Vector2.Dot(lsCRel, lsTDir);
                                lsLatErr = Mathf.Abs(lsCRel.x * (-lsTDir.y) + lsCRel.y * lsTDir.x);
                            }
                            else
                            {
                                lsAlongErr = lsCRel.magnitude;
                                lsLatErr = lsCRel.magnitude;
                            }
                            float lsDx = lsCcip.x - lsLead.x;
                            float lsDz = lsCcip.z - lsLead.z;
                            float lsCcipErr = Mathf.Sqrt(lsDx * lsDx + lsDz * lsDz);
                            if (lsGuided)
                            {
                                float lsTol = Mathf.Clamp(lsTof * 18f + 100f, 180f, 450f);
                                if (IsCcipOutOfForwardReach(lsAlongErr, lsTol)) continue;
                                if (lsAlongErr > lsTol || lsLatErr > lsTol * 2f) continue;
                            }
                            else
                            {
                                float lsTol = Mathf.Clamp(lsTof * 12f + 70f, 140f, 300f);
                                if (IsCcipOutOfForwardReach(lsAlongErr, lsTol)) continue;
                                if (lsCcipErr > lsTol) continue;
                            }
                        }

                        int lsEnvFail = CheckAngleAndKinematics(ws, info, meta, t, cand.Category, 0, learner, toTarget, acFwd, acVelDir, acSpeed, acAlt, LearnAngleEnabled, out float lsOffDeg);
                        if (lsEnvFail != 0) continue;

                        int lsMaxSalvo = ComputeMaxSalvo(t, cand.Category, info, meta, aaSalvoBonus, 0, 0, false, learner, store, activePresetId);
                        if (t is Missile)
                        {
                            int lsCap = lsHeavy ? 2 : 1;
                            lsMaxSalvo = Mathf.Min(lsMaxSalvo, lsCap);
                            if (alreadyInbound >= lsCap) continue;
                        }
                        // Same staggered IR rule as the main queue: one heat-seeker at a time.
                        int lsIrBudget = 0;
                        if (meta.IsIrAam && !(t is Missile))
                        {
                            bool lsIrCustom = store != null && store.HasCustomSalvo(activePresetId, meta.Key);
                            lsIrBudget = lsIrCustom ? Mathf.Max(1, lsMaxSalvo) : ComputeIrStaggerPlanned(lsMaxSalvo);
                            lsMaxSalvo = 1;
                            if (GetIrSalvoFired(t.persistentID) >= lsIrBudget) continue;
                        }
                        if (lsMaxSalvo <= 0 || alreadyInbound >= lsMaxSalvo) continue;
                        if (needsLaser && _laserLocks.TryGetValue(t.persistentID, out var lsExistingLaser) &&
                            lsExistingLaser.HasFired && lsExistingLaser.FiredCount >= lsMaxSalvo) continue;

                        float lsScore = opp * doctrineWeight * lsPrio * (3000f / (1000f + dist));
                        lsScore *= store.GetTargetPriorityFactor(doctrine, activePresetId, cand.Category, info, t);
                        lsScore *= lsProxMult;
                        if (!(t is Missile || lsUrgent)) lsScore *= lsCueFwd;
                        if (lsInZone) lsScore *= ComputeZoneMult(lsZoneDist, PriorityZoneRadius);
                        bool lsNeedsLos = (info.targetRequirements.lineOfSight || (!info.overHorizon && !info.strategic && info.laserGuided))
                                          && !info.overHorizon && !info.glideBomb && !info.bomb && !IsFlaglessDispenser(info);

                        _shotQueue.Add(new ShotPlan
                        {
                            Target = t,
                            Station = ws,
                            Category = cand.Category,
                            Score = lsScore,
                            Dist = dist,
                            OffBoresightDeg = lsOffDeg,
                            PdNearby = 0,
                            CorridorLayers = 0,
                            MaxSalvo = lsMaxSalvo,
                            AlreadyInbound = alreadyInbound,
                            NeedsLaser = needsLaser,
                            NeedsLosCheck = lsNeedsLos,
                            IsMassBay = false,
                            Reason = lsReason,
                            IrSalvoBudget = lsIrBudget
                        });
                    }
                }
                usedLastStand = _shotQueue.Count > 0;
            }

            if (_shotQueue.Count == 0)
            {
                if (totalReadyAmmo <= 0)
                {
                    PlannedIntent = default;
                    ActiveKillChancePct = 0;
                    ActiveIntentIcon = WsoIntentIcon.RtbWinchester;
                    if (_heldGunTarget != null && !_heldGunTarget.disabled && gunAmmo > 0 && IsUnitObserved(_heldGunTarget))
                    {
                        PlannedIntent = new PlannedIntentView(_heldGunTarget, "GUN", ru ? "ПУШКА" : "GUN", 0, WsoIntentIcon.Firing, GetRecentReason(_heldGunTarget.persistentID), ShouldShowIgnoreTag(IsLowValueTarget(_heldGunTarget, GetTargetCategory(_heldGunTarget)), true));
                        if (_gunWeaponInfo != null) LastWeapon = _gunWeaponInfo;
                    }
                }
                else if (bestCueTarget != null && bestCueWpn != null)
                {
                    // Short anti-flicker hold only: never freeze on a far target when a clearly
                    // closer forward threat appears, and never refresh the timer on every firing tick.
                    bool holdPrev = _prevPlannedTarget != null && !_prevPlannedTarget.disabled && prevCueValid
                        && ShouldHoldPreviousCue(
                            Time.time - _prevPlannedSwitchTime,
                            bestCueLevel, prevCueLevel,
                            bestCueRank, prevCueRank,
                            bestCueDist, prevCueDist);
                    if (holdPrev)
                    {
                        bestCueTarget = _prevPlannedTarget;
                        bestCueWpn = prevCueWpn;
                        bestCueDist = prevCueDist;
                        bestCueTargetKm = prevCueTargetKm;
                        bestCueLayers = prevCueLayers;
                        bestCueNeedSalvo = prevCueNeedSalvo;
                        bestCueKind = prevCueKind;
                        bestCueLevel = prevCueLevel;
                        bestCueToTarget = prevCueToTarget;
                        bestCueReason = prevCueReason;
                    }
                    else if (bestCueTarget != _prevPlannedTarget)
                    {
                        _prevPlannedTarget = bestCueTarget;
                        _prevPlannedSwitchTime = Time.time;
                    }

                    string kmStr = (bestCueDist * 0.001f).ToString("0.0", CultureInfo.InvariantCulture);
                    string actionShort;
                    switch (bestCueKind)
                    {
                        case 8:
                            actionShort = "CCIP " + kmStr + "k" +
                                (bestCueTargetKm < -1f ? " \u2212" + (-bestCueTargetKm).ToString("0", CultureInfo.InvariantCulture) + "m"
                                 : (bestCueTargetKm > 1f ? " +" + bestCueTargetKm.ToString("0", CultureInfo.InvariantCulture) + "m" : ""));
                            break;
                        case 4: actionShort = "ALIGN " + kmStr + "k"; break;
                        case 2: actionShort = "CLIMB " + kmStr + "k"; break;
                        case 9: actionShort = "CLIMB " + kmStr + "k"; break;
                        case 10: actionShort = "SPEED " + kmStr + "k"; break;
                        case 5: actionShort = "S" + bestCueNeedSalvo + "+ " + kmStr + "k"; break;
                        default: actionShort = kmStr + "k"; break;
                    }
                    int pk = WsoPilotStats.EstimateKillChancePct(
                        bestCueWpn,
                        GetTargetCategory(bestCueTarget),
                        bestCueLayers,
                        bestCueDist,
                        bestCueWpn.targetRequirements.maxRange > 0f ? bestCueWpn.targetRequirements.maxRange : 10000f,
                        0f,
                        Mathf.Max(1, bestCueNeedSalvo),
                        learner);
                    WsoIntentIcon cueIcon = ResolveIdleIntentIcon(totalReadyAmmo, bestCueKind, rejAngle, rejSalvo, rejLaser, rejRange, rejIr, rejSpeed);
                    ActiveIntentIcon = cueIcon;
                    if (IsUnitObserved(bestCueTarget))
                    {
                        PlannedIntent = new PlannedIntentView(bestCueTarget, GetCompactWeaponCode(bestCueWpn), actionShort, pk, cueIcon, bestCueReason, ShouldShowIgnoreTag(IsLowValueTarget(bestCueTarget, GetTargetCategory(bestCueTarget)), _heldGunTarget == bestCueTarget || GetPlayerInboundCount(bestCueTarget.persistentID) > 0));
                        SetRecentReason(bestCueTarget.persistentID, bestCueReason);
                    }
                    else
                    {
                        PlannedIntent = default;
                    }
                    ActiveKillChancePct = pk;
                }
                else
                {
                    PlannedIntent = default;
                    ActiveKillChancePct = 0;
                    ActiveIntentIcon = ResolveIdleIntentIcon(totalReadyAmmo, bestCueKind, rejAngle, rejSalvo, rejLaser, rejRange, rejIr, rejSpeed);
                    if (_prevPlannedTarget != null)
                    {
                        _prevPlannedTarget = null;
                        _prevPlannedSwitchTime = Time.time;
                    }
                }
                if (totalReadyAmmo <= 0)
                {
                    if (_heldGunTarget != null && !_heldGunTarget.disabled && gunAmmo > 0)
                    {
                        ActiveTargetDistKm = Vector3.Distance(acPos, _heldGunTarget.transform.position) / 1000f;
                        ActiveWeaponMinKm = 0f;
                        ActiveWeaponMaxKm = 0f;
                        ActiveWeaponCapKm = 0f;
                    }
                    else
                    {
                        ActiveTargetDistKm = 0f;
                        ActiveWeaponMinKm = 0f;
                        ActiveWeaponMaxKm = 0f;
                        ActiveWeaponCapKm = 0f;
                    }
                }
                else
                {
                    UpdateRangeBand(store, activePresetId, bestCueWpn, bestCueDist);
                }
                RebuildActiveEngagements(ac);

                // Top-priority pilot survival / RTB tactical directives!
                if (defense != null && defense.IncomingRadarCount > 0 && acAlt > 55f)
                {
                    FlightCue = ru ? "СНИЖАЙСЯ < 20м · РАДАР!" : "DIVE < 20m · BREAK RADAR!";
                    FlightCueLevel = 2;
                    FlightCueNearCursor = true;
                    LastStatus = ru ? "РАДАР · ВНИЗ" : "RADAR · DIVE";
                }
                else if (defense != null && defense.SuggestCutThrottleForIr)
                {
                    FlightCue = ru ? "СБРОСЬ ГАЗ · ИК!" : "CUT THROTTLE · IR!";
                    FlightCueLevel = 2;
                    FlightCueNearCursor = true;
                    LastStatus = ru ? "СБРОСЬ ГАЗ" : "CUT THROTTLE";
                }
                else if (nukeBlockedByAlly && bestCueKind == 0)
                {
                    FlightCue = ru ? "ЯО: СВОИ РЯДОМ" : "NUKE: ALLIES NEAR";
                    FlightCueLevel = 2;
                    LastStatus = ru ? "ЯО · БЛОК" : "NUKE · BLOCK";
                }
                else if (totalReadyAmmo <= 0)
                {
                    if (gunAmmo > 0)
                    {
                        if (_heldGunTarget != null && !_heldGunTarget.disabled)
                        {
                            string gunTgt = _heldGunTarget.unitName ?? "";
                            FlightCue = ru ? $"ПУШКА -> {gunTgt}" : $"GUN -> {gunTgt}";
                            FlightCueNearCursor = false;
                        }
                        else if (GunArmorBlocked)
                        {
                            bool plain = WsoTheme.PlainLabels;
                            FlightCue = ru
                                ? (plain ? "КРЕПКАЯ ЦЕЛЬ" : "БРОНЯ · НЕ ПРОБЬЁТ")
                                : (plain ? "TOO ARMORED" : "ARMOR · NO PEN");
                            FlightCueNearCursor = false;
                        }
                        else
                        {
                            FlightCue = ru ? "ПУШКА · ИЩУ ЦЕЛЬ" : "GUN · SEARCH TARGET";
                            FlightCueNearCursor = false;
                        }
                        FlightCueLevel = 2;
                        LastStatus = ru ? "ТОЛЬКО ПУШКА" : "GUN ONLY";
                    }
                    else
                    {
                        string rtb = FormatNearestAirbaseCue(ac, hq, true, bestCueLayers, bestCueNeedSalvo, ru);
                        FlightCue = !string.IsNullOrEmpty(rtb) ? rtb : (ru ? "БК ПУСТ" : "WINCHESTER");
                        FlightCueLevel = 2;
                        LastStatus = ru ? "БК ПУСТ" : "WINCHESTER";
                    }
                }
                else if (bestCueKind == 5)
                {
                    string rtb = FormatNearestAirbaseCue(ac, hq, false, bestCueLayers, bestCueNeedSalvo, ru);
                    FlightCue = PrefixPriorityReason(
                        !string.IsNullOrEmpty(rtb)
                            ? rtb
                            : FormatDeferredCue(ac, bestCueKind, bestCueTarget, bestCueWpn, bestCueDist, bestCueTargetKm, bestCueLayers, bestCueNeedSalvo, bestCueToTarget, ru),
                        bestCueReason, ru);
                    FlightCueLevel = 1;
                    LastStatus = ru ? "ЖДУ ЗАЛП / БК" : "NEED SALVO · RTB";
                }
                else
                {
                    FlightCue = PrefixPriorityReason(FormatDeferredCue(ac, bestCueKind, bestCueTarget, bestCueWpn, bestCueDist, bestCueTargetKm, bestCueLayers, bestCueNeedSalvo, bestCueToTarget, ru), bestCueReason, ru);
                    FlightCueLevel = bestCueKind > 0 ? bestCueLevel : 0;
                    FlightCueNearCursor = bestCueKind == 2 || bestCueKind == 4 || bestCueKind == 8 || bestCueKind == 9 || bestCueKind == 10;
                    if (bestCueKind == 8) LastStatus = ru ? "СВЕДИ CCIP" : "ALIGN CCIP";
                    else if (bestCueKind == 9) LastStatus = ru ? "НАБОР · РЕЛЬЕФ" : "CLIMB · TERRAIN";
                    else if (bestCueKind == 10) LastStatus = ru ? "ЖДУ СКОРОСТЬ / ВЫСОТУ" : "HOLD · SPEED / ALT";
                    else if (rejAngle > 0) LastStatus = ru ? "ДОВЕРНИ НА ЦЕЛЬ" : "ALIGN TARGET";
                    else if (rejSpeed > 0) LastStatus = ru ? "ЖДУ СКОРОСТЬ" : "HOLD · SPEED";
                    else if (rejRange > 0) LastStatus = ru ? "ЖДУ ОКНО ПУСКА" : "HOLD · KILL ZONE";
                    else if (bestCueKind == 0 && bestCueTarget == null && armorRejectTarget != null)
                    {
                        // Only unkillable armor in front: say so instead of showing a silent READY.
                        string arName = CueTargetName(armorRejectTarget, ru);
                        FlightCue = ru ? $"БРОНЯ · НЕ ПРОБЬЁТ -> {arName}" : $"ARMOR · NO PENETRATION -> {arName}";
                        FlightCueLevel = 1;
                        LastStatus = ru ? "БРОНЯ" : "ARMOR";
                    }
                    else
                    {
                        string wr = DominantWaitReason(ru, rejRange, rejAngle, rejSpeed, rejSalvo, rejLaser, rejIr, rejArmor, rejAmmo, rejAllow, rejVal, rejOpp);
                        LastStatus = wr ?? (ru ? "ГОТОВ" : "READY");
                    }
                }

                UpdateNoseFocus(ac, totalReadyAmmo);
                if (logDecisions && Time.time - _lastNoTargetLog > 6f)
                {
                    _lastNoTargetLog = Time.time;
                    if (totalReadyAmmo <= 0)
                    {
                        SalvoPlugin.Logger.LogInfo($"[SALVO] winchester (cand={_candidates.Count} gunAmmo={gunAmmo} held={(_heldGunTarget != null ? _heldGunTarget.unitName : "-")} doc={doctrine} rej(gun={_gunScanNoGun},rng={_gunScanRange},ang={_gunScanAngle},los={_gunScanLos},inb={_gunScanInbound}))");
                    }
                    else
                    {
                        SalvoPlugin.Logger.LogInfo(
                            $"[SALVO] idle: cand={_candidates.Count} ammo={totalReadyAmmo} doc={doctrine} rej(rng={rejRange},ang={rejAngle},spd={rejSpeed},los={rejLos},stale={rejStale},am={rejAmmo},saf={rejSafe},cd={rejCd},alw={rejAllow},arm={rejArmor},lsr={rejLaser}[noDes={rejLaserNo},rng={rejLaserRng},pend={rejLaserPend},chan={rejLaserCh}],slv={rejSalvo},ir={rejIr},val={rejVal},opp={rejOpp})");
                    }
                }
                return;
            }

            _shotQueue.Sort(ShotPlanScoreDesc);

            // Lazy LOS check on the top candidates: dedupe by target (one defended target with many
            // stations must not burn the raycast budget), cap raycasts at 16 unique targets, and
            // keep scanning after the cap for plans that need no LOS (bombs / dispensers).
            int firstValid = -1;
            int losChecks = 0;
            const int losBudget = 16;
            _losChecked.Clear();
            for (int i = 0; i < _shotQueue.Count; i++)
            {
                var plan = _shotQueue[i];
                if (!plan.NeedsLosCheck)
                {
                    firstValid = i;
                    break;
                }
                if (losChecks >= losBudget) continue;
                if (!_losChecked.Add(plan.Target.persistentID))
                    continue;
                losChecks++;
                bool losOk = true;
                try { losOk = ac.LineOfSight(plan.Target.transform.position, plan.Dist); } catch { }
                if (losOk)
                {
                    firstValid = i;
                    break;
                }
                rejLos++;
                if (_fireHoldByTarget.TryGetValue(plan.Target.persistentID, out var losHold))
                {
                    losHold.Reason = TargetHoldReason.Terrain;
                    losHold.Priority = 6;
                    _fireHoldByTarget[plan.Target.persistentID] = losHold;
                }
            }

            if (firstValid < 0)
            {
                // Prefer a blocked target that is NOT already saturated with inbound missiles.
                ShotPlan popPlan = _shotQueue[0];
                for (int i = 0; i < _shotQueue.Count; i++)
                {
                    if (_shotQueue[i].AlreadyInbound == 0) { popPlan = _shotQueue[i]; break; }
                }
                ActiveKillChancePct = 0;
                string popKm = (popPlan.Dist * 0.001f).ToString("0.0", CultureInfo.InvariantCulture);
                ActiveIntentIcon = WsoIntentIcon.ClimbLoft;
                if (IsUnitObserved(popPlan.Target))
                {
                    PlannedIntent = new PlannedIntentView(popPlan.Target, GetCompactWeaponCode(popPlan.Station.WeaponInfo), "POP " + popKm + "k", 0, WsoIntentIcon.ClimbLoft, popPlan.Reason, ShouldShowIgnoreTag(IsLowValueTarget(popPlan.Target, popPlan.Category), _heldGunTarget == popPlan.Target || GetPlayerInboundCount(popPlan.Target.persistentID) > 0));
                    SetRecentReason(popPlan.Target.persistentID, popPlan.Reason);
                }
                else
                {
                    PlannedIntent = default;
                }
                UpdateRangeBand(store, activePresetId, popPlan.Station.WeaponInfo, popPlan.Dist);
                RebuildActiveEngagements(ac);
                LastStatus = ru ? "ХОЛМ / РЕЛЬЕФ" : "TERRAIN BLOCK";
                string popCue = ru
                    ? $"ХОЛМ · ВЫШЕ -> {popPlan.Target.unitName}"
                    : $"HILL · POP UP -> {popPlan.Target.unitName}";
                FlightCue = PrefixPriorityReason(popCue, popPlan.Reason, ru);
                FlightCueLevel = 2;
                FlightCueNearCursor = true;
                return;
            }

            var top = _shotQueue[firstValid];
            UpdateNoseFocus(ac, totalReadyAmmo, top.Target, GetCompactWeaponCode(top.Station.WeaponInfo), true);
            if (top.Target != _prevPlannedTarget)
            {
                _prevPlannedTarget = top.Target;
                _prevPlannedSwitchTime = Time.time;
            }
            SetRecentReason(top.Target.persistentID, top.Reason);
            UpdateRangeBand(store, activePresetId, top.Station.WeaponInfo, top.Dist);
            store.GetWeaponRangeKm(activePresetId, top.Station.WeaponInfo, out _, out float topMaxKm, out _, out _, out _);
            ActiveKillChancePct = WsoPilotStats.EstimateKillChancePct(
                top.Station.WeaponInfo,
                top.Category,
                top.CorridorLayers,
                top.Dist,
                topMaxKm * 1000f,
                top.OffBoresightDeg,
                Mathf.Max(1, top.MaxSalvo),
                learner);
            bool isDefended = !(top.Target is Missile) && !(top.Target is Aircraft) && (top.PdNearby > 0 || top.CorridorLayers > 0 || top.MaxSalvo >= 2);
            bool massCarpetMode = top.IsMassBay && _shotQueue.Count >= 2;
            if ((isDefended || massCarpetMode) && !SalvoBurstActive && totalReadyAmmo >= 2)
            {
                _salvoUntil = Time.time + (massCarpetMode ? 3.5f : 2.6f);
            }

            int laserCh = CountActiveLaserChannels(ac, laser);
            int remainingPureAam = totalPureAam;
            bool firedAny = false;
            ShotPlan firedPlan = top;

            if (SalvoBurstActive || massCarpetMode)
            {
                _firedStationsBuffer.Clear();
                _firedTargetThisTick.Clear();
                int shotsThisTick = 0;
                int maxShotsPerTick = massCarpetMode ? 6 : 4;

                // Smart Multi-Target Wave Distribution:
                // At most 1 launch per station per burst tick (mass bays ripple smoothly at 0.07s cadence!).
                bool sequentialBombDrop = top.Station.WeaponInfo != null &&
                    ((top.Station.WeaponInfo.bomb && !top.Station.WeaponInfo.glideBomb) || IsFlaglessDispenser(top.Station.WeaponInfo));
                for (int pass = 0; pass < 2 && shotsThisTick < maxShotsPerTick; pass++)
                {
                    int perTargetCapThisPass = (pass == 0 && massCarpetMode && !sequentialBombDrop) ? 2 : 99;
                    for (int i = firstValid; i < _shotQueue.Count && shotsThisTick < maxShotsPerTick; i++)
                    {
                        var plan = _shotQueue[i];
                        if (plan.Target == null || plan.Target.disabled) continue;
                        if (plan.Station == null || plan.Station.WeaponInfo == null || plan.Station.Ammo <= 0) continue;
                        if (_firedStationsBuffer.Contains(plan.Station.Number)) continue;
                        if (_stationCooldown.TryGetValue(plan.Station.Number, out float scd) && Time.time < scd) continue;

                        bool planIsAam = IsAam(plan.Station.WeaponInfo);
                        if (planIsAam && !(plan.Target is Missile) && reserveAam > 0 && remainingPureAam <= reserveAam) continue;

                        // Re-check the real current distance: a fast jet can close below the
                        // weapon's minimum range between queueing and this burst tick.
                        float liveDist = Vector3.Distance(ac.transform.position, plan.Target.transform.position);
                        float liveMin = (plan.Target is Missile) ? 50f : Mathf.Max(60f, plan.Station.WeaponInfo.targetRequirements.minRange);
                        if (liveDist < liveMin) continue;
                        if (!plan.Station.Ready()) continue;

                        _firedTargetThisTick.TryGetValue(plan.Target.persistentID, out int sentNow);
                        if (sentNow >= perTargetCapThisPass) continue;
                        if (plan.AlreadyInbound + sentNow >= plan.MaxSalvo) continue;

                        if (plan.NeedsLaser)
                        {
                            if (_laserLocks.TryGetValue(plan.Target.persistentID, out var burstLaser) &&
                                burstLaser.HasFired && burstLaser.FiredCount >= plan.MaxSalvo) continue;
                            bool alreadyLased = _laserLocks.ContainsKey(plan.Target.persistentID) || (laser != null && laser.IsLased(plan.Target));
                            if (!alreadyLased && (laser == null || laserCh >= maxLaserTargets)) continue;
                        }

                        if (plan.NeedsLosCheck && i != firstValid)
                        {
                            bool ok = true;
                            try { ok = ac.LineOfSight(plan.Target.transform.position, plan.Dist); } catch { }
                            if (!ok) continue;
                        }

                        bool fired = FireAt(ac, plan, learner, true, logDecisions, ru);
                        // A pending laser lock (added to targetList, awaiting the 250 ms designator tick)
                        // still occupies a channel; recompute so the next plan cannot over-subscribe it.
                        laserCh = CountActiveLaserChannels(ac, laser);
                        if (!fired)
                            continue;
                        _firedStationsBuffer.Add(plan.Station.Number);
                        _firedTargetThisTick[plan.Target.persistentID] = sentNow + 1;
                        if (planIsAam) remainingPureAam--;
                        if (!firedAny) firedPlan = plan;
                        shotsThisTick++;
                        firedAny = true;
                    }
                }
                _nextBurstShot = Time.time + (massCarpetMode ? 0.07f : 0.11f);
            }
            else
            {
                for (int i = firstValid; i < _shotQueue.Count; i++)
                {
                    var plan = _shotQueue[i];
                    if (plan.Target == null || plan.Target.disabled) continue;
                    if (plan.Station == null || plan.Station.WeaponInfo == null || plan.Station.Ammo <= 0) continue;
                    if (_stationCooldown.TryGetValue(plan.Station.Number, out float scd) && Time.time < scd) continue;
                    if (!plan.Station.Ready()) continue;

                    bool okToFire = true;
                    if (plan.NeedsLaser)
                    {
                        if (_laserLocks.TryGetValue(plan.Target.persistentID, out var nbLaser) &&
                            nbLaser.HasFired && nbLaser.FiredCount >= plan.MaxSalvo) okToFire = false;
                        bool alreadyLased = _laserLocks.ContainsKey(plan.Target.persistentID) || (laser != null && laser.IsLased(plan.Target));
                        if (!alreadyLased && (laser == null || laserCh >= maxLaserTargets)) okToFire = false;
                    }
                    float planLiveDist = Vector3.Distance(ac.transform.position, plan.Target.transform.position);
                    float planLiveMin = (plan.Target is Missile) ? 50f : Mathf.Max(60f, plan.Station.WeaponInfo.targetRequirements.minRange);
                    if (!okToFire || planLiveDist < planLiveMin)
                        continue;

                    if (plan.NeedsLosCheck && i != firstValid)
                    {
                        bool losOk = true;
                        try { losOk = ac.LineOfSight(plan.Target.transform.position, planLiveDist); } catch { }
                        if (!losOk) continue;
                    }

                    if (!FireAt(ac, plan, learner, false, logDecisions, ru))
                    {
                        laserCh = CountActiveLaserChannels(ac, laser);
                        continue;
                    }
                    firedPlan = plan;
                    top = plan;
                    if (top.Target != _prevPlannedTarget)
                    {
                        _prevPlannedTarget = top.Target;
                        _prevPlannedSwitchTime = Time.time;
                    }
                    UpdateRangeBand(store, activePresetId, top.Station.WeaponInfo, planLiveDist);
                    store.GetWeaponRangeKm(activePresetId, top.Station.WeaponInfo, out _, out float firedMaxKm, out _, out _, out _);
                    ActiveKillChancePct = WsoPilotStats.EstimateKillChancePct(
                        top.Station.WeaponInfo,
                        top.Category,
                        top.CorridorLayers,
                        planLiveDist,
                        firedMaxKm * 1000f,
                        top.OffBoresightDeg,
                        Mathf.Max(1, top.MaxSalvo),
                        learner);
                    _nextBurstShot = Time.time + 0.28f;
                    firedAny = true;
                    break;
                }
            }

            if (firedAny)
            {
                ActiveIntentIcon = WsoIntentIcon.Firing;
                PlannedIntent = new PlannedIntentView(firedPlan.Target, GetCompactWeaponCode(firedPlan.Station.WeaponInfo), "FIRING", ActiveKillChancePct, WsoIntentIcon.Firing, firedPlan.Reason, ShouldShowIgnoreTag(IsLowValueTarget(firedPlan.Target, firedPlan.Category), true));
                SetRecentReason(firedPlan.Target.persistentID, firedPlan.Reason);
            }
            else
            {
                PlannedIntent = default;
                ActiveKillChancePct = 0;
                ActiveIntentIcon = WsoIntentIcon.Standby;
            }

            if (usedLastStand && firedAny)
            {
                string lsWpn = ShortWeaponName(firedPlan.Station.WeaponInfo);
                string lsTgt = firedPlan.Target.unitName ?? "";
                WsoUiEvents.Push(CalloutKind.LastStand, "LAST STAND", "КРАЙНИЙ РУБЕЖ", $"{lsWpn} -> {lsTgt}", $"{lsWpn} -> {lsTgt}");
            }

            RebuildActiveEngagements(ac);

            if (defense != null && defense.IncomingRadarCount > 0 && acAlt > 55f)
            {
                FlightCue = ru ? "СНИЖАЙСЯ < 20м · РАДАР!" : "DIVE < 20m · BREAK RADAR!";
                FlightCueLevel = 2;
                FlightCueNearCursor = true;
            }
            else if (firedAny)
            {
                string firedWpn = ShortWeaponName(firedPlan.Station.WeaponInfo);
                string firedDistKm = (firedPlan.Dist / 1000f).ToString("0.0", CultureInfo.InvariantCulture);
                FlightCue = ru
                    ? $"В ЗОНЕ · ПУСК {firedWpn} ({firedDistKm} км)"
                    : $"IN ZONE · FIRING {firedWpn} ({firedDistKm} km)";
                FlightCueLevel = 3;
                FlightCueNearCursor = false;
            }
            else
            {
                FlightCue = "";
                FlightCueLevel = 0;
                FlightCueNearCursor = false;
            }
        }




















        private static bool IsRadarBvrAam(WeaponInfo info)
        {
            return IsAam(info) && info.targetRequirements.maxRange >= 25000f;
        }

        private static WeaponMeta GetWeaponMeta(WeaponInfo info)
        {
            if (info == null) return default;
            if (WeaponMetaCache.TryGetValue(info, out var cached)) return cached;

            string key = WsoDoctrineStore.WeaponKey(info) ?? "";
            string keyLower = key.ToLowerInvariant();
            string shortName = string.IsNullOrEmpty(info.shortName) ? (info.weaponName ?? "?") : info.shortName;
            bool isUsable = IsUsableWeapon(info);
            bool isAam = IsAam(info);
            bool isBvr = isAam && info.targetRequirements.maxRange >= 25000f;
            bool isAntiRadar = info.effectiveness.antiRadar > 0.5f;
            bool isPiledriver = keyLower.Contains("piledriver");
            bool isTuskoOrAshm = keyLower.Contains("tusko") || keyLower.Contains("ashm");
            bool isAgm99OrAshm300 = keyLower.Contains("agm-99") || keyLower.Contains("ashm-300");
            bool isAuger = keyLower.Contains("gpo-2p") || keyLower.Contains("auger");
            bool isAntiArmor = keyLower.Contains("atp-1") || keyLower.Contains("agm-68") || keyLower.Contains("pab-250");
            bool isCruise = !info.glideBomb && !info.bomb && !isAntiRadar &&
                            !isPiledriver && !keyLower.Contains("tusko") &&
                            !keyLower.Contains("scimitar") && !keyLower.Contains("scythe") &&
                            (isAgm99OrAshm300 || keyLower.Contains("alm-c450") ||
                             (info.overHorizon && info.targetRequirements.maxRange >= 40000f && !isAam));

            // Prefab-derived data cached ONCE per WeaponInfo (mass, fin area, active/IR seeker).
            // Hot loops (CCIP per candidate, stale-track checks) then read plain struct fields.
            Missile prefabMissile = null;
            float prefabMass = 250f;
            float prefabFinArea = 0.15f;
            float prefabTopSpeed = 0f;
            bool prefabHasActiveOrIrSeeker = false;
            bool prefabHasGuidanceSeeker = false;
            try
            {
                prefabMissile = GetPrefabMissile(info);
                if (prefabMissile != null)
                {
                    try { float m = prefabMissile.GetPrefabMass(); if (m > 1f) prefabMass = m; } catch { }
                    try
                    {
                        if (MissileFinAreaField != null && MissileFinAreaField.GetValue(prefabMissile) is float fa && fa > 0.001f)
                            prefabFinArea = fa;
                    }
                    catch { }
                    // Same source the game HUD/encyclopedia uses: WeaponInfo.GetMaxSpeed() resolves
                    // the vanilla maxSpeed = -1 from the prefab's motors via GetTopSpeed(0, 0).
                    try { float ts = prefabMissile.GetTopSpeed(0f, 0f); if (ts > 100f && !float.IsNaN(ts) && !float.IsInfinity(ts)) prefabTopSpeed = ts; } catch { }
                    try { prefabHasActiveOrIrSeeker = prefabMissile.GetComponent<ARHSeeker>() != null || prefabMissile.GetComponent<IRSeeker>() != null; } catch { }
                    try { prefabHasGuidanceSeeker = prefabMissile.GetComponentsInChildren<MissileSeeker>(true).Length > 0; } catch { }
                }
            }
            catch { }
            if (prefabTopSpeed <= 100f && info.maxSpeed > 100f && !float.IsNaN(info.maxSpeed) && !float.IsInfinity(info.maxSpeed))
                prefabTopSpeed = info.maxSpeed;

            bool isIrAam = false;
            if (isAam && !isBvr)
            {
                if (prefabMissile != null)
                {
                    try { isIrAam = prefabMissile.GetComponent<IRSeeker>() != null; } catch { }
                }
                if (!isIrAam)
                    isIrAam = keyLower.Contains("irm") || keyLower.Contains("ir-") || keyLower.Contains("s1") || keyLower.Contains("s-1");
            }

            var meta = new WeaponMeta
            {
                Key = key,
                KeyLower = keyLower,
                ShortName = shortName,
                IsUsable = isUsable,
                IsAam = isAam,
                IsRadarBvrAam = isBvr,
                IsIrAam = isIrAam,
                IsCruiseMissile = isCruise,
                IsPiledriver = isPiledriver,
                IsTuskoOrAshm = isTuskoOrAshm,
                IsAgm99OrAshm300 = isAgm99OrAshm300,
                IsAuger = isAuger,
                IsAntiArmorSpecialist = isAntiArmor,
                IsAntiRadar = isAntiRadar,
                PrefabMissile = prefabMissile,
                PrefabMass = prefabMass,
                PrefabFinArea = prefabFinArea,
                PrefabTopSpeed = prefabTopSpeed,
                PrefabHasActiveOrIrSeeker = prefabHasActiveOrIrSeeker,
                PrefabHasGuidanceSeeker = prefabHasGuidanceSeeker
            };
            WeaponMetaCache[info] = meta;
            return meta;
        }

        private static TargetCategory GetTargetCategory(Unit u)
        {
            if (u == null) return TargetCategory.LogisticsOther;
            var def = u.definition;
            if (def != null && UnitDefCategoryCache.TryGetValue(def, out var cached))
                return cached;
            var cat = WsoDoctrineStore.Classify(u);
            if (def != null) UnitDefCategoryCache[def] = cat;
            return cat;
        }

        private static string ShortWeaponName(WeaponInfo info)
        {
            if (info == null) return "?";
            return string.IsNullOrEmpty(info.shortName) ? info.weaponName : info.shortName;
        }


        private static Missile GetPrefabMissile(WeaponInfo info)
        {
            if (info == null) return null;
            if (PrefabMissileCache.TryGetValue(info, out var cached)) return cached;
            Missile m = info.weaponPrefab != null ? info.weaponPrefab.GetComponent<Missile>() : null;
            PrefabMissileCache[info] = m;
            return m;
        }












        // New mission / new aircraft: drop per-mission state and static metadata caches so
        // no stale WeaponInfo/UnitDefinition references survive across encyclopedia reloads.
        private void ClearMissionCaches()
        {
            WeaponMetaCache.Clear();
            UnitDefCategoryCache.Clear();
            PrefabMissileCache.Clear();
            ClusterCarrierCache.Clear();
            EffectiveArmorCache.Clear();
            CompactCodeCache.Clear();

            _cruiseCorridorCache.Clear();
            _trajClearanceCache.Clear();
            _convoySalvoUntil.Clear();
            _spottedEnemies.Clear();
            _emptyEnemies.Clear();
            _lastWeaponShortByTarget.Clear();
            _lastReasonByTarget.Clear();
            _engagementTagCache.Clear();
            _stationCooldown.Clear();
            _salvoUntil = 0f;
            _nextBurstShot = 0f;
            _firedTargetThisTick.Clear();
            _recentLaunches.Clear();
            _inflightCounts.Clear();
            _playerInflightCounts.Clear();
            _playerLaserMinTti.Clear();
            _playerInflightWeaponShort.Clear();
            _playerInflightIsAam.Clear();
            _playerInflightIsLaser.Clear();
            _releasedLaserUntil.Clear();
            _releasedLaserMissileToTarget.Clear();
            _alivePlayerMissileIds.Clear();
            _laserPendingFailUntil.Clear();
            _laserLocks.Clear();
            _irSalvo.Clear();
            _announcedHeavy.Clear();
            _damagedAircraftSince.Clear();
            _gunScanNoGun = _gunScanRange = _gunScanAngle = _gunScanLos = _gunScanInbound = 0;
            _inflightBuiltAt = -999f;
            _heldGunTarget = null;
            _gunUiSelectedTarget = null;
            _gunStation = null;
            _gunWeaponInfo = null;
            _gunTargetAdded = false;
            _gunHoldInList = false;
            _gunHoldOutOfFrontSince = 0f;
            _nextGunRescan = 0f;
            _gunDeselectedId = default;
            _gunDeselectedUntil = 0f;
            _lastAutoSelectedStation = -1;
            _prevObservedStation = -1;
            _manualStationHoldUntil = 0f;
            IsWinchester = false;
            GunFallbackActive = false;
            GunAmmoCount = 0;
            _laserLockUpdates.Clear();
            _loggedUnusable.Clear();
            _loggedLoadoutAc = null;
            _prevPlannedTarget = null;
            _prevPlannedSwitchTime = 0f;
            LastTarget = null;
            LastWeapon = null;
            LastStatus = "";
            FlightCue = "";
            FlightCueLevel = 0;
            FlightCueNearCursor = false;
            PlannedIntent = default;
            ActiveIntentIcon = WsoIntentIcon.None;
        }

        // Called by the plugin when the WSO is disarmed: Think no longer runs, so nothing else
        // would clear the planned-target diamond that is drawn while its target is alive.
        public void ClearPlannedIntent()
        {
            if (PlannedIntent.Target == null && ActiveIntentIcon == WsoIntentIcon.None) return;
            PlannedIntent = default;
            ActiveIntentIcon = WsoIntentIcon.None;
        }

















        public static string GetCompactWeaponCode(WeaponInfo info)
        {
            if (info == null) return "";
            if (CompactCodeCache.TryGetValue(info, out string cached)) return cached;

            string raw = !string.IsNullOrEmpty(info.shortName) ? info.shortName : (info.weaponName ?? "");
            string up = raw.ToUpperInvariant();
            string code;
            if (up.Contains("ARAD")) code = "ARAD";
            else if (up.Contains("AGM-48") || up.Contains("AGM48")) code = "AGM48";
            else if (up.Contains("AGM-68") || up.Contains("AGM68")) code = "AGM68";
            else if (up.Contains("AGM-76") || up.Contains("AGM76")) code = "AGM76";
            else if (up.Contains("AGM-99") || up.Contains("AGM99")) code = "AGM99";
            else if (up.Contains("PAB-80") || up.Contains("PAB80")) code = "PAB80";
            else if (up.Contains("PAB-250") || up.Contains("PAB250")) code = "PAB250";
            else if (up.Contains("GBM")) code = "GBM";
            else if (up.Contains("AGR-18") || up.Contains("AGR-24") || up.Contains("AGR")) code = "AGR";
            else if (up.Contains("SCIMITAR") || up.Contains("SCIM")) code = "SCIM";
            else if (up.Contains("AIM-") || up.Contains("AAM-")) code = "AIM";
            else if (up.Contains("IRM-")) code = "IRM";
            else if (up.Contains("PILEDRIVER")) code = "PILE";
            else if (up.Contains("TUSKO")) code = "TUSKO";
            else if (up.Contains("ALMC") || up.Contains("ALM-C") || up.Contains("CRUISE")) code = "CRUISE";
            else if (info.nuclear) code = "NUKE";
            else
            {
                var sb = new System.Text.StringBuilder(6);
                for (int i = 0; i < up.Length && sb.Length < 6; i++)
                {
                    char c = up[i];
                    if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                        sb.Append(c);
                }
                code = sb.ToString();
            }

            CompactCodeCache[info] = code;
            return code;
        }
















        public static bool IsUsableWeapon(WeaponInfo info)
        {
            if (info == null) return false;
            if (info.jato || info.troops || info.sling || info.jammer || info.gun || info.energy || info.rearmGround || info.rearmShip || info.hideInDisplay)
                return false;

            // A submunition/cluster dispenser is a real strike weapon even when the game
            // marks it as cargo/mountedUnit and it has no plain missile/bomb flag.
            bool dispenser = IsClusterCarrier(info);
            if ((info.cargo || info.mountedUnit) && !dispenser) return false;
            if (!info.missile && !info.bomb && !info.glideBomb && !info.laserGuided && !dispenser)
                return false;
            return dispenser || info.targetRequirements.maxRange > 200f;
        }

        private void LogLoadoutOnce(Aircraft ac, bool log)
        {
            if (!log || ac == null || ac.weaponStations == null || _loggedLoadoutAc == ac) return;
            _loggedLoadoutAc = ac;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (ws == null || ws.WeaponInfo == null) continue;
                var info = ws.WeaponInfo;
                SalvoPlugin.Logger.LogInfo(
                    "[SALVO] station " + ws.Number + " " + (info.weaponName ?? "?") +
                    " ammo=" + ws.Ammo + "/" + ws.FullAmmo +
                    " weapons=" + (ws.Weapons != null ? ws.Weapons.Count : 0) +
                    " usable=" + IsUsableWeapon(info) +
                    " gun=" + info.gun + " cargo=" + info.cargo + " mounted=" + info.mountedUnit +
                    " jammer=" + info.jammer + " energy=" + info.energy +
                    " maxR=" + info.targetRequirements.maxRange.ToString("0", CultureInfo.InvariantCulture));
            }
            try
            {
                var ld = ac.GetLaserDesignator();
                if (ld != null)
                {
                    float lr = 0f;
                    if (LaserRangeField != null && LaserRangeField.GetValue(ld) is float rf) lr = rf;
                    SalvoPlugin.Logger.LogInfo("[SALVO] laser designator: maxTargets=" + ld.GetMaxTargets() + " range=" + lr.ToString("0", CultureInfo.InvariantCulture) + "m");
                }
                else
                {
                    SalvoPlugin.Logger.LogInfo("[SALVO] laser designator: none");
                }
            }
            catch { }
        }

        private void LogUnusableOnce(WeaponInfo info, bool log)
        {
            if (!log || info == null) return;
            if (!_loggedUnusable.Add(info)) return;
            SalvoPlugin.Logger.LogInfo(
                "[SALVO] skip unusable " + (info.weaponName ?? "?") +
                " (gun=" + info.gun + " cargo=" + info.cargo + " mounted=" + info.mountedUnit +
                " energy=" + info.energy + " jammer=" + info.jammer +
                " missile=" + info.missile + " bomb=" + info.bomb + " glide=" + info.glideBomb +
                " laser=" + info.laserGuided +
                " maxR=" + info.targetRequirements.maxRange.ToString("0", CultureInfo.InvariantCulture) + ")");
        }

        public static bool IsAam(WeaponInfo info)
        {
            return info != null && info.missile && !info.bomb && !info.glideBomb &&
                   info.effectiveness.antiAir > 0.4f &&
                   info.effectiveness.antiAir > info.effectiveness.antiSurface;
        }

        public static int CountAam(Aircraft ac)
        {
            return CountAam(ac, null, null);
        }

        public static int CountAam(Aircraft ac, WsoDoctrineStore store, string activePresetId)
        {
            if (ac == null || ac.weaponStations == null) return 0;
            // The HUD asks every frame; the answer only changes on loadout/preset/ammo events.
            if (ReferenceEquals(ac, _aamCacheAc) &&
                string.Equals(activePresetId, _aamCachePreset, StringComparison.Ordinal) &&
                Time.time - _aamCacheTime < 0.2f)
                return _aamCacheCount;
            int n = 0;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (ws == null || ws.WeaponInfo == null) continue;
                var info = ws.WeaponInfo;
                if (!IsUsableWeapon(info) || !IsAam(info)) continue;
                if (store != null && !store.IsWeaponAllowed(activePresetId, info)) continue;
                ws.AccountAmmo();
                if (ws.Ammo > 0)
                    n += ws.Ammo;
            }
            _aamCacheAc = ac;
            _aamCachePreset = activePresetId;
            _aamCacheCount = n;
            _aamCacheTime = Time.time;
            return n;
        }
    }
}
