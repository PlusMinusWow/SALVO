using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using BepInEx.Bootstrap;
using NuclearOption.SavedMission;
using UnityEngine;

namespace SALVO
{
    // 100% Native, Event-Driven, TimeScale-Immune Global Combat Telemetry Recorder (v2.5.0).
    // - Saves outside game folder (Documents/SALVO/combat_telemetry.csv) so data is never lost!
    // - Automatically audits loaded BepInEx plugins: allows visual/UI/control mods & weapon packs (e.g. ARX),
    //   but auto-pauses recording if gameplay-cheat mods (infinite ammo, godmode, speedhack, etc.) are present!
    // - Zero O(N^2) scans: caches PD units every 2.5s; uses simulation Time.time (immune to Time Warp).
    public sealed class WsoTelemetry
    {
        private static readonly FieldInfo MissileTargetField =
            typeof(Missile).GetField("target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo DamageCreditField =
            typeof(Unit).GetField("damageCredit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private sealed class TrackedShot
        {
            public PersistentID MissileId;
            public Missile MissileRef;
            public PersistentID OwnerId;
            public PersistentID TargetId;
            public Unit TargetRef;
            public float LaunchSimTime;
            public string Weapon;
            public string Launcher;
            public string LauncherFaction;
            public string TargetName;
            public string TargetCat;
            public float TargetVal;
            public float TargetArmor;
            public float DistKm;
            public float LaunchAlt;
            public float TargetAlt;
            public float LaunchSpd;
            public float TargetSpd;
            public float AspectDot;
            public int PdNearby;
            public float NezKm;
            public float KinMaxKm;
            public float Rcs;
            public bool IsPlayer;
            public string LaunchModProfile;
            public bool TargetKilled;
            public bool Finalized;
        }

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private const long MaxCsvBytes = 32L * 1024L * 1024L;
        private const string CsvHeader =
            "mod_profile,sim_time,weapon,launcher,faction,target,target_cat,target_val,target_armor,dist_km,launch_alt,target_alt,launch_spd,target_spd,aspect_dot,pd_nearby,nez_km,kin_max_km,rcs,is_player,flight_sec,outcome,interceptor,end_x,end_z";

        private readonly string _csvPath;
        private readonly Dictionary<PersistentID, TrackedShot> _active = new Dictionary<PersistentID, TrackedShot>(128);
        private readonly HashSet<PersistentID> _seenMissiles = new HashSet<PersistentID>();
        private readonly List<Unit> _cachedPdUnits = new List<Unit>(32);
        private readonly List<string> _writeBuffer = new List<string>(64);
        private readonly List<PersistentID> _pruneBuf = new List<PersistentID>(32);

        private bool _subscribed;
        private bool _forceAllow;
        private bool _flushWarned;
        private bool _dropWarned;
        private Aircraft _lastLocalAc;
        private bool _lastBlockedByCheat;
        private string _lastBlockedModName = "";
        private string _baseModProfile = "VANILLA";
        private bool _missionMoreAi;
        private Mission _auditedMission;
        private Mission _stockMission;
        private float _nextMissionCheckUnscaled;
        private float _nextModAuditUnscaled;
        private float _nextScanSimTime;
        private float _nextPdCacheSimTime;
        private float _nextFlushUnscaled;

        public bool ForceAllow
        {
            get => _forceAllow;
            set
            {
                if (_forceAllow == value) return;
                _forceAllow = value;
                UpdateEffectiveModProfile();
            }
        }
        public bool BlockedByCheatMod { get; private set; }
        public string BlockedModName { get; private set; } = "";
        public int DetectedOtherModsCount { get; private set; }
        public string DetectedOtherModSample { get; private set; } = "";
        public bool HasOtherGameplayMods => DetectedOtherModsCount > 0;
        public bool BlockedByMissionSettings { get; private set; }
        public string MissionBlockReason { get; private set; } = "";
        public bool IsPaused => !ForceAllow && (BlockedByCheatMod || BlockedByMissionSettings);
        public string PauseReason => BlockedByCheatMod ? BlockedModName : MissionBlockReason;
        public string ModProfile { get; private set; } = "VANILLA";

        private void UpdateEffectiveModProfile()
        {
            if (ForceAllow && (BlockedByCheatMod || BlockedByMissionSettings))
                ModProfile = "FORCED";
            else if (BlockedByCheatMod)
                ModProfile = "CHEAT_BLOCKED";
            else if (BlockedByMissionSettings)
                ModProfile = "NON_VANILLA";
            else
                ModProfile = _missionMoreAi ? (_baseModProfile + "_AI") : _baseModProfile;
        }

        public void ForceReauditMods()
        {
            _nextModAuditUnscaled = 0f;
            AuditLoadedMods(true);
            UpdateEffectiveModProfile();
        }

        public string FormatPublicModNotice(bool ru)
        {
            if (DetectedOtherModsCount <= 0) return "";
            return ru
                ? $"Найдены другие моды ({DetectedOtherModsCount}) - статистика и ИИ могут отличаться"
                : $"Other mods detected ({DetectedOtherModsCount}) - stats & AI may vary";
        }

        public int TotalLogged { get; private set; }
        public int TotalDropped { get; private set; }
        public int TotalKills { get; private set; }
        public int TotalHits { get; private set; }
        public int TotalIntercepted { get; private set; }
        public int TotalMissed { get; private set; }
        public string CsvPath => _csvPath;

        public WsoTelemetry()
        {
            string dir = SalvoPlugin.GetModDataDir();
            _csvPath = Path.Combine(dir, "combat_telemetry.csv");
        }

        private static System.Collections.IDictionary GetDamageCredit(Unit u)
        {
            if (u == null || DamageCreditField == null) return null;
            return DamageCreditField.GetValue(u) as System.Collections.IDictionary;
        }

        private static bool IsCheatPluginActuallyActive(BepInEx.PluginInfo p)
        {
            if (p == null || p.Instance == null) return false;
            try
            {
                // Harmony patches applied in Awake() stay active even if the MonoBehaviour disables itself.
                var cfg = p.Instance.Config;
                if (cfg != null)
                {
                    int featureBoolCount = 0;
                    bool anyFeatureBoolTrue = false;
                    bool hasNonBoolGameplayEntry = false;
                    foreach (var kv in cfg)
                    {
                        var entry = kv.Value;
                        if (entry == null) continue;
                        string sec = (kv.Key.Section ?? "").ToLowerInvariant();
                        string key = (kv.Key.Key ?? "").ToLowerInvariant();
                        if (sec.Contains("debug") || sec.Contains("ui") || sec.Contains("hud") ||
                            sec.Contains("display") || sec.Contains("log") ||
                            key.Contains("verbose") || key.Contains("debug") ||
                            key.StartsWith("show", StringComparison.Ordinal) || key.Contains("log"))
                            continue;

                        if (entry.SettingType != typeof(bool))
                        {
                            // Threshold/refill/timer keys only parameterize feature bools (e.g. Infinite Ammo).
                            if (sec.Contains("timer") || key.Contains("threshold") || key.Contains("refill") || key.Contains("delay") || key.Contains("timer"))
                                continue;

                            if (!IsGameplayNumericKey(sec, key))
                                continue;

                            // Multipliers/scales/counters can alter gameplay even if bools are false.
                            // Ignore disabled/sentinel values (int <= 0 such as -1; float/double < 0 or ~1.0).
                            if (entry.SettingType == typeof(int))
                            {
                                try
                                {
                                    int iv = Convert.ToInt32(entry.BoxedValue, CultureInfo.InvariantCulture);
                                    if (iv > 0) hasNonBoolGameplayEntry = true;
                                }
                                catch { hasNonBoolGameplayEntry = true; }
                            }
                            else if (entry.SettingType == typeof(float) || entry.SettingType == typeof(double))
                            {
                                try
                                {
                                    double dv = Convert.ToDouble(entry.BoxedValue, CultureInfo.InvariantCulture);
                                    bool isZeroModifier = dv == 0.0 && (key.Contains("mult") || key.Contains("scale") || key.Contains("damage") || key.Contains("reload") || key.Contains("recoil") || key.Contains("cost"));
                                    if (double.IsNaN(dv) || double.IsInfinity(dv) || isZeroModifier || (dv > 0.0 && Math.Abs(dv - 1.0) >= 0.001))
                                        hasNonBoolGameplayEntry = true;
                                }
                                catch { hasNonBoolGameplayEntry = true; }
                            }
                            continue;
                        }

                        bool val = entry.BoxedValue is bool b && b;
                        if (((sec == "general" && (key == "enabled" || key == "active")) || key == "masterenable") && !val)
                            return false;

                        featureBoolCount++;
                        if (val) anyFeatureBoolTrue = true;
                    }
                    // Fail closed when numeric gameplay modifiers exist; only mark inactive when ALL gameplay bools are false and no modifiers exist.
                    if (featureBoolCount > 0 && !anyFeatureBoolTrue && !hasNonBoolGameplayEntry)
                        return false;
                }
            }
            catch
            {
                // Fail closed on unexpected config access error.
            }
            return true;
        }

        private static bool IsGameplayNumericKey(string sec, string key)
        {
            if (key.Contains("mult") || key.Contains("damage") || key.Contains("reload") ||
                key.Contains("recoil") || key.Contains("cost") || key.Contains("income") ||
                key.Contains("ammo") || key.Contains("speed") || key.Contains("range") ||
                key.Contains("health") || key.Contains("armor") || key.Contains("hp"))
                return true;

            if (key.Contains("scale"))
            {
                bool isVisualScale = key.Contains("ui") || key.Contains("window") || key.Contains("font") ||
                                     sec.Contains("ui") || sec.Contains("window") || sec.Contains("font");
                return !isVisualScale;
            }
            return false;
        }

        private void AuditLoadedMods(bool force = false)
        {
            float now = Time.unscaledTime;
            if (!force && now < _nextModAuditUnscaled) return;
            _nextModAuditUnscaled = now + 3.0f;

            bool prevBlocked = _lastBlockedByCheat;
            string prevName = _lastBlockedModName;

            BlockedByCheatMod = false;
            BlockedModName = "";
            DetectedOtherModsCount = 0;
            DetectedOtherModSample = "";
            bool hasWeaponPack = false;

            try
            {
                foreach (var kv in Chainloader.PluginInfos)
                {
                    var p = kv.Value;
                    if (p == null || p.Metadata == null) continue;
                    string id = (p.Metadata.GUID + " " + p.Metadata.Name).ToLowerInvariant();

                    // Self-exclusion first so SALVO never blocks itself (even if a future name matches a cheat token).
                    if (id.Contains("salvo"))
                        continue;

                    // Cheat / sandbox / economy-breaking mods contaminate combat telemetry -> auto-pause only if actually enabled!
                    // Checked BEFORE the visual/HUD/UI whitelist so a cheat mod named e.g. "InfiniteAmmoUI" cannot slip through via EndsWith("ui").
                    if (id.Contains("infinite") || id.Contains("unlimited") || id.Contains("godmode") ||
                        id.Contains("cheat") || id.Contains("invincib") || id.Contains("nodamage") ||
                        id.Contains("trainer") || id.Contains("immortal") || id.Contains("oneshot") ||
                        id.Contains("ammo") || id.Contains("rearm") || id.Contains("money") ||
                        id.Contains("cash") || id.Contains("economy") || id.Contains("budget") ||
                        id.Contains("cost") || id.Contains("sandbox") || id.Contains("unlock") ||
                        id.Contains("freeplane") || id.Contains("superweapon"))
                    {
                        if (!IsCheatPluginActuallyActive(p))
                            continue;

                        if (!BlockedByCheatMod)
                        {
                            BlockedByCheatMod = true;
                            BlockedModName = p.Metadata.Name;
                        }
                        continue;
                    }

                    // Safe known visual/HUD/utility/control/QoL mods (never alter missile physics or economy)
                    if (id.Contains("configurationmanager") || id.Contains("configcursor") ||
                        id.Contains("mouseaim") || id.Contains("thirdpersonhud") || id.Contains("airspawn") ||
                        id.Contains("timewarp") || id.Contains("tacview") || id.Contains("camera") ||
                        id.Contains("hud") ||
                        id.Contains("uimod") || id.EndsWith("ui", StringComparison.Ordinal) ||
                        id.Contains(".ui.") || id.Contains(" ui") ||
                        id.Contains("_ui") || id.Contains("-ui") ||
                        id.Contains("killweapons") ||
                        id.Contains("nosmr") || id.Contains("blueprinter") || id.Contains("cargoassist") ||
                        id.Contains("rwr") || id.Contains("loadout") || id.Contains("tracker") ||
                        id.Contains("trails") || id.Contains("rita") || id.Contains("rvws") ||
                        id.Contains("shortfinal") || id.Contains("superradar"))
                        continue;

                    // Weapon / Aircraft packs are valid and tagged separately for ML
                    if (id.Contains("weapon") || id.Contains("arx") || id.Contains("aryx") ||
                        id.Contains("ordnance"))
                    {
                        hasWeaponPack = true;
                        continue;
                    }

                    // Unknown non-whitelisted, non-cheat plugin: record for public HUD/analytics transparency
                    DetectedOtherModsCount++;
                    if (string.IsNullOrEmpty(DetectedOtherModSample))
                        DetectedOtherModSample = p.Metadata.Name ?? p.Metadata.GUID ?? "";
                }
            }
            catch { }

            _baseModProfile = hasWeaponPack ? "WEAPON_PACK" : "VANILLA";
            UpdateEffectiveModProfile();

            if (BlockedByCheatMod != prevBlocked || !string.Equals(BlockedModName, prevName, StringComparison.Ordinal))
            {
                _lastBlockedByCheat = BlockedByCheatMod;
                _lastBlockedModName = BlockedModName;
                if (BlockedByCheatMod)
                    SalvoPlugin.Logger?.LogWarning($"[SALVO] Telemetry auto-paused: active gameplay-altering mod detected ({BlockedModName}).");
                else if (prevBlocked)
                    SalvoPlugin.Logger?.LogInfo($"[SALVO] Telemetry resumed: mod '{prevName}' is inactive.");
            }
        }

        // Strict Vanilla Mission Gate (v2.7.0):
        // - Re-evaluates cleanly on every mission load (returning to menu & resetting to vanilla resumes recording!).
        // - Loads the original unmodified built-in mission via MissionSaveLoad.TryLoad and diffs settings/factions.
        // - Blocks any modified economy, starting rank, warheads, reserves, skill multipliers, supplies, or custom missions.
        // - Explicitly ALLOWS higher AI aircraft counts (AIAircraftLimit / per-player AI scaling) and weather/time changes!
        private void AuditMissionSettings(Aircraft localAc)
        {
            Mission cur = null;
            try { cur = MissionManager.CurrentMission; } catch { }

            if (cur == null || ReferenceEquals(cur, Mission.NullMission) || string.IsNullOrWhiteSpace(cur.Name))
            {
                if (_auditedMission != null)
                {
                    _auditedMission = null;
                    _stockMission = null;
                    _missionMoreAi = false;
                    BlockedByMissionSettings = false;
                    MissionBlockReason = "";
                    UpdateEffectiveModProfile();
                    _active.Clear();
                    _seenMissiles.Clear();
                    Flush();
                }
                return;
            }

            if (!ReferenceEquals(cur, _auditedMission))
            {
                _auditedMission = cur;
                _stockMission = null;
                _missionMoreAi = false;
                BlockedByMissionSettings = false;
                MissionBlockReason = "";
                AuditLoadedMods(true);
                UpdateEffectiveModProfile();
                _active.Clear();
                _seenMissiles.Clear();

                try
                {
                    if (!cur.LoadKey.HasValue)
                    {
                        BlockMission("CUSTOM MISSION");
                        return;
                    }

                    MissionKey key = cur.LoadKey.Value;
                    bool isBuiltIn = Equals(key.Group, MissionGroup.BuiltIn) ||
                                     Equals(key.Group, MissionGroup.Default) ||
                                     Equals(key.Group, MissionGroup.Tutorial);
                    if (!isBuiltIn)
                    {
                        BlockMission("CUSTOM/WORKSHOP MISSION");
                        return;
                    }

                    if (!MissionSaveLoad.TryLoad(key, out Mission stock, out _) || stock == null)
                    {
                        BlockMission("NON-STOCK MISSION");
                        return;
                    }

                    _stockMission = stock;

                    // 1. Compare MissionSettings (rank, escalation, respawn, player mode)
                    var cs = cur.missionSettings;
                    var ss = stock.missionSettings;
                    if (cs != null && ss != null)
                    {
                        if (cs.playerStartingRank != ss.playerStartingRank) { BlockMission("Starting Rank"); return; }
                        if (Mathf.Abs(cs.rankMultiplier - ss.rankMultiplier) > 0.01f) { BlockMission("Rank Mult"); return; }
                        if (Mathf.Abs(cs.successfulSortieBonus - ss.successfulSortieBonus) > 0.01f) { BlockMission("Sortie Bonus"); return; }
                        if (Mathf.Abs(cs.nuclearEscalationThreshold - ss.nuclearEscalationThreshold) > 0.5f) { BlockMission("Nuke Threshold"); return; }
                        if (Mathf.Abs(cs.strategicEscalationThreshold - ss.strategicEscalationThreshold) > 0.5f) { BlockMission("Strat Threshold"); return; }
                        if (cs.minRankTacticalWarhead != ss.minRankTacticalWarhead) { BlockMission("Tac Nuke Rank"); return; }
                        if (cs.minRankStrategicWarhead != ss.minRankStrategicWarhead) { BlockMission("Strat Nuke Rank"); return; }
                        if (cs.allowRespawn != ss.allowRespawn) { BlockMission("Respawn"); return; }
                        if (cs.playerMode != ss.playerMode) { BlockMission("Player Mode"); return; }
                    }

                    // 2. Compare Faction economy, warheads, reserves, skills, supplies (AI count increases ALLOWED!)
                    bool moreAi = false;
                    if (cur.factions != null && stock.factions != null)
                    {
                        if (cur.factions.Count != stock.factions.Count) { BlockMission("Factions"); return; }
                        for (int i = 0; i < cur.factions.Count; i++)
                        {
                            var cf = cur.factions[i];
                            if (cf == null) continue;
                            MissionFaction sf = null;
                            for (int j = 0; j < stock.factions.Count; j++)
                            {
                                if (stock.factions[j] != null && string.Equals(stock.factions[j].factionName, cf.factionName, StringComparison.OrdinalIgnoreCase))
                                {
                                    sf = stock.factions[j];
                                    break;
                                }
                            }
                            if (sf == null) { BlockMission("Faction List"); return; }

                            if (Mathf.Abs(cf.startingBalance - sf.startingBalance) > 0.5f) { BlockMission("Starting Funds"); return; }
                            if (Mathf.Abs(cf.regularIncome - sf.regularIncome) > 0.1f) { BlockMission("Income"); return; }
                            if (Mathf.Abs(cf.playerJoinAllowance - sf.playerJoinAllowance) > 0.5f) { BlockMission("Join Allowance"); return; }
                            if (Mathf.Abs(cf.playerTaxRate - sf.playerTaxRate) > 0.01f) { BlockMission("Tax Rate"); return; }
                            if (Mathf.Abs(cf.excessFundsDistributePercent - sf.excessFundsDistributePercent) > 0.01f) { BlockMission("Excess Funds"); return; }
                            if (Mathf.Abs(cf.killReward - sf.killReward) > 0.01f) { BlockMission("Kill Reward"); return; }
                            if (Mathf.Abs(cf.airSkillMultiplier - sf.airSkillMultiplier) > 0.01f) { BlockMission("AI Air Skill"); return; }
                            if (Mathf.Abs(cf.surfaceSkillMultiplier - sf.surfaceSkillMultiplier) > 0.01f) { BlockMission("AI Ground Skill"); return; }
                            if (cf.startingWarheads != sf.startingWarheads) { BlockMission("Warheads"); return; }
                            if (cf.reserveWarheads != sf.reserveWarheads) { BlockMission("Reserve Warheads"); return; }
                            if (cf.reserveAirframes != sf.reserveAirframes) { BlockMission("Reserve Airframes"); return; }
                            if (cf.extraReservesPerPlayer != sf.extraReservesPerPlayer) { BlockMission("Extra Reserves"); return; }
                            if (cf.reserveVehicles != sf.reserveVehicles) { BlockMission("Reserve Vehicles"); return; }
                            if (cf.ignoreCargoSupply != sf.ignoreCargoSupply) { BlockMission("Cargo Supply"); return; }
                            if (cf.preventJoin != sf.preventJoin || cf.preventDonation != sf.preventDonation) { BlockMission("Faction Rules"); return; }
                            int cSup = cf.supplies != null ? cf.supplies.Count : 0;
                            int sSup = sf.supplies != null ? sf.supplies.Count : 0;
                            if (cSup != sSup) { BlockMission("Supplies"); return; }

                            if (cf.AIAircraftLimit != sf.AIAircraftLimit ||
                                Mathf.Abs(cf.reduceAIPerFriendlyPlayer - sf.reduceAIPerFriendlyPlayer) > 0.01f ||
                                Mathf.Abs(cf.addAIPerEnemyPlayer - sf.addAIPerEnemyPlayer) > 0.01f)
                            {
                                moreAi = true;
                            }
                        }
                    }

                    _missionMoreAi = moreAi;
                    UpdateEffectiveModProfile();
                    string stateLabel = IsPaused ? $"paused ({PauseReason})" : "recording active";
                    SalvoPlugin.Logger?.LogInfo($"[SALVO] Telemetry VERIFIED vanilla mission '{cur.Name}' [{ModProfile}] - {stateLabel}.");
                }
                catch (Exception ex)
                {
                    BlockMission("Audit Error");
                    SalvoPlugin.Logger?.LogWarning($"[SALVO] Telemetry mission audit failed: {ex.Message}");
                }
                return;
            }

            // Runtime sanity check against FactionHQ in case a script/trainer alters economy mid-mission
            if (!BlockedByMissionSettings && _stockMission != null && _stockMission.factions != null && localAc != null && localAc.NetworkHQ != null && localAc.NetworkHQ.faction != null)
            {
                var hq = localAc.NetworkHQ;
                string fn = hq.faction.factionName;
                for (int j = 0; j < _stockMission.factions.Count; j++)
                {
                    var sf = _stockMission.factions[j];
                    if (sf == null || !string.Equals(sf.factionName, fn, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Mathf.Abs(hq.killReward - sf.killReward) > 0.02f ||
                        Mathf.Abs(hq.playerJoinAllowance - sf.playerJoinAllowance) > 1.0f ||
                        Mathf.Abs(hq.regularIncome - sf.regularIncome) > 0.2f ||
                        Mathf.Abs(hq.airSkillMultiplier - sf.airSkillMultiplier) > 0.02f ||
                        Mathf.Abs(hq.surfaceSkillMultiplier - sf.surfaceSkillMultiplier) > 0.02f ||
                        hq.ignoreCargoSupply != sf.ignoreCargoSupply)
                    {
                        BlockMission("Runtime Economy/HQ");
                    }
                    break;
                }
            }
        }

        private void BlockMission(string reason)
        {
            BlockedByMissionSettings = true;
            MissionBlockReason = reason;
            UpdateEffectiveModProfile();
            if (!ForceAllow)
                SalvoPlugin.Logger?.LogWarning($"[SALVO] Telemetry auto-paused: non-vanilla mission setting ({reason}).");
        }

        public void SetEnabled(bool enabled)
        {
            AuditLoadedMods();
            if (!enabled)
            {
                _active.Clear();
                _lastLocalAc = null;
            }
            bool shouldRun = enabled && !IsPaused && _auditedMission != null;

            if (shouldRun && !_subscribed)
            {
                try
                {
                    UnitRegistry.onUnitDisabled += OnUnitDisabled;
                    _subscribed = true;
                }
                catch { }
            }
            else if (!shouldRun && _subscribed)
            {
                try
                {
                    UnitRegistry.onUnitDisabled -= OnUnitDisabled;
                    _subscribed = false;
                }
                catch { }
                Flush();
            }
        }

        public void Shutdown()
        {
            SetEnabled(false);
            Flush();
        }

        public void Update(Aircraft localAc, bool enabled)
        {
            if (Time.unscaledTime >= _nextMissionCheckUnscaled)
            {
                _nextMissionCheckUnscaled = Time.unscaledTime + 1.5f;
                AuditMissionSettings(localAc);
            }

            SetEnabled(enabled);
            _lastLocalAc = localAc;
            if (!enabled || IsPaused || _auditedMission == null) return;
            // MP client: missile state is not authoritative here - never record ghost data.
            if (localAc != null && localAc.IsClientOnly) return;

            if (Time.timeScale > 0f && Time.time >= _nextScanSimTime)
            {
                _nextScanSimTime = Time.time + 0.55f;
                if (Time.time >= _nextPdCacheSimTime)
                {
                    _nextPdCacheSimTime = Time.time + 2.5f;
                    RefreshPdCache();
                }
                ScanNewMissiles(localAc);
                PruneStaleShots();
            }

            if (_writeBuffer.Count > 0 && Time.unscaledTime >= _nextFlushUnscaled)
            {
                _nextFlushUnscaled = Time.unscaledTime + 8.0f;
                Flush();
            }
        }

        private void RefreshPdCache()
        {
            _cachedPdUnits.Clear();
            var all = UnitRegistry.allUnits;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (u != null && !u.disabled && WsoDoctrineStore.HasPointDefense(u))
                    _cachedPdUnits.Add(u);
            }
        }

        private void ScanNewMissiles(Aircraft localAc)
        {
            var all = UnitRegistry.allUnits;
            if (all == null) return;
            if (localAc != null && localAc.IsClientOnly) return;

            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!(u is Missile mi) || mi.disabled) continue;
                if (_seenMissiles.Contains(mi.persistentID)) continue;

                try
                {
                    WeaponInfo info = mi.GetWeaponInfo();
                    if (info == null) continue;
                    // Mark seen only once weapon info is ready, so a missile scanned before init is retried next tick.
                    _seenMissiles.Add(mi.persistentID);

                    Unit owner = mi.owner;
                    Unit target = null;
                    if (!mi.targetID.NotValid)
                        UnitRegistry.TryGetUnit(mi.targetID, out target);
                    if (target == null && MissileTargetField != null)
                        target = MissileTargetField.GetValue(mi) as Unit;

                    Vector3 mPos = mi.transform.position;
                    Vector3 lPos = owner != null ? owner.transform.position : mPos;
                    float distM = target != null ? Vector3.Distance(lPos, target.transform.position) : 0f;
                    float launchSpd = owner != null && owner.rb != null ? owner.rb.linearVelocity.magnitude : (mi.rb != null ? mi.rb.linearVelocity.magnitude : 0f);
                    float targetSpd = target != null && target.rb != null ? target.rb.linearVelocity.magnitude : 0f;
                    float launchAlt = owner != null ? owner.radarAlt : mi.radarAlt;
                    float targetAlt = target != null ? target.radarAlt : 0f;

                    float aspectDot = 0f;
                    if (target != null && target.rb != null && targetSpd > 2f && distM > 10f)
                    {
                        Vector3 toLauncher = (lPos - target.transform.position) / distM;
                        aspectDot = Vector3.Dot(target.rb.linearVelocity / targetSpd, toLauncher);
                    }

                    float kinMaxKm = info.targetRequirements.maxRange / 1000f;
                    float nezKm = 0f;
                    if (target != null && distM > 10f)
                    {
                        try
                        {
                            float relSpd = 0f;
                            if (target.rb != null)
                            {
                                // Same verified CalcRange contract as fire control: targetRelativeSpeed
                                // is the target's own closing speed along LOS, never minus shooter speed.
                                Vector3 dir = (target.transform.position - lPos) / distM;
                                relSpd = Mathf.Max(0f, Vector3.Dot(target.rb.linearVelocity, dir));
                            }
                            float kin = mi.CalcRange(launchSpd, launchAlt, targetAlt, distM, relSpd, out float nez);
                            if (kin > 100f && !float.IsNaN(kin) && !float.IsInfinity(kin)) kinMaxKm = kin / 1000f;
                            if (nez > 100f && !float.IsNaN(nez) && !float.IsInfinity(nez)) nezKm = nez / 1000f;
                        }
                        catch { }
                    }

                    // Fast O(K) lookup over cached PD units only (~15 items instead of 400 allUnits!)
                    int pdNearby = 0;
                    if (target != null && target.NetworkHQ != null && (target is GroundVehicle || target is Ship || target is Building))
                    {
                        Vector3 tp = target.transform.position;
                        for (int j = 0; j < _cachedPdUnits.Count; j++)
                        {
                            var other = _cachedPdUnits[j];
                            if (other == null || other.disabled || other.NetworkHQ != target.NetworkHQ) continue;

                            // Real intercept envelope of that PD unit (no fixed 2.8 km guess).
                            float pdRange = 0f;
                            if (other.weaponStations != null)
                            {
                                for (int w = 0; w < other.weaponStations.Count; w++)
                                {
                                    var pws = other.weaponStations[w];
                                    if (pws == null || pws.WeaponInfo == null || pws.Ammo <= 0) continue;
                                    var pinfo = pws.WeaponInfo;
                                    if (pinfo.effectiveness.antiAir <= 0.2f && pinfo.effectiveness.antiMissile <= 0.05f) continue;
                                    if (pinfo.targetRequirements.maxRange > pdRange) pdRange = pinfo.targetRequirements.maxRange;
                                }
                            }
                            if (pdRange > 1f && (other.transform.position - tp).sqrMagnitude <= pdRange * pdRange) pdNearby++;
                        }
                    }

                    _active[mi.persistentID] = new TrackedShot
                    {
                        MissileId = mi.persistentID,
                        MissileRef = mi,
                        OwnerId = owner != null ? owner.persistentID : PersistentID.None,
                        TargetId = target != null ? target.persistentID : mi.targetID,
                        TargetRef = target,
                        LaunchSimTime = Time.time,
                        Weapon = CleanCsv(WsoDoctrineStore.WeaponKey(info)),
                        Launcher = CleanCsv(owner != null ? owner.unitName : "Unknown"),
                        LauncherFaction = CleanCsv(mi.NetworkHQ != null && mi.NetworkHQ.faction != null ? mi.NetworkHQ.faction.factionName : ""),
                        TargetName = CleanCsv(target != null ? target.unitName : "None"),
                        TargetCat = target != null ? WsoDoctrineStore.Classify(target).ToString() : "None",
                        TargetVal = target != null && target.definition != null ? target.definition.value : 0f,
                        TargetArmor = target != null && target.definition != null ? target.definition.armorTier : 0f,
                        DistKm = distM / 1000f,
                        LaunchAlt = launchAlt,
                        TargetAlt = targetAlt,
                        LaunchSpd = launchSpd,
                        TargetSpd = targetSpd,
                        AspectDot = aspectDot,
                        PdNearby = pdNearby,
                        NezKm = nezKm,
                        KinMaxKm = kinMaxKm,
                        Rcs = mi.definition != null ? mi.definition.radarSize : 0f,
                        IsPlayer = localAc != null && owner == localAc,
                        LaunchModProfile = ModProfile
                    };
                }
                catch { }
            }
        }

        private void OnUnitDisabled(Unit u)
        {
            if (u == null || _active.Count == 0) return;
            // MP client: never credit ghost kills from non-authoritative state.
            if (_lastLocalAc != null && _lastLocalAc.IsClientOnly) return;

            try
            {
                if (u is Missile mi && _active.TryGetValue(mi.persistentID, out var shot))
                {
                    if (!shot.Finalized)
                    {
                        string outcome = "MISSED";
                        string interceptor = "";

                        var dc = GetDamageCredit(mi);
                        if (dc != null && dc.Count > 0)
                        {
                            foreach (System.Collections.DictionaryEntry de in dc)
                            {
                                if (!(de.Key is PersistentID pid) || pid.NotValid || pid == shot.OwnerId) continue;
                                if (UnitRegistry.TryGetUnit(pid, out Unit killer) && killer != null)
                                {
                                    if (killer.NetworkHQ != null && mi.NetworkHQ != null && killer.NetworkHQ != mi.NetworkHQ)
                                    {
                                        outcome = "INTERCEPTED";
                                        interceptor = CleanCsv(killer.unitName);
                                        break;
                                    }
                                }
                            }
                        }

                        if (outcome != "INTERCEPTED")
                        {
                            float endDist = shot.TargetRef != null
                                ? Vector3.Distance(mi.transform.position, shot.TargetRef.transform.position)
                                : 9999f;

                            if (shot.TargetKilled) outcome = "KILL";
                            else if (endDist < 90f && !mi.MissedTarget()) outcome = "HIT";
                            else if ((shot.Weapon.IndexOf("GBM-500", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      shot.Weapon.IndexOf("CBO-400", StringComparison.OrdinalIgnoreCase) >= 0) &&
                                     mi.radarAlt > 55f)
                                outcome = "DEPLOYED";
                            else outcome = "MISSED";
                        }

                        FinalizeShot(shot, outcome, interceptor, mi.transform.position);
                    }
                    _active.Remove(mi.persistentID);
                    return;
                }

                var udc = GetDamageCredit(u);
                TrackedShot best = null;
                float bestDist = float.MaxValue;
                bool bestCredited = false;
                foreach (var kv in _active)
                {
                    var s = kv.Value;
                    if (s.Finalized || s.TargetId != u.persistentID) continue;
                    bool credited = udc != null && !s.OwnerId.NotValid && udc.Contains(s.OwnerId);
                    float d = s.MissileRef != null ? Vector3.Distance(s.MissileRef.transform.position, u.transform.position) : 9999f;
                    if (!(credited || (d < 220f && (udc == null || udc.Count == 0)))) continue;
                    // Credit ONE primary missile: prefer credited, tie-break by closest.
                    if (best == null || (credited && !bestCredited) || (credited == bestCredited && d < bestDist))
                    {
                        best = s;
                        bestDist = d;
                        bestCredited = credited;
                    }
                }
                if (best != null) best.TargetKilled = true;
            }
            catch { }
        }

        private void PruneStaleShots()
        {
            if (_active.Count == 0) return;
            float now = Time.time;
            _pruneBuf.Clear();
            foreach (var kv in _active)
            {
                var s = kv.Value;
                if (s.Finalized || s.MissileRef == null || s.MissileRef.disabled || (now - s.LaunchSimTime) > 420f)
                {
                    if (!s.Finalized)
                    {
                        string outcome = s.TargetKilled ? "KILL" : "MISSED";
                        Vector3 pos = s.MissileRef != null ? s.MissileRef.transform.position : Vector3.zero;
                        FinalizeShot(s, outcome, "", pos);
                    }
                    _pruneBuf.Add(kv.Key);
                }
            }
            for (int i = 0; i < _pruneBuf.Count; i++)
                _active.Remove(_pruneBuf[i]);

            if (_seenMissiles.Count > 4000)
            {
                _pruneBuf.Clear();
                foreach (var id in _seenMissiles)
                {
                    if (_active.ContainsKey(id)) continue;
                    if (!UnitRegistry.TryGetUnit(id, out Unit u) || u == null || u.disabled)
                        _pruneBuf.Add(id);
                }
                for (int i = 0; i < _pruneBuf.Count; i++)
                    _seenMissiles.Remove(_pruneBuf[i]);
            }
        }

        private void FinalizeShot(TrackedShot s, string outcome, string interceptor, Vector3 endPos)
        {
            s.Finalized = true;
            float flightSec = Mathf.Max(0f, Time.time - s.LaunchSimTime);
            var ic = CultureInfo.InvariantCulture;

            string row = string.Format(ic,
                "{0},{1:0.0},{2},{3},{4},{5},{6},{7:0},{8:0.0},{9:0.00},{10:0},{11:0},{12:0},{13:0},{14:0.00},{15},{16:0.00},{17:0.00},{18:0.000},{19},{20:0.0},{21},{22},{23:0},{24:0}",
                string.IsNullOrEmpty(s.LaunchModProfile) ? ModProfile : s.LaunchModProfile, Finite(s.LaunchSimTime), s.Weapon, s.Launcher, s.LauncherFaction, s.TargetName, s.TargetCat,
                Finite(s.TargetVal), Finite(s.TargetArmor), Finite(s.DistKm), Finite(s.LaunchAlt), Finite(s.TargetAlt), Finite(s.LaunchSpd), Finite(s.TargetSpd),
                Finite(s.AspectDot), s.PdNearby, Finite(s.NezKm), Finite(s.KinMaxKm), Finite(s.Rcs), s.IsPlayer ? 1 : 0,
                Finite(flightSec), outcome, interceptor, Finite(endPos.x), Finite(endPos.z));

            if (_writeBuffer.Count >= 2048)
            {
                int drop = _writeBuffer.Count - 2047;
                _writeBuffer.RemoveRange(0, drop);
                TotalDropped += drop;
                if (!_dropWarned)
                {
                    _dropWarned = true;
                    SalvoPlugin.Logger?.LogWarning($"[SALVO][Telemetry] Write buffer full (2048); dropping oldest rows (TotalDropped={TotalDropped}).");
                }
            }
            _writeBuffer.Add(row);
            TotalLogged++;
            if (outcome == "KILL") TotalKills++;
            else if (outcome == "HIT") TotalHits++;
            else if (outcome == "INTERCEPTED") TotalIntercepted++;
            else TotalMissed++;
        }

        private static float Finite(float v) => (float.IsNaN(v) || float.IsInfinity(v)) ? 0f : v;

        public void Flush()
        {
            if (_writeBuffer.Count == 0) return;
            try
            {
                string dir = Path.GetDirectoryName(_csvPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                if (File.Exists(_csvPath) && new FileInfo(_csvPath).Length > MaxCsvBytes)
                {
                    // Archive with a timestamp and NEVER delete: player sortie data feeds the
                    // future local mini-model (canon: logs are never auto-cleared).
                    string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                    string prevPath = Path.Combine(dir ?? "", "combat_telemetry_" + stamp + ".csv");
                    int suffix = 1;
                    while (File.Exists(prevPath))
                        prevPath = Path.Combine(dir ?? "", "combat_telemetry_" + stamp + "_" + suffix++ + ".csv");
                    File.Move(_csvPath, prevPath);
                }

                if (!File.Exists(_csvPath) || new FileInfo(_csvPath).Length == 0)
                {
                    // Never truncate an existing file: the header is written only for a new/empty CSV.
                    File.WriteAllText(_csvPath, CsvHeader + Environment.NewLine, Utf8NoBom);
                }

                // Line-by-line append with an exact written counter: File.AppendAllLines could
                // throw after a partial write and the buffer would be appended again (duplicates).
                int written = 0;
                using (var fs = new FileStream(_csvPath, FileMode.Append, FileAccess.Write, FileShare.Read))
                {
                    try
                    {
                        for (int i = 0; i < _writeBuffer.Count; i++)
                        {
                            byte[] bytes = Utf8NoBom.GetBytes(_writeBuffer[i] + "\n");
                            fs.Write(bytes, 0, bytes.Length);
                            written++;
                        }
                    }
                    finally
                    {
                        if (written > 0) _writeBuffer.RemoveRange(0, written);
                    }
                }
                _writeBuffer.Clear();
                _flushWarned = false;
                RefreshDatasetManifest(dir);
            }
            catch (Exception ex)
            {
                if (!_flushWarned)
                {
                    _flushWarned = true;
                    SalvoPlugin.Logger.LogWarning($"[SALVO][Telemetry] CSV flush failed: {ex.Message}");
                }
            }
        }

        // Dataset manifest for the future local mini-model trainer: inventory of the player's
        // sortie data (sizes/hashes/line counts). Append-only sources, never deleted here; the
        // manifest itself is rewritten atomically and only when a source actually changed.
        private string _manifestSig = "";
        private float _nextManifestUnscaled;
        private int _manifestRefreshInFlight;

        private static string ResolveManifestSourcePath(string dir, string name)
        {
            if (string.Equals(name, "salvo.custom.txt", StringComparison.OrdinalIgnoreCase))
            {
                string cfgDir = null;
                try { cfgDir = BepInEx.Paths.ConfigPath; } catch { }
                if (!string.IsNullOrEmpty(cfgDir))
                {
                    string cfgPath = Path.Combine(cfgDir, name);
                    if (File.Exists(cfgPath)) return cfgPath;
                }
            }
            return Path.Combine(dir, name);
        }

        private void RefreshDatasetManifest(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            if (Time.unscaledTime < _nextManifestUnscaled) return;
            _nextManifestUnscaled = Time.unscaledTime + 60f;
            try
            {
                string[] names =
                {
                    "combat_telemetry.csv", "flight_recorder.csv", "salvo_adaptive_profile.txt",
                    "salvo_pilot_stats.txt", "salvo.custom.txt"
                };
                var paths = new string[names.Length];
                var sb = new StringBuilder(640);
                for (int ni = 0; ni < names.Length; ni++)
                {
                    string name = names[ni];
                    string path = ResolveManifestSourcePath(dir, name);
                    paths[ni] = path;
                    if (!File.Exists(path)) continue;
                    var fi = new FileInfo(path);
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(name).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks);
                }
                string newSig = sb.ToString();
                if (newSig == _manifestSig) return;
                if (Interlocked.CompareExchange(ref _manifestRefreshInFlight, 1, 0) != 0) return;
                _manifestSig = newSig;

                // Line counting + SHA-256 hashing can touch huge CSVs: build the manifest on a
                // worker thread so telemetry Flush never reads 200k lines on the main thread.
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        long totalLines = 0;
                        long[] fileLines = new long[names.Length];
                        for (int ni = 0; ni < names.Length; ni++)
                        {
                            string path = paths[ni];
                            if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                            long lines = CountLinesCapped(path, 200000);
                            fileLines[ni] = lines;
                            totalLines += lines;
                        }
                        string json = BuildManifestJsonFromPaths(names, paths, totalLines, fileLines);
                        string mp = Path.Combine(dir, "dataset_manifest.json");
                        string tmp = mp + ".tmp";
                        File.WriteAllText(tmp, json, Encoding.UTF8);
                        if (File.Exists(mp)) File.Replace(tmp, mp, mp + ".bak");
                        else File.Move(tmp, mp);
                    }
                    catch { /* manifest is best-effort inventory; never disturb telemetry flush */ }
                    finally { Interlocked.Exchange(ref _manifestRefreshInFlight, 0); }
                });
            }
            catch { /* manifest is best-effort inventory; never disturb telemetry flush */ }
        }

        private static long CountLinesCapped(string path, long cap)
        {
            long n = 0;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] buf = new byte[65536];
                    bool tailHasData = false;
                    int read;
                    while ((read = fs.Read(buf, 0, buf.Length)) > 0)
                    {
                        for (int i = 0; i < read; i++)
                        {
                            if (buf[i] == (byte)'\n')
                            {
                                n++;
                                tailHasData = false;
                                if (n >= cap) return n;
                            }
                            else tailHasData = true;
                        }
                    }
                    if (tailHasData && n < cap) n++;
                }
            }
            catch { }
            return n;
        }

        private static string Sha256Hex(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                using (var sha = SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(fs);
                    var sb = new StringBuilder(h.Length * 2);
                    foreach (byte b in h) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        internal static string BuildManifestJson(string dir, string[] fileNames, long totalLines)
        {
            int count = fileNames != null ? fileNames.Length : 0;
            string[] paths = new string[count];
            long[] fileLines = new long[count];
            for (int i = 0; i < count; i++)
            {
                paths[i] = ResolveManifestSourcePath(dir, fileNames[i]);
                fileLines[i] = CountLinesCapped(paths[i], 200000);
            }
            return BuildManifestJsonFromPaths(fileNames, paths, totalLines, fileLines);
        }

        internal static string BuildManifestJson(string dir, string[] fileNames, long totalLines, long[] fileLines)
        {
            int count = fileNames != null ? fileNames.Length : 0;
            string[] paths = new string[count];
            for (int i = 0; i < count; i++)
                paths[i] = ResolveManifestSourcePath(dir, fileNames[i]);
            return BuildManifestJsonFromPaths(fileNames, paths, totalLines, fileLines);
        }

        private static string BuildManifestJsonFromPaths(string[] fileNames, string[] paths, long totalLines, long[] fileLines)
        {
            var sb = new StringBuilder(2048);
            sb.Append("{\n");
            sb.Append("  \"schema_version\": 2,\n");
            sb.Append("  \"app_version\": \"").Append(PluginVersionForManifest()).Append("\",\n");
            sb.Append("  \"updated_utc\": \"").Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)).Append("\",\n");
            sb.Append("  \"total_lines\": ").Append(totalLines).Append(",\n");
            sb.Append("  \"sources\": [\n");
            bool first = true;
            if (fileNames != null && paths != null)
            {
                for (int i = 0; i < fileNames.Length && i < paths.Length; i++)
                {
                    string name = fileNames[i];
                    string path = paths[i];
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                    var fi = new FileInfo(path);
                    long lines = (fileLines != null && i < fileLines.Length) ? fileLines[i] : CountLinesCapped(path, 200000);
                    if (!first) sb.Append(",\n");
                    first = false;
                    sb.Append("    {\"path\": \"").Append(name)
                      .Append("\", \"bytes\": ").Append(fi.Length)
                      .Append(", \"lines\": ").Append(lines)
                      .Append(", \"mtime_utc\": \"").Append(fi.LastWriteTimeUtc.ToString("o", CultureInfo.InvariantCulture))
                      .Append("\", \"sha256\": \"").Append(Sha256Hex(path)).Append("\"}");
                }
            }
            sb.Append("\n  ]\n}\n");
            return sb.ToString();
        }

        private static string PluginVersionForManifest() => SalvoPlugin.PluginVersion;

        private static string CleanCsv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string clean = s.Replace(',', ' ').Replace('"', '\'').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (clean.Length > 0 && (clean[0] == '=' || clean[0] == '+' || clean[0] == '-' || clean[0] == '@'))
                clean = "'" + clean;
            return clean;
        }
    }
}
