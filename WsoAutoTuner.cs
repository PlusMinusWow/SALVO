using UnityEngine;

namespace SALVO
{
    // Automatic tuning rules (Wave 18 foundation, switched on per-setting incrementally).
    // Pure functions of the live situation only — no state, no Unity objects — so every rule is
    // locked by the diag selftest before it is wired to a live path (architect S0 step).
    internal static class WsoAutoTuner
    {
        // Defensive AAM reserve from the actual threat picture: about 1.5 missiles per incoming
        // missile, never more than a third of the pure AAMs on board, never above the hard cap.
        // A heavy (cruise/strategic/nuclear) inbound bypasses the reserve entirely in fire
        // control; this value only guards ordinary threats.
        internal static int AutoReserveAam(int totalPureAam, int incomingThreats)
        {
            if (totalPureAam <= 0 || incomingThreats <= 0) return 0;
            int byThreat = Mathf.CeilToInt(incomingThreats * 1.5f);
            int byStock = totalPureAam / 3;
            return Mathf.Clamp(Mathf.Min(byThreat, byStock), 0, 4);
        }

        // Flare cadence from the IR picture: panic-fast when a missile is about to arrive or
        // several IR threats are inbound, thrifty when the flare stock is nearly gone.
        internal static FlareProfile AutoFlareProfile(float closestIrTtiSec, int incomingIrCount, float flareAmmoFrac)
        {
            if (closestIrTtiSec > 0f && closestIrTtiSec < 6f) return FlareProfile.Aggressive;
            if (incomingIrCount >= 2) return FlareProfile.Aggressive;
            if (flareAmmoFrac >= 0f && flareAmmoFrac < 0.25f) return FlareProfile.Conservative;
            return FlareProfile.Balanced;
        }

        // ECM notch window from stored energy: spend early when the capacitor is fat, late when lean.
        internal static EcmWindowProfile AutoEcmWindowProfile(float chargeFrac)
        {
            if (chargeFrac > 0.6f) return EcmWindowProfile.Earlier;
            if (chargeFrac >= 0f && chargeFrac < 0.25f) return EcmWindowProfile.Later;
            return EcmWindowProfile.Balanced;
        }
    }
}
