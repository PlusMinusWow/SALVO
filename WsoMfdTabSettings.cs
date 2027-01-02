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
        // TAB 3: SETTINGS / НАСТРОЙКИ + Tab 2 Help/Gear Badges
        // =====================================================================

        // Tab 3 cards are built before _overlays exists, so their "?" badges must be attached
        // post-build (same pattern as Tab 0 / Tab 2) or the null-conditional call silently drops them.
        private GameObject _sExportCard;
        private TMP_Text _sExportHdr, _sExportSub, _sExportTogTxt, _sExportOpenTxt;
        private Image _sExportTogBg, _sExportTogBd;

        private GameObject _sLabelsCard;
        private TMP_Text _sLabelsHdr, _sLabelsMilTxt, _sLabelsPlnTxt;
        private Image _sLabelsMilBg, _sLabelsMilBd, _sLabelsPlnBg, _sLabelsPlnBd;

        private TMP_Text _sStreakTxt, _sFeedTxt, _sVanillaFeedTxt, _sSensorTxt;
        private Image _sStreakBg, _sStreakBd, _sFeedBg, _sFeedBd, _sVanillaFeedBg, _sVanillaFeedBd, _sSensorBg, _sSensorBd;

        private TMP_Text _sHudPosLbl, _sHudTopTxt, _sHudBotTxt;
        private Image _sHudTopBg, _sHudTopBd, _sHudBotBg, _sHudBotBd;

        private void AttachHelpBadgesTab3()
        {
            if (_overlays == null) return;
            if (_sAccentCard != null)
                _overlays.AttachHelpBadge(_sAccentCard.transform, 14f, 12f,
                    () => IsRu() ? "АКЦЕНТ ИНТЕРФЕЙСА" : "HUD ACCENT",
                    () => IsRu() ? $"Выберите готовый цветовой токен из палитры {WsoTheme.BrandName}. Красный цвет угроз и фиолетовый РЭБ остаются семантическими." : $"Pick a preset from {WsoTheme.BrandName}'s locked 5-token palette. Threat Red and EW Violet remain semantic.");
            if (_sRetCard != null)
                _overlays.AttachHelpBadge(_sRetCard.transform, 14f, 12f,
                    () => IsRu() ? "СТИЛЬ МИРОВЫХ МЕТОК" : "WORLD RETICLE STYLE",
                    () => IsRu() ? "Форма неонового выделения целей в 3D-мире (без рамок, теней и подложек)." : "Shape of the glowing neon target lock marker in 3D space (zero outlines, zero dark pills).");
            if (_sLangCard != null)
                _overlays.AttachHelpBadge(_sLangCard.transform, 14f, 10f,
                    () => IsRu() ? "ЯЗЫК И ОБУЧЕНИЕ" : "LANGUAGE & TUTORIAL",
                    () => IsRu() ? $"Сменить язык интерфейса и в любой момент пройти короткий 6-шаговый тур по главным блокам {WsoTheme.BrandName}." : "Switch interface language or replay the 6-step interactive spotlight tutorial anytime.");
            if (_sExportCard != null)
                _overlays.AttachHelpBadge(_sExportCard.transform, 14f, 10f,
                    () => IsRu() ? "2-Й ЭКРАН / ВНЕШНИЙ MFD" : "2ND SCREEN / HARDWARE MFD",
                    () => IsRu()
                        ? "Локальный сервер (127.0.0.1:7842, по умолчанию ВЫКЛ). Откройте адрес на 2-м мониторе, планшете или USB MFD-дисплее (WinWing MIP / Thrustmaster Cougar) для живого радара и кнопок OSB."
                        : "Local-only server (127.0.0.1:7842, OFF by default). Open on a 2nd monitor, tablet, or USB LCD MFD (WinWing MIP / Thrustmaster Cougar) for a live radar and clickable OSB keys.");
            if (_sLabelsCard != null)
                _overlays.AttachHelpBadge(_sLabelsCard.transform, 14f, 10f,
                    () => IsRu() ? "СТИЛЬ НАЗВАНИЙ" : "LABEL STYLE",
                    () => IsRu()
                        ? "Авиация оставляет военные сокращения (РЭБ, ЛТЦ, ПВО, WSO). Простой режим заменяет их обычными словами."
                        : "Military keeps cockpit abbreviations (SEAD, ECM, AAM, WINCHESTER). Simple replaces them with plain everyday names.");
        }

        private void BuildTab3Settings(Transform root)
        {
            const float LeftW = 576f;
            const float RightX = 596f;
            const float RightW = 576f;

            // Left Card 1: Accent Palette (5 locked tokens)
            var acCard = CreateChamferCard(root, "AccentCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            _sAccentCard = acCard;
            WsoTheme.SetRect(acCard.GetComponent<RectTransform>(), 0f, 0f, LeftW, 136f);
            _sAccentHdr = MakeText(acCard.transform, "Hdr", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sAccentHdr.rectTransform, 16f, 10f, LeftW - 60f, 22f);

            const float AcGap = 8f;
            const float AcW = (LeftW - 32f - AcGap * 4f) / 5f;
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                var chip = CreateChamferCard(acCard.transform, "Accent_" + i, WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sAccentBg[i], out _sAccentBd[i]);
                WsoTheme.SetRect(chip.GetComponent<RectTransform>(), 16f + i * (AcW + AcGap), 42f, AcW, 74f);
                var sw = CreateSolidPanel(chip.transform, "Swatch", WsoTheme.GetAccentPrimary((HudAccentPreset)i));
                WsoTheme.SetRect(sw.GetComponent<RectTransform>(), 10f, 12f, AcW - 20f, 24f);
                _sAccentTxt[i] = MakeText(chip.transform, "Lbl", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_sAccentTxt[i].rectTransform, 4f, 44f, AcW - 8f, 22f);
                AttachClick(chip, () =>
                {
                    var p = (HudAccentPreset)idx;
                    WsoTheme.CurrentAccent = p;
                    SetAccentPreset?.Invoke(p);
                    _overlays?.ApplyAccent();
                    _audio?.PlayToggle(true);
                    _dirty = true;
                });
            }

            // Left Card 2: World Reticle Style (4 live sprite previews)
            var retCard = CreateChamferCard(root, "ReticleCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            _sRetCard = retCard;
            WsoTheme.SetRect(retCard.GetComponent<RectTransform>(), 0f, 150f, LeftW, 180f);
            _sReticleHdr = MakeText(retCard.transform, "Hdr", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sReticleHdr.rectTransform, 16f, 10f, LeftW - 60f, 22f);

            const float RG = 10f;
            const float RW = (LeftW - 32f - RG * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var card = CreateChamferCard(retCard.transform, "Ret_" + i, WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sRetBg[i], out _sRetBd[i]);
                WsoTheme.SetRect(card.GetComponent<RectTransform>(), 16f + i * (RW + RG), 44f, RW, 118f);

                Sprite previewSp = i == 0 ? WsoProceduralSprites.PreLockDiamond // overridden below with 4 corners for idx 0
                    : (i == 1 ? WsoProceduralSprites.ReticleAceBox
                    : (i == 2 ? WsoProceduralSprites.ReticleTriangle : WsoProceduralSprites.ReticleDiamond));
                if (i == 0)
                {
                    var holder = new GameObject("CornersPreview", typeof(RectTransform));
                    holder.transform.SetParent(card.transform, false);
                    var hrt = holder.GetComponent<RectTransform>();
                    hrt.anchorMin = new Vector2(0.5f, 0.5f);
                    hrt.anchorMax = new Vector2(0.5f, 0.5f);
                    hrt.pivot = new Vector2(0.5f, 0.5f);
                    hrt.anchoredPosition = new Vector2(0f, 14f);
                    hrt.sizeDelta = new Vector2(52f, 52f);
                    float[] ang = { 0f, -90f, 180f, 90f };
                    Vector2[] pos = { new Vector2(-20f, 20f), new Vector2(20f, 20f), new Vector2(20f, -20f), new Vector2(-20f, -20f) };
                    for (int c = 0; c < 4; c++)
                    {
                        var ci = WsoTheme.CreateImage(holder.transform, "C" + c, WsoProceduralSprites.BracketCorner, WsoTheme.Phosphor);
                        ci.rectTransform.sizeDelta = new Vector2(14f, 14f);
                        ci.rectTransform.anchoredPosition = pos[c];
                        ci.rectTransform.localEulerAngles = new Vector3(0f, 0f, ang[c]);
                        if (c == 0) _sRetPreview[0] = ci;
                    }
                }
                else
                {
                    _sRetPreview[i] = WsoTheme.CreateImage(card.transform, "Prev", previewSp, WsoTheme.Phosphor);
                    _sRetPreview[i].preserveAspect = true;
                    _sRetPreview[i].rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                    _sRetPreview[i].rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    _sRetPreview[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    _sRetPreview[i].rectTransform.anchoredPosition = new Vector2(0f, 14f);
                    _sRetPreview[i].rectTransform.sizeDelta = new Vector2(52f, 52f);
                }

                _sRetTxt[i] = MakeText(card.transform, "Lbl", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_sRetTxt[i].rectTransform, 4f, 84f, RW - 8f, 24f);
                AttachClick(card, () =>
                {
                    SetReticleStyle?.Invoke((MarkerReticleStyle)idx);
                    _audio?.PlayToggle(true);
                    _dirty = true;
                });
            }

            // Left Row 3: HUD Icon Legend (full width; defense settings moved to per-tile gears)
            var legendCard = CreateChamferCard(root, "IconLegendCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(legendCard.GetComponent<RectTransform>(), 0f, 344f, LeftW, 74f);
            _sLegendBtnIcon = WsoTheme.CreateImage(legendCard.transform, "Ic", WsoProceduralSprites.IconHelpQ, WsoTheme.Phosphor);
            _sLegendBtnIcon.preserveAspect = true;
            WsoTheme.SetRect(_sLegendBtnIcon.rectTransform, 14f, 23f, 28f, 28f);
            _sLegendBtnTxt = MakeText(legendCard.transform, "Lbl", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _sLegendBtnTxt.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_sLegendBtnTxt.rectTransform, 50f, 0f, LeftW - 60f, 74f);
            AttachClick(legendCard, () => _overlays?.ShowIconLegend());

            // Left Row 4: Terminology switch (Military vs Simple plain words)
            _sLabelsCard = CreateChamferCard(root, "LabelsCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_sLabelsCard.GetComponent<RectTransform>(), 0f, 432f, LeftW, 102f);
            _sLabelsHdr = MakeText(_sLabelsCard.transform, "Hdr", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sLabelsHdr.rectTransform, 16f, 10f, LeftW - 60f, 22f);

            var milBtn = CreateChamferCard(_sLabelsCard.transform, "LabelsMil", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sLabelsMilBg, out _sLabelsMilBd);
            WsoTheme.SetRect(milBtn.GetComponent<RectTransform>(), 16f, 42f, 268f, 44f);
            _sLabelsMilTxt = MakeText(milBtn.transform, "Txt", "MILITARY", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sLabelsMilTxt.rectTransform, 4f, 0f, -4f, 0f);
            AttachClick(milBtn, () =>
            {
                WsoTheme.PlainLabels = false;
                SetPlainLabels?.Invoke(false);
                _audio?.PlayClickSoft();
                _dirty = true;
            });

            var plnBtn = CreateChamferCard(_sLabelsCard.transform, "LabelsPln", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sLabelsPlnBg, out _sLabelsPlnBd);
            WsoTheme.SetRect(plnBtn.GetComponent<RectTransform>(), 292f, 42f, 268f, 44f);
            _sLabelsPlnTxt = MakeText(plnBtn.transform, "Txt", "SIMPLE", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sLabelsPlnTxt.rectTransform, 4f, 0f, -4f, 0f);
            AttachClick(plnBtn, () =>
            {
                WsoTheme.PlainLabels = true;
                SetPlainLabels?.Invoke(true);
                _audio?.PlayClickSoft();
                _dirty = true;
            });

            // Left Row 5: Combat overlays quick toggles (Streak + Kill-Feed + Vanilla Game Feed)
            var ovCard = CreateChamferCard(root, "OverlaysCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(ovCard.GetComponent<RectTransform>(), 0f, 542f, LeftW, 46f);

            var strBtn = CreateChamferCard(ovCard.transform, "StreakTog", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sStreakBg, out _sStreakBd);
            WsoTheme.SetRect(strBtn.GetComponent<RectTransform>(), 10f, 6f, 132f, 34f);
            _sStreakTxt = MakeText(strBtn.transform, "Txt", "STREAK: ON", 10.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sStreakTxt.rectTransform, 3f, 0f, -3f, 0f);
            AttachClick(strBtn, () =>
            {
                bool cur = GetShowCombatStreak == null || GetShowCombatStreak();
                SetShowCombatStreak?.Invoke(!cur);
                _audio?.PlayToggle(!cur);
                _dirty = true;
            });

            var kfBtn = CreateChamferCard(ovCard.transform, "FeedTog", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sFeedBg, out _sFeedBd);
            WsoTheme.SetRect(kfBtn.GetComponent<RectTransform>(), 150f, 6f, 132f, 34f);
            _sFeedTxt = MakeText(kfBtn.transform, "Txt", "KILLFEED: ON", 10.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sFeedTxt.rectTransform, 3f, 0f, -3f, 0f);
            AttachClick(kfBtn, () =>
            {
                bool cur = GetShowKillFeed == null || GetShowKillFeed();
                SetShowKillFeed?.Invoke(!cur);
                _audio?.PlayToggle(!cur);
                _dirty = true;
            });

            var vfBtn = CreateChamferCard(ovCard.transform, "VanillaFeedTog", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sVanillaFeedBg, out _sVanillaFeedBd);
            WsoTheme.SetRect(vfBtn.GetComponent<RectTransform>(), 290f, 6f, 132f, 34f);
            _sVanillaFeedTxt = MakeText(vfBtn.transform, "Txt", "GAME FEED: ON", 10.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sVanillaFeedTxt.rectTransform, 3f, 0f, -3f, 0f);
            AttachClick(vfBtn, () =>
            {
                bool hideCur = GetHideVanillaKillFeed != null && GetHideVanillaKillFeed();
                SetHideVanillaKillFeed?.Invoke(!hideCur);
                _audio?.PlayToggle(hideCur);
                _dirty = true;
            });

            var srBtn = CreateChamferCard(ovCard.transform, "SensorRingsTog", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sSensorBg, out _sSensorBd);
            WsoTheme.SetRect(srBtn.GetComponent<RectTransform>(), 430f, 6f, 136f, 34f);
            _sSensorTxt = MakeText(srBtn.transform, "Txt", "SENSOR: ON", 10.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sSensorTxt.rectTransform, 3f, 0f, -3f, 0f);
            AttachClick(srBtn, () =>
            {
                bool cur = GetShowOwnSensorRings == null || GetShowOwnSensorRings();
                SetShowOwnSensorRings?.Invoke(!cur);
                _audio?.PlayToggle(!cur);
                _dirty = true;
            });

            // Brand & author line below OverlaysCard (y=592, h=24 fits cleanly inside ContentH=616)
            var authorSig = MakeText(root, "AuthorSig",
                $"{WsoTheme.BrandName} {WsoTheme.VersionTag}  //  {WsoTheme.AuthorTag}",
                WsoTheme.FontMicro, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            WsoTheme.SetRect(authorSig.rectTransform, 4f, 592f, LeftW - 8f, 24f);

            // Right Card 1: Language & Quick Tutorial (y=0, h=126)
            var langCard = CreateChamferCard(root, "LangCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            _sLangCard = langCard;
            WsoTheme.SetRect(langCard.GetComponent<RectTransform>(), RightX, 0f, RightW, 126f);
            _sLangHdr = MakeText(langCard.transform, "Hdr", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sLangHdr.rectTransform, 16f, 8f, RightW - 60f, 22f);

            var enBtn = CreateChamferCard(langCard.transform, "LangEN", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sLangEnBg, out _sLangEnBd);
            WsoTheme.SetRect(enBtn.GetComponent<RectTransform>(), 16f, 36f, 268f, 34f);
            _sLangEnTxt = MakeText(enBtn.transform, "Txt", "ENGLISH", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sLangEnTxt.rectTransform, 0f, 0f, 0f, 0f);
            AttachClick(enBtn, () => { SetLanguage?.Invoke(Language.English); _audio?.PlayClickSoft(); _dirty = true; });

            var ruBtn = CreateChamferCard(langCard.transform, "LangRU", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sLangRuBg, out _sLangRuBd);
            WsoTheme.SetRect(ruBtn.GetComponent<RectTransform>(), 292f, 36f, 268f, 34f);
            _sLangRuTxt = MakeText(ruBtn.transform, "Txt", "\u0420\u0423\u0421\u0421\u041A\u0418\u0419", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sLangRuTxt.rectTransform, 0f, 0f, 0f, 0f);
            AttachClick(ruBtn, () => { SetLanguage?.Invoke(Language.Russian); _audio?.PlayClickSoft(); _dirty = true; });

            var tourBtn = CreateChamferCard(langCard.transform, "TourBtn", WsoTheme.PhosphorWash, WsoTheme.Phosphor, out _, out _);
            WsoTheme.SetRect(tourBtn.GetComponent<RectTransform>(), 16f, 78f, RightW - 32f, 36f);
            _sTourBtnTxt = MakeText(tourBtn.transform, "Txt", "", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sTourBtnTxt.rectTransform, 8f, 0f, -8f, 0f);
            AttachClick(tourBtn, () => _overlays?.StartTutorial(true));

            // Right Card 2: hint about top menu (audio/effects/telemetry live there now)
            var hintCard = CreateChamferCard(root, "TopMenuHintCard", WsoTheme.GunmetalCard, WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(hintCard.GetComponent<RectTransform>(), RightX, 136f, RightW, 116f);
            _sHintHdr = MakeText(hintCard.transform, "Hdr", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sHintHdr.rectTransform, 16f, 10f, RightW - 60f, 22f);
            _sHintBody = MakeText(hintCard.transform, "Body", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            _sHintBody.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_sHintBody.rectTransform, 16f, 38f, RightW - 32f, 70f);

            // Right Card 3: Danger Zone (y=264, h=106, confirmed resets)
            var dngCard = CreateChamferCard(root, "DangerCard", WsoTheme.GunmetalCard, WsoTheme.ThreatCrimson, out _, out _);
            WsoTheme.SetRect(dngCard.GetComponent<RectTransform>(), RightX, 264f, RightW, 106f);
            _sDangerHdr = MakeText(dngCard.transform, "Hdr", "", 13f, WsoTheme.CrimsonBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sDangerHdr.rectTransform, 16f, 8f, RightW - 60f, 22f);

            var rLrnBtn = CreateChamferCard(dngCard.transform, "ResetLearn", WsoTheme.CrimsonWash, WsoTheme.ThreatCrimson, out _, out _);
            WsoTheme.SetRect(rLrnBtn.GetComponent<RectTransform>(), 16f, 40f, 268f, 50f);
            _sResetLearnTxt = MakeText(rLrnBtn.transform, "Txt", "", 12f, WsoTheme.CrimsonBright, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sResetLearnTxt.rectTransform, 6f, 0f, -6f, 0f);
            AttachClick(rLrnBtn, () =>
            {
                bool ru = IsRu();
                _overlays?.ShowConfirm(
                    ru ? "СБРОСИТЬ ОБУЧЕНИЕ?" : "RESET ADAPTIVE PROFILE?",
                    ru ? "Удалить все выученные размеры залпов, углы и дистанции? Это действие необратимо." : "Erase all learned salvo sizes, launch arcs, and range scales? This cannot be undone.",
                    ru ? "СБРОСИТЬ" : "RESET", ru ? "ОТМЕНА" : "CANCEL", WsoTheme.ThreatCrimson,
                    () => { GetLearner?.Invoke()?.ResetProfile(); _dirty = true; });
            });

            var rStBtn = CreateChamferCard(dngCard.transform, "ResetStats", WsoTheme.CrimsonWash, WsoTheme.ThreatCrimson, out _, out _);
            WsoTheme.SetRect(rStBtn.GetComponent<RectTransform>(), 292f, 40f, 268f, 50f);
            _sResetStatsTxt = MakeText(rStBtn.transform, "Txt", "", 12f, WsoTheme.CrimsonBright, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sResetStatsTxt.rectTransform, 6f, 0f, -6f, 0f);
            AttachClick(rStBtn, () =>
            {
                bool ru = IsRu();
                _overlays?.ShowConfirm(
                    ru ? "СБРОСИТЬ СТАТИСТИКУ?" : "RESET PILOT STATS?",
                    ru ? "Удалить всю статистику вылетов, попаданий и убийств? Это действие необратимо." : "Clear all recorded career kills, deaths, shots, and hit rates? This cannot be undone.",
                    ru ? "СБРОСИТЬ" : "RESET", ru ? "ОТМЕНА" : "CANCEL", WsoTheme.ThreatCrimson,
                    () => { GetPilotStats?.Invoke()?.ResetCareer(); _dirty = true; });
            });

            // Right Card 3: MFD interface scale (80-120%) + learned-rules save stamp.
            var uiCard = CreateChamferCard(root, "UiScaleCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(uiCard.GetComponent<RectTransform>(), RightX, 384f, RightW, 120f);
            _sUiHdr = MakeText(uiCard.transform, "Hdr", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sUiHdr.rectTransform, 16f, 10f, RightW - 280f, 22f);

            _sUiScaleLbl = MakeText(uiCard.transform, "ScaleLbl", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sUiScaleLbl.rectTransform, 16f, 44f, RightW - 200f, 30f);

            var scDec = CreateHoldRepeatButton(uiCard.transform, "ScaleDec", 32f, 30f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => StepMfdScale(-5));
            WsoTheme.SetRect(scDec.GetComponent<RectTransform>(), RightW - 168f, 44f, 32f, 30f);
            var scDecIc = WsoTheme.CreateImage(scDec.transform, "Ic", WsoProceduralSprites.IconMinus, WsoTheme.TextPrimary);
            scDecIc.preserveAspect = true;
            scDecIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            scDecIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            scDecIc.rectTransform.sizeDelta = new Vector2(12f, 12f);

            _sUiScaleVal = MakeText(uiCard.transform, "ScaleVal", "100%", 13f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_sUiScaleVal.rectTransform, RightW - 132f, 44f, 64f, 30f);

            var scInc = CreateHoldRepeatButton(uiCard.transform, "ScaleInc", 32f, 30f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () => StepMfdScale(5));
            WsoTheme.SetRect(scInc.GetComponent<RectTransform>(), RightW - 64f, 44f, 32f, 30f);
            var scIncIc = WsoTheme.CreateImage(scInc.transform, "Ic", WsoProceduralSprites.IconPlus, WsoTheme.TextPrimary);
            scIncIc.preserveAspect = true;
            scIncIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            scIncIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            scIncIc.rectTransform.sizeDelta = new Vector2(12f, 12f);

            _sUiStampTxt = MakeText(uiCard.transform, "Stamp", "", 11f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineRight, FontStyles.Normal);
            SetTopRight(_sUiStampTxt.rectTransform, 16f, 10f, 240f, 22f);

            // Combat HUD mode toggle: Native 3D HUD/visor vs classic bottom 2D bar
            _sHudPosLbl = MakeText(uiCard.transform, "HudPosLbl", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sHudPosLbl.rectTransform, 16f, 80f, 240f, 28f);

            var hudTopBtn = CreateChamferCard(uiCard.transform, "HudPosTop", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sHudTopBg, out _sHudTopBd);
            WsoTheme.SetRect(hudTopBtn.GetComponent<RectTransform>(), RightW - 196f, 80f, 88f, 28f);
            _sHudTopTxt = MakeText(hudTopBtn.transform, "Txt", "3D HUD", 11.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sHudTopTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(hudTopBtn, () =>
            {
                WsoTheme.HudAtTop = true;
                SetHudAtTop?.Invoke(true);
                _audio?.PlayClickSoft();
                _dirty = true;
            });

            var hudBotBtn = CreateChamferCard(uiCard.transform, "HudPosBot", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sHudBotBg, out _sHudBotBd);
            WsoTheme.SetRect(hudBotBtn.GetComponent<RectTransform>(), RightW - 102f, 80f, 86f, 28f);
            _sHudBotTxt = MakeText(hudBotBtn.transform, "Txt", "2D BAR", 11.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sHudBotTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(hudBotBtn, () =>
            {
                WsoTheme.HudAtTop = false;
                SetHudAtTop?.Invoke(false);
                _audio?.PlayClickSoft();
                _dirty = true;
            });

            // Right Card 5: Opt-in 2nd-Screen / Hardware MFD Export (127.0.0.1:7842)
            _sExportCard = CreateChamferCard(root, "MfdExportCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_sExportCard.GetComponent<RectTransform>(), RightX, 518f, RightW, 98f);
            _sExportHdr = MakeText(_sExportCard.transform, "Hdr", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_sExportHdr.rectTransform, 16f, 10f, RightW - 56f, 20f);
            _sExportSub = MakeText(_sExportCard.transform, "Sub", "", 11f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            WsoTheme.SetRect(_sExportSub.rectTransform, 16f, 32f, RightW - 220f, 52f);
            _sExportSub.textWrappingMode = TextWrappingModes.Normal;

            var exTog = CreateChamferCard(_sExportCard.transform, "ExportTog", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _sExportTogBg, out _sExportTogBd);
            SetTopRight(exTog.GetComponent<RectTransform>(), 116f, 40f, 90f, 38f);
            _sExportTogTxt = MakeText(exTog.transform, "Txt", "OFF", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sExportTogTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(exTog, () =>
            {
                bool cur = GetMfdExportEnabled != null && GetMfdExportEnabled();
                SetMfdExportEnabled?.Invoke(!cur);
                _audio?.PlayToggle(!cur);
                _dirty = true;
            });

            var exOpen = CreateChamferCard(_sExportCard.transform, "ExportOpen", WsoTheme.GunmetalElev, WsoTheme.TacticalBlue, out _, out _);
            SetTopRight(exOpen.GetComponent<RectTransform>(), 16f, 40f, 92f, 38f);
            _sExportOpenTxt = MakeText(exOpen.transform, "Txt", "OPEN", 12f, WsoTheme.BlueBright, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_sExportOpenTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(exOpen, () =>
            {
                if (GetMfdExportEnabled != null && !GetMfdExportEnabled())
                {
                    SetMfdExportEnabled?.Invoke(true);
                    _dirty = true;
                }
                string url = GetMfdExportUrl != null ? GetMfdExportUrl() : WsoMfdCompanionServer.Url;
                try { Application.OpenURL(url); } catch { }
                _audio?.PlayClickSoft();
            });
        }

        private void StepMfdScale(int delta)
        {
            int cur = GetMfdScale != null ? GetMfdScale() : 100;
            int next = Mathf.Clamp(cur + delta, 80, 120);
            if (next == cur) return;
            SetMfdScale?.Invoke(next);
            _audio?.PlayClickSoft();
            _dirty = true;
        }

        private static string RulesWord(int n)
        {
            int m10 = n % 10, m100 = n % 100;
            if (m10 == 1 && m100 != 11) return "правило";
            if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return "правила";
            return "правил";
        }

        private void RefreshTab3Settings(bool ru)
        {
            HudAccentPreset ap = GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor;
            Color acc = WsoTheme.GetAccentPrimary(ap);
            Color wash = WsoTheme.GetAccentWash(ap);
            Color worldAcc = WsoTheme.GetAccentWorld(ap);
            MarkerReticleStyle rs = GetReticleStyle != null ? GetReticleStyle() : MarkerReticleStyle.Brackets;

            _sAccentHdr.text = ru ? "ЦВЕТОВОЙ АКЦЕНТ (ТОКЕНЫ ПАЛИТРЫ)" : "HUD ACCENT PRESET (PALETTE TOKENS)";
            string[] acNames = ru
                ? new[] { "ЗЕЛЁНЫЙ", "ЯНТАРЬ", "СИНИЙ", "КРАСНЫЙ", "ФИОЛЕТ" }
                : new[] { "PHOSPHOR", "AMBER", "ICE BLUE", "CRIMSON", "VIOLET" };
            for (int i = 0; i < 5; i++)
            {
                bool sel = (int)ap == i;
                Color c = WsoTheme.GetAccentPrimary((HudAccentPreset)i);
                _sAccentBg[i].color = sel ? WsoTheme.GetAccentWash((HudAccentPreset)i) : WsoTheme.CarbonVoid;
                _sAccentBd[i].color = sel ? c : WsoTheme.FrameMuted;
                _sAccentTxt[i].text = acNames[i];
                _sAccentTxt[i].color = sel ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }

            _sReticleHdr.text = ru ? "СТИЛЬ МИРОВЫХ МЕТОК ЗАХВАТА" : "WORLD TARGET RETICLE STYLE";
            string[] rNames = ru
                ? new[] { "СКОБКИ", "КВАДРАТ", "ТРЕУГОЛЬНИК", "РОМБ" }
                : new[] { "BRACKETS", "ACE BOX", "TRIANGLE", "DIAMOND" };
            for (int i = 0; i < 4; i++)
            {
                bool sel = (int)rs == i;
                _sRetBg[i].color = sel ? wash : WsoTheme.CarbonVoid;
                _sRetBd[i].color = sel ? acc : WsoTheme.FrameMuted;
                _sRetTxt[i].text = rNames[i];
                _sRetTxt[i].color = sel ? WsoTheme.TextPrimary : WsoTheme.TextSub;
                if (_sRetPreview[i] != null)
                {
                    if (i == 0 && _sRetPreview[0].transform.parent != null)
                    {
                        var imgs = _sRetPreview[0].transform.parent.GetComponentsInChildren<Image>(true);
                        for (int k = 0; k < imgs.Length; k++) imgs[k].color = sel ? worldAcc : WsoTheme.TextSub;
                    }
                    else
                    {
                        _sRetPreview[i].color = sel ? worldAcc : WsoTheme.TextSub;
                    }
                }
            }

            bool plain = IsPlain();
            if (_sLegendBtnIcon != null) _sLegendBtnIcon.color = acc;
            if (_sLegendBtnTxt != null)
            {
                string subHex = ColorUtility.ToHtmlStringRGB(WsoTheme.TextSub);
                _sLegendBtnTxt.text = ru
                    ? (plain
                        ? "ЛЕГЕНДА ИКОНОК\n<color=#" + subHex + ">Подсказки значков на экране</color>"
                        : "ЛЕГЕНДА ИКОНОК\n<color=#" + subHex + ">Статусы WSO и защиты</color>")
                    : (plain
                        ? "ICON GUIDE\n<color=#" + subHex + ">Screen icon explanations</color>"
                        : "HUD ICON LEGEND\n<color=#" + subHex + ">Intent & defense symbols</color>");
            }

            if (_sLabelsHdr != null)
            {
                _sLabelsHdr.text = ru ? "СТИЛЬ НАЗВАНИЙ (ТЕРМИНЫ)" : "LABEL STYLE (TERMINOLOGY)";
                _sLabelsMilTxt.text = ru ? "АВИАЦИЯ" : "MILITARY";
                _sLabelsPlnTxt.text = ru ? "ПРОСТОЙ" : "SIMPLE";
                _sLabelsMilBg.color = !plain ? wash : WsoTheme.CarbonVoid;
                _sLabelsMilBd.color = !plain ? acc : WsoTheme.FrameMuted;
                _sLabelsMilTxt.color = !plain ? WsoTheme.TextPrimary : WsoTheme.TextSub;
                _sLabelsPlnBg.color = plain ? wash : WsoTheme.CarbonVoid;
                _sLabelsPlnBd.color = plain ? acc : WsoTheme.FrameMuted;
                _sLabelsPlnTxt.color = plain ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }

            if (_sStreakTxt != null)
            {
                bool stOn = GetShowCombatStreak == null || GetShowCombatStreak();
                _sStreakBg.color = stOn ? wash : WsoTheme.CarbonVoid;
                _sStreakBd.color = stOn ? acc : WsoTheme.FrameMuted;
                _sStreakTxt.text = ru ? (stOn ? "\u0421\u0422\u0420\u0418\u041A: \u0412\u041A\u041B" : "\u0421\u0422\u0420\u0418\u041A: \u0412\u042B\u041A\u041B") : (stOn ? "STREAK: ON" : "STREAK: OFF");
                _sStreakTxt.color = stOn ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }
            if (_sFeedTxt != null)
            {
                bool kfOn = GetShowKillFeed == null || GetShowKillFeed();
                _sFeedBg.color = kfOn ? wash : WsoTheme.CarbonVoid;
                _sFeedBd.color = kfOn ? acc : WsoTheme.FrameMuted;
                _sFeedTxt.text = ru ? (kfOn ? "\u041A\u0418\u041B\u041B\u0424\u0418\u0414: \u0412\u041A\u041B" : "\u041A\u0418\u041B\u041B\u0424\u0418\u0414: \u0412\u042B\u041A\u041B") : (kfOn ? "KILLFEED: ON" : "KILLFEED: OFF");
                _sFeedTxt.color = kfOn ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }
            if (_sVanillaFeedTxt != null)
            {
                bool gameFeedOn = GetHideVanillaKillFeed == null || !GetHideVanillaKillFeed();
                _sVanillaFeedBg.color = gameFeedOn ? wash : WsoTheme.CarbonVoid;
                _sVanillaFeedBd.color = gameFeedOn ? acc : WsoTheme.FrameMuted;
                _sVanillaFeedTxt.text = ru ? (gameFeedOn ? "\u0418\u0413\u0420. \u0424\u0418\u0414: \u0412\u041A\u041B" : "\u0418\u0413\u0420. \u0424\u0418\u0414: \u0412\u042B\u041A\u041B") : (gameFeedOn ? "GAME FEED: ON" : "GAME FEED: OFF");
                _sVanillaFeedTxt.color = gameFeedOn ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }

            if (_sSensorTxt != null)
            {
                bool srOn = GetShowOwnSensorRings == null || GetShowOwnSensorRings();
                _sSensorBg.color = srOn ? wash : WsoTheme.CarbonVoid;
                _sSensorBd.color = srOn ? acc : WsoTheme.FrameMuted;
                _sSensorTxt.text = ru ? (srOn ? "ОБЗОР: ВКЛ" : "ОБЗОР: ВЫКЛ") : (srOn ? "SENSOR: ON" : "SENSOR: OFF");
                _sSensorTxt.color = srOn ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }

            _sHintHdr.text = ru ? "СПРАВКА ПО УПРАВЛЕНИЮ" : "CONTROLS REFERENCE";
            _sHintBody.text = ru
                ? (plain
                    ? "ЗВУК / FX: кнопка [ЗВУК]   |   ЗАЩИТА: ШЕСТЕРЁНКА\n[2] АВТО  [3] КОЛЕСО  [4] ПРЕСЕТ  [5] ЗОНА  [6] ОКНО"
                    : "ЗВУК / FX: OSB [ЗВУК]   |   ЗАЩИТА: ШЕСТЕРЁНКА\n[2] БОЙ  [3] КОЛЕСО  [4] ПРЕСЕТ  [5] ЗОНА  [6] MFD")
                : (plain
                    ? "SOUND / FX: [SOUND] KEY   |   DEFENSE: GEAR ICON\n[2] AUTO  [3] WHEEL  [4] PRESET  [5] ZONE  [6] PANEL"
                    : "AUDIO / FX: [AUDIO] OSB   |   DEFENSE: GEAR ICON\n[2] ARM  [3] WHEEL  [4] PRESET  [5] ZONE  [6] MFD");

            _sLangHdr.text = ru ? "ЯЗЫК И ОБУЧЕНИЕ" : "LANGUAGE & ONBOARDING";
            _sLangEnBg.color = !ru ? wash : WsoTheme.CarbonVoid;
            _sLangEnBd.color = !ru ? acc : WsoTheme.FrameMuted;
            _sLangRuBg.color = ru ? wash : WsoTheme.CarbonVoid;
            _sLangRuBd.color = ru ? acc : WsoTheme.FrameMuted;
            _sTourBtnTxt.text = ru ? "ПРОЙТИ ОБУЧЕНИЕ ЗАНОВО (6 ШАГОВ)" : "REPLAY QUICK TUTORIAL (6 STEPS)";

            _sDangerHdr.text = ru ? "ОПАСНАЯ ЗОНА (С ПОДТВЕРЖДЕНИЕМ)" : "DANGER ZONE (CONFIRMED)";
            _sResetLearnTxt.text = ru ? "СБРОСИТЬ ПРОФИЛЬ ОБУЧЕНИЯ" : "RESET ADAPTIVE PROFILE";
            _sResetStatsTxt.text = ru ? "СБРОСИТЬ СТАТИСТИКУ ПИЛОТА" : "RESET PILOT STATS";

            int curScale = GetMfdScale != null ? GetMfdScale() : 100;
            _sUiHdr.text = ru ? "ИНТЕРФЕЙС MFD И ПРОФИЛЬ" : "MFD INTERFACE & PROFILE";
            _sUiScaleLbl.text = ru ? "МАСШТАБ ИНТЕРФЕЙСА (80-120%)" : "INTERFACE SCALE (80-120%)";
            _sUiScaleVal.text = curScale + "%";
            _sUiScaleVal.color = curScale == 100 ? WsoTheme.TextPrimary : WsoTheme.Phosphor;

            if (_sHudPosLbl != null)
            {
                bool hudTop = GetHudAtTop != null ? GetHudAtTop() : WsoTheme.HudAtTop;
                _sHudPosLbl.text = ru ? "РЕЖИМ HUD В БОЮ" : "COMBAT HUD MODE";
                _sHudTopTxt.text = ru ? "3D ХУД" : "3D HUD";
                _sHudBotTxt.text = ru ? "2D ПЛАШКА" : "2D BAR";
                _sHudTopBg.color = hudTop ? wash : WsoTheme.CarbonVoid;
                _sHudTopBd.color = hudTop ? acc : WsoTheme.FrameMuted;
                _sHudTopTxt.color = hudTop ? WsoTheme.TextPrimary : WsoTheme.TextSub;
                _sHudBotBg.color = !hudTop ? wash : WsoTheme.CarbonVoid;
                _sHudBotBd.color = !hudTop ? acc : WsoTheme.FrameMuted;
                _sHudBotTxt.color = !hudTop ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }

            var lrn = GetLearner?.Invoke();
            int rules = lrn != null ? lrn.RuleCount : 0;
            if (lrn == null) _sUiStampTxt.text = "";
            else if (lrn.LastSaveTimeLocal == default(System.DateTime))
                _sUiStampTxt.text = ru ? $"{rules} {RulesWord(rules)} · ещё не сохранено" : $"{rules} rules · not saved yet";
            else
                _sUiStampTxt.text = ru
                    ? $"{rules} {RulesWord(rules)} · сохранено {lrn.LastSaveTimeLocal:HH:mm}"
                    : $"{rules} rules · saved {lrn.LastSaveTimeLocal:HH:mm}";

            if (_sExportHdr != null)
            {
                bool expOn = GetMfdExportEnabled != null && GetMfdExportEnabled();
                _sExportHdr.text = ru ? "2-Й ЭКРАН / ВНЕШНИЙ MFD" : "2ND SCREEN / MFD EXPORT";
                _sExportSub.text = ru
                    ? "127.0.0.1:7842 - 2-й монитор, WinWing / Thrustmaster USB MFD"
                    : "127.0.0.1:7842 - 2nd monitor, WinWing / Cougar USB MFD";
                _sExportTogBg.color = expOn ? wash : WsoTheme.CarbonVoid;
                _sExportTogBd.color = expOn ? acc : WsoTheme.FrameMuted;
                _sExportTogTxt.text = expOn ? (ru ? "ВКЛ" : "ON") : (ru ? "ВЫКЛ" : "OFF");
                _sExportTogTxt.color = expOn ? acc : WsoTheme.TextSub;
                _sExportOpenTxt.text = ru ? "ОТКРЫТЬ" : "OPEN";
            }
        }
    }
}
