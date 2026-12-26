using UnityEngine;

namespace SALVO
{
    internal static class WsoMissileIntercept
    {
        private const int IrSalvoMinPlanned = 2; // one shot + one immediate follow-up if the first fails

        // Sequential budget for a staggered IR engagement: at least one shot + one immediate
        // follow-up; the learner/user salvo can raise the budget above that.
        internal static int ComputeIrStaggerPlanned(int plannedSalvo)
        {
            return Mathf.Max(IrSalvoMinPlanned, plannedSalvo);
        }

        // Radar BVR AAM envelope helper (range >= 25 km); shared by intercept/selection logic.
        internal static bool IsRadarBvrAam(WeaponInfo info)
        {
            return WsoFireControl.IsAam(info) && info.targetRequirements.maxRange >= 25000f;
        }
    }
}
