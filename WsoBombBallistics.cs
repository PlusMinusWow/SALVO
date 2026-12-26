using System;
using System.Reflection;
using UnityEngine;

namespace SALVO
{
    internal static class WsoBombBallistics
    {
        internal static readonly FieldInfo MissileFinAreaField =
            typeof(Missile).GetField("finArea", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        // cachedMass / cachedFinArea: pass > 0 from WeaponMeta to skip per-candidate prefab reads;
        // pass <= 0 to fall back to the prefab Missile (mass + fin area reflection) exactly as before.
        internal static bool EstimateBombCcip(
            Vector3 acPos,
            Vector3 acVel,
            Vector3 acFwd,
            float acAltAsl,
            float targetY,
            WeaponInfo info,
            Missile prefabM,
            out Vector3 impactPos,
            out float tof,
            float cachedMass = 250f,
            float cachedFinArea = 0.15f)
        {
            float g = 9.81f * (info != null && info.gravMult > 0.05f ? info.gravMult : 1f);

            // Real aerodynamic drag straight from the prefab Missile (mass, fin area, drag curve)
            // + real air density at release altitude. The game HUD (HUDBombingState.SetHUDWeaponState)
            // uses WeaponInfo.massPerRound, NOT the prefab rigidbody mass: using the wrong mass
            // overestimated the bomb's reach and released it early (bombs exploded short).
            float mass = info != null && info.massPerRound > 0f ? info.massPerRound : (cachedMass > 0f ? cachedMass : 250f);
            float finArea = cachedFinArea > 0f ? cachedFinArea : 0.15f;
            float dragCoef = info != null ? Mathf.Max(0f, info.dragCoef) : 0f;
            float airDensity = 1.225f;
            float airDensityGround = 1.225f;
            try { airDensity = LevelInfo.GetAirDensity(acAltAsl); } catch { }
            try { airDensityGround = LevelInfo.GetAirDensity(acAltAsl + (targetY - acPos.y)); } catch { }
            if (prefabM != null)
            {
                if (cachedFinArea <= 0f)
                {
                    try
                    {
                        if (MissileFinAreaField != null && MissileFinAreaField.GetValue(prefabM) is float fa && fa > 0.001f)
                            finArea = fa;
                    }
                    catch { }
                }
                try { float dc = prefabM.GetDragCoef(0.008726646f); if (dc >= 0f && !float.IsNaN(dc)) dragCoef = dc; } catch { }
            }
            // Same drag law as the game (no artificial clamp - a clamped value made light bombs
            // fly farther than they really do); only reject non-physical values.
            float dragBase = 0.5f * dragCoef * finArea / Mathf.Max(25f, mass);
            if (float.IsNaN(dragBase) || float.IsInfinity(dragBase) || dragBase < 0f) dragBase = 0f;
            dragBase = Mathf.Min(dragBase, 0.01f);
            // Air density rises while the bomb falls: a single density at release altitude
            // overestimated the range (bombs released too early, exploding short). The real
            // rigidbody feels denser air lower down, so blend release -> impact altitude.
            float altSpan = Mathf.Max(1f, acPos.y - targetY);

            float muzzle = info != null ? info.muzzleVelocity : 0f;
            Vector3 pos = acPos;
            Vector3 vel = acVel - Vector3.up * (g * 0.25f) + acFwd * muzzle;
            float t = 0f;

            // Zero-alloc velocity-midpoint integration: 20x0.25s + 140x0.50s = 75s flight time so
            // high-altitude and 45-deg lofted drops compute a real impact accurately.
            for (int step = 0; step < 160; step++)
            {
                float dt = step < 20 ? 0.25f : 0.50f;
                Vector3 prevPos = pos;
                float spd = vel.magnitude;
                float densFrac = Mathf.Clamp01((acPos.y - pos.y) / altSpan);
                float dragK = dragBase * Mathf.Lerp(airDensity, airDensityGround, densFrac);
                Vector3 accel = Vector3.down * g;
                if (dragK > 0f && spd > 1f)
                    accel -= (vel / spd) * (dragK * spd * spd);

                Vector3 vMid = vel + 0.5f * accel * dt;
                pos += vMid * dt;
                vel += accel * dt;
                t += dt;

                if (prevPos.y >= targetY && pos.y <= targetY)
                {
                    float frac = Mathf.Clamp01((prevPos.y - targetY) / Mathf.Max(0.01f, prevPos.y - pos.y));
                    impactPos = Vector3.Lerp(prevPos, pos, frac);
                    tof = Mathf.Max(0f, t - dt * (1f - frac));
                    return true;
                }
            }

            impactPos = pos;
            tof = t;
            return false;
        }

        internal static bool IsCcipOutOfForwardReach(float alongErr, float forwardPullM)
        {
            return alongErr < -forwardPullM;
        }
    }
}
