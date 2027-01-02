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

        // Cached formatting inputs/outputs: Update3D runs every frame, so strings are rebuilt
        // only when a value that affects the rendered text actually changes.
        private bool _cModeValid;
        private Doctrine _cModeDoc;
        private bool _cModeArmed, _cModeMp, _cModeRu, _cModePlain;
        private string _cModeStr = "";

        private bool _cWpnValid;
        private int _cWpnBranch, _cWpnGate, _cWpnDistKey;
        private bool _cWpnRu, _cWpnPlain;
        private WeaponInfo _cWpnInfo;
        private string _cWpnRaw;
        private string _cWpnStr = "";
        private Color _cWpnCol;

        private bool _cEwValid;
        private int _cEwAam, _cEwGun, _cEwPct, _cEwTag, _cEwReserve;
        private string _cEwPreset;
        private bool _cEwRu, _cEwPlain;
        private string _cEwStr = "";

        private bool _cRbValid;
        private int _cRbMode, _cRbTot, _cRbPk, _cRbSysMask;
        private bool _cRbLastStand, _cRbRu, _cRbPlain, _cRbMp;
        private string _cRbStr = "";
        private Color _cRbCol;

        private bool _cAlertValid;
        private int _cAlertBranch, _cAlertDeg, _cAlertDistKey, _cAlertCueLevel;
        private bool _cAlertRu, _cAlertPlain, _cAlertEcm;
        private Color _cAlertCalloutCol;
        private string _cAlertTitle, _cAlertSub, _cAlertCue, _cAlertStr = "";
        private Color _cAlertCol;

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
                if (!_cModeValid || _cModeDoc != doctrine || _cModeArmed != armed || _cModeMp != isMpClient ||
                    _cModeRu != ru || _cModePlain != plain)
                {
                    _cModeDoc = doctrine;
                    _cModeArmed = armed;
                    _cModeMp = isMpClient;
                    _cModeRu = ru;
                    _cModePlain = plain;
                    _cModeStr = FormatModeLabel(doctrine, armed, isMpClient, ru, plain);
                    _cModeValid = true;
                }
                Color modeCol = isMpClient ? WsoTheme.TextMuted : (armed ? accCol : WsoTheme.WorldAmber);
                ApplyTmp(_leftTop, _cModeStr, modeCol, ref _lastLT, ref _lastLTCol, true);

                // Left Bottom: active weapon + distance + IN/FAR/CLS range gate
                bool winchNow = fc != null && fc.IsWinchester;
                int gunAmmoNow = fc != null ? fc.GunAmmoCount : 0;
                WeaponInfo wpnNow = fc != null ? fc.LastWeapon : null;
                float distKmNow = fc != null ? fc.ActiveTargetDistKm : 0f;
                string rawNow = fc != null ? fc.LastStatus : null;
                float maxKmNow = fc != null ? fc.ActiveWeaponMaxKm : 0f;
                float minKmNow = fc != null ? fc.ActiveWeaponMinKm : 0f;
                bool hasMaxNow = maxKmNow > 0.1f;
                bool tooFarNow = hasMaxNow && distKmNow > maxKmNow;
                bool tooCloseNow = minKmNow > 0.05f && distKmNow < minKmNow;
                int gateNow = !hasMaxNow ? 0 : (tooFarNow ? 1 : (tooCloseNow ? 2 : 3));
                int wbranch;
                if (isMpClient) wbranch = 0;
                else if (!armed) wbranch = 1;
                else if (winchNow) wbranch = gunAmmoNow > 0 ? 2 : 3;
                else if (wpnNow != null && distKmNow > 0.05f) wbranch = 4;
                else if (!string.IsNullOrEmpty(rawNow)) wbranch = 5;
                else wbranch = 6;
                int wdistKey = wbranch == 4 ? FmtKmKey(distKmNow) : 0;
                if (!_cWpnValid || _cWpnBranch != wbranch || _cWpnRu != ru || _cWpnPlain != plain ||
                    _cWpnGate != gateNow || _cWpnDistKey != wdistKey ||
                    (wbranch == 4 && !ReferenceEquals(_cWpnInfo, wpnNow)) ||
                    (wbranch == 5 && !string.Equals(_cWpnRaw, rawNow, StringComparison.Ordinal)))
                {
                    _cWpnStr = FormatWeaponLine(armed, fc, isMpClient, ru, plain, out _cWpnCol);
                    _cWpnBranch = wbranch;
                    _cWpnRu = ru;
                    _cWpnPlain = plain;
                    _cWpnGate = gateNow;
                    _cWpnDistKey = wdistKey;
                    _cWpnInfo = wpnNow;
                    _cWpnRaw = rawNow;
                    _cWpnValid = true;
                }
                ApplyTmp(_leftBot, _cWpnStr, _cWpnCol, ref _lastLB, ref _lastLBCol, !string.IsNullOrEmpty(_cWpnStr));

                // Right Top: AAM/GUN · DEF/JAM/LSR% (or AUTO-THR 0% when cutting throttle for IR)
                int aamNow = ac != null ? WsoFireControl.CountAam(ac, store, activePresetId) : 0;
                int ewTagNow = ew == null ? 0 : ((ew.LaserActive && ew.JamPodActive) ? 3 : (ew.JamPodActive ? 2 : (ew.LaserActive ? 1 : 0)));
                int pctNow = ew != null ? Mathf.RoundToInt(Mathf.Clamp01(ew.PowerCharge01) * 100f) : 100;
                if (!_cEwValid || _cEwAam != aamNow || _cEwGun != gunAmmoNow || _cEwPct != pctNow ||
                    _cEwTag != ewTagNow || _cEwReserve != reserveAam || _cEwPreset != activePresetId ||
                    _cEwRu != ru || _cEwPlain != plain)
                {
                    _cEwStr = FormatEwAmmoLine(ac, def, ew, fc, store, activePresetId, reserveAam, ru, plain, accCol, out _);
                    _cEwAam = aamNow;
                    _cEwGun = gunAmmoNow;
                    _cEwPct = pctNow;
                    _cEwTag = ewTagNow;
                    _cEwReserve = reserveAam;
                    _cEwPreset = activePresetId;
                    _cEwRu = ru;
                    _cEwPlain = plain;
                    _cEwValid = true;
                }
                Color ewCol;
                if (ewTagNow == 3 || ewTagNow == 2) ewCol = WsoTheme.WorldViolet;
                else if (ewTagNow == 1) ewCol = WsoTheme.WorldPhosphor;
                else ewCol = (reserveAam > 0 && aamNow <= reserveAam) || pctNow < 25 ? WsoTheme.WorldAmber : accCol;
                ApplyTmp(_rightTop, _cEwStr, ewCol, ref _lastRT, ref _lastRTCol, true);

                // Right Bottom: compact K/PK% when stats enabled, else active hardware systems + [6]
                int tot = stats != null ? stats.SortieKillsTotal : 0;
                int pk = fc != null ? fc.ActiveKillChancePct : 0;
                bool rbStats = showSortieStats && stats != null && (tot > 0 || pk > 0);
                int rbMode = rbStats ? 1 : 0;
                int sysMask = 0;
                if (!rbStats)
                {
                    if (isMpClient) sysMask = 16;
                    else
                    {
                        if (def != null && def.FlareAmmo > 0) sysMask |= 1;
                        if (def != null && def.HasJammer) sysMask |= 2;
                        if (ew != null && ew.HasLaser) sysMask |= 4;
                        if (ew != null && ew.HasJamPod) sysMask |= 8;
                    }
                }
                bool rbLastStand = rbStats && fc != null && fc.LastStandActive;
                if (!_cRbValid || _cRbMode != rbMode || _cRbTot != tot || _cRbPk != pk || _cRbSysMask != sysMask ||
                    _cRbLastStand != rbLastStand || _cRbRu != ru || _cRbPlain != plain || _cRbMp != isMpClient)
                {
                    if (rbStats)
                    {
                        string kPrefix = ru ? "\u0423" : "K";
                        _cRbStr = pk > 0
                            ? (rbLastStand ? $"{kPrefix}{tot} \u00B7 PK {pk}% !" : $"{kPrefix}{tot} \u00B7 PK {pk}%")
                            : $"{kPrefix}{tot}";
                        _cRbCol = rbLastStand
                            ? WsoTheme.WorldCrimson
                            : (pk >= 70 ? WsoTheme.WorldPhosphor : (pk > 0 && pk < 40 ? WsoTheme.WorldAmber : WsoTheme.WorldBlue));
                    }
                    else
                    {
                        _cRbStr = FormatSystemsLine(def, ew, isMpClient, ru, plain);
                        _cRbCol = WsoTheme.TextSub;
                    }
                    _cRbMode = rbMode;
                    _cRbTot = tot;
                    _cRbPk = pk;
                    _cRbSysMask = sysMask;
                    _cRbLastStand = rbLastStand;
                    _cRbRu = ru;
                    _cRbPlain = plain;
                    _cRbMp = isMpClient;
                    _cRbValid = true;
                }
                ApplyTmp(_rightBot, _cRbStr, _cRbCol, ref _lastRB, ref _lastRBCol, !string.IsNullOrEmpty(_cRbStr));

                // Visor Alert (cleanly ABOVE bearing readout, visible in 1st & 3rd person)
                if (_visorAlert != null)
                {
                    int abranch;
                    if (def != null && def.UnderAttack && showNotch && def.Notch.Active) abranch = def.Notch.IsNotched ? 1 : 2;
                    else if (def != null && def.AutoThrottleActive) abranch = 3;
                    else if (def != null && def.SuggestCutThrottleForIr) abranch = 4;
                    else if (calloutActive && !string.IsNullOrEmpty(calloutTitle)) abranch = 5;
                    else if (armed && !flightCueNearCursor && !string.IsNullOrEmpty(flightCue)) abranch = 6;
                    else abranch = 0;

                    bool ecmNow = def != null && def.JammerActive;
                    int degNow = abranch == 2 ? Mathf.Clamp(Mathf.RoundToInt(def.Notch.DegreesToNotch), 0, 180) : 0;
                    float notchDistKm = (abranch == 2 && def.UrgentRadarDist < float.MaxValue * 0.5f) ? def.UrgentRadarDist * 0.001f : 0f;
                    int adistKey = abranch == 2 ? FmtKmKey(notchDistKm) : 0;
                    string cTitle = calloutTitle ?? "";
                    string cSub = calloutSub ?? "";
                    string cueNow = flightCue ?? "";
                    bool aDirty = !_cAlertValid || _cAlertBranch != abranch || _cAlertRu != ru || _cAlertPlain != plain;
                    if (!aDirty)
                    {
                        switch (abranch)
                        {
                            case 1: aDirty = _cAlertEcm != ecmNow; break;
                            case 2: aDirty = _cAlertDeg != degNow || _cAlertDistKey != adistKey; break;
                            case 5: aDirty = _cAlertCalloutCol != calloutCol ||
                                            !string.Equals(_cAlertTitle, cTitle, StringComparison.Ordinal) ||
                                            !string.Equals(_cAlertSub, cSub, StringComparison.Ordinal); break;
                            case 6: aDirty = _cAlertCueLevel != flightCueLevel ||
                                            !string.Equals(_cAlertCue, cueNow, StringComparison.Ordinal); break;
                        }
                    }
                    if (aDirty)
                    {
                        string alertStr = "";
                        Color alertCol = WsoTheme.WorldAmber;
                        switch (abranch)
                        {
                            case 1:
                                alertStr = ru
                                    ? (ecmNow ? "\u0421\u041E\u0420\u0412\u0410\u041D\u041E \u00B7 \u0420\u042D\u0411" : "\u0421\u041E\u0420\u0412\u0410\u041D\u041E")
                                    : (ecmNow ? "NOTCHED \u00B7 ECM" : "NOTCHED");
                                alertCol = ecmNow ? WsoTheme.WorldViolet : WsoTheme.WorldPhosphor;
                                break;
                            case 2:
                                {
                                    int deg = degNow;
                                    string head = ru
                                        ? (plain ? "\u041F\u041E\u0412\u0415\u0420\u041D\u0418 90\u00B0" : "\u041E\u0422\u0412\u041E\u0420\u041E\u0422 90\u00B0")
                                        : (plain ? "TURN 90\u00B0" : "NOTCH 90\u00B0");
                                    alertStr = notchDistKm > 0.05f
                                        ? $"{head} \u00B7 {WsoTheme.FmtKm(notchDistKm)}{(ru ? "\u043A" : "k")} ({deg}\u00B0)"
                                        : $"{head} ({deg}\u00B0)";
                                    alertCol = WsoTheme.WorldCrimson;
                                    break;
                                }
                            case 3:
                                alertStr = ru ? "\u0410\u0412\u0422\u041E\u0413\u0410\u0417 0% \u00B7 \u0418\u041A" : "AUTO-THR 0% \u00B7 IR";
                                alertCol = WsoTheme.WorldAmber;
                                break;
                            case 4:
                                alertStr = ru ? "\u0413\u0410\u0417 0 \u00B7 \u0418\u041A" : "THR 0 \u00B7 IR";
                                alertCol = WsoTheme.WorldCrimson;
                                break;
                            case 5:
                                alertStr = string.IsNullOrEmpty(cSub)
                                    ? cTitle
                                    : $"{cTitle} \u00B7 {cSub}";
                                alertCol = calloutCol;
                                break;
                            case 6:
                                alertStr = WsoCombatHud.CompactFlightCue(cueNow, ru);
                                alertCol = flightCueLevel < 0
                                    ? WsoTheme.WorldViolet
                                    : (flightCueLevel >= 3 ? WsoTheme.WorldPhosphor : (flightCueLevel == 2 ? WsoTheme.WorldAmber : WsoTheme.WorldBlue));
                                break;
                        }

                        if (!string.IsNullOrEmpty(alertStr))
                            alertStr = WsoTheme.SanitizeAscii(alertStr);
                        _cAlertStr = alertStr;
                        _cAlertCol = alertCol;
                        _cAlertBranch = abranch;
                        _cAlertRu = ru;
                        _cAlertPlain = plain;
                        _cAlertEcm = ecmNow;
                        _cAlertDeg = degNow;
                        _cAlertDistKey = adistKey;
                        _cAlertCalloutCol = calloutCol;
                        _cAlertCueLevel = flightCueLevel;
                        _cAlertTitle = cTitle;
                        _cAlertSub = cSub;
                        _cAlertCue = cueNow;
                        _cAlertValid = true;
                    }
                    ApplyTmp(_visorAlert, _cAlertStr, _cAlertCol, ref _lastAlert, ref _lastAlertCol, !string.IsNullOrEmpty(_cAlertStr));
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
            _cModeValid = _cWpnValid = _cEwValid = _cRbValid = _cAlertValid = false;
            _cModeStr = _cWpnStr = _cEwStr = _cRbStr = _cAlertStr = "";
            _cWpnInfo = null;
            _cWpnRaw = null;
            _cAlertTitle = null;
            _cAlertSub = null;
            _cAlertCue = null;
        }

        private static int FmtKmKey(float km)
        {
            if (float.IsNaN(km) || float.IsInfinity(km)) return 0;
            float v = km < 0f ? 0f : km;
            return v >= 100f ? Mathf.RoundToInt(v) : Mathf.RoundToInt(v * 10f);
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
