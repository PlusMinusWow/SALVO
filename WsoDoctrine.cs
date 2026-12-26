using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using UnityEngine;

namespace SALVO
{
    public enum Doctrine
    {
        AirFirst,
        SEADFirst,
        HeavyFirst,
        Economy,
        Custom
    }

    public enum Language
    {
        English,
        Russian
    }

    public enum TargetCategory
    {
        IncomingMissile,
        SamRadarAA,
        Aircraft,
        Ship,
        HeavyArmor,
        LightArtillery,
        ProductionBuilding,
        LogisticsOther
    }

    public sealed class WsoDoctrineStore
    {
        private readonly string _savePath;
        // Set when salvo.custom.txt could not be parsed: never overwrite it with defaults afterwards.
        private bool _loadFailed;
        private bool _saveWarned;
        private bool _loadedFromBackup;

        public readonly List<TargetCategory> CustomOrder = new List<TargetCategory>
        {
            TargetCategory.IncomingMissile,
            TargetCategory.SamRadarAA,
            TargetCategory.Aircraft,
            TargetCategory.Ship,
            TargetCategory.HeavyArmor,
            TargetCategory.LightArtillery,
            TargetCategory.ProductionBuilding,
            TargetCategory.LogisticsOther
        };

        // Per-preset global-row skip mask (optional; usually empty). Effective skip for a weapon =
        // explicit weapon override if present, otherwise smart default | preset base mask.
        private readonly Dictionary<string, int> PresetBaseSkipMasks =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Per-preset, per-weapon explicit skip overrides: key = "{presetId}::{weaponKey}", val = category bitmask
        private readonly Dictionary<string, int> WeaponSkipMasks =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Explicit per-preset enable/disable overrides: key = "{presetId}::{weaponKey}", val = true (ON) / false (OFF)
        public readonly Dictionary<string, bool> WeaponEnabledOverrides =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public readonly List<string> CustomPresets = new List<string>();

        // Custom profile -> source built-in preset id (so its defaults stay AirFirst/SEAD/Heavy/Economy/Custom).
        private readonly Dictionary<string, string> CustomPresetBase =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Per-preset, per-weapon custom priority order: key = "{presetId}::{weaponKey}"
        public readonly Dictionary<string, List<TargetCategory>> WeaponOrders =
            new Dictionary<string, List<TargetCategory>>(StringComparer.OrdinalIgnoreCase);

        // Double priority: per-preset, per-weapon, per-category order of specific unit types.
        // key = "{presetId}::{weaponKey}|{TargetCategory}", val = ordered unit keys (unique definition unitName)
        private readonly Dictionary<string, List<string>> UnitSubOrders =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        // Per-preset, per-weapon custom launch range window (km): key = "{presetId}::{weaponKey}"
        public struct WeaponRangeSetting
        {
            public float MinKm;
            public float MaxKm;
        }

        public const int DefaultMinSalvo = 1;
        public const int SmallWeaponMinSalvo = 2;
        public const int DefaultMaxSalvo = 6;
        public const int SalvoHardCap = 8;

        public readonly Dictionary<string, WeaponRangeSetting> WeaponRanges =
            new Dictionary<string, WeaponRangeSetting>(StringComparer.OrdinalIgnoreCase);

        // Per-preset, per-weapon persistent salvo [min, max] rule: key = "{presetId}::{weaponKey}"
        public struct WeaponSalvoSetting
        {
            public int MinSalvo;
            public int MaxSalvo;
        }

        public readonly Dictionary<string, WeaponSalvoSetting> WeaponSalvos =
            new Dictionary<string, WeaponSalvoSetting>(StringComparer.OrdinalIgnoreCase);

        public struct UnitTypeOption
        {
            public string Key;
            public string Name;
            public string Badge;
            public UnitDefinition Def;
            public float Score;
        }

        private readonly Dictionary<TargetCategory, List<UnitTypeOption>> _unitTypeCache =
            new Dictionary<TargetCategory, List<UnitTypeOption>>();
        private readonly Dictionary<TargetCategory, List<string>> _defaultUnitOrderCache =
            new Dictionary<TargetCategory, List<string>>();
        private readonly Dictionary<string, string> _unitNameCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Sub-order keys already checked for legacy role-code tokens (IFV/APC/...) -> unitName expansion.
        private readonly HashSet<string> _migratedUnitSubKeys =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static readonly TargetCategory[] DefaultOrderAll =
        {
            TargetCategory.IncomingMissile, TargetCategory.SamRadarAA, TargetCategory.Aircraft,
            TargetCategory.Ship, TargetCategory.HeavyArmor, TargetCategory.LightArtillery,
            TargetCategory.ProductionBuilding, TargetCategory.LogisticsOther
        };

        private readonly Dictionary<TargetCategory, Sprite> _categorySprites = new Dictionary<TargetCategory, Sprite>();
        private bool _spritesBuilt;

        public WsoDoctrineStore()
        {
            _savePath = Path.Combine(Paths.ConfigPath, "salvo.custom.txt");
            Load();
        }

        // Lines from salvo.custom.txt this version does not understand (newer version, typo,
        // malformed value): written back verbatim on Save so they are never silently deleted.
        private readonly List<string> _passthroughLines = new List<string>();

        // Single-entry lowercase cache: hot loops hit the same weapon key many times in a row.
        private static string _lcIn;
        private static string _lcOut;

        internal static string LowerCached(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (_lcOut != null && string.Equals(s, _lcIn, StringComparison.Ordinal)) return _lcOut;
            _lcIn = s;
            _lcOut = s.ToLowerInvariant();
            return _lcOut;
        }

        public static string WeaponKey(WeaponInfo info)
        {
            if (info == null) return "";
            return string.IsNullOrEmpty(info.weaponName) ? (info.shortName ?? "") : info.weaponName;
        }

        // Single-entry cache: the hot loops ask for the same (preset, weapon) pair many times in a
        // row (per candidate x station x gate). Returning the SAME string instance removes most
        // allocations without any staleness risk - both inputs are compared by value first.
        private static string _pkPreset;
        private static string _pkWeapon;
        private static string _pkResult;

        public static string PresetWeaponKey(string presetId, string weaponKey)
        {
            string p = string.IsNullOrEmpty(presetId) ? "AirFirst" : presetId;
            string w = weaponKey ?? "";
            if (_pkResult != null && string.Equals(p, _pkPreset, StringComparison.Ordinal) && string.Equals(w, _pkWeapon, StringComparison.Ordinal))
                return _pkResult;
            _pkPreset = p;
            _pkWeapon = w;
            _pkResult = p + "::" + w;
            return _pkResult;
        }

        public List<string> GetAllPresetIds()
        {
            var list = new List<string>(5 + CustomPresets.Count)
            {
                "AirFirst", "SEADFirst", "HeavyFirst", "Economy", "Custom"
            };
            for (int i = 0; i < CustomPresets.Count; i++)
                if (!string.IsNullOrWhiteSpace(CustomPresets[i]) && !list.Contains(CustomPresets[i], StringComparer.OrdinalIgnoreCase))
                    list.Add(CustomPresets[i]);
            return list;
        }

        public static bool IsBuiltInPreset(string presetId)
        {
            return !string.IsNullOrEmpty(presetId) &&
                   Enum.TryParse(presetId, true, out Doctrine d) &&
                   Enum.IsDefined(typeof(Doctrine), d);
        }

        public string CreateCustomPreset(string copyFromPresetId)
        {
            int n = 1;
            string name;
            do
            {
                name = "Profile " + n;
                n++;
            } while (CustomPresets.Contains(name, StringComparer.OrdinalIgnoreCase));

            string source = string.IsNullOrEmpty(copyFromPresetId) ? "AirFirst" : copyFromPresetId;
            CustomPresets.Add(name);
            CustomPresetBase[name] = source;

            string srcPrefix = source + "::";
            string dstPrefix = name + "::";

            var rangesToCopy = new List<KeyValuePair<string, WeaponRangeSetting>>();
            foreach (var kv in WeaponRanges)
                if (kv.Key.StartsWith(srcPrefix, StringComparison.OrdinalIgnoreCase))
                    rangesToCopy.Add(new KeyValuePair<string, WeaponRangeSetting>(dstPrefix + kv.Key.Substring(srcPrefix.Length), kv.Value));
            foreach (var kv in rangesToCopy) WeaponRanges[kv.Key] = kv.Value;

            var enToCopy = new List<KeyValuePair<string, bool>>();
            foreach (var kv in WeaponEnabledOverrides)
                if (kv.Key.StartsWith(srcPrefix, StringComparison.OrdinalIgnoreCase))
                    enToCopy.Add(new KeyValuePair<string, bool>(dstPrefix + kv.Key.Substring(srcPrefix.Length), kv.Value));
            foreach (var kv in enToCopy) WeaponEnabledOverrides[kv.Key] = kv.Value;

            var salvoToCopy = new List<KeyValuePair<string, WeaponSalvoSetting>>();
            foreach (var kv in WeaponSalvos)
                if (kv.Key.StartsWith(srcPrefix, StringComparison.OrdinalIgnoreCase))
                    salvoToCopy.Add(new KeyValuePair<string, WeaponSalvoSetting>(dstPrefix + kv.Key.Substring(srcPrefix.Length), kv.Value));
            foreach (var kv in salvoToCopy) WeaponSalvos[kv.Key] = kv.Value;

            var ordToCopy = new List<KeyValuePair<string, List<TargetCategory>>>();
            foreach (var kv in WeaponOrders)
                if (kv.Key.StartsWith(srcPrefix, StringComparison.OrdinalIgnoreCase))
                    ordToCopy.Add(new KeyValuePair<string, List<TargetCategory>>(dstPrefix + kv.Key.Substring(srcPrefix.Length), new List<TargetCategory>(kv.Value)));
            foreach (var kv in ordToCopy) WeaponOrders[kv.Key] = kv.Value;

            var skipToCopy = new List<KeyValuePair<string, int>>();
            foreach (var kv in WeaponSkipMasks)
                if (kv.Key.StartsWith(srcPrefix, StringComparison.OrdinalIgnoreCase))
                    skipToCopy.Add(new KeyValuePair<string, int>(dstPrefix + kv.Key.Substring(srcPrefix.Length), kv.Value));
            foreach (var kv in skipToCopy) WeaponSkipMasks[kv.Key] = kv.Value;

            var subToCopy = new List<KeyValuePair<string, List<string>>>();
            foreach (var kv in UnitSubOrders)
                if (kv.Key.StartsWith(srcPrefix, StringComparison.OrdinalIgnoreCase))
                    subToCopy.Add(new KeyValuePair<string, List<string>>(dstPrefix + kv.Key.Substring(srcPrefix.Length), new List<string>(kv.Value)));
            foreach (var kv in subToCopy) UnitSubOrders[kv.Key] = kv.Value;

            if (PresetBaseSkipMasks.TryGetValue(source, out int srcBaseMask))
                PresetBaseSkipMasks[name] = srcBaseMask;

            Save();
            return name;
        }

        public bool DeleteCustomPreset(string presetId)
        {
            if (string.IsNullOrEmpty(presetId) || IsBuiltInPreset(presetId)) return false;
            int idx = CustomPresets.FindIndex(p => string.Equals(p, presetId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return false;
            CustomPresets.RemoveAt(idx);
            CustomPresetBase.Remove(presetId);
            PresetBaseSkipMasks.Remove(presetId);

            string prefix = presetId + "::";
            var remRanges = WeaponRanges.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remRanges.Count; i++) WeaponRanges.Remove(remRanges[i]);

            var remEn = WeaponEnabledOverrides.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remEn.Count; i++) WeaponEnabledOverrides.Remove(remEn[i]);

            var remSalvo = WeaponSalvos.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remSalvo.Count; i++) WeaponSalvos.Remove(remSalvo[i]);

            var remOrd = WeaponOrders.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remOrd.Count; i++) WeaponOrders.Remove(remOrd[i]);

            var remSkip = WeaponSkipMasks.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remSkip.Count; i++) WeaponSkipMasks.Remove(remSkip[i]);

            var remSub = UnitSubOrders.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remSub.Count; i++) UnitSubOrders.Remove(remSub[i]);
            var remMig = _migratedUnitSubKeys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remMig.Count; i++) _migratedUnitSubKeys.Remove(remMig[i]);

            Save();
            return true;
        }

        // Reset every per-preset setting for one preset only (orders, skips, ranges, salvos, enabled, double priority).
        public void ResetPreset(string presetId)
        {
            if (string.IsNullOrEmpty(presetId)) return;
            string prefix = presetId + "::";
            var remRanges = WeaponRanges.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remRanges.Count; i++) WeaponRanges.Remove(remRanges[i]);
            var remEn = WeaponEnabledOverrides.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remEn.Count; i++) WeaponEnabledOverrides.Remove(remEn[i]);
            var remSalvo = WeaponSalvos.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remSalvo.Count; i++) WeaponSalvos.Remove(remSalvo[i]);
            var remOrd = WeaponOrders.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remOrd.Count; i++) WeaponOrders.Remove(remOrd[i]);
            var remSkip = WeaponSkipMasks.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remSkip.Count; i++) WeaponSkipMasks.Remove(remSkip[i]);
            var remSub = UnitSubOrders.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remSub.Count; i++) UnitSubOrders.Remove(remSub[i]);
            var remMig = _migratedUnitSubKeys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remMig.Count; i++) _migratedUnitSubKeys.Remove(remMig[i]);
            PresetBaseSkipMasks.Remove(presetId);
            if (string.Equals(presetId, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                CustomOrder.Clear();
                CustomOrder.AddRange(DefaultOrderAll);
            }
            Save();
        }

        public bool HasCustomSalvo(string presetId, string weaponKey)
        {
            if (string.IsNullOrEmpty(weaponKey)) return false;
            return WeaponSalvos.ContainsKey(PresetWeaponKey(presetId, weaponKey));
        }

        // Small weapons (GS25 always, TIOD, PAB-125/125HD, PAB-80LR, AGR-18/24 and other cheap light rockets)
        // start with a minimum salvo of 2 so a single tiny round is never wasted on a target.
        // Cached per WeaponInfo: called from ComputeMaxSalvo on the fire-control hot path (zero alloc after first call).
        private static readonly Dictionary<WeaponInfo, bool> SmallSalvoCache = new Dictionary<WeaponInfo, bool>();

        public static bool IsSmallSalvoWeapon(WeaponInfo info)
        {
            if (info == null) return false;
            if (SmallSalvoCache.TryGetValue(info, out bool cached)) return cached;
            bool result = ComputeIsSmallSalvoWeapon(info);
            SmallSalvoCache[info] = result;
            return result;
        }

        // Shared small-weapon name tokens: used both by the WeaponInfo classifier and the key-only learner floor.
        private static readonly string[] SmallWeaponTokens =
        {
            "gs25", "gs-25", "tiny instrument", "tiod", "pab-125", "pab-80", "agr-18", "agr-24", "at-145"
        };

        private static bool ComputeIsSmallSalvoWeapon(WeaponInfo info)
        {
            if (WsoFireControl.IsAam(info)) return false;
            if (info.nuclear || info.strategic || info.overHorizon) return false;
            string key = WeaponKey(info) ?? "";
            string all = (key + " " + (info.shortName ?? "") + " " + (info.weaponName ?? "")).ToLowerInvariant();
            for (int i = 0; i < SmallWeaponTokens.Length; i++)
                if (all.Contains(SmallWeaponTokens[i])) return true;
            // Cheap light attack rockets/missiles (Eyeball recon pod with pK 0.1 is excluded).
            if ((info.missile || info.laserGuided) && info.costPerRound <= 0.1f && info.pK >= 0.2f && info.pK <= 0.8f &&
                info.targetRequirements.maxRange <= 13000f) return true;
            return false;
        }

        public static int GetDefaultMinSalvo(WeaponInfo info)
        {
            return IsSmallSalvoWeapon(info) ? SmallWeaponMinSalvo : DefaultMinSalvo;
        }

        public static int GetDefaultMinSalvoByKey(string weaponKey)
        {
            if (string.IsNullOrEmpty(weaponKey)) return DefaultMinSalvo;
            string k = weaponKey.ToLowerInvariant();
            for (int i = 0; i < SmallWeaponTokens.Length; i++)
                if (k.Contains(SmallWeaponTokens[i])) return SmallWeaponMinSalvo;
            return DefaultMinSalvo;
        }

        public void GetWeaponSalvo(string presetId, WeaponInfo info, out int minSalvo, out int maxSalvo, out bool isCustom)
        {
            int floorMin = GetDefaultMinSalvo(info);
            minSalvo = floorMin;
            maxSalvo = DefaultMaxSalvo;
            isCustom = false;
            if (info == null) return;
            string wk = WeaponKey(info);
            if (string.IsNullOrEmpty(wk)) return;
            if (WeaponSalvos.TryGetValue(PresetWeaponKey(presetId, wk), out var s))
            {
                // Small weapons never drop below the floor of 2, even if an old save stored min=1.
                minSalvo = Mathf.Clamp(s.MinSalvo, floorMin, SalvoHardCap);
                maxSalvo = Mathf.Clamp(s.MaxSalvo, minSalvo, SalvoHardCap);
                isCustom = true;
            }
        }

        public void SetWeaponSalvo(string presetId, WeaponInfo info, int minSalvo, int maxSalvo, bool saveNow = true)
        {
            string wk = WeaponKey(info);
            if (string.IsNullOrEmpty(wk)) return;
            int floorMin = GetDefaultMinSalvo(info);
            minSalvo = Mathf.Clamp(minSalvo, floorMin, SalvoHardCap);
            maxSalvo = Mathf.Clamp(maxSalvo, minSalvo, SalvoHardCap);
            string pk = PresetWeaponKey(presetId, wk);
            if (minSalvo == floorMin && maxSalvo == DefaultMaxSalvo)
                WeaponSalvos.Remove(pk);
            else
                WeaponSalvos[pk] = new WeaponSalvoSetting { MinSalvo = minSalvo, MaxSalvo = maxSalvo };
            if (saveNow) Save();
        }

        public void ResetWeaponSalvo(string presetId, WeaponInfo info)
        {
            string wk = WeaponKey(info);
            if (!string.IsNullOrEmpty(wk) && WeaponSalvos.Remove(PresetWeaponKey(presetId, wk)))
                Save();
        }

        // Cached static priority templates (zero per-frame heap allocations in GetBaseWeight!)
        private static readonly TargetCategory[] OrdDefault =
            { TargetCategory.IncomingMissile, TargetCategory.SamRadarAA, TargetCategory.Aircraft, TargetCategory.Ship, TargetCategory.HeavyArmor, TargetCategory.LightArtillery, TargetCategory.ProductionBuilding, TargetCategory.LogisticsOther };
        private static readonly TargetCategory[] OrdAamBvrAir =
            { TargetCategory.Aircraft, TargetCategory.IncomingMissile, TargetCategory.SamRadarAA, TargetCategory.Ship, TargetCategory.HeavyArmor, TargetCategory.LightArtillery, TargetCategory.ProductionBuilding, TargetCategory.LogisticsOther };
        private static readonly TargetCategory[] OrdAamDef =
            { TargetCategory.IncomingMissile, TargetCategory.Aircraft, TargetCategory.SamRadarAA, TargetCategory.Ship, TargetCategory.HeavyArmor, TargetCategory.LightArtillery, TargetCategory.ProductionBuilding, TargetCategory.LogisticsOther };
        private static readonly TargetCategory[] OrdArm =
            { TargetCategory.SamRadarAA, TargetCategory.Ship, TargetCategory.Aircraft, TargetCategory.HeavyArmor, TargetCategory.LightArtillery, TargetCategory.ProductionBuilding, TargetCategory.LogisticsOther, TargetCategory.IncomingMissile };
        private static readonly TargetCategory[] OrdNuke =
            { TargetCategory.ProductionBuilding, TargetCategory.Ship, TargetCategory.SamRadarAA, TargetCategory.HeavyArmor, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.IncomingMissile, TargetCategory.Aircraft };
        private static readonly TargetCategory[] OrdCruiseAntiShip =
            { TargetCategory.Ship, TargetCategory.SamRadarAA, TargetCategory.ProductionBuilding, TargetCategory.HeavyArmor, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.Aircraft, TargetCategory.IncomingMissile };
        private static readonly TargetCategory[] OrdCruiseLand =
            { TargetCategory.HeavyArmor, TargetCategory.SamRadarAA, TargetCategory.ProductionBuilding, TargetCategory.Ship, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.Aircraft, TargetCategory.IncomingMissile };
        private static readonly TargetCategory[] OrdAgmDefault =
            { TargetCategory.HeavyArmor, TargetCategory.SamRadarAA, TargetCategory.LightArtillery, TargetCategory.Ship, TargetCategory.ProductionBuilding, TargetCategory.LogisticsOther, TargetCategory.Aircraft, TargetCategory.IncomingMissile };
        private static readonly TargetCategory[] OrdAgmHeavyStruct =
            { TargetCategory.HeavyArmor, TargetCategory.ProductionBuilding, TargetCategory.SamRadarAA, TargetCategory.Ship, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.Aircraft, TargetCategory.IncomingMissile };
        private static readonly TargetCategory[] OrdAgmLight =
            { TargetCategory.LightArtillery, TargetCategory.HeavyArmor, TargetCategory.SamRadarAA, TargetCategory.ProductionBuilding, TargetCategory.Ship, TargetCategory.LogisticsOther, TargetCategory.Aircraft, TargetCategory.IncomingMissile };
        private static readonly TargetCategory[] OrdBombSmall =
            { TargetCategory.SamRadarAA, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.HeavyArmor, TargetCategory.ProductionBuilding, TargetCategory.Ship, TargetCategory.IncomingMissile, TargetCategory.Aircraft };
        private static readonly TargetCategory[] OrdBombMedium =
            { TargetCategory.HeavyArmor, TargetCategory.ProductionBuilding, TargetCategory.Ship, TargetCategory.SamRadarAA, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.IncomingMissile, TargetCategory.Aircraft };
        private static readonly TargetCategory[] OrdBombHeavy =
            { TargetCategory.ProductionBuilding, TargetCategory.Ship, TargetCategory.HeavyArmor, TargetCategory.SamRadarAA, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.IncomingMissile, TargetCategory.Aircraft };
        private static readonly TargetCategory[] OrdBombDemo =
            { TargetCategory.ProductionBuilding, TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.SamRadarAA, TargetCategory.HeavyArmor, TargetCategory.Ship, TargetCategory.IncomingMissile, TargetCategory.Aircraft };
        private static readonly TargetCategory[] OrdCluster =
            { TargetCategory.LightArtillery, TargetCategory.LogisticsOther, TargetCategory.SamRadarAA, TargetCategory.HeavyArmor, TargetCategory.ProductionBuilding, TargetCategory.Ship, TargetCategory.IncomingMissile, TargetCategory.Aircraft };

        private static readonly Dictionary<string, TargetCategory[]> SmartOrderCache =
            new Dictionary<string, TargetCategory[]>(StringComparer.OrdinalIgnoreCase);

        public static bool IsCruiseOrLongRangeWeapon(WeaponInfo info)
        {
            if (info == null) return false;
            if (info.overHorizon || info.strategic || info.targetRequirements.maxRange >= 50000f) return true;
            string wk = LowerCached(WeaponKey(info));
            return wk.Contains("agm-99") || wk.Contains("agm-111") || wk.Contains("ashm") ||
                   wk.Contains("cruise") || wk.Contains("nemesis") || wk.Contains("alm-c450") ||
                   wk.Contains("piledriver") || wk.Contains("tusko") || wk.Contains("starfall") ||
                   wk.Contains("hsm-750");
        }

        public static bool IsSlowAirCapableMissile(WeaponInfo info)
        {
            if (info == null) return false;
            if (WsoFireControl.IsAam(info) || WsoFireControl.IsGroundOnlyOrdnance(info)) return false;
            if (info.effectiveness.antiRadar > 0.5f) return false;
            if (info.nuclear || IsCruiseOrLongRangeWeapon(info)) return false;
            return info.missile || info.laserGuided;
        }

        private static TargetCategory[] GetSmartDefaultWeaponOrderArray(Doctrine doctrine, WeaponInfo info)
        {
            if (info == null) return OrdDefault;

            if (WsoFireControl.IsAam(info))
                return (info.targetRequirements.maxRange >= 25000f && doctrine == Doctrine.AirFirst) ? OrdAamBvrAir : OrdAamDef;

            if (info.effectiveness.antiRadar > 0.5f) return OrdArm;
            if (info.nuclear) return OrdNuke;

            string wk = LowerCached(WeaponKey(info));
            string baseName;
            TargetCategory[] baseOrder;

            if (WsoFireControl.IsGroundOnlyOrdnance(info))
            {
                if (wk.Contains("demolition") || wk.Contains("demo bomb")) { baseName = "bomb_demo"; baseOrder = OrdBombDemo; }
                else if (wk.Contains("gbm-500") || wk.Contains("cbo-400") || wk.Contains("asd-16") ||
                         (WsoFireControl.IsClusterCarrier(info) && !wk.Contains("gs25"))) { baseName = "cluster"; baseOrder = OrdCluster; }
                else if (wk.Contains("pab-125") || wk.Contains("pab-80") || wk.Contains("gs25") || wk.Contains("tiny instrument") || wk.Contains("tiod"))
                { baseName = "bomb_small"; baseOrder = OrdBombSmall; }
                else if (wk.Contains("pab-3000") || wk.Contains("p3klr") || wk.Contains("pgm-400") || wk.Contains("gpo-2p") || wk.Contains("auger"))
                { baseName = "bomb_heavy"; baseOrder = OrdBombHeavy; }
                else { baseName = "bomb_medium"; baseOrder = OrdBombMedium; }
            }
            else if (IsCruiseOrLongRangeWeapon(info))
            {
                bool antiShip = wk.Contains("agm-99") || wk.Contains("agm-111") || wk.Contains("ashm-300") || wk.Contains("nemesis");
                if (antiShip) { baseName = "cruise_as"; baseOrder = OrdCruiseAntiShip; }
                else { baseName = "cruise_land"; baseOrder = OrdCruiseLand; }
            }
            else
            {
                if (wk.Contains("agm-68") || wk.Contains("agr-37")) { baseName = "agm_heavy"; baseOrder = OrdAgmHeavyStruct; }
                else if (wk.Contains("agr-18")) { baseName = "agm_light"; baseOrder = OrdAgmLight; }
                else { baseName = "agm_default"; baseOrder = OrdAgmDefault; }
            }

            bool isAam = WsoFireControl.IsAam(info);
            bool isArad = info.effectiveness.antiRadar > 0.5f;
            if (isAam || isArad || doctrine == Doctrine.AirFirst || doctrine == Doctrine.Custom)
                return baseOrder;

            string cacheKey = baseName + "|" + doctrine;
            if (SmartOrderCache.TryGetValue(cacheKey, out var cached)) return cached;

            var list = new List<TargetCategory>(baseOrder);
            if (doctrine == Doctrine.SEADFirst)
            {
                if (list.Remove(TargetCategory.SamRadarAA)) list.Insert(0, TargetCategory.SamRadarAA);
            }
            else if (doctrine == Doctrine.HeavyFirst)
            {
                if (list.Remove(TargetCategory.HeavyArmor)) list.Insert(0, TargetCategory.HeavyArmor);
                if (list.Remove(TargetCategory.Ship)) list.Insert(Mathf.Min(1, list.Count), TargetCategory.Ship);
            }
            else if (doctrine == Doctrine.Economy)
            {
                if (list.Remove(TargetCategory.LogisticsOther)) list.Add(TargetCategory.LogisticsOther);
            }
            var arr = list.ToArray();
            SmartOrderCache[cacheKey] = arr;
            return arr;
        }

        public static List<TargetCategory> GetSmartDefaultWeaponOrder(Doctrine doctrine, WeaponInfo info)
        {
            return new List<TargetCategory>(GetSmartDefaultWeaponOrderArray(doctrine, info));
        }

        private static int CatBit(TargetCategory c) => 1 << (int)c;
        private static bool MaskHas(int mask, TargetCategory c) => (mask & CatBit(c)) != 0;

        public static int GetSmartDefaultDisabledMask(WeaponInfo info)
        {
            if (info == null) return 0;
            // AAMs are the dedicated anti-air / anti-missile weapon: keep both air and missile categories.
            if (WsoFireControl.IsAam(info)) return 0;
            // ARAD: active only SAM/radars, ships and (emitting) aircraft; skip soft ground & missiles.
            if (info.effectiveness.antiRadar > 0.5f)
                return CatBit(TargetCategory.IncomingMissile) | CatBit(TargetCategory.HeavyArmor) |
                       CatBit(TargetCategory.LightArtillery) | CatBit(TargetCategory.ProductionBuilding) |
                       CatBit(TargetCategory.LogisticsOther);
            // AGM / ATGM / laser-guided / cruise & long-range missiles never waste shots on incoming missiles.
            if (info.missile || info.laserGuided || IsCruiseOrLongRangeWeapon(info))
                return CatBit(TargetCategory.IncomingMissile);
            return 0;
        }

        public static bool IsCategoryValidForWeapon(WeaponInfo info, TargetCategory cat)
        {
            if (info == null) return true;
            if (WsoFireControl.IsAam(info))
                return cat == TargetCategory.IncomingMissile || cat == TargetCategory.Aircraft;
            if (WsoFireControl.IsGroundOnlyOrdnance(info))
                return cat != TargetCategory.IncomingMissile && cat != TargetCategory.Aircraft;
            if (cat == TargetCategory.IncomingMissile)
                return info.effectiveness.antiMissile >= 0.25f;
            if (cat == TargetCategory.Aircraft)
            {
                if (info.effectiveness.antiRadar > 0.5f) return true; // ARAD vs radar-emitting aircraft
                if (info.nuclear || IsCruiseOrLongRangeWeapon(info)) return false;
                // AGM / ATGM / laser-guided: slow aircraft only (runtime speed gate in CanWeaponTargetUnit).
                return IsSlowAirCapableMissile(info);
            }
            return true;
        }

        private string GetBasePresetId(string presetId)
        {
            if (string.IsNullOrEmpty(presetId)) return "";
            return CustomPresetBase.TryGetValue(presetId, out string b) ? b : presetId;
        }

        private Doctrine GetEffectiveBaseDoctrine(Doctrine doctrine, string presetId)
        {
            if (doctrine != Doctrine.Custom) return doctrine;
            string b = GetBasePresetId(presetId);
            if (!string.IsNullOrEmpty(b) && !string.Equals(b, "Custom", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse(b, true, out Doctrine parsed))
                return parsed;
            return Doctrine.Custom;
        }

        private bool UsesCustomOrder(Doctrine doctrine, string presetId)
        {
            if (doctrine != Doctrine.Custom) return false;
            string b = GetBasePresetId(presetId);
            return string.IsNullOrEmpty(b) || string.Equals(b, "Custom", StringComparison.OrdinalIgnoreCase);
        }

        public List<TargetCategory> GetOrCreateWeaponOrder(string presetId, string weaponKey, Doctrine seedDoctrine = Doctrine.AirFirst, WeaponInfo seedInfo = null)
        {
            if (string.IsNullOrEmpty(weaponKey)) return CustomOrder;
            string pk = PresetWeaponKey(presetId, weaponKey);
            if (!WeaponOrders.TryGetValue(pk, out var list))
            {
                list = seedInfo != null
                    ? GetSmartDefaultWeaponOrder(GetEffectiveBaseDoctrine(seedDoctrine, presetId), seedInfo)
                    : new List<TargetCategory>(CustomOrder);
                WeaponOrders[pk] = list;
            }
            return list;
        }

        public List<TargetCategory> GetEffectiveWeaponOrder(string presetId, Doctrine doctrine, WeaponInfo info)
        {
            if (info == null) return CustomOrder;
            string wk = WeaponKey(info);
            if (!string.IsNullOrEmpty(wk))
            {
                string pk = PresetWeaponKey(presetId, wk);
                if (WeaponOrders.TryGetValue(pk, out var custom)) return custom;
            }
            if (UsesCustomOrder(doctrine, presetId)) return CustomOrder;
            return GetSmartDefaultWeaponOrder(GetEffectiveBaseDoctrine(doctrine, presetId), info);
        }

        public bool HasCustomWeaponOrder(string presetId, string weaponKey)
        {
            if (string.IsNullOrEmpty(weaponKey)) return false;
            return WeaponOrders.ContainsKey(PresetWeaponKey(presetId, weaponKey));
        }

        public void ResetWeaponOrder(string presetId, string weaponKey)
        {
            if (string.IsNullOrEmpty(weaponKey)) return;
            bool changed = WeaponOrders.Remove(PresetWeaponKey(presetId, weaponKey));
            string subPrefix = PresetWeaponKey(presetId, weaponKey) + "|";
            var remSub = UnitSubOrders.Keys.Where(k => k.StartsWith(subPrefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remSub.Count; i++) UnitSubOrders.Remove(remSub[i]);
            var remMig = _migratedUnitSubKeys.Where(k => k.StartsWith(subPrefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < remMig.Count; i++) _migratedUnitSubKeys.Remove(remMig[i]);
            if (remSub.Count > 0) changed = true;
            if (changed) Save();
        }

        // ---- Double priority: per-weapon category unit sub-order ----

        public static string UnitTypeKey(UnitDefinition def)
        {
            if (def == null) return "";
            // unitName is unique per encyclopedia entry; short role codes (IFV/APC/SAM R/TBM...) are shared
            // by many different vehicles and must never be used as a sub-order key.
            if (!string.IsNullOrEmpty(def.unitName)) return def.unitName;
            return !string.IsNullOrEmpty(def.code) ? def.code : "";
        }

        public static string UnitTypeKey(Unit unit)
        {
            if (unit == null) return "";
            if (unit.definition != null)
            {
                string k = UnitTypeKey(unit.definition);
                if (!string.IsNullOrEmpty(k)) return k;
            }
            return unit.unitName ?? "";
        }

        private static string UnitSubKey(string presetId, string weaponKey, TargetCategory cat)
        {
            return PresetWeaponKey(presetId, string.IsNullOrEmpty(weaponKey) ? "*" : weaponKey) + "|" + cat;
        }

        // Legacy saves stored shared role codes (IFV, APC, SAM R...) as sub-order keys; current saves
        // use the unique definition unitName. Expand old code tokens to every matching unit of the
        // category so an existing custom order keeps its intent and never shows duplicate rows.
        private void MigrateUnitSubOrder(string uk, TargetCategory cat)
        {
            if (!UnitSubOrders.TryGetValue(uk, out var list) || list == null || list.Count == 0) return;
            var types = GetUnitTypesForCategory(cat);
            var keyCanon = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < types.Count; i++)
            {
                string k = types[i].Key;
                if (!string.IsNullOrEmpty(k)) keyCanon[k] = k;
            }
            var migrated = new List<string>(list.Count + 4);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool changed = false;
            for (int i = 0; i < list.Count; i++)
            {
                string tok = list[i];
                if (string.IsNullOrEmpty(tok)) { changed = true; continue; }
                if (keyCanon.TryGetValue(tok, out string canon))
                {
                    if (!seen.Add(canon)) { changed = true; continue; }
                    migrated.Add(canon);
                    continue;
                }
                bool matchedCode = false;
                for (int j = 0; j < types.Count; j++)
                {
                    UnitDefinition def = types[j].Def;
                    if (def == null || !string.Equals(def.code, tok, StringComparison.OrdinalIgnoreCase)) continue;
                    matchedCode = true;
                    if (seen.Add(types[j].Key)) migrated.Add(types[j].Key);
                }
                if (matchedCode) { changed = true; continue; }
                if (seen.Add(tok)) migrated.Add(tok);
            }
            if (changed && migrated.Count > 0)
                UnitSubOrders[uk] = migrated;
        }

        private void EnsureUnitSubOrderMigrated(string uk, TargetCategory cat)
        {
            if (string.IsNullOrEmpty(uk) || UnitSubOrders.Count == 0) return;
            if (!UnitSubOrders.ContainsKey(uk)) return;
            if (_migratedUnitSubKeys.Contains(uk)) return;
            var types = GetUnitTypesForCategory(cat);
            if (types == null || types.Count == 0) return; // encyclopedia not ready yet: retry on a later call
            _migratedUnitSubKeys.Add(uk);
            MigrateUnitSubOrder(uk, cat);
        }

        private float UnitDefaultScore(UnitDefinition d, TargetCategory cat)
        {
            if (d == null) return 0f;
            float val = d.value;
            var t = d.typeIdentity;
            var r = d.roleIdentity;
            switch (cat)
            {
                case TargetCategory.Aircraft:
                    return val + r.antiAir * 18f + r.antiSurface * 4f + t.radar * 22f + r.antiMissile * 12f;
                case TargetCategory.IncomingMissile:
                    return val + t.strategic * 80f + t.radar * 15f + r.antiMissile * 10f + r.antiAir * 5f;
                case TargetCategory.SamRadarAA:
                    return val + r.antiAir * 25f + r.antiMissile * 30f + t.radar * 25f;
                case TargetCategory.HeavyArmor:
                    return val + d.armorTier * 10f;
                case TargetCategory.Ship:
                    return val + r.antiAir * 10f + r.antiMissile * 15f + d.armorTier * 5f;
                case TargetCategory.ProductionBuilding:
                    return val + t.strategic * 35f;
                case TargetCategory.LightArtillery:
                    return val + r.antiAir * 8f + r.antiSurface * 8f;
                default:
                    return val;
            }
        }

        private static TargetCategory ClassifyDefinition(UnitDefinition d, bool fromAircraft, bool fromShip, bool fromMissile, bool fromBuilding)
        {
            if (d == null) return TargetCategory.LogisticsOther;
            if (fromAircraft) return TargetCategory.Aircraft;
            if (fromShip) return TargetCategory.Ship;
            if (fromMissile) return TargetCategory.IncomingMissile;

            string name = (d.unitName ?? "").ToLowerInvariant();
            bool hasRadar = d.typeIdentity.radar > 0.25f;
            bool highAA = d.roleIdentity.antiAir >= 0.55f;
            bool highAM = d.roleIdentity.antiMissile >= 0.50f;
            float armor = d.armorTier;
            float val = d.value;

            if (fromBuilding)
            {
                if (hasRadar || highAA || name.Contains("radar") || name.Contains("aaa") || name.Contains("irm-s1") || name.Contains("manpads"))
                    return TargetCategory.SamRadarAA;
                if (name.Contains("factory") || name.Contains("enrichment") || name.Contains("refinery") ||
                    name.Contains("hangar") || name.Contains("shelter") || name.Contains("bunker") ||
                    name.Contains("depot") || name.Contains("tower") || name.Contains("dam") ||
                    name.Contains("rocket") || d.typeIdentity.strategic >= 0.25f)
                    return TargetCategory.ProductionBuilding;
                return TargetCategory.LogisticsOther;
            }

            if ((hasRadar || highAA || highAM ||
                 name.Contains("sam") || name.Contains("radar") || name.Contains("spaag") ||
                 name.Contains("anvil") || name.Contains("aerosentry") || name.Contains("boltstrike") ||
                 name.Contains("stratolance") || name.Contains("cram") || name.Contains("lads") ||
                 name.Contains("hlt-hel") || name.Contains("air defense") || name.Contains("fire control"))
                && !name.Contains("tractor"))
                return TargetCategory.SamRadarAA;
            if (armor >= 5.0f || name.Contains("mbt") || name.Contains("spearhead") || name.Contains("type-12"))
                return TargetCategory.HeavyArmor;
            if (name.Contains("mrap") || name.Contains("recon") || name.Contains("tractor") ||
                name.Contains("flatbed") || name.Contains("fuel") || name.Contains("ammo") ||
                name.Contains("munitions") || name.Contains("truck") || name.Contains("cev") ||
                name.Contains("jackknife") || val <= 2f)
                return TargetCategory.LogisticsOther;
            return TargetCategory.LightArtillery;
        }

        public List<UnitTypeOption> GetUnitTypesForCategory(TargetCategory cat)
        {
            if (_unitTypeCache.TryGetValue(cat, out var cached)) return cached;
            var result = new List<UnitTypeOption>(24);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var enc = Encyclopedia.i;
            if (enc == null) return result; // not initialized yet: do not cache an empty list forever
            {
                void TryAdd(UnitDefinition d, TargetCategory c, bool fromAir = false, bool fromShip = false, bool fromMissile = false, bool fromBuilding = false)
                {
                    if (d == null) return;
                    if (ClassifyDefinition(d, fromAir, fromShip, fromMissile, fromBuilding) != cat) return;
                    string key = UnitTypeKey(d);
                    if (string.IsNullOrEmpty(key) || !seen.Add(key)) return;
                    string nm = !string.IsNullOrEmpty(d.unitName) ? d.unitName : key;
                    _unitNameCache[key] = nm;
                    result.Add(new UnitTypeOption { Key = key, Name = nm, Badge = d.code ?? "", Def = d, Score = UnitDefaultScore(d, cat) });
                }

                if (cat == TargetCategory.Aircraft && enc.aircraft != null)
                    foreach (var d in enc.aircraft) TryAdd(d, cat, fromAir: true);
                if (cat == TargetCategory.Ship && enc.ships != null)
                    foreach (var d in enc.ships) TryAdd(d, cat, fromShip: true);
                if (cat == TargetCategory.IncomingMissile && enc.missiles != null)
                    foreach (var d in enc.missiles) TryAdd(d, cat, fromMissile: true);
                if (enc.vehicles != null)
                    foreach (var d in enc.vehicles) TryAdd(d, cat);
                if (enc.buildings != null)
                    foreach (var d in enc.buildings) TryAdd(d, cat, fromBuilding: true);
            }
            result.Sort((a, b) =>
            {
                int cmp = b.Score.CompareTo(a.Score);
                return cmp != 0 ? cmp : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            if (result.Count > 0) _unitTypeCache[cat] = result;
            return result;
        }

        private List<string> GetDefaultUnitOrder(TargetCategory cat)
        {
            if (_defaultUnitOrderCache.TryGetValue(cat, out var cached) && cached.Count > 0) return cached;
            var types = GetUnitTypesForCategory(cat);
            var list = new List<string>(types.Count);
            for (int i = 0; i < types.Count; i++) list.Add(types[i].Key);
            if (list.Count > 0) _defaultUnitOrderCache[cat] = list;
            return list;
        }

        public string GetUnitDisplayName(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            if (_unitNameCache.TryGetValue(key, out string n)) return n;
            foreach (TargetCategory c in Enum.GetValues(typeof(TargetCategory)))
                GetUnitTypesForCategory(c);
            return _unitNameCache.TryGetValue(key, out n) ? n : key;
        }

        // ---- Second-priority UI labels: compact role badge + clean model name ----

        public static string UnitRoleBadge(UnitDefinition d, bool ru)
        {
            if (d == null) return "";
            string code = (d.code ?? "").Trim().ToUpperInvariant();
            string name = (d.unitName ?? "").ToLowerInvariant();
            switch (code)
            {
                case "MBT": return ru ? "ОБТ" : "MBT";
                case "IFV": return ru ? "БМП" : "IFV";
                case "APC": return ru ? "БТР" : "APC";
                case "ARTY": return ru ? "САУ" : "SPG";
                case "MLRS": return ru ? "РСЗО" : "MLRS";
                case "TBM": return ru ? "ТБР" : "TBM";
                case "SAM R": return ru ? "ЗРК Д" : "SAM-L";
                case "SAM IR": return ru ? "ЗРК Б" : "SAM-S";
                case "SPAAG": return ru ? "ЗСУ" : "SPAA";
                case "AAA": return ru ? "ПВО" : "AAA";
                case "RDR": return ru ? "РЛС" : "RADAR";
                case "LADS": return ru ? "ЛАЗЕР" : "LASER";
                case "CMD": return ru ? "ПУ" : "HQ";
                case "AMMO": return ru ? "БК" : "AMMO";
                case "FUEL": return ru ? "ТОПЛИВО" : "FUEL";
                case "TRK": return name.Contains("flatbed") ? (ru ? "ПЛАТФ." : "FLATBED") : (ru ? "ТЯГАЧ" : "TRACTOR");
                case "CEV": return ru ? "ИНЖ" : "ENG";
                case "MRAP": return ru ? "БРОНЕАВТО" : "MRAP";
                case "UGV": return ru ? "РОБОТ" : "UGV";
                case "AT": return ru ? "ПТРК" : "ATGM";
                case "AA": return ru ? "ПВО" : "AA";
                case "GMG": return ru ? "РМГ" : "GMG";
                case "CRV": return name.Contains("mortar") ? (ru ? "МИНОМЁТ" : "MORTAR")
                    : name.Contains("recon") ? (ru ? "РАЗВЕДКА" : "RECON") : (ru ? "БРМ" : "CRV");
                case "FRCV": return name.Contains("spg") ? (ru ? "САУ" : "SPG") : (ru ? "ЛТ" : "LT");
                case "LCV25": return name.Contains(" at") ? (ru ? "ПТРК" : "ATGM")
                    : name.Contains(" aa") ? (ru ? "ПВО" : "AA") : (ru ? "ЛЁГКАЯ" : "LT");
                case "BNKR": return ru ? "ДОТ" : "BUNKER";
                case "TWR": return ru ? "ВЫШКА" : "TOWER";
                case "BLD": return ru ? "ОБЪЕКТ" : "FACILITY";
                case "FAC": return ru ? "ЗАВОД" : "FACTORY";
                case "HGR-M": case "HGR-H": case "HGR-U": case "HGR-L": return ru ? "АНГАР" : "HANGAR";
                case "HPAD": return ru ? "ПЛОЩАДКА" : "HELIPAD";
                case "REV": return ru ? "КАПОНИР" : "REVETMENT";
                case "MANPADS": return ru ? "ПЗРК" : "MANPADS";
                case "ATGM": return ru ? "ПТРК" : "ATGM";
                case "MG": return ru ? "ПУЛЕМЁТ" : "MG";
                case "DAM": return ru ? "ПЛОТИНА" : "DAM";
                case "RKT": return ru ? "РАКЕТА" : "ROCKET";
                case "SHP":
                    if (name.Contains("carrier")) return ru ? "АВИАНОСЕЦ" : "CARRIER";
                    if (name.Contains("destroyer")) return ru ? "ЭСМИНЕЦ" : "DESTROYER";
                    if (name.Contains("frigate")) return ru ? "ФРЕГАТ" : "FRIGATE";
                    if (name.Contains("corvette")) return ru ? "КОРВЕТ" : "CORVETTE";
                    if (name.Contains("lfd")) return ru ? "ЛЁГКИЙ АВ" : "LIGHT CV";
                    if (name.Contains("patrol")) return ru ? "КАТЕР" : "PATROL";
                    return ru ? "КОРАБЛЬ" : "SHIP";
                case "LCAC": return ru ? "ДКВП" : "LCAC";
                case "PB": return ru ? "КАТЕР" : "PATROL";
            }
            if (code == "???" || name == "???") return "";
            if (name.Contains("q-4d")) return ru ? "БПЛА" : "UAV";
            if (name.Contains("ibis") || name.Contains("chicane") || name.Contains("tarantula")) return ru ? "ВЕРТОЛЁТ" : "HELI";
            if (name.Contains("mercator") || name.Contains("chimera")) return ru ? "ТРАНСП." : "TRANSPORT";
            if (name.Contains("medusa") || name.Contains("ew-25")) return ru ? "РЭБ" : "EW";
            if (name.Contains("darkreach") || name.Contains("ab-4")) return ru ? "УДАРНЫЙ" : "STRIKE";
            if (name.Contains("cricket") || name.Contains("brawler")) return ru ? "ШТУРМОВИК" : "ATTACK";
            if (name.Contains("compass") || name.Contains("vagrant")) return ru ? "УЧЕБНЫЙ" : "TRAINER";
            if (d.typeIdentity.air > 0.5f) return ru ? "ИСТРЕБИТЕЛЬ" : "FIGHTER";
            if (d.typeIdentity.missile > 0.5f) return ru ? "РАКЕТА" : "MISSILE";
            return "";
        }

        private static readonly string[] UnitStripPhrasesRu =
        {
            "Nuclear Ballistic Missile Launcher", "Hypersonic Nuclear Missile Launcher",
            "Hypersonic Missile Launcher", "Ballistic Missile Launcher",
            "Nuclear TBM Launcher", "TBM Launcher", "High Altitude Intercept Launcher",
            "Mobile Air Defense", "Mobile Artillery", "Laser Air Defence System", "Air Defense", "Fire Control",
            "Light Munitions Truck", "Munitions Truck", "Munitions", "Fuel Tanker",
            "Radar Truck", "Radar Container", "Radar Station", "Recon Truck",
            "Class Patrol Boat", "Class Carrier", "Class Corvette", "Class Destroyer", "Class Frigate", "Class LFD",
            "landing craft", "Medium Aircraft Hangar", "Large Aircraft Hangar", "Helipad",
            "Medium Underground Hangar", "Small Underground Hangar", "Hardened Aircraft Shelter",
            "Aircraft Revetment", "Vehicle Depot", "Munitions Bunker", "Ammo Dump", "Storage Tank",
            "Refinery Structure", "Enrichment Plant", "Large Factory", "Vertical Factory",
            "Control Tower", "Guard Tower", "Fuel Depot", "AAA Emplacement", "IRM-S1 Emplacement",
            "AT-145 Emplacement", "Infantry Bunker", "MG Emplacement", "Orbital Rocket", "Baftan Dam",
            "Pillbox", "Emplacement", "Launcher", "Missile", "Bunker", "Hangar", "Shelter",
            "Tower", "Depot", "Plant", "Factory", "Structure", "Station", "Tractor", "Flatbed",
            "Mortar", "Recon", "Tanker", "System"
        };

        private static readonly HashSet<string> UnitStripTokensRu = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "MBT", "IFV", "APC", "SPAAG", "AAA", "SAM", "ARTY", "MLRS", "TBM", "RDR", "CEV", "CMD",
            "AMMO", "FUEL", "TRK", "MRAP", "UGV", "AT", "AA", "GMG", "CRV", "FRCV", "LT", "SPG", "Radar"
        };

        private static string ReplacePhraseCI(string s, string from, string to)
        {
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(from)) return s;
            int idx;
            int guard = 0;
            while ((idx = s.IndexOf(from, StringComparison.OrdinalIgnoreCase)) >= 0 && guard++ < 8)
            {
                s = s.Remove(idx, from.Length).Insert(idx, to);
                if (string.IsNullOrEmpty(to) || to.IndexOf(from, StringComparison.OrdinalIgnoreCase) >= 0) break;
            }
            return s;
        }

        private static string RuUnitFullName(string raw)
        {
            switch (raw)
            {
                case "Pillbox": return "ДОТ";
                case "Control Tower": return "ДИСПЕТЧЕРСКАЯ ВЫШКА";
                case "Enrichment Plant": return "ЗАВОД ПО ОБОГАЩЕНИЮ";
                case "Large Factory": return "КРУПНЫЙ ЗАВОД";
                case "Vertical Factory": return "ВЕРТИКАЛЬНЫЙ ЗАВОД";
                case "Medium Aircraft Hangar": return "СРЕДНИЙ АНГАР";
                case "Helipad": return "ВЕРТОЛЁТНАЯ ПЛОЩАДКА";
                case "Radar Station": return "РЛС";
                case "Refinery Structure": return "НПЗ";
                case "Storage Tank": return "РЕЗЕРВУАР";
                case "Aircraft Revetment": return "КАПОНИР";
                case "Hardened Aircraft Shelter": return "ЗАЩИЩЁННЫЙ АНГАР";
                case "Vehicle Depot": return "АВТОПАРК";
                case "Munitions Bunker": return "СКЛАД БК";
                case "Guard Tower": return "ВЫШКА ОХРАНЫ";
                case "Fuel Depot": return "СКЛАД ТОПЛИВА";
                case "Ammo Dump": return "СКЛАД БК";
                case "Infantry Bunker": return "ПЕХОТНЫЙ БУНКЕР";
                case "Medium Underground Hangar": return "ПОДЗЕМНЫЙ АНГАР";
                case "Small Underground Hangar": return "МАЛЫЙ ПОДЗЕМНЫЙ АНГАР";
                case "Large Aircraft Hangar": return "БОЛЬШОЙ АНГАР";
                case "Baftan Dam": return "ПЛОТИНА BAFTAN";
                case "Orbital Rocket": return "ОРБИТАЛЬНАЯ РАКЕТА";
                case "Radar Container": return "РЛС-КОНТЕЙНЕР";
                default: return raw;
            }
        }

        // Clean model name for the second-priority modal (role badge is shown separately).
        public static string UnitModelName(UnitDefinition d, bool ru)
        {
            if (d == null) return "";
            string raw = !string.IsNullOrEmpty(d.unitName) ? d.unitName.Trim() : (d.code ?? "");
            if (string.IsNullOrEmpty(raw)) return "";
            if (!ru) return raw;

            string s = raw;
            // Keep the qualifier words that tell variants apart (Nuclear / Hypersonic / Intercept).
            s = ReplacePhraseCI(s, "Hypersonic Nuclear Missile Launcher", "ГИПЕРЗВ. ЯДЕРН.");
            s = ReplacePhraseCI(s, "Hypersonic Missile Launcher", "ГИПЕРЗВ.");
            s = ReplacePhraseCI(s, "Nuclear Ballistic Missile Launcher", "ЯДЕРН.");
            s = ReplacePhraseCI(s, "Ballistic Missile Launcher", " ");
            s = ReplacePhraseCI(s, "Nuclear TBM Launcher", "ЯДЕРН.");
            s = ReplacePhraseCI(s, "TBM Launcher", " ");
            s = ReplacePhraseCI(s, "High Altitude Intercept Launcher", "ПРО");
            for (int i = 0; i < UnitStripPhrasesRu.Length; i++)
                s = ReplacePhraseCI(s, UnitStripPhrasesRu[i], " ");

            string[] words = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var kept = new List<string>(words.Length);
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i].Trim();
                if (w.Length == 0) continue;
                if (UnitStripTokensRu.Contains(w)) continue;
                kept.Add(w);
            }
            s = string.Join(" ", kept).Trim();
            if (raw == "Hexhound SAM") return "Hexhound ЗРК"; // UGV chassis: keep the SAM role visible
            if (s.Length == 0) s = RuUnitFullName(raw);
            else if (string.Equals(s, "HLT", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "MSV", StringComparison.OrdinalIgnoreCase))
            {
                // Bare manufacturer prefix ("HLT TBM Launcher" -> "HLT"): keep a compact model word so
                // several HLT/MSV rows never look identical (role pill is still shown next to it).
                if (RuBarePrefixNames.TryGetValue(raw, out string compact)) s = compact;
                else
                {
                    string tail = raw.Substring(s.Length).Trim();
                    tail = ReplacePhraseCI(tail, "Launcher", " ");
                    tail = ReplacePhraseCI(tail, "Truck", " ");
                    tail = ReplacePhraseCI(tail, "System", " ");
                    tail = ReplacePhraseCI(tail, "Light", " ");
                    tail = tail.Trim();
                    if (tail.Length > 0) s = s + " " + tail.ToUpperInvariant();
                }
            }
            return s;
        }

        // Compact model words for units whose encyclopedia name is only "<manufacturer> <role phrase>".
        private static readonly Dictionary<string, string> RuBarePrefixNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "MSV Ballistic Missile Launcher", "MSV BALLISTIC" },
            { "HLT TBM Launcher", "HLT TBM" },
            { "HLT Mobile Artillery", "HLT ARTILLERY" },
            { "MSV MLRS", "MSV MLRS" },
            { "MSV Radar", "MSV RADAR" },
            { "HLT Radar Truck", "HLT RADAR" },
            { "MSV Munitions", "MSV AMMO" },
            { "HLT Munitions Truck", "HLT AMMO" },
            { "MSV Fire Control", "MSV FC" },
            { "HLT Fire Control", "HLT FC" },
            { "MSV Tractor", "MSV TRACTOR" },
            { "HLT Flatbed", "HLT FLATBED" },
            { "MSV Fuel Tanker", "MSV TANKER" },
            { "HLT Fuel Tanker", "HLT TANKER" },
            { "MSV MRAP", "MSV MRAP" },
            { "HLT CEV", "HLT CEV" }
        };

        public bool HasCustomUnitOrder(string presetId, string weaponKey, TargetCategory cat)
        {
            return !string.IsNullOrEmpty(weaponKey) && UnitSubOrders.ContainsKey(UnitSubKey(presetId, weaponKey, cat));
        }

        public List<string> GetEffectiveUnitOrder(string presetId, string weaponKey, TargetCategory cat)
        {
            if (string.IsNullOrEmpty(weaponKey)) return new List<string>(GetDefaultUnitOrder(cat));
            string uk = UnitSubKey(presetId, weaponKey, cat);
            EnsureUnitSubOrderMigrated(uk, cat);
            if (UnitSubOrders.TryGetValue(uk, out var custom) && custom != null && custom.Count > 0)
            {
                var merged = new List<string>(custom.Count + 4);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < custom.Count; i++)
                    if (!string.IsNullOrEmpty(custom[i]) && seen.Add(custom[i])) merged.Add(custom[i]);
                var defs = GetDefaultUnitOrder(cat);
                for (int i = 0; i < defs.Count; i++)
                    if (seen.Add(defs[i])) merged.Add(defs[i]);
                return merged;
            }
            return new List<string>(GetDefaultUnitOrder(cat));
        }

        public void MoveUnitInOrder(string presetId, string weaponKey, TargetCategory cat, string unitKey, int delta)
        {
            if (string.IsNullOrEmpty(weaponKey) || string.IsNullOrEmpty(unitKey)) return;
            var list = GetEffectiveUnitOrder(presetId, weaponKey, cat);
            int idx = list.IndexOf(unitKey);
            if (idx < 0) return;
            int next = Mathf.Clamp(idx + delta, 0, list.Count - 1);
            if (next == idx) return;
            list.RemoveAt(idx);
            list.Insert(next, unitKey);
            UnitSubOrders[UnitSubKey(presetId, weaponKey, cat)] = list;
            _migratedUnitSubKeys.Add(UnitSubKey(presetId, weaponKey, cat));
            Save();
        }

        public void ResetUnitOrder(string presetId, string weaponKey, TargetCategory cat)
        {
            if (string.IsNullOrEmpty(weaponKey)) return;
            string uk = UnitSubKey(presetId, weaponKey, cat);
            _migratedUnitSubKeys.Remove(uk);
            if (UnitSubOrders.Remove(uk)) Save();
        }

        // Double-priority multiplier inside one category: top unit = 1.28x, bottom = 0.72x.
        public float GetTargetPriorityFactor(Doctrine doctrine, string presetId, TargetCategory cat, WeaponInfo weapon, Unit target)
        {
            if (target == null || weapon == null) return 1f;
            string wk = WeaponKey(weapon);
            if (string.IsNullOrEmpty(wk)) return 1f;
            string key = UnitTypeKey(target);
            if (string.IsNullOrEmpty(key)) return 1f;

            string uk = UnitSubKey(presetId, wk, cat);
            EnsureUnitSubOrderMigrated(uk, cat);
            List<string> order = null;
            if (UnitSubOrders.TryGetValue(uk, out var custom) && custom != null && custom.Count > 1)
                order = custom;
            if (order == null) order = GetDefaultUnitOrder(cat);
            if (order == null || order.Count <= 1) return 1f;
            int idx = order.IndexOf(key);
            if (idx < 0)
            {
                // Dynamic / modded unit not in encyclopedia: fall back to default list, else neutral.
                var defs = GetDefaultUnitOrder(cat);
                idx = defs.IndexOf(key);
                if (idx < 0) return 1f;
                order = defs;
            }
            if (order.Count <= 1) return 1f;
            float t = idx / (float)(order.Count - 1);
            return Mathf.Lerp(1.28f, 0.72f, t);
        }

        // ---- Per-preset / per-weapon skip flags ----

        public bool IsBaseCategoryDisabled(string presetId, TargetCategory cat)
        {
            string pid = string.IsNullOrEmpty(presetId) ? "AirFirst" : presetId;
            return PresetBaseSkipMasks.TryGetValue(pid, out int m) && MaskHas(m, cat);
        }

        public void ToggleBaseCategory(string presetId, TargetCategory cat)
        {
            string pid = string.IsNullOrEmpty(presetId) ? "AirFirst" : presetId;
            PresetBaseSkipMasks.TryGetValue(pid, out int m);
            PresetBaseSkipMasks[pid] = m ^ CatBit(cat);
            Save();
        }

        public int GetEffectiveSkipMask(string presetId, WeaponInfo info)
        {
            if (info == null) return 0;
            string wk = WeaponKey(info);
            if (string.IsNullOrEmpty(wk)) return 0;
            string pid = string.IsNullOrEmpty(presetId) ? "AirFirst" : presetId;
            if (WeaponSkipMasks.TryGetValue(PresetWeaponKey(pid, wk), out int explicitMask))
                return explicitMask;
            PresetBaseSkipMasks.TryGetValue(pid, out int baseMask);
            return GetSmartDefaultDisabledMask(info) | baseMask;
        }

        public bool IsCategoryDisabled(string presetId, WeaponInfo info, TargetCategory cat)
        {
            return MaskHas(GetEffectiveSkipMask(presetId, info), cat);
        }

        public bool IsCategoryEnabled(string presetId, WeaponInfo info, TargetCategory cat)
        {
            return IsCategoryValidForWeapon(info, cat) && !IsCategoryDisabled(presetId, info, cat);
        }

        public void ToggleWeaponCategory(string presetId, WeaponInfo info, TargetCategory cat)
        {
            if (info == null) return;
            string wk = WeaponKey(info);
            if (string.IsNullOrEmpty(wk)) return;
            string pid = string.IsNullOrEmpty(presetId) ? "AirFirst" : presetId;
            string pk = PresetWeaponKey(pid, wk);
            int current = GetEffectiveSkipMask(pid, info);
            int next = current ^ CatBit(cat);
            int defaultMask = GetSmartDefaultDisabledMask(info);
            PresetBaseSkipMasks.TryGetValue(pid, out int baseMask);
            if (next == (defaultMask | baseMask)) WeaponSkipMasks.Remove(pk);
            else WeaponSkipMasks[pk] = next;
            Save();
        }

        public void SetWeaponCategoryEnabled(string presetId, WeaponInfo info, TargetCategory cat, bool enabled)
        {
            if (info == null || !IsCategoryValidForWeapon(info, cat)) return;
            bool currentlyEnabled = IsCategoryEnabled(presetId, info, cat);
            if (currentlyEnabled != enabled) ToggleWeaponCategory(presetId, info, cat);
        }

        // Pre-flight summary: how many custom entries the active preset carries (for the Hangar deck).
        public void GetPresetCustomCounts(
            string presetId,
            out int customOrders,
            out int customSkips,
            out int customRanges,
            out int customSalvos,
            out int disabledWeapons)
        {
            string prefix = (string.IsNullOrEmpty(presetId) ? "AirFirst" : presetId) + "::";
            customOrders = 0;
            customSkips = 0;
            customRanges = 0;
            customSalvos = 0;
            disabledWeapons = 0;
            foreach (var k in WeaponOrders.Keys)
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) customOrders++;
            foreach (var k in WeaponSkipMasks.Keys)
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) customSkips++;
            foreach (var k in WeaponRanges.Keys)
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) customRanges++;
            foreach (var k in WeaponSalvos.Keys)
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) customSalvos++;
            foreach (var kv in WeaponEnabledOverrides)
                if (kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !kv.Value) disabledWeapons++;
        }

        public bool HasCustomRange(string presetId, string weaponKey)
        {
            if (string.IsNullOrEmpty(weaponKey)) return false;
            return WeaponRanges.ContainsKey(PresetWeaponKey(presetId, weaponKey));
        }

        // Nuclear & Recon sensor pods are OFF by default so WSO never accidentally launches nukes!
        public static bool IsWeaponEnabledByDefault(string presetId, WeaponInfo info)
        {
            if (info == null) return false;
            if (info.nuclear) return false;
            string k = LowerCached(WeaponKey(info));
            if (k.Contains("eyeball")) return false;
            return true;
        }

        public bool IsWeaponAllowed(string presetId, WeaponInfo info)
        {
            if (info == null) return false;
            string key = WeaponKey(info);
            if (string.IsNullOrEmpty(key)) return false;
            if (WeaponEnabledOverrides.TryGetValue(PresetWeaponKey(presetId, key), out bool explicitVal))
                return explicitVal;
            return IsWeaponEnabledByDefault(presetId, info);
        }

        public void ToggleWeapon(string presetId, WeaponInfo info)
        {
            if (info == null) return;
            string key = WeaponKey(info);
            if (string.IsNullOrEmpty(key)) return;
            bool next = !IsWeaponAllowed(presetId, info);
            string pk = PresetWeaponKey(presetId, key);
            if (next == IsWeaponEnabledByDefault(presetId, info))
                WeaponEnabledOverrides.Remove(pk);
            else
                WeaponEnabledOverrides[pk] = next;
            Save();
        }

        public void GetWeaponRangeKm(
            string presetId,
            WeaponInfo info,
            out float minKm,
            out float maxKm,
            out float sliderMinKm,
            out float sliderCapKm,
            out bool isCustom)
        {
            GetDefaultRangeKm(presetId, info, out minKm, out maxKm, out sliderMinKm, out sliderCapKm);
            string wk = WeaponKey(info);
            string pk = PresetWeaponKey(presetId, wk);
            if (!string.IsNullOrEmpty(wk) && WeaponRanges.TryGetValue(pk, out var custom))
            {
                float stepGap = Mathf.Min(0.3f, (sliderCapKm - sliderMinKm) * 0.25f);
                minKm = Mathf.Clamp(custom.MinKm, sliderMinKm, sliderCapKm - stepGap);
                maxKm = Mathf.Clamp(custom.MaxKm, minKm + stepGap, sliderCapKm);
                isCustom = true;
                return;
            }
            isCustom = false;
        }

        public void SetWeaponRangeKm(string presetId, WeaponInfo info, float minKm, float maxKm, bool saveNow = true)
        {
            string wk = WeaponKey(info);
            if (string.IsNullOrEmpty(wk)) return;
            GetDefaultRangeKm(presetId, info, out _, out _, out float sliderMinKm, out float cap);
            float stepGap = Mathf.Min(0.3f, (cap - sliderMinKm) * 0.25f);
            minKm = Mathf.Clamp(minKm, sliderMinKm, cap - stepGap);
            maxKm = Mathf.Clamp(maxKm, minKm + stepGap, cap);
            WeaponRanges[PresetWeaponKey(presetId, wk)] = new WeaponRangeSetting { MinKm = minKm, MaxKm = maxKm };
            if (saveNow) Save();
        }

        public void ResetWeaponRange(string presetId, WeaponInfo info)
        {
            string wk = WeaponKey(info);
            if (!string.IsNullOrEmpty(wk) && WeaponRanges.Remove(PresetWeaponKey(presetId, wk)))
                Save();
        }

        // Hand-tuned weapon-by-weapon & preset-by-preset launch windows built directly from
        // Nuclear Option 0.35 Encyclopedia specs (minRange, maxRange, speed, RCS, guidance, role).
        // Slider bounds strictly match the real physical range of each weapon (zero useless dead space!).
        public static void GetDefaultRangeKm(
            string presetId,
            WeaponInfo info,
            out float defMinKm,
            out float defMaxKm,
            out float sliderMinKm,
            out float sliderCapKm)
        {
            if (info == null)
            {
                sliderMinKm = 0.2f;
                sliderCapKm = 15.0f;
                defMinKm = 1.0f;
                defMaxKm = 5.0f;
                return;
            }

            float rawMaxKm = info.targetRequirements.maxRange > 100f ? info.targetRequirements.maxRange / 1000f : 10.0f;
            float rawMinKm = info.targetRequirements.minRange > 50f ? info.targetRequirements.minRange / 1000f : 0.2f;

            // Full 0 km -> real physical max freedom (adaptive learner probes from max range inward and persists!).
            sliderCapKm = info.glideBomb ? Mathf.Max(rawMaxKm, 65.0f)
                : (info.bomb ? Mathf.Max(rawMaxKm, 18.0f) : Mathf.Max(rawMaxKm, 1.0f));
            sliderMinKm = 0.0f;

            bool isEcon = string.Equals(presetId, "Economy", StringComparison.OrdinalIgnoreCase);
            defMinKm = 0.0f;
            defMaxKm = isEcon ? Mathf.Max(1.0f, sliderCapKm * 0.82f) : sliderCapKm;
        }

        // Compact role/seeker badge for weapon rows and the inspector header.
        public static void GetWeaponBadge(WeaponInfo info, out string tag, out Color col, out string roleRu, out string roleEn)
        {
            tag = "AGM";
            col = new Color(0.92f, 0.74f, 0.28f, 1f);
            roleRu = "Ракета В-З";
            roleEn = "Air-to-Ground";
            if (info == null) return;

            string k = LowerCached(WeaponKey(info));

            if (info.nuclear)
            {
                tag = "NUKE";
                col = new Color(1.00f, 0.28f, 0.28f, 1f);
                roleRu = "Стратегическая / Ядерная";
                roleEn = "Nuclear Ordnance";
            }
            else if (info.effectiveness.antiRadar > 0.5f)
            {
                tag = "ARM";
                col = new Color(0.98f, 0.42f, 0.44f, 1f);
                roleRu = "Против РЛС / ПВО";
                roleEn = "Anti-Radar / SEAD";
            }
            else if (WsoFireControl.IsAam(info))
            {
                if (info.targetRequirements.maxRange >= 25000f)
                {
                    tag = "BVR";
                    col = new Color(0.32f, 0.78f, 0.96f, 1f);
                    roleRu = "В-В радар (ДВБ)";
                    roleEn = "Radar AAM (BVR)";
                }
                else
                {
                    tag = "IR";
                    col = new Color(0.96f, 0.62f, 0.16f, 1f);
                    roleRu = "В-В тепловая (ИК)";
                    roleEn = "IR Heat-Seeking";
                }
            }
            else if (info.laserGuided)
            {
                tag = "LASER";
                col = new Color(0.22f, 0.86f, 0.67f, 1f);
                roleRu = "Лазерная ракета";
                roleEn = "Laser-Guided";
            }
            else if (info.glideBomb)
            {
                tag = "GLIDE";
                col = new Color(0.24f, 0.80f, 0.88f, 1f);
                roleRu = "Планирующая бомба";
                roleEn = "Glide Bomb";
            }
            else if (info.overHorizon || info.strategic || info.targetRequirements.maxRange >= 50000f)
            {
                if (k.Contains("piledriver") || k.Contains("tusko"))
                {
                    tag = "TBM";
                    roleRu = "Баллистика / Сверхзвук";
                    roleEn = "Ballistic / Supersonic";
                }
                else
                {
                    tag = "CRUISE";
                    roleRu = "Крылатая / ПКР";
                    roleEn = "Cruise / Anti-Ship";
                }
                col = new Color(0.74f, 0.48f, 0.96f, 1f);
            }
            else if (info.bomb)
            {
                tag = "BOMB";
                col = new Color(0.84f, 0.74f, 0.48f, 1f);
                roleRu = "Управляемая бомба";
                roleEn = "Guided Bomb";
            }
        }

        public void MoveWeaponCategory(string presetId, string weaponKey, TargetCategory cat, int delta, Doctrine seedDoctrine = Doctrine.AirFirst, WeaponInfo seedInfo = null)
        {
            var list = GetOrCreateWeaponOrder(presetId, weaponKey, seedDoctrine, seedInfo);
            int idx = list.IndexOf(cat);
            if (idx < 0) return;
            int next = Mathf.Clamp(idx + delta, 0, list.Count - 1);
            if (next == idx) return;
            list.RemoveAt(idx);
            list.Insert(next, cat);
            Save();
        }

        // Accurate Unit Classification built directly from Nuclear Option 0.35 Encyclopedia specs!
        // Fixes the old bug where MSV MRAP (armor=3, val=1) was classified as HeavyArmor!
        public static TargetCategory Classify(Unit u)
        {
            if (u == null) return TargetCategory.LogisticsOther;
            if (u is Missile) return TargetCategory.IncomingMissile;
            if (u is Aircraft) return TargetCategory.Aircraft;
            if (u is Ship) return TargetCategory.Ship;

            string name = (u.unitName ?? "").ToLowerInvariant();
            var def = u.definition;
            bool hasRadar = def != null && def.typeIdentity.radar > 0.25f;
            bool highAA = def != null && def.roleIdentity.antiAir >= 0.55f;
            bool highAM = def != null && def.roleIdentity.antiMissile >= 0.50f;
            float armor = def != null ? def.armorTier : 1f;
            float val = def != null ? def.value : 1f;

            if (u is GroundVehicle)
            {
                // 1. SAMs, Radars, SPAAGs, CRAM, LADS, Fire Control (note: exclude unarmed tractors!)
                if ((hasRadar || highAA || highAM ||
                    name.Contains("sam") || name.Contains("radar") || name.Contains("spaag") ||
                    name.Contains("anvil") || name.Contains("aerosentry") || name.Contains("boltstrike") ||
                    name.Contains("stratolance") || name.Contains("cram") || name.Contains("lads") ||
                    name.Contains("hlt-hel") || name.Contains("air defense") || name.Contains("fire control"))
                    && !name.Contains("tractor"))
                {
                    return TargetCategory.SamRadarAA;
                }

                // 2. Heavy Armor = TRUE Main Battle Tanks (armor >= 5.0: Type-12 MBT, Spearhead MBT)
                if (armor >= 5.0f || name.Contains("mbt") || name.Contains("spearhead") || name.Contains("type-12"))
                {
                    return TargetCategory.HeavyArmor;
                }

                // 3. Logistics / Soft / Low-value recon (MRAP, Trucks, Fuel, Ammo, CEV, Tractors, val <= 2)
                if (name.Contains("mrap") || name.Contains("recon") || name.Contains("tractor") ||
                    name.Contains("flatbed") || name.Contains("fuel") || name.Contains("ammo") ||
                    name.Contains("munitions") || name.Contains("truck") || name.Contains("cev") ||
                    name.Contains("jackknife") || val <= 2f)
                {
                    return TargetCategory.LogisticsOther;
                }

                // 4. Medium Combat Vehicles / Artillery / MLRS / TBM Launchers / IFVs / APCs
                return TargetCategory.LightArtillery;
            }

            if (u is Building)
            {
                if (hasRadar || highAA || name.Contains("radar") || name.Contains("aaa") || name.Contains("irm-s1") || name.Contains("manpads"))
                    return TargetCategory.SamRadarAA;

                if (name.Contains("factory") || name.Contains("enrichment") || name.Contains("refinery") ||
                    name.Contains("hangar") || name.Contains("shelter") || name.Contains("bunker") ||
                    name.Contains("depot") || name.Contains("tower") || name.Contains("dam") ||
                    name.Contains("rocket") || (def != null && def.typeIdentity.strategic >= 0.25f))
                {
                    return TargetCategory.ProductionBuilding;
                }

                return TargetCategory.LogisticsOther;
            }

            return TargetCategory.LogisticsOther;
        }

        public static bool HasPointDefense(Unit u)
        {
            if (u == null) return false;
            if (u is Ship) return true;
            if (Classify(u) == TargetCategory.SamRadarAA) return true;
            if (u.definition != null && u.definition.roleIdentity.antiMissile >= 0.45f && !(u.unitName ?? "").ToLowerInvariant().Contains("tractor"))
                return true;
            return false;
        }

        public float GetWeight(Doctrine doctrine, TargetCategory cat, WeaponInfo weapon = null)
        {
            return GetWeight(doctrine, null, cat, weapon);
        }

        public float GetWeight(Doctrine doctrine, string presetId, TargetCategory cat, WeaponInfo weapon = null)
        {
            string pid = string.IsNullOrEmpty(presetId) ? doctrine.ToString() : presetId;
            if (weapon != null)
            {
                if (!IsCategoryValidForWeapon(weapon, cat)) return 0f;
                if (IsCategoryDisabled(pid, weapon, cat)) return 0f;
            }

            if (weapon != null && WsoFireControl.IsGroundOnlyOrdnance(weapon) &&
                (cat == TargetCategory.Aircraft || cat == TargetCategory.IncomingMissile))
            {
                return 0f;
            }
            if (weapon != null && WsoFireControl.IsAam(weapon) &&
                (cat != TargetCategory.Aircraft && cat != TargetCategory.IncomingMissile))
            {
                return 0f;
            }

            float w = GetBaseWeight(doctrine, pid, cat, weapon);

            // Cluster carriers & flagless submunition dispensers (GBM-500LR, ASD-16) are
            // dedicated area anti-surface weapons: guarantee a solid weight on every ground
            // category so no doctrine or custom order can starve them of armor, artillery,
            // AA, building or convoy targets.
            if (weapon != null && w < 0.62f &&
                (WsoFireControl.IsClusterCarrier(weapon) || WsoFireControl.IsFlaglessDispenser(weapon)))
            {
                switch (cat)
                {
                    case TargetCategory.SamRadarAA:
                    case TargetCategory.HeavyArmor:
                    case TargetCategory.LightArtillery:
                    case TargetCategory.ProductionBuilding:
                    case TargetCategory.LogisticsOther:
                        w = Mathf.Max(0.62f, weapon.effectiveness.antiSurface);
                        break;
                }
            }
            return w;
        }

        private static float WeightFromFilteredOrder(IList<TargetCategory> order, WeaponInfo weapon, TargetCategory cat, float topW, float botW)
        {
            int validCount = 0;
            int validRank = -1;
            for (int i = 0; i < order.Count; i++)
            {
                if (weapon != null && !IsCategoryValidForWeapon(weapon, order[i])) continue;
                if (order[i] == cat) validRank = validCount;
                validCount++;
            }
            if (validRank < 0) return -1f;
            if (validCount <= 1) return topW;
            return Mathf.Lerp(topW, botW, validRank / (float)(validCount - 1));
        }

        private float GetBaseWeight(Doctrine doctrine, string presetId, TargetCategory cat, WeaponInfo weapon)
        {
            string pid = string.IsNullOrEmpty(presetId) ? doctrine.ToString() : presetId;

            // 1. Per-preset, per-weapon custom priority ALWAYS wins (ranks only domain-valid categories).
            if (weapon != null)
            {
                string wk = WeaponKey(weapon);
                string pk = PresetWeaponKey(pid, wk);
                if (!string.IsNullOrEmpty(wk) && WeaponOrders.TryGetValue(pk, out var wlist))
                {
                    float cw = WeightFromFilteredOrder(wlist, weapon, cat, 4.2f, 0.40f);
                    if (cw >= 0f) return cw;
                }
            }

            // 2. Global CustomOrder respected when Custom preset is active (domain-filtered!).
            if (UsesCustomOrder(doctrine, pid))
            {
                float gw = WeightFromFilteredOrder(CustomOrder, weapon, cat, 4.0f, 0.45f);
                return gw >= 0f ? gw : 0.5f;
            }

            // 3. Smart per-weapon, per-doctrine default priority order (zero-alloc static arrays!).
            Doctrine baseDoc = GetEffectiveBaseDoctrine(doctrine, pid);
            if (weapon != null)
            {
                if (baseDoc == Doctrine.Economy && cat == TargetCategory.LogisticsOther)
                    return 0.08f;
                var smart = GetSmartDefaultWeaponOrderArray(baseDoc, weapon);
                float sw = WeightFromFilteredOrder(smart, weapon, cat, 4.2f, 0.45f);
                if (sw >= 0f) return sw;
            }

            switch (baseDoc)
            {
                case Doctrine.AirFirst:
                    switch (cat)
                    {
                        case TargetCategory.IncomingMissile: return 6.0f;
                        case TargetCategory.Aircraft: return 3.6f;
                        case TargetCategory.SamRadarAA: return 2.5f;
                        case TargetCategory.Ship: return 1.6f;
                        case TargetCategory.HeavyArmor: return 1.2f;
                        case TargetCategory.LightArtillery: return 0.85f;
                        case TargetCategory.ProductionBuilding: return 0.75f;
                        default: return 0.25f;
                    }
                case Doctrine.SEADFirst:
                    switch (cat)
                    {
                        case TargetCategory.IncomingMissile: return 6.0f;
                        case TargetCategory.SamRadarAA: return 4.5f;
                        case TargetCategory.Ship: return 2.4f;
                        case TargetCategory.Aircraft: return 1.9f;
                        case TargetCategory.ProductionBuilding: return 1.2f;
                        case TargetCategory.HeavyArmor: return 0.9f;
                        case TargetCategory.LightArtillery: return 0.75f;
                        default: return 0.20f;
                    }
                case Doctrine.HeavyFirst:
                    switch (cat)
                    {
                        case TargetCategory.IncomingMissile: return 5.5f;
                        case TargetCategory.HeavyArmor: return 3.8f;
                        case TargetCategory.Ship: return 3.4f;
                        case TargetCategory.SamRadarAA: return 2.6f;
                        case TargetCategory.ProductionBuilding: return 2.4f;
                        case TargetCategory.LightArtillery: return 1.4f;
                        case TargetCategory.Aircraft: return 1.2f;
                        default: return 0.20f;
                    }
                case Doctrine.Economy:
                    switch (cat)
                    {
                        case TargetCategory.IncomingMissile: return 6.0f;
                        case TargetCategory.SamRadarAA: return 3.0f;
                        case TargetCategory.Aircraft: return 2.4f;
                        case TargetCategory.Ship: return 2.2f;
                        case TargetCategory.HeavyArmor: return 2.0f;
                        case TargetCategory.ProductionBuilding: return 1.6f;
                        case TargetCategory.LightArtillery: return 0.7f;
                        default: return 0.08f; // Economy never wastes ordnance on val=1 trucks/MRAPs
                    }
                default:
                    return 1f;
            }
        }

        public void MoveCategory(TargetCategory cat, int delta)
        {
            int idx = CustomOrder.IndexOf(cat);
            if (idx < 0) return;
            int next = Mathf.Clamp(idx + delta, 0, CustomOrder.Count - 1);
            if (next == idx) return;
            CustomOrder.RemoveAt(idx);
            CustomOrder.Insert(next, cat);
            Save();
        }

        public void ToggleCategory(TargetCategory cat)
        {
            ToggleBaseCategory("Custom", cat);
        }

        public Sprite GetCategorySprite(TargetCategory cat)
        {
            EnsureCategorySprites();
            _categorySprites.TryGetValue(cat, out var sp);
            return sp;
        }

        private void EnsureCategorySprites()
        {
            if (_spritesBuilt) return;
            try
            {
                var enc = Encyclopedia.i;
                if (enc == null) return;

                void TryAdd(TargetCategory cat, UnitDefinition def)
                {
                    if (def == null || _categorySprites.ContainsKey(cat)) return;
                    Sprite sp = def.mapIcon != null ? def.mapIcon : (def.hostileIcon != null ? def.hostileIcon : def.friendlyIcon);
                    if (sp != null) _categorySprites[cat] = sp;
                }

                if (enc.aircraft != null && enc.aircraft.Count > 0) TryAdd(TargetCategory.Aircraft, enc.aircraft[0]);
                if (enc.ships != null && enc.ships.Count > 0) TryAdd(TargetCategory.Ship, enc.ships[0]);
                if (enc.missiles != null && enc.missiles.Count > 0) TryAdd(TargetCategory.IncomingMissile, enc.missiles[0]);

                if (enc.vehicles != null)
                {
                    foreach (var v in enc.vehicles)
                    {
                        if (v == null) continue;
                        string n = (v.unitName ?? "").ToLowerInvariant();
                        if (v.typeIdentity.radar > 0.25f || v.roleIdentity.antiAir >= 0.55f || n.Contains("boltstrike") || n.Contains("sam"))
                            TryAdd(TargetCategory.SamRadarAA, v);
                        else if (v.armorTier >= 5f || n.Contains("mbt") || n.Contains("spearhead"))
                            TryAdd(TargetCategory.HeavyArmor, v);
                        else if (n.Contains("munitions") || n.Contains("fuel") || n.Contains("mrap"))
                            TryAdd(TargetCategory.LogisticsOther, v);
                        else if (v.value >= 5f)
                            TryAdd(TargetCategory.LightArtillery, v);
                    }
                }

                if (enc.buildings != null)
                {
                    foreach (var b in enc.buildings)
                    {
                        if (b == null) continue;
                        if (b.typeIdentity.strategic >= 0.3f || (b.unitName ?? "").ToLowerInvariant().Contains("factory"))
                            TryAdd(TargetCategory.ProductionBuilding, b);
                        else
                            TryAdd(TargetCategory.LogisticsOther, b);
                    }
                }

                if (_categorySprites.Count > 0) _spritesBuilt = true;
            }
            catch { }
        }

        public static string CategoryLabel(TargetCategory cat, bool ru)
        {
            switch (cat)
            {
                case TargetCategory.IncomingMissile: return ru ? "Входящие ракеты" : "Incoming Missiles";
                case TargetCategory.SamRadarAA: return ru ? "ПВО и Радары (SEAD)" : "SAM / Radar / AA";
                case TargetCategory.Aircraft: return ru ? "Авиация" : "Aircraft / Helis";
                case TargetCategory.Ship: return ru ? "Корабли" : "Naval / Ships";
                case TargetCategory.HeavyArmor: return ru ? "Танки (ОБТ)" : "Heavy Armor (MBT)";
                case TargetCategory.LightArtillery: return ru ? "Бронетехника / Артиллерия / ПУ" : "Armor / Artillery / Launchers";
                case TargetCategory.ProductionBuilding: return ru ? "Заводы / Штабы / Базы" : "Factories / Strategic";
                default: return ru ? "Лёгкая техника / Грузовики" : "Soft / Recon / Trucks";
            }
        }

        private static string MaskToCsv(int mask)
        {
            if (mask == 0) return "";
            var parts = new List<string>(4);
            foreach (TargetCategory c in Enum.GetValues(typeof(TargetCategory)))
                if (MaskHas(mask, c)) parts.Add(c.ToString());
            return string.Join(",", parts);
        }

        private static int ParseMask(string csv)
        {
            int mask = 0;
            if (string.IsNullOrEmpty(csv)) return 0;
            foreach (var tok in csv.Split(','))
                if (Enum.TryParse(tok.Trim(), true, out TargetCategory c)) mask |= CatBit(c);
            return mask;
        }

        public void Save()
        {
            if (_loadFailed)
            {
                if (!_saveWarned)
                {
                    _saveWarned = true;
                    SalvoPlugin.Logger.LogWarning("[SALVO] Doctrine save skipped: salvo.custom.txt failed to load this session (fix or delete it and restart).");
                }
                return;
            }
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("order=" + string.Join(",", CustomOrder.Select(c => c.ToString())));
                sb.AppendLine("presets=" + string.Join("|", CustomPresets));
                foreach (var kv in CustomPresetBase)
                    sb.AppendLine("pbase:" + kv.Key + "=" + kv.Value);
                foreach (var kv in PresetBaseSkipMasks)
                    if (kv.Value != 0) sb.AppendLine("bskip:" + kv.Key + "=" + MaskToCsv(kv.Value));
                foreach (var kv in WeaponEnabledOverrides)
                    sb.AppendLine("wallow:" + kv.Key + "=" + (kv.Value ? "1" : "0"));
                foreach (var kv in WeaponOrders)
                    sb.AppendLine("worder:" + kv.Key + "=" + string.Join(",", kv.Value.Select(c => c.ToString())));
                foreach (var kv in WeaponSkipMasks)
                    sb.AppendLine("wskip:" + kv.Key + "=" + MaskToCsv(kv.Value));
                foreach (var kv in UnitSubOrders)
                    sb.AppendLine("usub:" + kv.Key + "=" + string.Join(",", kv.Value));
                foreach (var kv in WeaponRanges)
                    sb.AppendLine("wrange:" + kv.Key + "=" +
                        kv.Value.MinKm.ToString("0.00", CultureInfo.InvariantCulture) + "," +
                        kv.Value.MaxKm.ToString("0.00", CultureInfo.InvariantCulture));
                foreach (var kv in WeaponSalvos)
                    sb.AppendLine("wsalvo:" + kv.Key + "=" +
                        kv.Value.MinSalvo.ToString(CultureInfo.InvariantCulture) + "," +
                        kv.Value.MaxSalvo.ToString(CultureInfo.InvariantCulture));
                // Keep lines this version did not understand (never delete user data silently).
                for (int i = 0; i < _passthroughLines.Count; i++)
                    sb.AppendLine(_passthroughLines[i]);
                string tmp = _savePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (_loadedFromBackup)
                {
                    // We restored from .bak: the empty main file must not become the new backup.
                    try { if (File.Exists(_savePath) && new FileInfo(_savePath).Length == 0) File.Delete(_savePath); } catch { }
                }
                // Keep a .bak like the stats/profile savers: a logically corrupted in-memory
                // state must never overwrite the only copy without a rollback point.
                if (File.Exists(_savePath)) File.Replace(tmp, _savePath, _savePath + ".bak");
                else File.Move(tmp, _savePath);
                _loadedFromBackup = false;
                _saveWarned = false;
            }
            catch (Exception e)
            {
                try { string t = _savePath + ".tmp"; if (File.Exists(t)) File.Delete(t); } catch { }
                if (!_saveWarned)
                {
                    _saveWarned = true;
                    SalvoPlugin.Logger.LogWarning("[SALVO] Doctrine save failed: " + e.Message);
                }
            }
        }

        public void Load()
        {
            try
            {
                _migratedUnitSubKeys.Clear();
                _passthroughLines.Clear();
                _loadedFromBackup = false;
                string loadPath = _savePath;
                if ((!File.Exists(loadPath) || new FileInfo(loadPath).Length == 0) && File.Exists(_savePath + ".bak"))
                {
                    loadPath = _savePath + ".bak";
                    _loadedFromBackup = true;
                }
                if (!File.Exists(loadPath)) return;
                foreach (var raw in File.ReadAllLines(loadPath, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0)
                    {
                        if (!string.IsNullOrWhiteSpace(raw)) _passthroughLines.Add(raw);
                        continue;
                    }
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    if (k == "order" && !string.IsNullOrEmpty(v))
                    {
                        ParseOrderInto(v, CustomOrder);
                    }
                    else if (k == "presets")
                    {
                        CustomPresets.Clear();
                        foreach (var tok in v.Split('|'))
                        {
                            string trimmed = tok.Trim();
                            if (!string.IsNullOrWhiteSpace(trimmed) && !IsBuiltInPreset(trimmed) && !CustomPresets.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                                CustomPresets.Add(trimmed);
                        }
                    }
                    else if (k.StartsWith("pbase:") && !string.IsNullOrEmpty(v))
                    {
                        string pk = k.Substring(6).Trim();
                        if (!string.IsNullOrEmpty(pk)) CustomPresetBase[pk] = v.Trim();
                    }
                    else if (k.StartsWith("bskip:") && !string.IsNullOrEmpty(v))
                    {
                        string pk = k.Substring(6).Trim();
                        if (!string.IsNullOrEmpty(pk))
                        {
                            PresetBaseSkipMasks.TryGetValue(pk, out int old);
                            PresetBaseSkipMasks[pk] = old | ParseMask(v);
                        }
                    }
                    else if (k.StartsWith("worder:") && !string.IsNullOrEmpty(v))
                    {
                        string wk = k.Substring(7).Trim();
                        if (!string.IsNullOrEmpty(wk))
                        {
                            if (!wk.Contains("::")) wk = PresetWeaponKey("Custom", wk);
                            var list = new List<TargetCategory>();
                            ParseOrderInto(v, list);
                            WeaponOrders[wk] = list;
                        }
                    }
                    else if (k.StartsWith("wskip:") && !string.IsNullOrEmpty(v))
                    {
                        string wk = k.Substring(6).Trim();
                        if (!string.IsNullOrEmpty(wk))
                        {
                            if (!wk.Contains("::")) wk = PresetWeaponKey("Custom", wk);
                            WeaponSkipMasks[wk] = ParseMask(v);
                        }
                    }
                    else if (k.StartsWith("usub:") && !string.IsNullOrEmpty(v))
                    {
                        string wk = k.Substring(5).Trim();
                        if (!string.IsNullOrEmpty(wk) && wk.Contains("|"))
                        {
                            if (!wk.Contains("::")) wk = PresetWeaponKey("Custom", wk);
                            var list = new List<string>();
                            foreach (var tok in v.Split(','))
                            {
                                string t = tok.Trim();
                                if (!string.IsNullOrEmpty(t) && !list.Contains(t)) list.Add(t);
                            }
                            if (list.Count > 0) UnitSubOrders[wk] = list;
                        }
                    }
                    else if (k.StartsWith("wallow:") && !string.IsNullOrEmpty(v))
                    {
                        string wk = k.Substring(7).Trim();
                        if (!string.IsNullOrEmpty(wk))
                        {
                            if (!wk.Contains("::")) wk = PresetWeaponKey("Custom", wk);
                            WeaponEnabledOverrides[wk] = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                        }
                    }
                    else if (k == "disabled_wpn")
                    {
                        // Legacy v2 profile format: bare disabled-weapon list.
                        // Migrate it into the per-preset override map (Custom preset) instead
                        // of silently forgetting what the player had switched off.
                        foreach (var tok in v.Split('|'))
                        {
                            string t = tok.Trim();
                            if (string.IsNullOrWhiteSpace(t)) continue;
                            string key = t.Contains("::") ? t : PresetWeaponKey("Custom", t);
                            if (!WeaponEnabledOverrides.ContainsKey(key))
                                WeaponEnabledOverrides[key] = false;
                        }
                    }
                    else if (k.StartsWith("wrange:") && !string.IsNullOrEmpty(v))
                    {
                        string wk = k.Substring(7).Trim();
                        var parts = v.Split(',');
                        if (!string.IsNullOrEmpty(wk) && parts.Length == 2 &&
                            float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float mn) &&
                            float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float mx) &&
                            !float.IsNaN(mn) && !float.IsInfinity(mn) &&
                            !float.IsNaN(mx) && !float.IsInfinity(mx))
                        {
                            // Ignore stale non-aircraft laser turret entries from older versions (exact suffix after "::")
                            int sepIdx = wk.LastIndexOf("::", StringComparison.Ordinal);
                            string wNameOnly = sepIdx >= 0 ? wk.Substring(sepIdx + 2) : wk;
                            if (string.Equals(wNameOnly, "Laser", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(wNameOnly, "Laser Turret", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(wNameOnly, "Optical Laser", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(wNameOnly, "Laser PD", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(wNameOnly, "LaserCIWS", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(wNameOnly, "LADS", StringComparison.OrdinalIgnoreCase))
                                continue;
                            string storeKey = wk.Contains("::") ? wk : PresetWeaponKey("Custom", wk);
                            WeaponRanges[storeKey] = new WeaponRangeSetting { MinKm = mn, MaxKm = mx };
                        }
                        else _passthroughLines.Add(raw);
                    }
                    else if (k.StartsWith("wsalvo:") && !string.IsNullOrEmpty(v))
                    {
                        string wk = k.Substring(7).Trim();
                        var parts = v.Split(',');
                        if (!string.IsNullOrEmpty(wk) && parts.Length == 2 &&
                            int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sMin) &&
                            int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sMax))
                        {
                            sMin = Mathf.Clamp(sMin, 1, SalvoHardCap);
                            sMax = Mathf.Clamp(sMax, sMin, SalvoHardCap);
                            string storeKey = wk.Contains("::") ? wk : PresetWeaponKey("Custom", wk);
                            WeaponSalvos[storeKey] = new WeaponSalvoSetting { MinSalvo = sMin, MaxSalvo = sMax };
                        }
                        else _passthroughLines.Add(raw);
                    }
                    else if (k == "disabled_cat")
                    {
                        // Legacy global skip list: migrate to Custom preset's base skip mask only.
                        int legacy = ParseMask(v);
                        if (legacy != 0)
                        {
                            PresetBaseSkipMasks.TryGetValue("Custom", out int old);
                            PresetBaseSkipMasks["Custom"] = old | legacy;
                        }
                    }
                    else
                    {
                        // Unknown key: keep the raw line for the next Save.
                        _passthroughLines.Add(raw);
                    }
                }
            }
            catch (Exception e)
            {
                _loadFailed = true;
                SalvoPlugin.Logger.LogWarning("[SALVO] Doctrine config load failed, file left untouched this session: " + e.Message);
            }
        }

        private static void ParseOrderInto(string csv, List<TargetCategory> target)
        {
            var parsed = new List<TargetCategory>();
            foreach (var tok in csv.Split(','))
                if (Enum.TryParse(tok.Trim(), out TargetCategory c) && !parsed.Contains(c))
                    parsed.Add(c);
            foreach (TargetCategory c in Enum.GetValues(typeof(TargetCategory)))
                if (!parsed.Contains(c)) parsed.Add(c);
            target.Clear();
            target.AddRange(parsed);
        }
    }
}
