using UnityEngine;

namespace SALVO
{
    internal static class WsoGunFallback
    {
        // True when the target is already inside firing range, or we are closing / fast enough to overtake it.
        internal static bool CanCatchWithGun(
            Vector3 acPos,
            Vector3 acVel,
            float acSpeed,
            Vector3 tgtPos,
            Vector3 tgtVel,
            float gunRangeM)
        {
            float range = gunRangeM > 200f ? gunRangeM : 1800f;
            Vector3 to = tgtPos - acPos;
            float dist = to.magnitude;
            if (dist <= range * 0.95f) return true;
            if (dist < 1f) return true;
            Vector3 toDir = to / dist;
            float closingSpd = Vector3.Dot(acVel - tgtVel, toDir);
            float tgtSpd = tgtVel.magnitude;
            return closingSpd > 5f || acSpeed > tgtSpd * 1.02f;
        }

        // Gun target score: in-range + closest distance + closest angle off nose strictly dominate;
        // category/value is only a tiny 5% tie-breaker at equal range and angle.
        internal static float ComputeGunTargetScore(TargetCategory cat, float value, float aimCos, float dist, float gunRangeM)
        {
            float range = gunRangeM > 200f ? gunRangeM : 1800f;
            float fwd = Mathf.Clamp01(aimCos);
            float inRangeBoost = dist <= range ? 2.4f : 1.0f;
            float angleFactor = 0.04f + fwd * fwd * fwd * fwd * fwd * 1.60f;
            float r = dist / range;
            float distFactor = 1f / (0.18f + r * r);
            float catPrio;
            switch (cat)
            {
                case TargetCategory.IncomingMissile: catPrio = 5.5f; break;
                case TargetCategory.SamRadarAA: catPrio = 5.0f; break;
                case TargetCategory.Aircraft: catPrio = 4.8f; break;
                case TargetCategory.Ship: catPrio = 4.0f; break;
                case TargetCategory.HeavyArmor: catPrio = 3.0f; break;
                case TargetCategory.ProductionBuilding: catPrio = 2.2f; break;
                case TargetCategory.LightArtillery: catPrio = 1.8f; break;
                default: catPrio = 0.6f; break;
            }
            float valWeight = Mathf.Log(2.5f + Mathf.Max(0f, value));
            float prio = Mathf.Clamp(catPrio * valWeight, 0.35f, 8f);
            float prioFactor = 0.95f + 0.05f * (prio / 8f);
            return inRangeBoost * angleFactor * distFactor * prioFactor;
        }

        // Most-ammo gun station that can actually penetrate the target's armor (null if none).
        // MC-260: the 30mm rotary (armEff 4.0) cannot hurt a Type-12 MBT (6.0), the 127mm railgun can.
        internal static WeaponStation FindGunStationFor(Aircraft ac, Unit target)
        {
            if (ac == null || ac.weaponStations == null) return null;
            WeaponStation best = null;
            int bestAmmo = 0;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var ws = ac.weaponStations[i];
                if (!WsoFireControl.IsGunStation(ws)) continue;
                int a = WsoFireControl.GetStationGunAmmo(ws);
                if (a <= 0) continue;
                if (target != null && !WsoFireControl.CanPenetrateArmor(ws.WeaponInfo, target)) continue;
                if (best == null || a > bestAmmo)
                {
                    best = ws;
                    bestAmmo = a;
                }
            }
            return best;
        }

        // Score penalty for a gun-fallback target that already has our missile inbound: still
        // marked (the pilot is diving at it with the gun) but behind an unengaged target.
        internal static float ApplyGunInboundPenalty(float score, bool hasInbound)
        {
            return hasInbound ? score * 0.55f : score;
        }

        // Gun cue reach: a long dive-in window at winchester, a tight one while missiles remain
        // so a far SAM never paints a gun bracket over the close target in the nose.
        internal static float GunCueMaxDist(bool winchester, float gunRangeM)
        {
            return winchester
                ? Mathf.Clamp(gunRangeM * 1.25f, 7000f, 25000f)
                : Mathf.Clamp(gunRangeM * 1.35f, 3200f, 6000f);
        }
    }
}
