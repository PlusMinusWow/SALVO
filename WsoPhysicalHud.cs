using System;
using System.Reflection;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine;

namespace SALVO
{
    // True native 3D HUD integration:
    // - Left 2 lines directly ABOVE airspeed (PhysicalSpeedGauge): mode + weapon/range-gate
    // - Right 2 lines directly ABOVE climb rate (PhysicalClimbrateGauge): ammo/EW + sortie PK/systems
    // - Visor alert directly ABOVE bearing (PhysicalHMDCenter): notch, IR auto-throttle, callouts, cues
    // Zero overlap with FUEL, THROTTLE, GEAR, attitude ball, or cockpit in both 1st and 3rd person.
    internal sealed class WsoPhysicalHud
    {
        private static readonly BindingFlags PrivateInst =
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static readonly FieldInfo FieldAirspeed = typeof(PhysicalSpeedGauge).GetField("airspeedDisplay", PrivateInst);
        private static readonly FieldInfo FieldClimbRate = typeof(PhysicalClimbrateGauge).GetField("climbRateDisplay", PrivateInst);
        private static readonly FieldInfo FieldBearing = typeof(PhysicalHMDCenter).GetField("bearingReadout", PrivateInst);
        private static readonly FieldInfo FieldThrottleLabel = typeof(PhysicalThrottleGauge).GetField("throttleLabel", PrivateInst);

        private Aircraft _boundAc;
        private TextMeshPro _leftTop;
        private TextMeshPro _leftBot;
        private TextMeshPro _rightTop;
        private TextMeshPro _rightBot;
        private TextMeshPro _visorAlert;
        private TextMeshPro _autoThrTag;

        private bool _visible;
        private string _lastLT, _lastLB, _lastRT, _lastRB, _lastAlert, _lastAutoThr;
        private Color _lastLTCol, _lastLBCol, _lastRTCol, _lastRBCol, _lastAlertCol, _lastAutoThrCol;

        public void HideAll()
        {
            if (!_visible) return;
            _visible = false;
            SetActiveSafe(_leftTop, false);
            SetActiveSafe(_leftBot, false);
            SetActiveSafe(_rightTop, false);
            SetActiveSafe(_rightBot, false);
            SetActiveSafe(_visorAlert, false);
            SetActiveSafe(_autoThrTag, false);
        }

        public void Dispose()
        {
            DestroyClone(ref _leftTop);
            DestroyClone(ref _leftBot);
            DestroyClone(ref _rightTop);
            DestroyClone(ref _rightBot);
            DestroyClone(ref _visorAlert);
            DestroyClone(ref _autoThrTag);
            _boundAc = null;
            _visible = false;
            ClearCache();
        }

        public bool Update3D(
            Aircraft ac,
            bool show,
            bool armed,
            Doctrine doctrine,
            WsoFireControl fc,
            WsoDefense def,
            WsoEnergyEW ew,
            WsoPilotStats stats,
            WsoDoctrineStore store,
            string activePresetId,
            int reserveAam,
            bool showSortieStats,
            bool showNotch,
            bool calloutActive,
            string calloutTitle,
            string calloutSub,
            Color calloutCol,
            string flightCue,
            int flightCueLevel,
            bool flightCueNearCursor,
            HudAccentPreset accent,
            bool ru,
            bool isMpClient)
        {
            if (!show || ac == null || ac.disabled)
            {
                HideAll();
                return false;
            }

            try
            {
                if (!TryBind(ac))
                {
                    HideAll();
                    return false;
                }

                _visible = true;
                bool plain = WsoTheme.PlainLabels;
                Color accCol = WsoTheme.GetAccentWorld(accent);

                // Left Top: SALVO+ mode (above airspeed)
                string modeStr = FormatModeLabel(doctrine, armed, isMpClient, ru, plain);
                Color modeCol = isMpClient ? WsoTheme.TextMuted : (armed ? accCol : WsoTheme.WorldAmber);
                ApplyTmp(_leftTop, modeStr, modeCol, ref _lastLT, ref _lastLTCol, true);

                // Left Bottom: active weapon + distance + IN/FAR/CLS range gate
                string wpnStr = FormatWeaponLine(armed, fc, isMpClient, ru, plain, out Color wpnCol);
                ApplyTmp(_leftBot, wpnStr, wpnCol, ref _lastLB, ref _lastLBCol, !string.IsNullOrEmpty(wpnStr));

                // Right Top: AAM/GUN · DEF/JAM/LSR% (or AUTO-THR 0% when cutting throttle for IR)
                string ewStr = FormatEwAmmoLine(ac, def, ew, fc, store, activePresetId, reserveAam, ru, plain, accCol, out Color ewCol);
                ApplyTmp(_rightTop, ewStr, ewCol, ref _lastRT, ref _lastRTCol, true);

                // Right Bottom: compact K/PK% when stats enabled, else active hardware systems + [6]
                string rbStr;
                Color rbCol;
                int tot = stats != null ? stats.SortieKillsTotal : 0;
                int pk = fc != null ? fc.ActiveKillChancePct : 0;
                if (showSortieStats && stats != null && (tot > 0 || pk > 0))
                {
                    string kPrefix = ru ? "\u0423" : "K";
                    bool lastStand = fc != null && fc.LastStandActive;
                    rbStr = pk > 0
                        ? (lastStand ? $"{kPrefix}{tot} \u00B7 PK {pk}% !" : $"{kPrefix}{tot} \u00B7 PK {pk}%")
                        : $"{kPrefix}{tot}";
                    rbCol = lastStand
                        ? WsoTheme.WorldCrimson
                        : (pk >= 70 ? WsoTheme.WorldPhosphor : (pk > 0 && pk < 40 ? WsoTheme.WorldAmber : WsoTheme.WorldBlue));
                }
                else
                {
                    rbStr = FormatSystemsLine(def, ew, isMpClient, ru, plain);
                    rbCol = WsoTheme.TextSub;
                }
                ApplyTmp(_rightBot, rbStr, rbCol, ref _lastRB, ref _lastRBCol, !string.IsNullOrEmpty(rbStr));

                // Visor Alert (cleanly ABOVE bearing readout, visible in 1st & 3rd person)
                if (_visorAlert != null)
                {
                    string alertStr = "";
                    Color alertCol = WsoTheme.WorldAmber;

                    if (def != null && def.UnderAttack && showNotch && def.Notch.Active)
                    {
                        if (def.Notch.IsNotched)
                        {
                            bool ecmOn = def.JammerActive;
                            alertStr = ru
                                ? (ecmOn ? "\u0421\u041E\u0420\u0412\u0410\u041D\u041E \u00B7 \u0420\u042D\u0411" : "\u0421\u041E\u0420\u0412\u0410\u041D\u041E")
                                : (ecmOn ? "NOTCHED \u00B7 ECM" : "NOTCHED");
                            alertCol = ecmOn ? WsoTheme.WorldViolet : WsoTheme.WorldPhosphor;
                        }
                        else
                        {
                            float distKm = (def.UrgentRadarDist < float.MaxValue * 0.5f) ? def.UrgentRadarDist * 0.001f : 0f;
                            int deg = Mathf.Clamp(Mathf.RoundToInt(def.Notch.DegreesToNotch), 0, 180);
                            string head = ru
                                ? (plain ? "\u041F\u041E\u0412\u0415\u0420\u041D\u0418 90\u00B0" : "\u041E\u0422\u0412\u041E\u0420\u041E\u0422 90\u00B0")
                                : (plain ? "TURN 90\u00B0" : "NOTCH 90\u00B0");
                            alertStr = distKm > 0.05f
                                ? $"{head} \u00B7 {WsoTheme.FmtKm(distKm)}{(ru ? "\u043A" : "k")} ({deg}\u00B0)"
                                : $"{head} ({deg}\u00B0)";
                            alertCol = WsoTheme.WorldCrimson;
                        }
                    }
                    else if (def != null && def.AutoThrottleActive)
                    {
                        alertStr = ru ? "\u0410\u0412\u0422\u041E\u0413\u0410\u0417 0% \u00B7 \u0418\u041A" : "AUTO-THR 0% \u00B7 IR";
                        alertCol = WsoTheme.WorldAmber;
                    }
                    else if (def != null && def.SuggestCutThrottleForIr)
                    {
                        alertStr = ru ? "\u0413\u0410\u0417 0 \u00B7 \u0418\u041A" : "THR 0 \u00B7 IR";
                        alertCol = WsoTheme.WorldCrimson;
                    }
                    else if (calloutActive && !string.IsNullOrEmpty(calloutTitle))
                    {
                        alertStr = string.IsNullOrEmpty(calloutSub)
                            ? calloutTitle
                            : $"{calloutTitle} \u00B7 {calloutSub}";
                        alertCol = calloutCol;
                    }
                    else if (armed && !flightCueNearCursor && !string.IsNullOrEmpty(flightCue))
                    {
                        alertStr = WsoCombatHud.CompactFlightCue(flightCue, ru);
                        alertCol = flightCueLevel < 0
                            ? WsoTheme.WorldViolet
                            : (flightCueLevel >= 3 ? WsoTheme.WorldPhosphor : (flightCueLevel == 2 ? WsoTheme.WorldAmber : WsoTheme.WorldBlue));
                    }

                    if (!string.IsNullOrEmpty(alertStr))
                        alertStr = WsoTheme.SanitizeAscii(alertStr);
                    ApplyTmp(_visorAlert, alertStr, alertCol, ref _lastAlert, ref _lastAlertCol, !string.IsNullOrEmpty(alertStr));
                }

                // Auto-throttle indicator directly beside native THROTTLE gauge
                if (_autoThrTag != null)
                {
                    bool autoThr = def != null && def.AutoThrottleActive;
                    string thrStr = autoThr ? (ru ? "\u0410\u0412\u0422\u041E 0%" : "AUTO 0%") : "";
                    ApplyTmp(_autoThrTag, thrStr, WsoTheme.WorldAmber, ref _lastAutoThr, ref _lastAutoThrCol, autoThr);
                }

                return true;
            }
            catch
            {
                HideAll();
                return false;
            }
        }

        private bool TryBind(Aircraft ac)
        {
            if (HUDModeManager.i == null || !HUDModeManager.i.IsPhysical3D) return false;
            if (PhysicalHUDRoot.i == null || PhysicalHUDAppManager.i == null) return false;

            if (_boundAc == ac && _leftTop != null && _rightTop != null)
                return true;

            Dispose();

            PhysicalHUDApp[] apps = PhysicalHUDAppManager.i.Apps;
            if (apps == null) return false;

            PhysicalSpeedGauge spdApp = null;
            PhysicalClimbrateGauge vsiApp = null;
            PhysicalThrottleGauge thrApp = null;
            for (int i = 0; i < apps.Length; i++)
            {
                var a = apps[i];
                if (a == null) continue;
                if (spdApp == null && a is PhysicalSpeedGauge sg) spdApp = sg;
                else if (vsiApp == null && a is PhysicalClimbrateGauge cg) vsiApp = cg;
                else if (thrApp == null && a is PhysicalThrottleGauge tg) thrApp = tg;
                if (spdApp != null && vsiApp != null && thrApp != null) break;
            }

            if (spdApp == null || vsiApp == null) return false;

            var spd = FieldAirspeed?.GetValue(spdApp) as TextMeshPro;
            var vsi = FieldClimbRate?.GetValue(vsiApp) as TextMeshPro;
            if (spd == null || vsi == null) return false;

            float lStep = Mathf.Max(spd.rectTransform.rect.height, spd.fontSize * 0.13f);
            float rStep = Mathf.Max(vsi.rectTransform.rect.height, vsi.fontSize * 0.13f);

            _leftTop = CloneHudTmp(spd, "SALVO_3D_Mode", new Vector3(0f, lStep * 2.05f, 0f), null);
            _leftBot = CloneHudTmp(spd, "SALVO_3D_Wpn", new Vector3(0f, lStep * 1.15f, 0f), null);
            _rightTop = CloneHudTmp(vsi, "SALVO_3D_Ew", new Vector3(0f, rStep * 2.05f, 0f), null);
            _rightBot = CloneHudTmp(vsi, "SALVO_3D_Stats", new Vector3(0f, rStep * 1.15f, 0f), null);

            if (thrApp != null)
            {
                var thr = FieldThrottleLabel?.GetValue(thrApp) as TextMeshPro;
                if (thr != null)
                {
                    float tStep = Mathf.Max(thr.rectTransform.rect.height, thr.fontSize * 0.13f);
                    _autoThrTag = CloneHudTmp(thr, "SALVO_3D_AutoThr", new Vector3(0f, -tStep * 1.15f, 0f), null);
                }
            }

            PhysicalHMDCenter hmd = PhysicalHUDRoot.i.HMDCenterController;
            if (hmd != null)
            {
                var bearing = FieldBearing?.GetValue(hmd) as TextMeshPro;
                if (bearing != null)
                {
                    float vStep = Mathf.Max(bearing.rectTransform.rect.height, bearing.fontSize * 0.13f);
                    _visorAlert = CloneHudTmp(bearing, "SALVO_3D_Alert", new Vector3(0f, vStep * 1.35f, 0f), TextAlignmentOptions.Center);
                }
            }

            if (_leftTop == null || _rightTop == null)
            {
                Dispose();
                return false;
            }

            _boundAc = ac;
            ClearCache();
            return true;
        }

        private static TextMeshPro CloneHudTmp(TextMeshPro template, string name, Vector3 localOffset, TextAlignmentOptions? overrideAlign, float fontScale = 0.78f)
        {
            if (template == null || template.transform.parent == null) return null;

            GameObject go = UnityEngine.Object.Instantiate(template.gameObject, template.transform.parent);
            go.name = name;

            for (int i = go.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(go.transform.GetChild(i).gameObject);

            var behaviours = go.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] != null && !(behaviours[i] is TextMeshPro))
                    UnityEngine.Object.Destroy(behaviours[i]);
            }

            var tmp = go.GetComponent<TextMeshPro>();
            if (tmp == null)
            {
                UnityEngine.Object.Destroy(go);
                return null;
            }

            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.fontSize = template.fontSize * fontScale;
            if (overrideAlign.HasValue)
                tmp.alignment = overrideAlign.Value;
            tmp.text = "";

            go.transform.localPosition = template.transform.localPosition + localOffset;
            go.transform.localRotation = template.transform.localRotation;
            go.transform.localScale = template.transform.localScale;
            go.SetActive(false);
            return tmp;
        }

        private static void ApplyTmp(TextMeshPro tmp, string text, Color col, ref string lastText, ref Color lastCol, bool active)
        {
            if (tmp == null) return;
            if (tmp.gameObject.activeSelf != active)
                tmp.gameObject.SetActive(active);
            if (!active) return;

            if (!string.Equals(lastText, text, StringComparison.Ordinal))
            {
                lastText = text;
                tmp.text = text;
            }
            if (lastCol != col)
            {
                lastCol = col;
                tmp.color = col;
            }
        }

        private static void SetActiveSafe(TextMeshPro tmp, bool active)
        {
            if (tmp != null && tmp.gameObject.activeSelf != active)
                tmp.gameObject.SetActive(active);
        }

        private static void DestroyClone(ref TextMeshPro tmp)
        {
            if (tmp != null)
            {
                try { UnityEngine.Object.Destroy(tmp.gameObject); } catch { }
                tmp = null;
            }
        }

        private void ClearCache()
        {
            _lastLT = _lastLB = _lastRT = _lastRB = _lastAlert = _lastAutoThr = null;
            _lastLTCol = _lastLBCol = _lastRTCol = _lastRBCol = _lastAlertCol = _lastAutoThrCol = Color.clear;
        }

        private static string FormatModeLabel(Doctrine d, bool armed, bool isMpClient, bool ru, bool plain)
        {
            if (isMpClient) return "SALVO+ MP";
            if (!armed) return ru ? "SALVO+ \u0412\u042B\u041A\u041B" : (plain ? "SALVO+ OFF" : "SALVO+ SAFE");

            string doc;
            if (plain)
            {
                switch (d)
                {
                    case Doctrine.SEADFirst:  doc = ru ? "\u041F\u0412\u041E" : "ANTI-AA"; break;
                    case Doctrine.HeavyFirst: doc = ru ? "\u0422\u0410\u041D\u041A\u0418" : "TANKS"; break;
                    case Doctrine.Economy:    doc = ru ? "\u042D\u041A\u041E\u041D" : "SAVE"; break;
                    case Doctrine.Custom:     doc = ru ? "\u0421\u0412\u041E\u0419" : "MY"; break;
                    default:                  doc = ru ? "\u0410\u0412\u0418\u0410" : "PLANES"; break;
                }
            }
            else
            {
                switch (d)
                {
                    case Doctrine.SEADFirst:  doc = ru ? "\u041F\u0412\u041E" : "SEAD"; break;
                    case Doctrine.HeavyFirst: doc = ru ? "\u0411\u0420\u041E\u041D" : "HEAVY"; break;
                    case Doctrine.Economy:    doc = ru ? "\u042D\u041A\u041E\u041D" : "ECON"; break;
                    case Doctrine.Custom:     doc = ru ? "\u0421\u0412\u041E\u042F" : "CUSTOM"; break;
                    default:                  doc = ru ? "\u0412\u041E\u0417\u0414" : "AIR"; break;
                }
            }
            return "SALVO+ " + doc;
        }

        private static string FormatSystemsLine(WsoDefense def, WsoEnergyEW ew, bool isMpClient, bool ru, bool plain)
        {
            if (isMpClient) return "[6]";
            string s = "";
            if (def != null && def.FlareAmmo > 0)
                s = ru ? "\u041B\u0422\u0426" : "FLR";
            if (def != null && def.HasJammer)
                s = AppendSys(s, ru ? (plain ? "\u041F\u041E\u041C" : "\u0420\u042D\u0411") : "ECM");
            if (ew != null && ew.HasLaser)
                s = AppendSys(s, ru ? (plain ? "\u041B\u0410\u0417" : "\u041B\u0417\u0420") : "LSR");
            if (ew != null && ew.HasJamPod)
                s = AppendSys(s, ru ? (plain ? "\u041A\u041F" : "\u041F\u041E\u0414") : "POD");
            return string.IsNullOrEmpty(s) ? "[6]" : (s + "  [6]");
        }

        private static string AppendSys(string acc, string token)
        {
            return string.IsNullOrEmpty(acc) ? token : (acc + " \u00B7 " + token);
        }

        private static string FormatWeaponLine(bool armed, WsoFireControl fc, bool isMpClient, bool ru, bool plain, out Color col)
        {
            if (isMpClient)
            {
                col = WsoTheme.TextMuted;
                return ru ? "\u041F\u0410\u0421\u0421\u0418\u0412" : "PASSIVE";
            }
            if (!armed)
            {
                col = WsoTheme.TextMuted;
                return "";
            }
            if (fc != null && fc.IsWinchester)
            {
                if (fc.GunAmmoCount > 0)
                {
                    col = WsoTheme.WorldAmber;
                    return ru ? "\u0422\u041E\u041B\u042C\u041A\u041E \u041F\u0423\u0428\u041A\u0410" : "GUN ONLY";
                }
                col = WsoTheme.WorldCrimson;
                return ru ? (plain ? "\u041D\u0415\u0422 \u0411\u041A" : "\u0411\u041A \u041F\u0423\u0421\u0422") : (plain ? "NO AMMO" : "WINCHESTER");
            }

            WeaponInfo wpn = fc != null ? fc.LastWeapon : null;
            float distKm = fc != null ? fc.ActiveTargetDistKm : 0f;
            if (wpn != null && distKm > 0.05f)
            {
                string wn = WsoTheme.SanitizeAscii(string.IsNullOrEmpty(wpn.shortName) ? wpn.weaponName : wpn.shortName);
                if (wn.Length > 8) wn = wn.Substring(0, 8);
                bool hasMax = fc.ActiveWeaponMaxKm > 0.1f;
                bool tooFar = hasMax && distKm > fc.ActiveWeaponMaxKm;
                bool tooClose = fc.ActiveWeaponMinKm > 0.05f && distKm < fc.ActiveWeaponMinKm;
                bool inRange = !tooFar && !tooClose;
                string gateTag = !hasMax ? ""
                    : (tooFar ? (ru ? " \u0414\u0410\u041B" : " FAR")
                    : (tooClose ? (ru ? " \u0411\u041B\u0417" : " CLS")
                    : (ru ? " \u041E\u041A" : " IN")));
                col = inRange ? WsoTheme.WorldPhosphor : WsoTheme.WorldAmber;
                return $"{wn} {WsoTheme.FmtKm(distKm)}{(ru ? "\u043A" : "k")}{gateTag}";
            }

            string raw = fc != null ? fc.LastStatus : null;
            if (!string.IsNullOrEmpty(raw))
            {
                string s = WsoTheme.SanitizeAscii(raw);
                if (s.Length > 16) s = s.Substring(0, 16);
                col = WsoTheme.TextPrimary;
                return s;
            }

            col = WsoTheme.TextSub;
            return ru ? "\u0413\u041E\u0422\u041E\u0412" : "READY";
        }

        private static string FormatEwAmmoLine(
            Aircraft ac,
            WsoDefense def,
            WsoEnergyEW ew,
            WsoFireControl fc,
            WsoDoctrineStore store,
            string activePresetId,
            int reserveAam,
            bool ru,
            bool plain,
            Color accCol,
            out Color col)
        {
            int aam = ac != null ? WsoFireControl.CountAam(ac, store, activePresetId) : 0;
            int gun = fc != null ? fc.GunAmmoCount : 0;
            string ammoPart = (aam <= 0 && gun > 0)
                ? ((ru ? "\u041F\u0423\u0428 " : "GUN ") + gun)
                : ((plain ? (ru ? "\u0412-\u0412 " : "AIR ") : "AAM ") + aam);

            int pct = ew != null ? Mathf.RoundToInt(Mathf.Clamp01(ew.PowerCharge01) * 100f) : 100;
            string ewTag = null;
            if (ew != null && ew.LaserActive && ew.JamPodActive)
            {
                ewTag = ru ? "\u041B+\u0420" : "L+J";
                col = WsoTheme.WorldViolet;
            }
            else if (ew != null && ew.JamPodActive)
            {
                ewTag = ru ? (plain ? "\u041F\u041E\u041C" : "\u0420\u042D\u0411") : "JAM";
                col = WsoTheme.WorldViolet;
            }
            else if (ew != null && ew.LaserActive)
            {
                ewTag = ru ? (plain ? "\u041B\u0410\u0417" : "\u041B\u0417\u0420") : "LSR";
                col = WsoTheme.WorldPhosphor;
            }
            else
            {
                col = (reserveAam > 0 && aam <= reserveAam) || pct < 25 ? WsoTheme.WorldAmber : accCol;
            }

            return string.IsNullOrEmpty(ewTag)
                ? $"{ammoPart} \u00B7 {pct}%"
                : $"{ammoPart} \u00B7 {ewTag} {pct}%";
        }
    }
}
