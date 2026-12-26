using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SALVO
{
    public sealed partial class WsoCombatHud
    {
        private Image _hudLeftStrip;

        private void BuildCombatHudBar(Transform canvasRoot)
        {
            // Strict symmetrical military UFC strip (486 x 34)
            _hudBar = new GameObject("SALVO_CombatHudBar", typeof(RectTransform));
            _hudBar.transform.SetParent(canvasRoot, false);
            var rt = _hudBar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 18f);
            rt.sizeDelta = new Vector2(486f, 34f);

            var fill = WsoTheme.CreateImage(_hudBar.transform, "Fill", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.56f), false, Image.Type.Sliced);
            StretchFill(fill.rectTransform, 0f, 0f, 0f, 0f);
            _hudBarFillImg = fill;

            var border = WsoTheme.CreateImage(_hudBar.transform, "Border", WsoProceduralSprites.ChamferBorder6, WsoTheme.FrameMuted, false, Image.Type.Sliced);
            StretchFill(border.rectTransform, 0f, 0f, 0f, 0f);
            _hudBorderImg = border;

            // Crisp 3px vertical left status strip (live status accent)
            _hudLeftStrip = WsoTheme.CreateImage(_hudBar.transform, "LeftStatusStrip", WsoProceduralSprites.Solid, WsoTheme.WorldAmber);
            WsoTheme.SetRect(_hudLeftStrip.rectTransform, 2f, 3f, 3f, 28f);

            // Top hairline status strip spanning Arm module (x=4..80)
            _hudLeftBar = WsoTheme.CreateImage(_hudBar.transform, "TopArmBar", WsoProceduralSprites.Solid, WsoTheme.WorldAmber);
            WsoTheme.SetRect(_hudLeftBar.rectTransform, 6f, 0f, 74f, 2f);

            // Mod 1 (x=0..82): Breathing LED + ARMED/SAFE
            _hudArmLed = WsoTheme.CreateImage(_hudBar.transform, "ArmLed", WsoProceduralSprites.Circle, WsoTheme.WorldAmber);
            WsoTheme.SetRect(_hudArmLed.rectTransform, 10f, 13.5f, 7f, 7f);

            _hudArmText = TrackText(WsoTheme.CreateText(_hudBar.transform, "ArmTxt", "SAFE", WsoTheme.FontMicro, WsoTheme.WorldAmber, TextAlignmentOptions.MidlineLeft, _font));
            _hudArmText.textWrappingMode = TextWrappingModes.NoWrap;
            _hudArmText.fontStyle = FontStyles.Bold;
            _hudArmText.characterSpacing = 0.6f;
            WsoTheme.SetRect(_hudArmText.rectTransform, 22f, 0f, 58f, 34f);

            CreateHudDivider(_hudBar.transform, 82f);

            // Mod 2 (x=84..168): 16x16 doctrine icon + full 12pt label (fits CUSTOM / HEAVY cleanly)
            _hudDocIcon = WsoTheme.CreateImage(_hudBar.transform, "DocIcon", WsoProceduralSprites.CatAircraft, WsoTheme.WorldPhosphor);
            _hudDocIcon.preserveAspect = true;
            WsoTheme.SetRect(_hudDocIcon.rectTransform, 88f, 9f, 16f, 16f);

            _hudDocText = TrackText(WsoTheme.CreateText(_hudBar.transform, "DocTxt", "AIR", WsoTheme.FontMicro, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, _font));
            _hudDocText.textWrappingMode = TextWrappingModes.NoWrap;
            _hudDocText.fontStyle = FontStyles.Bold;
            WsoTheme.SetRect(_hudDocText.rectTransform, 108f, 0f, 58f, 34f);

            CreateHudDivider(_hudBar.transform, 168f);

            // Mod 3 (x=170..328): 2-tier target/weapon readout + 4px range track (w=148)
            _hudWpnIcon = WsoTheme.CreateImage(_hudBar.transform, "WpnIcon", null, WsoTheme.WorldPhosphor);
            _hudWpnIcon.preserveAspect = true;
            _hudWpnIcon.enabled = false;
            WsoTheme.SetRect(_hudWpnIcon.rectTransform, 174f, 4f, 0f, 0f);

            _hudWpnText = TrackText(WsoTheme.CreateText(_hudBar.transform, "WpnTxt", "SAFE", WsoTheme.FontMicro, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, _font));
            _hudWpnText.textWrappingMode = TextWrappingModes.NoWrap;
            _hudWpnText.fontStyle = FontStyles.Bold;
            WsoTheme.SetRect(_hudWpnText.rectTransform, 174f, 4f, 148f, 15f);

            var rngTrack = WsoTheme.CreateImage(_hudBar.transform, "RngTrack", WsoProceduralSprites.Solid,
                new Color(WsoTheme.CarbonVoid.r, WsoTheme.CarbonVoid.g, WsoTheme.CarbonVoid.b, 0.72f));
            WsoTheme.SetRect(rngTrack.rectTransform, 174f, 23f, HudRangeBarW, 4f);

            _hudRangeFillImg = WsoTheme.CreateImage(rngTrack.transform, "RngFill", WsoProceduralSprites.Solid, WsoTheme.WorldPhosphor);
            _hudRangeFillRt = _hudRangeFillImg.rectTransform;
            _hudRangeFillRt.anchorMin = new Vector2(0f, 0f);
            _hudRangeFillRt.anchorMax = new Vector2(0f, 1f);
            _hudRangeFillRt.pivot = new Vector2(0f, 0.5f);
            _hudRangeFillRt.anchoredPosition = Vector2.zero;
            _hudRangeFillRt.sizeDelta = new Vector2(0f, 0f);

            _hudRangeTickImg = WsoTheme.CreateImage(rngTrack.transform, "RngTick", WsoProceduralSprites.Solid, WsoTheme.WorldPhosphor);
            _hudRangeTickRt = _hudRangeTickImg.rectTransform;
            _hudRangeTickRt.anchorMin = new Vector2(0f, 0.5f);
            _hudRangeTickRt.anchorMax = new Vector2(0f, 0.5f);
            _hudRangeTickRt.pivot = new Vector2(0.5f, 0.5f);
            _hudRangeTickRt.sizeDelta = new Vector2(3f, 8f);
            _hudRangeTickImg.enabled = false;

            _hudScanBarImg = WsoTheme.CreateImage(rngTrack.transform, "ScanBar", WsoProceduralSprites.Solid,
                new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.55f));
            _hudScanBarRt = _hudScanBarImg.rectTransform;
            _hudScanBarRt.anchorMin = new Vector2(0f, 0.5f);
            _hudScanBarRt.anchorMax = new Vector2(0f, 0.5f);
            _hudScanBarRt.pivot = new Vector2(0.5f, 0.5f);
            _hudScanBarRt.sizeDelta = new Vector2(20f, 4f);
            _hudScanBarImg.enabled = false;

            CreateHudDivider(_hudBar.transform, 328f);

            // Mod 4 (x=330..384): Crisp single-row AAM count (strict 12pt font floor!)
            _hudAamText = TrackText(WsoTheme.CreateText(_hudBar.transform, "AamTxt", "AAM 0", WsoTheme.FontMicro, WsoTheme.WorldBlue, TextAlignmentOptions.Center, _font));
            _hudAamText.textWrappingMode = TextWrappingModes.NoWrap;
            _hudAamText.fontStyle = FontStyles.Bold;
            WsoTheme.SetRect(_hudAamText.rectTransform, 330f, 0f, 54f, 34f);

            CreateHudDivider(_hudBar.transform, 384f);

            // Mod 5 (x=386..442): 2-tier EW/LSR/JAM + 4px cap fill bar (w=44)
            _hudEwLabel = TrackText(WsoTheme.CreateText(_hudBar.transform, "EwLbl", "EW", WsoTheme.FontMicro, WsoTheme.TextMuted, TextAlignmentOptions.Center, _font));
            _hudEwLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _hudEwLabel.fontStyle = FontStyles.Bold;
            WsoTheme.SetRect(_hudEwLabel.rectTransform, 386f, 4f, 56f, 15f);

            var ewTrack = WsoTheme.CreateImage(_hudBar.transform, "EwTrack", WsoProceduralSprites.Solid,
                new Color(WsoTheme.CarbonVoid.r, WsoTheme.CarbonVoid.g, WsoTheme.CarbonVoid.b, 0.72f));
            WsoTheme.SetRect(ewTrack.rectTransform, 392f, 23f, HudEwBarW, 4f);

            _hudEwFillImg = WsoTheme.CreateImage(ewTrack.transform, "EwFill", WsoProceduralSprites.Solid, WsoTheme.PhosphorDim);
            _hudEwFillRt = _hudEwFillImg.rectTransform;
            _hudEwFillRt.anchorMin = new Vector2(0f, 0.5f);
            _hudEwFillRt.anchorMax = new Vector2(0f, 0.5f);
            _hudEwFillRt.pivot = new Vector2(0f, 0.5f);
            _hudEwFillRt.anchoredPosition = Vector2.zero;
            _hudEwFillRt.sizeDelta = new Vector2(HudEwBarW, 4f);

            CreateHudDivider(_hudBar.transform, 442f);

            // Mod 6 (x=444..482): flush [6] chamfer pill
            var keyGo = new GameObject("Key6Btn", typeof(RectTransform), typeof(Image), typeof(Button));
            keyGo.transform.SetParent(_hudBar.transform, false);
            WsoTheme.SetRect(keyGo.GetComponent<RectTransform>(), 448f, 5f, 32f, 24f);

            var keyBg = keyGo.GetComponent<Image>();
            keyBg.sprite = WsoProceduralSprites.ChamferPill4;
            keyBg.type = Image.Type.Sliced;
            keyBg.color = new Color(WsoTheme.GunmetalPanel.r, WsoTheme.GunmetalPanel.g, WsoTheme.GunmetalPanel.b, 0.78f);
            keyBg.raycastTarget = true;

            _hudKey6Border = WsoTheme.CreateImage(keyGo.transform, "Border", WsoProceduralSprites.ChamferPillBorder4, WsoTheme.FrameEdge, false, Image.Type.Sliced);
            StretchFill(_hudKey6Border.rectTransform, 0f, 0f, 0f, 0f);

            _hudKey6Txt = TrackText(WsoTheme.CreateText(keyGo.transform, "Txt", "[6]", WsoTheme.FontMicro, WsoTheme.WorldPhosphor, TextAlignmentOptions.Center, _font));
            _hudKey6Txt.textWrappingMode = TextWrappingModes.NoWrap;
            _hudKey6Txt.fontStyle = FontStyles.Bold;
            StretchFill(_hudKey6Txt.rectTransform, 0f, 0f, 0f, 0f);

            var keyBtn = keyGo.GetComponent<Button>();
            ApplyCrispButtonColors(keyBtn);
            keyBtn.onClick.AddListener(() =>
            {
                _audio?.PlayClickSoft();
                OnOpenEditor?.Invoke();
            });

            _hudBar.SetActive(false);
        }

        private void BuildFlankHudCues(Transform canvasRoot)
        {
            // Left Flank (directly under native speed/AoA/Mach/[8.6] G-limit column)
            _flankLeftRoot = new GameObject("SALVO_FlankLeft", typeof(RectTransform));
            _flankLeftRoot.transform.SetParent(canvasRoot, false);
            var lRt = _flankLeftRoot.GetComponent<RectTransform>();
            lRt.anchorMin = new Vector2(0.382f, 0.395f);
            lRt.anchorMax = new Vector2(0.382f, 0.395f);
            lRt.pivot = new Vector2(1f, 0.5f);
            lRt.anchoredPosition = Vector2.zero;
            lRt.sizeDelta = new Vector2(148f, 24f);

            var lGlass = WsoTheme.CreateImage(_flankLeftRoot.transform, "Glass", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.22f), false, Image.Type.Sliced);
            StretchFill(lGlass.rectTransform, 0f, 0f, 0f, 0f);
            lGlass.raycastTarget = false;

            _flankLeftBar = WsoTheme.CreateImage(_flankLeftRoot.transform, "AccentR", WsoProceduralSprites.Solid, WsoTheme.WorldPhosphor);
            var lbRt = _flankLeftBar.rectTransform;
            lbRt.anchorMin = new Vector2(1f, 0f);
            lbRt.anchorMax = new Vector2(1f, 1f);
            lbRt.pivot = new Vector2(1f, 0.5f);
            lbRt.anchoredPosition = Vector2.zero;
            lbRt.sizeDelta = new Vector2(2f, 0f);

            _flankLeftIcon = WsoTheme.CreateImage(_flankLeftRoot.transform, "Icon", WsoProceduralSprites.IconActStandby, WsoTheme.TextSub, false);
            _flankLeftIcon.preserveAspect = true;
            _flankLeftIcon.raycastTarget = false;
            var liRt = _flankLeftIcon.rectTransform;
            liRt.anchorMin = new Vector2(0f, 0.5f);
            liRt.anchorMax = new Vector2(0f, 0.5f);
            liRt.pivot = new Vector2(0f, 0.5f);
            liRt.anchoredPosition = new Vector2(6f, 0f);
            liRt.sizeDelta = new Vector2(18f, 18f);

            _flankLeftTxt = TrackText(WsoTheme.CreateText(_flankLeftRoot.transform, "Txt", "", WsoTheme.FontMicro, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineRight, _font));
            _flankLeftTxt.textWrappingMode = TextWrappingModes.NoWrap;
            _flankLeftTxt.fontStyle = FontStyles.Bold;
            _flankLeftTxt.characterSpacing = 0.4f;
            StretchFill(_flankLeftTxt.rectTransform, 28f, 0f, -8f, 0f);
            _flankLeftRoot.SetActive(false);

            // Right Flank (directly under native VSI/Alt/R[215m] column)
            _flankRightRoot = new GameObject("SALVO_FlankRight", typeof(RectTransform));
            _flankRightRoot.transform.SetParent(canvasRoot, false);
            var rRt = _flankRightRoot.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0.614f, 0.395f);
            rRt.anchorMax = new Vector2(0.614f, 0.395f);
            rRt.pivot = new Vector2(0f, 0.5f);
            rRt.anchoredPosition = Vector2.zero;
            rRt.sizeDelta = new Vector2(126f, 24f);

            _flankRightGlass = WsoTheme.CreateImage(_flankRightRoot.transform, "Glass", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.22f), false, Image.Type.Sliced);
            StretchFill(_flankRightGlass.rectTransform, 0f, 0f, 0f, 0f);
            _flankRightGlass.raycastTarget = false;

            _flankRightBar = WsoTheme.CreateImage(_flankRightRoot.transform, "AccentL", WsoProceduralSprites.Solid, WsoTheme.WorldPhosphor);
            var rbRt = _flankRightBar.rectTransform;
            rbRt.anchorMin = new Vector2(0f, 0f);
            rbRt.anchorMax = new Vector2(0f, 1f);
            rbRt.pivot = new Vector2(0f, 0.5f);
            rbRt.anchoredPosition = Vector2.zero;
            rbRt.sizeDelta = new Vector2(2f, 0f);

            _flankRightIcon = WsoTheme.CreateImage(_flankRightRoot.transform, "Icon", WsoProceduralSprites.IconActStandby, WsoTheme.WorldPhosphor, false);
            _flankRightIcon.preserveAspect = true;
            _flankRightIcon.raycastTarget = false;
            var riRt = _flankRightIcon.rectTransform;
            riRt.anchorMin = new Vector2(0f, 0.5f);
            riRt.anchorMax = new Vector2(0f, 0.5f);
            riRt.pivot = new Vector2(0f, 0.5f);
            riRt.anchoredPosition = new Vector2(7f, 0f);
            riRt.sizeDelta = new Vector2(18f, 18f);

            _flankRightTxt = TrackText(WsoTheme.CreateText(_flankRightRoot.transform, "Txt", "", WsoTheme.FontMicro, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, _font));
            _flankRightTxt.textWrappingMode = TextWrappingModes.NoWrap;
            _flankRightTxt.fontStyle = FontStyles.Bold;
            _flankRightTxt.characterSpacing = 0.4f;
            StretchFill(_flankRightTxt.rectTransform, 29f, 0f, -6f, 0f);
            _flankRightRoot.SetActive(false);
        }

        private int _lastFlRightAmmoKey = -1;
        private bool _lastFlRightIncludeAmmo;

        private void UpdateFlankHudCues(
            bool showLeft,
            bool showRight,
            bool armed,
            Aircraft ac,
            WsoFireControl fc,
            WsoDefense def,
            WsoEnergyEW ew,
            WsoDoctrineStore store,
            string activePresetId,
            int reserveAam,
            bool ru,
            bool isMpClient,
            bool includeAmmoRight)
        {
            if (_flankLeftRoot == null || _flankRightRoot == null) return;
            if (_flankLeftRoot.activeSelf != showLeft) _flankLeftRoot.SetActive(showLeft);
            if (_flankRightRoot.activeSelf != showRight) _flankRightRoot.SetActive(showRight);
            if (!showLeft && !showRight) return;

            Color acc = WsoTheme.GetAccentWorld(AccentPreset);
            bool plain = WsoTheme.PlainLabels;

            // Left flank: icon-first compact offensive intent cue (hidden in 3D mode)
            if (showLeft)
            {
            WsoIntentIcon intentIcon = isMpClient
                ? WsoIntentIcon.MpPassive
                : (!armed ? WsoIntentIcon.Standby : (fc != null ? fc.ActiveIntentIcon : WsoIntentIcon.None));
            WeaponInfo wpn = (!isMpClient && armed && fc != null && fc.ActiveTargetDistKm > 0.05f) ? fc.LastWeapon : null;
            int distTenths = wpn != null ? Mathf.RoundToInt(fc.ActiveTargetDistKm * 10f) : -1;
            if (!_flankLeftValid || _lastFlLeftArmed != armed || _lastFlLeftMpClient != isMpClient ||
                _lastFlLeftIcon != intentIcon || _lastFlLeftWpn != wpn ||
                _lastFlLeftDistTenths != distTenths || _lastFlLeftRu != ru || _lastFlLeftPlain != plain || _lastFlLeftAccent != AccentPreset)
            {
                WsoIntentIcon displayIcon = (wpn != null && distTenths > 0 && intentIcon == WsoIntentIcon.None)
                    ? WsoIntentIcon.Firing
                    : (intentIcon == WsoIntentIcon.None ? WsoIntentIcon.Standby : intentIcon);
                Color leftCol = WsoTheme.GetIntentColor(displayIcon, AccentPreset);
                string leftStr;
                if (isMpClient)
                {
                    leftStr = "MP";
                }
                else if (!armed)
                {
                    leftStr = ru ? "\u0412\u042B\u041A\u041B" : (plain ? "OFF" : "SAFE");
                }
                else if (wpn != null && distTenths > 0)
                {
                    string wn = WsoTheme.SanitizeAscii(string.IsNullOrEmpty(wpn.shortName) ? wpn.weaponName : wpn.shortName);
                    if (wn.Length > 7) wn = wn.Substring(0, 7);
                    string distStr = distTenths < RangeKStrings.Length ? RangeKStrings[distTenths] : (WsoTheme.FmtKm(distTenths * 0.1f) + "k");
                    leftStr = $"{wn} {distStr}";
                }
                else
                {
                    switch (displayIcon)
                    {
                        case WsoIntentIcon.RtbWinchester: leftStr = plain ? (ru ? "\u0411\u0410\u0417\u0410" : "BASE") : "RTB"; break;
                        case WsoIntentIcon.AlignNose:     leftStr = ru ? "\u0426\u0415\u041B\u042C" : "ALIGN"; break;
                        case WsoIntentIcon.ClimbLoft:     leftStr = ru ? "\u041D\u0410\u0411\u041E\u0420" : "CLIMB"; break;
                        case WsoIntentIcon.HoldSalvo:     leftStr = ru ? "\u0416\u0414\u0410\u0422\u042C" : "HOLD"; break;
                        case WsoIntentIcon.ClosingRange:  leftStr = ru ? "\u0421\u0411\u041B\u0418\u0416" : "CLOSE"; break;
                        case WsoIntentIcon.Firing:        leftStr = ru ? "\u041F\u0423\u0421\u041A" : "FIRE"; break;
                        case WsoIntentIcon.DefendEw:      leftStr = plain ? (ru ? "\u0417\u0410\u0429" : "DEF") : (ru ? "\u0420\u042D\u0411" : "DEF"); break;
                        default:                          leftStr = ru ? "\u041F\u041E\u0418\u0421\u041A" : "SCAN"; break;
                    }
                }

                Sprite leftSprite = WsoProceduralSprites.GetIntentIcon(displayIcon);
                Color leftTxtCol = isMpClient ? WsoTheme.TextMuted : WsoTheme.TextPrimary;
                if (leftStr != _lastFlankLeft || leftCol != _lastFlankLeftCol || _flankLeftIcon.sprite != leftSprite)
                {
                    _flankLeftTxt.text = leftStr;
                    _flankLeftTxt.color = leftTxtCol;
                    _flankLeftBar.color = leftCol;
                    _flankLeftIcon.sprite = leftSprite;
                    _flankLeftIcon.color = leftCol;
                    _lastFlankLeft = leftStr;
                    _lastFlankLeftCol = leftCol;
                }
                _flankLeftValid = true;
                _lastFlLeftArmed = armed;
                _lastFlLeftMpClient = isMpClient;
                _lastFlLeftIcon = intentIcon;
                _lastFlLeftWpn = wpn;
                _lastFlLeftDistTenths = distTenths;
                _lastFlLeftRu = ru;
                _lastFlLeftPlain = plain;
                _lastFlLeftAccent = AccentPreset;
            }
            }

            // Right flank: defense / EW / laser (+ AAM/GUN count when docked under top-right CAPACITOR)
            if (!showRight) return;
            int pct = ew != null ? Mathf.RoundToInt(Mathf.Clamp01(ew.PowerCharge01) * 100f) : 100;
            int rState = 0; // 0=ready, 1=laser, 2=jam, 3=threat, 4=notched
            if (def != null && def.UnderAttack)
                rState = (def.Notch.Active && def.Notch.IsNotched) ? 4 : 3;
            else if (ew != null && ew.JamPodActive)
                rState = 2;
            else if (ew != null && ew.LaserActive)
                rState = 1;

            int aam = includeAmmoRight && ac != null ? WsoFireControl.CountAam(ac, store, activePresetId) : 0;
            int gun = includeAmmoRight && fc != null ? fc.GunAmmoCount : 0;
            int ammoKey = includeAmmoRight ? ((aam <= 0 && gun > 0) ? (10000 + gun) : aam) : -1;

            if (!_flankRightValid || _lastFlRightState != rState || _lastFlRightPct != pct ||
                _lastFlRightAmmoKey != ammoKey || _lastFlRightIncludeAmmo != includeAmmoRight ||
                _lastFlRightRu != ru || _lastFlRightPlain != plain || _lastFlRightAccent != AccentPreset)
            {
                string rightStr;
                Color rightCol;
                Sprite rightIcon;
                if (rState == 4)
                {
                    rightStr = $"90\u00B0 {pct}%";
                    rightCol = WsoTheme.WorldViolet;
                    rightIcon = WsoProceduralSprites.IconJamWave;
                }
                else if (rState == 3)
                {
                    rightStr = $"{pct}%";
                    rightCol = WsoTheme.WorldCrimson;
                    rightIcon = WsoProceduralSprites.IconAlert;
                }
                else if (rState == 2)
                {
                    rightStr = ru ? (plain ? $"\u041F\u041E\u041C {pct}%" : $"\u0420\u042D\u0411 {pct}%") : $"JAM {pct}%";
                    rightCol = WsoTheme.WorldViolet;
                    rightIcon = WsoProceduralSprites.IconJamWave;
                }
                else if (rState == 1)
                {
                    rightStr = ru ? (plain ? $"\u041B\u0410\u0417 {pct}%" : $"\u041B\u0417\u0420 {pct}%") : $"LSR {pct}%";
                    rightCol = WsoTheme.WorldPhosphor;
                    rightIcon = WsoProceduralSprites.IconLaser;
                }
                else
                {
                    rightStr = ru ? $"\u0417\u0410\u0429 {pct}%" : $"DEF {pct}%";
                    rightCol = pct < 25 ? WsoTheme.WorldAmber : acc;
                    rightIcon = WsoProceduralSprites.IconActStandby;
                }

                if (includeAmmoRight)
                {
                    string ammoPart = (aam <= 0 && gun > 0)
                        ? ((ru ? "\u041F\u0423\u0428 " : "GUN ") + gun)
                        : ((plain ? (ru ? "\u0412-\u0412 " : "AIR ") : "AAM ") + aam);
                    rightStr = $"{ammoPart} \u00B7 {rightStr}";
                    if (rState == 0 && reserveAam > 0 && aam <= reserveAam)
                        rightCol = WsoTheme.WorldAmber;
                }

                if (rightStr != _lastFlankRight || rightCol != _lastFlankRightCol || _lastFlRightIcon != rightIcon)
                {
                    _flankRightTxt.text = rightStr;
                    _flankRightTxt.color = rightCol;
                    _flankRightBar.color = rightCol;
                    _flankRightIcon.sprite = rightIcon;
                    _flankRightIcon.color = rightCol;
                    _lastFlankRight = rightStr;
                    _lastFlankRightCol = rightCol;
                    _lastFlRightIcon = rightIcon;
                }
                _flankRightValid = true;
                _lastFlRightState = rState;
                _lastFlRightPct = pct;
                _lastFlRightAmmoKey = ammoKey;
                _lastFlRightIncludeAmmo = includeAmmoRight;
                _lastFlRightRu = ru;
                _lastFlRightPlain = plain;
                _lastFlRightAccent = AccentPreset;
            }
        }

        private void BuildFlightCuePill(Transform canvasRoot)
        {
            _flightCue = new GameObject("SALVO_FlightCue", typeof(RectTransform));
            _flightCue.transform.SetParent(canvasRoot, false);
            var rt = _flightCue.GetComponent<RectTransform>();
            _flightCueRt = rt;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -465f);
            rt.sizeDelta = new Vector2(210f, 18f);

            // Pure borderless HUD typography — zero rectangle plate behind flight cues.
            _flightCueGlass = WsoTheme.CreateImage(_flightCue.transform, "GlassBack", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0f), false, Image.Type.Sliced);
            StretchFill(_flightCueGlass.rectTransform, 0f, 0f, 0f, 0f);
            _flightCueGlass.raycastTarget = false;
            _flightCueGlass.enabled = false;

            // Pure glowing neon text floating cleanly above the bottom strip (ZERO border, ZERO shadow)
            _flightCueText = TrackText(WsoTheme.CreateText(_flightCue.transform, "Txt", "", WsoTheme.FontMicro, WsoTheme.WorldBlue, TextAlignmentOptions.Center, _font));
            _flightCueText.textWrappingMode = TextWrappingModes.NoWrap;
            _flightCueText.overflowMode = TextOverflowModes.Ellipsis;
            _flightCueText.fontStyle = FontStyles.Bold;
            StretchFill(_flightCueText.rectTransform, 0f, 0f, 0f, 0f);

            _flightCue.SetActive(false);
        }

        private void BuildWinchesterBadge(Transform canvasRoot)
        {
            _winchBadge = new GameObject("SALVO_WinchesterBadge", typeof(RectTransform));
            _winchBadge.transform.SetParent(canvasRoot, false);
            var rt = _winchBadge.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 56f);
            rt.sizeDelta = new Vector2(140f, 22f);

            var fill = WsoTheme.CreateImage(_winchBadge.transform, "Fill", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.88f), false, Image.Type.Sliced);
            StretchFill(fill.rectTransform, 0f, 0f, 0f, 0f);
            fill.raycastTarget = false;

            _winchBadgeBorder = WsoTheme.CreateImage(_winchBadge.transform, "Border", WsoProceduralSprites.ChamferBorder6, WsoTheme.WorldCrimson, false, Image.Type.Sliced);
            StretchFill(_winchBadgeBorder.rectTransform, 0f, 0f, 0f, 0f);
            _winchBadgeBorder.raycastTarget = false;

            _winchBadgeTxt = TrackText(WsoTheme.CreateText(_winchBadge.transform, "Txt", "WINCHESTER", WsoTheme.FontMicro, WsoTheme.WorldCrimson, TextAlignmentOptions.Center, _font));
            _winchBadgeTxt.textWrappingMode = TextWrappingModes.NoWrap;
            _winchBadgeTxt.fontStyle = FontStyles.Bold;
            _winchBadgeTxt.characterSpacing = 0.8f;
            StretchFill(_winchBadgeTxt.rectTransform, 0f, 0f, 0f, 0f);

            _winchBadge.SetActive(false);
        }

        private void UpdateWinchesterBadge(bool show, WsoFireControl fc, bool ru)
        {
            if (_winchBadge == null) return;
            if (_winchBadge.activeSelf != show) _winchBadge.SetActive(show);
            if (!show) return;

            bool gun = fc != null && fc.GunAmmoCount > 0;
            bool plain = WsoTheme.PlainLabels;
            if (_winchBadgeGun == gun && _winchBadgeRu == ru && _winchBadgePlain == plain && _winchBadgeTxt.text.Length > 0)
                return;

            _winchBadgeGun = gun;
            _winchBadgeRu = ru;
            _winchBadgePlain = plain;
            Color col = gun ? WsoTheme.WorldAmber : WsoTheme.WorldCrimson;
            _winchBadgeTxt.text = gun
                ? (ru ? "ТОЛЬКО ПУШКА" : "GUN ONLY")
                : (ru ? (plain ? "НЕТ БОЕЗАП." : "БК ПУСТ") : (plain ? "NO AMMO" : "WINCHESTER"));
            _winchBadgeTxt.color = col;
            _winchBadgeBorder.color = col;
            var rt = _winchBadge.GetComponent<RectTransform>();
            if (rt != null) rt.sizeDelta = new Vector2(gun ? 186f : 140f, 22f);
        }

        private void BuildMiniStatsStrip(Transform canvasRoot)
        {
            _miniStatsRoot = new GameObject("SALVO_MiniStats", typeof(RectTransform));
            _miniStatsRoot.transform.SetParent(canvasRoot, false);
            _miniStatsRt = _miniStatsRoot.GetComponent<RectTransform>();
            _miniStatsRt.anchorMin = new Vector2(0.5f, 0f);
            _miniStatsRt.anchorMax = new Vector2(0.5f, 0f);
            _miniStatsRt.pivot = new Vector2(0f, 0f);
            _miniStatsRt.anchoredPosition = MiniStatsFlightPos;
            _miniStatsRt.sizeDelta = new Vector2(330f, 18f);

            _miniStatsGlass = WsoTheme.CreateImage(_miniStatsRoot.transform, "GlassBack", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.44f), false, Image.Type.Sliced);
            StretchFill(_miniStatsGlass.rectTransform, 0f, 0f, 0f, 0f);
            _miniStatsGlass.raycastTarget = false;

            _miniStatsText = TrackText(WsoTheme.CreateText(_miniStatsRoot.transform, "Txt", "", WsoTheme.FontMicro, WsoTheme.WorldBlue, TextAlignmentOptions.MidlineLeft, _font));
            _miniStatsText.textWrappingMode = TextWrappingModes.NoWrap;
            _miniStatsText.fontStyle = FontStyles.Bold;
            StretchFill(_miniStatsText.rectTransform, 6f, 0f, -6f, 0f);

            _miniStatsRoot.SetActive(false);
        }

        // Pure borderless 2-line native-style status directly beneath top-right CAPACITOR 400kJ.
        // Always visible at every 1st/3rd-person angle with zero plates or boxes.
        private void UpdateTopRightStatus(
            bool show,
            bool armed,
            Doctrine doctrine,
            Aircraft ac,
            WsoFireControl fc,
            WsoDefense def,
            WsoEnergyEW ew,
            WsoPilotStats stats,
            WsoDoctrineStore store,
            string activePresetId,
            int reserveAam,
            bool showSortieStats,
            bool ru,
            bool isMpClient)
        {
            if (_flankRightRoot == null || _miniStatsRoot == null) return;
            if (_flankRightRoot.activeSelf != show) _flankRightRoot.SetActive(show);
            if (_miniStatsRoot.activeSelf != show) _miniStatsRoot.SetActive(show);
            if (!show) return;

            bool plain = WsoTheme.PlainLabels;
            Color acc = WsoTheme.GetAccentWorld(AccentPreset);

            // Line 1: SALVO+ mode · active weapon / range gate
            string modePart = isMpClient
                ? "SALVO+ MP"
                : (!armed
                    ? (ru ? "SALVO+ \u0412\u042B\u041A\u041B" : (plain ? "SALVO+ OFF" : "SALVO+ SAFE"))
                    : ("SALVO+ " + HudDocShort(doctrine, ru)));
            Color l1Col = isMpClient ? WsoTheme.TextMuted : (armed ? acc : WsoTheme.WorldAmber);
            string l1 = modePart;
            if (!isMpClient && armed && fc != null)
            {
                if (fc.IsWinchester)
                {
                    l1 = fc.GunAmmoCount > 0
                        ? $"{modePart} \u00B7 {(ru ? "\u041F\u0423\u0428\u041A\u0410" : "GUN ONLY")}"
                        : $"{modePart} \u00B7 {(ru ? "\u0411\u041A \u041F\u0423\u0421\u0422" : "WINCHESTER")}";
                    l1Col = fc.GunAmmoCount > 0 ? WsoTheme.WorldAmber : WsoTheme.WorldCrimson;
                }
                else
                {
                    WeaponInfo wpn = fc.LastWeapon;
                    float distKm = fc.ActiveTargetDistKm;
                    if (wpn != null && distKm > 0.05f)
                    {
                        string wn = WsoTheme.SanitizeAscii(string.IsNullOrEmpty(wpn.shortName) ? wpn.weaponName : wpn.shortName);
                        if (wn.Length > 8) wn = wn.Substring(0, 8);
                        bool hasMax = fc.ActiveWeaponMaxKm > 0.1f;
                        bool tooFar = hasMax && distKm > fc.ActiveWeaponMaxKm;
                        bool tooClose = fc.ActiveWeaponMinKm > 0.05f && distKm < fc.ActiveWeaponMinKm;
                        string gateTag = !hasMax ? ""
                            : (tooFar ? (ru ? " \u0414\u0410\u041B" : " FAR")
                            : (tooClose ? (ru ? " \u0411\u041B\u0417" : " CLS")
                            : (ru ? " \u041E\u041A" : " IN")));
                        l1 = $"{modePart} \u00B7 {wn} {WsoTheme.FmtKm(distKm)}{(ru ? "\u043A" : "k")}{gateTag}";
                        if (tooFar || tooClose) l1Col = WsoTheme.WorldAmber;
                    }
                }
            }
            if (!string.Equals(_lastTopL1, l1, StringComparison.Ordinal) || _lastTopL1Col != l1Col)
            {
                _lastTopL1 = l1;
                _lastTopL1Col = l1Col;
                _flankRightTxt.text = l1;
                _flankRightTxt.color = l1Col;
            }

            // Line 2: AAM/GUN · DEF/JAM/LSR % · optional K/PK%
            int aam = ac != null ? WsoFireControl.CountAam(ac, store, activePresetId) : 0;
            int gun = fc != null ? fc.GunAmmoCount : 0;
            string ammoPart = (aam <= 0 && gun > 0)
                ? ((ru ? "\u041F\u0423\u0428 " : "GUN ") + gun)
                : ((plain ? (ru ? "\u0412-\u0412 " : "AIR ") : "AAM ") + aam);
            int pct = ew != null ? Mathf.RoundToInt(Mathf.Clamp01(ew.PowerCharge01) * 100f) : 100;
            string ewTag;
            Color l2Col;
            if (def != null && def.UnderAttack)
            {
                ewTag = (def.Notch.Active && def.Notch.IsNotched) ? $"90\u00B0 {pct}%" : $"{pct}%";
                l2Col = (def.Notch.Active && def.Notch.IsNotched) ? WsoTheme.WorldViolet : WsoTheme.WorldCrimson;
            }
            else if (ew != null && ew.JamPodActive)
            {
                ewTag = $"{(ru ? (plain ? "\u041F\u041E\u041C" : "\u0420\u042D\u0411") : "JAM")} {pct}%";
                l2Col = WsoTheme.WorldViolet;
            }
            else if (ew != null && ew.LaserActive)
            {
                ewTag = $"{(ru ? (plain ? "\u041B\u0410\u0417" : "\u041B\u0417\u0420") : "LSR")} {pct}%";
                l2Col = WsoTheme.WorldPhosphor;
            }
            else
            {
                ewTag = $"{(ru ? "\u0417\u0410\u0429" : "DEF")} {pct}%";
                l2Col = (pct < 25 || (reserveAam > 0 && aam <= reserveAam)) ? WsoTheme.WorldAmber : WsoTheme.TextSub;
            }
            string l2 = $"{ammoPart} \u00B7 {ewTag}";
            if (showSortieStats && stats != null)
            {
                int tot = stats.SortieKillsTotal;
                int pk = fc != null ? fc.ActiveKillChancePct : 0;
                string kTag = (ru ? "\u0423" : "K") + tot;
                l2 = pk > 0 ? $"{l2} \u00B7 {kTag} PK {pk}%" : $"{l2} \u00B7 {kTag}";
            }
            if (!string.Equals(_lastTopL2, l2, StringComparison.Ordinal) || _lastTopL2Col != l2Col)
            {
                _lastTopL2 = l2;
                _lastTopL2Col = l2Col;
                _miniStatsText.text = l2;
                _miniStatsText.color = l2Col;
            }
        }

        private void UpdateMiniStatsStrip(WsoPilotStats stats, WsoFireControl fc, bool ru)
        {
            _miniStatsRt.anchoredPosition = _appliedHudTop
                ? (_previewMode ? new Vector2(-28f, -318f) : new Vector2(-14f, -182f))
                : MiniStatsFlightPos;
            int tot = stats != null ? stats.SortieKillsTotal : 0;
            int sam = stats != null ? stats.SortieKillsSam : 0;
            int air = stats != null ? stats.SortieKillsAir : 0;
            int arm = stats != null ? stats.SortieKillsArmor : 0;
            int shp = stats != null ? stats.SortieKillsShip : 0;
            int oth = stats != null ? stats.SortieKillsOther : 0;
            int pk = fc != null ? fc.ActiveKillChancePct : 0;
            bool lastStand = fc != null && fc.LastStandActive;

            if (tot == _lastMsTotal && sam == _lastMsSam && air == _lastMsAir && arm == _lastMsArmor &&
                shp == _lastMsShip && oth == _lastMsOther && pk == _lastMsPk &&
                lastStand == _lastMsLastStand && ru == _lastMsRu && _lastMiniStatsText != null)
            {
                return;
            }
            _lastMsTotal = tot;
            _lastMsSam = sam;
            _lastMsAir = air;
            _lastMsArmor = arm;
            _lastMsShip = shp;
            _lastMsOther = oth;
            _lastMsPk = pk;
            _lastMsLastStand = lastStand;
            _lastMsRu = ru;

            string killPart = stats != null ? stats.FormatSortieCompact(ru) : (ru ? "\u0423\u0411\u0418\u0422\u041E 0" : "KILLS 0");
            string text;
            if (lastStand && pk > 0)
                text = $"{killPart}  |  PK {pk}% !";
            else if (pk > 0)
                text = $"{killPart}  |  PK {pk}%";
            else
                text = killPart;

            text = WsoTheme.SanitizeAscii(text);
            Color col = lastStand ? WsoTheme.WorldCrimson
                : (pk >= 70 ? WsoTheme.WorldPhosphor
                : (pk > 0 && pk < 40 ? WsoTheme.WorldAmber : WsoTheme.WorldBlue));

            if (!string.Equals(_lastMiniStatsText, text, StringComparison.Ordinal))
            {
                _lastMiniStatsText = text;
                _miniStatsText.text = text;
            }
            if (_lastMiniStatsColor != col)
            {
                _lastMiniStatsColor = col;
                _miniStatsText.color = col;
            }
        }

        // =====================================================================
        // Runtime Updaters (dirty-checked, zero per-frame allocations)
        // =====================================================================

        private void UpdateHudBar(
            Aircraft ac,
            bool armed,
            Doctrine doctrine,
            WsoFireControl fc,
            WsoEnergyEW ew,
            WsoDoctrineStore store,
            string activePresetId,
            int reserveAam,
            bool ru,
            bool isMpClient)
        {
            bool plain = WsoTheme.PlainLabels;

            // Col 1: Arm lamp
            bool armStateChanged = !_hudCacheValid || _hudLastArmed != armed || _hudLastMpClient != isMpClient || _hudLastPlain != plain;
            if (armStateChanged || _hudLastRu != ru || _hudLastAccent != AccentPreset)
            {
                Color accent = isMpClient ? WsoTheme.TextMuted : (armed ? WsoTheme.GetAccentWorld(AccentPreset) : WsoTheme.WorldAmber);
                _hudLeftBar.color = accent;
                _hudArmLed.color = accent;
                _hudArmText.color = accent;
                _hudArmText.text = isMpClient
                    ? "MP"
                    : (plain
                        ? (armed ? (ru ? "\u0412\u041A\u041B" : "ON") : (ru ? "\u0412\u042B\u041A\u041B" : "OFF"))
                        : (armed ? (ru ? "\u0410\u041A\u0422\u0418\u0412" : "ARMED") : (ru ? "\u0412\u042B\u041A\u041B" : "SAFE")));
                if (_hudKey6Border != null) _hudKey6Border.color = WsoTheme.GetAccentBorder(AccentPreset);
                if (_hudKey6Txt != null) _hudKey6Txt.color = WsoTheme.GetAccentWorld(AccentPreset);
                _hudLastArmed = armed;
                _hudLastMpClient = isMpClient;
                _hudLastAccent = AccentPreset;
            }

            // Col 2: Doctrine icon + 1-word label (5-color semantic accent)
            if (armStateChanged || _hudLastDoc != doctrine || _hudLastPresetId != activePresetId || _hudLastRu != ru)
            {
                Color docCol = DoctrineAccent(doctrine);
                _hudDocIcon.sprite = WsoProceduralSprites.GetCategorySprite(CategoryForDoctrine(doctrine));
                _hudDocIcon.color = (!isMpClient && armed) ? docCol : WsoTheme.TextSub;
                _hudDocText.text = HudDocShort(doctrine, ru);
                _hudDocText.color = (!isMpClient && armed) ? docCol : WsoTheme.TextSub;
                _hudLastDoc = doctrine;
                _hudLastPresetId = activePresetId;
            }

            // Col 3a: Weapon icon kept hidden in ultra-sleek 436x30 strip so status text never clips
            WeaponInfo wpn = fc != null ? fc.LastWeapon : null;
            if (!_hudCacheValid || _hudLastWpn != wpn)
            {
                if (_hudWpnIcon != null && _hudWpnIcon.enabled)
                    _hudWpnIcon.enabled = false;
                _hudLastWpn = wpn;
            }

            // Col 3b: Crisp status text
            string rawStatus = fc != null ? fc.LastStatus : null;
            string status = isMpClient
                ? (ru ? "\u041F\u0410\u0421\u0421\u0418\u0412 \u00B7 MP" : "PASSIVE \u00B7 MP")
                : (string.IsNullOrEmpty(rawStatus)
                    ? (armed ? (ru ? "\u0413\u041E\u0422\u041E\u0412" : "READY") : (ru ? "\u0412\u042B\u041A\u041B" : "SAFE"))
                    : rawStatus);

            bool statusChanged = !_hudCacheValid || armStateChanged || !string.Equals(_hudLastStatus, status, StringComparison.Ordinal);
            int statusColorKey = isMpClient ? -1 : (statusChanged ? ClassifyStatusColor(status, armed) : _hudLastStatusColorKey);
            if (statusChanged || _hudLastStatusColorKey != statusColorKey)
            {
                string sanitized = WsoTheme.SanitizeAscii(status);
                if (sanitized.Length > 18) sanitized = sanitized.Substring(0, 18);
                _hudWpnText.text = sanitized;
                _hudWpnText.overflowMode = TextOverflowModes.Ellipsis;
                _hudWpnText.color = statusColorKey == -1 ? WsoTheme.TextMuted
                    : (statusColorKey == 2 ? WsoTheme.WorldCrimson
                    : (statusColorKey == 1 ? WsoTheme.WorldAmber : WsoTheme.TextPrimary));
                _hudLastStatus = status;
                _hudLastStatusColorKey = statusColorKey;
            }
            _hudIsArmed = armed;

            // Col 3c: Live Range-Band Bar
            float minKm = fc != null ? fc.ActiveWeaponMinKm : 0f;
            float maxKm = fc != null ? fc.ActiveWeaponMaxKm : 0f;
            float capKm = fc != null ? fc.ActiveWeaponCapKm : 0f;
            float distKm = fc != null ? fc.ActiveTargetDistKm : 0f;

            int rngHash = (Mathf.RoundToInt(minKm * 10f) * 397) ^
                          (Mathf.RoundToInt(maxKm * 10f) * 199) ^
                          (Mathf.RoundToInt(capKm * 10f) * 97) ^
                          Mathf.RoundToInt(distKm * 10f);
            if (!_hudCacheValid || _hudLastRangeHash != rngHash)
            {
                SetRangeBarVisual(minKm, maxKm, capKm, distKm);
                _hudLastRangeHash = rngHash;
            }

            // Col 4: AAM count (or live GUN ammo count when out of AAMs so player never sees fake empty!)
            int aam = ac != null ? WsoFireControl.CountAam(ac, store, activePresetId) : 0;
            int gunCount = fc != null ? fc.GunAmmoCount : 0;
            bool showGunInstead = aam <= 0 && gunCount > 0;
            int col4Key = showGunInstead ? (10000 + gunCount) : aam;
            int aamColorKey = showGunInstead ? 1 : (aam <= 0 ? 2 : (reserveAam > 0 && aam <= reserveAam ? 1 : 0));
            if (!_hudCacheValid || _hudLastAam != col4Key || _hudLastAamColorKey != aamColorKey || _hudLastPlain != plain || _hudLastRu != ru)
            {
                if (showGunInstead)
                    _hudAamText.text = (ru ? "\u041F\u0423\u0428 " : "GUN ") + gunCount;
                else if (plain)
                    _hudAamText.text = (ru ? "\u0412-\u0412 " : "AIR ") + aam;
                else
                    _hudAamText.text = aam >= 0 && aam < AamStrings.Length ? AamStrings[aam] : ("AAM " + aam);
                _hudAamText.color = aamColorKey == 2 ? WsoTheme.WorldCrimson
                    : (aamColorKey == 1 ? WsoTheme.WorldAmber : WsoTheme.WorldBlue);
                _hudLastAam = col4Key;
                _hudLastAamColorKey = aamColorKey;
            }

            // Col 5: EW Capacitor & Mode (LSR=Green, JAM=Purple, L+J=Purple/Green)
            int ewMode = 0; // 0 = EW idle, 1 = LSR, 2 = JAM, 3 = LSR+JAM
            float charge01 = ew != null ? Mathf.Clamp01(ew.PowerCharge01) : 1f;
            if (ew != null)
            {
                if (ew.LaserActive && ew.JamPodActive) ewMode = 3;
                else if (ew.LaserActive) ewMode = 1;
                else if (ew.JamPodActive) ewMode = 2;
            }
            int ewPct = Mathf.RoundToInt(charge01 * 100f);
            _hudTargetEw01 = charge01;
            if (!_hudCacheValid || _hudLastEwMode != ewMode || _hudLastEwPct != ewPct || _hudLastPlain != plain || _hudLastRu != ru)
            {
                Color ewCol = ewMode == 1 ? WsoTheme.WorldPhosphor
                    : ((ewMode == 2 || ewMode == 3) ? WsoTheme.WorldViolet : WsoTheme.TextMuted);
                if (plain)
                {
                    _hudEwLabel.text = ru
                        ? (ewMode == 3 ? "\u041B+\u041F" : (ewMode == 1 ? "\u041B\u0410\u0417" : (ewMode == 2 ? "\u041F\u041E\u041C" : "\u0417\u0410\u0429")))
                        : (ewMode == 3 ? "L+J" : (ewMode == 1 ? "LSR" : (ewMode == 2 ? "JAM" : "DEF")));
                }
                else
                {
                    _hudEwLabel.text = ewMode == 3 ? "LSR+J" : (ewMode == 1 ? "LSR" : (ewMode == 2 ? "JAM" : "EW"));
                }
                _hudEwLabel.color = ewCol;
                if (!EffectsEnabled)
                    _hudEwFillRt.sizeDelta = new Vector2(HudEwBarW * charge01, 4f);
                _hudEwFillImg.color = ewMode == 0 ? WsoTheme.PhosphorDim : ewCol;
                _hudLastEwMode = ewMode;
                _hudLastEwPct = ewPct;
            }

            // Left 3px status strip: ARMED (accent/phosphor), SAFE (amber), JAM (violet), ALERT (crimson)
            if (_hudLeftStrip != null)
            {
                if (!isMpClient && statusColorKey == 2) _hudLeftStrip.color = WsoTheme.WorldCrimson;
                else if (!isMpClient && (ewMode == 2 || ewMode == 3)) _hudLeftStrip.color = WsoTheme.WorldViolet;
                else if (isMpClient) _hudLeftStrip.color = WsoTheme.TextMuted;
                else _hudLeftStrip.color = armed ? WsoTheme.GetAccentWorld(AccentPreset) : WsoTheme.WorldAmber;
            }

            AnimateHudStripEffects();
            _hudLastRu = ru;
            _hudLastPlain = plain;
            _hudCacheValid = true;
        }

        private void AnimateHudStripEffects()
        {
            float dt = Time.unscaledDeltaTime;
            Color worldAcc = WsoTheme.GetAccentWorld(AccentPreset);
            if (!EffectsEnabled)
            {
                _hudCurEw01 = _hudTargetEw01;
                if (_hudEwFillRt != null) _hudEwFillRt.sizeDelta = new Vector2(HudEwBarW * _hudCurEw01, 4f);
                if (_hudHasTick && _hudRangeTickRt != null) _hudRangeTickRt.anchoredPosition = new Vector2(_hudTargetTickX, 0f);
                if (_hudScanBarImg != null && _hudScanBarImg.enabled) _hudScanBarImg.enabled = false;
                if (_hudBorderImg != null) _hudBorderImg.color = WsoTheme.FrameMuted;
                if (_hudLeftBar != null) _hudLeftBar.color = _hudIsArmed ? worldAcc : WsoTheme.WorldAmber;
                if (_hudArmLed != null) _hudArmLed.color = _hudIsArmed ? worldAcc : WsoTheme.WorldAmber;
                return;
            }

            float lerpK = Mathf.Clamp01(dt * 10f);
            _hudCurEw01 = Mathf.Lerp(_hudCurEw01, _hudTargetEw01, lerpK);
            if (_hudEwFillRt != null)
                _hudEwFillRt.sizeDelta = new Vector2(HudEwBarW * _hudCurEw01, 4f);

            if (_hudHasTick && _hudRangeTickRt != null)
            {
                _hudCurTickX = Mathf.Lerp(_hudCurTickX, _hudTargetTickX, lerpK);
                _hudRangeTickRt.anchoredPosition = new Vector2(_hudCurTickX, 0f);
            }

            // Breathing ARMED LED (0.75 Hz)
            if (_hudIsArmed)
            {
                float breath = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 4.71f);
                _hudArmLed.color = new Color(worldAcc.r, worldAcc.g, worldAcc.b, breath);
            }
            else
            {
                _hudArmLed.color = WsoTheme.WorldAmber;
            }

            // Subtle accent scan bar gliding across range track while armed & idle
            if (_hudScanBarImg != null)
            {
                bool showScan = _hudIsArmed && !_hudHasTick;
                if (_hudScanBarImg.enabled != showScan) _hudScanBarImg.enabled = showScan;
                if (showScan)
                {
                    _hudScanPhase = Mathf.Repeat(_hudScanPhase + dt * 0.55f, 1f);
                    float ping = Mathf.PingPong(_hudScanPhase * 2f, 1f);
                    _hudScanBarRt.anchoredPosition = new Vector2(10f + ping * (HudRangeBarW - 20f), 0f);
                    _hudScanBarImg.color = new Color(worldAcc.r, worldAcc.g, worldAcc.b, 0.55f);
                }
            }

            // Crisp 0.45s launch flash on border and top arm bar
            if (_hudLaunchFlash > 0f)
            {
                _hudLaunchFlash = Mathf.Max(0f, _hudLaunchFlash - dt);
                float f = _hudLaunchFlash / 0.45f;
                Color baseBorder = WsoTheme.FrameMuted;
                if (_hudBorderImg != null)
                    _hudBorderImg.color = Color.Lerp(baseBorder, WsoTheme.WorldAmber, f);
                if (_hudLeftBar != null)
                    _hudLeftBar.color = Color.Lerp(_hudIsArmed ? worldAcc : WsoTheme.WorldAmber, WsoTheme.WorldAmber, f);
            }
            else
            {
                if (_hudBorderImg != null) _hudBorderImg.color = WsoTheme.FrameMuted;
                if (_hudLeftBar != null) _hudLeftBar.color = _hudIsArmed ? worldAcc : WsoTheme.WorldAmber;
            }
        }

        private void SetRangeBarVisual(float minKm, float maxKm, float capKm, float distKm)
        {
            if (capKm <= 0.1f || maxKm <= 0f)
            {
                _hudRangeFillRt.sizeDelta = new Vector2(0f, 0f);
                _hudRangeTickImg.enabled = false;
                _hudHasTick = false;
                return;
            }

            float nMin = Mathf.Clamp01(minKm / capKm);
            float nMax = Mathf.Clamp01(maxKm / capKm);
            if (nMax < nMin) nMax = nMin;

            Color worldAcc = WsoTheme.GetAccentWorld(AccentPreset);
            _hudRangeFillRt.anchoredPosition = new Vector2(nMin * HudRangeBarW, 0f);
            _hudRangeFillRt.sizeDelta = new Vector2(Mathf.Max(3f, (nMax - nMin) * HudRangeBarW), 0f);
            _hudRangeFillImg.color = worldAcc;

            if (distKm > 0.01f)
            {
                float nDist = Mathf.Clamp01(distKm / capKm);
                _hudTickInRange = distKm >= minKm && distKm <= maxKm;
                _hudTargetTickX = nDist * HudRangeBarW;
                if (!_hudHasTick || !EffectsEnabled)
                    _hudCurTickX = _hudTargetTickX;
                _hudHasTick = true;
                _hudRangeTickImg.enabled = true;
                _hudRangeTickRt.anchoredPosition = new Vector2(_hudCurTickX, 0f);
                _hudRangeTickImg.color = _hudTickInRange ? worldAcc : WsoTheme.WorldAmber;
            }
            else
            {
                _hudHasTick = false;
                _hudRangeTickImg.enabled = false;
            }
        }

        internal static string CompactFlightCue(string raw, bool ru)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            if (raw.IndexOf("< 20", StringComparison.OrdinalIgnoreCase) >= 0 ||
                raw.IndexOf("BREAK RADAR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                raw.IndexOf("\u0421\u041D\u0418\u0416\u0410\u0419\u0421\u042F", StringComparison.OrdinalIgnoreCase) >= 0)
                return ru ? "v <20\u043C \u00B7 \u0420\u041B\u0421" : "v <20m \u00B7 RDR";
            if (raw.IndexOf("CUT THROTTLE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                raw.IndexOf("\u0421\u0411\u0420\u041E\u0421\u042C \u0413\u0410\u0417", StringComparison.OrdinalIgnoreCase) >= 0)
                return ru ? "\u0413\u0410\u0417 0 \u00B7 \u0418\u041A" : "THR 0 \u00B7 IR";
            if (raw.IndexOf("HILL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                raw.IndexOf("POP UP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                raw.IndexOf("\u0425\u041E\u041B\u041C", StringComparison.OrdinalIgnoreCase) >= 0)
                return ru ? "^ \u0425\u041E\u041B\u041C" : "^ HILL";
            if (raw.IndexOf("TURN UP", StringComparison.OrdinalIgnoreCase) >= 0 || raw.IndexOf("\u0412\u042B\u0428\u0415 ", StringComparison.OrdinalIgnoreCase) >= 0)
                return "^ " + ExtractCueDeg(raw);
            if (raw.IndexOf("TURN DOWN", StringComparison.OrdinalIgnoreCase) >= 0 || raw.IndexOf("\u041D\u0418\u0416\u0415 ", StringComparison.OrdinalIgnoreCase) >= 0)
                return "v " + ExtractCueDeg(raw);
            if (raw.IndexOf("TURN LEFT", StringComparison.OrdinalIgnoreCase) >= 0 || raw.IndexOf("\u041B\u0415\u0412\u0415\u0415 ", StringComparison.OrdinalIgnoreCase) >= 0)
                return "< " + ExtractCueDeg(raw);
            if (raw.IndexOf("TURN RIGHT", StringComparison.OrdinalIgnoreCase) >= 0 || raw.IndexOf("\u041F\u0420\u0410\u0412\u0415\u0415 ", StringComparison.OrdinalIgnoreCase) >= 0)
                return "> " + ExtractCueDeg(raw);
            if (raw.IndexOf("LOW CAP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                raw.IndexOf("\u041D\u0418\u0417\u041A\u0418\u0419 \u0417\u0410\u0420\u042F\u0414", StringComparison.OrdinalIgnoreCase) >= 0)
                return ru ? "\u0412\u042B\u041A\u041B \u0420\u041B\u0421" : "RADAR OFF";
            if (raw.IndexOf("NUKE", StringComparison.OrdinalIgnoreCase) >= 0 || raw.IndexOf("\u042F\u041E", StringComparison.OrdinalIgnoreCase) >= 0)
                return ru ? "\u042F\u041E \u0421\u0422\u041E\u041F" : "NUKE HOLD";
            if (raw.IndexOf("FIRING", StringComparison.OrdinalIgnoreCase) >= 0 || raw.IndexOf("\u041F\u0423\u0421\u041A ", StringComparison.OrdinalIgnoreCase) >= 0)
                return ru ? "\u041F\u0423\u0421\u041A" : "FIRE";

            string s = raw;
            int arrow = s.IndexOf(" -> ", StringComparison.Ordinal);
            if (arrow > 0) s = s.Substring(0, arrow);
            if (s.StartsWith("!", StringComparison.Ordinal))
            {
                int sep = s.IndexOf(" \u00B7 ", StringComparison.Ordinal);
                if (sep > 0 && sep + 3 < s.Length) s = s.Substring(sep + 3);
            }
            s = s.Trim();
            if (s.Length > 16) s = s.Substring(0, 16);
            return s;
        }

        private static string ExtractCueDeg(string raw)
        {
            int degIdx = raw.IndexOf('\u00B0');
            if (degIdx <= 0) return "";
            int start = degIdx - 1;
            while (start >= 0 && char.IsDigit(raw[start])) start--;
            start++;
            return start < degIdx ? raw.Substring(start, degIdx - start + 1) : "";
        }

        private void UpdateFlightCue(string cueRaw, int level)
        {
            if (_cueCacheValid && _lastCueLevel == level && string.Equals(_lastCueRaw, cueRaw, StringComparison.Ordinal))
                return;

            _flightCueText.text = WsoTheme.SanitizeAscii(CompactFlightCue(cueRaw, _lastRu));
            Color col = level < 0 ? WsoTheme.WorldViolet
                : level >= 3 ? WsoTheme.WorldPhosphor
                : (level == 2 ? WsoTheme.WorldAmber : WsoTheme.WorldBlue);
            _flightCueText.color = col;
            _lastCueRaw = cueRaw;
            _lastCueLevel = level;
            _cueCacheValid = true;
        }

        internal static Vector3 GetExternalAimForward()
        {
            if (_aimForwardGetter == null && Time.unscaledTime >= _nextAimRigProbe)
            {
                _nextAimRigProbe = Time.unscaledTime + 5f;
                try
                {
                    var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < assemblies.Length; i++)
                    {
                        Type t = assemblies[i].GetType("AimRig");
                        if (t == null) continue;
                        PropertyInfo p = t.GetProperty("AimForward", BindingFlags.Public | BindingFlags.Static);
                        if (p == null || p.PropertyType != typeof(Vector3)) continue;
                        MethodInfo getter = p.GetGetMethod();
                        if (getter == null) continue;
                        _aimForwardGetter = (Func<Vector3>)Delegate.CreateDelegate(typeof(Func<Vector3>), getter);
                        break;
                    }
                }
                catch
                {
                    _aimForwardGetter = null;
                }
            }
            if (_aimForwardGetter == null) return Vector3.zero;
            try
            {
                return _aimForwardGetter();
            }
            catch
            {
                _aimForwardGetter = null;
                return Vector3.zero;
            }
        }

        // Best available "where the pilot is looking" direction: external mouse-aim vector,
        // else the camera ray through the cursor, else the fallback (nose).
        internal static Vector3 ResolveAimDirection(Aircraft ac, Vector3 fallback)
        {
            Vector3 fwd = GetExternalAimForward();
            if (fwd.sqrMagnitude > 0.01f) return fwd.normalized;
            Camera cam = ac != null ? MainCamera() : null;
            if (cam != null)
            {
                try
                {
                    Ray r = cam.ScreenPointToRay(Input.mousePosition);
                    if (r.direction.sqrMagnitude > 0.01f) return r.direction.normalized;
                }
                catch { }
            }
            return fallback;
        }

        private static bool TryGetAimCursorCanvasPos(Aircraft ac, RectTransform parentRt, out Vector2 local)
        {
            local = Vector2.zero;
            if (parentRt == null) return false;

            Vector2 screenPos = Vector2.zero;
            bool haveScreen = false;
            Camera cam = ac != null ? MainCamera() : null;
            if (cam != null)
            {
                Vector3 fwd = GetExternalAimForward();
                if (fwd.sqrMagnitude > 0.01f)
                {
                    Vector3 sp = cam.WorldToScreenPoint(ac.transform.position + fwd.normalized * 2000f);
                    if (sp.z > 0f)
                    {
                        float marginX = Screen.width * 0.1f;
                        float marginY = Screen.height * 0.1f;
                        if (sp.x >= -marginX && sp.x <= Screen.width + marginX &&
                            sp.y >= -marginY && sp.y <= Screen.height + marginY)
                        {
                            screenPos = new Vector2(sp.x, sp.y);
                            haveScreen = true;
                        }
                    }
                }
            }
            if (!haveScreen)
            {
                // Legacy Input throws when Active Input Handling is "new only": never break the
                // whole HUD frame because of it (fallback = screen centre).
                Vector3 mouse;
                try { mouse = Input.mousePosition; }
                catch { mouse = new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f); }
                if (mouse.x >= 0f && mouse.x <= Screen.width && mouse.y >= 0f && mouse.y <= Screen.height)
                    screenPos = new Vector2(mouse.x, mouse.y);
                else
                    screenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            }

            // Overlay canvas: no camera needed for the screen->local conversion.
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, screenPos, null, out local);
        }
    }
}
