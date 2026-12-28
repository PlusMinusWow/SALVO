using System;
using System.Collections.Generic;
using UnityEngine;

namespace SALVO
{
    public struct TacticalSnapshot
    {
        public int SamCount;
        public int AirCount;
        public int ArmorCount;
        public int ShipCount;
        public int LightCount;
        public int BuildingCount;
        public int FriendlyLowAmmo;

        public string RecommendedRoleEn;
        public string RecommendedRoleRu;
        public string RecommendedLoadoutEn;
        public string RecommendedLoadoutRu;
        public Doctrine RecommendedDoctrine;

        public bool HasHotCluster;
        public GlobalPosition HotClusterPos;
        public string HotClusterLabel;
        public int HotClusterCount;
    }

    public sealed class WsoAdvisor
    {
        public TacticalSnapshot Snapshot;
        private float _nextScan;
        private readonly List<Unit> _enemies = new List<Unit>(128);
        private readonly List<bool> _enemyPd = new List<bool>(128);

        public void Update(Aircraft ac, WsoResupply resupply)
        {
            if (ac == null || ac.disabled || ac.NetworkHQ == null) return;
            if (Time.time < _nextScan) return;
            _nextScan = Time.time + 4.0f;

            var hq = ac.NetworkHQ;
            var s = new TacticalSnapshot();
            _enemies.Clear();
            _enemyPd.Clear();

            if (hq.trackingDatabase != null)
            {
                foreach (var kv in hq.trackingDatabase)
                {
                    var ti = kv.Value;
                    if (ti == null || !ti.Observed() || !ti.TryGetUnit(out Unit u) || u == null || u.disabled) continue;
                    if (u.NetworkHQ == null || u.NetworkHQ == hq || u is Missile) continue;
                    _enemies.Add(u);
                    _enemyPd.Add(WsoDoctrineStore.HasPointDefense(u));

                    switch (WsoDoctrineStore.Classify(u))
                    {
                        case TargetCategory.SamRadarAA: s.SamCount++; break;
                        case TargetCategory.Aircraft: s.AirCount++; break;
                        case TargetCategory.HeavyArmor: s.ArmorCount++; break;
                        case TargetCategory.Ship: s.ShipCount++; break;
                        case TargetCategory.LightArtillery: s.LightCount++; break;
                        case TargetCategory.ProductionBuilding: s.BuildingCount++; break;
                    }
                }
            }

            s.FriendlyLowAmmo = resupply != null ? resupply.UnitsNeedingSupply.Count : 0;

            // Recommend best mission, aircraft & loadout for current live battlefield
            if (s.SamCount >= 3)
            {
                s.RecommendedDoctrine = Doctrine.SEADFirst;
                s.RecommendedRoleEn = "SEAD · SUPPRESS AIR DEFENSE";
                s.RecommendedRoleRu = "SEAD · ПОДАВЛЕНИЕ ПВО";
                s.RecommendedLoadoutEn = "EW-25 Medusa / FS-20 · ARAD, Tusko, AGM-68 + Jammer";
                s.RecommendedLoadoutRu = "EW-25 Medusa / FS-20 · ПРР ARAD, Tusko, AGM-68 + РЭБ";
            }
            else if (s.AirCount >= 3)
            {
                s.RecommendedDoctrine = Doctrine.AirFirst;
                s.RecommendedRoleEn = "CAP · AIR SUPERIORITY";
                s.RecommendedRoleRu = "ПЕРЕХВАТ · ВОЗДУШНЫЙ БОЙ";
                s.RecommendedLoadoutEn = "FS-12 Revoker / Ifrit · Scythe, MMR-S3, IRM-S2";
                s.RecommendedLoadoutRu = "FS-12 Revoker / Ifrit · Scythe, MMR-S3, IRM-S2";
            }
            else if (s.ShipCount >= 2)
            {
                s.RecommendedDoctrine = Doctrine.HeavyFirst;
                s.RecommendedRoleEn = "ANTI-SHIP SATURATION STRIKE";
                s.RecommendedRoleRu = "ПРОТИВОКОРАБЕЛЬНЫЙ ЗАЛП";
                s.RecommendedLoadoutEn = "KR-67 / Darkreach · AShM-300, ALCM, Tusko-B";
                s.RecommendedLoadoutRu = "KR-67 / Darkreach · AShM-300, ALCM, Tusko-B";
            }
            else if (s.ArmorCount + s.LightCount >= 4)
            {
                s.RecommendedDoctrine = Doctrine.HeavyFirst;
                s.RecommendedRoleEn = "CAS · ARMOR COLUMN STRIKE";
                s.RecommendedRoleRu = "ШТУРМ · БРОНЕКОЛОННА";
                s.RecommendedLoadoutEn = "TA-30 Compass / Chicane · AGM-48, Lynchpin, PAB-125";
                s.RecommendedLoadoutRu = "TA-30 Compass / Chicane · AGM-48, Lynchpin, PAB-125";
            }
            else if (s.FriendlyLowAmmo >= 3)
            {
                s.RecommendedDoctrine = Doctrine.Economy;
                s.RecommendedRoleEn = "LOGISTICS · RESUPPLY FRONT";
                s.RecommendedRoleRu = "ЛОГИСТИКА · ПОДВОЗ БК";
                s.RecommendedLoadoutEn = "VL-49 Tarantula · Munitions Containers";
                s.RecommendedLoadoutRu = "VL-49 Tarantula · Контейнеры боеприпасов";
            }
            else
            {
                s.RecommendedDoctrine = Doctrine.AirFirst;
                s.RecommendedRoleEn = "MULTI-ROLE PATROL";
                s.RecommendedRoleRu = "МНОГОЦЕЛЕВОЙ ПАТРУЛЬ";
                s.RecommendedLoadoutEn = "FS-12 / TA-30 · Mixed AAM + AGM-48 / PAB-125";
                s.RecommendedLoadoutRu = "FS-12 / TA-30 · Смешанный В-В + AGM-48 / PAB-125";
            }

            // Find hottest enemy cluster (highest concentration of threats within 3 km)
            if (_enemies.Count > 0)
            {
                Unit bestCenter = null;
                int bestCount = 0;
                for (int i = 0; i < _enemies.Count; i++)
                {
                    var u = _enemies[i];
                    if (u is Aircraft) continue;
                    int cnt = 0;
                    Vector3 p = u.transform.position;
                    for (int j = 0; j < _enemies.Count; j++)
                    {
                        if (_enemies[j] is Aircraft) continue;
                        if ((_enemies[j].transform.position - p).sqrMagnitude <= 3000f * 3000f)
                            cnt += _enemyPd[j] ? 2 : 1;
                    }
                    if (cnt > bestCount) { bestCount = cnt; bestCenter = u; }
                }

                if (bestCenter != null)
                {
                    Vector3 g = bestCenter.transform.position - Datum.originPosition;
                    s.HasHotCluster = true;
                    s.HotClusterPos = new GlobalPosition(g.x, g.y, g.z);
                    s.HotClusterCount = bestCount;
                    s.HotClusterLabel = bestCenter.unitName ?? "Cluster";
                }
            }

            Snapshot = s;
        }
    }
}
