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
        // TAB 2: DEFENSE & AI / ЗАЩИТА И ИИ
        // =====================================================================
        private void BuildTab2DefenseAI(Transform root)
        {
            // Top 3x3 switchboard (9 tiles: 8 switches + AAM intercept mode)
            _swColLeftHdr = MakeText(root, "SwLHdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_swColLeftHdr.rectTransform, 0f, 0f, ContentW, 20f);
            _swColRightHdr = MakeText(root, "SwRHdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_swColRightHdr.rectTransform, 0f, 0f, 0f, 0f);
            _swColRightHdr.gameObject.SetActive(false);

            Sprite[] swIcons =
            {
                WsoProceduralSprites.CatMissile,
                WsoProceduralSprites.NotchChevron,
                WsoProceduralSprites.IconLaser,
                WsoProceduralSprites.IconJamWave,
                WsoProceduralSprites.CatSamRadar,
                WsoProceduralSprites.NotchChevron,
                WsoProceduralSprites.IconJetMini,
                WsoProceduralSprites.CatBuilding,
                WsoProceduralSprites.CatMissile
            };

            const float TileGap = 8f;
            const float TileW = (ContentW - TileGap * 2f) / 3f;
            const float TileH = 62f;
            for (int i = 0; i < 9; i++)
            {
                int idx = i;
                int col = i % 3;
                int row = i / 3;
                float tx = col * (TileW + TileGap);
                float ty = 22f + row * (TileH + 8f);

                var tile = CreateChamferCard(root, "SwTile_" + i, WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out Image bg, out Image bd);
                WsoTheme.SetRect(tile.GetComponent<RectTransform>(), tx, ty, TileW, TileH);

                // Crisp 3px vertical left status strip (tinted by live semantic accent when ON)
                var topBar = CreateSolidPanel(tile.transform, "AccentBar", WsoTheme.FrameMuted);
                WsoTheme.SetRect(topBar.GetComponent<RectTransform>(), 1f, 6f, 3f, TileH - 12f);

                var ic = WsoTheme.CreateImage(tile.transform, "Icon", swIcons[i], WsoTheme.Phosphor);
                ic.preserveAspect = true;
                WsoTheme.SetRect(ic.rectTransform, 10f, 10f, 22f, 22f);

                var t1 = MakeText(tile.transform, "Title", "", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(t1.rectTransform, 38f, 6f, TileW - 112f, 22f);

                var t2 = MakeText(tile.transform, "Sub", "", 11.5f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                t2.overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(t2.rectTransform, 12f, 32f, TileW - 90f, 18f);

                var led = WsoTheme.CreateImage(tile.transform, "Led", WsoProceduralSprites.Circle, WsoTheme.Phosphor);
                SetTopRight(led.rectTransform, 14f, 11f, 9f, 9f);

                var st = MakeText(tile.transform, "State", "ON", 11.5f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
                SetTopRight(st.rectTransform, 10f, 32f, 62f, 20f);

                GameObject hostBadge = null;
                TMP_Text hostBadgeTxt = null;
                if (i < 4)
                {
                    hostBadge = CreateChamferPill(tile.transform, "HostBadge", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _);
                    SetTopRight(hostBadge.GetComponent<RectTransform>(), 10f, 32f, 70f, 20f);
                    hostBadgeTxt = MakeText(hostBadge.transform, "Lbl", "HOST ONLY", 10f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                    hostBadgeTxt.textWrappingMode = TextWrappingModes.NoWrap;
                    StretchFill(hostBadgeTxt.rectTransform, 2f, 0f, -2f, 0f);
                    hostBadge.SetActive(false);
                }

                var view = new SwitchTileView
                {
                    Root = tile,
                    Bg = bg,
                    Border = bd,
                    TopBar = topBar.GetComponent<Image>(),
                    Icon = ic,
                    Led = led,
                    TitleTxt = t1,
                    SubTxt = t2,
                    StateTxt = st,
                    HostBadge = hostBadge,
                    HostBadgeTxt = hostBadgeTxt
                };
                _switchTiles[i] = view;
                AttachClick(tile, () => OnSwitchClicked(idx));
            }

            // 3 tactical steppers with plain labels + "?" help badges (audio/effects moved to the top menu)
            const float StepGap = 10f;
            const float StepW = (ContentW - StepGap * 2f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var card = CreateChamferCard(root, "Stepper_" + i, WsoTheme.GunmetalCard, WsoTheme.Hairline, out _, out _);
                WsoTheme.SetRect(card.GetComponent<RectTransform>(), i * (StepW + StepGap), 236f, StepW, 46f);
                _stepperCards[i] = card;

                _stepperLbls[i] = MakeText(card.transform, "Lbl", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(_stepperLbls[i].rectTransform, 14f, 0f, StepW - 190f, 46f);

                var dec = CreateHoldRepeatButton(card.transform, "Dec", 28f, 28f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => OnStepperDelta(idx, -1));
                SetTopRight(dec.GetComponent<RectTransform>(), 96f, 9f, 28f, 28f);
                var decIc = WsoTheme.CreateImage(dec.transform, "Ic", WsoProceduralSprites.IconMinus, WsoTheme.TextPrimary);
                decIc.preserveAspect = true;
                decIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                decIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                decIc.rectTransform.sizeDelta = new Vector2(13f, 13f);

                _stepperVals[i] = MakeText(card.transform, "Val", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
                SetTopRight(_stepperVals[i].rectTransform, 40f, 0f, 54f, 46f);

                var inc = CreateHoldRepeatButton(card.transform, "Inc", 28f, 28f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => OnStepperDelta(idx, 1));
                SetTopRight(inc.GetComponent<RectTransform>(), 8f, 9f, 28f, 28f);
                var incIc = WsoTheme.CreateImage(inc.transform, "Ic", WsoProceduralSprites.IconPlus, WsoTheme.TextPrimary);
                incIc.preserveAspect = true;
                incIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                incIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                incIc.rectTransform.sizeDelta = new Vector2(13f, 13f);
            }

            // Bottom Dual Deck (y=292..616, h=324)
            BuildLearningMatrix(root, 0f, 292f, 648f, 324f);
            BuildRightDeckHangar(root, 664f, 292f, 508f, 324f);
            BuildRightDeckFlight(root, 664f, 292f, 508f, 324f);
        }

        private void BuildLearningMatrix(Transform root, float x, float y, float w, float h)
        {
            var card = CreateChamferCard(root, "LearningMatrix", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(card.GetComponent<RectTransform>(), x, y, w, h);

            _learnHdrTxt = MakeText(card.transform, "Hdr", "", 13f, WsoTheme.BlueBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_learnHdrTxt.rectTransform, 14f, 10f, 196f, 24f);
            _learnHdrTxt.overflowMode = TextOverflowModes.Ellipsis;

            // Target-category filter: ALL -> AIR -> GROUND (cycles in place).
            var catBtn = CreateChamferCard(card.transform, "LearnCatBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(catBtn.GetComponent<RectTransform>(), 214f, 8f, 150f, 28f);
            AttachClick(catBtn, () =>
            {
                _learnCatFilter = (_learnCatFilter + 1) % 3;
                _audio?.PlayClickSoft();
                _dirty = true;
            });
            _learnCatFilterTxt = MakeText(catBtn.transform, "Lbl", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_learnCatFilterTxt.rectTransform, 2f, 0f, -2f, 0f);

            var statsToggleBtn = CreateChamferCard(card.transform, "StatsToggleBtn", WsoTheme.GunmetalElev, WsoTheme.TacticalBlue, out _, out _statsTabToggleBorder);
            SetTopRight(statsToggleBtn.GetComponent<RectTransform>(), 184f, 8f, 86f, 28f);
            AttachClick(statsToggleBtn, () =>
            {
                _showPilotStatsTab = !_showPilotStatsTab;
                _audio?.PlayClickSoft();
                _dirty = true;
            });
            _statsTabToggleTxt = MakeText(statsToggleBtn.transform, "Lbl", "STATS", 12f, WsoTheme.BlueBright, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_statsTabToggleTxt.rectTransform, 2f, 0f, -2f, 0f);

            var modeBtn = CreateChamferCard(card.transform, "ModeBtn", WsoTheme.GunmetalElev, WsoTheme.Phosphor, out _, out _learnModeBorder);
            SetTopRight(modeBtn.GetComponent<RectTransform>(), 94f, 8f, 84f, 28f);
            _learnModeBtnGo = modeBtn;
            AttachClick(modeBtn, () =>
            {
                _groupLearning = !_groupLearning;
                _audio?.PlayClickSoft();
                _dirty = true;
            });
            _learnModeTxt = MakeText(modeBtn.transform, "Lbl", "GROUP", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_learnModeTxt.rectTransform, 2f, 0f, -2f, 0f);

            var rstBtn = CreateChamferCard(card.transform, "RstBtn", WsoTheme.GunmetalElev, WsoTheme.CombatAmber, out _, out _);
            SetTopRight(rstBtn.GetComponent<RectTransform>(), 14f, 8f, 72f, 28f);
            AttachClick(rstBtn, () =>
            {
                bool ru = IsRu();
                bool isStats = _showPilotStatsTab;
                string ttl = isStats ? (ru ? "СБРОСИТЬ СТАТИСТИКУ?" : "RESET PILOT STATS?") : (ru ? "СБРОСИТЬ ОБУЧЕНИЕ?" : "RESET ADAPTIVE PROFILE?");
                string body = isStats
                    ? (ru ? "Удалить всю накопленную статистику вылетов, попаданий и убийств? Это нельзя отменить." : "Clear all recorded career kills, deaths, shots, and hit rates? This cannot be undone.")
                    : (ru ? "Стереть все выученные размеры залпов, углы и дистанции? Это нельзя отменить." : "Erase all learned salvo sizes, launch arcs, and range scales? This cannot be undone.");
                Action doReset = () =>
                {
                    if (isStats) GetPilotStats?.Invoke()?.ResetCareer();
                    else GetLearner?.Invoke()?.ResetProfile();
                    _dirty = true;
                };
                if (_overlays != null)
                    _overlays.ShowConfirm(ttl, body, ru ? "СБРОСИТЬ" : "RESET", ru ? "ОТМЕНА" : "CANCEL", WsoTheme.ThreatCrimson, doReset);
                else doReset();
            });
            _learnResetTxt = MakeText(rstBtn.transform, "Lbl", "RESET", 12f, WsoTheme.CombatAmber, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_learnResetTxt.rectTransform, 2f, 0f, -2f, 0f);

            _learnMatrixBody = new GameObject("MatrixBody", typeof(RectTransform));
            _learnMatrixBody.transform.SetParent(card.transform, false);
            StretchFill(_learnMatrixBody.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            // Column headers aligned with the scrollable row layout (viewport x=12 + content pad 2 + row x).
            float[] colX = { 24f, 218f, 292f, 396f, 448f };
            float[] colW = { 186f, 64f, 100f, 44f, 146f };
            TextAlignmentOptions[] aligns =
            {
                TextAlignmentOptions.MidlineLeft,
                TextAlignmentOptions.Center,
                TextAlignmentOptions.Center,
                TextAlignmentOptions.Center,
                TextAlignmentOptions.Center
            };
            for (int c = 0; c < 5; c++)
            {
                _learnColHdrs[c] = MakeText(_learnMatrixBody.transform, "Col" + c, "", 11.5f, WsoTheme.TextMuted, aligns[c], FontStyles.Bold);
                WsoTheme.SetRect(_learnColHdrs[c].rectTransform, colX[c], 42f, colW[c], 18f);
            }

            // Scrollable list of ALL learned rules; row widgets are pooled and created on demand.
            var learnSrGo = new GameObject("LearnScroll", typeof(RectTransform), typeof(ScrollRect));
            learnSrGo.transform.SetParent(_learnMatrixBody.transform, false);
            WsoTheme.SetRect(learnSrGo.GetComponent<RectTransform>(), 12f, 64f, w - 24f, h - 64f - 24f);

            var learnVpGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            learnVpGo.transform.SetParent(learnSrGo.transform, false);
            var learnVpRt = learnVpGo.GetComponent<RectTransform>();
            StretchFill(learnVpRt, 0f, 0f, 0f, 0f);
            var learnVpImg = learnVpGo.GetComponent<Image>();
            learnVpImg.color = new Color(0f, 0f, 0f, 0.001f);
            learnVpImg.raycastTarget = true;

            var learnContentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            learnContentGo.transform.SetParent(learnVpGo.transform, false);
            _learnContentRt = learnContentGo.GetComponent<RectTransform>();
            _learnContentRt.anchorMin = new Vector2(0f, 1f);
            _learnContentRt.anchorMax = new Vector2(1f, 1f);
            _learnContentRt.pivot = new Vector2(0.5f, 1f);
            _learnContentRt.anchoredPosition = Vector2.zero;
            _learnContentRt.sizeDelta = Vector2.zero;
            var learnVlg = learnContentGo.GetComponent<VerticalLayoutGroup>();
            learnVlg.padding = new RectOffset(2, 8, 2, 8);
            learnVlg.spacing = 4f;
            learnVlg.childControlWidth = true;
            learnVlg.childControlHeight = true;
            learnVlg.childForceExpandWidth = true;
            learnVlg.childForceExpandHeight = false;
            learnContentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _learnScroll = learnSrGo.GetComponent<ScrollRect>();
            _learnScroll.viewport = learnVpRt;
            _learnScroll.content = _learnContentRt;
            _learnScroll.horizontal = false;
            _learnScroll.vertical = true;
            _learnScroll.scrollSensitivity = 34f;
            _learnScroll.movementType = ScrollRect.MovementType.Clamped;

            // Slim vertical scrollbar so it is obvious the matrix lists ALL learned rules.
            var learnSbGo = new GameObject("LearnScrollbar", typeof(RectTransform), typeof(Scrollbar));
            learnSbGo.transform.SetParent(_learnMatrixBody.transform, false);
            WsoTheme.SetRect(learnSbGo.GetComponent<RectTransform>(), w - 14f, 64f, 6f, h - 64f - 24f);
            var learnSbTrack = WsoTheme.CreateImage(learnSbGo.transform, "Track", WsoProceduralSprites.Solid, WsoTheme.GunmetalPanel, false);
            StretchFill(learnSbTrack.rectTransform, 0f, 0f, 0f, 0f);
            var learnSbSlide = new GameObject("SlidingArea", typeof(RectTransform));
            learnSbSlide.transform.SetParent(learnSbGo.transform, false);
            StretchFill(learnSbSlide.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
            var learnSbHandle = WsoTheme.CreateImage(learnSbSlide.transform, "Handle", WsoProceduralSprites.Solid, WsoTheme.Phosphor);
            StretchFill(learnSbHandle.rectTransform, 0f, 0f, 0f, 0f);
            var learnSb = learnSbGo.GetComponent<Scrollbar>();
            learnSb.handleRect = learnSbHandle.rectTransform;
            learnSb.targetGraphic = learnSbHandle;
            learnSb.direction = Scrollbar.Direction.BottomToTop;
            learnSb.size = 0.25f;
            _learnScroll.verticalScrollbar = learnSb;
            _learnScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            _learnScroll.verticalScrollbarSpacing = 2f;

            _learnEmptyTxt = MakeText(_learnMatrixBody.transform, "Empty", "", 13f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            _learnEmptyTxt.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_learnEmptyTxt.rectTransform, 44f, 140f, w - 88f, 90f);

            _learnHintTxt = MakeText(_learnMatrixBody.transform, "Hint", "", 11f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            _learnHintTxt.overflowMode = TextOverflowModes.Ellipsis;
            WsoTheme.SetRect(_learnHintTxt.rectTransform, 16f, h - 20f, w - 32f, 16f);

            // Pilot Analytics Body (toggled via STATS / MATRIX button in header)
            _pilotStatsBody = new GameObject("PilotStatsBody", typeof(RectTransform));
            _pilotStatsBody.transform.SetParent(card.transform, false);
            StretchFill(_pilotStatsBody.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            Color[] kpiCols = { WsoTheme.Phosphor, WsoTheme.CrimsonBright, WsoTheme.BlueBright };
            float kw = (w - 44f) / 3f;
            for (int k = 0; k < 3; k++)
            {
                var kCard = CreateChamferCard(_pilotStatsBody.transform, "Kpi_" + k, WsoTheme.CarbonVoid, new Color(kpiCols[k].r, kpiCols[k].g, kpiCols[k].b, 0.45f), out _, out _);
                WsoTheme.SetRect(kCard.GetComponent<RectTransform>(), 12f + k * (kw + 10f), 46f, kw, 56f);
                _kpiVals[k] = MakeText(kCard.transform, "V", "0", 18f, kpiCols[k], TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_kpiVals[k].rectTransform, 6f, 6f, kw - 12f, 26f);
                _kpiLbls[k] = MakeText(kCard.transform, "L", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_kpiLbls[k].rectTransform, 6f, 32f, kw - 12f, 18f);
            }

            _wStatEmptyTxt = MakeText(_pilotStatsBody.transform, "WEmpty", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            WsoTheme.SetRect(_wStatEmptyTxt.rectTransform, 24f, 148f, w - 48f, 32f);

            for (int r = 0; r < 4; r++)
            {
                var wRow = CreateChamferCard(_pilotStatsBody.transform, "WStat_" + r, WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
                WsoTheme.SetRect(wRow.GetComponent<RectTransform>(), 12f, 112f + r * 31f, w - 24f, 27f);
                _wStatRows[r] = MakeText(wRow.transform, "Txt", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                StretchFill(_wStatRows[r].rectTransform, 10f, 0f, -10f, 0f);
                _wStatRowGos[r] = wRow;
            }

            var nemCard = CreateChamferCard(_pilotStatsBody.transform, "NemesisCard", WsoTheme.CrimsonWash, new Color(WsoTheme.ThreatCrimson.r, WsoTheme.ThreatCrimson.g, WsoTheme.ThreatCrimson.b, 0.55f), out _, out _);
            WsoTheme.SetRect(nemCard.GetComponent<RectTransform>(), 12f, 242f, w - 24f, 32f);
            _nemesisTxt = MakeText(nemCard.transform, "Txt", "", 12f, WsoTheme.CrimsonBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            StretchFill(_nemesisTxt.rectTransform, 10f, 0f, -10f, 0f);

            for (int t = 0; t < 2; t++)
            {
                var tCard = CreateChamferCard(_pilotStatsBody.transform, "Tip_" + t, WsoTheme.CarbonVoid, new Color(WsoTheme.TacticalBlue.r, WsoTheme.TacticalBlue.g, WsoTheme.TacticalBlue.b, 0.35f), out _, out _);
                WsoTheme.SetRect(tCard.GetComponent<RectTransform>(), 12f, 280f + t * 34f, w - 24f, 30f);
                _coachTips[t] = MakeText(tCard.transform, "Txt", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                StretchFill(_coachTips[t].rectTransform, 10f, 0f, -10f, 0f);
            }

            _pilotStatsBody.SetActive(false);
        }

        private void BuildRightDeckHangar(Transform root, float x, float y, float w, float h)
        {
            _hangarRightRoot = new GameObject("HangarRightDeck", typeof(RectTransform));
            _hangarRightRoot.transform.SetParent(root, false);
            WsoTheme.SetRect(_hangarRightRoot.GetComponent<RectTransform>(), x, y, w, h);

            // Top Card: PRE-FLIGHT READINESS — header + "?" help (hotkeys) + one row of 4 chips (h=150)
            var rCard = CreateChamferCard(_hangarRightRoot.transform, "ReadinessCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(rCard.GetComponent<RectTransform>(), 0f, 0f, w, 150f);
            _readyHdrTxt = MakeText(rCard.transform, "Hdr", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_readyHdrTxt.rectTransform, 14f, 10f, w - 70f, 22f);

            var helpBtn = new GameObject("ReadyHelpBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            helpBtn.transform.SetParent(rCard.transform, false);
            var helpRt = helpBtn.GetComponent<RectTransform>();
            helpRt.anchorMin = new Vector2(1f, 1f);
            helpRt.anchorMax = new Vector2(1f, 1f);
            helpRt.pivot = new Vector2(1f, 1f);
            helpRt.anchoredPosition = new Vector2(-12f, -8f);
            helpRt.sizeDelta = new Vector2(26f, 26f);
            var helpImg = helpBtn.GetComponent<Image>();
            helpImg.sprite = WsoProceduralSprites.IconHelpQ;
            helpImg.preserveAspect = true;
            helpImg.color = WsoTheme.TextSub;
            helpImg.raycastTarget = true;
            var helpButton = helpBtn.GetComponent<Button>();
            helpButton.transition = Selectable.Transition.None;
            helpButton.onClick.AddListener(ShowHotkeysHelp);
            var helpTrig = helpBtn.AddComponent<WsoHoverTrigger>();
            helpTrig.OnEnter = _ => helpImg.color = WsoTheme.Phosphor;
            helpTrig.OnExit = () => helpImg.color = WsoTheme.TextSub;

            const float ChipGap = 8f;
            float chipW = (w - 24f - ChipGap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var chip = CreateChamferCard(rCard.transform, "ReadyChip_" + i, WsoTheme.CarbonVoid, WsoTheme.Hairline, out Image cBg, out Image cBd);
                WsoTheme.SetRect(chip.GetComponent<RectTransform>(), 12f + i * (chipW + ChipGap), 42f, chipW, 96f);
                _readyBg[i] = cBg;
                _readyBorders[i] = cBd;

                var dot = WsoTheme.CreateImage(chip.transform, "Dot", WsoProceduralSprites.Circle, WsoTheme.Phosphor);
                WsoTheme.SetRect(dot.rectTransform, 10f, 10f, 9f, 9f);
                _readyDots[i] = dot;

                _readyLabels[i] = MakeText(chip.transform, "Lbl", "", 10.5f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                _readyLabels[i].overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(_readyLabels[i].rectTransform, 24f, 6f, chipW - 30f, 18f);

                _readyValues[i] = MakeText(chip.transform, "Val", "", 13.5f, WsoTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Bold);
                _readyValues[i].textWrappingMode = TextWrappingModes.Normal;
                WsoTheme.SetRect(_readyValues[i].rectTransform, 10f, 28f, chipW - 18f, 36f);

                _readySubs[i] = MakeText(chip.transform, "Sub", "", 10.5f, WsoTheme.TextSub, TextAlignmentOptions.TopLeft, FontStyles.Normal);
                _readySubs[i].textWrappingMode = TextWrappingModes.Normal;
                WsoTheme.SetRect(_readySubs[i].rectTransform, 10f, 64f, chipW - 18f, 28f);
            }

            // Bottom Card: PRESET CHECK — what the active preset carries into this sortie (h=164)
            var pCard = CreateChamferCard(_hangarRightRoot.transform, "PresetCheckCard", WsoTheme.GunmetalCard, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(pCard.GetComponent<RectTransform>(), 0f, 160f, w, 164f);
            _presetHdrTxt = MakeText(pCard.transform, "Hdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _presetHdrTxt.overflowMode = TextOverflowModes.Ellipsis;
            WsoTheme.SetRect(_presetHdrTxt.rectTransform, 14f, 10f, w - 150f, 20f);

            var pBadge = CreateChamferPill(pCard.transform, "Badge", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _presetBadgeBd);
            SetTopRight(pBadge.GetComponent<RectTransform>(), 12f, 8f, 112f, 22f);
            _presetBadgeTxt = MakeText(pBadge.transform, "T", "", 10.5f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_presetBadgeTxt.rectTransform, 2f, 0f, -2f, 0f);

            _presetLineTxt = MakeText(pCard.transform, "Line", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _presetLineTxt.overflowMode = TextOverflowModes.Ellipsis;
            WsoTheme.SetRect(_presetLineTxt.rectTransform, 14f, 36f, w - 28f, 22f);

            const float StatGap = 8f;
            float statW = (w - 24f - StatGap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var st = CreateChamferCard(pCard.transform, "PStat_" + i, WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
                WsoTheme.SetRect(st.GetComponent<RectTransform>(), 12f + i * (statW + StatGap), 68f, statW, 56f);
                _presetStatVals[i] = MakeText(st.transform, "V", "0", 17f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_presetStatVals[i].rectTransform, 4f, 6f, statW - 8f, 24f);
                _presetStatLbls[i] = MakeText(st.transform, "L", "", 10.5f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                _presetStatLbls[i].enableAutoSizing = true;
                _presetStatLbls[i].fontSizeMin = 8.5f;
                _presetStatLbls[i].fontSizeMax = 10.5f;
                _presetStatLbls[i].overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(_presetStatLbls[i].rectTransform, 3f, 31f, statW - 6f, 20f);
            }

            _presetHintTxt = MakeText(pCard.transform, "Hint", "", 11f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            _presetHintTxt.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_presetHintTxt.rectTransform, 14f, 128f, w - 28f, 28f);
        }

        private void ShowHotkeysHelp()
        {
            if (_overlays == null) return;
            bool ru = IsRu();
            string title = ru ? "ГОРЯЧИЕ КЛАВИШИ И ГОТОВНОСТЬ" : "HOTKEYS & READINESS";
            string body = ru
                ? "ГОРЯЧИЕ КЛАВИШИ\n[2]  ВКЛ / ВЫКЛ оружие (ARM / SAFE)\n[3]  Колесо доктрин (следующая / предыдущая)\n[4]  Следующий пресет\n[5]  Зона приоритета — поставить или снять в точке взгляда / на карте\n[6]  Консоль WSO (это окно)\n[F1] Файл конфигурации BepInEx\n\nЧТО ЗНАЧАТ ЧИПЫ ГОТОВНОСТИ\n- ПРОФИЛЬ ИИ — сколько правил обучения загружено (залпы, углы, дальность).\n- ЗВУК — включён ли звук авионики и громкость; ниже — выбранный набор звуков.\n- ТЕЛЕМЕТРИЯ — можно ли сейчас писать статистику в CSV; пауза бывает из-за модов или настроек миссии.\n- ПРЕСЕТ — активный профиль доктрины; ниже — его базовое поведение.\n\nЗВУК, ЭФФЕКТЫ, СТАТЫ И ТЕЛЕМЕТРИЯ — в верхнем меню (иконка звука в шапке).\nСБРОС ПРЕСЕТА — вкладка «Доктрина», кнопка «СБРОС ПРЕСЕТА»."
                : "HOTKEYS\n[2]  Arm / safe weapons\n[3]  Doctrine wheel (next / previous)\n[4]  Cycle preset\n[5]  Priority zone — place or clear at look point / on the map\n[6]  WSO console (this window)\n[F1] BepInEx config file\n\nWHAT THE READINESS CHIPS MEAN\n- AI PROFILE — how many learned rules are loaded (salvo, arc, range).\n- AUDIO — avionics sound on/off and volume; below is the selected sound pack.\n- TELEMETRY — whether CSV statistics can be recorded right now; mods or mission settings may pause it.\n- PRESET — active doctrine profile; below is its base behavior.\n\nAUDIO, EFFECTS, STATS AND TELEMETRY live in the top menu (sound icon in the header).\nPRESET RESET lives on the Doctrine tab (\"RESET PRESET\" button).";
            _overlays.ShowDetailModal(title, body);
        }

        private void BuildRightDeckFlight(Transform root, float x, float y, float w, float h)
        {
            _flightRightRoot = new GameObject("FlightRightDeck", typeof(RectTransform));
            _flightRightRoot.transform.SetParent(root, false);
            WsoTheme.SetRect(_flightRightRoot.GetComponent<RectTransform>(), x, y, w, h);

            // Top Card: WSO COMBAT RADIO FEED (168px)
            var fCard = CreateChamferCard(_flightRightRoot.transform, "FeedCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(fCard.GetComponent<RectTransform>(), 0f, 0f, w, 168f);
            _feedHdrTxt = MakeText(fCard.transform, "Hdr", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_feedHdrTxt.rectTransform, 14f, 10f, w - 28f, 22f);

            _feedEmptyTxt = MakeText(fCard.transform, "Empty", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            WsoTheme.SetRect(_feedEmptyTxt.rectTransform, 14f, 44f, w - 28f, 28f);

            for (int i = 0; i < 6; i++)
            {
                _feedLines[i] = MakeText(fCard.transform, "FL_" + i, "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                _feedLines[i].overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(_feedLines[i].rectTransform, 14f, 34f + i * 21f, w - 28f, 20f);
            }

            // Bottom Card: BATTLEFIELD SNAPSHOT (148px)
            var sCard = CreateChamferCard(_flightRightRoot.transform, "SnapCard", WsoTheme.GunmetalCard, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(sCard.GetComponent<RectTransform>(), 0f, 176f, w, 148f);
            _snapHdrTxt = MakeText(sCard.transform, "Hdr", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_snapHdrTxt.rectTransform, 14f, 10f, w - 28f, 22f);

            float cw = (w - 28f - 30f) / 6f;
            for (int i = 0; i < 6; i++)
            {
                var chip = CreateChamferCard(sCard.transform, "Chip_" + i, WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
                WsoTheme.SetRect(chip.GetComponent<RectTransform>(), 14f + i * (cw + 6f), 38f, cw, 50f);
                _snapVals[i] = MakeText(chip.transform, "V", "0", 16f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_snapVals[i].rectTransform, 0f, 4f, cw, 22f);
                _snapLbls[i] = MakeText(chip.transform, "L", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_snapLbls[i].rectTransform, 0f, 28f, cw, 18f);
            }

            var applyBtn = CreateChamferCard(sCard.transform, "ApplyDoc", WsoTheme.GunmetalElev, WsoTheme.Phosphor, out _, out _);
            WsoTheme.SetRect(applyBtn.GetComponent<RectTransform>(), 14f, 98f, 224f, 36f);
            AttachClick(applyBtn, () =>
            {
                var adv = GetAdvisor?.Invoke();
                if (adv != null)
                {
                    SetDoctrine?.Invoke(adv.Snapshot.RecommendedDoctrine);
                    _audio?.PlayClickSoft();
                    _dirty = true;
                }
            });
            _snapApplyTxt = MakeText(applyBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_snapApplyTxt.rectTransform, 4f, 0f, -4f, 0f);
        }

        // =====================================================================
        // Tab 2 Refresh (Defense & AI)
        // =====================================================================
        private void RefreshTab2DefenseAI(bool ru, bool inFlight, WsoDoctrineStore store)
        {
            bool plain = IsPlain();
            _swColLeftHdr.text = ru
                ? (plain ? "ЗАЩИТА, КАРТА И АВТОНАСТРОЙКА" : "ЗАЩИТА, РЭБ, HUD И ИИ")
                : (plain ? "DEFENSE, MAP & AUTO-TUNE" : "DEFENSE, EW, HUD & AI");
            _swColRightHdr.text = "";

            var tel = GetTelemetry?.Invoke();
            bool telPaused = tel != null && tel.IsPaused;
            bool telForced = tel != null && tel.ForceAllow && (tel.BlockedByCheatMod || tel.BlockedByMissionSettings);
            string telSub = telForced
                ? (ru ? "Принудительная запись (FORCED)" : "Override active (FORCED)")
                : (telPaused
                    ? (ru ? $"Пауза: {WsoTheme.SanitizeAscii(tel.PauseReason)}" : $"Paused: {WsoTheme.SanitizeAscii(tel.PauseReason)}")
                    : (ru ? (plain ? "Сохранять журнал боя" : "Логи ванильной статистики") : (plain ? "Save match CSV log" : "Log vanilla CSV stats")));

            AamInterceptMode aamMode = GetAamIntercept != null ? GetAamIntercept() : AamInterceptMode.Auto;
            string[] titles = ru
                ? (plain
                    ? new[] { "АВТО-ЛОВУШКИ", "ПОМЕХИ ПРИ 90°", "ЗАЩИТНЫЙ ЛАЗЕР", "ГЛУШИЛКА ПВО", "ЗОНЫ ПВО НА КАРТЕ", "СТРЕЛКА УКЛОНЕНИЯ", "АВТО-ПОДБОР", "ЗАПИСЬ БОЯ", "СБИВАТЬ РАКЕТЫ" }
                    : new[] { "АВТО-ЛТЦ", "ОТВОРОТ РЭБ", "ЛАЗЕРНОЕ ПРО", "ПОД РЭБ", "КРУГИ ПВО", "СТРЕЛКА 90", "САМООБУЧЕНИЕ", "ТЕЛЕМЕТРИЯ", "ПЕРЕХВАТ В-В" })
                : (plain
                    ? new[] { "AUTO FLARES", "RADAR JAMMER", "DEFENSE LASER", "JAMMING POD", "AA MAP RINGS", "DODGE ARROW", "AUTO-TUNE", "FLIGHT LOG", "SHOOT MISSILES" }
                    : new[] { "AUTO-FLARES", "ECM NOTCH", "LASER PD", "EW JAM POD", "AA RINGS", "NOTCH 3D", "SELF-LEARN", "TELEMETRY", "AAM INTERCEPT" });
            string[] subs = ru
                ? (plain
                    ? new[] { "Сброс ловушек от ракет", "Помехи при повороте на 90°", "Сбивать вражеские ракеты", "Слепить радары врага", "Круги дальности ПВО", "3D стрелка куда свернуть", "Запоминать лучший залп", telSub, aamMode == AamInterceptMode.Off ? "Выключено" : (aamMode == AamInterceptMode.AlliesAndSelf ? "Свои и союзники" : (aamMode == AamInterceptMode.Auto ? "Авто-сбитие ракет" : "Сначала себя")) }
                    : new[] { "Сброс ЛТЦ на ИК захват", "РЭБ при отвороте 90°", "Сбивать ракеты и ЯО", "Слепить радары ПВО", "Зоны ПВО на карте", "3D стрелка ухода", "Подбор залпа и угла", telSub, aamMode == AamInterceptMode.Off ? "Выключено" : (aamMode == AamInterceptMode.AlliesAndSelf ? "Свои и союзники" : (aamMode == AamInterceptMode.Auto ? "АВТО-перехват ракет" : "Сначала себя")) })
                : (plain
                    ? new[] { "Drop decoys vs heat missiles", "Jam radar when turning 90°", "Burn incoming missiles", "Blind enemy AA radars", "Draw AA danger circles", "Show 90° dodge arrow", "Learn best shot count", telSub, aamMode == AamInterceptMode.Off ? "Disabled" : (aamMode == AamInterceptMode.AlliesAndSelf ? "Allies + self" : (aamMode == AamInterceptMode.Auto ? "Auto missile intercept" : "Self first")) }
                    : new[] { "Drop flares on IR lock", "Fire jammer at 90°", "Shoot threats & nukes", "Blind enemy SAM radars", "Show SAM rings on map", "Show 3D evade arrow", "Auto-tune salvo & arc", telSub, aamMode == AamInterceptMode.Off ? "Disabled" : (aamMode == AamInterceptMode.AlliesAndSelf ? "Allies + self" : (aamMode == AamInterceptMode.Auto ? "AUTO missile intercept" : "Self first")) });
            bool isMpClient = GetIsMpClient != null && GetIsMpClient();
            bool masterSafe = GetWsoArmed != null && !GetWsoArmed();
            bool[] states =
            {
                GetAutoFlares != null && GetAutoFlares(),
                GetAutoJammer != null && GetAutoJammer(),
                GetAutoLaserPd != null && GetAutoLaserPd(),
                GetAutoJamPod != null && GetAutoJamPod(),
                GetShowAaRings != null && GetShowAaRings(),
                GetShowNotch != null && GetShowNotch(),
                GetAdaptiveLearning != null && GetAdaptiveLearning(),
                (GetRecordTelemetry != null && GetRecordTelemetry()) && !telPaused,
                aamMode != AamInterceptMode.Off
            };

            for (int i = 0; i < 9; i++)
            {
                bool on = states[i];
                bool mpHostOnly = isMpClient && (i < 4 || i == 8);
                bool isTelPause = i == 7 && telPaused;
                bool isTelForce = i == 7 && telForced;
                bool showMasterSafe = masterSafe && i < 4;
                // 5-color semantic switchboard: EW Jammer/Pod = Purple, Learning/Telemetry/Map/Notch = Blue, Flares/Laser = Original Green
                Color onAccent = (i == 1 || i == 3) ? WsoTheme.EwViolet
                    : ((i == 4 || i == 5 || i == 6 || i == 7 || i == 8) ? WsoTheme.TacticalBlue : WsoTheme.Phosphor);
                var v = _switchTiles[i];
                if (v == null) continue;
                v.LastVal = on;
                v.Bg.color = (on && !mpHostOnly) ? Color.Lerp(WsoTheme.GunmetalCard, onAccent, 0.08f) : WsoTheme.GunmetalCard;
                v.Border.color = isTelForce ? WsoTheme.CombatAmber : WsoTheme.FrameMuted;
                v.TopBar.enabled = true;
                v.TopBar.color = isTelForce ? WsoTheme.CombatAmber : ((on && !mpHostOnly) ? onAccent : WsoTheme.FrameMuted);
                v.Icon.color = (on && !mpHostOnly) ? (isTelForce ? WsoTheme.CombatAmber : onAccent) : WsoTheme.TextMuted;
                v.TitleTxt.text = titles[i];
                v.TitleTxt.color = (on && !mpHostOnly) ? WsoTheme.TextPrimary : WsoTheme.TextSub;
                v.SubTxt.text = subs[i];
                v.SubTxt.color = (isTelPause || isTelForce) ? WsoTheme.CombatAmber : ((on && !mpHostOnly) ? WsoTheme.TextSub : WsoTheme.TextMuted);
                v.Led.color = showMasterSafe ? WsoTheme.TextMuted
                    : ((isTelPause || isTelForce) ? WsoTheme.CombatAmber : ((on && !mpHostOnly) ? onAccent : WsoTheme.TextMuted));
                v.StateTxt.gameObject.SetActive(!mpHostOnly);
                if (showMasterSafe)
                {
                    v.StateTxt.text = ru ? "МАСТЕР СЕЙФ" : "MASTER SAFE";
                }
                else if (i == 8)
                {
                    v.StateTxt.text = aamMode == AamInterceptMode.Off ? (ru ? "ВЫКЛ" : "OFF")
                        : (aamMode == AamInterceptMode.AlliesAndSelf ? (ru ? "СОЮЗ" : "ALLY") : (aamMode == AamInterceptMode.Auto ? (ru ? "АВТО" : "AUTO") : (ru ? "СВОИ" : "SELF")));
                }
                else
                {
                    v.StateTxt.text = on ? (ru ? "ВКЛ" : "ON") : (ru ? "ВЫКЛ" : "OFF");
                }
                v.StateTxt.color = showMasterSafe ? WsoTheme.CombatAmber : (on ? (isTelForce ? WsoTheme.CombatAmber : onAccent) : WsoTheme.TextMuted);
                if (v.HostBadge != null)
                {
                    v.HostBadge.SetActive(mpHostOnly);
                    if (mpHostOnly && v.HostBadgeTxt != null)
                        v.HostBadgeTxt.text = ru ? "ХОСТ" : "HOST ONLY";
                }
                if (v.GearBtn != null)
                    v.GearBtn.SetActive(!isMpClient || (i >= 4 && i <= 7));
            }

            // 3 tactical steppers with plain labels
            int rsv = GetReserveAam != null ? GetReserveAam() : 0;
            int bonus = GetAaSalvoBonus != null ? GetAaSalvoBonus() : 0;
            int zKm = Mathf.RoundToInt((GetZoneRadius != null ? GetZoneRadius() : 4000f) / 1000f);
            bool audioOn = GetAudioEnabled != null ? GetAudioEnabled() : true;
            float vol = GetAudioVolume != null ? GetAudioVolume() : 0.70f;

            _stepperLbls[0].text = ru ? (plain ? "ОСТАВИТЬ ПРОТ.АВИА" : "ЗАПАС В-В") : (plain ? "KEEP ANTI-AIR" : "AAM RESERVE");
            _stepperVals[0].text = rsv.ToString();
            _stepperVals[0].color = WsoTheme.Phosphor;
            _stepperLbls[1].text = ru ? (plain ? "ЗАПАС ПО ПВО" : "ДОП. ЗАЛП ПВО") : (plain ? "EXTRA VS AA" : "EXTRA AA SALVO");
            _stepperVals[1].text = "+" + bonus;
            _stepperVals[1].color = WsoTheme.Phosphor;
            _stepperLbls[2].text = ru ? "ЗОНА ПРИОРИТЕТА" : "PRIORITY ZONE";
            _stepperVals[2].text = $"{zKm} {(ru ? "км" : "km")}";
            _stepperVals[2].color = WsoTheme.Phosphor;

            RefreshLearningMatrix(ru);

            _hangarRightRoot.SetActive(!inFlight);
            _flightRightRoot.SetActive(inFlight);
            if (!inFlight) RefreshHangarReadiness(ru, store, tel, audioOn, vol);
            else RefreshFlightDeck(ru);
        }

        private void OnSwitchClicked(int idx)
        {
            if (idx >= 0 && idx <= 3 && GetIsMpClient != null && GetIsMpClient()) return;
            if (idx == 8 && GetIsMpClient != null && GetIsMpClient()) return;
            switch (idx)
            {
                case 0: { bool v = !(GetAutoFlares != null && GetAutoFlares()); SetAutoFlares?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 1: { bool v = !(GetAutoJammer != null && GetAutoJammer()); SetAutoJammer?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 2: { bool v = !(GetAutoLaserPd != null && GetAutoLaserPd()); SetAutoLaserPd?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 3: { bool v = !(GetAutoJamPod != null && GetAutoJamPod()); SetAutoJamPod?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 4: { bool v = !(GetShowAaRings != null && GetShowAaRings()); SetShowAaRings?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 5: { bool v = !(GetShowNotch != null && GetShowNotch()); SetShowNotch?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 6: { bool v = !(GetAdaptiveLearning != null && GetAdaptiveLearning()); SetAdaptiveLearning?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 7: { bool v = !(GetRecordTelemetry != null && GetRecordTelemetry()); SetRecordTelemetry?.Invoke(v); _audio?.PlayToggle(v); break; }
                case 8:
                    {
                        AamInterceptMode cur = GetAamIntercept != null ? GetAamIntercept() : AamInterceptMode.Auto;
                        AamInterceptMode next = cur == AamInterceptMode.Auto ? AamInterceptMode.SelfOnly
                            : (cur == AamInterceptMode.SelfOnly ? AamInterceptMode.AlliesAndSelf
                            : (cur == AamInterceptMode.AlliesAndSelf ? AamInterceptMode.Off : AamInterceptMode.Auto));
                        SetAamIntercept?.Invoke(next);
                        _audio?.PlayToggle(next != AamInterceptMode.Off);
                        break;
                    }
            }
            _dirty = true;
        }

        private void OnStepperDelta(int idx, int dir)
        {
            switch (idx)
            {
                case 0:
                    int rsv = GetReserveAam != null ? GetReserveAam() : 0;
                    // Same upper bound as the ConfigEntry range (0..12).
                    SetReserveAam?.Invoke(Mathf.Clamp(rsv + dir, 0, 12));
                    break;
                case 1:
                    int bn = GetAaSalvoBonus != null ? GetAaSalvoBonus() : 0;
                    SetAaSalvoBonus?.Invoke(Mathf.Clamp(bn + dir, 0, 3));
                    break;
                case 2:
                    int zKm = Mathf.RoundToInt((GetZoneRadius != null ? GetZoneRadius() : 4000f) / 1000f);
                    SetZoneRadius?.Invoke(Mathf.Clamp(zKm + dir, 1, 15) * 1000f);
                    break;
            }
            _audio?.PlayClickSoft();
            _dirty = true;
        }

        private LearningRowView GetOrCreateLearningRow(int idx)
        {
            while (_learnRowPool.Count <= idx)
            {
                int rowIdx = _learnRowPool.Count;
                var row = CreateChamferCard(_learnContentRt, "LRow_" + rowIdx, WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
                row.AddComponent<LayoutElement>().preferredHeight = 43f;

                var wTxt = MakeText(row.transform, "W", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                wTxt.overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(wTxt.rectTransform, 10f, 3f, 186f, 19f);
                var sTxt = MakeText(row.transform, "S", "", 11.5f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                sTxt.overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(sTxt.rectTransform, 10f, 22f, 186f, 17f);

                var tPill = CreateChamferPill(row.transform, "Threat", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out Image tBd);
                WsoTheme.SetRect(tPill.GetComponent<RectTransform>(), 204f, 10f, 64f, 23f);
                var tTxt = MakeText(tPill.transform, "T", "", 11.5f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(tTxt.rectTransform, 2f, 0f, -2f, 0f);

                var pips = new Image[6];
                for (int p = 0; p < 6; p++)
                {
                    var pip = CreateSolidPanel(row.transform, "P" + p, WsoTheme.GunmetalElev);
                    WsoTheme.SetRect(pip.GetComponent<RectTransform>(), 278f + p * 11f, 12f, 9f, 19f);
                    pips[p] = pip.GetComponent<Image>();
                }
                var slTxt = MakeText(row.transform, "Salvo", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(slTxt.rectTransform, 348f, 11f, 28f, 21f);

                var aTxt = MakeText(row.transform, "Arc", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(aTxt.rectTransform, 382f, 11f, 44f, 21f);

                var wrTrack = CreateSolidPanel(row.transform, "WrTrack", WsoTheme.GunmetalPanel);
                WsoTheme.SetRect(wrTrack.GetComponent<RectTransform>(), 434f, 18f, 50f, 8f);
                var wrFill = CreateSolidPanel(wrTrack.transform, "WrFill", WsoTheme.Phosphor);
                var wrFillRt = wrFill.GetComponent<RectTransform>();
                wrFillRt.anchorMin = Vector2.zero;
                wrFillRt.anchorMax = new Vector2(0.5f, 1f);
                wrFillRt.offsetMin = Vector2.zero;
                wrFillRt.offsetMax = Vector2.zero;

                var wrTxt = MakeText(row.transform, "WrTxt", "", 11.5f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
                WsoTheme.SetRect(wrTxt.rectTransform, 490f, 11f, 90f, 21f);

                var chev = MakeText(row.transform, "Chev", ">", 13f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(chev.rectTransform, 584f, 11f, 20f, 21f);

                AttachClick(row, () => OnLearningRowClicked(rowIdx));
                _learnRowPool.Add(new LearningRowView
                {
                    Root = row,
                    WeaponTxt = wTxt,
                    SubTxt = sTxt,
                    ThreatBorder = tBd,
                    ThreatTxt = tTxt,
                    Pips = pips,
                    SalvoTxt = slTxt,
                    ArcTxt = aTxt,
                    WrFillRt = wrFillRt,
                    WrFillImg = wrFill.GetComponent<Image>(),
                    WrTxt = wrTxt
                });
            }
            return _learnRowPool[idx];
        }

        private void OnLearningRowClicked(int idx)
        {
            if (idx < 0 || idx >= _learnDisplayItems.Count) return;
            var it = _learnDisplayItems[idx];
            bool ru = IsRu();
            var lrn = GetLearner?.Invoke();
            string weapon = WsoTheme.SanitizeAscii(it.Weapon);
            string title = ru ? $"ПОДРОБНО: {weapon}" : $"DETAILS: {weapon}";
            var sb = new StringBuilder(640);
            if (it.Grouped && lrn != null)
            {
                var rules = lrn.GetRulesForWeapon(it.Weapon);
                sb.AppendLine(ru ? $"Оружие: {weapon}   Правил: {rules.Count}" : $"Weapon: {weapon}   Rules: {rules.Count}");
                sb.AppendLine();
                for (int i = 0; i < rules.Count; i++)
                {
                    var r = rules[i];
                    AppendLearningRuleBlock(sb, ru, i + 1, r.Category, r.AaBucket, r.LearnedSalvo, r.ConeDeg, r.RangeScale, r.Kills, r.Fails, r.WinRate01);
                }
            }
            else
            {
                AppendLearningRuleBlock(sb, ru, 1, it.Category, it.AaBucket, it.Salvo, it.ConeDeg, it.RangeScale, it.Kills, it.Fails, it.WinRate01);
            }
            sb.AppendLine(ru ? "ЧТО ЗНАЧАТ ЗНАЧЕНИЯ" : "WHAT THE VALUES MEAN");
            sb.Append(ru
                ? "- Цель — категория техники, по которой собран опыт.\n- Угроза — сколько слоёв ПВО прикрывает цель: НИЗК / СРЕД / ВЫСОК.\n- Залп — сколько ракет WSO пускает по одной цели (подбирается по результатам).\n- Угол — максимальный угол от носа, при котором оружие ещё применяется; «любой» — без ограничения.\n- Дальность — личная поправка дистанции пуска: x1.00 — без изменений, меньше — пускать ближе.\n- Точность — доля успешных поражений по этому правилу (успехи / всего попыток)."
                : "- Target — the target category this rule was learned on.\n- Threat — how many AA layers protect the target: LOW / MED / HEAVY.\n- Salvo — how many missiles WSO fires per target (tuned from outcomes).\n- Arc — max off-nose angle where the weapon is still used; \"any\" = unrestricted.\n- Range — personal launch-range multiplier: x1.00 = unchanged, lower = launch closer.\n- Hit rate — successful kills out of all recorded attempts.");
            _overlays?.ShowDetailModal(title, sb.ToString());
        }

        private static void AppendLearningRuleBlock(
            StringBuilder sb, bool ru, int num, string category, int aaBucket, int salvo,
            float coneDeg, float rangeScale, int kills, int fails, float wr01)
        {
            string catLabel = category;
            if (Enum.TryParse(category, true, out TargetCategory tc))
                catLabel = WsoDoctrineStore.CategoryLabel(tc, ru);
            string threat = WsoTheme.ThreatTierLabel(aaBucket, ru);
            string salvoTxt = salvo > 0 ? (ru ? $"{salvo} шт." : $"{salvo}") : (ru ? "по умолчанию" : "default");
            string arcTxt = coneDeg >= 10f ? $"{coneDeg:0}°" : (ru ? "любой" : "any");
            string rngTxt = "x" + rangeScale.ToString("0.00", CultureInfo.InvariantCulture);
            int total = kills + fails;
            string wrTxt = total > 0 ? $"{Mathf.RoundToInt(wr01 * 100f)}% ({kills}/{total})" : (ru ? "нет данных" : "no data");
            string mutHex = ColorUtility.ToHtmlStringRGB(WsoTheme.TextMuted);
            string priHex = ColorUtility.ToHtmlStringRGB(WsoTheme.TextPrimary);
            string tHex = ColorUtility.ToHtmlStringRGB(aaBucket >= 2 ? WsoTheme.CrimsonBright : (aaBucket == 1 ? WsoTheme.CombatAmber : WsoTheme.Phosphor));
            string wrHex = ColorUtility.ToHtmlStringRGB(total == 0 ? WsoTheme.TextMuted : (wr01 >= 0.65f ? WsoTheme.Phosphor : (wr01 >= 0.35f ? WsoTheme.CombatAmber : WsoTheme.CrimsonBright)));
            sb.AppendLine(ru
                ? $"<color=#{priHex}><b>{num}. {catLabel}</b></color>   <color=#{mutHex}>|</color>   Угроза: <color=#{tHex}><b>{threat}</b></color>"
                : $"<color=#{priHex}><b>{num}. {catLabel}</b></color>   <color=#{mutHex}>|</color>   Threat: <color=#{tHex}><b>{threat}</b></color>");
            sb.AppendLine(ru
                ? $"   <color=#{mutHex}>Залп:</color> {salvoTxt}   <color=#{mutHex}>|   Угол:</color> {arcTxt}   <color=#{mutHex}>|   Дальность:</color> {rngTxt}   <color=#{mutHex}>|   Точность:</color> <color=#{wrHex}><b>{wrTxt}</b></color>"
                : $"   <color=#{mutHex}>Salvo:</color> {salvoTxt}   <color=#{mutHex}>|   Arc:</color> {arcTxt}   <color=#{mutHex}>|   Range:</color> {rngTxt}   <color=#{mutHex}>|   Hit:</color> <color=#{wrHex}><b>{wrTxt}</b></color>");
            sb.AppendLine();
        }

        private void RefreshLearningMatrix(bool ru)
        {
            _learnMatrixBody.SetActive(!_showPilotStatsTab);
            _pilotStatsBody.SetActive(_showPilotStatsTab);
            _learnModeBtnGo.SetActive(!_showPilotStatsTab);

            _statsTabToggleTxt.text = _showPilotStatsTab ? (ru ? "МАТРИЦА" : "MATRIX") : (ru ? "СТАТЫ" : "STATS");
            _statsTabToggleBorder.color = _showPilotStatsTab ? WsoTheme.Phosphor : WsoTheme.TacticalBlue;
            _statsTabToggleTxt.color = _showPilotStatsTab ? WsoTheme.Phosphor : WsoTheme.BlueBright;
            _learnResetTxt.text = ru ? "СБРОС" : "RESET";

            if (_showPilotStatsTab)
            {
                _learnHdrTxt.text = ru ? "АНАЛИТИКА ПИЛОТА" : "PILOT ANALYTICS";
                _learnHdrTxt.color = WsoTheme.BlueBright;
                RefreshPilotStatsView(ru);
                return;
            }

            _learnHdrTxt.color = WsoTheme.BlueBright;
            _learnModeTxt.text = _groupLearning ? (ru ? "ГРУППА" : "GROUP") : (ru ? "ВСЕ" : "ALL");
            string[] catLbls = ru ? new[] { "ФИЛЬТР: ВСЕ", "ФИЛЬТР: ВОЗДУХ", "ФИЛЬТР: ЗЕМЛЯ" } : new[] { "FILTER: ALL", "FILTER: AIR", "FILTER: GROUND" };
            int catIdx = Mathf.Clamp(_learnCatFilter, 0, 2);
            _learnCatFilterTxt.text = catLbls[catIdx];
            _learnCatFilterTxt.color = catIdx == 0 ? WsoTheme.TextSub : WsoTheme.Phosphor;
            _learnHintTxt.text = ru
                ? "КЛИК: ДЕТАЛИ  |  КОЛЕСО: СПИСОК"
                : "CLICK ROW: DETAILS  |  SCROLL: ALL";

            string[] cols = ru
                ? new[] { "ОРУЖИЕ / ЦЕЛЬ", "УГРОЗА", "ЗАЛП", "УГОЛ", "ТОЧНОСТЬ" }
                : new[] { "WEAPON / TARGET", "THREAT", "SALVO", "ARC", "HIT RATE" };
            for (int c = 0; c < 5; c++) _learnColHdrs[c].text = cols[c];

            _learnDisplayItems.Clear();
            var lrn = GetLearner?.Invoke();
            int total = 0;
            int count = 0;
            if (lrn != null)
            {
                if (_groupLearning)
                {
                    var grouped = lrn.GetGroupedWeaponRules(0);
                    total = grouped.Count;
                    for (int i = 0; i < total; i++)
                    {
                        var g = grouped[i];
                        if (!LearningCategoryMatches(_learnCatFilter, g.TopCategory)) continue;
                        var rv = GetOrCreateLearningRow(count);
                        rv.Root.SetActive(true);
                        int tot = g.TotalKills + g.TotalFails;
                        float wr = tot > 0 ? (float)g.TotalKills / tot : 0f;
                        string sub = g.RuleCount > 1
                            ? $"{ShortCatName(g.TopCategory, ru)} (+{g.RuleCount - 1})"
                            : ShortCatName(g.TopCategory, ru);
                        PopulateLearningRow(rv, ru, g.WeaponKey, sub, g.MaxAaBucket, g.BestSalvo, g.TightestAngleDeg, wr, g.TotalKills, tot);
                        _learnDisplayItems.Add(new LearningDisplayItem
                        {
                            Grouped = true,
                            Weapon = g.WeaponKey,
                            Category = g.TopCategory,
                            AaBucket = g.MaxAaBucket,
                            Salvo = g.BestSalvo,
                            ConeDeg = g.TightestAngleDeg,
                            RangeScale = 1f,
                            Kills = g.TotalKills,
                            Fails = g.TotalFails,
                            WinRate01 = wr,
                            RuleCount = g.RuleCount
                        });
                        count++;
                    }
                }
                else
                {
                    var raw = lrn.GetTopLearnedRules(0);
                    total = raw.Count;
                    for (int i = 0; i < total; i++)
                    {
                        var r = raw[i];
                        if (!LearningCategoryMatches(_learnCatFilter, r.Category)) continue;
                        var rv = GetOrCreateLearningRow(count);
                        rv.Root.SetActive(true);
                        PopulateLearningRow(rv, ru, r.Weapon, ShortCatName(r.Category, ru), r.AaBucket, r.LearnedSalvo, r.ConeDeg, r.WinRate01, r.Kills, r.Kills + r.Fails);
                        _learnDisplayItems.Add(new LearningDisplayItem
                        {
                            Grouped = false,
                            Weapon = r.Weapon,
                            Category = r.Category,
                            AaBucket = r.AaBucket,
                            Salvo = r.LearnedSalvo,
                            ConeDeg = r.ConeDeg,
                            RangeScale = r.RangeScale,
                            Kills = r.Kills,
                            Fails = r.Fails,
                            WinRate01 = r.WinRate01,
                            RuleCount = 1
                        });
                        count++;
                    }
                }
            }
            for (int i = count; i < _learnRowPool.Count; i++)
                _learnRowPool[i].Root.SetActive(false);

            _learnHdrTxt.text = count > 0
                ? (catIdx > 0
                    ? (ru ? $"МАТРИЦА · {count}/{total}" : $"MATRIX · {count}/{total}")
                    : (ru ? $"МАТРИЦА · {count}" : $"MATRIX · {count}"))
                : (ru ? "МАТРИЦА ОБУЧЕНИЯ" : "LEARNING MATRIX");
            _learnEmptyTxt.gameObject.SetActive(count == 0);
            _learnEmptyTxt.text = catIdx > 0 && total > 0
                ? (ru ? "В этом фильтре правил нет. Переключи фильтр." : "No rules in this filter. Switch the filter.")
                : (ru
                    ? $"Пока нет записей. Сделай вылет — {WsoTheme.BrandName} автоматически запомнит оптимальный залп, угол и точность."
                    : $"No combat rules yet. Fly a sortie and {WsoTheme.BrandName} will automatically tune salvo size, arc & hit rate.");
        }

        // Learning matrix filter: 0 all targets, 1 air (aircraft + incoming missiles), 2 ground.
        // Rule rows carry the category as its enum name; unknown names count as ground.
        internal static bool LearningCategoryMatches(int filter, string catName)
        {
            if (filter == 0) return true;
            bool air = Enum.TryParse<TargetCategory>(catName, out var cat) &&
                       (cat == TargetCategory.Aircraft || cat == TargetCategory.IncomingMissile);
            return filter == 1 ? air : !air;
        }

        private void RefreshPilotStatsView(bool ru)
        {
            var ps = GetPilotStats?.Invoke();
            int kills = ps != null ? ps.CareerKills : 0;
            int deaths = ps != null ? ps.CareerDeaths : 0;
            int hitPct = ps != null ? Mathf.RoundToInt(ps.CareerHitRate01 * 100f) : 0;

            _kpiVals[0].text = kills.ToString();
            _kpiVals[1].text = deaths.ToString();
            _kpiVals[2].text = hitPct + "%";
            _kpiLbls[0].text = ru ? "УНИЧТОЖЕНО" : "KILLS";
            _kpiLbls[1].text = ru ? "ПОТЕРИ" : "DEATHS";
            _kpiLbls[2].text = ru ? "ПОПАДАНИЯ" : "HIT RATE";

            var top = ps != null ? ps.GetTopWeapons(4) : null;
            int count = top != null ? top.Count : 0;
            _wStatEmptyTxt.gameObject.SetActive(count == 0);
            _wStatEmptyTxt.text = ru ? "Пока нет боевой статистики по оружию." : "No career weapon statistics yet.";

            for (int r = 0; r < 4; r++)
            {
                if (r >= count) { _wStatRowGos[r].SetActive(false); continue; }
                _wStatRowGos[r].SetActive(true);
                var row = top[r];
                int pct = Mathf.RoundToInt(row.HitRate01 * 100f);
                _wStatRows[r].text = ru
                    ? $"{WsoTheme.SanitizeAscii(row.Weapon)}  |  Пуск {row.Shots}  Уб {row.Kills}  Поп {pct}%  Сбито {row.Intercepted}"
                    : $"{WsoTheme.SanitizeAscii(row.Weapon)}  |  Shots {row.Shots}  Kills {row.Kills}  Hit {pct}%  Int {row.Intercepted}";
            }

            _nemesisTxt.text = ps != null ? WsoTheme.SanitizeAscii(ps.FormatTopNemesis(ru)) : (ru ? "ПОТЕРЬ НЕТ" : "NO DEATHS RECORDED");

            var tips = ps != null ? ps.GetCoachingTips(ru, 2) : null;
            for (int t = 0; t < 2; t++)
            {
                bool hasTip = tips != null && t < tips.Count && !string.IsNullOrEmpty(tips[t]);
                _coachTips[t].transform.parent.gameObject.SetActive(hasTip);
                if (hasTip) _coachTips[t].text = WsoTheme.SanitizeAscii(tips[t]);
            }
        }

        private static void PopulateLearningRow(
            LearningRowView rv,
            bool ru,
            string weapon,
            string sub,
            int aaBucket,
            int salvo,
            float coneDeg,
            float wr01,
            int kills,
            int total)
        {
            rv.WeaponTxt.text = WsoTheme.SanitizeAscii(weapon);
            rv.SubTxt.text = WsoTheme.SanitizeAscii(sub);

            string tLbl = WsoTheme.ThreatTierLabel(aaBucket, ru);
            Color tCol = aaBucket >= 2 ? WsoTheme.ThreatCrimson : (aaBucket == 1 ? WsoTheme.CombatAmber : WsoTheme.Phosphor);
            rv.ThreatBorder.color = tCol;
            rv.ThreatTxt.text = tLbl;
            rv.ThreatTxt.color = aaBucket >= 2 ? WsoTheme.CrimsonBright : tCol;

            int lit = salvo > 0 ? Mathf.Clamp(salvo, 1, 6) : 0;
            for (int p = 0; p < 6; p++)
                rv.Pips[p].color = p < lit ? WsoTheme.Phosphor : WsoTheme.GunmetalElev;
            rv.SalvoTxt.text = salvo > 0 ? $"{salvo}x" : "--";
            rv.SalvoTxt.color = salvo > 0 ? WsoTheme.Phosphor : WsoTheme.TextMuted;

            rv.ArcTxt.text = coneDeg >= 10f ? $"{coneDeg:0}°" : (ru ? "Люб" : "Any");
            rv.ArcTxt.color = coneDeg >= 10f ? WsoTheme.CombatAmber : WsoTheme.TextMuted;

            Color wrCol = total == 0 ? WsoTheme.TextMuted : (wr01 >= 0.65f ? WsoTheme.Phosphor : (wr01 >= 0.35f ? WsoTheme.CombatAmber : WsoTheme.ThreatCrimson));
            rv.WrFillRt.anchorMax = new Vector2(total > 0 ? Mathf.Clamp01(wr01) : 0f, 1f);
            rv.WrFillImg.color = wrCol;
            rv.WrTxt.text = total > 0 ? $"{Mathf.RoundToInt(wr01 * 100f)}% ({kills}/{total})" : "--";
            rv.WrTxt.color = wrCol == WsoTheme.ThreatCrimson ? WsoTheme.CrimsonBright : wrCol;
        }

        private void RefreshHangarReadiness(bool ru, WsoDoctrineStore store, WsoTelemetry tel, bool audioOn, float vol)
        {
            _readyHdrTxt.text = ru ? "ПРЕДПОЛЁТНАЯ ГОТОВНОСТЬ" : "PRE-FLIGHT READINESS";
            var lrn = GetLearner?.Invoke();
            int rules = lrn != null ? lrn.RuleCount : 0;

            // Chip 0: adaptive profile
            _readyLabels[0].text = ru ? "ПРОФИЛЬ ИИ" : "AI PROFILE";
            _readyValues[0].text = ru ? $"{rules} правил" : $"{rules} rules";
            _readySubs[0].text = rules > 0
                ? (ru ? "загружено, применяется" : "loaded, active")
                : (ru ? "пусто, обучится в бою" : "empty, learns in combat");
            SetReadyChip(0, rules > 0 ? WsoTheme.Phosphor : WsoTheme.TextMuted, rules > 0 ? WsoTheme.TextPrimary : WsoTheme.TextSub);

            // Chip 1: avionics audio
            _readyLabels[1].text = ru ? "ЗВУК" : "AUDIO";
            _readyValues[1].text = audioOn
                ? (ru ? $"ВКЛ {Mathf.RoundToInt(vol * 100f)}%" : $"ON {Mathf.RoundToInt(vol * 100f)}%")
                : (ru ? "ВЫКЛ" : "OFF");
            AudioSoundPack pack = GetAudioSoundPack != null ? GetAudioSoundPack() : AudioSoundPack.Tactical;
            string packName = pack == AudioSoundPack.AceCombat
                ? "ACE COMBAT"
                : (pack == AudioSoundPack.Analog ? (ru ? "АНАЛОГОВЫЙ" : "ANALOG") : (ru ? "ТАКТИЧЕСКИЙ" : "TACTICAL"));
            _readySubs[1].text = audioOn ? (ru ? "набор: " : "pack: ") + packName : (ru ? "звук выключен" : "muted");
            SetReadyChip(1, audioOn ? WsoTheme.Phosphor : WsoTheme.TextMuted, audioOn ? WsoTheme.Phosphor : WsoTheme.TextMuted);

            // Chip 2: telemetry gate
            bool telPaused = tel != null && tel.IsPaused;
            bool telForced = tel != null && tel.ForceAllow && (tel.BlockedByCheatMod || tel.BlockedByMissionSettings);
            bool otherMods = tel != null && tel.HasOtherGameplayMods;
            _readyLabels[2].text = ru ? "ТЕЛЕМЕТРИЯ" : "TELEMETRY";
            if (telForced)
            {
                _readyValues[2].text = "FORCED";
                _readySubs[2].text = ru ? "принудительная запись" : "forced recording";
                SetReadyChip(2, WsoTheme.CombatAmber, WsoTheme.AmberBright);
            }
            else if (telPaused)
            {
                _readyValues[2].text = ru ? "ПАУЗА" : "PAUSED";
                _readySubs[2].text = WsoTheme.SanitizeAscii(tel.PauseReason);
                SetReadyChip(2, WsoTheme.CombatAmber, WsoTheme.CombatAmber);
            }
            else if (otherMods)
            {
                _readyValues[2].text = ru ? "ПАУЗА" : "PAUSED";
                _readySubs[2].text = WsoTheme.SanitizeAscii(tel.FormatPublicModNotice(ru));
                SetReadyChip(2, WsoTheme.CombatAmber, WsoTheme.AmberBright);
            }
            else
            {
                _readyValues[2].text = ru ? "ГОТОВА" : "READY";
                _readySubs[2].text = ru ? "ваниль, запись в CSV" : "vanilla, CSV log";
                SetReadyChip(2, WsoTheme.Phosphor, WsoTheme.Phosphor);
            }

            // Chip 3: active preset
            string pid = GetSafePresetId(store);
            Doctrine curDoc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            _readyLabels[3].text = ru ? "ПРЕСЕТ" : "PRESET";
            _readyValues[3].text = WsoTheme.SanitizeAscii(PresetShortLabel(pid, ru));
            _readySubs[3].text = ru ? "активный профиль" : "active profile";
            SetReadyChip(3, WsoTheme.TacticalBlue, WsoTheme.TextPrimary);

            // Preset check card: what the active preset carries into this sortie
            bool builtIn = WsoDoctrineStore.IsBuiltInPreset(pid);
            bool plain = IsPlain();
            _presetHdrTxt.text = ru ? "ЧТО В ПРЕСЕТЕ ПЕРЕД ВЫЛЕТОМ" : "PRESET CHECK BEFORE SORTIE";
            _presetLineTxt.text = ru
                ? $"{WsoTheme.SanitizeAscii(PresetShortLabel(pid, true))}  ·  {(plain ? "режим" : "доктрина")}: {DoctrineShort(curDoc, true)}"
                : $"{WsoTheme.SanitizeAscii(PresetShortLabel(pid, false))}  ·  {(plain ? "mode" : "doctrine")}: {DoctrineShort(curDoc, false)}";
            _presetBadgeTxt.text = builtIn ? (ru ? "ВСТРОЕННЫЙ" : "BUILT-IN") : (ru ? "СВОЙ ПРОФИЛЬ" : "CUSTOM");
            _presetBadgeTxt.color = builtIn ? WsoTheme.TextSub : WsoTheme.BlueBright;
            _presetBadgeBd.color = builtIn ? WsoTheme.FrameMuted : WsoTheme.TacticalBlue;

            store.GetPresetCustomCounts(pid, out int cOrd, out int cSkip, out int cRange, out int cSalvo, out int cOff);
            _presetStatVals[0].text = cOrd.ToString();
            _presetStatVals[0].color = cOrd > 0 ? WsoTheme.Phosphor : WsoTheme.TextMuted;
            _presetStatVals[1].text = cSkip.ToString();
            _presetStatVals[1].color = cSkip > 0 ? WsoTheme.CombatAmber : WsoTheme.TextMuted;
            _presetStatVals[2].text = $"{cRange}/{cSalvo}";
            _presetStatVals[2].color = (cRange + cSalvo) > 0 ? WsoTheme.Phosphor : WsoTheme.TextMuted;
            _presetStatVals[3].text = cOff.ToString();
            _presetStatVals[3].color = cOff > 0 ? WsoTheme.CrimsonBright : WsoTheme.TextMuted;
            _presetStatLbls[0].text = ru ? "СВОЙ ПОРЯДОК" : "CUSTOM ORDER";
            _presetStatLbls[1].text = ru ? "ПРОПУСКИ" : "SKIPS";
            _presetStatLbls[2].text = ru ? "ДАЛЬН. / ЗАЛП" : "RANGE / SALVO";
            _presetStatLbls[3].text = ru ? "ВЫКЛЮЧЕНО" : "SWITCHED OFF";
            _presetHintTxt.text = ru
                ? "ПОРЯДОК И СБРОС: ДОКТРИНА  |  КЛАВИШИ: [?]"
                : "ORDER & RESET: DOCTRINE  |  HOTKEYS: [?]";
        }

        private void SetReadyChip(int i, Color accent, Color valueCol)
        {
            _readyDots[i].color = accent;
            _readyValues[i].color = valueCol;
            _readyBorders[i].color = new Color(accent.r, accent.g, accent.b, 0.42f);
            _readyBg[i].color = WsoTheme.CarbonVoid;
        }

        private void RefreshFlightDeck(bool ru)
        {
            _feedHdrTxt.text = ru ? $"РАДИОЖУРНАЛ БОЯ {WsoTheme.BrandName}" : $"{WsoTheme.BrandName} COMBAT RADIO FEED";
            var lrn = GetLearner?.Invoke();
            var feed = lrn != null ? lrn.RecentFeed : null;
            int fCount = feed != null ? feed.Count : 0;
            _feedEmptyTxt.gameObject.SetActive(fCount == 0);
            _feedEmptyTxt.text = ru ? "Ожидание боевых событий..." : "Awaiting combat events...";

            int start = Mathf.Max(0, fCount - 6);
            int rowIdx = 0;
            for (int i = fCount - 1; i >= start && rowIdx < 6; i--, rowIdx++)
            {
                string line = WsoTheme.SanitizeAscii(feed[i]);
                _feedLines[rowIdx].gameObject.SetActive(true);
                _feedLines[rowIdx].text = line;
                _feedLines[rowIdx].color = line.StartsWith("ADAPT", StringComparison.OrdinalIgnoreCase)
                    ? WsoTheme.CombatAmber
                    : WsoTheme.TextPrimary;
            }
            for (; rowIdx < 6; rowIdx++)
                _feedLines[rowIdx].gameObject.SetActive(false);

            _snapHdrTxt.text = ru ? "СНИМОК ПОЛЯ БОЯ" : "BATTLEFIELD SNAPSHOT";
            var adv = GetAdvisor?.Invoke();
            if (adv == null) return;
            var s = adv.Snapshot;
            string[] lbls = ru ? new[] { "ПВО", "В-В", "ОБТ", "ФЛОТ", "БАЗА", "НИЗК" } : new[] { "SAM", "AIR", "MBT", "SHIP", "BASE", "LOW" };
            int[] vals = { s.SamCount, s.AirCount, s.ArmorCount, s.ShipCount, s.BuildingCount, s.FriendlyLowAmmo };
            Color[] cols = { WsoTheme.ThreatCrimson, WsoTheme.TacticalBlue, WsoTheme.CombatAmber, WsoTheme.EwViolet, WsoTheme.TextPrimary, WsoTheme.Phosphor };
            for (int i = 0; i < 6; i++)
            {
                _snapLbls[i].text = lbls[i];
                _snapVals[i].text = vals[i].ToString();
                _snapVals[i].color = vals[i] > 0 ? (cols[i] == WsoTheme.ThreatCrimson ? WsoTheme.CrimsonBright : cols[i]) : WsoTheme.TextMuted;
            }
            _snapApplyTxt.text = ru
                ? $"ПРИМЕНИТЬ: {DoctrineShort(s.RecommendedDoctrine, true)}"
                : $"APPLY: {DoctrineShort(s.RecommendedDoctrine, false)}";
        }

        private void AttachHelpBadgesTab2()
        {
            if (_overlays == null) return;
            string[][] tipsEn =
            {
                new[] { "AUTO-FLARES", "Deploys IR flares against incoming heat-seeking missiles. Gear: Conservative / Balanced / Aggressive cadence." },
                new[] { "ECM NOTCH", "Built-in radar jammer at 90 deg to the threat radar. Gear: earlier / balanced / later firing window." },
                new[] { "LASER PD", "Intercepts missiles and nukes with aircraft lasers. Gear: target priority and aircraft-burn toggle." },
                new[] { "EW JAM POD", "Aims offensive jamming pods at enemy radars. Gear: self only / allies+self / all radars." },
                new[] { "AA RINGS", "Draws enemy SAM/AA range circles and combat heat zones on the map. Gear: what to draw." },
                new[] { "NOTCH 3D", "Shows the 90 deg break direction against a radar missile. Gear: arrow+banner / arrow only / banner only." },
                new[] { "SELF-LEARN", "Tunes salvo sizes, launch arcs and range from combat outcomes. Gear: what to apply or observe-only." },
                new[] { "TELEMETRY", "Logs vanilla combat outcomes to <mod folder>/data/combat_telemetry.csv. Gear: force recording + status." },
                new[] { "AAM INTERCEPT", "Uses air-to-air missiles against incoming missiles. Default mode is AUTO (picks per threat). Click cycles Self -> Allies+Self -> Off; gear opens all modes including AUTO with details." }
            };
            string[][] tipsRu =
            {
                new[] { "АВТО-ЛТЦ", "Выпускает ИК-ловушки по тепловым ракетам. Шестерёнка: темп Экономно / Баланс / Агрессивно." },
                new[] { "ОТВОРОТ РЭБ", "Встроенный глушитель при отвороте 90° к радару. Шестерёнка: окно срабатывания Раньше / Баланс / Позже." },
                new[] { "ЛАЗЕРНОЕ ПРО", "Сбивает ракеты и ЯБП лазером. Шестерёнка: приоритет Я/Союзники/Баланс и прожиг самолётов при 15 МДж." },
                new[] { "ПОД РЭБ", "Наводит контейнеры РЭБ на вражеские радары. Шестерёнка: Самозащита / Союз+свои / Все радары." },
                new[] { "КРУГИ ПВО", "Рисует радиусы ЗРК/ПВО и зоны боёв на карте. Шестерёнка: что именно рисовать." },
                new[] { "СТРЕЛКА 90", "Показывает направление отворота 90° от радарной ракеты. Шестерёнка: стрелка+баннер / только стрелка / только баннер." },
                new[] { "САМООБУЧЕНИЕ", "Подстраивает залп, угол и дальность по бою. Шестерёнка: что применять или режим наблюдения." },
                new[] { "ТЕЛЕМЕТРИЯ", "Пишет статистику чистой игры в <папка мода>/data/combat_telemetry.csv. Шестерёнка: принудительная запись и статус." },
                new[] { "ПЕРЕХВАТ В-В", "Ракеты В-В по входящим ракетам. Режим по умолчанию — АВТО (выбор по угрозе). Клик: Свои > Союз+свои > Выкл; шестерёнка открывает все режимы, включая АВТО." }
            };

            for (int i = 0; i < _switchTiles.Length; i++)
            {
                int idx = i;
                var tile = _switchTiles[i];
                if (tile == null || tile.Root == null) continue;
                _overlays.AttachHelpBadge(tile.Root.transform, 32f, 9f,
                    () => IsRu() ? tipsRu[idx][0] : tipsEn[idx][0],
                    () => IsRu() ? tipsRu[idx][1] : tipsEn[idx][1]);

                // Every tile has its own gear with only its own settings.
                var gear = new GameObject("GearBtn", typeof(RectTransform), typeof(Image), typeof(Button));
                gear.transform.SetParent(tile.Root.transform, false);
                var grt = gear.GetComponent<RectTransform>();
                grt.anchorMin = new Vector2(1f, 1f);
                grt.anchorMax = new Vector2(1f, 1f);
                grt.pivot = new Vector2(1f, 1f);
                grt.anchoredPosition = new Vector2(-52f, -8f);
                grt.sizeDelta = new Vector2(18f, 18f);
                var gImg = gear.GetComponent<Image>();
                gImg.sprite = WsoProceduralSprites.IconGear;
                gImg.preserveAspect = true;
                gImg.color = WsoTheme.TextSub;
                gImg.raycastTarget = true;
                var gBtn = gear.GetComponent<Button>();
                gBtn.transition = Selectable.Transition.None;
                gBtn.onClick.AddListener(() =>
                {
                    if (GetIsMpClient != null && GetIsMpClient() && !(idx >= 4 && idx <= 7)) return;
                    _overlays?.ShowTileSettings(idx);
                });
                var gTrig = gear.AddComponent<WsoHoverTrigger>();
                gTrig.OnEnter = _ => gImg.color = WsoTheme.Phosphor;
                gTrig.OnExit = () => gImg.color = WsoTheme.TextSub;
                tile.GearBtn = gear;
            }

            // Tactical stepper help badges (plain-language explanations, follow the active language).
            string[][] stepEn =
            {
                new[] { "AAM RESERVE", "How many AAMs to keep for incoming-missile intercept. 0 = no reserve; 10 = reserve up to 10 missiles." },
                new[] { "EXTRA AA SALVO", "How many extra missiles may be in flight against one AA/ship/base target. 0 = none; +3 = maximum." },
                new[] { "PRIORITY ZONE", "Radius of the priority zone placed with key 5 on the map or at the look point. Targets inside get top priority." }
            };
            string[][] stepRu =
            {
                new[] { "ЗАПАС В-В", "Сколько ракет В-В оставить на перехват входящих ракет. 0 — не резервировать; 10 — резервировать до 10 ракет." },
                new[] { "ДОП. ЗАЛП ПВО", "Сколько дополнительных ракет разрешено в воздухе по одной цели ПВО/корабля/базы. 0 — без добавки; +3 — максимум." },
                new[] { "ЗОНА ПРИОРИТЕТА", "Радиус зоны приоритета, которую ставишь клавишей 5 на карте или взглядом. Цели внутри зоны получают высокий приоритет." }
            };
            for (int i = 0; i < 3 && i < _stepperCards.Length; i++)
            {
                if (_stepperCards[i] == null) continue;
                int idx = i;
                _overlays.AttachHelpBadge(_stepperCards[i].transform, 132f, 14f,
                    () => IsRu() ? stepRu[idx][0] : stepEn[idx][0],
                    () => IsRu() ? stepRu[idx][1] : stepEn[idx][1]);
            }
        }
    }
}
