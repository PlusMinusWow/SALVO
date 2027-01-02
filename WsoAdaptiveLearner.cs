using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using NuclearOption.SavedMission;
using UnityEngine;

namespace SALVO
{
    // Real-Time In-Flight Self-Learning & Personal Combat Profile (v3.0.0 Release).
    // - Learns from BOTH SALVO salvos AND the player's own manual launches!
    // - Tracks every player salvo episode live per (Weapon | TargetCategory | AA Density):
    //     * AA Interception -> jumps salvo UP decisively (2 -> 4 immediately, 3+ -> +1) and records LastFailedSalvo.
    //     * Clean Kills -> converges salvo DOWN by -1 to exact minimum (anti-oscillation dampener: requires 6 clean kills
    //       before re-testing a previously failed salvo count!).
    //     * Wide-Angle Miss (0 intercepts, >17 deg) -> tightens launch cone instead of inflating salvo; gently relaxes +1 deg
    //       after sustained clean kills so one fluke never permanently restricts a weapon.
    //     * Tight-Angle Miss / Outer-Edge Success -> bi-directionally tunes personal launch range confidence (0.68x..1.18x).
    //     * Bayesian Win-Rate Preference (0.70x..1.35x) -> weapons that actually work best in YOUR hands naturally win priority!
    //     * Friendly-Kill Filter -> discards episodes where an ally killed the target before our ordnance arrived.
    //     * Cluster Munition Support (GBM-500LR / CBO-400) -> credits nearby kills from submunitions accurately.
    // - Saves personal profile to <mod folder>/data/salvo_adaptive_profile.txt across all sessions.
    public sealed class WsoAdaptiveLearner
    {
        private static readonly FieldInfo DamageCreditField =
            typeof(Unit).GetField("damageCredit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo MissileTargetField =
            typeof(Missile).GetField("target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public sealed class LearnedEntry
        {
            public int LearnedSalvo;         // 0 = not yet calibrated; 1..8 = adapted salvo size
            public int LastFailedSalvo;      // Anti-oscillation floor: salvo size that recently failed to AA
            public float LearnedMaxAngleDeg; // 0 = default; 12..34 = tightened angle after off-angle misses
            public float RangeScale = 1.0f;  // 0.68..1.18 personal launch range multiplier
            public int Kills;
            public int Fails;
            public int CleanKillStreak;
            // Runtime-only hints (not saved): the effective floor the AI applies to this rule,
            // so the MFD shows what is really used instead of a raw poisoned value.
            public bool IsHeatSeeker;
            public float WeaponMaxRangeMeters;
        }

        // Online learned ECM trigger window per incoming radar missile type:
        // shrinks when jamming early still evades, grows when the missile got too close or hit.
        private sealed class EcmRule
        {
            public float TriggerDistM = 7500f;
            public float TriggerTtiS = 8.0f;
            public int Evades;
            public int Hits;
        }

        private sealed class ActiveEpisode
        {
            public string ContextKey;
            public string WeaponKey;
            public PersistentID OwnerId;
            public bool IsAlly;
            public PersistentID TargetId;
            public Unit TargetRef;
            public string TargetName;
            public Vector3 TargetLastPos;
            public TargetCategory Category;
            public int AaBucket;
            public bool IsMassOrdnance;
            public bool IsClusterCarrier;
            public bool IsOverHorizon;
            public bool IsLaserGuided;
            public float LaserConeBaseDeg;
            public bool IsHeatSeeker;
            public float WeaponMaxRangeMeters;
            public float StartSimTime;
            public float LastShotSimTime;
            public int ShotsFired;
            public float MaxOffBoresightDeg;
            public float MaxDistKm;
            public int Intercepted;
            public int Hits;
            public int Misses;
            public bool TargetKilled;
            public bool SortieKillCounted;
            public bool KilledByAlly;
            public bool Resolved;
            public readonly HashSet<PersistentID> AttachedMissiles = new HashSet<PersistentID>();
            public readonly Dictionary<PersistentID, Missile> AttachedRefs = new Dictionary<PersistentID, Missile>();
        }

        public struct RuleView
        {
            public string Weapon;
            public string Category;
            public int AaBucket;
            public int LearnedSalvo;
            public float ConeDeg;
            public float RangeScale;
            public int Kills;
            public int Fails;
            public float WinRate01;
        }

        public struct GroupedWeaponRule
        {
            public string WeaponKey;
            public string TopCategory;
            public int MaxAaBucket;
            public int BestSalvo;
            public float TightestAngleDeg;
            public int TotalKills;
            public int TotalFails;
            public int RuleCount;
        }

        private readonly string _profilePath;
        private readonly Dictionary<string, LearnedEntry> _entries = new Dictionary<string, LearnedEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, EcmRule> _ecmRules = new Dictionary<string, EcmRule>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ActiveEpisode> _episodes = new List<ActiveEpisode>(32);
        private readonly Dictionary<PersistentID, ActiveEpisode> _missileToEpisode = new Dictionary<PersistentID, ActiveEpisode>(64);
        private readonly HashSet<PersistentID> _seenPlayerMissiles = new HashSet<PersistentID>();
        private readonly Dictionary<PersistentID, float> _pendingMissileFirstSeen = new Dictionary<PersistentID, float>(32);
        private readonly List<PersistentID> _pruneIds = new List<PersistentID>(64);
        private readonly List<int> _matchIndices = new List<int>(8);
        private readonly List<bool> _matchDirect = new List<bool>(8);
        private readonly List<string> _recentFeed = new List<string>(12);
        private readonly List<string> _saveKeys = new List<string>(256);

        private bool _subscribed;
        private bool _dirty;
        private bool _loadFailed;
        private bool _saveWarned;
        private bool _loadedFromBackup;
        private float _nextScanSimTime;
        private float _nextSaveUnscaled;
        private Aircraft _localAc;
        private Aircraft _lastSessionAc;
        private Mission _trackedMission;
        private int _allyEpisodeCount;
        private const int MaxAllyEpisodes = 24;

        public int RuleCount => _entries.Count;
        // Local wall-clock time of the last successful profile write (0/never = default).
        public System.DateTime LastSaveTimeLocal { get; private set; }
        public WsoPilotStats PilotStats { get; set; }
        public int TotalAdaptations { get; private set; }
        public int TotalKillsTracked { get; private set; }
        public string LastAdaptationNote { get; private set; } = "";
        public string ProfilePath => _profilePath;
        public IReadOnlyList<string> RecentFeed => _recentFeed;

        // Cheap change signature for UI refresh decisions (no allocations).
        public int LearningSignature
        {
            get
            {
                int h = _entries.Count * 31 + _ecmRules.Count;
                foreach (var kv in _entries)
                {
                    var e = kv.Value;
                    h = h * 17 + e.Kills * 7 + e.Fails * 3 + e.LearnedSalvo * 11 +
                        Mathf.RoundToInt(e.RangeScale * 100f) + Mathf.RoundToInt(e.LearnedMaxAngleDeg * 10f);
                }
                return h;
            }
        }

        public void LogLiveDecision(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            _recentFeed.Add(line);
            if (_recentFeed.Count > 8) _recentFeed.RemoveAt(0);
        }

        public void GetWeaponInstruments(string weaponKey, out int learnedSalvo, out float coneDeg, out float winRate01, out int totalShots, out int kills)
        {
            learnedSalvo = 0;
            coneDeg = 0f;
            winRate01 = -1f;
            totalShots = 0;
            kills = 0;
            if (string.IsNullOrEmpty(weaponKey)) return;

            string prefix = weaponKey + "|";
            int totalF = 0;
            float tightest = 999f;
            int salvoFloor = WsoDoctrineStore.GetDefaultMinSalvoByKey(weaponKey);
            foreach (var kv in _entries)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var e = kv.Value;
                kills += e.Kills;
                totalF += e.Fails;
                int ls = e.LearnedSalvo > 0 && e.LearnedSalvo < salvoFloor ? salvoFloor : e.LearnedSalvo;
                if (ls > learnedSalvo) learnedSalvo = ls;
                if (e.LearnedMaxAngleDeg >= 5f && e.LearnedMaxAngleDeg < tightest) tightest = e.LearnedMaxAngleDeg;
            }
            if (tightest < 90f) coneDeg = tightest;
            totalShots = kills + totalF;
            if (totalShots > 0) winRate01 = (float)kills / totalShots;
        }

        // Effective values the fire control actually applies (floors), for honest UI display.
        private static float DisplayRangeScale(LearnedEntry e)
        {
            return Mathf.Clamp(e.RangeScale, RangeScaleFloor(e.IsHeatSeeker, e.WeaponMaxRangeMeters), 1.05f);
        }

        private static float DisplayConeDeg(LearnedEntry e)
        {
            if (e.IsHeatSeeker) return 0f; // heat-seekers use the game alignment, no learned cone
            if (e.LearnedMaxAngleDeg >= 5f && e.WeaponMaxRangeMeters >= 25000f)
                return Mathf.Max(e.LearnedMaxAngleDeg, 22f);
            return e.LearnedMaxAngleDeg;
        }

        public List<RuleView> GetTopLearnedRules(int maxCount)
        {
            var list = new List<RuleView>(_entries.Count);
            foreach (var kv in _entries)
            {
                string[] kp = kv.Key.Split('|');
                if (kp.Length < 3) continue;
                var e = kv.Value;
                int tot = e.Kills + e.Fails;
                int.TryParse(kp[2], out int bkt);
                list.Add(new RuleView
                {
                    Weapon = kp[0],
                    Category = kp[1],
                    AaBucket = bkt,
                    LearnedSalvo = e.LearnedSalvo,
                    ConeDeg = DisplayConeDeg(e),
                    RangeScale = DisplayRangeScale(e),
                    Kills = e.Kills,
                    Fails = e.Fails,
                    WinRate01 = tot > 0 ? (float)e.Kills / tot : 0f
                });
            }
            list.Sort((a, b) => (b.Kills + b.Fails).CompareTo(a.Kills + a.Fails));
            if (maxCount > 0 && list.Count > maxCount) list.RemoveRange(maxCount, list.Count - maxCount);
            return list;
        }

        public List<RuleView> GetRulesForWeapon(string weaponKey)
        {
            var list = new List<RuleView>();
            if (string.IsNullOrEmpty(weaponKey)) return list;
            string prefix = weaponKey + "|";
            foreach (var kv in _entries)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string[] kp = kv.Key.Split('|');
                if (kp.Length < 3) continue;
                var e = kv.Value;
                int tot = e.Kills + e.Fails;
                int.TryParse(kp[2], out int bkt);
                list.Add(new RuleView
                {
                    Weapon = kp[0],
                    Category = kp[1],
                    AaBucket = bkt,
                    LearnedSalvo = e.LearnedSalvo,
                    ConeDeg = DisplayConeDeg(e),
                    RangeScale = DisplayRangeScale(e),
                    Kills = e.Kills,
                    Fails = e.Fails,
                    WinRate01 = tot > 0 ? (float)e.Kills / tot : 0f
                });
            }
            list.Sort((a, b) =>
            {
                int cmp = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
                if (cmp != 0) return cmp;
                return a.AaBucket.CompareTo(b.AaBucket);
            });
            return list;
        }

        public List<GroupedWeaponRule> GetGroupedWeaponRules(int maxCount)
        {
            var groups = new Dictionary<string, GroupedWeaponRule>(StringComparer.OrdinalIgnoreCase);
            var topCatShots = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var kv in _entries)
            {
                string[] kp = kv.Key.Split('|');
                if (kp.Length < 3) continue;
                string wk = kp[0];
                string cat = kp[1];
                int.TryParse(kp[2], out int bkt);
                var e = kv.Value;
                int entryShots = e.Kills + e.Fails;
                float entryCone = DisplayConeDeg(e);

                if (!groups.TryGetValue(wk, out var g))
                {
                    g = new GroupedWeaponRule
                    {
                        WeaponKey = wk,
                        TopCategory = cat,
                        MaxAaBucket = bkt,
                        BestSalvo = e.LearnedSalvo,
                        TightestAngleDeg = entryCone >= 5f ? entryCone : 0f,
                        TotalKills = e.Kills,
                        TotalFails = e.Fails,
                        RuleCount = 1
                    };
                    topCatShots[wk] = entryShots;
                }
                else
                {
                    if (bkt > g.MaxAaBucket) g.MaxAaBucket = bkt;
                    if (e.LearnedSalvo > g.BestSalvo) g.BestSalvo = e.LearnedSalvo;
                    if (entryCone >= 5f && (g.TightestAngleDeg < 5f || entryCone < g.TightestAngleDeg))
                        g.TightestAngleDeg = entryCone;
                    g.TotalKills += e.Kills;
                    g.TotalFails += e.Fails;
                    g.RuleCount++;

                    if (!topCatShots.TryGetValue(wk, out int bestCatShots) || entryShots > bestCatShots)
                    {
                        g.TopCategory = cat;
                        topCatShots[wk] = entryShots;
                    }
                }
                groups[wk] = g;
            }

            var list = new List<GroupedWeaponRule>(groups.Values);
            list.Sort((a, b) => (b.TotalKills + b.TotalFails).CompareTo(a.TotalKills + a.TotalFails));
            if (maxCount > 0 && list.Count > maxCount) list.RemoveRange(maxCount, list.Count - maxCount);
            return list;
        }

        public WsoAdaptiveLearner()
        {
            string dir = SalvoPlugin.GetModDataDir();
            _profilePath = Path.Combine(dir, "salvo_adaptive_profile.txt");
            Load();
        }

        public static int GetAaBucket(int effectiveLayers)
        {
            if (effectiveLayers <= 1) return 0;
            if (effectiveLayers == 2) return 1;
            return 2;
        }

        internal static int DecayFailedSalvoFloor(int lastFailedSalvo, int learnedSalvo, int cleanKillStreak, int intercepted)
        {
            if (intercepted == 0 && learnedSalvo >= 5 && cleanKillStreak >= 3 && lastFailedSalvo > 0)
                return lastFailedSalvo - 1;
            return lastFailedSalvo;
        }

        // Single-entry cache for the hot path (same weapon/cat/bucket asked 4x in a row per pair).
        private static string _mkWeapon;
        private static TargetCategory _mkCat;
        private static int _mkBucket = -1;
        private static string _mkResult;

        public static string MakeKey(string weaponKey, TargetCategory cat, int effectiveLayers)
        {
            string w = weaponKey ?? "?";
            int bucket = GetAaBucket(effectiveLayers);
            if (_mkResult != null && _mkCat == cat && _mkBucket == bucket && string.Equals(w, _mkWeapon, StringComparison.Ordinal))
                return _mkResult;
            _mkWeapon = w;
            _mkCat = cat;
            _mkBucket = bucket;
            _mkResult = w + "|" + cat.ToString() + "|" + bucket;
            return _mkResult;
        }

        // Apply player's learned salvo sizing (smart default floor: 2 for small weapons, 1 otherwise; clamped strictly to custom [min, max]).
        public int AdjustSalvo(string weaponKey, TargetCategory cat, int effectiveLayers, int baseSalvo, bool isMassOrdnance, int customMin = 1, int customMax = 0)
        {
            if (string.IsNullOrEmpty(weaponKey)) return baseSalvo;
            int minFloor = Mathf.Clamp(customMin, 1, WsoDoctrineStore.SalvoHardCap);
            int maxCap = customMax > 0
                ? Mathf.Clamp(customMax, minFloor, WsoDoctrineStore.SalvoHardCap)
                : (isMassOrdnance ? WsoDoctrineStore.SalvoHardCap : WsoDoctrineStore.DefaultMaxSalvo);

            string key = MakeKey(weaponKey, cat, effectiveLayers);
            if (_entries.TryGetValue(key, out var e) && e.LearnedSalvo > 0)
                return Mathf.Clamp(e.LearnedSalvo, minFloor, maxCap);

            return Mathf.Clamp(baseSalvo, minFloor, maxCap);
        }

        // Apply tightened launch cone if wide-angle misses were observed for this weapon.
        public float AdjustMaxAngle(string weaponKey, TargetCategory cat, int effectiveLayers, float defaultAngleDeg)
        {
            if (string.IsNullOrEmpty(weaponKey)) return defaultAngleDeg;
            string key = MakeKey(weaponKey, cat, effectiveLayers);
            if (_entries.TryGetValue(key, out var e) && e.LearnedMaxAngleDeg >= 10f)
                return Mathf.Min(defaultAngleDeg, e.LearnedMaxAngleDeg);
            return defaultAngleDeg;
        }

        // Raw learned cone (bidirectional: tightens after misses, relaxes after clean kills).
        public float GetLearnedMaxAngle(string weaponKey, TargetCategory cat, int effectiveLayers)
        {
            if (string.IsNullOrEmpty(weaponKey)) return 0f;
            string key = MakeKey(weaponKey, cat, effectiveLayers);
            if (_entries.TryGetValue(key, out var e) && e.LearnedMaxAngleDeg >= 5f)
                return e.LearnedMaxAngleDeg;
            return 0f;
        }

        // Allocation-free exact rule lookup for fire-control PK blending.
        public bool TryGetRule(string weaponKey, TargetCategory cat, int aaBucket, out int kills, out int fails, out float winRate01)
        {
            kills = 0;
            fails = 0;
            winRate01 = 0f;
            if (string.IsNullOrEmpty(weaponKey)) return false;
            int clampedBucket = Mathf.Clamp(aaBucket, 0, 2);
            string key = weaponKey + "|" + cat.ToString() + "|" + clampedBucket;
            if (!_entries.TryGetValue(key, out var e)) return false;
            kills = e.Kills;
            fails = e.Fails;
            int total = kills + fails;
            winRate01 = total > 0 ? (float)kills / total : 0f;
            return true;
        }

        // Clear per-mission transient episode tracking while keeping learned rules intact.
        public void ResetSession()
        {
            _episodes.Clear();
            _missileToEpisode.Clear();
            _seenPlayerMissiles.Clear();
            _pendingMissileFirstSeen.Clear();
            _recentPlayerDetonations.Clear();
            _allyEpisodeCount = 0;
            _localAc = null;
        }

        // Apply personal launch range scale (0.58..1.05), never below the weapon-class floor:
        // heat-seekers 1.0 (flare misses must not shrink range), long-range missiles 0.85.
        public float GetRangeScale(string weaponKey, TargetCategory cat, int effectiveLayers, float minScale = 0.58f)
        {
            if (string.IsNullOrEmpty(weaponKey)) return 1.0f;
            string key = MakeKey(weaponKey, cat, effectiveLayers);
            float floor = Mathf.Clamp(minScale, 0.58f, 1.0f);
            if (_entries.TryGetValue(key, out var e))
                return Mathf.Clamp(e.RangeScale, floor, 1.05f);
            return 1.0f;
        }

        // Weapon-class floor for the learned range scale:
        // - heat-seekers vs aircraft: misses are flares/countermeasures, never a range lesson (1.0);
        // - long-range missiles keep standoff reach (0.85 >= 20 km, 0.72 >= 12 km, 0.58 short).
        internal static float RangeScaleFloor(bool isHeatSeeker, float maxRangeMeters)
        {
            if (isHeatSeeker) return 1.0f;
            if (maxRangeMeters >= 20000f) return 0.85f;
            if (maxRangeMeters >= 12000f) return 0.72f;
            return 0.58f;
        }

        // Cone tightening after an off-boresight miss is only meaningful for short/medium missiles:
        // heat-seekers miss due to flares, and long-range BVR missiles (>= 25 km) have a wide
        // game alignment and time to correct — one off-axis miss must not lock them into a narrow cone.
        internal static bool ShouldTightenConeOnMiss(bool isHeatSeeker, bool isOverHorizon, float maxRangeMeters, int aaBucket, float maxDistKm, float maxOffBoresightDeg)
        {
            if (isHeatSeeker || isOverHorizon) return false;
            if (aaBucket != 0) return false;
            if (maxRangeMeters >= 25000f) return false;
            return maxDistKm <= 25f && maxOffBoresightDeg > 17f;
        }

        // Learned built-in-ECM trigger window for an incoming radar missile type.
        public void GetEcmTriggerWindow(string missileKey, out float triggerDistM, out float triggerTtiS)
        {
            if (!string.IsNullOrEmpty(missileKey) && _ecmRules.TryGetValue(missileKey, out var r))
            {
                triggerDistM = Mathf.Clamp(r.TriggerDistM, 1800f, 11000f);
                triggerTtiS = Mathf.Clamp(r.TriggerTtiS, 2.2f, 10.0f);
                return;
            }
            triggerDistM = 4200f;
            triggerTtiS = 4.6f;
        }

        public void RecordEcmOutcome(string missileKey, bool evaded, float minDistM)
        {
            if (string.IsNullOrWhiteSpace(missileKey)) return;
            string k = missileKey.Trim();
            if (!_ecmRules.TryGetValue(k, out var r))
            {
                r = new EcmRule { TriggerDistM = 4200f, TriggerTtiS = 4.6f };
                _ecmRules[k] = r;
            }
            if (evaded)
            {
                r.Evades++;
                if (minDistM >= 2200f)
                {
                    r.TriggerDistM = Mathf.Clamp(r.TriggerDistM * 0.94f, 1800f, 11000f);
                    r.TriggerTtiS = Mathf.Clamp(r.TriggerTtiS * 0.94f, 2.2f, 10.0f);
                }
                else if (minDistM < 1400f)
                {
                    r.TriggerDistM = Mathf.Clamp(r.TriggerDistM * 1.14f, 1800f, 11000f);
                    r.TriggerTtiS = Mathf.Clamp(r.TriggerTtiS * 1.14f, 2.2f, 10.0f);
                }
            }
            else
            {
                r.Hits++;
                r.TriggerDistM = Mathf.Clamp(r.TriggerDistM * 1.22f, 1800f, 11000f);
                r.TriggerTtiS = Mathf.Clamp(r.TriggerTtiS * 1.22f, 2.2f, 10.0f);
            }
            _dirty = true;
        }

        // Adaptive bomb release tolerance scale (0.75..1.85): starts conservative (1.0), widens
        // as real hits prove earlier releases still score, tightens back down after misses.
        public float GetBombToleranceScale(string weaponKey, TargetCategory cat, int effectiveLayers)
        {
            if (string.IsNullOrEmpty(weaponKey)) return 1.0f;
            if (!_entries.TryGetValue(MakeKey(weaponKey, cat, effectiveLayers), out var e)) return 1.0f;
            int total = e.Kills + e.Fails;
            if (total < 2) return 1.0f;
            float hitRate = (e.Kills + 1.5f) / (total + 3.0f);
            return Mathf.Clamp(0.55f + hitRate * 1.35f, 0.75f, 1.85f);
        }

        // Bayesian personal weapon effectiveness multiplier (0.70..1.35):
        // Weapons with higher actual kill rate in YOUR hands rise in priority automatically!
        public float GetPreferenceMultiplier(string weaponKey, TargetCategory cat, int effectiveLayers)
        {
            if (string.IsNullOrEmpty(weaponKey)) return 1.0f;
            string key = MakeKey(weaponKey, cat, effectiveLayers);
            if (!_entries.TryGetValue(key, out var e) || (e.Kills + e.Fails) < 2)
                return 1.0f;

            // Bayesian prior: 2 virtual kills, 1 virtual fail (neutral baseline = 0.667)
            float wr = (e.Kills + 2.0f) / (e.Kills + e.Fails + 3.0f);
            float mult = 1.0f + (wr - 0.667f) * 1.05f;
            return Mathf.Clamp(mult, 0.70f, 1.35f);
        }

        // Concise human-readable summary for the Weapon Inspector card in Tab 0!
        public string GetWeaponSummary(string weaponKey, bool ru)
        {
            if (string.IsNullOrEmpty(weaponKey))
                return ru ? "ЛИЧНОЕ ОБУЧЕНИЕ: базовый профиль (калибруется в бою)" : "SELF-LEARNING: baseline profile (calibrates in combat)";

            string prefix = weaponKey + "|";
            int totalK = 0, totalF = 0, rules = 0;
            int maxLearnedSalvo = 0;
            float tightestAngle = 999f;
            float avgRng = 0f;

            foreach (var kv in _entries)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var e = kv.Value;
                rules++;
                totalK += e.Kills;
                totalF += e.Fails;
                if (e.LearnedSalvo > maxLearnedSalvo) maxLearnedSalvo = e.LearnedSalvo;
                float dc = DisplayConeDeg(e);
                if (dc >= 5f && dc < tightestAngle) tightestAngle = dc;
                avgRng += DisplayRangeScale(e);
            }

            if (rules == 0)
                return ru ? "ЛИЧНОЕ ОБУЧЕНИЕ: базовый профиль (калибруется в бою)" : "SELF-LEARNING: baseline profile (calibrates in combat)";

            int total = totalK + totalF;
            int wrPct = total > 0 ? Mathf.RoundToInt(100f * totalK / total) : 0;
            var ic = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(96);
            sb.Append(ru ? "ОБУЧЕНО: " : "LEARNED: ");
            if (maxLearnedSalvo > 0) sb.Append(ru ? $"залп до {maxLearnedSalvo}" : $"salvo up to {maxLearnedSalvo}");
            if (tightestAngle < 90f) sb.Append(ru ? $" · угол <= {tightestAngle:0} deg" : $" · angle <= {tightestAngle:0} deg");
            float meanScale = avgRng / rules;
            if (Mathf.Abs(meanScale - 1.0f) >= 0.03f)
                sb.AppendFormat(ic, ru ? " · дальн. x{0:0.00}" : " · rng x{0:0.00}", meanScale);
            if (total > 0)
                sb.Append(ru ? $" · точн. {wrPct}% ({totalK}/{total})" : $" · WR {wrPct}% ({totalK}/{total})");
            return sb.ToString();
        }

        // Called by WsoFireControl.FireAt whenever WSO fires a guided weapon!
        public void RecordPlayerShot(
            Aircraft ac,
            Unit target,
            WeaponInfo info,
            TargetCategory cat,
            int effectiveLayers,
            float offBoresightDeg,
            float distKm,
            bool isMassOrdnance)
        {
            if (ac == null || target == null || info == null || target is Missile) return;
            string wk = WsoDoctrineStore.WeaponKey(info);
            if (string.IsNullOrEmpty(wk)) return;

            bool isCluster = WsoFireControl.IsClusterCarrier(info);
            AddShotToEpisode(wk, target, cat, effectiveLayers, offBoresightDeg, distKm, isMassOrdnance, info.overHorizon || info.strategic,
                ac.persistentID, false, isCluster, info.laserGuided, info.laserGuided ? WsoFireControl.LaserConeBase(info) : 0f,
                WsoFireControl.IsHeatSeekerWeapon(info), info.targetRequirements.maxRange);
        }

        // Laser-guided rocket misses: attribute to launch angle first, then to range only when
        // the shot was already inside the alignment cone and not a very close-range shot.
        public enum LaserMissAction
        {
            None = 0,
            TightenCone = 1,
            ShrinkRange = 2
        }

        internal static LaserMissAction ClassifyLaserMiss(float maxOffDeg, float baseConeDeg, float maxDistKm)
        {
            // A miss near the edge of the allowed cone (or legacy wider than it) is an angle
            // problem; AGR-18/24 fire at <= 8 deg, so 6.5+ deg is already "near the edge".
            float trigger = baseConeDeg > 5.5f ? Mathf.Max(5.5f, baseConeDeg - 1.5f) : 5f;
            if (baseConeDeg > 5.5f && maxOffDeg >= trigger)
                return LaserMissAction.TightenCone;
            if (maxDistKm < 2.5f)
                return LaserMissAction.None;
            return LaserMissAction.ShrinkRange;
        }

        private ActiveEpisode AddShotToEpisode(
            string wk,
            Unit target,
            TargetCategory cat,
            int effectiveLayers,
            float offBoresightDeg,
            float distKm,
            bool isMassOrdnance,
            bool isOverHorizon,
            PersistentID ownerId,
            bool isAlly,
            bool isClusterOverride = false,
            bool isLaserGuided = false,
            float laserConeBaseDeg = 0f,
            bool isHeatSeeker = false,
            float weaponMaxRangeMeters = 0f)
        {
            float now = Time.time;
            string key = MakeKey(wk, cat, effectiveLayers);

            ActiveEpisode ep = null;
            for (int i = _episodes.Count - 1; i >= 0; i--)
            {
                var cand = _episodes[i];
                if (!cand.Resolved &&
                    cand.OwnerId == ownerId &&
                    cand.TargetId == target.persistentID &&
                    string.Equals(cand.WeaponKey, wk, StringComparison.OrdinalIgnoreCase) &&
                    (now - cand.LastShotSimTime) <= 10f)
                {
                    ep = cand;
                    break;
                }
            }

            if (ep == null)
            {
                bool isCluster = isClusterOverride ||
                                 wk.IndexOf("GBM-500", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 wk.IndexOf("CBO-400", StringComparison.OrdinalIgnoreCase) >= 0;
                ep = new ActiveEpisode
                {
                    ContextKey = key,
                    WeaponKey = wk,
                    OwnerId = ownerId,
                    IsAlly = isAlly,
                    TargetId = target.persistentID,
                    TargetRef = target,
                    TargetName = target.unitName ?? cat.ToString(),
                    TargetLastPos = target.transform.position,
                    Category = cat,
                    AaBucket = GetAaBucket(effectiveLayers),
                    IsMassOrdnance = isMassOrdnance,
                    IsClusterCarrier = isCluster,
                    IsOverHorizon = isOverHorizon,
                    IsLaserGuided = isLaserGuided,
                    LaserConeBaseDeg = laserConeBaseDeg,
                    IsHeatSeeker = isHeatSeeker,
                    WeaponMaxRangeMeters = weaponMaxRangeMeters,
                    StartSimTime = now,
                    LastShotSimTime = now
                };
                _episodes.Add(ep);
                if (isAlly) _allyEpisodeCount++;
            }

            if (isLaserGuided && !ep.IsLaserGuided)
            {
                ep.IsLaserGuided = true;
                ep.LaserConeBaseDeg = laserConeBaseDeg;
            }
            if (isHeatSeeker) ep.IsHeatSeeker = true;
            if (weaponMaxRangeMeters > ep.WeaponMaxRangeMeters) ep.WeaponMaxRangeMeters = weaponMaxRangeMeters;
            ep.ShotsFired++;
            ep.LastShotSimTime = now;
            if (target != null) ep.TargetLastPos = target.transform.position;
            if (offBoresightDeg > ep.MaxOffBoresightDeg) ep.MaxOffBoresightDeg = offBoresightDeg;
            if (distKm > ep.MaxDistKm) ep.MaxDistKm = distKm;
            return ep;
        }

        public void Update(Aircraft localAc, WsoMapOverlay mapOverlay, bool enabled)
        {
            Mission curMission = MissionManager.CurrentMission;
            if (!ReferenceEquals(curMission, _trackedMission))
            {
                _trackedMission = curMission;
                ResetSession();
                _airbaseWasFunctional.Clear();
                _airbaseLastAttacker.Clear();
                _activeNukes.Clear();
                _lastSessionAc = localAc;
            }
            else if (localAc != null && _lastSessionAc != null && !ReferenceEquals(localAc, _lastSessionAc))
            {
                ResetSession();
                _lastSessionAc = localAc;
            }
            else if (localAc != null)
            {
                _lastSessionAc = localAc;
            }
            _localAc = localAc;
            if (enabled && !_subscribed)
            {
                try
                {
                    UnitRegistry.onUnitDisabled += OnUnitDisabled;
                    _subscribed = true;
                }
                catch { }
            }
            else if (!enabled && _subscribed)
            {
                try
                {
                    UnitRegistry.onUnitDisabled -= OnUnitDisabled;
                    _subscribed = false;
                }
                catch { }
            }

            if (!enabled || localAc == null || localAc.IsClientOnly) return;

            PollAirbaseAndNukeEvents();
            SaveIfDirty();

            if (Time.timeScale > 0f && Time.time >= _nextScanSimTime)
            {
                _nextScanSimTime = Time.time + 0.45f;
                AttachSpawnedMissiles(mapOverlay);
                if (_episodes.Count > 0)
                    EvaluateReadyEpisodes();
            }

            if (_dirty && Time.unscaledTime >= _nextSaveUnscaled)
            {
                _nextSaveUnscaled = Time.unscaledTime + 4f;
                SaveIfDirty();
            }
        }

        public void Shutdown()
        {
            if (_subscribed)
            {
                try { UnitRegistry.onUnitDisabled -= OnUnitDisabled; } catch { }
                _subscribed = false;
            }
            SaveIfDirty();
        }

        public void ResetProfile()
        {
            _entries.Clear();
            _ecmRules.Clear();
            _episodes.Clear();
            _missileToEpisode.Clear();
            _pendingMissileFirstSeen.Clear();
            _seenPlayerMissiles.Clear();
            _allyEpisodeCount = 0;
            TotalAdaptations = 0;
            TotalKillsTracked = 0;
            LastAdaptationNote = "";
            _loadFailed = false;
            _saveWarned = false;
            _dirty = true;
            SaveIfDirty();
            SalvoPlugin.Logger.LogInfo("[SALVO] Adaptive learning profile reset.");
        }

        private void AttachSpawnedMissiles(WsoMapOverlay mapOverlay)
        {
            if (_localAc == null || UnitRegistry.allUnits == null) return;
            var all = UnitRegistry.allUnits;
            Vector3 acPos = _localAc.transform.position;
            Vector3 acVel = (_localAc.rb != null && _localAc.rb.linearVelocity.sqrMagnitude > 400f)
                ? _localAc.rb.linearVelocity.normalized
                : _localAc.transform.forward;
            var hq = _localAc.NetworkHQ;

            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!(u is Missile mi) || mi.disabled) continue;
                if (mi.NetworkHQ != hq && (hq == null || !hq.IsTargetBeingTracked(mi))) continue;
                bool isAlly = !(_localAc != null && (mi.owner == _localAc || (!_localAc.persistentID.NotValid && mi.ownerID == _localAc.persistentID)));
                if (isAlly && (hq == null || !(mi.owner is Aircraft) || mi.owner.disabled || mi.NetworkHQ != hq))
                    continue;
                PersistentID mid = mi.persistentID;
                if (_seenPlayerMissiles.Contains(mid)) continue;

                WeaponInfo wi = mi.GetWeaponInfo();
                if (wi == null)
                {
                    if (!_pendingMissileFirstSeen.TryGetValue(mid, out float f0))
                        _pendingMissileFirstSeen[mid] = Time.time;
                    else if (Time.time - f0 > 5f)
                    {
                        _pendingMissileFirstSeen.Remove(mid);
                        _seenPlayerMissiles.Add(mid);
                    }
                    continue;
                }
                string wk = WsoDoctrineStore.WeaponKey(wi);
                if (string.IsNullOrEmpty(wk) || wk.IndexOf("GS25", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _pendingMissileFirstSeen.Remove(mid);
                    _seenPlayerMissiles.Add(mid);
                    continue;
                }

                Unit target = null;
                PersistentID tid = mi.targetID;
                if (!tid.NotValid) UnitRegistry.TryGetUnit(tid, out target);
                if (target == null && MissileTargetField != null)
                {
                    target = MissileTargetField.GetValue(mi) as Unit;
                    if (target != null) tid = target.persistentID;
                }
                if (target == null || target is Missile)
                {
                    if (!_pendingMissileFirstSeen.TryGetValue(mid, out float firstSeen))
                        _pendingMissileFirstSeen[mid] = Time.time;
                    else if (Time.time - firstSeen > 5f)
                    {
                        _pendingMissileFirstSeen.Remove(mid);
                        _seenPlayerMissiles.Add(mid);
                    }
                    continue;
                }

                _pendingMissileFirstSeen.Remove(mid);
                _seenPlayerMissiles.Add(mid);

                PersistentID ownerId = isAlly
                    ? mi.owner.persistentID
                    : (_localAc != null ? _localAc.persistentID : PersistentID.None);

                ActiveEpisode matched = null;
                for (int e = _episodes.Count - 1; e >= 0; e--)
                {
                    var ep = _episodes[e];
                    if (ep.Resolved) continue;
                    if (!(ep.OwnerId == ownerId)) continue;
                    if (!string.Equals(ep.WeaponKey, wk, StringComparison.OrdinalIgnoreCase)) continue;
                    if (ep.TargetId != tid) continue;
                    if (Time.time - ep.LastShotSimTime > 12f) continue;
                    matched = ep;
                    break;
                }

                // ALSO learn from launches we did not plan ourselves: the player teaching the
                // WSO by example, or allied shooters (lightweight, no HUD/log spam for allies).
                if (matched == null)
                {
                    // Ally episode budget: skip creating new ones, but matching above still works.
                    if (isAlly && _allyEpisodeCount >= MaxAllyEpisodes) continue;

                    var cat = WsoDoctrineStore.Classify(target);
                    int layers = 0;
                    if (isAlly)
                    {
                        // Zero raycasts for allies: just count overlapping AA bubbles.
                        layers = CountTargetBubbles(target.transform.position, mapOverlay != null ? mapOverlay.Bubbles : null);
                    }
                    else if (target is GroundVehicle || target is Ship || target is Building)
                    {
                        WsoMapOverlay.EvaluateCorridorThreat(
                            mapOverlay != null ? mapOverlay.Bubbles : null,
                            acPos, target.transform.position, target,
                            out int tgtOv, out int pathL, out _, out _);
                        layers = Mathf.Max(tgtOv, pathL);
                    }

                    Vector3 shooterPos = acPos;
                    Vector3 shooterVel = acVel;
                    if (isAlly)
                    {
                        shooterPos = mi.owner.transform.position;
                        shooterVel = (mi.owner.rb != null && mi.owner.rb.linearVelocity.sqrMagnitude > 400f)
                            ? mi.owner.rb.linearVelocity.normalized
                            : mi.owner.transform.forward;
                    }
                    Vector3 toT = target.transform.position - shooterPos;
                    float distKm = toT.magnitude / 1000f;
                    float offDeg = toT.sqrMagnitude > 1f ? Vector3.Angle(shooterVel, toT) : 0f;
                    matched = AddShotToEpisode(wk, target, cat, layers, offDeg, distKm, wi.glideBomb || wi.bomb, wi.overHorizon || wi.strategic, ownerId, isAlly, false, wi.laserGuided, wi.laserGuided ? WsoFireControl.LaserConeBase(wi) : 0f,
                        WsoFireControl.IsHeatSeekerWeapon(wi), wi.targetRequirements.maxRange);
                }

                matched.AttachedMissiles.Add(mi.persistentID);
                matched.AttachedRefs[mi.persistentID] = mi;
                _missileToEpisode[mi.persistentID] = matched;
            }

            if (_pendingMissileFirstSeen.Count > 32)
            {
                _pruneIds.Clear();
                float now = Time.time;
                foreach (var kv in _pendingMissileFirstSeen)
                {
                    if (now - kv.Value > 5f || !UnitRegistry.TryGetUnit(kv.Key, out var mu) || mu == null || mu.disabled)
                        _pruneIds.Add(kv.Key);
                }
                for (int i = 0; i < _pruneIds.Count; i++)
                    _pendingMissileFirstSeen.Remove(_pruneIds[i]);
            }

            if (_seenPlayerMissiles.Count > 2500)
            {
                _pruneIds.Clear();
                foreach (var pid in _seenPlayerMissiles)
                {
                    if (!UnitRegistry.TryGetUnit(pid, out var mu) || mu == null || mu.disabled)
                        _pruneIds.Add(pid);
                }
                for (int i = 0; i < _pruneIds.Count; i++)
                    _seenPlayerMissiles.Remove(_pruneIds[i]);
            }
        }

        private static bool IsCreditedToOwner(Unit disabledUnit, PersistentID ownerId)
        {
            if (disabledUnit == null || ownerId.NotValid || DamageCreditField == null) return false;
            try
            {
                if (DamageCreditField.GetValue(disabledUnit) is System.Collections.IDictionary dc && dc.Count > 0)
                    return dc.Contains(ownerId);
            }
            catch { }
            return false;
        }

        // Tiny O(K) zero-alloc bubble overlap count for allied episodes (NO raycasts).
        private static int CountTargetBubbles(Vector3 pos, IReadOnlyList<WsoMapOverlay.ThreatBubble> bubbles)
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

        private sealed class NukeStrikeRecord
        {
            public Vector3 Pos;
            public float SummaryAt;
            public float Expires;
            public Unit Owner;
            public PersistentID OwnerId;
            public string WeaponCode;
            public int KillCount;
            public bool ReportedBase;
            public bool SummarySent;
        }

        private struct LastBaseAttacker
        {
            public Unit Attacker;
            public PersistentID AttackerId;
            public string WeaponCode;
            public float Time;
        }

        private struct PlayerDetonation
        {
            public Vector3 Pos;
            public float Time;
            public string WeaponKey;
        }

        private readonly List<PlayerDetonation> _recentPlayerDetonations = new List<PlayerDetonation>(16);
        private readonly List<NukeStrikeRecord> _activeNukes = new List<NukeStrikeRecord>(8);
        private readonly Dictionary<Airbase, bool> _airbaseWasFunctional = new Dictionary<Airbase, bool>();
        private readonly Dictionary<Airbase, LastBaseAttacker> _airbaseLastAttacker = new Dictionary<Airbase, LastBaseAttacker>();
        private float _nextAirbasePoll;

        private static string GetAirbaseDisplayName(Airbase ab)
        {
            if (ab == null) return "AIRBASE";
            try
            {
                var sa = ab.SavedAirbase;
                if (sa != null)
                {
                    if (!string.IsNullOrEmpty(sa.DisplayName)) return sa.DisplayName;
                    if (!string.IsNullOrEmpty(sa.UniqueName)) return sa.UniqueName;
                }
            }
            catch { }
            return !string.IsNullOrEmpty(ab.name) ? ab.name : "AIRBASE";
        }

        private void RecordNearbyBaseAttacker(Vector3 pos, Unit attacker, PersistentID attackerId, string wpnCode)
        {
            if (attacker == null && attackerId.NotValid) return;
            try
            {
                var lookup = FactionRegistry.airbaseLookup;
                if (lookup == null) return;
                foreach (var kv in lookup)
                {
                    var ab = kv.Value;
                    if (ab == null) continue;
                    float rad = ab.GetRadius() + 1800f;
                    if ((ab.transform.position - pos).sqrMagnitude <= rad * rad)
                    {
                        _airbaseLastAttacker[ab] = new LastBaseAttacker
                        {
                            Attacker = attacker,
                            AttackerId = attackerId,
                            WeaponCode = wpnCode ?? "",
                            Time = Time.time
                        };
                    }
                }
            }
            catch { }
        }

        private void PollAirbaseAndNukeEvents()
        {
            if (PilotStats == null) return;
            float now = Time.time;

            // 1. Flush completed nuclear-strike summaries (when no airbase was knocked out).
            for (int i = _activeNukes.Count - 1; i >= 0; i--)
            {
                var nk = _activeNukes[i];
                if (!nk.SummarySent && !nk.ReportedBase && now >= nk.SummaryAt && nk.KillCount >= 2)
                {
                    nk.SummarySent = true;
                    ResolveUnitIdentity(nk.Owner, nk.OwnerId, "NUKE", out string atkName, out Sprite atkIcon);
                    PilotStats.EmitFeedEvent(new WsoPilotStats.KillFeedEvent
                    {
                        Category = TargetCategory.ProductionBuilding,
                        AttackerName = atkName,
                        AttackerIcon = atkIcon,
                        WeaponCode = !string.IsNullOrEmpty(nk.WeaponCode) ? nk.WeaponCode : "NUKE",
                        TargetName = $"[NUKE:{nk.KillCount}]",
                        TargetIcon = WsoProceduralSprites.CatBuilding,
                        IsGun = false,
                        Style = WsoPilotStats.KillFeedStyle.BaseOrNuke
                    });
                }
                if (now >= nk.Expires)
                    _activeNukes.RemoveAt(i);
            }

            // 2. Poll real airbase functional state every 0.5 s.
            if (now < _nextAirbasePoll) return;
            _nextAirbasePoll = now + 0.5f;

            try
            {
                var lookup = FactionRegistry.airbaseLookup;
                if (lookup == null) return;
                foreach (var kv in lookup)
                {
                    var ab = kv.Value;
                    if (ab == null) continue;
                    bool functional = !ab.disabled && ab.GetStatus() > 0.01f;
                    bool wasFunc;
                    if (!_airbaseWasFunctional.TryGetValue(ab, out wasFunc))
                    {
                        _airbaseWasFunctional[ab] = functional;
                        continue;
                    }
                    if (wasFunc && !functional)
                    {
                        _airbaseWasFunctional[ab] = false;
                        string baseName = GetAirbaseDisplayName(ab);
                        Vector3 abPos = ab.transform.position;
                        float abRad = ab.GetRadius() + 1800f;

                        Unit atkUnit = null;
                        PersistentID atkId = default;
                        string wpnCode = "STRIKE";
                        for (int n = 0; n < _activeNukes.Count; n++)
                        {
                            var nk = _activeNukes[n];
                            if ((nk.Pos - abPos).sqrMagnitude <= abRad * abRad)
                            {
                                nk.ReportedBase = true;
                                atkUnit = nk.Owner;
                                atkId = nk.OwnerId;
                                wpnCode = !string.IsNullOrEmpty(nk.WeaponCode) ? nk.WeaponCode : "NUKE";
                                break;
                            }
                        }
                        if (atkUnit == null && atkId.NotValid && _airbaseLastAttacker.TryGetValue(ab, out var last) && now - last.Time <= 25f)
                        {
                            atkUnit = last.Attacker;
                            atkId = last.AttackerId;
                            if (!string.IsNullOrEmpty(last.WeaponCode)) wpnCode = last.WeaponCode;
                        }

                        ResolveUnitIdentity(atkUnit, atkId, "STRIKE", out string atkName, out Sprite atkIcon);
                        PilotStats.EmitFeedEvent(new WsoPilotStats.KillFeedEvent
                        {
                            Category = TargetCategory.ProductionBuilding,
                            AttackerName = atkName,
                            AttackerIcon = atkIcon,
                            WeaponCode = wpnCode,
                            TargetName = $"[BASE:{baseName}]",
                            TargetIcon = WsoProceduralSprites.CatBuilding,
                            IsGun = false,
                            Style = WsoPilotStats.KillFeedStyle.BaseOrNuke
                        });
                    }
                    else if (!wasFunc && functional)
                    {
                        _airbaseWasFunctional[ab] = true;
                    }
                }
            }
            catch { }
        }

        private bool IsInsideActiveNuke(Vector3 pos)
        {
            float now = Time.time;
            bool matched = false;
            for (int i = 0; i < _activeNukes.Count; i++)
            {
                var nk = _activeNukes[i];
                if (now > nk.Expires) continue;
                if ((nk.Pos - pos).sqrMagnitude <= 1800f * 1800f)
                {
                    nk.KillCount++;
                    matched = true;
                }
            }
            return matched;
        }

        private static void ResolveUnitIdentity(Unit unit, PersistentID id, string fallback, out string name, out Sprite icon)
        {
            if (unit == null && !id.NotValid)
                UnitRegistry.TryGetUnit(id, out unit);
            name = fallback;
            icon = null;
            if (unit == null) return;
            if (unit is Aircraft ac && ac.Player != null)
            {
                string disp = ac.Player.GetDisplayName(NuclearOption.Networking.PlayerNameContext.ChatOrLeaderboard);
                if (!string.IsNullOrEmpty(disp)) name = disp;
            }
            if (name == fallback)
            {
                if (unit.definition != null && !string.IsNullOrEmpty(unit.definition.unitName))
                    name = unit.definition.unitName;
                else if (!string.IsNullOrEmpty(unit.unitName))
                    name = unit.unitName;
            }
            icon = ResolveNativeUnitIcon(unit);
        }

        private bool TryMatchRecentPlayerDetonation(Vector3 victimPos, out string weaponKey)
        {
            weaponKey = null;
            float bestDistSq = 260f * 260f;
            float now = Time.time;

            for (int i = _recentPlayerDetonations.Count - 1; i >= 0; i--)
            {
                var d = _recentPlayerDetonations[i];
                if (now - d.Time > 2.5f) continue;
                float dSq = (d.Pos - victimPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    weaponKey = d.WeaponKey;
                }
            }
            if (weaponKey != null) return true;

            // Same-frame fallback in case the victim dies 1 tick before the missile's OnUnitDisabled.
            for (int i = 0; i < _episodes.Count; i++)
            {
                var e = _episodes[i];
                if (e.Resolved || e.IsAlly || string.IsNullOrEmpty(e.WeaponKey)) continue;
                foreach (var kv in e.AttachedRefs)
                {
                    if (kv.Value != null)
                    {
                        float dSq = (kv.Value.transform.position - victimPos).sqrMagnitude;
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            weaponKey = e.WeaponKey;
                        }
                    }
                }
                if ((e.Hits > 0 || e.TargetKilled) && (e.TargetLastPos - victimPos).sqrMagnitude < 220f * 220f && (now - e.StartSimTime) <= 90f)
                {
                    weaponKey = e.WeaponKey;
                }
            }
            return !string.IsNullOrEmpty(weaponKey);
        }

        private bool TryResolveDamageCredits(Unit victim, out Unit bestKiller, out float bestDmg, out float totalDmg, out float localDmg)
        {
            bestKiller = null;
            bestDmg = -1f;
            totalDmg = 0f;
            localDmg = 0f;
            if (victim == null || DamageCreditField == null) return false;
            try
            {
                if (!(DamageCreditField.GetValue(victim) is System.Collections.IDictionary dc) || dc.Count == 0)
                    return false;
                foreach (System.Collections.DictionaryEntry de in dc)
                {
                    if (!(de.Key is PersistentID pid) || pid.NotValid) continue;
                    if (!UnitRegistry.TryGetUnit(pid, out Unit cand) || cand == null) continue;
                    if (victim.NetworkHQ != null && cand.NetworkHQ != null && victim.NetworkHQ == cand.NetworkHQ) continue;
                    float dmg = 0f;
                    try { dmg = Convert.ToSingle(de.Value); } catch { }
                    if (dmg > 0f) totalDmg += dmg;
                    if (_localAc != null && cand == _localAc) localDmg += dmg;
                    if (bestKiller == null || dmg > bestDmg)
                    {
                        bestDmg = dmg;
                        bestKiller = cand;
                    }
                }
            }
            catch { }
            return bestKiller != null;
        }

        private readonly HashSet<PersistentID> _recentKillFeedIds = new HashSet<PersistentID>();

        public void NotifyDirectPlayerKill(Aircraft ownerAc, Unit victim, string weaponCode, bool isGun)
        {
            if (ownerAc == null || victim == null || PilotStats == null) return;
            if (!victim.persistentID.NotValid && !_recentKillFeedIds.Add(victim.persistentID)) return;
            if (_recentKillFeedIds.Count > 64) _recentKillFeedIds.Clear();

            ResolveAttackerInfo(ownerAc, ownerAc.persistentID, out string atkName, out Sprite atkIcon);
            PilotStats.RecordSortieKill(
                ResolveKillCategory(victim),
                weaponCode,
                ResolveKillTargetName(victim, null),
                isGun,
                atkName,
                atkIcon,
                ResolveNativeUnitIcon(victim));
        }

        private static TargetCategory ResolveKillCategory(Unit u)
        {
            if (u == null) return TargetCategory.LogisticsOther;
            if (u is Missile) return TargetCategory.IncomingMissile;
            if (u is Aircraft) return TargetCategory.Aircraft;
            if (u is Ship) return TargetCategory.Ship;
            if (u is Building) return TargetCategory.ProductionBuilding;
            var def = u.definition;
            if (def != null)
            {
                if (def.typeIdentity.radar > 0.25f || def.roleIdentity.antiAir >= 0.55f)
                    return TargetCategory.SamRadarAA;
                if (def.armorTier >= 5f)
                    return TargetCategory.HeavyArmor;
            }
            return TargetCategory.LightArtillery;
        }

        private void OnUnitDisabled(Unit u)
        {
            if (u == null) return;

            bool playerCredited = false;
            try
            {
                if (u is Missile mi)
                {
                    bool interceptedByEnemy = false;
                    string epWeaponKey = null;
                    if (_missileToEpisode.TryGetValue(mi.persistentID, out var ep))
                    {
                        epWeaponKey = ep.WeaponKey;
                        _missileToEpisode.Remove(mi.persistentID);
                        ep.AttachedMissiles.Remove(mi.persistentID);
                        ep.AttachedRefs.Remove(mi.persistentID);

                        if (!ep.Resolved)
                        {
                            bool intercepted = false;
                            if (DamageCreditField != null && DamageCreditField.GetValue(mi) is System.Collections.IDictionary dc && dc.Count > 0)
                            {
                                foreach (System.Collections.DictionaryEntry de in dc)
                                {
                                    if (!(de.Key is PersistentID pid) || pid.NotValid) continue;
                                    if (UnitRegistry.TryGetUnit(pid, out Unit killer) &&
                                        killer != null &&
                                        killer.NetworkHQ != null &&
                                        mi.NetworkHQ != null &&
                                        killer.NetworkHQ != mi.NetworkHQ &&
                                        pid != ep.OwnerId)
                                    {
                                        intercepted = true;
                                        break;
                                    }
                                }
                            }
                            interceptedByEnemy = intercepted;

                            if (intercepted)
                            {
                                ep.Intercepted++;
                            }
                            else
                            {
                                Vector3 tPos = ep.TargetRef != null ? ep.TargetRef.transform.position : ep.TargetLastPos;
                                float endDist = Vector3.Distance(mi.transform.position, tPos);
                                if (ep.TargetKilled || (ep.TargetRef != null && ep.TargetRef.disabled && endDist < 260f))
                                {
                                    ep.TargetKilled = true;
                                    if (ep.Hits < ep.ShotsFired) ep.Hits++;
                                }
                                else if (endDist < 95f && !mi.MissedTarget())
                                {
                                    if (ep.Hits < ep.ShotsFired) ep.Hits++;
                                }
                                else if (!ep.IsClusterCarrier)
                                {
                                    ep.Misses++;
                                }
                            }
                        }
                    }

                    // Record player ordnance detonations so nearby splash kills show the real weapon instead of GUN.
                    if (!interceptedByEnemy && _localAc != null && (mi.owner == _localAc || mi.ownerID == _localAc.persistentID))
                    {
                        WeaponInfo dwi = mi.GetWeaponInfo();
                        string detKey = dwi != null ? (!string.IsNullOrEmpty(dwi.shortName) ? dwi.shortName : dwi.weaponName) : null;
                        if (string.IsNullOrEmpty(detKey)) detKey = epWeaponKey;
                        if (!string.IsNullOrEmpty(detKey))
                        {
                            if (_recentPlayerDetonations.Count >= 16) _recentPlayerDetonations.RemoveAt(0);
                            _recentPlayerDetonations.Add(new PlayerDetonation
                            {
                                Pos = mi.transform.position,
                                Time = Time.time,
                                WeaponKey = detKey
                            });
                        }
                    }

                    // Track nuclear detonations (collapses mass blast kills into 1 base/nuke summary row).
                    if (!interceptedByEnemy && !mi.MissedTarget())
                    {
                        WeaponInfo mwi = mi.GetWeaponInfo();
                        if (mwi != null && mwi.nuclear)
                        {
                            string nCode = !string.IsNullOrEmpty(mwi.shortName) ? mwi.shortName : mwi.weaponName;
                            Vector3 nPos = mi.transform.position;
                            if (_activeNukes.Count >= 8) _activeNukes.RemoveAt(0);
                            _activeNukes.Add(new NukeStrikeRecord
                            {
                                Pos = nPos,
                                SummaryAt = Time.time + 1.4f,
                                Expires = Time.time + 3.5f,
                                Owner = mi.owner,
                                OwnerId = mi.ownerID,
                                WeaponCode = nCode ?? "NUKE"
                            });
                            RecordNearbyBaseAttacker(nPos, mi.owner, mi.ownerID, nCode ?? "NUKE");
                        }
                    }

                    // Report enemy missile kills (AAM intercept, Laser PD, gun, or another human player) to Kill-Feed.
                    bool isEnemyMissile = _localAc != null && mi.NetworkHQ != null && _localAc.NetworkHQ != null && mi.NetworkHQ != _localAc.NetworkHQ;
                    if (isEnemyMissile && PilotStats != null)
                    {
                        for (int i = 0; i < _episodes.Count; i++)
                        {
                            var e = _episodes[i];
                            if (e.Resolved || e.IsAlly || e.TargetId != mi.persistentID) continue;
                            e.TargetKilled = true;
                            if (!e.SortieKillCounted)
                            {
                                e.SortieKillCounted = true;
                                playerCredited = true;
                                if (mi.persistentID.NotValid || _recentKillFeedIds.Add(mi.persistentID))
                                {
                                    if (_recentKillFeedIds.Count > 64) _recentKillFeedIds.Clear();
                                    ResolveAttackerInfo(_localAc, e.OwnerId, out string atkName, out Sprite atkIcon);
                                    PilotStats.RecordSortieKill(TargetCategory.IncomingMissile, e.WeaponKey, ResolveKillTargetName(mi, e.TargetName), false, atkName, atkIcon, ResolveNativeUnitIcon(mi));
                                }
                            }
                            break;
                        }

                        if (!playerCredited && TryResolveDamageCredits(mi, out Unit mBest, out _, out _, out _))
                        {
                            if (_localAc != null && mBest == _localAc)
                            {
                                if (TryMatchRecentPlayerDetonation(mi.transform.position, out string mDetWpn))
                                    NotifyDirectPlayerKill(_localAc, mi, mDetWpn, false);
                                else
                                    NotifyDirectPlayerKill(_localAc, mi, "GUN", true);
                            }
                            else if (mBest is Aircraft mKa && mKa.Player != null && (mi.persistentID.NotValid || _recentKillFeedIds.Add(mi.persistentID)))
                            {
                                if (_recentKillFeedIds.Count > 64) _recentKillFeedIds.Clear();
                                ResolveAttackerInfo(mKa, mKa.persistentID, out string atkName, out Sprite atkIcon);
                                PilotStats.EmitExternalHumanKill(new WsoPilotStats.KillFeedEvent
                                {
                                    Category = TargetCategory.IncomingMissile,
                                    AttackerName = atkName,
                                    AttackerIcon = atkIcon,
                                    WeaponCode = "INT",
                                    TargetName = ResolveKillTargetName(mi, null),
                                    TargetIcon = ResolveNativeUnitIcon(mi),
                                    IsGun = false,
                                    IsSelf = false
                                });
                            }
                        }
                    }
                    return;
                }

                // Did a tracked target (or nearby convoy unit under our cluster bomb) just die?
                Vector3 uPos = u.transform.position;
                bool isHumanVictim = u is Aircraft vicAc && ((_localAc != null && vicAc == _localAc) || vicAc.Player != null);
                bool inNukeBlast = !isHumanVictim && IsInsideActiveNuke(uPos);
                TryResolveDamageCredits(u, out Unit bestKillerUnit, out float bestDmg, out float totalDmg, out float localDmg);
                if (bestKillerUnit != null && u is Building)
                    RecordNearbyBaseAttacker(uPos, bestKillerUnit, bestKillerUnit.persistentID, "");

                _matchIndices.Clear();
                _matchDirect.Clear();
                bool anyDirectMatch = false;
                bool clusterCredited = false;

                for (int i = 0; i < _episodes.Count; i++)
                {
                    var e = _episodes[i];
                    if (e.Resolved) continue;

                    if (e.TargetId == u.persistentID)
                    {
                        bool missileNear = false;
                        foreach (var kv in e.AttachedRefs)
                        {
                            if (kv.Value != null && Vector3.Distance(kv.Value.transform.position, uPos) < 280f)
                            {
                                missileNear = true;
                                break;
                            }
                        }

                        bool direct = missileNear || e.Hits > 0;
                        if (direct) anyDirectMatch = true;
                        _matchIndices.Add(i);
                        _matchDirect.Add(direct);
                    }
                }

                // Cluster-carrier fallback runs only after the direct-match loop and only when no
                // direct match exists, so one kill never double-credits both a direct and cluster episode.
                if (!anyDirectMatch)
                {
                    for (int i = 0; i < _episodes.Count; i++)
                    {
                        var e = _episodes[i];
                        if (e.Resolved) continue;
                        if (e.IsClusterCarrier && IsCreditedToOwner(u, e.OwnerId) && !(u is Missile) && u.NetworkHQ != null)
                        {
                            FactionHQ ownerHq = _localAc != null ? _localAc.NetworkHQ : null;
                            if (ownerHq == null && !e.OwnerId.NotValid && UnitRegistry.TryGetUnit(e.OwnerId, out Unit epOwner) && epOwner != null)
                                ownerHq = epOwner.NetworkHQ;
                            if (ownerHq != null && u.NetworkHQ != ownerHq && !clusterCredited && Vector3.Distance(e.TargetLastPos, uPos) < 380f)
                            {
                                // Cluster carrier (GBM-500LR / CBO-400) submunitions killed an enemy inside the drop zone!
                                // ONE kill = ONE episode (same rule as the direct match above).
                                clusterCredited = true;
                                e.TargetKilled = true;
                                if (e.Hits < e.ShotsFired) e.Hits++;
                                if (!e.SortieKillCounted)
                                {
                                    e.SortieKillCounted = true;
                                    if (!e.IsAlly)
                                    {
                                        playerCredited = true;
                                        if (!u.persistentID.NotValid) _recentKillFeedIds.Add(u.persistentID);
                                        ResolveAttackerInfo(_localAc, e.OwnerId, out string atkName, out Sprite atkIcon);
                                        PilotStats?.RecordSortieKill(e.Category, e.WeaponKey, ResolveKillTargetName(u, e.TargetName), false, atkName, atkIcon, ResolveNativeUnitIcon(u), inNukeBlast);
                                    }
                                }
                            }
                        }
                    }
                }

                if (_matchIndices.Count > 0)
                {
                    if (anyDirectMatch)
                    {
                        // ONE kill = ONE episode: credit the primary (most missiles still attached),
                        // discard the rest neutrally. Crediting every episode inflated kills, win
                        // rates, sortie kills and career kills for a single destroyed unit.
                        int primary = -1;
                        for (int m = 0; m < _matchIndices.Count; m++)
                        {
                            if (!_matchDirect[m]) continue;
                            if (primary < 0 || _episodes[_matchIndices[m]].AttachedMissiles.Count > _episodes[_matchIndices[primary]].AttachedMissiles.Count)
                                primary = m;
                        }
                        for (int m = 0; m < _matchIndices.Count; m++)
                        {
                            var matchedEp = _episodes[_matchIndices[m]];
                            if (m == primary)
                            {
                                matchedEp.TargetKilled = true;
                                if (!matchedEp.SortieKillCounted)
                                {
                                    matchedEp.SortieKillCounted = true;
                                    if (!matchedEp.IsAlly)
                                    {
                                        playerCredited = true;
                                        if (!u.persistentID.NotValid) _recentKillFeedIds.Add(u.persistentID);
                                        ResolveAttackerInfo(_localAc, matchedEp.OwnerId, out string atkName, out Sprite atkIcon);
                                        PilotStats?.RecordSortieKill(matchedEp.Category, matchedEp.WeaponKey, ResolveKillTargetName(u, matchedEp.TargetName), false, atkName, atkIcon, ResolveNativeUnitIcon(u), inNukeBlast);
                                    }
                                }
                            }
                            else matchedEp.KilledByAlly = true;
                        }
                    }
                    else if (!clusterCredited && _matchIndices.Count == 1 && IsCreditedToOwner(u, _episodes[_matchIndices[0]].OwnerId))
                    {
                        var matchedEp = _episodes[_matchIndices[0]];
                        matchedEp.TargetKilled = true;
                        if (!matchedEp.SortieKillCounted)
                        {
                            matchedEp.SortieKillCounted = true;
                            if (!matchedEp.IsAlly)
                            {
                                playerCredited = true;
                                if (!u.persistentID.NotValid) _recentKillFeedIds.Add(u.persistentID);
                                ResolveAttackerInfo(_localAc, matchedEp.OwnerId, out string atkName, out Sprite atkIcon);
                                PilotStats?.RecordSortieKill(matchedEp.Category, matchedEp.WeaponKey, ResolveKillTargetName(u, matchedEp.TargetName), false, atkName, atkIcon, ResolveNativeUnitIcon(u), inNukeBlast);
                            }
                        }
                    }
                    else
                    {
                        for (int m = 0; m < _matchIndices.Count; m++)
                            _episodes[_matchIndices[m]].KilledByAlly = true;
                    }
                }

                // Case A: YOU or an MP human player was shot down (even by a bot / SAM).
                if (isHumanVictim && PilotStats != null && (u.persistentID.NotValid || _recentKillFeedIds.Add(u.persistentID)))
                {
                    if (_recentKillFeedIds.Count > 64) _recentKillFeedIds.Clear();
                    ResolveUnitIdentity(bestKillerUnit, default, "ENEMY", out string kName, out Sprite kIcon);
                    PilotStats.EmitFeedEvent(new WsoPilotStats.KillFeedEvent
                    {
                        Category = TargetCategory.Aircraft,
                        AttackerName = kName,
                        AttackerIcon = kIcon != null ? kIcon : WsoProceduralSprites.IconAlert,
                        WeaponCode = "DOWN",
                        TargetName = ResolveKillTargetName(u, null),
                        TargetIcon = ResolveNativeUnitIcon(u),
                        IsGun = false,
                        Style = WsoPilotStats.KillFeedStyle.PlayerKilled
                    });
                }
                // Case B: True human killer (ONLY when the top-damage killer itself is a human player, never an AI bot).
                else if (!playerCredited && !inNukeBlast && PilotStats != null && bestKillerUnit is Aircraft killerAc &&
                         ((_localAc != null && killerAc == _localAc) || killerAc.Player != null))
                {
                    if (_localAc != null && killerAc == _localAc)
                    {
                        if (TryMatchRecentPlayerDetonation(uPos, out string detWpn))
                        {
                            NotifyDirectPlayerKill(_localAc, u, detWpn, false);
                        }
                        else
                        {
                            float distToLocal = Vector3.Distance(_localAc.transform.position, uPos);
                            if (distToLocal <= 4500f)
                                NotifyDirectPlayerKill(_localAc, u, "GUN", true);
                            else
                                NotifyDirectPlayerKill(_localAc, u, "ORD", false);
                        }
                    }
                    else if (killerAc.Player != null && (u.persistentID.NotValid || _recentKillFeedIds.Add(u.persistentID)))
                    {
                        if (_recentKillFeedIds.Count > 64) _recentKillFeedIds.Clear();
                        ResolveAttackerInfo(killerAc, killerAc.persistentID, out string atkName, out Sprite atkIcon);
                        PilotStats.EmitExternalHumanKill(new WsoPilotStats.KillFeedEvent
                        {
                            Category = ResolveKillCategory(u),
                            AttackerName = atkName,
                            AttackerIcon = atkIcon,
                            WeaponCode = "KILL",
                            TargetName = ResolveKillTargetName(u, null),
                            TargetIcon = ResolveNativeUnitIcon(u),
                            IsGun = false
                        });
                    }
                }
                // Case C: David-vs-Goliath bot-vs-bot upset (low-value unit kills high-value capital/apex target).
                else if (!playerCredited && !inNukeBlast && PilotStats != null && !(u is Building) &&
                         bestKillerUnit != null && bestKillerUnit.definition != null && u.definition != null &&
                         u.definition.value >= 90f && bestKillerUnit.definition.value > 0f &&
                         bestKillerUnit.definition.value <= 30f && u.definition.value >= bestKillerUnit.definition.value * 3.5f &&
                         (u.persistentID.NotValid || _recentKillFeedIds.Add(u.persistentID)))
                {
                    if (_recentKillFeedIds.Count > 64) _recentKillFeedIds.Clear();
                    ResolveUnitIdentity(bestKillerUnit, default, "UNIT", out string kName, out Sprite kIcon);
                    PilotStats.EmitFeedEvent(new WsoPilotStats.KillFeedEvent
                    {
                        Category = ResolveKillCategory(u),
                        AttackerName = kName,
                        AttackerIcon = kIcon,
                        WeaponCode = "UPSET",
                        TargetName = ResolveKillTargetName(u, null),
                        TargetIcon = ResolveNativeUnitIcon(u),
                        IsGun = false,
                        Style = WsoPilotStats.KillFeedStyle.EpicUpset
                    });
                }
                // Case D: Player assist on an allied bot kill (never credited as GUN, never increments kills or streak).
                else if (!playerCredited && !inNukeBlast && PilotStats != null && bestKillerUnit != null &&
                         _localAc != null && localDmg > 0f && (totalDmg <= 0f || localDmg / totalDmg >= 0.10f) &&
                         (u.persistentID.NotValid || _recentKillFeedIds.Add(u.persistentID)))
                {
                    if (_recentKillFeedIds.Count > 64) _recentKillFeedIds.Clear();
                    ResolveUnitIdentity(bestKillerUnit, default, "ALLY", out string botName, out Sprite botIcon);
                    PilotStats.EmitFeedEvent(new WsoPilotStats.KillFeedEvent
                    {
                        Category = ResolveKillCategory(u),
                        AttackerName = botName,
                        AttackerIcon = botIcon,
                        WeaponCode = "ASSIST",
                        TargetName = ResolveKillTargetName(u, null),
                        TargetIcon = ResolveNativeUnitIcon(u),
                        IsGun = false,
                        Style = WsoPilotStats.KillFeedStyle.Assist
                    });
                }
            }
            catch { }
        }

        private static Sprite ResolveNativeUnitIcon(Unit u)
        {
            if (u == null || u.definition == null) return null;
            return u.definition.mapIcon != null ? u.definition.mapIcon
                : (u.definition.hostileIcon != null ? u.definition.hostileIcon : u.definition.friendlyIcon);
        }

        private static void ResolveAttackerInfo(Aircraft localAc, PersistentID ownerId, out string name, out Sprite icon)
        {
            Unit owner = localAc;
            if (owner == null && !ownerId.NotValid && UnitRegistry.TryGetUnit(ownerId, out Unit u))
                owner = u;

            name = "SALVO+";
            icon = null;
            if (owner == null) return;

            if (owner is Aircraft oa && oa.Player != null)
            {
                string disp = oa.Player.GetDisplayName(NuclearOption.Networking.PlayerNameContext.ChatOrLeaderboard);
                if (!string.IsNullOrEmpty(disp)) name = disp;
            }
            if (name == "SALVO+")
            {
                if (owner.definition != null && !string.IsNullOrEmpty(owner.definition.unitName))
                    name = owner.definition.unitName;
                else if (!string.IsNullOrEmpty(owner.unitName))
                    name = owner.unitName;
            }

            if (owner.definition != null)
            {
                icon = owner.definition.mapIcon != null ? owner.definition.mapIcon
                    : (owner.definition.friendlyIcon != null ? owner.definition.friendlyIcon : owner.definition.hostileIcon);
            }
        }

        private static string ResolveKillTargetName(Unit u, string fallbackName)
        {
            if (u is Aircraft vicAc && vicAc.Player != null)
            {
                string disp = vicAc.Player.GetDisplayName(NuclearOption.Networking.PlayerNameContext.ChatOrLeaderboard);
                if (!string.IsNullOrEmpty(disp)) return disp;
            }
            if (!string.IsNullOrEmpty(fallbackName))
                return fallbackName;
            if (u != null && !string.IsNullOrEmpty(u.unitName))
                return u.unitName;
            return "";
        }

        private void DetachEpisodeMissiles(ActiveEpisode ep)
        {
            if (ep == null || ep.AttachedMissiles.Count == 0) return;
            foreach (var mid in ep.AttachedMissiles)
            {
                if (_missileToEpisode.TryGetValue(mid, out var mapped) && mapped == ep)
                    _missileToEpisode.Remove(mid);
            }
            ep.AttachedMissiles.Clear();
            ep.AttachedRefs.Clear();
        }

        private void EvaluateReadyEpisodes()
        {
            float now = Time.time;
            for (int i = _episodes.Count - 1; i >= 0; i--)
            {
                var ep = _episodes[i];
                if (ep.Resolved)
                {
                    DetachEpisodeMissiles(ep);
                    if (ep.IsAlly) _allyEpisodeCount = Mathf.Max(0, _allyEpisodeCount - 1);
                    _episodes.RemoveAt(i);
                    continue;
                }

                if (ep.TargetRef != null && !ep.TargetRef.disabled)
                    ep.TargetLastPos = ep.TargetRef.transform.position;

                // Discard cleanly if an ally killed the target before our salvo arrived
                if (ep.KilledByAlly && !ep.TargetKilled)
                {
                    ep.Resolved = true;
                    DetachEpisodeMissiles(ep);
                    if (ep.IsAlly) _allyEpisodeCount = Mathf.Max(0, _allyEpisodeCount - 1);
                    _episodes.RemoveAt(i);
                    continue;
                }

                // Discard unhit player laser shots if our aircraft died mid-flight (broken lase isn't a miss).
                if (!ep.IsAlly && ep.IsLaserGuided && ep.Hits == 0 && !ep.TargetKilled &&
                    (_localAc == null || _localAc.disabled))
                {
                    ep.Resolved = true;
                    DetachEpisodeMissiles(ep);
                    _episodes.RemoveAt(i);
                    continue;
                }

                bool hasLiveAttached = false;
                if (ep.AttachedMissiles.Count > 0)
                {
                    _pruneIds.Clear();
                    foreach (var mid in ep.AttachedMissiles)
                    {
                        if (ep.AttachedRefs.TryGetValue(mid, out var mr) && mr != null && !mr.disabled)
                            hasLiveAttached = true;
                        else
                            _pruneIds.Add(mid);
                    }
                    for (int p = 0; p < _pruneIds.Count; p++)
                    {
                        var deadId = _pruneIds[p];
                        ep.AttachedMissiles.Remove(deadId);
                        ep.AttachedRefs.Remove(deadId);
                        if (_missileToEpisode.TryGetValue(deadId, out var mapped) && mapped == ep)
                            _missileToEpisode.Remove(deadId);
                    }
                }

                float age = now - ep.LastShotSimTime;
                bool allDone = (ep.Intercepted + ep.Hits + ep.Misses >= ep.ShotsFired) && ep.AttachedMissiles.Count == 0;
                float clusterGrace = ep.IsClusterCarrier ? 16f : 3.5f;
                // A long-range shot (100 km at ~300 m/s = 333 s) must not be resolved as a
                // failure while its missiles are still flying.
                float hardTimeout = hasLiveAttached ? 420f : 85f;

                if ((ep.TargetKilled && !ep.IsClusterCarrier && age >= 2.5f) ||
                    (allDone && age >= clusterGrace) ||
                    age >= hardTimeout)
                {
                    ResolveEpisode(ep);
                    ep.Resolved = true;
                    DetachEpisodeMissiles(ep);
                    if (ep.IsAlly) _allyEpisodeCount = Mathf.Max(0, _allyEpisodeCount - 1);
                    _episodes.RemoveAt(i);
                }
            }
        }

        private void ResolveEpisode(ActiveEpisode ep)
        {
            if (ep.ShotsFired <= 0) return;

            // HUD/PilotStats stay strictly player-only; allied episodes only feed _entries.
            if (!ep.IsAlly)
                PilotStats?.RecordEpisodeOutcome(ep.WeaponKey, ep.ShotsFired, ep.Hits, ep.Intercepted, ep.Misses, ep.TargetKilled);

            if (!_entries.TryGetValue(ep.ContextKey, out var entry))
            {
                entry = new LearnedEntry();
                _entries[ep.ContextKey] = entry;
            }
            // Runtime-only hints for honest UI display (not persisted).
            if (ep.IsHeatSeeker) entry.IsHeatSeeker = true;
            if (ep.WeaponMaxRangeMeters > entry.WeaponMaxRangeMeters) entry.WeaponMaxRangeMeters = ep.WeaponMaxRangeMeters;

            int minFloor = WsoDoctrineStore.GetDefaultMinSalvoByKey(ep.WeaponKey);
            int maxCap = WsoDoctrineStore.SalvoHardCap;
            if (entry.LearnedSalvo > 0 && entry.LearnedSalvo < minFloor)
                entry.LearnedSalvo = minFloor;

            if (ep.TargetKilled)
            {
                entry.Kills++;
                entry.CleanKillStreak++;
                if (!ep.IsAlly)
                {
                    TotalKillsTracked++;
                    if (!ep.SortieKillCounted)
                    {
                        ep.SortieKillCounted = true;
                        if (ep.TargetRef == null || ep.TargetRef.persistentID.NotValid || _recentKillFeedIds.Add(ep.TargetRef.persistentID))
                        {
                            ResolveAttackerInfo(_localAc, ep.OwnerId, out string atkName, out Sprite atkIcon);
                            PilotStats?.RecordSortieKill(ep.Category, ep.WeaponKey, ResolveKillTargetName(ep.TargetRef, ep.TargetName), false, atkName, atkIcon, ResolveNativeUnitIcon(ep.TargetRef));
                        }
                    }

                    string tgtName = !string.IsNullOrEmpty(ep.TargetName) ? ep.TargetName : ep.Category.ToString();
                    WsoUiEvents.Push(CalloutKind.Splash, "SPLASH", "ЦЕЛЬ УНИЧТ.", tgtName, tgtName);
                }

                if (entry.LearnedSalvo <= 0)
                    entry.LearnedSalvo = Mathf.Clamp(ep.ShotsFired, minFloor, maxCap);

                // Decay inflated LastFailedSalvo floor after sustained clean kills so high salvos can recover.
                entry.LastFailedSalvo = DecayFailedSalvoFloor(entry.LastFailedSalvo, entry.LearnedSalvo, entry.CleanKillStreak, ep.Intercepted);

                // Anti-oscillation salvo trim:
                // - Normally probe down by -1 after 2 clean kills.
                // - If (ShotsFired - 1) previously FAILED to AA interception, require 6 clean kills before re-testing it!
                // - On surplusLeft, require 2 clean kills (or 6 if LastFailedSalvo > 0).
                int candidateTrim = Mathf.Max(minFloor, ep.ShotsFired - 1);
                int requiredStreak = (entry.LastFailedSalvo > 0 && candidateTrim <= entry.LastFailedSalvo) ? 6 : 2;
                int surplusReqStreak = entry.LastFailedSalvo == 0 ? 2 : 6;
                bool surplusLeft = ep.AttachedMissiles.Count >= 1 && ep.ShotsFired >= 3 && candidateTrim > entry.LastFailedSalvo && entry.CleanKillStreak >= surplusReqStreak;

                if (ep.ShotsFired > minFloor && ((ep.Intercepted == 0 && entry.CleanKillStreak >= requiredStreak) || surplusLeft))
                {
                    if (!ep.IsAlly && candidateTrim < entry.LearnedSalvo)
                    {
                        entry.LearnedSalvo = candidateTrim;
                        entry.CleanKillStreak = 0;
                        if (!ep.IsAlly)
                        {
                            TotalAdaptations++;
                            LastAdaptationNote = $"{ep.WeaponKey} > {ep.Category}: -1 => {candidateTrim}";
                            LogLiveDecision($"ADAPT {ep.WeaponKey} > {ep.Category}: -1 -> {candidateTrim}x");
                            SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] {ep.ContextKey}: clean kill ({ep.ShotsFired}) -> trimmed salvo to {candidateTrim}");
                        }
                    }
                }

                // Gently relax previously tightened angle/range after sustained clean kills (prevents permanent fluke lock-in).
                // Ally kills never relax the player's own cone/range (same rule as tightening).
                int relaxStreak = ep.IsLaserGuided ? 2 : 4;
                if (!ep.IsAlly && entry.CleanKillStreak >= relaxStreak)
                {
                    float angleCap = (ep.IsLaserGuided && ep.LaserConeBaseDeg > 0.5f) ? ep.LaserConeBaseDeg : 34f;
                    if (entry.LearnedMaxAngleDeg >= 5f && ep.MaxOffBoresightDeg >= entry.LearnedMaxAngleDeg - 4f)
                    {
                        entry.LearnedMaxAngleDeg = Mathf.Min(angleCap, entry.LearnedMaxAngleDeg + 1.5f);
                        if (entry.LearnedMaxAngleDeg >= angleCap - 0.5f) entry.LearnedMaxAngleDeg = 0f;
                    }
                    if (entry.RangeScale < 1.00f && ep.Intercepted == 0)
                    {
                        entry.RangeScale = Mathf.Clamp(entry.RangeScale * 1.05f, 0.58f, 1.00f);
                    }
                }

                // A clean kill never shrinks range: gently recover a previously tightened scale.
                if (ep.Intercepted == 0 && entry.RangeScale < 1.0f)
                {
                    entry.RangeScale = Mathf.Clamp(entry.RangeScale * 1.04f, 0.58f, 1.05f);
                }
                _dirty = true;
                return;
            }

            // Target SURVIVED! Attribute exact root cause: AA interception vs bad launch angle vs stretched range!
            entry.Fails++;
            entry.CleanKillStreak = 0;

            if (ep.Intercepted > 0)
            {
                // Real AA saturation failure: only escalate when ShotsFired >= LearnedSalvo.
                if (ep.ShotsFired > entry.LastFailedSalvo)
                    entry.LastFailedSalvo = Mathf.Min(ep.ShotsFired, WsoDoctrineStore.SalvoHardCap);
                if (ep.ShotsFired >= Mathf.Max(1, entry.LearnedSalvo))
                {
                    int bump = (ep.ShotsFired <= 2) ? 2 : 1;
                    int next = Mathf.Clamp(ep.ShotsFired + bump, minFloor, maxCap);
                    if (!ep.IsAlly && next != entry.LearnedSalvo)
                    {
                        entry.LearnedSalvo = next;
                        TotalAdaptations++;
                        LastAdaptationNote = $"{ep.WeaponKey} > {ep.Category}: AA -> {next}";
                        LogLiveDecision($"ADAPT {ep.WeaponKey} > {ep.Category}: AA int -> {next}x");
                        SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] {ep.ContextKey}: {ep.Intercepted}/{ep.ShotsFired} intercepted -> salvo raised to {next} (floor={entry.LastFailedSalvo})");
                    }
                }
                // AA intercepts escalate salvo size, never shrink launch range.
                _dirty = true;
                return;
            }

            // Heat-seeking missiles vs aircraft: misses are dominated by flares/countermeasures,
            // not by launch envelope. Never shrink range or tighten the cone for them; the
            // staggered one-at-a-time salvo in fire control handles the follow-up shot.
            if (ep.IsHeatSeeker && ep.Category == TargetCategory.Aircraft)
            {
                _dirty = true;
                return;
            }

            // Laser-guided rockets: attribute misses to launch angle first, never to "range"
            // when the shot was already inside the 8 deg alignment cone at close range.
            if (ep.IsLaserGuided && ep.Misses > 0 && ep.Hits == 0)
            {
                // Allied AI shots measure off-boresight from their velocity vector; never let them
                // shrink the player's own launch cone or range envelope.
                if (ep.IsAlly) return;
                float baseCone = ep.LaserConeBaseDeg > 0.5f ? ep.LaserConeBaseDeg : 8f;
                LaserMissAction lma = ClassifyLaserMiss(ep.MaxOffBoresightDeg, baseCone, ep.MaxDistKm);
                if (lma == LaserMissAction.TightenCone)
                {
                    // Gentle step: never below base-1.5 (AGR: 6.5 deg floor) so nose jitter cannot
                    // lock the player into a permanent ALIGN state; 2 clean kills relax it back.
                    float floor = Mathf.Max(6f, baseCone - 1.5f);
                    float cur = entry.LearnedMaxAngleDeg >= 5f ? Mathf.Min(entry.LearnedMaxAngleDeg, baseCone) : baseCone;
                    float tighter = Mathf.Max(floor, Mathf.Min(cur - 1f, ep.MaxOffBoresightDeg - 1f));
                    if (tighter < cur - 0.01f)
                    {
                        entry.LearnedMaxAngleDeg = tighter;
                        TotalAdaptations++;
                        LastAdaptationNote = $"{ep.WeaponKey}: angle <= {tighter:0} deg";
                        LogLiveDecision($"ADAPT {ep.WeaponKey}: cone <= {tighter:0} deg");
                        SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] {ep.ContextKey}: laser missed at {ep.MaxOffBoresightDeg:0} deg (base {baseCone:0} deg) -> tightened launch cone to {tighter:0} deg");
                        _dirty = true;
                    }
                    return;
                }
                if (lma == LaserMissAction.None)
                {
                    string md = ep.MaxDistKm.ToString("0.0", CultureInfo.InvariantCulture);
                    SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] {ep.ContextKey}: laser in-cone miss @ {md}km (off {ep.MaxOffBoresightDeg:0} deg) -> no range shrink");
                    return;
                }
                // ShrinkRange: fall through to the standard range-envelope shrink below.
            }

            // Only tighten MaxAngleDeg when AaBucket == 0 so defended AA sites always fall through to salvo/range escalation!
            // Ally shots never teach the player's own cone (same rule as the laser branch).
            if (!ep.IsAlly && ep.Misses > 0 && ShouldTightenConeOnMiss(ep.IsHeatSeeker, ep.IsOverHorizon, ep.WeaponMaxRangeMeters, ep.AaBucket, ep.MaxDistKm, ep.MaxOffBoresightDeg))
            {
                float tighter = Mathf.Clamp(ep.MaxOffBoresightDeg - 6f, 12f, 32f);
                bool tightenedNow = entry.LearnedMaxAngleDeg <= 0f || tighter < entry.LearnedMaxAngleDeg;
                if (tightenedNow)
                {
                    entry.LearnedMaxAngleDeg = tighter;
                    if (!ep.IsAlly)
                    {
                        TotalAdaptations++;
                        LastAdaptationNote = $"{ep.WeaponKey}: angle <= {tighter:0} deg";
                        LogLiveDecision($"ADAPT {ep.WeaponKey}: cone <= {tighter:0} deg");
                        SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] {ep.ContextKey}: missed at {ep.MaxOffBoresightDeg:0} deg -> tightened launch cone to {tighter:0} deg");
                    }
                    _dirty = true;
                    return;
                }
            }

            if (!ep.IsAlly && ep.AaBucket >= 1 && entry.Fails >= 2 && (ep.Misses > 0 || ep.Hits == 0))
            {
                // Repeated survival in multi-layer AA even without explicit damageCredit -> escalate salvo!
                if (ep.ShotsFired > entry.LastFailedSalvo) entry.LastFailedSalvo = Mathf.Min(ep.ShotsFired, WsoDoctrineStore.SalvoHardCap);
                if (ep.ShotsFired >= Mathf.Max(1, entry.LearnedSalvo))
                {
                    int bump = (ep.ShotsFired <= 2) ? 2 : 1;
                    int next = Mathf.Clamp(ep.ShotsFired + bump, minFloor, maxCap);
                    if (next != entry.LearnedSalvo)
                    {
                        entry.LearnedSalvo = next;
                        if (!ep.IsAlly)
                        {
                            TotalAdaptations++;
                            LastAdaptationNote = $"{ep.WeaponKey} > {ep.Category}: salvo -> {next}";
                            LogLiveDecision($"ADAPT {ep.WeaponKey} > {ep.Category}: -> {next}x");
                            SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] {ep.ContextKey}: repeated fail in AA={ep.AaBucket} -> salvo raised to {next}");
                        }
                        _dirty = true;
                        return;
                    }
                }
            }

            if (ep.Misses > 0 && ep.Hits == 0)
            {
                // Ally shots never shrink the player's own range envelope.
                if (ep.IsAlly) return;
                // Missed at tight angle with 0 interceptions -> pull range envelope closer (fast max->optimal convergence),
                // but never below the weapon-class floor (long-range missiles keep standoff reach).
                float rangeFloor = RangeScaleFloor(ep.IsHeatSeeker, ep.WeaponMaxRangeMeters);
                float nextScale = Mathf.Clamp(entry.RangeScale * 0.85f, rangeFloor, 1.05f);
                if (Mathf.Abs(nextScale - entry.RangeScale) > 0.005f)
                {
                    entry.RangeScale = nextScale;
                    if (!ep.IsAlly)
                    {
                        TotalAdaptations++;
                        string scaleStr = nextScale.ToString("0.00", CultureInfo.InvariantCulture);
                        string maxDistStr = ep.MaxDistKm.ToString("0.0", CultureInfo.InvariantCulture);
                        LastAdaptationNote = $"{ep.WeaponKey}: rng x{scaleStr}";
                        LogLiveDecision($"ADAPT {ep.WeaponKey}: range x{scaleStr}");
                        SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] {ep.ContextKey}: missed @ {maxDistStr}km -> range scale {scaleStr}");
                    }
                    _dirty = true;
                }
            }
        }

        private static int GetCategoryMaxSalvo(TargetCategory cat, bool isMassOrdnance)
        {
            if (cat == TargetCategory.LogisticsOther) return 2;
            if (cat == TargetCategory.LightArtillery || cat == TargetCategory.HeavyArmor) return 4;
            if (cat == TargetCategory.SamRadarAA || cat == TargetCategory.Ship) return 6;
            return isMassOrdnance ? 8 : 6;
        }

        private void Load()
        {
            try
            {
                // Prefer the last good backup when the main profile is missing or empty
                // (SaveIfDirty writes .bak on every atomic replace).
                string loadPath = _profilePath;
                if ((!File.Exists(loadPath) || new FileInfo(loadPath).Length == 0) && File.Exists(_profilePath + ".bak"))
                {
                    loadPath = _profilePath + ".bak";
                    _loadedFromBackup = true;
                    SalvoPlugin.Logger.LogWarning($"[SALVO][Adaptive] Main profile missing/empty, restoring from backup '{loadPath}'");
                }
                if (!File.Exists(loadPath)) return;
                var ic = CultureInfo.InvariantCulture;
                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string[] lines = File.ReadAllLines(loadPath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;

                    // ECM window rules: ecm:<missileKey>=<dist>;<tti>;<evades>;<hits>
                    if (line.StartsWith("ecm:", StringComparison.OrdinalIgnoreCase))
                    {
                        int eeq = line.IndexOf('=');
                        if (eeq > 4)
                        {
                            string ekey = line.Substring(4, eeq - 4).Trim();
                            string[] ep = line.Substring(eeq + 1).Split(';');
                            if (ekey.Length > 0 && ep.Length >= 4 &&
                                float.TryParse(ep[0], NumberStyles.Float, ic, out float ed) &&
                                float.TryParse(ep[1], NumberStyles.Float, ic, out float et) &&
                                !float.IsNaN(ed) && !float.IsInfinity(ed) &&
                                !float.IsNaN(et) && !float.IsInfinity(et))
                            {
                                var er = new EcmRule
                                {
                                    TriggerDistM = Mathf.Clamp(ed, 3200f, 18000f),
                                    TriggerTtiS = Mathf.Clamp(et, 3.5f, 16f)
                                };
                                int.TryParse(ep[2], NumberStyles.Integer, ic, out er.Evades);
                                int.TryParse(ep[3], NumberStyles.Integer, ic, out er.Hits);
                                er.Evades = Mathf.Max(0, er.Evades);
                                er.Hits = Mathf.Max(0, er.Hits);
                                _ecmRules[ekey] = er;
                            }
                        }
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    int p1 = key.IndexOf('|');
                    int p2 = p1 > 0 ? key.IndexOf('|', p1 + 1) : -1;
                    if (p1 <= 0 || p2 <= p1 + 1 || p2 >= key.Length - 1) continue;
                    string[] parts = line.Substring(eq + 1).Split(';');
                    if (parts.Length < 6) continue;

                    var e = new LearnedEntry();
                    int.TryParse(parts[0], NumberStyles.Integer, ic, out e.LearnedSalvo);
                    e.LearnedSalvo = Mathf.Clamp(e.LearnedSalvo, 0, WsoDoctrineStore.SalvoHardCap);
                    if (!float.TryParse(parts[1], NumberStyles.Float, ic, out e.LearnedMaxAngleDeg) ||
                        float.IsNaN(e.LearnedMaxAngleDeg) || float.IsInfinity(e.LearnedMaxAngleDeg) || e.LearnedMaxAngleDeg <= 0f)
                        e.LearnedMaxAngleDeg = 0f;
                    else
                        e.LearnedMaxAngleDeg = Mathf.Clamp(e.LearnedMaxAngleDeg, 5f, 34f);
                    if (!float.TryParse(parts[2], NumberStyles.Float, ic, out e.RangeScale) ||
                        float.IsNaN(e.RangeScale) || float.IsInfinity(e.RangeScale) || e.RangeScale <= 0f)
                        e.RangeScale = 1.0f;
                    else
                        e.RangeScale = Mathf.Clamp(e.RangeScale, 0.58f, 1.05f);
                    int.TryParse(parts[3], NumberStyles.Integer, ic, out e.Kills);
                    int.TryParse(parts[4], NumberStyles.Integer, ic, out e.Fails);
                    int.TryParse(parts[5], NumberStyles.Integer, ic, out e.CleanKillStreak);
                    if (parts.Length >= 7) int.TryParse(parts[6], NumberStyles.Integer, ic, out e.LastFailedSalvo);
                    e.Kills = Mathf.Max(0, e.Kills);
                    e.Fails = Mathf.Max(0, e.Fails);
                    e.CleanKillStreak = Mathf.Max(0, e.CleanKillStreak);
                    e.LastFailedSalvo = Mathf.Clamp(e.LastFailedSalvo, 0, WsoDoctrineStore.SalvoHardCap);
                    // Heal profiles poisoned by the old kill-shrinks-range bug, in memory only
                    // (salvo_adaptive_profile.txt itself is never deleted or wiped).
                    if (e.Fails == 0 && e.Kills >= 1 && e.RangeScale < 1.0f) e.RangeScale = 1.0f;
                    _entries[key] = e;
                    // Duplicate keys in the file must not double the totals (last write wins).
                    if (!seenKeys.Add(key)) continue;
                    TotalKillsTracked += e.Kills;
                    if (e.LearnedSalvo > 0 || e.LearnedMaxAngleDeg >= 5f || Mathf.Abs(e.RangeScale - 1.0f) >= 0.02f)
                        TotalAdaptations++;
                }
                if (_entries.Count > 0)
                    SalvoPlugin.Logger.LogInfo($"[SALVO][Adaptive] Loaded {_entries.Count} learned combat rules from {_profilePath}");
            }
            catch (Exception ex)
            {
                _loadFailed = true;
                SalvoPlugin.Logger.LogWarning($"[SALVO][Adaptive] Failed to load profile '{_profilePath}': {ex.Message} (saving disabled to protect existing data)");
            }
        }

        private void SaveIfDirty()
        {
            if (!_dirty || _loadFailed) return;
            string tmp = _profilePath + ".tmp";
            string bak = _profilePath + ".bak";
            try
            {
                var ic = CultureInfo.InvariantCulture;
                var sb = new StringBuilder(1024);
                sb.AppendLine("# SALVO Personal Adaptive Combat Profile (Weapon|TargetCat|AaBucket=salvo;maxAngleDeg;rangeScale;kills;fails;streak;lastFailSalvo)");
                // Deterministic file: sort keys so the saved profile is identical for identical data.
                _saveKeys.Clear();
                foreach (var kv in _entries) _saveKeys.Add(kv.Key);
                _saveKeys.Sort(StringComparer.Ordinal);
                for (int ki = 0; ki < _saveKeys.Count; ki++)
                {
                    var e = _entries[_saveKeys[ki]];
                    sb.AppendFormat(ic, "{0}={1};{2:0.0};{3:0.00};{4};{5};{6};{7}\n",
                        _saveKeys[ki], e.LearnedSalvo, e.LearnedMaxAngleDeg, e.RangeScale, e.Kills, e.Fails, e.CleanKillStreak, e.LastFailedSalvo);
                }
                foreach (var kv in _ecmRules)
                {
                    var r = kv.Value;
                    sb.AppendFormat(ic, "ecm:{0}={1:0};{2:0.0};{3};{4}\n",
                        kv.Key, r.TriggerDistM, r.TriggerTtiS, r.Evades, r.Hits);
                }
                string dir = Path.GetDirectoryName(_profilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (_loadedFromBackup)
                {
                    // We restored from .bak: the empty main file must not become the new backup.
                    try { if (File.Exists(_profilePath) && new FileInfo(_profilePath).Length == 0) File.Delete(_profilePath); } catch { }
                    _loadedFromBackup = false;
                }
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(_profilePath)) File.Replace(tmp, _profilePath, bak);
                else File.Move(tmp, _profilePath);
                LastSaveTimeLocal = System.DateTime.Now;
                _dirty = false;
                _saveWarned = false; // a later failure must warn again
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                if (!_saveWarned)
                {
                    _saveWarned = true;
                    SalvoPlugin.Logger.LogWarning($"[SALVO][Adaptive] Failed to save profile '{_profilePath}': {ex.Message}");
                }
            }
        }
    }
}
