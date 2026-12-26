using UnityEngine;

namespace SALVO
{
    internal static class WsoLaserTrackManager
    {
        // Laser targets can be released in the terminal window: once ~2 s of flight remain the
        // seeker has a solid lock, so the channel can immediately lase the next target.
        private const float LaserTerminalReleaseTtiSeconds = 2.0f;
        private const float LaserMinGuidanceSeconds = 1.2f; // never drop the laser before the rocket can acquire/turn
        private const float LaserLostGraceSeconds = 0.5f;   // debounce IsLased snapshot (250 ms tick) before lost-lase release

        internal static bool IsLaserEarlyRelease(bool stationary, float flight, float tti, bool manuallyDropped)
        {
            if (manuallyDropped) return true;
            return stationary && flight >= LaserMinGuidanceSeconds && tti <= LaserTerminalReleaseTtiSeconds;
        }

        // A fired laser lock must never time out while its missile is still flying inbound.
        internal static bool IsLaserLockExpired(bool hasFired, int inboundCount, float expireTime, float now)
        {
            if (now < expireTime) return false;
            return !(hasFired && inboundCount > 0);
        }

        // Push the expiry to impact + margin when the lock times out with a missile still inbound.
        internal static float ExtendLaserExpireTime(float now, float tti)
        {
            float remain = (!float.IsInfinity(tti) && tti > 0f && tti < 120f) ? tti : 8f;
            return now + Mathf.Max(5f, remain + 2f);
        }

        // Lost-lase release needs a sustained absence (not one stale 250 ms designator snapshot)
        // and never happens before the missile has had time to acquire the spot.
        internal static bool IsLaserLostRelease(bool terminal, float flight, bool lasedNow, float notLasedSince, float now)
        {
            if (terminal || flight < LaserMinGuidanceSeconds) return false;
            if (lasedNow || notLasedSince <= 0f) return false;
            return now - notLasedSince >= LaserLostGraceSeconds;
        }
    }
}
