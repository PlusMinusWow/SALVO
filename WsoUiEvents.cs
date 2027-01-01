using UnityEngine;

namespace SALVO
{
    public enum CalloutKind
    {
        State,          // 0 (prio 4, cd 0.15s)
        Launch,         // 1 (prio 3, cd 0.70s)
        Jam,            // 2 (prio 4, cd 2.00s)
        Intercept,      // 3 (prio 2, cd 0.30s)
        Splash,         // 4 (prio 2, cd 0.30s)
        Alert,          // 5 (prio 1, cd 1.50s)
        Winchester,     // 6 (prio 2, cd 4.00s)
        Notched,        // 7 (prio 3, cd 1.50s)
        ThreatEvaded,   // 8 (prio 3, cd 1.20s)
        LastStand,      // 9 (prio 1, cd 1.00s)
        LowPower,       // 10 (prio 3, cd 8.00s)
        Rearmed         // 11 (prio 4, cd 3.00s)
    }

    public readonly struct TacticalCallout
    {
        public readonly CalloutKind Kind;
        public readonly string TitleEn;
        public readonly string TitleRu;
        public readonly string SubEn;
        public readonly string SubRu;
        public readonly int Priority;
        public readonly float Time;
        public readonly bool IsIrAlert;
        public readonly sbyte StateAudio; // 0 = other state cue, 1 = MP passive, 2 = armed, 3 = SAFE

        public TacticalCallout(
            CalloutKind kind,
            string titleEn,
            string titleRu,
            string subEn,
            string subRu,
            int priority,
            float time,
            bool isIrAlert = false,
            sbyte stateAudio = 0)
        {
            Kind = kind;
            TitleEn = titleEn ?? "";
            TitleRu = titleRu ?? "";
            SubEn = subEn ?? "";
            SubRu = subRu ?? "";
            Priority = priority;
            Time = time;
            IsIrAlert = isIrAlert;
            StateAudio = stateAudio;
        }
    }

    // Why fire control selected / highlighted a target ("! <reason>" marker).
    public enum PriorityReason
    {
        None = 0,
        Incoming = 1,
        Zone = 2,
        Urgent = 3,
        LrSam = 4,
        CloseFwd = 5,
        HighValue = 6
    }

    public static class PriorityReasonText
    {
        // Full compact reason for the planned marker / flight cue.
        public static string Short(bool ru, PriorityReason r)
        {
            switch (r)
            {
                case PriorityReason.Incoming: return ru ? "РАКЕТА" : "INBOUND";
                case PriorityReason.Zone: return ru ? "ЗОНА" : "ZONE";
                case PriorityReason.Urgent: return ru ? "ОТВЕТ" : "COUNTER";
                case PriorityReason.LrSam: return ru ? "ПВО" : "LR SAM";
                case PriorityReason.CloseFwd: return ru ? "БЛИЗКО" : "CLOSE";
                case PriorityReason.HighValue: return ru ? "ЦЕННАЯ" : "VALUE";
                default: return "";
            }
        }

        // Ultra-short suffix for world bracket tags (label + " " + tag).
        public static string BracketTag(bool ru, PriorityReason r)
        {
            switch (r)
            {
                case PriorityReason.Incoming: return ru ? "!РАКЕТА" : "!MSL";
                case PriorityReason.Zone: return ru ? "!ЗОНА" : "!ZONE";
                case PriorityReason.Urgent: return ru ? "!ОТВЕТ" : "!CTR";
                case PriorityReason.LrSam: return ru ? "!ПВО" : "!SAM";
                case PriorityReason.CloseFwd: return ru ? "!БЛИЗКО" : "!CLOSE";
                case PriorityReason.HighValue: return ru ? "!ЦЕННО" : "!VALUE";
                default: return "";
            }
        }

        // Note tag for low-value "ignore" targets (not an important-target "!" marker):
        // the WSO will not spend scarce ordnance on them, but still marks them for the gun.
        // Three-letter abbreviation of "игнорировать" / "ignore".
        public static string LowValueTag(bool ru)
        {
            return ru ? "ИГН" : "IGN";
        }
    }

    public readonly struct EngagedTargetView
    {
        public readonly Unit Target;
        public readonly int InboundCount;
        public readonly bool HasLaserLock;
        public readonly string WeaponShort;
        public readonly bool IsAam;
        public readonly bool IsLaser;
        public readonly bool IsGunTarget;
        public readonly PriorityReason Reason;
        public readonly bool LowValue;
        public bool Important => Reason != PriorityReason.None;

        public EngagedTargetView(Unit target, int inboundCount, bool hasLaserLock, string weaponShort, bool isAam = false, bool isLaser = false, bool isGunTarget = false, PriorityReason reason = PriorityReason.None, bool lowValue = false)
        {
            Target = target;
            InboundCount = inboundCount;
            HasLaserLock = hasLaserLock;
            WeaponShort = weaponShort ?? "";
            IsAam = isAam;
            IsLaser = isLaser;
            IsGunTarget = isGunTarget;
            Reason = reason;
            LowValue = lowValue;
        }
    }

    public readonly struct JamLinkView
    {
        public readonly Unit Target;
        public readonly int PodIndex;
        public readonly bool IsArh;
        public readonly bool IsSarhSource;

        public JamLinkView(Unit target, int podIndex, bool isArh, bool isSarhSource)
        {
            Target = target;
            PodIndex = podIndex;
            IsArh = isArh;
            IsSarhSource = isSarhSource;
        }
    }

    public readonly struct PlannedIntentView
    {
        public readonly Unit Target;
        public readonly string WeaponCode;
        public readonly string ActionShort; // e.g. "CLOSE 5.2k", "ALIGN", "CCIP", "POP UP", "SALVO 4+", "BEAMING", "FIRING"
        public readonly int KillChancePct;
        public readonly WsoIntentIcon IntentIcon;
        public readonly PriorityReason Reason;
        public readonly bool LowValue;
        public bool Important => Reason != PriorityReason.None;

        public PlannedIntentView(Unit target, string weaponCode, string actionShort, int killChancePct, WsoIntentIcon intentIcon = WsoIntentIcon.None, PriorityReason reason = PriorityReason.None, bool lowValue = false)
        {
            Target = target;
            WeaponCode = weaponCode ?? "";
            ActionShort = actionShort ?? "";
            KillChancePct = killChancePct;
            IntentIcon = intentIcon;
            Reason = reason;
            LowValue = lowValue;
        }
    }

    public static class WsoUiEvents
    {
        private const int Capacity = 16;
        private const int KindCount = 12;

        private struct Slot
        {
            public bool Used;
            public int Seq;
            public TacticalCallout Callout;
        }

        private static readonly Slot[] Slots = new Slot[Capacity];
        private static readonly float[] LastPushTime = { -999f, -999f, -999f, -999f, -999f, -999f, -999f, -999f, -999f, -999f, -999f, -999f };
        private static float _lastIrAlertPushTime = -999f;
        private static readonly float[] KindCooldown = { 0.15f, 0.70f, 2.00f, 0.30f, 0.30f, 1.50f, 4.00f, 1.50f, 1.20f, 1.00f, 8.00f, 3.00f };
        private static readonly int[] DefaultPriority = { 4, 3, 4, 2, 2, 1, 2, 3, 3, 1, 3, 4 };

        private static int _count;
        private static int _nextSeq;

        public static void Push(
            CalloutKind kind,
            string titleEn,
            string titleRu,
            string subEn,
            string subRu,
            int priority = -1,
            bool isIrAlert = false,
            sbyte stateAudio = 0)
        {
            int k = (int)kind;
            if (k < 0 || k >= KindCount) return;

            float now = Time.unscaledTime;
            bool separateIrCd = kind == CalloutKind.Alert && isIrAlert;
            if (separateIrCd)
            {
                if (now - _lastIrAlertPushTime < KindCooldown[k]) return;
            }
            else if (now - LastPushTime[k] < KindCooldown[k]) return;

            int prio = priority >= 0 ? priority : DefaultPriority[k];
            int targetIdx = -1;

            if (_count < Capacity)
            {
                for (int i = 0; i < Capacity; i++)
                {
                    if (!Slots[i].Used)
                    {
                        targetIdx = i;
                        break;
                    }
                }
            }
            else
            {
                int worstPrio = -1;
                int oldestSeq = int.MaxValue;
                for (int i = 0; i < Capacity; i++)
                {
                    if (!Slots[i].Used) continue;
                    int sp = Slots[i].Callout.Priority;
                    if (sp > worstPrio || (sp == worstPrio && Slots[i].Seq < oldestSeq))
                    {
                        worstPrio = sp;
                        oldestSeq = Slots[i].Seq;
                        targetIdx = i;
                    }
                }
                if (targetIdx < 0 || prio > worstPrio) return;
            }

            if (targetIdx < 0) return;

            bool wasUsed = Slots[targetIdx].Used;
            Slots[targetIdx] = new Slot
            {
                Used = true,
                Seq = ++_nextSeq,
                Callout = new TacticalCallout(kind, titleEn, titleRu, subEn, subRu, prio, now, isIrAlert, stateAudio)
            };
            if (!wasUsed) _count++;
            if (separateIrCd) _lastIrAlertPushTime = now;
            else LastPushTime[k] = now;
        }

        public static bool TryPop(out TacticalCallout callout)
        {
            if (_count <= 0)
            {
                callout = default;
                return false;
            }

            int bestIdx = -1;
            int bestPrio = int.MaxValue;
            int bestSeq = int.MaxValue;

            for (int i = 0; i < Capacity; i++)
            {
                if (!Slots[i].Used) continue;
                int sp = Slots[i].Callout.Priority;
                if (sp < bestPrio || (sp == bestPrio && Slots[i].Seq < bestSeq))
                {
                    bestPrio = sp;
                    bestSeq = Slots[i].Seq;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                _count = 0;
                callout = default;
                return false;
            }

            callout = Slots[bestIdx].Callout;
            Slots[bestIdx].Used = false;
            _count--;
            return true;
        }

        public static void Clear()
        {
            for (int i = 0; i < Capacity; i++)
                Slots[i] = default;
            for (int i = 0; i < KindCount; i++)
                LastPushTime[i] = -999f;
            _lastIrAlertPushTime = -999f;
            _count = 0;
            _nextSeq = 0;
        }
    }
}
