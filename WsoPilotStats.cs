using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace SALVO
{
    public sealed class WsoPilotStats
    {
        private static readonly FieldInfo DamageCreditField =
            typeof(Unit).GetField("damageCredit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private sealed class WeaponCareerStat
        {
            public int Shots;
            public int Kills;
            public int Hits;
            public int Intercepted;
        }

        public struct WeaponCareerRow
        {
            public string Weapon;
            public int Shots;
            public int Kills;
            public int Hits;
            public int Intercepted;
            public float HitRate01;
        }

        private readonly string _statsPath;
        private readonly Dictionary<string, WeaponCareerStat> _weapons = new Dictionary<string, WeaponCareerStat>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _nemesisCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _killerWeaponCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private Aircraft _trackedAc;
        private IDictionary _trackedAcDamageCredit;
        private bool _wasAlive;
        private bool _dirty;
        private bool _loadFailed;
        private bool _saveWarned;
        private bool _loadedFromBackup;
        private float _nextSaveUnscaled;

        public int SortieKillsTotal { get; private set; }
        public int SortieKillsSam { get; private set; }
        public int SortieKillsAir { get; private set; }
        public int SortieKillsArmor { get; private set; }
        public int SortieKillsShip { get; private set; }
        public int SortieKillsOther { get; private set; }

        public int CareerKills { get; private set; }
        public int CareerDeaths { get; private set; }
        public int CareerShots { get; private set; }
        public int CareerHits { get; private set; }
        public float CareerHitRate01 => CareerShots > 0 ? Mathf.Clamp01((float)CareerHits / CareerShots) : 0f;

        public WsoPilotStats()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrWhiteSpace(docs))
                docs = BepInEx.Paths.BepInExRootPath;
            string dir = Path.Combine(docs, "SALVO");
            try { Directory.CreateDirectory(dir); } catch { }
            _statsPath = Path.Combine(dir, "salvo_pilot_stats.txt");
            Load();
        }

        public void Update(Aircraft ac, WsoDefense defense)
        {
            if (ac != null && !ac.disabled && (ac != _trackedAc || !_wasAlive))
            {
                if (_wasAlive && _trackedAc != null && _trackedAc.disabled)
                    RecordDeath(defense);

                ResetSortieCounters();
                _trackedAc = ac;
                _wasAlive = true;
                _trackedAcDamageCredit = GetDamageCredit(ac);
            }
            else if (_wasAlive && (ac == null || ac.disabled || (_trackedAc != null && _trackedAc.disabled)))
            {
                // Only credit death when the tracked aircraft is confirmed disabled (not destroyed on
                // scene reload / menu return / MP-client transition where Unity reports == null).
                bool trackedDisabled = _trackedAc != null && _trackedAc.disabled;
                if (trackedDisabled)
                {
                    RecordDeath(defense);
                }

                _wasAlive = false;
                if (ac == null)
                {
                    _trackedAc = null;
                    _trackedAcDamageCredit = null;
                }
            }

            if (_dirty && Time.unscaledTime >= _nextSaveUnscaled)
            {
                _nextSaveUnscaled = Time.unscaledTime + 10f;
                SaveIfDirty();
            }
        }

        public void Shutdown()
        {
            SaveIfDirty();
        }

        public void ResetCareer()
        {
            ResetSortieCounters();
            CareerKills = 0;
            CareerDeaths = 0;
            CareerShots = 0;
            CareerHits = 0;
            _weapons.Clear();
            _nemesisCounts.Clear();
            _killerWeaponCounts.Clear();
            _loadFailed = false;
            _dirty = true;
            SaveIfDirty();
        }

        public enum KillFeedStyle
        {
            Self = 0,
            HumanPlayer = 1,
            PlayerKilled = 2,
            EpicUpset = 3,
            BaseOrNuke = 4,
            Assist = 5
        }

        public struct KillFeedEvent
        {
            public TargetCategory Category;
            public string AttackerName;
            public Sprite AttackerIcon;
            public string WeaponCode;
            public string TargetName;
            public Sprite TargetIcon;
            public bool IsGun;
            public bool IsSelf;
            public KillFeedStyle Style;
        }

        public event Action<KillFeedEvent> OnPlayerKill;

        public void EmitExternalHumanKill(KillFeedEvent ev)
        {
            ev.Style = KillFeedStyle.HumanPlayer;
            ev.IsSelf = false;
            try { OnPlayerKill?.Invoke(ev); } catch { }
        }

        public void EmitFeedEvent(KillFeedEvent ev)
        {
            ev.IsSelf = (ev.Style == KillFeedStyle.Self);
            try { OnPlayerKill?.Invoke(ev); } catch { }
        }

        public void RecordSortieKill(
            TargetCategory cat,
            string weaponCode = null,
            string targetName = null,
            bool isGun = false,
            string attackerName = null,
            Sprite attackerIcon = null,
            Sprite targetIcon = null,
            bool suppressFeed = false)
        {
            SortieKillsTotal++;
            switch (cat)
            {
                case TargetCategory.SamRadarAA:
                    SortieKillsSam++;
                    break;
                case TargetCategory.Aircraft:
                    SortieKillsAir++;
                    break;
                case TargetCategory.HeavyArmor:
                case TargetCategory.LightArtillery:
                    SortieKillsArmor++;
                    break;
                case TargetCategory.Ship:
                    SortieKillsShip++;
                    break;
                default:
                    SortieKillsOther++;
                    break;
            }
            if (suppressFeed) return;
            try
            {
                OnPlayerKill?.Invoke(new KillFeedEvent
                {
                    Category = cat,
                    AttackerName = attackerName ?? "",
                    AttackerIcon = attackerIcon,
                    WeaponCode = weaponCode ?? "",
                    TargetName = targetName ?? "",
                    TargetIcon = targetIcon,
                    IsGun = isGun,
                    IsSelf = true,
                    Style = KillFeedStyle.Self
                });
            }
            catch { }
        }

        public void RecordEpisodeOutcome(string weaponKey, int shots, int hits, int intercepted, int misses, bool killed)
        {
            int s = Math.Max(0, shots);
            int h = Math.Max(0, hits);
            int ic = Math.Max(0, intercepted);

            CareerShots += s;
            CareerHits += h;
            if (killed) CareerKills++;

            string cleanWpn = CleanToken(weaponKey);
            if (!string.IsNullOrEmpty(cleanWpn))
            {
                if (!_weapons.TryGetValue(cleanWpn, out var st))
                {
                    st = new WeaponCareerStat();
                    _weapons[cleanWpn] = st;
                }
                st.Shots += s;
                st.Hits += h;
                st.Intercepted += ic;
                if (killed) st.Kills++;
            }

            _dirty = true;
        }

        public string FormatSortieCompact(bool ru)
        {
            if (SortieKillsTotal <= 0)
                return ru ? "УБИТО 0" : "KILLS 0";

            var ic = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(64);
            sb.Append(ru ? "УБИТО " : "KILLS ");
            sb.Append(SortieKillsTotal.ToString(ic));
            sb.Append(" (");

            bool needSep = false;
            void AppendCat(string label, int val)
            {
                if (val <= 0) return;
                if (needSep) sb.Append(' ');
                sb.Append(label);
                sb.Append(' ');
                sb.Append(val.ToString(ic));
                needSep = true;
            }

            if (ru)
            {
                AppendCat("ПВО", SortieKillsSam);
                AppendCat("В-В", SortieKillsAir);
                AppendCat("ОБТ", SortieKillsArmor);
                AppendCat("КОР", SortieKillsShip);
                AppendCat("ПРЧ", SortieKillsOther);
            }
            else
            {
                AppendCat("SAM", SortieKillsSam);
                AppendCat("AIR", SortieKillsAir);
                AppendCat("MBT", SortieKillsArmor);
                AppendCat("SHP", SortieKillsShip);
                AppendCat("OTH", SortieKillsOther);
            }

            sb.Append(')');
            return sb.ToString();
        }

        public List<WeaponCareerRow> GetTopWeapons(int max = 4)
        {
            var list = new List<WeaponCareerRow>(_weapons.Count);
            foreach (var kv in _weapons)
            {
                var st = kv.Value;
                list.Add(new WeaponCareerRow
                {
                    Weapon = kv.Key,
                    Shots = st.Shots,
                    Kills = st.Kills,
                    Hits = st.Hits,
                    Intercepted = st.Intercepted,
                    HitRate01 = st.Shots > 0 ? Mathf.Clamp01((float)st.Hits / st.Shots) : 0f
                });
            }

            list.Sort((a, b) =>
            {
                int cmp = b.Shots.CompareTo(a.Shots);
                return cmp != 0 ? cmp : b.Kills.CompareTo(a.Kills);
            });

            if (max > 0 && list.Count > max)
                list.RemoveRange(max, list.Count - max);

            return list;
        }

        public string FormatTopNemesis(bool ru)
        {
            if (_nemesisCounts.Count == 0)
                return ru ? "ПОТЕРЬ НЕТ" : "NO DEATHS RECORDED";

            var entries = GetSortedCounts(_nemesisCounts);
            int take = Math.Min(2, entries.Count);
            var ic = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(96);
            sb.Append(ru ? "ВРАГИ: " : "NEMESIS: ");
            for (int i = 0; i < take; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(ic, "{0} ({1})", entries[i].Key, entries[i].Value);
            }
            return sb.ToString();
        }

        public List<string> GetCoachingTips(bool ru, int max = 2)
        {
            var tips = new List<string>(Math.Max(1, max));
            if (max <= 0) return tips;

            // 1. Top nemesis / killer weapon counter-tactic
            if (_nemesisCounts.Count > 0)
            {
                var nemList = GetSortedCounts(_nemesisCounts);
                string topNem = nemList[0].Key;
                string topWpn = _killerWeaponCounts.Count > 0 ? GetSortedCounts(_killerWeaponCounts)[0].Key : "";
                tips.Add(BuildNemesisTip(topNem, topWpn, ru));
            }

            // 2. Weapon efficiency or interception coaching tip
            if (tips.Count < max && _weapons.Count > 0)
            {
                string worstIntWpn = null;
                float worstIntRatio = 0.399f;
                string worstHitWpn = null;
                float worstHitRate = 0.35f;

                foreach (var kv in _weapons)
                {
                    var st = kv.Value;
                    if (st.Shots < 6) continue;

                    float intRatio = (float)st.Intercepted / st.Shots;
                    if (intRatio >= 0.40f && intRatio > worstIntRatio)
                    {
                        worstIntRatio = intRatio;
                        worstIntWpn = kv.Key;
                    }

                    float hitRate = (float)st.Hits / st.Shots;
                    if (hitRate < worstHitRate)
                    {
                        worstHitRate = hitRate;
                        worstHitWpn = kv.Key;
                    }
                }

                if (!string.IsNullOrEmpty(worstIntWpn))
                {
                    tips.Add(ru
                        ? $"{worstIntWpn}: высокий перехват ({Mathf.RoundToInt(worstIntRatio * 100f)}%) - увеличь залп или подави ПВО"
                        : $"{worstIntWpn}: high intercept ({Mathf.RoundToInt(worstIntRatio * 100f)}%) - bigger salvo or SEAD first");
                }
                else if (!string.IsNullOrEmpty(worstHitWpn))
                {
                    tips.Add(ru
                        ? $"{worstHitWpn}: низкое попадание ({Mathf.RoundToInt(worstHitRate * 100f)}%) - стреляй ближе и ровнее"
                        : $"{worstHitWpn}: low hit rate ({Mathf.RoundToInt(worstHitRate * 100f)}%) - launch closer on boresight");
                }
            }

            if (tips.Count == 0)
            {
                tips.Add(ru
                    ? "Летай дальше - аналитика уточняется"
                    : "Keep flying - analytics tune as data grows");
            }

            return tips;
        }

        public static int EstimateKillChancePct(
            WeaponInfo info,
            TargetCategory cat,
            int corridorLayers,
            float distM,
            float maxM,
            float offBoresightDeg,
            int plannedSalvo,
            WsoAdaptiveLearner learner)
        {
            float basePk = (info != null && info.pK > 0.01f) ? Mathf.Clamp(info.pK, 0.15f, 0.95f) : 0.55f;

            int layers = Mathf.Max(0, corridorLayers);
            float pdFactor = layers <= 0 ? 1.0f : Mathf.Pow(0.68f, Mathf.Min(layers, 4));
            if (layers > 0 && info != null && info.maxSpeed >= 900f)
                pdFactor = Mathf.Lerp(pdFactor, 1.0f, 0.25f);

            float rangeFactor = 1.0f;
            if (maxM > 1f)
            {
                float rRatio = Mathf.Clamp01(distM / maxM);
                if (rRatio > 0.72f)
                    rangeFactor = Mathf.Lerp(1.0f, 0.62f, (rRatio - 0.72f) / 0.28f);
            }

            float angleFactor = 1.0f;
            if (offBoresightDeg > 20f)
                angleFactor = Mathf.Lerp(1.0f, 0.65f, Mathf.Clamp01((offBoresightDeg - 20f) / 70f));

            float effPerShot = Mathf.Clamp(basePk * pdFactor * rangeFactor * angleFactor, 0.05f, 0.95f);
            int salvo = Mathf.Clamp(plannedSalvo, 1, 8);
            float salvoPk = 1f - Mathf.Pow(1f - effPerShot, salvo);

            if (learner != null && info != null && learner.RuleCount > 0)
            {
                string wk = WsoDoctrineStore.WeaponKey(info);
                if (!string.IsNullOrEmpty(wk))
                {
                    bool blendedExact = false;
                    int aaBucket = WsoAdaptiveLearner.GetAaBucket(layers);
                    if (learner.TryGetRule(wk, cat, aaBucket, out int rKills, out int rFails, out float rWr))
                    {
                        int samples = rKills + rFails;
                        if (samples >= 3)
                        {
                            float w = Mathf.Clamp01((samples - 1) / 10f) * 0.55f;
                            salvoPk = Mathf.Lerp(salvoPk, rWr, w);
                            blendedExact = true;
                        }
                    }

                    if (!blendedExact)
                    {
                        learner.GetWeaponInstruments(wk, out _, out _, out float wr, out int totalShots, out _);
                        if (totalShots >= 3 && wr >= 0f)
                        {
                            float w = Mathf.Clamp01((totalShots - 1) / 16f) * 0.30f;
                            salvoPk = Mathf.Lerp(salvoPk, wr, w);
                        }
                    }
                }
            }

            return Mathf.Clamp(Mathf.RoundToInt(salvoPk * 100f), 5, 98);
        }

        private void ResetSortieCounters()
        {
            SortieKillsTotal = 0;
            SortieKillsSam = 0;
            SortieKillsAir = 0;
            SortieKillsArmor = 0;
            SortieKillsShip = 0;
            SortieKillsOther = 0;
        }

        private void RecordDeath(WsoDefense defense)
        {
            CareerDeaths++;
            string killerName = "";
            string killerWeapon = "";

            IDictionary dc = _trackedAcDamageCredit ?? GetDamageCredit(_trackedAc);
            if (dc != null && dc.Count > 0)
            {
                PersistentID selfId = _trackedAc != null ? _trackedAc.persistentID : PersistentID.None;
                PersistentID bestPid = PersistentID.None;
                float bestVal = -1f;
                var ic = CultureInfo.InvariantCulture;

                foreach (DictionaryEntry de in dc)
                {
                    try
                    {
                        if (!(de.Key is PersistentID pid) || pid.NotValid || pid == selfId) continue;
                        float val = 1f;
                        if (de.Value != null)
                        {
                            try { val = Convert.ToSingle(de.Value, ic); } catch { val = 1f; }
                        }
                        if (val > bestVal)
                        {
                            bestVal = val;
                            bestPid = pid;
                        }
                    }
                    catch { }
                }

                if (!bestPid.NotValid && UnitRegistry.TryGetUnit(bestPid, out Unit killer) && killer != null)
                    killerName = CleanToken(killer.unitName);
            }

            if (defense != null && (Time.time - defense.LastThreatTime) < 12f)
            {
                if (string.IsNullOrEmpty(killerName))
                    killerName = CleanToken(defense.LastThreatOwnerName);
                killerWeapon = CleanToken(defense.LastThreatName);
            }

            if (!string.IsNullOrEmpty(killerName))
                IncrementCount(_nemesisCounts, killerName);
            if (!string.IsNullOrEmpty(killerWeapon))
                IncrementCount(_killerWeaponCounts, killerWeapon);

            _dirty = true;
        }

        private static string BuildNemesisTip(string nemesis, string weapon, bool ru)
        {
            string probe = ((nemesis ?? "") + " " + (weapon ?? "")).ToLowerInvariant();
            if (probe.Contains("stratolance") || probe.Contains("boltstrike") || probe.Contains("sam") ||
                probe.Contains("linebreaker") || probe.Contains("radar") || probe.Contains("hlt") ||
                probe.Contains("aaa") || probe.Contains("flak") || probe.Contains("s-2") || probe.Contains("s2") ||
                ((probe.Contains("sarh") || probe.Contains("arh")) && !probe.Contains("revoker") && !probe.Contains("ifrit")))
            {
                return ru
                    ? $"{nemesis}: отворот 90, РЭБ и малая высота"
                    : $"{nemesis}: notch 90 deg, jam, stay low";
            }

            if (probe.Contains("corvette") || probe.Contains("frigate") || probe.Contains("destroyer") ||
                probe.Contains("carrier") || probe.Contains("dynamo") || probe.Contains("hyperion") ||
                probe.Contains("ship") || probe.Contains("naval"))
            {
                return ru
                    ? $"{nemesis}: пускай низковысотные залпы с дистанции"
                    : $"{nemesis}: use standoff sea-skimmer salvos";
            }

            if (probe.Contains("revoker") || probe.Contains("ifrit") || probe.Contains("vortex") ||
                probe.Contains("compass") || probe.Contains("cricket") || probe.Contains("darkreach") ||
                probe.Contains("chicane") || probe.Contains("tarantula") || probe.Contains("medusa") ||
                probe.Contains("irm") || probe.Contains("air"))
            {
                return ru
                    ? $"{nemesis}: держи резерв В-В и бей на ДВБ"
                    : $"{nemesis}: keep AAM reserve and fight BVR";
            }

            return ru
                ? $"{nemesis}: включай РЭБ/ЛТЦ заранее и не иди в лоб"
                : $"{nemesis}: pre-flare/jam and avoid head-on runs";
        }

        private static List<KeyValuePair<string, int>> GetSortedCounts(Dictionary<string, int> dict)
        {
            var list = new List<KeyValuePair<string, int>>(dict.Count);
            foreach (var kv in dict)
                list.Add(kv);
            list.Sort((a, b) =>
            {
                int cmp = b.Value.CompareTo(a.Value);
                return cmp != 0 ? cmp : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static void IncrementCount(Dictionary<string, int> dict, string key)
        {
            if (dict.TryGetValue(key, out int cur)) dict[key] = cur + 1;
            else dict[key] = 1;
        }

        private static IDictionary GetDamageCredit(Unit u)
        {
            if (u == null || DamageCreditField == null) return null;
            try { return DamageCreditField.GetValue(u) as IDictionary; }
            catch { return null; }
        }

        private static string CleanToken(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            return s.Replace('|', ' ').Replace('=', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private void Load()
        {
            try
            {
                // Prefer the last good backup when the main file is missing or empty
                // (SaveIfDirty writes .bak on every atomic replace): a wiped file must not
                // silently reset the whole career.
                string loadPath = _statsPath;
                if ((!File.Exists(loadPath) || new FileInfo(loadPath).Length == 0) && File.Exists(_statsPath + ".bak"))
                {
                    loadPath = _statsPath + ".bak";
                    _loadedFromBackup = true;
                    SalvoPlugin.Logger.LogWarning($"[SALVO] Pilot stats missing/empty, restoring from backup '{loadPath}'");
                }
                if (!File.Exists(loadPath)) return;
                string[] lines = File.ReadAllLines(loadPath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;

                    string[] parts = line.Split('|');
                    if (parts.Length < 2) continue;

                    string tag = parts[0];
                    if (string.Equals(tag, "CAREER", StringComparison.OrdinalIgnoreCase))
                    {
                        for (int p = 1; p < parts.Length; p++)
                        {
                            if (!TryParseKv(parts[p], out string k, out int v)) continue;
                            if (k == "kills") CareerKills = Math.Max(0, v);
                            else if (k == "deaths") CareerDeaths = Math.Max(0, v);
                            else if (k == "shots") CareerShots = Math.Max(0, v);
                            else if (k == "hits") CareerHits = Math.Max(0, v);
                        }
                    }
                    else if (string.Equals(tag, "WPN", StringComparison.OrdinalIgnoreCase) && parts.Length >= 3)
                    {
                        string wKey = CleanToken(parts[1]);
                        if (string.IsNullOrEmpty(wKey)) continue;
                        var st = new WeaponCareerStat();
                        for (int p = 2; p < parts.Length; p++)
                        {
                            if (!TryParseKv(parts[p], out string k, out int v)) continue;
                            if (k == "shots") st.Shots = Math.Max(0, v);
                            else if (k == "kills") st.Kills = Math.Max(0, v);
                            else if (k == "hits") st.Hits = Math.Max(0, v);
                            else if (k == "int") st.Intercepted = Math.Max(0, v);
                        }
                        _weapons[wKey] = st;
                    }
                    else if (string.Equals(tag, "NEM", StringComparison.OrdinalIgnoreCase) && parts.Length >= 3)
                    {
                        string nem = CleanToken(parts[1]);
                        if (string.IsNullOrEmpty(nem)) continue;
                        if (TryParseKv(parts[2], out _, out int cnt) && cnt > 0)
                            _nemesisCounts[nem] = cnt;
                    }
                    else if (string.Equals(tag, "KWPN", StringComparison.OrdinalIgnoreCase) && parts.Length >= 3)
                    {
                        string kwpn = CleanToken(parts[1]);
                        if (string.IsNullOrEmpty(kwpn)) continue;
                        if (TryParseKv(parts[2], out _, out int cnt) && cnt > 0)
                            _killerWeaponCounts[kwpn] = cnt;
                    }
                }
            }
            catch (Exception ex)
            {
                _loadFailed = true;
                SalvoPlugin.Logger?.LogWarning($"[SALVO][Stats] Failed to load career stats (writes paused to prevent data loss): {ex.Message}");
            }
        }

        private static bool TryParseKv(string token, out string key, out int value)
        {
            key = "";
            value = 0;
            int eq = token.IndexOf('=');
            if (eq <= 0 || eq >= token.Length - 1) return false;
            key = token.Substring(0, eq).Trim().ToLowerInvariant();
            return int.TryParse(token.Substring(eq + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private void SaveIfDirty()
        {
            if (!_dirty || _loadFailed) return;
            string tmp = _statsPath + ".tmp";
            string bak = _statsPath + ".bak";
            try
            {
                var ic = CultureInfo.InvariantCulture;
                var sb = new StringBuilder(1024);
                sb.AppendLine("# SALVO Pilot Career Stats v1");
                sb.AppendFormat(ic, "CAREER|kills={0}|deaths={1}|shots={2}|hits={3}\n",
                    CareerKills, CareerDeaths, CareerShots, CareerHits);

                foreach (var kv in _weapons)
                {
                    var st = kv.Value;
                    sb.AppendFormat(ic, "WPN|{0}|shots={1}|kills={2}|hits={3}|int={4}\n",
                        CleanToken(kv.Key), st.Shots, st.Kills, st.Hits, st.Intercepted);
                }

                foreach (var kv in _nemesisCounts)
                    sb.AppendFormat(ic, "NEM|{0}|count={1}\n", CleanToken(kv.Key), kv.Value);

                foreach (var kv in _killerWeaponCounts)
                    sb.AppendFormat(ic, "KWPN|{0}|count={1}\n", CleanToken(kv.Key), kv.Value);

                string dir = Path.GetDirectoryName(_statsPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (_loadedFromBackup)
                {
                    // We restored from .bak: the empty main file must not become the new backup.
                    try { if (File.Exists(_statsPath) && new FileInfo(_statsPath).Length == 0) File.Delete(_statsPath); } catch { }
                    _loadedFromBackup = false;
                }
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(_statsPath)) File.Replace(tmp, _statsPath, bak);
                else File.Move(tmp, _statsPath);
                _dirty = false;
                _saveWarned = false;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                if (!_saveWarned)
                {
                    _saveWarned = true;
                    SalvoPlugin.Logger?.LogWarning($"[SALVO][Stats] Failed to save career stats: {ex.Message}");
                }
            }
        }
    }
}
