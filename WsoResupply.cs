using System;
using System.Collections.Generic;
using UnityEngine;

namespace SALVO
{
    public struct ResupplyUnitInfo
    {
        public Unit Unit;
        public string Name;
        public float AmmoPercent; // 0..1
        public float Distance;
        public bool OfficialRequest;
        public Sprite Icon;
    }

    public sealed class WsoResupply
    {
        public readonly List<ResupplyUnitInfo> UnitsNeedingSupply = new List<ResupplyUnitInfo>(32);
        public int MaxDisplayedMarkers = 4;
        private readonly HashSet<PersistentID> _seenBuffer = new HashSet<PersistentID>();
        private float _nextScan;

        public void Update(Aircraft ac, bool enabled, float ammoThreshold)
        {
            if (!enabled || ac == null || ac.disabled || ac.NetworkHQ == null)
            {
                UnitsNeedingSupply.Clear();
                return;
            }

            if (Time.time < _nextScan) return;
            _nextScan = Time.time + 1.0f;

            UnitsNeedingSupply.Clear();
            var hq = ac.NetworkHQ;
            Vector3 acPos = ac.transform.position;
            _seenBuffer.Clear();
            var seen = _seenBuffer;

            // 1. Official game RearmMissionController requests (top priority, replicated via SyncList)
            try
            {
                var rmc = hq.RearmMissionController;
                if (rmc != null && rmc.UnitsNeedingRearm != null)
                {
                    for (int i = 0; i < rmc.UnitsNeedingRearm.Count; i++)
                    {
                        var u = rmc.UnitsNeedingRearm[i];
                        if (u == null || u.disabled || u == ac || u.NetworkHQ != hq) continue;
                        if (!(u is GroundVehicle) && !(u is Ship)) continue;
                        if (!seen.Add(u.persistentID)) continue;
                        if (ac.IsClientOnly)
                        {
                            // Weapon.ammo is not a SyncVar on MP clients: show clean AMMO/БК without fake 0%.
                            AddUnit(u, acPos, true, -1f);
                        }
                        else
                        {
                            float lvl = GetUnitAmmoRatio(u, out bool hasWeapons);
                            if (!hasWeapons || lvl > ammoThreshold) continue;
                            AddUnit(u, acPos, true, lvl);
                        }
                    }
                }
            }
            catch { }

            // 2. Scan friendly ground vehicles & ships with low ammo (SP/Host only; Weapon.ammo is unsynced on MP clients)
            if (!ac.IsClientOnly)
            {
                var all = UnitRegistry.allUnits;
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        var u = all[i];
                        if (u == null || u.disabled || u == ac || u.NetworkHQ != hq) continue;
                        if (!(u is GroundVehicle) && !(u is Ship)) continue;
                        if (seen.Contains(u.persistentID)) continue;

                        float level = GetUnitAmmoRatio(u, out bool hasWeapons);
                        if (hasWeapons && level <= ammoThreshold)
                        {
                            seen.Add(u.persistentID);
                            AddUnit(u, acPos, false, level);
                        }
                    }
                }
            }

            UnitsNeedingSupply.Sort(ComparePriority);
        }

        // Official requests first, then closest + emptiest allies (so top 4 are highest priority).
        private static int ComparePriority(ResupplyUnitInfo a, ResupplyUnitInfo b)
        {
            if (a.OfficialRequest != b.OfficialRequest) return a.OfficialRequest ? -1 : 1;
            float sa = a.Distance + Mathf.Max(0f, a.AmmoPercent) * 4000f;
            float sb = b.Distance + Mathf.Max(0f, b.AmmoPercent) * 4000f;
            return sa.CompareTo(sb);
        }

        private void AddUnit(Unit u, Vector3 acPos, bool official, float precomputedLevel = -1f)
        {
            float lvl = precomputedLevel >= 0f ? Mathf.Clamp01(precomputedLevel) : -1f;
            Sprite sp = null;
            if (u.definition != null)
                sp = u.definition.friendlyIcon != null ? u.definition.friendlyIcon : u.definition.mapIcon;

            UnitsNeedingSupply.Add(new ResupplyUnitInfo
            {
                Unit = u,
                Name = u.unitName ?? "Unit",
                AmmoPercent = lvl,
                Distance = Vector3.Distance(u.transform.position, acPos),
                OfficialRequest = official,
                Icon = sp
            });
        }

        private static bool IsRearmableAmmoStation(Unit u, WeaponStation ws)
        {
            if (ws == null || ws.Weapons == null || ws.Weapons.Count == 0 || ws.FullAmmo <= 0) return false;
            WeaponInfo wi = ws.WeaponInfo;
            if (wi == null || wi.energy) return false;
            if (u is Ship ? !wi.rearmShip : !wi.rearmGround) return false;
            for (int i = 0; i < ws.Weapons.Count; i++)
            {
                var w = ws.Weapons[i];
                if (w != null && w.Rearmable) return true;
            }
            return false;
        }

        private static float GetUnitAmmoRatio(Unit u, out bool hasWeapons)
        {
            hasWeapons = false;
            if (u == null || u.weaponStations == null || u.weaponStations.Count == 0) return 1f;
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < u.weaponStations.Count; i++)
            {
                var ws = u.weaponStations[i];
                if (!IsRearmableAmmoStation(u, ws)) continue;
                float a = ws.GetAmmoLevel();
                if (float.IsNaN(a) || float.IsInfinity(a)) continue;
                hasWeapons = true;
                sum += Mathf.Clamp01(a);
                count++;
            }
            return count > 0 ? sum / count : 1f;
        }
    }
}
