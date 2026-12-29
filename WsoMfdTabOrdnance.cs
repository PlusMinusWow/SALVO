using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SALVO
{
    public sealed partial class WsoMfdConsole
    {
        // =====================================================================
        // TAB 0: ORDNANCE / АРСЕНАЛ
        // =====================================================================
        private void BuildTab0Ordnance(Transform root)
        {
            // Preset Bar (38px)
            var pBar = new GameObject("PresetBar", typeof(RectTransform));
            pBar.transform.SetParent(root, false);
            _presetBarRt = pBar.GetComponent<RectTransform>();
            WsoTheme.SetRect(_presetBarRt, 0f, 0f, ContentW, 38f);

            // Left Column: 426px wide, y=44..616 (572px tall)
            const float LeftW = 426f;
            const float BodyY = 44f;
            const float BodyH = 572f;

            // Filter Strip (36px)
            float fw = (LeftW - 24f) / 5f;
            for (int i = 0; i < 5; i++)
            {
                int fIdx = i;
                var fb = CreateChamferCard(root, "Filter_" + i, WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out Image fBg, out Image fBd);
                WsoTheme.SetRect(fb.GetComponent<RectTransform>(), i * (fw + 6f), BodyY, fw, 36f);
                AttachClick(fb, () =>
                {
                    int code = OrdnanceChipCodes[fIdx];
                    if (_wpnFilter != code)
                    {
                        _wpnFilter = code;
                        _audio?.PlayClickSoft();
                        _dirty = true;
                    }
                });
                _filterBgs[i] = fBg;
                _filterBorders[i] = fBd;
                _filterTxts[i] = MakeText(fb.transform, "Lbl", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(_filterTxts[i].rectTransform, 2f, 0f, -2f, 0f);
            }

            // ScrollRect Rack (426 x 528)
            var rackFrame = CreateChamferCard(root, "WeaponRack", WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(rackFrame.GetComponent<RectTransform>(), 0f, BodyY + 44f, LeftW, BodyH - 44f);
            CreateScrollGrid(rackFrame.transform, out _rackContentRt, 196f, 112f, 12, 10, 10f);

            _rackEmptyTxt = MakeText(rackFrame.transform, "Empty", "", 13f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            StretchFill(_rackEmptyTxt.rectTransform, 20f, 20f, -20f, -20f);
            _rackEmptyTxt.gameObject.SetActive(false);

            // Right Column: 726px wide (x=446)
            const float Rx = LeftW + 20f;
            const float RightW = ContentW - Rx; // 726

            BuildTab0HeroStage(root, Rx, BodyY, RightW, 172f);
            BuildTab0RulerStage(root, Rx, BodyY + 180f, RightW, 242f);
            BuildTab0InstrumentsStage(root, Rx, BodyY + 430f, RightW, 142f);
        }

        private void BuildTab0HeroStage(Transform root, float x, float y, float w, float h)
        {
            _heroStage = CreateChamferCard(root, "HeroStage", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_heroStage.GetComponent<RectTransform>(), x, y, w, h);

            // Left Radar Blueprint Box (296 x 136)
            var box = CreateChamferCard(_heroStage.transform, "BlueprintBox", WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(box.GetComponent<RectTransform>(), 16f, 18f, 296f, 136f);
            box.AddComponent<RectMask2D>();
            var grid = WsoTheme.CreateImage(box.transform, "RadarGrid", WsoProceduralSprites.RadarGrid,
                new Color(WsoTheme.PhosphorDim.r, WsoTheme.PhosphorDim.g, WsoTheme.PhosphorDim.b, 0.30f));
            StretchFill(grid.rectTransform, 4f, 4f, -4f, -4f);

            _heroRadarSweepImg = WsoTheme.CreateImage(box.transform, "RadarSweep", WsoProceduralSprites.RadarSweep,
                new Color(WsoTheme.Phosphor.r, WsoTheme.Phosphor.g, WsoTheme.Phosphor.b, 0.55f));
            _heroRadarSweepRt = _heroRadarSweepImg.rectTransform;
            _heroRadarSweepRt.anchorMin = new Vector2(0.5f, 0.5f);
            _heroRadarSweepRt.anchorMax = new Vector2(0.5f, 0.5f);
            _heroRadarSweepRt.pivot = new Vector2(0.5f, 0.5f);
            _heroRadarSweepRt.anchoredPosition = Vector2.zero;
            _heroRadarSweepRt.sizeDelta = new Vector2(310f, 310f);

            _heroSil = WsoTheme.CreateImage(box.transform, "HeroSil", null, Color.white);
            _heroSil.preserveAspect = true;
            StretchFill(_heroSil.rectTransform, 10f, 8f, -10f, -8f);

            // Right details (widened header stack so long weapon names don't clip + scrollable description)
            float titleW = Mathf.Max(234f, w - 496f);
            _heroTitleTxt = MakeText(_heroStage.transform, "Title", "", 20f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_heroTitleTxt.rectTransform, 328f, 10f, titleW, 28f);
            _heroTitleTxt.overflowMode = TextOverflowModes.Ellipsis;

            var autoBtn = CreateChamferCard(_heroStage.transform, "AutoSwitch", WsoTheme.GunmetalElev, WsoTheme.Phosphor, out _heroAutoBg, out _heroAutoBorder);
            WsoTheme.SetRect(autoBtn.GetComponent<RectTransform>(), w - 160f, 14f, 144f, 40f);
            AttachClick(autoBtn, () =>
            {
                if (!_hasSelWeapon) return;
                var store = GetStore?.Invoke();
                if (store == null) return;
                string preset = GetSafePresetId(store);
                store.ToggleWeapon(preset, _selWeapon.Info);
                bool nowOn = store.IsWeaponAllowed(preset, _selWeapon.Info);
                _audio?.PlayToggle(nowOn);
                _dirty = true;
            });
            _heroAutoLed = WsoTheme.CreateImage(autoBtn.transform, "Led", WsoProceduralSprites.Circle, WsoTheme.Phosphor);
            WsoTheme.SetRect(_heroAutoLed.rectTransform, 10f, 15f, 10f, 10f);
            _heroAutoTxt = MakeText(autoBtn.transform, "Lbl", "", 11.5f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_heroAutoTxt.rectTransform, 26f, 0f, 112f, 40f);

            _heroRoleTxt = MakeText(_heroStage.transform, "Role", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            WsoTheme.SetRect(_heroRoleTxt.rectTransform, 328f, 38f, titleW, 18f);
            _heroRoleTxt.overflowMode = TextOverflowModes.Ellipsis;

            _heroSpecsTxt = MakeText(_heroStage.transform, "Specs", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_heroSpecsTxt.rectTransform, 328f, 58f, 382f, 20f);

            // Full scrollable weapon description box (zero "..." truncation!)
            var descSrGo = new GameObject("DescScroll", typeof(RectTransform), typeof(ScrollRect));
            descSrGo.transform.SetParent(_heroStage.transform, false);
            WsoTheme.SetRect(descSrGo.GetComponent<RectTransform>(), 328f, 82f, 382f, 80f);

            var descVpGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            descVpGo.transform.SetParent(descSrGo.transform, false);
            var descVpRt = descVpGo.GetComponent<RectTransform>();
            StretchFill(descVpRt, 0f, 0f, 0f, 0f);
            descVpGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);

            var descContentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            descContentGo.transform.SetParent(descVpGo.transform, false);
            var descContentRt = descContentGo.GetComponent<RectTransform>();
            descContentRt.anchorMin = new Vector2(0f, 1f);
            descContentRt.anchorMax = new Vector2(1f, 1f);
            descContentRt.pivot = new Vector2(0.5f, 1f);
            descContentRt.anchoredPosition = Vector2.zero;
            descContentRt.sizeDelta = Vector2.zero;
            var descVlg = descContentGo.GetComponent<VerticalLayoutGroup>();
            descVlg.padding = new RectOffset(0, 6, 0, 10);
            descVlg.childControlWidth = true;
            descVlg.childControlHeight = true;
            descVlg.childForceExpandWidth = true;
            descVlg.childForceExpandHeight = false;
            descContentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _heroDescTxt = MakeText(descContentGo.transform, "Desc", "", 11.5f, WsoTheme.TextSub, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            _heroDescTxt.textWrappingMode = TextWrappingModes.Normal;
            _heroDescTxt.overflowMode = TextOverflowModes.Overflow;

            _heroDescScroll = descSrGo.GetComponent<ScrollRect>();
            _heroDescScroll.viewport = descVpRt;
            _heroDescScroll.content = descContentRt;
            _heroDescScroll.horizontal = false;
            _heroDescScroll.vertical = true;
            _heroDescScroll.scrollSensitivity = 24f;
            _heroDescScroll.movementType = ScrollRect.MovementType.Clamped;
        }

        private void BuildTab0RulerStage(Transform root, float x, float y, float w, float h)
        {
            _rulerStage = CreateChamferCard(root, "RulerStage", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_rulerStage.GetComponent<RectTransform>(), x, y, w, h);

            _rulerTitleTxt = MakeText(_rulerStage.transform, "Hdr", "", 14f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_rulerTitleTxt.rectTransform, 16f, 12f, 420f, 22f);

            var badge = CreateChamferPill(_rulerStage.transform, "ModeBadge", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _rulerBadgeBorder);
            SetTopRight(badge.GetComponent<RectTransform>(), 16f, 12f, 96f, 22f);
            _rulerBadgeTxt = MakeText(badge.transform, "Lbl", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_rulerBadgeTxt.rectTransform, 0f, 0f, 0f, 0f);

            // Live Flight-Path Diagram (694 x 60)
            const float DiagW = 694f;
            var diag = CreateBox(_rulerStage.transform, "FlightPathDiag", WsoTheme.CarbonVoid);
            WsoTheme.SetRect(diag.GetComponent<RectTransform>(), 16f, 42f, DiagW, 60f);
            var diagBd = WsoTheme.CreateImage(diag.transform, "Bd", WsoProceduralSprites.ChamferBorder6, WsoTheme.Hairline, false, Image.Type.Sliced);
            StretchFill(diagBd.rectTransform, 0f, 0f, 0f, 0f);

            var jetIc = WsoTheme.CreateImage(diag.transform, "Jet", WsoProceduralSprites.IconJetMini, WsoTheme.Phosphor);
            jetIc.preserveAspect = true;
            WsoTheme.SetRect(jetIc.rectTransform, 12f, 8f, 26f, 26f);
            jetIc.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            _rulerYouTxt = MakeText(diag.transform, "You", "YOU", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_rulerYouTxt.rectTransform, 4f, 36f, 42f, 18f);

            // Track spanning 0..capKm (x=54..682 => width 628)
            var track = CreateBox(diag.transform, "Track", WsoTheme.GunmetalPanel);
            _diagTrackRt = track.GetComponent<RectTransform>();
            WsoTheme.SetRect(_diagTrackRt, 54f, 10f, 628f, 28f);

            var hazGo = new GameObject("Hazard", typeof(RectTransform), typeof(Image));
            hazGo.transform.SetParent(track.transform, false);
            _diagHazardRt = hazGo.GetComponent<RectTransform>();
            var hazImg = hazGo.GetComponent<Image>();
            hazImg.sprite = WsoProceduralSprites.HazardStripe;
            hazImg.type = Image.Type.Tiled;
            hazImg.color = new Color(WsoTheme.CombatAmber.r, WsoTheme.CombatAmber.g, WsoTheme.CombatAmber.b, 0.28f);
            hazImg.raycastTarget = false;
            _diagHazardTxt = MakeText(hazGo.transform, "Lbl", "", 12f, WsoTheme.AmberBright, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_diagHazardTxt.rectTransform, 2f, 0f, -2f, 0f);

            _diagMaxLabelTxt = MakeText(track.transform, "MaxLbl", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            StretchFill(_diagMaxLabelTxt.rectTransform, 8f, 0f, -8f, 0f);

            var actGo = new GameObject("ActiveSpan", typeof(RectTransform), typeof(Image));
            actGo.transform.SetParent(track.transform, false);
            _diagActiveRt = actGo.GetComponent<RectTransform>();
            _diagActiveImg = actGo.GetComponent<Image>();
            _diagActiveImg.sprite = WsoProceduralSprites.Solid;
            _diagActiveImg.color = WsoTheme.Phosphor;
            _diagActiveImg.raycastTarget = false;

            var tickL = CreateSolidPanel(actGo.transform, "TickL", WsoTheme.TextPrimary);
            tickL.GetComponent<RectTransform>().anchorMin = new Vector2(0f, 0f);
            tickL.GetComponent<RectTransform>().anchorMax = new Vector2(0f, 1f);
            tickL.GetComponent<RectTransform>().pivot = new Vector2(0f, 0.5f);
            tickL.GetComponent<RectTransform>().sizeDelta = new Vector2(2f, 0f);
            var tickR = CreateSolidPanel(actGo.transform, "TickR", WsoTheme.TextPrimary);
            tickR.GetComponent<RectTransform>().anchorMin = new Vector2(1f, 0f);
            tickR.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 1f);
            tickR.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
            tickR.GetComponent<RectTransform>().sizeDelta = new Vector2(2f, 0f);

            _diagActiveTxt = MakeText(actGo.transform, "Span", "", 12f, WsoTheme.CarbonVoid, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_diagActiveTxt.rectTransform, 4f, 0f, -4f, 0f);

            _diagTick0 = MakeText(diag.transform, "T0", "0", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            WsoTheme.SetRect(_diagTick0.rectTransform, 54f, 39f, 80f, 18f);
            _diagTickMid = MakeText(diag.transform, "TMid", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            WsoTheme.SetRect(_diagTickMid.rectTransform, 318f, 39f, 100f, 18f);
            _diagTickMax = MakeText(diag.transform, "TMax", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineRight, FontStyles.Normal);
            WsoTheme.SetRect(_diagTickMax.rectTransform, 572f, 39f, 110f, 18f);

            // Sliders (MIN at y=112, MAX at y=152)
            _minSlider = BuildChamferSliderRow(_rulerStage.transform, 16f, 112f, DiagW, "MIN",
                out _minLblTxt, out _minFillImg, out _minValTxt,
                v => OnSliderDragged(true, v), () => NudgeSlider(true, -1f), () => NudgeSlider(true, 1f));
            _maxSlider = BuildChamferSliderRow(_rulerStage.transform, 16f, 152f, DiagW, "MAX",
                out _maxLblTxt, out _maxFillImg, out _maxValTxt,
                v => OnSliderDragged(false, v), () => NudgeSlider(false, -1f), () => NudgeSlider(false, 1f));

            // 4 Human Preset Buttons (y=196, 36px tall)
            float bw = (DiagW - 24f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                int pIdx = i;
                var pb = CreateChamferCard(_rulerStage.transform, "RngPreset_" + i, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out Image pBd);
                WsoTheme.SetRect(pb.GetComponent<RectTransform>(), 16f + i * (bw + 8f), 196f, bw, 36f);
                AttachClick(pb, () => ApplyQuickRangePreset(pIdx));
                _rangePresetBorders[i] = pBd;
                _rangePresetTxts[i] = MakeText(pb.transform, "Lbl", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(_rangePresetTxts[i].rectTransform, 4f, 0f, -4f, 0f);
            }
        }

        private Slider BuildChamferSliderRow(
            Transform parent,
            float x,
            float y,
            float w,
            string label,
            out TMP_Text lblTxt,
            out Image fillImg,
            out TMP_Text valTxt,
            Action<float> onChanged,
            Action onDec,
            Action onInc)
        {
            lblTxt = MakeText(parent, "SLbl_" + label, label, 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(lblTxt.rectTransform, x, y, 54f, 34f);

            var decBtn = CreateChamferButton(parent, "Dec_" + label, 34f, 34f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, onDec);
            WsoTheme.SetRect(decBtn.GetComponent<RectTransform>(), x + 58f, y, 34f, 34f);
            var decIc = WsoTheme.CreateImage(decBtn.transform, "Ic", WsoProceduralSprites.IconMinus, WsoTheme.TextPrimary);
            decIc.preserveAspect = true;
            decIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            decIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            decIc.rectTransform.sizeDelta = new Vector2(16f, 16f);

            float sliderX = x + 100f;
            float sliderW = w - 242f;
            var sGo = new GameObject("Slider_" + label, typeof(RectTransform), typeof(Slider));
            sGo.transform.SetParent(parent, false);
            WsoTheme.SetRect(sGo.GetComponent<RectTransform>(), sliderX, y, sliderW, 34f);

            var bg = CreateSolidPanel(sGo.transform, "Bg", WsoTheme.CarbonVoid);
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.5f);
            bgRt.anchorMax = new Vector2(1f, 0.5f);
            bgRt.sizeDelta = new Vector2(0f, 8f);
            bg.GetComponent<Image>().raycastTarget = true;

            var fa = new GameObject("FillArea", typeof(RectTransform));
            fa.transform.SetParent(sGo.transform, false);
            var faRt = fa.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.5f);
            faRt.anchorMax = new Vector2(1f, 0.5f);
            faRt.sizeDelta = new Vector2(-16f, 8f);

            var fill = CreateSolidPanel(fa.transform, "Fill", WsoTheme.Phosphor);
            fillImg = fill.GetComponent<Image>();
            StretchFill(fill.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            var ha = new GameObject("HandleArea", typeof(RectTransform));
            ha.transform.SetParent(sGo.transform, false);
            var haRt = ha.GetComponent<RectTransform>();
            haRt.anchorMin = new Vector2(0f, 0.5f);
            haRt.anchorMax = new Vector2(1f, 0.5f);
            haRt.sizeDelta = new Vector2(-16f, 22f);

            var handle = CreateChamferPill(ha.transform, "Handle", WsoTheme.GunmetalElev, new Color(WsoTheme.Phosphor.r, WsoTheme.Phosphor.g, WsoTheme.Phosphor.b, 0.65f), out _);
            var hRt = handle.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(14f, 22f);
            handle.GetComponent<Image>().raycastTarget = true;

            var incBtn = CreateChamferButton(parent, "Inc_" + label, 34f, 34f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, onInc);
            WsoTheme.SetRect(incBtn.GetComponent<RectTransform>(), sliderX + sliderW + 8f, y, 34f, 34f);
            var incIc = WsoTheme.CreateImage(incBtn.transform, "Ic", WsoProceduralSprites.IconPlus, WsoTheme.TextPrimary);
            incIc.preserveAspect = true;
            incIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            incIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            incIc.rectTransform.sizeDelta = new Vector2(16f, 16f);

            valTxt = MakeText(parent, "Val_" + label, "", 14f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            WsoTheme.SetRect(valTxt.rectTransform, x + w - 92f, y, 92f, 34f);

            var slider = sGo.GetComponent<Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = hRt;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.wholeNumbers = false;
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return slider;
        }

        private void BuildTab0InstrumentsStage(Transform root, float x, float y, float w, float h)
        {
            _instStage = CreateChamferCard(root, "InstrumentsStage", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_instStage.GetComponent<RectTransform>(), x, y, w, h);

            // Card 1: Per-Weapon Persistent Salvo [MIN..MAX] (224x122)
            var c1 = CreateChamferCard(_instStage.transform, "CardSalvo", WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(c1.GetComponent<RectTransform>(), 16f, 10f, 224f, 122f);
            _instSalvoCard = c1.transform;

            _instSalvoHdr = MakeText(c1.transform, "Hdr", "", 11.5f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_instSalvoHdr.rectTransform, 10f, 5f, 122f, 18f);

            _instSalvoResetBtn = CreateChamferPill(c1.transform, "SalvoReset", WsoTheme.GunmetalElev, WsoTheme.CombatAmber, out _);
            WsoTheme.SetRect(_instSalvoResetBtn.GetComponent<RectTransform>(), 136f, 5f, 54f, 18f);
            AttachClick(_instSalvoResetBtn, () =>
            {
                if (!_hasSelWeapon) return;
                var store = GetStore?.Invoke();
                if (store == null) return;
                store.ResetWeaponSalvo(GetSafePresetId(store), _selWeapon.Info);
                _audio?.PlayClickSoft();
                _dirty = true;
            });
            _instSalvoResetTxt = MakeText(_instSalvoResetBtn.transform, "Lbl", "AUTO", 11f, WsoTheme.AmberBright, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_instSalvoResetTxt.rectTransform, 0f, 0f, 0f, 0f);
            _instSalvoResetBtn.SetActive(false);

            // 8-pip visual interval bar (1..8)
            for (int p = 0; p < 8; p++)
            {
                var pip = CreateChamferPill(c1.transform, "Pip" + p, WsoTheme.GunmetalElev, Color.clear, out _);
                WsoTheme.SetRect(pip.GetComponent<RectTransform>(), 12f + p * 25f, 28f, 22f, 16f);
                _instSalvoPips[p] = pip.GetComponent<Image>();
            }

            // Row 1: MIN [-][val][+] + AI hint
            _instSalvoMinLbl = MakeText(c1.transform, "MinLbl", "MIN", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_instSalvoMinLbl.rectTransform, 10f, 52f, 40f, 26f);
            var minDec = CreateHoldRepeatButton(c1.transform, "MinDec", 28f, 26f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => NudgeSalvoRule(true, -1));
            WsoTheme.SetRect(minDec.GetComponent<RectTransform>(), 52f, 52f, 28f, 26f);
            var minDecIc = WsoTheme.CreateImage(minDec.transform, "Ic", WsoProceduralSprites.IconMinus, WsoTheme.TextPrimary);
            minDecIc.preserveAspect = true;
            minDecIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            minDecIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            minDecIc.rectTransform.sizeDelta = new Vector2(12f, 12f);
            _instSalvoMinDecBtn = minDec;
            _instSalvoMinDecIc = minDecIc;

            _instSalvoMinVal = MakeText(c1.transform, "MinVal", "1", 13f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_instSalvoMinVal.rectTransform, 82f, 52f, 34f, 26f);

            var minInc = CreateHoldRepeatButton(c1.transform, "MinInc", 28f, 26f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => NudgeSalvoRule(true, 1));
            WsoTheme.SetRect(minInc.GetComponent<RectTransform>(), 118f, 52f, 28f, 26f);
            var minIncIc = WsoTheme.CreateImage(minInc.transform, "Ic", WsoProceduralSprites.IconPlus, WsoTheme.TextPrimary);
            minIncIc.preserveAspect = true;
            minIncIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            minIncIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            minIncIc.rectTransform.sizeDelta = new Vector2(12f, 12f);
            _instSalvoMinIncBtn = minInc;
            _instSalvoMinIncIc = minIncIc;

            _instSalvoMinHint = MakeText(c1.transform, "MinHint", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            WsoTheme.SetRect(_instSalvoMinHint.rectTransform, 150f, 52f, 64f, 26f);

            // Row 2: MAX [-][val][+] + mode hint
            _instSalvoMaxLbl = MakeText(c1.transform, "MaxLbl", "MAX", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_instSalvoMaxLbl.rectTransform, 10f, 84f, 40f, 26f);
            var maxDec = CreateHoldRepeatButton(c1.transform, "MaxDec", 28f, 26f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => NudgeSalvoRule(false, -1));
            WsoTheme.SetRect(maxDec.GetComponent<RectTransform>(), 52f, 84f, 28f, 26f);
            var maxDecIc = WsoTheme.CreateImage(maxDec.transform, "Ic", WsoProceduralSprites.IconMinus, WsoTheme.TextPrimary);
            maxDecIc.preserveAspect = true;
            maxDecIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            maxDecIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            maxDecIc.rectTransform.sizeDelta = new Vector2(12f, 12f);
            _instSalvoMaxDecBtn = maxDec;
            _instSalvoMaxDecIc = maxDecIc;

            _instSalvoMaxVal = MakeText(c1.transform, "MaxVal", "6", 13f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_instSalvoMaxVal.rectTransform, 82f, 84f, 34f, 26f);

            var maxInc = CreateHoldRepeatButton(c1.transform, "MaxInc", 28f, 26f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => NudgeSalvoRule(false, 1));
            WsoTheme.SetRect(maxInc.GetComponent<RectTransform>(), 118f, 84f, 28f, 26f);
            var maxIncIc = WsoTheme.CreateImage(maxInc.transform, "Ic", WsoProceduralSprites.IconPlus, WsoTheme.TextPrimary);
            maxIncIc.preserveAspect = true;
            maxIncIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            maxIncIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            maxIncIc.rectTransform.sizeDelta = new Vector2(12f, 12f);
            _instSalvoMaxIncBtn = maxInc;
            _instSalvoMaxIncIc = maxIncIc;

            _instSalvoMaxHint = MakeText(c1.transform, "MaxHint", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            WsoTheme.SetRect(_instSalvoMaxHint.rectTransform, 150f, 84f, 64f, 26f);

            // Card 2: Fire Arc (146x122)
            var c2 = CreateChamferCard(_instStage.transform, "CardArc", WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(c2.GetComponent<RectTransform>(), 250f, 10f, 146f, 122f);
            _instArcHdr = MakeText(c2.transform, "Hdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_instArcHdr.rectTransform, 4f, 8f, 138f, 18f);

            var arcBg = WsoTheme.CreateImage(c2.transform, "ArcBg", WsoProceduralSprites.Circle, WsoTheme.GunmetalElev);
            WsoTheme.SetRect(arcBg.rectTransform, 46f, 28f, 54f, 54f);
            _instArcWedge = WsoTheme.CreateImage(arcBg.transform, "Wedge", WsoProceduralSprites.Circle, WsoTheme.Phosphor);
            _instArcWedge.type = Image.Type.Filled;
            _instArcWedge.fillMethod = Image.FillMethod.Radial360;
            _instArcWedge.fillOrigin = (int)Image.Origin360.Top;
            _instArcWedge.fillClockwise = true;
            StretchFill(_instArcWedge.rectTransform, 2f, 2f, -2f, -2f);
            var bsLine = CreateSolidPanel(arcBg.transform, "BS", WsoTheme.TextPrimary);
            WsoTheme.SetRect(bsLine.GetComponent<RectTransform>(), 26f, 0f, 2f, 27f);

            _instArcVal = MakeText(c2.transform, "Val", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_instArcVal.rectTransform, 4f, 82f, 138f, 18f);
            _instArcSub = MakeText(c2.transform, "Sub", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            WsoTheme.SetRect(_instArcSub.rectTransform, 4f, 101f, 138f, 17f);

            // Card 3: Combat Record (146x122)
            var c3 = CreateChamferCard(_instStage.transform, "CardRec", WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(c3.GetComponent<RectTransform>(), 406f, 10f, 146f, 122f);
            _instRecHdr = MakeText(c3.transform, "Hdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_instRecHdr.rectTransform, 4f, 8f, 138f, 18f);

            _instRecRingGroup = new GameObject("RingGroup", typeof(RectTransform));
            _instRecRingGroup.transform.SetParent(c3.transform, false);
            StretchFill(_instRecRingGroup.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
            var rBg = WsoTheme.CreateImage(_instRecRingGroup.transform, "RingBg", WsoProceduralSprites.GaugeDonut, WsoTheme.GunmetalElev);
            WsoTheme.SetRect(rBg.rectTransform, 46f, 28f, 54f, 54f);
            _instRecRingFill = WsoTheme.CreateImage(rBg.transform, "RingFill", WsoProceduralSprites.GaugeDonut, WsoTheme.Phosphor);
            _instRecRingFill.type = Image.Type.Filled;
            _instRecRingFill.fillMethod = Image.FillMethod.Radial360;
            _instRecRingFill.fillOrigin = (int)Image.Origin360.Top;
            _instRecRingFill.fillClockwise = true;
            StretchFill(_instRecRingFill.rectTransform, 0f, 0f, 0f, 0f);
            _instRecPct = MakeText(rBg.transform, "Pct", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_instRecPct.rectTransform, 0f, 0f, 0f, 0f);
            _instRecSub = MakeText(_instRecRingGroup.transform, "Sub", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Normal);
            WsoTheme.SetRect(_instRecSub.rectTransform, 4f, 90f, 138f, 22f);

            _instRecEmptyTxt = MakeText(c3.transform, "Empty", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            _instRecEmptyTxt.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_instRecEmptyTxt.rectTransform, 10f, 38f, 126f, 64f);

            // Right Action: TARGET ORDER >
            _instOrderStatusTxt = MakeText(_instStage.transform, "OrdStatus", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_instOrderStatusTxt.rectTransform, 562f, 26f, 148f, 22f);

            var goBtn = CreateChamferCard(_instStage.transform, "BtnTargetOrder", WsoTheme.GunmetalElev, WsoTheme.Phosphor, out _, out _);
            WsoTheme.SetRect(goBtn.GetComponent<RectTransform>(), 562f, 54f, 148f, 48f);
            AttachClick(goBtn, () =>
            {
                if (_hasSelWeapon) _doctrineWeaponKey = _selWeapon.Key;
                SetActiveTab(1);
            });
            _instOrderBtnTxt = MakeText(goBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_instOrderBtnTxt.rectTransform, 6f, 0f, -6f, 0f);
        }

        private void NudgeSalvoRule(bool isMin, int delta)
        {
            if (!_hasSelWeapon) return;
            var store = GetStore?.Invoke();
            if (store == null) return;
            string preset = GetSafePresetId(store);
            int floorMin = WsoDoctrineStore.GetDefaultMinSalvo(_selWeapon.Info);
            store.GetWeaponSalvo(preset, _selWeapon.Info, out int minS, out int maxS, out _);
            if (isMin)
            {
                minS = Mathf.Clamp(minS + delta, floorMin, WsoDoctrineStore.SalvoHardCap);
                if (maxS < minS) maxS = minS;
            }
            else
            {
                maxS = Mathf.Clamp(maxS + delta, minS, WsoDoctrineStore.SalvoHardCap);
            }
            store.SetWeaponSalvo(preset, _selWeapon.Info, minS, maxS, true);
            _audio?.PlayClickSoft();
            _dirty = true;
        }

        private static void SetSalvoStepperState(GameObject btnGo, Image icon, bool enabled)
        {
            if (btnGo != null)
            {
                var btn = btnGo.GetComponent<Button>();
                if (btn != null) btn.interactable = enabled;
            }
            if (icon != null) icon.color = enabled ? WsoTheme.TextPrimary : WsoTheme.TextMuted;
        }

        // =====================================================================
        // Tab 0 Refresh (in-place tile & stage updates)
        // =====================================================================
        private void RefreshTab0Ordnance(bool ru, Aircraft ac, WsoDoctrineStore store)
        {
            string activePreset = GetSafePresetId(store);
            RefreshPresetBar(ru, store, activePreset);

            bool plain = IsPlain();
            string[] fLbls = ru
                ? (plain ? new[] { "ВСЕ", "СЕЙЧАС", "ЗЕМЛЯ", "БОМБЫ", "АВИА" } : new[] { "ВСЕ", "СЕЙЧАС", "В-З", "БОМБЫ", "В-В" })
                : (plain ? new[] { "ALL", "NOW", "GND", "BOMB", "AIR" } : new[] { "ALL", "NOW", "AGM", "BOMB", "AAM" });
            for (int i = 0; i < 5; i++)
            {
                bool act = _wpnFilter == OrdnanceChipCodes[i];
                _filterTxts[i].text = fLbls[i];
                _filterTxts[i].color = act ? WsoTheme.Phosphor : WsoTheme.TextSub;
                _filterBgs[i].color = act ? WsoTheme.GunmetalElev : WsoTheme.GunmetalCard;
                _filterBorders[i].color = act ? WsoTheme.Phosphor : WsoTheme.FrameMuted;
            }

            _allWeapons = CollectWeapons(ac);
            _filteredWeapons.Clear();
            for (int i = 0; i < _allWeapons.Count; i++)
            {
                var we = _allWeapons[i];
                bool keep;
                if (_wpnFilter == 0) keep = true;
                else if (_wpnFilter == 4) keep = IsWeaponReadyNow(ac, store, activePreset, we);
                else keep = we.Category == _wpnFilter;
                if (keep) _filteredWeapons.Add(we);
            }

            // Rebuild weapon rack tiles ONLY when weapon list or filter actually changes
            string wpnSig = BuildWeaponSig(_filteredWeapons);
            if (wpnSig != _lastWeaponSig || _wpnFilter != _lastFilterSig)
            {
                _lastWeaponSig = wpnSig;
                _lastFilterSig = _wpnFilter;
                RebuildWeaponRackTiles();
            }

            int selIdx = -1;
            for (int i = 0; i < _filteredWeapons.Count; i++)
            {
                if (string.Equals(_filteredWeapons[i].Key, _selectedWeaponKey, StringComparison.OrdinalIgnoreCase))
                {
                    selIdx = i;
                    break;
                }
            }
            if (selIdx < 0 && _filteredWeapons.Count > 0)
            {
                selIdx = 0;
                _selectedWeaponKey = _filteredWeapons[0].Key;
            }

            _hasSelWeapon = selIdx >= 0;
            if (_hasSelWeapon) _selWeapon = _filteredWeapons[selIdx];

            _rackEmptyTxt.text = _wpnFilter == 4
                ? (ru ? "Сейчас стрелять нечем" : "Nothing ready now")
                : (ru ? "Нет оружия" : "No weapons");
            _rackEmptyTxt.gameObject.SetActive(_filteredWeapons.Count == 0);

            string kmU = ru ? "км" : "km";
            for (int i = 0; i < _tileViews.Count; i++)
                UpdateWeaponTileInPlace(_tileViews[i], store, activePreset, kmU, ru);

            _heroStage.SetActive(_hasSelWeapon);
            _rulerStage.SetActive(_hasSelWeapon);
            _instStage.SetActive(_hasSelWeapon);
            if (!_hasSelWeapon) return;

            RefreshHeroStage(ru, store, activePreset, kmU);
            RefreshRulerStage(ru, store, activePreset, kmU);
            RefreshInstrumentsStage(ru, store);
        }

        // "СЕЙЧАС / NOW" rack section: the weapon is allowed by the active preset and has live ammo
        // on a station of the current aircraft.
        private static bool IsWeaponReadyNow(Aircraft ac, WsoDoctrineStore store, string preset, WeaponEntry w)
        {
            if (ac == null || store == null || w.Info == null || ac.weaponStations == null) return false;
            if (!store.IsWeaponAllowed(preset, w.Info)) return false;
            for (int i = 0; i < ac.weaponStations.Count; i++)
            {
                var sws = ac.weaponStations[i];
                if (sws == null || sws.WeaponInfo != w.Info) continue;
                sws.AccountAmmo();
                if (sws.Ammo > 0) return true;
            }
            return false;
        }

        private void RefreshPresetBar(bool ru, WsoDoctrineStore store, string activePreset)
        {
            var allPresets = store.GetAllPresetIds();

            // Element-wise signature comparison: same dirty check, zero string.Join allocation.
            bool plain = IsPlain();
            bool sameSig = _lastPresetSigRu == ru &&
                           _lastPresetSigPlain == plain &&
                           string.Equals(_lastPresetSigActive, activePreset, StringComparison.Ordinal) &&
                           _lastPresetSigList.Count == allPresets.Count;
            if (sameSig)
            {
                for (int i = 0; i < allPresets.Count; i++)
                {
                    if (!string.Equals(_lastPresetSigList[i], allPresets[i], StringComparison.Ordinal))
                    {
                        sameSig = false;
                        break;
                    }
                }
            }
            if (sameSig) return;

            _lastPresetSigRu = ru;
            _lastPresetSigPlain = plain;
            _lastPresetSigActive = activePreset;
            _lastPresetSigList.Clear();
            _lastPresetSigList.AddRange(allPresets);

            for (int i = _presetBarRt.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_presetBarRt.GetChild(i).gameObject);

            // Built-in presets already live on the top physical bezel; show active badge + custom presets only.
            bool isCustom = !WsoDoctrineStore.IsBuiltInPreset(activePreset);
            string activeLbl = WsoTheme.SanitizeAscii(PresetShortLabel(activePreset, ru));
            var activePill = CreateChamferCard(_presetBarRt, "ActivePresetBadge", WsoTheme.GunmetalElev, WsoTheme.Phosphor, out _, out _);
            float badgeW = Mathf.Clamp((plain ? 70f : 86f) + activeLbl.Length * 9.5f, 136f, 240f);
            WsoTheme.SetRect(activePill.GetComponent<RectTransform>(), 0f, 2f, badgeW, 34f);
            string prefix = ru ? (plain ? "РЕЖИМ: " : "ПРЕСЕТ: ") : (plain ? "MODE: " : "PRESET: ");
            var activeTxt = MakeText(activePill.transform, "Lbl", prefix + activeLbl.ToUpperInvariant(), 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(activeTxt.rectTransform, 6f, 0f, -6f, 0f);

            float maxRight = ContentW - (isCustom ? 168f : 100f);
            float px = badgeW + 10f;
            float availW = Mathf.Max(0f, maxRight - px);

            var customIds = new List<string>(allPresets.Count);
            for (int i = 0; i < allPresets.Count; i++)
                if (!WsoDoctrineStore.IsBuiltInPreset(allPresets[i]))
                    customIds.Add(allPresets[i]);

            if (customIds.Count == 0)
            {
                var hint = MakeText(_presetBarRt, "CustomHint",
                    ru ? "Свои профили: создай справа" : "Switch base modes on the top bezel  -  create custom profiles right",
                    11f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                WsoTheme.SetRect(hint.rectTransform, px + 4f, 0f, availW, 36f);
            }
            else
            {
                float usedW = 0f;
                for (int i = 0; i < customIds.Count; i++)
                {
                    string pid = customIds[i];
                    bool act = string.Equals(pid, activePreset, StringComparison.OrdinalIgnoreCase);
                    string txt = WsoTheme.SanitizeAscii(PresetShortLabel(pid, ru));
                    float pw = Mathf.Clamp(txt.Length * 9.5f + 30f, 84f, 150f);
                    if (usedW + pw > availW) break;

                    var btn = CreateChamferCard(_presetBarRt, "Preset_" + i,
                        act ? WsoTheme.GunmetalElev : WsoTheme.GunmetalCard,
                        act ? WsoTheme.Phosphor : WsoTheme.FrameMuted,
                        out _, out _);
                    WsoTheme.SetRect(btn.GetComponent<RectTransform>(), px, 2f, pw, 34f);
                    AttachClick(btn, () =>
                    {
                        SetActivePreset?.Invoke(pid);
                        _audio?.PlayClickSoft();
                        _dirty = true;
                    });
                    var t = MakeText(btn.transform, "Lbl", txt, 12f, act ? WsoTheme.Phosphor : WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
                    StretchFill(t.rectTransform, 4f, 0f, -4f, 0f);
                    px += pw + 8f;
                    usedW += pw + 8f;
                }
            }

            if (isCustom)
            {
                string delId = activePreset;
                var delBtn = CreateChamferCard(_presetBarRt, "BtnDelPreset", WsoTheme.CrimsonWash, WsoTheme.ThreatCrimson, out _, out _);
                SetTopRight(delBtn.GetComponent<RectTransform>(), 96f, 2f, 62f, 34f);
                AttachClick(delBtn, () =>
                {
                    Action doDel = () =>
                    {
                        store.DeleteCustomPreset(delId);
                        SetActivePreset?.Invoke("Custom");
                        _dirty = true;
                    };
                    if (_overlays != null)
                        _overlays.ShowConfirm(
                            ru ? "УДАЛИТЬ ПРЕСЕТ?" : "DELETE PRESET?",
                            ru ? $"Удалить пользовательский пресет «{delId}»?" : $"Delete custom preset \"{delId}\"?",
                            ru ? "УДАЛИТЬ" : "DELETE", ru ? "ОТМЕНА" : "CANCEL", WsoTheme.ThreatCrimson, doDel);
                    else doDel();
                });
                var delT = MakeText(delBtn.transform, "Lbl", ru ? "УДЛ" : "DEL", 12f, WsoTheme.CrimsonBright, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(delT.rectTransform, 2f, 0f, -2f, 0f);
            }

            var newBtn = CreateChamferCard(_presetBarRt, "BtnNewPreset", WsoTheme.PhosphorWash, WsoTheme.Phosphor, out _, out _);
            SetTopRight(newBtn.GetComponent<RectTransform>(), 0f, 2f, 88f, 34f);
            AttachClick(newBtn, () =>
            {
                string nid = store.CreateCustomPreset(activePreset);
                SetActivePreset?.Invoke(nid);
                _audio?.PlayClickSoft();
                _dirty = true;
            });
            var newT = MakeText(newBtn.transform, "Lbl", ru ? "+ НОВ" : "+ NEW", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(newT.rectTransform, 2f, 0f, -2f, 0f);
        }

        private void RebuildWeaponRackTiles()
        {
            for (int i = _rackContentRt.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_rackContentRt.GetChild(i).gameObject);
            _tileViews.Clear();

            for (int i = 0; i < _filteredWeapons.Count; i++)
            {
                var w = _filteredWeapons[i];
                var tile = CreateChamferCard(_rackContentRt, "Tile_" + i, WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out Image bg, out Image bd);
                string capKey = w.Key;
                AttachClick(tile, () =>
                {
                    if (!string.Equals(_selectedWeaponKey, capKey, StringComparison.OrdinalIgnoreCase))
                        TriggerGlitchPulse();
                    _selectedWeaponKey = capKey;
                    _audio?.PlayClickSoft();
                    _dirty = true;
                });

                var tagPill = CreateChamferPill(tile.transform, "TagPill", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out Image tagBd);
                WsoTheme.SetRect(tagPill.GetComponent<RectTransform>(), 8f, 6f, 48f, 18f);
                var tagTxt = MakeText(tagPill.transform, "Tag", "AGM", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(tagTxt.rectTransform, 1f, 0f, -1f, 0f);

                var cDot = WsoTheme.CreateImage(tile.transform, "CustomDot", WsoProceduralSprites.Circle, WsoTheme.CombatAmber);
                SetTopRight(cDot.rectTransform, 64f, 10f, 7f, 7f);

                var led = WsoTheme.CreateImage(tile.transform, "Led", WsoProceduralSprites.Circle, WsoTheme.Phosphor);
                SetTopRight(led.rectTransform, 51f, 10f, 8f, 8f);

                var onTxt = MakeText(tile.transform, "OnTxt", "ON", 12f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
                SetTopRight(onTxt.rectTransform, 6f, 5f, 42f, 18f);

                Sprite clean = GetCleanWeaponSprite(w.Info.weaponIcon);
                var sil = WsoTheme.CreateImage(tile.transform, "Sil", clean, Color.white);
                sil.preserveAspect = true;
                WsoTheme.SetRect(sil.rectTransform, 10f, 22f, 176f, 52f);
                sil.enabled = w.Info.weaponIcon != null;

                var nameTxt = MakeText(tile.transform, "Name", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(nameTxt.rectTransform, 8f, 71f, 180f, 18f);

                var rangeTxt = MakeText(tile.transform, "Rng", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                WsoTheme.SetRect(rangeTxt.rectTransform, 8f, 89f, 180f, 16f);

                var mTrack = CreateSolidPanel(tile.transform, "MiniTrack", WsoTheme.CarbonVoid);
                var mtRt = mTrack.GetComponent<RectTransform>();
                mtRt.anchorMin = new Vector2(0f, 0f);
                mtRt.anchorMax = new Vector2(1f, 0f);
                mtRt.pivot = new Vector2(0.5f, 0f);
                mtRt.offsetMin = new Vector2(4f, 0f);
                mtRt.offsetMax = new Vector2(-4f, 4f);

                var mFill = CreateSolidPanel(mTrack.transform, "MiniFill", WsoTheme.Phosphor);
                var mfRt = mFill.GetComponent<RectTransform>();
                mfRt.anchorMin = Vector2.zero;
                mfRt.anchorMax = Vector2.one;
                mfRt.offsetMin = Vector2.zero;
                mfRt.offsetMax = Vector2.zero;

                _tileViews.Add(new WeaponTileView
                {
                    Key = w.Key,
                    Info = w.Info,
                    OnBoard = w.OnBoard,
                    Root = tile,
                    Bg = bg,
                    Border = bd,
                    TagBorder = tagBd,
                    TagTxt = tagTxt,
                    CustomDot = cDot,
                    Led = led,
                    OnTxt = onTxt,
                    Sil = sil,
                    NameTxt = nameTxt,
                    RangeTxt = rangeTxt,
                    MiniFillRt = mfRt,
                    MiniFillImg = mFill.GetComponent<Image>()
                });
            }
        }

        private void UpdateWeaponTileInPlace(WeaponTileView tv, WsoDoctrineStore store, string activePreset, string kmU, bool ru)
        {
            bool isSel = string.Equals(tv.Key, _selectedWeaponKey, StringComparison.OrdinalIgnoreCase);
            bool allowed = store.IsWeaponAllowed(activePreset, tv.Info);
            store.GetWeaponRangeKm(activePreset, tv.Info, out float mn, out float mx, out float sMin, out float sCap, out bool isCust);

            string tag = ShortRoleTag(tv.Info);
            bool isNuke = tv.Info != null && tv.Info.nuclear;
            bool isAamTag = WsoFireControl.IsAam(tv.Info);
            bool isArmTag = tv.Info != null && tv.Info.effectiveness.antiRadar > 0.5f;
            Color roleCol = isNuke ? WsoTheme.ThreatCrimson
                : (isArmTag ? WsoTheme.EwViolet
                : (isAamTag ? WsoTheme.TacticalBlue : WsoTheme.CombatAmber));
            Color roleTxtCol = isNuke ? WsoTheme.CrimsonBright
                : (isArmTag ? WsoTheme.VioletBright
                : (isAamTag ? WsoTheme.BlueBright : WsoTheme.AmberBright));

            tv.Bg.color = isSel ? Color.Lerp(WsoTheme.GunmetalCard, WsoTheme.Phosphor, 0.10f) : (allowed ? WsoTheme.GunmetalCard : WsoTheme.CarbonVoid);
            tv.Border.color = isSel ? WsoTheme.Phosphor : WsoTheme.FrameMuted;
            tv.TagTxt.text = tag;
            tv.TagTxt.color = allowed ? roleTxtCol : WsoTheme.TextMuted;
            tv.TagBorder.color = allowed ? new Color(roleCol.r, roleCol.g, roleCol.b, 0.58f) : WsoTheme.FrameMuted;

            tv.CustomDot.enabled = isCust;
            tv.Led.color = allowed ? WsoTheme.Phosphor : WsoTheme.TextMuted;
            tv.OnTxt.text = allowed ? (ru ? "ВКЛ" : "ON") : (ru ? "ВЫКЛ" : "OFF");
            tv.OnTxt.color = allowed ? WsoTheme.Phosphor : WsoTheme.TextMuted;

            if (tv.Sil != null && tv.Sil.enabled)
                tv.Sil.color = allowed
                    ? (isSel ? WsoTheme.TextPrimary : new Color(WsoTheme.TextPrimary.r, WsoTheme.TextPrimary.g, WsoTheme.TextPrimary.b, 0.94f))
                    : new Color(WsoTheme.TextMuted.r, WsoTheme.TextMuted.g, WsoTheme.TextMuted.b, 0.55f);

            string rawName = string.IsNullOrEmpty(tv.Info.shortName) ? tv.Info.weaponName : tv.Info.shortName;
            string cleanName = WsoTheme.SanitizeAscii(rawName);
            tv.NameTxt.text = tv.OnBoard ? "* " + cleanName : cleanName;
            tv.NameTxt.color = allowed ? WsoTheme.TextPrimary : WsoTheme.TextMuted;

            tv.RangeTxt.text = $"{WsoTheme.FmtKm(mn)} - {WsoTheme.FmtKm(mx)} {kmU}";
            tv.RangeTxt.color = isCust ? WsoTheme.CombatAmber : (allowed ? WsoTheme.TextSub : WsoTheme.TextMuted);

            float denom = Mathf.Max(0.1f, sCap - sMin);
            tv.MiniFillRt.anchorMin = new Vector2(Mathf.Clamp01((mn - sMin) / denom), 0f);
            tv.MiniFillRt.anchorMax = new Vector2(Mathf.Clamp01((mx - sMin) / denom), 1f);
            tv.MiniFillImg.color = !allowed ? WsoTheme.TextMuted : (isCust ? WsoTheme.CombatAmber : WsoTheme.Phosphor);
        }

        private void RefreshHeroStage(bool ru, WsoDoctrineStore store, string activePreset, string kmU)
        {
            var info = _selWeapon.Info;
            bool allowed = store.IsWeaponAllowed(activePreset, info);
            store.GetWeaponRangeKm(activePreset, info, out _, out _, out float sMin, out float sCap, out _);
            WsoDoctrineStore.GetWeaponBadge(info, out _, out _, out string roleRu, out string roleEn);

            _heroSil.enabled = info.weaponIcon != null;
            _heroSil.sprite = GetCleanWeaponSprite(info.weaponIcon);
            _heroSil.color = allowed ? WsoTheme.TextPrimary : new Color(WsoTheme.TextMuted.r, WsoTheme.TextMuted.g, WsoTheme.TextMuted.b, 0.65f);

            string fullName = string.IsNullOrEmpty(info.weaponName) ? info.shortName : info.weaponName;
            _heroTitleTxt.text = WsoTheme.SanitizeAscii(fullName);
            _heroRoleTxt.text = WsoTheme.SanitizeAscii(ru ? roleRu : roleEn);

            string costStr = info.costPerRound > 0.01f
                ? "$" + info.costPerRound.ToString("0.0", CultureInfo.InvariantCulture) + "M"
                : (ru ? "БЕСПЛ" : "FREE");
            string pwr = WsoTheme.PowerTierLabel(info.pK, ru);
            _heroSpecsTxt.text = ru
                ? $"Дальн: {WsoTheme.FmtKm(sMin)}-{WsoTheme.FmtKm(sCap)} {kmU}  |  {costStr}  |  Мощн: {pwr}"
                : $"Range: {WsoTheme.FmtKm(sMin)}-{WsoTheme.FmtKm(sCap)} {kmU}  |  {costStr}  |  Power: {pwr}";
            _heroSpecsTxt.color = WsoTheme.BlueBright;

            string rawDesc = !string.IsNullOrEmpty(info.description) ? info.description : _selWeapon.MountDesc;
            string cleanDesc = WsoTheme.SanitizeAscii((rawDesc ?? "").Replace("\r", " ").Replace("\n", " ").Trim());
            bool descChanged = !string.Equals(_heroDescTxt.text, cleanDesc, StringComparison.Ordinal);
            _heroDescTxt.text = cleanDesc;
            if (_heroDescScroll != null && descChanged)
            {
                // Rebuild + scroll reset only when the text really changed: doing it on every
                // RefreshAll threw away the user's scroll position.
                if (_heroDescScroll.viewport != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_heroDescScroll.viewport);
                if (_heroDescScroll.content != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_heroDescScroll.content);
                _heroDescScroll.verticalNormalizedPosition = 1f;
            }

            _heroAutoBg.color = allowed ? WsoTheme.PhosphorWash : WsoTheme.CarbonVoid;
            _heroAutoBorder.color = allowed ? WsoTheme.Phosphor : WsoTheme.FrameMuted;
            _heroAutoLed.color = allowed ? WsoTheme.Phosphor : WsoTheme.TextMuted;
            _heroAutoTxt.color = allowed ? WsoTheme.Phosphor : WsoTheme.TextMuted;
            _heroAutoTxt.text = allowed
                ? (ru ? "АВТО: ВКЛ" : "AUTO-FIRE: ON")
                : (ru ? "АВТО: ВЫКЛ" : "AUTO-FIRE: OFF");
        }

        private void RefreshRulerStage(bool ru, WsoDoctrineStore store, string activePreset, string kmU)
        {
            var info = _selWeapon.Info;
            store.GetWeaponRangeKm(activePreset, info, out float mn, out float mx, out float sMin, out float cap, out bool isCust);

            _rulerTitleTxt.text = ru
                ? (IsPlain() ? "ДИСТАНЦИЯ ОГНЯ" : "ДИАПАЗОН АВТОПУСКА")
                : (IsPlain() ? "FIRE RANGE" : "AUTO-FIRE RANGE");
            _rulerYouTxt.text = ru ? "ТЫ" : "YOU";
            _minLblTxt.text = ru ? "МИН" : "MIN";
            _maxLblTxt.text = ru ? "МАКС" : "MAX";

            float span = Mathf.Max(0.1f, cap - sMin);
            float minGap = Mathf.Min(0.3f, span * 0.25f);

            _suppressSlider = true;
            _minSlider.minValue = sMin;
            _minSlider.maxValue = Mathf.Max(sMin + 0.05f, cap - minGap);
            _minSlider.value = Mathf.Clamp(mn, _minSlider.minValue, _minSlider.maxValue);
            _maxSlider.minValue = Mathf.Min(cap - 0.05f, sMin + minGap);
            _maxSlider.maxValue = cap;
            _maxSlider.value = Mathf.Clamp(mx, _maxSlider.minValue, _maxSlider.maxValue);
            _suppressSlider = false;

            SyncRulerVisualsInPlace(ru, mn, mx, sMin, cap, isCust, kmU);

            string[] pLabels = ru
                ? new[] { "БЛИЖНИЙ", "СТАНДАРТ", "ИЗДАЛЕКА", "СБРОС" }
                : new[] { "CLOSE", "STANDARD", "STANDOFF", "RESET" };
            for (int i = 0; i < 4; i++)
            {
                _rangePresetTxts[i].text = pLabels[i];
                bool resetHot = i == 3 && isCust;
                _rangePresetTxts[i].color = resetHot ? WsoTheme.CombatAmber : WsoTheme.TextPrimary;
                _rangePresetBorders[i].color = resetHot ? WsoTheme.CombatAmber : WsoTheme.FrameMuted;
            }
        }

        private void SyncRulerVisualsInPlace(bool ru, float mn, float mx, float sMin, float cap, bool isCust, string kmU)
        {
            _rulerBadgeTxt.text = isCust ? (ru ? "СВОЙ" : "CUSTOM") : (ru ? "АВТО" : "DEFAULT");
            _rulerBadgeTxt.color = isCust ? WsoTheme.CombatAmber : WsoTheme.TextMuted;
            _rulerBadgeBorder.color = isCust ? WsoTheme.CombatAmber : WsoTheme.FrameMuted;

            float trackW = _diagTrackRt.rect.width > 10f ? _diagTrackRt.rect.width : 628f;
            float maxSafe = Mathf.Max(0.1f, cap);
            float nMin = Mathf.Clamp01(mn / maxSafe);
            float nMax = Mathf.Clamp01(mx / maxSafe);

            _diagHazardRt.anchorMin = new Vector2(0f, 0f);
            _diagHazardRt.anchorMax = new Vector2(nMin, 1f);
            _diagHazardRt.offsetMin = Vector2.zero;
            _diagHazardRt.offsetMax = Vector2.zero;
            _diagHazardTxt.text = (nMin * trackW >= 72f) ? (ru ? "БЛИЗКО" : "TOO CLOSE") : "";

            _diagActiveRt.anchorMin = new Vector2(nMin, 0f);
            _diagActiveRt.anchorMax = new Vector2(Mathf.Max(nMin + 0.02f, nMax), 1f);
            _diagActiveRt.offsetMin = new Vector2(0f, 2f);
            _diagActiveRt.offsetMax = new Vector2(0f, -2f);
            Color barCol = isCust ? WsoTheme.CombatAmber : WsoTheme.Phosphor;
            _diagActiveImg.color = barCol;
            _diagActiveTxt.text = ((nMax - nMin) * trackW >= 78f) ? $"{WsoTheme.FmtKm(mn)} - {WsoTheme.FmtKm(mx)} {kmU}" : "";

            _diagMaxLabelTxt.text = ((1f - nMax) * trackW >= 88f) ? $"{(ru ? "МАКС" : "MAX")} {WsoTheme.FmtKm(cap)} {kmU}" : "";
            _diagTick0.text = "0";
            _diagTickMid.text = $"{WsoTheme.FmtKm(cap * 0.5f)} {kmU}";
            _diagTickMax.text = $"{WsoTheme.FmtKm(cap)} {kmU}";

            _minFillImg.color = barCol;
            _maxFillImg.color = barCol;
            _minValTxt.text = $"{WsoTheme.FmtKm(mn)} {kmU}";
            _maxValTxt.text = $"{WsoTheme.FmtKm(mx)} {kmU}";
            _minValTxt.color = barCol;
            _maxValTxt.color = barCol;
        }

        private void OnSliderDragged(bool isMin, float value)
        {
            if (_suppressSlider || !_hasSelWeapon) return;
            var store = GetStore?.Invoke();
            if (store == null) return;
            string preset = GetSafePresetId(store);
            var info = _selWeapon.Info;
            store.GetWeaponRangeKm(preset, info, out float mn, out float mx, out float sMin, out float cap, out _);
            float gap = Mathf.Min(0.3f, Mathf.Max(0.1f, cap - sMin) * 0.25f);

            float v = Mathf.Round(value * 10f) / 10f;
            if (isMin)
            {
                mn = Mathf.Clamp(v, sMin, cap - gap);
                if (mn > mx - gap)
                {
                    mx = Mathf.Clamp(Mathf.Round((mn + gap) * 10f) / 10f, sMin + gap, cap);
                    _suppressSlider = true;
                    _maxSlider.value = mx;
                    _suppressSlider = false;
                }
            }
            else
            {
                mx = Mathf.Clamp(v, sMin + gap, cap);
                if (mx < mn + gap)
                {
                    mn = Mathf.Clamp(Mathf.Round((mx - gap) * 10f) / 10f, sMin, cap - gap);
                    _suppressSlider = true;
                    _minSlider.value = mn;
                    _suppressSlider = false;
                }
            }

            store.SetWeaponRangeKm(preset, info, mn, mx, false);
            _rangeSavePending = true;
            _lastSliderTouch = Time.unscaledTime;
            bool ru = IsRu();
            string kmU = ru ? "км" : "km";
            SyncRulerVisualsInPlace(ru, mn, mx, sMin, cap, true, kmU);

            for (int i = 0; i < _tileViews.Count; i++)
            {
                if (string.Equals(_tileViews[i].Key, _selWeapon.Key, StringComparison.OrdinalIgnoreCase))
                {
                    UpdateWeaponTileInPlace(_tileViews[i], store, preset, kmU, ru);
                    break;
                }
            }
        }

        private void NudgeSlider(bool isMin, float dir)
        {
            if (!_hasSelWeapon) return;
            var store = GetStore?.Invoke();
            if (store == null) return;
            string preset = GetSafePresetId(store);
            store.GetWeaponRangeKm(preset, _selWeapon.Info, out _, out _, out _, out float cap, out _);
            float step = cap >= 80f ? 4f : (cap >= 25f ? 1f : 0.4f);
            if (isMin) _minSlider.value = Mathf.Clamp(_minSlider.value + dir * step, _minSlider.minValue, _minSlider.maxValue);
            else _maxSlider.value = Mathf.Clamp(_maxSlider.value + dir * step, _maxSlider.minValue, _maxSlider.maxValue);
            _audio?.PlayClickSoft();
        }

        private void ApplyQuickRangePreset(int idx)
        {
            if (!_hasSelWeapon) return;
            var store = GetStore?.Invoke();
            if (store == null) return;
            string preset = GetSafePresetId(store);
            var info = _selWeapon.Info;
            store.GetWeaponRangeKm(preset, info, out _, out _, out float sMin, out float cap, out _);
            float gap = Mathf.Min(0.3f, Mathf.Max(0.1f, cap - sMin) * 0.25f);

            if (idx == 0) // CLOSE
                store.SetWeaponRangeKm(preset, info, sMin, Mathf.Clamp(cap * 0.35f, sMin + gap, cap), true);
            else if (idx == 1) // STANDARD
                store.SetWeaponRangeKm(preset, info, Mathf.Clamp(Mathf.Max(sMin, 1.0f), sMin, cap - gap), Mathf.Clamp(cap * 0.65f, sMin + gap, cap), true);
            else if (idx == 2) // STANDOFF
                store.SetWeaponRangeKm(preset, info, Mathf.Clamp(Mathf.Max(sMin, cap * 0.15f), sMin, cap - gap), cap, true);
            else // RESET (confirmed)
            {
                bool ru = IsRu();
                Action doReset = () =>
                {
                    store.ResetWeaponRange(preset, info);
                    _dirty = true;
                };
                if (_overlays != null)
                {
                    _overlays.ShowConfirm(
                        ru ? "СБРОСИТЬ ДАЛЬНОСТЬ?" : "RESET RANGE?",
                        ru ? $"Вернуть дистанцию авто-огня для {info.weaponName} к значению по умолчанию?" : $"Restore default auto-fire range for {info.weaponName}?",
                        ru ? "СБРОСИТЬ" : "RESET", ru ? "ОТМЕНА" : "CANCEL", WsoTheme.CombatAmber, doReset);
                    return;
                }
                doReset();
            }

            _audio?.PlayClickSoft();
            _dirty = true;
        }

        private void RefreshInstrumentsStage(bool ru, WsoDoctrineStore store)
        {
            var info = _selWeapon.Info;
            var lrn = GetLearner?.Invoke();
            int learnedSalvo = 0, totalShots = 0, kills = 0;
            float learnedCone = 0f, winRate01 = -1f;
            if (lrn != null)
                lrn.GetWeaponInstruments(_selWeapon.Key, out learnedSalvo, out learnedCone, out winRate01, out totalShots, out kills);

            // Card 1: Per-Weapon Salvo [MIN..MAX] + AI adaptation indicator
            string presetId = GetSafePresetId(store);
            store.GetWeaponSalvo(presetId, info, out int minS, out int maxS, out bool isCustSalvo);
            int floorMin = WsoDoctrineStore.GetDefaultMinSalvo(info);
            bool plain = IsPlain();
            _instSalvoHdr.text = ru
                ? (plain ? $"ВЫСТР: {minS}-{maxS}" : $"ЗАЛП: {minS}-{maxS}")
                : (plain ? $"SHOTS: {minS}-{maxS}" : $"SALVO: {minS}-{maxS}");
            _instSalvoHdr.color = isCustSalvo ? WsoTheme.CombatAmber : WsoTheme.Phosphor;
            if (_instSalvoResetBtn != null) _instSalvoResetBtn.SetActive(isCustSalvo);
            if (_instSalvoResetTxt != null) _instSalvoResetTxt.text = ru ? "СБР" : "AUTO";

            Color bandCol = isCustSalvo ? WsoTheme.CombatAmber : WsoTheme.Phosphor;
            for (int p = 0; p < 8; p++)
            {
                int n = p + 1;
                bool inBand = n >= minS && n <= maxS;
                bool isLearned = learnedSalvo > 0 && n == learnedSalvo;
                if (isLearned)
                    _instSalvoPips[p].color = WsoTheme.TacticalBlue;
                else if (inBand)
                    _instSalvoPips[p].color = bandCol;
                else
                    _instSalvoPips[p].color = WsoTheme.GunmetalElev;
            }

            _instSalvoMinLbl.text = ru ? "МИН" : "MIN";
            _instSalvoMinVal.text = minS.ToString();
            _instSalvoMinVal.color = isCustSalvo ? WsoTheme.AmberBright : WsoTheme.Phosphor;
            bool atFloor = floorMin > 1 && minS <= floorMin;
            if (atFloor)
            {
                _instSalvoMinHint.text = ru ? $"МИН {floorMin}" : $"FLOOR {floorMin}";
                _instSalvoMinHint.color = WsoTheme.TextSub;
            }
            else
            {
                _instSalvoMinHint.text = learnedSalvo > 0
                    ? (ru ? $"ИИ:{learnedSalvo}" : $"AI:{learnedSalvo}")
                    : (ru ? "АВТО" : "AUTO");
                _instSalvoMinHint.color = learnedSalvo > 0 ? WsoTheme.BlueBright : WsoTheme.TextMuted;
            }

            _instSalvoMaxLbl.text = ru ? "МАКС" : "MAX";
            _instSalvoMaxVal.text = maxS.ToString();
            _instSalvoMaxVal.color = isCustSalvo ? WsoTheme.AmberBright : WsoTheme.Phosphor;
            _instSalvoMaxHint.text = minS == maxS
                ? (ru ? "ФИКС" : "LOCK")
                : (ru ? "ДИАП" : "BAND");
            _instSalvoMaxHint.color = minS == maxS ? WsoTheme.CombatAmber : WsoTheme.TextMuted;

            // Grey out steppers that cannot move (e.g. MIN- at the small-weapon floor of 2).
            SetSalvoStepperState(_instSalvoMinDecBtn, _instSalvoMinDecIc, minS > floorMin);
            SetSalvoStepperState(_instSalvoMinIncBtn, _instSalvoMinIncIc, minS < WsoDoctrineStore.SalvoHardCap);
            SetSalvoStepperState(_instSalvoMaxDecBtn, _instSalvoMaxDecIc, maxS > minS);
            SetSalvoStepperState(_instSalvoMaxIncBtn, _instSalvoMaxIncIc, maxS < WsoDoctrineStore.SalvoHardCap);

            // Card 2: Fire Arc
            _instArcHdr.text = ru ? (plain ? "КОНУС НАВ." : "УГОЛ ПУСКА") : (plain ? "AIM CONE" : "FIRE ARC");
            float defCone = info.glideBomb ? 26f : (info.targetRequirements.minAlignment > 0.5f ? info.targetRequirements.minAlignment : (info.boresight ? 20f : 35f));
            float activeCone = learnedCone >= 5f ? learnedCone : defCone;
            bool tightened = learnedCone >= 5f && learnedCone < defCone - 0.1f;
            float spanDeg = Mathf.Clamp(activeCone * 2f, 16f, 160f);
            _instArcWedge.fillAmount = spanDeg / 360f;
            _instArcWedge.rectTransform.localRotation = Quaternion.Euler(0f, 0f, spanDeg * 0.5f);
            _instArcWedge.color = tightened
                ? new Color(WsoTheme.CombatAmber.r, WsoTheme.CombatAmber.g, WsoTheme.CombatAmber.b, 0.85f)
                : new Color(WsoTheme.Phosphor.r, WsoTheme.Phosphor.g, WsoTheme.Phosphor.b, 0.72f);
            _instArcVal.text = $"+/-{activeCone:0}°";
            _instArcVal.color = tightened ? WsoTheme.CombatAmber : WsoTheme.Phosphor;
            _instArcSub.text = ru ? "Макс. угол" : "Max off-nose";

            // Card 3: Combat Record
            _instRecHdr.text = ru ? (plain ? "ТОЧНОСТЬ" : "СТАТИСТИКА") : (plain ? "HIT RATE" : "COMBAT RECORD");
            if (totalShots > 0 && winRate01 >= 0f)
            {
                _instRecRingGroup.SetActive(true);
                _instRecEmptyTxt.gameObject.SetActive(false);
                Color ringCol = winRate01 >= 0.65f ? WsoTheme.Phosphor : (winRate01 >= 0.35f ? WsoTheme.CombatAmber : WsoTheme.ThreatCrimson);
                _instRecRingFill.fillAmount = Mathf.Clamp01(winRate01);
                _instRecRingFill.color = ringCol;
                _instRecPct.text = $"{Mathf.RoundToInt(winRate01 * 100f)}%";
                _instRecPct.color = ringCol == WsoTheme.ThreatCrimson ? WsoTheme.CrimsonBright : ringCol;
                _instRecSub.text = ru ? $"{kills}/{totalShots} сбито" : $"{kills}/{totalShots} kills";
            }
            else
            {
                _instRecRingGroup.SetActive(false);
                _instRecEmptyTxt.gameObject.SetActive(true);
                _instRecEmptyTxt.text = ru ? "Собирает данные в бою" : "Collects data in flight";
            }

            // Right Action
            bool hasCust = store.HasCustomWeaponOrder(presetId, _selWeapon.Key);
            _instOrderStatusTxt.text = hasCust
                ? (ru ? "ПОРЯДОК: СВОЙ" : "ORDER: CUSTOM")
                : (ru ? "ПОРЯДОК: АВТО" : "ORDER: SMART");
            _instOrderStatusTxt.color = hasCust ? WsoTheme.CombatAmber : WsoTheme.Phosphor;
            _instOrderBtnTxt.text = ru
                ? (plain ? "ЦЕЛИ >" : "ПОРЯДОК\nЦЕЛЕЙ >")
                : (plain ? "TARGETS >" : "TARGET\nORDER >");
        }

        private void AttachHelpBadgesTab0()
        {
            if (_overlays == null || _instSalvoCard == null) return;
            _overlays.AttachHelpBadge(_instSalvoCard, 10f, 6f,
                () => IsRu() ? "ПРАВИЛО ЗАЛПА (MIN / MAX)" : "SALVO RULE (MIN / MAX)",
                () => IsRu()
                    ? "По умолчанию ИИ начинает с 1 ракеты/бомбы на цель и сам увеличивает залп до MAX, если цель отбивается. Задайте постоянное правило: MIN = MAX фиксирует точное число."
                    : "By default AI starts with 1 munition per target and adapts up to MAX if intercepted. Set a persistent rule anytime: MIN = MAX locks an exact count.");
        }
    }
}
