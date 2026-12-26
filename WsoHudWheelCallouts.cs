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
        private void BuildThreatEdgePulse(Transform canvasRoot)
        {
            _edgePulseRoot = new GameObject("SALVO_ThreatEdges", typeof(RectTransform));
            _edgePulseRoot.transform.SetParent(canvasRoot, false);
            var rt = _edgePulseRoot.GetComponent<RectTransform>();
            StretchFill(rt, 0f, 0f, 0f, 0f);

            const float EdgePx = 28f;
            Sprite hSp = WsoProceduralSprites.EdgeGlowStrip;
            Sprite vSp = WsoProceduralSprites.EdgeGlowStripV;

            // 0: Left edge
            var left = WsoTheme.CreateImage(_edgePulseRoot.transform, "EdgeLeft", hSp, WsoTheme.ThreatCrimson);
            left.raycastTarget = false;
            var lrt = left.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f); lrt.anchoredPosition = Vector2.zero;
            lrt.sizeDelta = new Vector2(EdgePx, 0f);
            _edgeCorners[0] = left;

            // 1: Right edge (mirrored horizontally)
            var right = WsoTheme.CreateImage(_edgePulseRoot.transform, "EdgeRight", hSp, WsoTheme.ThreatCrimson);
            right.raycastTarget = false;
            var rrt = right.rectTransform;
            rrt.anchorMin = new Vector2(1f, 0f); rrt.anchorMax = new Vector2(1f, 1f);
            rrt.pivot = new Vector2(0f, 0.5f); rrt.anchoredPosition = Vector2.zero;
            rrt.sizeDelta = new Vector2(EdgePx, 0f);
            rrt.localScale = new Vector3(-1f, 1f, 1f);
            _edgeCorners[1] = right;

            // 2: Top edge
            var top = WsoTheme.CreateImage(_edgePulseRoot.transform, "EdgeTop", vSp, WsoTheme.ThreatCrimson);
            top.raycastTarget = false;
            var trt = top.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f); trt.anchoredPosition = Vector2.zero;
            trt.sizeDelta = new Vector2(0f, EdgePx);
            _edgeCorners[2] = top;

            // 3: Bottom edge (mirrored vertically)
            var bot = WsoTheme.CreateImage(_edgePulseRoot.transform, "EdgeBot", vSp, WsoTheme.ThreatCrimson);
            bot.raycastTarget = false;
            var brt = bot.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(1f, 0f);
            brt.pivot = new Vector2(0.5f, 1f); brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(0f, EdgePx);
            brt.localScale = new Vector3(1f, -1f, 1f);
            _edgeCorners[3] = bot;

            _edgePulseRoot.SetActive(false);
        }

        private void BuildNotchAndThreatBanner(Transform canvasRoot)
        {
            // Orbiting 3D Notch Chevron
            _notchObj = new GameObject("SALVO_NotchVector", typeof(RectTransform));
            _notchObj.transform.SetParent(canvasRoot, false);
            _notchRt = _notchObj.GetComponent<RectTransform>();
            _notchRt.anchorMin = new Vector2(0.5f, 0.5f);
            _notchRt.anchorMax = new Vector2(0.5f, 0.5f);
            _notchRt.pivot = new Vector2(0.5f, 0.5f);
            _notchRt.sizeDelta = new Vector2(26f, 26f);

            var chev = WsoTheme.CreateImage(_notchObj.transform, "Chevron", WsoProceduralSprites.NotchChevron, WsoTheme.WorldCrimson);
            StretchFill(chev.rectTransform, 0f, 0f, 0f, 0f);

            // Unrotated upright degree readout sibling under canvasRoot so it never rotates upside-down
            _notchDegText = TrackText(WsoTheme.CreateText(canvasRoot, "SALVO_NotchDeg", "0\u00B0", WsoTheme.FontMicro, WsoTheme.WorldCrimson, TextAlignmentOptions.Center, _font));
            _notchDegText.textWrappingMode = TextWrappingModes.NoWrap;
            _notchDegText.fontStyle = FontStyles.Bold;
            _notchDegRt = _notchDegText.rectTransform;
            _notchDegRt.anchorMin = new Vector2(0.5f, 0.5f);
            _notchDegRt.anchorMax = new Vector2(0.5f, 0.5f);
            _notchDegRt.pivot = new Vector2(0.5f, 0.5f);
            _notchDegRt.sizeDelta = new Vector2(56f, 20f);
            _notchDegText.gameObject.SetActive(false);

            _notchObj.SetActive(false);

            // Borderless bottom-perimeter Threat / Notch Annunciator (left of bottom bar, clears minimap & sky)
            _threatBanner = new GameObject("SALVO_ThreatBanner", typeof(RectTransform));
            _threatBanner.transform.SetParent(canvasRoot, false);
            var tbRt = _threatBanner.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0.5f, 0f);
            tbRt.anchorMax = new Vector2(0.5f, 0f);
            tbRt.pivot = new Vector2(1f, 0f);
            tbRt.anchoredPosition = new Vector2(-253f, 22f);
            tbRt.sizeDelta = new Vector2(244f, 22f);

            // Dark glass backing placed first (behind accent/text) so neon annunciators stay crisp over bright clouds.
            // ZERO shadow / outline: pure sliced glass only.
            var tbGlass = WsoTheme.CreateImage(_threatBanner.transform, "GlassBack", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.68f), false, Image.Type.Sliced);
            StretchFill(tbGlass.rectTransform, 0f, 0f, 0f, 0f);
            tbGlass.raycastTarget = false;

            _threatBannerBorder = WsoTheme.CreateImage(_threatBanner.transform, "AccentR", WsoProceduralSprites.Solid, WsoTheme.WorldCrimson);
            var tbAccRt = _threatBannerBorder.rectTransform;
            tbAccRt.anchorMin = new Vector2(1f, 0f);
            tbAccRt.anchorMax = new Vector2(1f, 1f);
            tbAccRt.pivot = new Vector2(1f, 0.5f);
            tbAccRt.anchoredPosition = Vector2.zero;
            tbAccRt.sizeDelta = new Vector2(2f, 0f);

            _threatBannerText = TrackText(WsoTheme.CreateText(_threatBanner.transform, "Txt", "", WsoTheme.FontMicro, WsoTheme.WorldCrimson, TextAlignmentOptions.MidlineRight, _font));
            _threatBannerText.textWrappingMode = TextWrappingModes.NoWrap;
            _threatBannerText.fontStyle = FontStyles.Bold;
            _threatBannerText.characterSpacing = 0.6f;
            StretchFill(_threatBannerText.rectTransform, 0f, 0f, -8f, 0f);

            _threatBanner.SetActive(false);
        }

        private void BuildMainMenuButton(Transform canvasRoot)
        {
            _menuButton = new GameObject("SALVO_MenuButton", typeof(RectTransform), typeof(Image), typeof(Button));
            _menuButton.transform.SetParent(canvasRoot, false);
            var rt = _menuButton.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-20f, 18f);
            rt.sizeDelta = new Vector2(158f, 32f);

            var bg = _menuButton.GetComponent<Image>();
            bg.sprite = WsoProceduralSprites.ChamferFill6;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(WsoTheme.CarbonGlass.r, WsoTheme.CarbonGlass.g, WsoTheme.CarbonGlass.b, 0.92f);
            bg.raycastTarget = true;

            _menuBtnBorder = WsoTheme.CreateImage(_menuButton.transform, "Border", WsoProceduralSprites.ChamferBorder6, WsoTheme.FrameMuted, false, Image.Type.Sliced);
            StretchFill(_menuBtnBorder.rectTransform, 0f, 0f, 0f, 0f);

            _menuBtnLed = WsoTheme.CreateImage(_menuButton.transform, "Led", WsoProceduralSprites.Circle, WsoTheme.Phosphor);
            WsoTheme.SetRect(_menuBtnLed.rectTransform, 12f, 12.5f, 7f, 7f);

            var lbl = TrackText(WsoTheme.CreateText(_menuButton.transform, "Lbl", WsoTheme.HudCallsign, 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, _font));
            lbl.textWrappingMode = TextWrappingModes.NoWrap;
            lbl.fontStyle = FontStyles.Bold;
            lbl.characterSpacing = 1.6f;
            WsoTheme.SetRect(lbl.rectTransform, 26f, 0f, 88f, 32f);

            var keyPill = new GameObject("KeyPill", typeof(RectTransform), typeof(Image));
            keyPill.transform.SetParent(_menuButton.transform, false);
            var kpRt = keyPill.GetComponent<RectTransform>();
            kpRt.anchorMin = new Vector2(1f, 0.5f);
            kpRt.anchorMax = new Vector2(1f, 0.5f);
            kpRt.pivot = new Vector2(1f, 0.5f);
            kpRt.anchoredPosition = new Vector2(-8f, 0f);
            kpRt.sizeDelta = new Vector2(30f, 20f);
            var kpBg = keyPill.GetComponent<Image>();
            kpBg.sprite = WsoProceduralSprites.ChamferPill4;
            kpBg.type = Image.Type.Sliced;
            kpBg.color = new Color(WsoTheme.GunmetalPanel.r, WsoTheme.GunmetalPanel.g, WsoTheme.GunmetalPanel.b, 0.85f);
            kpBg.raycastTarget = false;

            _menuBtnPillBorder = WsoTheme.CreateImage(keyPill.transform, "Bd", WsoProceduralSprites.ChamferPillBorder4, WsoTheme.FrameMuted, false, Image.Type.Sliced);
            StretchFill(_menuBtnPillBorder.rectTransform, 0f, 0f, 0f, 0f);

            _menuBtnPillTxt = TrackText(WsoTheme.CreateText(keyPill.transform, "K", "[6]", WsoTheme.FontMicro, WsoTheme.Phosphor, TextAlignmentOptions.Center, _font));
            _menuBtnPillTxt.textWrappingMode = TextWrappingModes.NoWrap;
            _menuBtnPillTxt.fontStyle = FontStyles.Bold;
            StretchFill(_menuBtnPillTxt.rectTransform, 0f, 0f, 0f, 0f);

            var btn = _menuButton.GetComponent<Button>();
            ApplyCrispButtonColors(btn);
            btn.onClick.AddListener(() =>
            {
                _audio?.PlayClickSoft();
                OnOpenEditor?.Invoke();
            });

            _menuButton.SetActive(false);
        }

        private void UpdateMenuButtonAccent()
        {
            Color acc = WsoTheme.GetAccentPrimary(AccentPreset);
            if (_menuBtnBorder != null) _menuBtnBorder.color = WsoTheme.FrameMuted;
            if (_menuBtnPillBorder != null) _menuBtnPillBorder.color = WsoTheme.FrameMuted;
            if (_menuBtnPillTxt != null) _menuBtnPillTxt.color = acc;
            if (_menuBtnLed != null)
            {
                float breath = EffectsEnabled ? (0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 3.8f)) : 1f;
                _menuBtnLed.color = new Color(acc.r, acc.g, acc.b, breath);
            }
        }

        private void BuildCalloutRibbon(Transform canvasRoot)
        {
            _calloutRoot = new GameObject("SALVO_CalloutRibbon", typeof(RectTransform), typeof(CanvasGroup));
            _calloutRoot.transform.SetParent(canvasRoot, false);
            _calloutRt = _calloutRoot.GetComponent<RectTransform>();
            _calloutRt.anchorMin = new Vector2(0.5f, 0f);
            _calloutRt.anchorMax = new Vector2(0.5f, 0f);
            _calloutRt.pivot = new Vector2(0f, 0f);
            _calloutRt.anchoredPosition = CalloutFlightPos;
            _calloutRt.sizeDelta = new Vector2(240f, 30f);
            _calloutGroup = _calloutRoot.GetComponent<CanvasGroup>();
            _calloutGroup.blocksRaycasts = false;
            _calloutGroup.interactable = false;

            var cGlass = WsoTheme.CreateImage(_calloutRoot.transform, "GlassBack", WsoProceduralSprites.ChamferFill6,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.44f), false, Image.Type.Sliced);
            StretchFill(cGlass.rectTransform, 0f, 0f, 0f, 0f);
            cGlass.raycastTarget = false;

            // Razor-sharp 2px vertical left neon tick
            _calloutBorder = WsoTheme.CreateImage(_calloutRoot.transform, "AccentL", WsoProceduralSprites.Solid, WsoTheme.WorldAmber);
            var barRt = _calloutBorder.rectTransform;
            barRt.anchorMin = new Vector2(0f, 0f);
            barRt.anchorMax = new Vector2(0f, 1f);
            barRt.pivot = new Vector2(0f, 0.5f);
            barRt.anchoredPosition = Vector2.zero;
            barRt.sizeDelta = new Vector2(2f, 0f);

            _calloutTitle = TrackText(WsoTheme.CreateText(_calloutRoot.transform, "Title", "", 13f, WsoTheme.WorldAmber, TextAlignmentOptions.MidlineLeft, _font));
            _calloutTitle.textWrappingMode = TextWrappingModes.NoWrap;
            _calloutTitle.fontStyle = FontStyles.Bold;
            _calloutTitle.characterSpacing = 0.8f;
            WsoTheme.SetRect(_calloutTitle.rectTransform, 8f, 1f, 214f, 15f);

            _calloutSub = TrackText(WsoTheme.CreateText(_calloutRoot.transform, "Sub", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, _font));
            _calloutSub.textWrappingMode = TextWrappingModes.NoWrap;
            _calloutSub.characterSpacing = 0.2f;
            WsoTheme.SetRect(_calloutSub.rectTransform, 8f, 15f, 214f, 14f);

            _calloutRoot.SetActive(false);
        }

        private void BuildRadialWheel(Transform canvasRoot)
        {
            _wheelRoot = new GameObject("SALVO_RadialWheel", typeof(RectTransform), typeof(CanvasGroup));
            _wheelRoot.transform.SetParent(canvasRoot, false);
            var rt = _wheelRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(316f, 316f);

            _wheelGroup = _wheelRoot.GetComponent<CanvasGroup>();
            _wheelGroup.blocksRaycasts = false;
            _wheelGroup.interactable = false;
            _wheelGroup.alpha = 0f;

            Sprite wedgeFillSp = WsoProceduralSprites.RadialWedge5;
            Sprite wedgeBorderSp = WsoProceduralSprites.RadialWedge5Border;

            for (int i = 0; i < 5; i++)
            {
                var slotGo = new GameObject("WedgeSlot_" + i, typeof(RectTransform));
                slotGo.transform.SetParent(_wheelRoot.transform, false);
                var slotRt = slotGo.GetComponent<RectTransform>();
                slotRt.anchorMin = new Vector2(0.5f, 0.5f);
                slotRt.anchorMax = new Vector2(0.5f, 0.5f);
                slotRt.pivot = new Vector2(0.5f, 0.5f);
                slotRt.sizeDelta = new Vector2(316f, 316f);
                slotRt.anchoredPosition = Vector2.zero;

                var fillImg = WsoTheme.CreateImage(slotGo.transform, "Fill", wedgeFillSp,
                    new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.30f));
                var fRt = fillImg.rectTransform;
                StretchFill(fRt, 0f, 0f, 0f, 0f);
                fRt.localRotation = Quaternion.Euler(0f, 0f, WheelRotZ[i]);

                var borderImg = WsoTheme.CreateImage(slotGo.transform, "Border", wedgeBorderSp,
                    new Color(WsoTheme.FrameMuted.r, WsoTheme.FrameMuted.g, WsoTheme.FrameMuted.b, 0.35f));
                var bRt = borderImg.rectTransform;
                StretchFill(bRt, 0f, 0f, 0f, 0f);
                bRt.localRotation = Quaternion.Euler(0f, 0f, WheelRotZ[i]);

                // Upright icon + short label + 1-word target cue at compact radius 102px
                Vector2 itemPos = WheelDirs[i] * WheelRadius;
                var itemGo = new GameObject("Content", typeof(RectTransform));
                itemGo.transform.SetParent(slotGo.transform, false);
                var itemRt = itemGo.GetComponent<RectTransform>();
                itemRt.anchorMin = new Vector2(0.5f, 0.5f);
                itemRt.anchorMax = new Vector2(0.5f, 0.5f);
                itemRt.pivot = new Vector2(0.5f, 0.5f);
                itemRt.anchoredPosition = itemPos;
                itemRt.sizeDelta = new Vector2(82f, 56f);

                var iconImg = WsoTheme.CreateImage(itemGo.transform, "Icon", WsoProceduralSprites.GetCategorySprite(WheelCategories[i]), WsoTheme.TextSub);
                iconImg.preserveAspect = true;
                iconImg.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                iconImg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                iconImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                iconImg.rectTransform.anchoredPosition = new Vector2(0f, 14f);
                iconImg.rectTransform.sizeDelta = new Vector2(22f, 22f);

                var lbl = TrackText(WsoTheme.CreateText(itemGo.transform, "Lbl", WheelDocLabel(WheelDoctrines[i], false), 11.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, _font));
                lbl.textWrappingMode = TextWrappingModes.NoWrap;
                lbl.fontStyle = FontStyles.Bold;
                lbl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.anchoredPosition = new Vector2(0f, -4f);
                lbl.rectTransform.sizeDelta = new Vector2(82f, 16f);

                var sub = TrackText(WsoTheme.CreateText(itemGo.transform, "Sub", WheelDocHint(WheelDoctrines[i], false), 9.5f, WsoTheme.TextMuted, TextAlignmentOptions.Center, _font));
                sub.textWrappingMode = TextWrappingModes.NoWrap;
                sub.fontStyle = FontStyles.Bold;
                sub.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                sub.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                sub.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                sub.rectTransform.anchoredPosition = new Vector2(0f, -19f);
                sub.rectTransform.sizeDelta = new Vector2(82f, 14f);

                _wedges[i] = new WedgeRefs
                {
                    SlotRt = slotRt,
                    Fill = fillImg,
                    Border = borderImg,
                    Icon = iconImg,
                    Label = lbl,
                    Sub = sub,
                    Pop = 0f,
                    HotCached = false,
                    Valid = false
                };
            }

            // Compact translucent center hub so player keeps eyes on the crosshair
            var hubGo = new GameObject("OctagonHub", typeof(RectTransform));
            hubGo.transform.SetParent(_wheelRoot.transform, false);
            _wheelHubRt = hubGo.GetComponent<RectTransform>();
            _wheelHubRt.anchorMin = new Vector2(0.5f, 0.5f);
            _wheelHubRt.anchorMax = new Vector2(0.5f, 0.5f);
            _wheelHubRt.pivot = new Vector2(0.5f, 0.5f);
            _wheelHubRt.sizeDelta = new Vector2(104f, 104f);

            var hubFill = WsoTheme.CreateImage(hubGo.transform, "Fill", WsoProceduralSprites.Circle,
                new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.34f));
            StretchFill(hubFill.rectTransform, 0f, 0f, 0f, 0f);

            var hubBorder = WsoTheme.CreateImage(hubGo.transform, "Border", ThinRingSprite(),
                new Color(WsoTheme.FrameEdge.r, WsoTheme.FrameEdge.g, WsoTheme.FrameEdge.b, 0.50f));
            StretchFill(hubBorder.rectTransform, 0f, 0f, 0f, 0f);

            _wheelHubTitle = TrackText(WsoTheme.CreateText(hubGo.transform, "HubTitle", "SEAD", 13.5f, WsoTheme.Phosphor, TextAlignmentOptions.Center, _font));
            _wheelHubTitle.textWrappingMode = TextWrappingModes.NoWrap;
            _wheelHubTitle.fontStyle = FontStyles.Bold;
            _wheelHubTitle.characterSpacing = 1.0f;
            _wheelHubTitle.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _wheelHubTitle.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _wheelHubTitle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _wheelHubTitle.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            _wheelHubTitle.rectTransform.sizeDelta = new Vector2(94f, 20f);

            _wheelHubRole = TrackText(WsoTheme.CreateText(hubGo.transform, "HubRole", "SAMS", 9.5f, WsoTheme.TextSub, TextAlignmentOptions.Center, _font));
            _wheelHubRole.textWrappingMode = TextWrappingModes.NoWrap;
            _wheelHubRole.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _wheelHubRole.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _wheelHubRole.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _wheelHubRole.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            _wheelHubRole.rectTransform.sizeDelta = new Vector2(96f, 16f);

            _wheelRoot.SetActive(false);
        }

        private void PollAndAnimateCallout(bool editorOpen, bool inFlight, bool showNotch, bool mapOpen, WsoDefense def, bool ru)
        {
            bool radarNotchActive = inFlight && showNotch && !mapOpen && def != null && def.Notch.Active;

            // Drain queue every frame (zero alloc), keeping highest-priority event.
            while (WsoUiEvents.TryPop(out var ev))
            {
                if (Time.unscaledTime - ev.Time > 3f) continue;

                if (ev.Kind == CalloutKind.Launch && EffectsEnabled)
                    _hudLaunchFlash = 0.45f;
                if (editorOpen) continue;

                // Deduplicate radar missile alert callout ONLY when live BREAK 90 annunciator is actually visible.
                if (ev.Kind == CalloutKind.Alert && radarNotchActive &&
                    !ev.IsIrAlert)
                    continue;

                // Lower Priority integer = higher urgency (Alert=1, Intercept/Splash=2, Launch=3, State/Jam=4)
                bool fadingOut = _calloutActive && _calloutTimer >= 0.22f + 2.10f;
                if (!_calloutActive || fadingOut || ev.Priority <= _calloutPriority)
                {
                    StartCallout(ev, ru);
                    // Audio only for the callout actually shown (no pile-up of queued sounds).
                    PlayCalloutAudio(ev);
                }
            }

            if (!_calloutActive)
            {
                if (_calloutRoot.activeSelf) _calloutRoot.SetActive(false);
                return;
            }

            if (editorOpen)
            {
                _calloutActive = false;
                _calloutPriority = int.MaxValue;
                _calloutRoot.SetActive(false);
                return;
            }

            if (_calloutLangRu != ru)
            {
                _calloutLangRu = ru;
                ApplyCalloutTexts(_calloutData, ru);
            }

            _calloutTimer += Time.unscaledDeltaTime;
            float tIn = 0.22f;
            float tHold = 2.10f;
            float tOut = 0.38f;
            float total = tIn + tHold + tOut;

            if (_calloutTimer >= total)
            {
                _calloutActive = false;
                _calloutPriority = int.MaxValue;
                _calloutRoot.SetActive(false);
                return;
            }

            if (!_calloutRoot.activeSelf) _calloutRoot.SetActive(true);

            Vector2 basePos = GetCalloutBasePos();
            if (_calloutTimer < tIn)
            {
                float k = WsoTheme.EaseOutCubic(_calloutTimer / tIn);
                _calloutGroup.alpha = k;
                _calloutRt.localScale = Vector3.one;
                _calloutRt.anchoredPosition = basePos + new Vector2(Mathf.Lerp(14f, 0f, k), 0f);
            }
            else if (_calloutTimer < tIn + tHold)
            {
                _calloutGroup.alpha = 1f;
                _calloutRt.localScale = Vector3.one;
                _calloutRt.anchoredPosition = basePos;
            }
            else
            {
                float k = 1f - WsoTheme.EaseInQuad((_calloutTimer - tIn - tHold) / tOut);
                _calloutGroup.alpha = k;
                _calloutRt.anchoredPosition = basePos;
            }
        }

        private void StartCallout(in TacticalCallout ev, bool ru)
        {
            _calloutActive = true;
            _calloutTimer = 0f;
            _calloutPriority = ev.Priority;
            _calloutData = ev;
            _calloutLangRu = ru;

            Color accent = CalloutAccent(ev.Kind);
            _calloutBorder.color = accent;
            _calloutTitle.color = accent;

            ApplyCalloutTexts(ev, ru);
            if (!_calloutRoot.activeSelf) _calloutRoot.SetActive(true);
        }

        private void ApplyCalloutTexts(in TacticalCallout ev, bool ru)
        {
            string title = WsoTheme.SanitizeAscii(ru ? ev.TitleRu : ev.TitleEn);
            string sub = WsoTheme.SanitizeAscii(ru ? ev.SubRu : ev.SubEn);
            _calloutTitle.text = title.ToUpperInvariant();
            _calloutSub.text = sub;
        }

        private void PlayCalloutAudio(in TacticalCallout ev)
        {
            if (_audio == null) return;
            switch (ev.Kind)
            {
                case CalloutKind.Launch:
                    _audio.PlayLaunch();
                    break;
                case CalloutKind.Intercept:
                    _audio.PlayLaserIntercept();
                    break;
                case CalloutKind.Splash:
                    _audio.PlaySplash();
                    break;
                case CalloutKind.Alert:
                    _audio.PlayThreatAlert();
                    break;
                case CalloutKind.Jam:
                    _audio.PlayJamLock();
                    break;
                case CalloutKind.Winchester:
                    _audio.PlayWinchester();
                    break;
                case CalloutKind.Notched:
                    _audio.PlayNotched();
                    break;
                case CalloutKind.ThreatEvaded:
                    _audio.PlayThreatEvaded();
                    break;
                case CalloutKind.LastStand:
                    _audio.PlayLastStand();
                    break;
                case CalloutKind.LowPower:
                    _audio.PlayLowPower();
                    break;
                case CalloutKind.Rearmed:
                    _audio.PlayRearmed();
                    break;
                case CalloutKind.State:
                    bool isPassive = ev.TitleEn.IndexOf("PASSIVE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     ev.TitleRu.IndexOf("\u041F\u0410\u0421\u0421\u0418\u0412", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isPassive)
                    {
                        _audio.PlayClickSoft();
                        break;
                    }
                    bool isSafe = ev.TitleEn.IndexOf("SAFE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  ev.TitleRu.IndexOf("\u0412\u042B\u041A\u041B", StringComparison.OrdinalIgnoreCase) >= 0;
                    _audio.PlayArmed(!isSafe);
                    break;
            }
        }

        private void UpdateRadialWheel(bool show, Doctrine hover, bool ru)
        {
            float dt = Time.unscaledDeltaTime;
            float speed = 1f / Mathf.Max(0.05f, WsoTheme.DurWheelOpen);
            _wheelAlpha = Mathf.MoveTowards(_wheelAlpha, show ? 1f : 0f, dt * speed);

            bool visible = _wheelAlpha > 0.01f;
            if (_wheelRoot.activeSelf != visible)
            {
                _wheelRoot.SetActive(visible);
                if (visible) _wheelCacheValid = false;
            }
            if (!visible) return;

            float eased = WsoTheme.EaseOutCubic(_wheelAlpha);
            _wheelGroup.alpha = eased;
            float sc = Mathf.Lerp(0.92f, 1f, eased);
            _wheelRoot.transform.localScale = new Vector3(sc, sc, 1f);

            UpdateWheelVisuals(hover, ru, false);
        }

        private void UpdateWheelVisuals(Doctrine hover, bool ru, bool snapPop)
        {
            float lerpT = snapPop ? 1f : Mathf.Clamp01(Time.unscaledDeltaTime * 16f);
            bool plain = WsoTheme.PlainLabels;
            bool textDirty = !_wheelCacheValid || _wheelLastHover != hover || _wheelLastRu != ru || _wheelLastPlain != plain;

            if (textDirty)
            {
                Color hubCol = DoctrineAccent(hover);
                _wheelHubTitle.text = WheelDocLabel(hover, ru);
                _wheelHubTitle.color = hubCol;
                _wheelHubRole.text = WheelDocHint(hover, ru);
                _wheelLastHover = hover;
                _wheelLastRu = ru;
                _wheelLastPlain = plain;
            }

            for (int i = 0; i < 5; i++)
            {
                bool hot = WheelDoctrines[i] == hover;
                ref var w = ref _wedges[i];

                w.Pop = snapPop ? (hot ? 1f : 0f) : Mathf.Lerp(w.Pop, hot ? 1f : 0f, lerpT);
                Vector2 wpos = WheelDirs[i] * (w.Pop * WheelPopDist);
                if ((w.SlotRt.anchoredPosition - wpos).sqrMagnitude > 0.25f)
                    w.SlotRt.anchoredPosition = wpos;

                if (!w.Valid || w.HotCached != hot || textDirty)
                {
                    Color docCol = DoctrineAccent(WheelDoctrines[i]);
                    if (hot)
                    {
                        w.Fill.color = new Color(WsoTheme.GunmetalElev.r, WsoTheme.GunmetalElev.g, WsoTheme.GunmetalElev.b, 0.56f);
                        w.Border.color = docCol;
                        w.Icon.color = docCol;
                        w.Label.color = WsoTheme.TextPrimary;
                        if (w.Sub != null) w.Sub.color = docCol;
                    }
                    else
                    {
                        w.Fill.color = new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, 0.42f);
                        w.Border.color = new Color(WsoTheme.FrameMuted.r, WsoTheme.FrameMuted.g, WsoTheme.FrameMuted.b, 0.45f);
                        w.Icon.color = new Color(WsoTheme.TextPrimary.r, WsoTheme.TextPrimary.g, WsoTheme.TextPrimary.b, 0.88f);
                        w.Label.color = new Color(WsoTheme.TextPrimary.r, WsoTheme.TextPrimary.g, WsoTheme.TextPrimary.b, 0.94f);
                        if (w.Sub != null) w.Sub.color = new Color(WsoTheme.TextSub.r, WsoTheme.TextSub.g, WsoTheme.TextSub.b, 0.90f);
                    }
                    w.Label.text = WheelDocLabel(WheelDoctrines[i], ru);
                    if (w.Sub != null) w.Sub.text = WheelDocHint(WheelDoctrines[i], ru);
                    w.HotCached = hot;
                    w.Valid = true;
                }
            }

            _wheelCacheValid = true;
        }

        private void UpdateThreatAndNotch(bool allow, bool showNotch, NotchDisplayMode notchMode, bool underAttack, WsoDefense def, bool ru)
        {
            // 1. Subtle red screen-edge glow ONLY while def.UnderAttack
            bool showEdges = allow && underAttack;
            if (_edgePulseRoot.activeSelf != showEdges)
                _edgePulseRoot.SetActive(showEdges);
            if (showEdges)
            {
                float breath = 0.18f + 0.08f * Mathf.Sin(Time.unscaledTime * 6.91f); // 1.1 Hz subtle glow 0.10..0.26
                Color ec = new Color(WsoTheme.ThreatCrimson.r, WsoTheme.ThreatCrimson.g, WsoTheme.ThreatCrimson.b, breath);
                for (int i = 0; i < 4; i++) _edgeCorners[i].color = ec;
            }

            // 2. Threat Banner & 3D Notch Vector
            bool notchActive = allow && showNotch && def != null && def.Notch.Active;
            if (!notchActive)
            {
                if (_notchObj.activeSelf) _notchObj.SetActive(false);
                if (_notchDegText.gameObject.activeSelf) _notchDegText.gameObject.SetActive(false);
                if (_threatBanner.activeSelf) _threatBanner.SetActive(false);
                return;
            }

            bool isNotched = def.Notch.IsNotched;
            bool showBanner = notchMode != NotchDisplayMode.ArrowOnly;
            bool showArrow = notchMode != NotchDisplayMode.BannerOnly;

            // Threat Banner
            if (!showBanner)
            {
                if (_threatBanner.activeSelf) _threatBanner.SetActive(false);
            }
            else if (!_threatBanner.activeSelf)
            {
                _threatBanner.SetActive(true);
                _threatCacheValid = false;
            }

            bool plain = WsoTheme.PlainLabels;
            float distKm = (def.UrgentRadarDist < float.MaxValue * 0.5f) ? def.UrgentRadarDist * 0.001f : 0f;
            int tenthKm = Mathf.RoundToInt(distKm * 10f);
            int deg = Mathf.Clamp(Mathf.RoundToInt(def.Notch.DegreesToNotch), 0, 180);
            if (showBanner && (!_threatCacheValid || _threatWasNotched != isNotched || _threatLastDistTenth != tenthKm || _lastNotchDeg != deg || _threatLastRu != ru || _threatLastPlain != plain))
            {
                if (isNotched)
                {
                    bool ecmOn = def != null && def.JammerActive;
                    _threatBannerText.color = ecmOn ? WsoTheme.WorldViolet : WsoTheme.WorldPhosphor;
                    _threatBannerText.text = ru
                        ? (plain
                            ? (ecmOn ? "\u0423\u041A\u041B\u041E\u041D - \u041F\u041E\u041C\u0415\u0425\u0418" : "\u0423\u041A\u041B\u041E\u041D")
                            : (ecmOn ? "\u0421\u041E\u0420\u0412\u0410\u041D\u041E - \u0420\u042D\u0411" : "\u0421\u041E\u0420\u0412\u0410\u041D\u041E"))
                        : (plain
                            ? (ecmOn ? "SAFE - JAM" : "SAFE")
                            : (ecmOn ? "NOTCHED - ECM" : "NOTCHED"));
                }
                else
                {
                    _threatBannerText.color = WsoTheme.WorldCrimson;
                    string baseMsg = ru
                        ? (plain ? "\u041F\u041E\u0412\u0415\u0420\u041D\u0418 90" : "\u041E\u0422\u0412\u041E\u0420\u041E\u0422 90")
                        : (plain ? "TURN 90" : "BREAK 90");
                    string degPart = DegreeStrings[deg];
                    _threatBannerText.text = distKm > 0.05f
                        ? $"{baseMsg} - {degPart} - {WsoTheme.FmtKm(distKm)}{(ru ? "\u043A" : "k")}"
                        : $"{baseMsg} - {degPart}";
                }
                _threatWasNotched = isNotched;
                _threatLastDistTenth = tenthKm;
                _lastNotchDeg = deg;
                _threatLastRu = ru;
                _threatLastPlain = plain;
                _threatCacheValid = true;
            }

            // Smooth right accent bar color transition (WorldCrimson <-> WorldViolet/WorldPhosphor)
            Color notchedAccent = (def != null && def.JammerActive) ? WsoTheme.WorldViolet : WsoTheme.WorldPhosphor;
            Color targetBorderCol = isNotched
                ? notchedAccent
                : new Color(WsoTheme.WorldCrimson.r, WsoTheme.WorldCrimson.g, WsoTheme.WorldCrimson.b,
                    EffectsEnabled ? (0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6.91f)) : 0.95f);
            if (_threatBorderCur.a <= 0.01f || !EffectsEnabled)
                _threatBorderCur = targetBorderCol;
            else
                _threatBorderCur = Color.Lerp(_threatBorderCur, targetBorderCol, Mathf.Clamp01(Time.unscaledDeltaTime * 8f));
            _threatBannerBorder.color = _threatBorderCur;

            // Always hide floating degree text beside chevron so it never hits the left speed tape!
            if (_notchDegText.gameObject.activeSelf) _notchDegText.gameObject.SetActive(false);

            if (!showArrow)
            {
                _notchDirInit = false;
                if (_notchObj.activeSelf) _notchObj.SetActive(false);
                return;
            }

            if (!isNotched)
            {
                if (!_notchObj.activeSelf) _notchObj.SetActive(true);

                Camera cam = MainCamera();
                Vector2 dir2D = Vector2.right;
                if (cam != null && def.Notch.WorldNotchDir.sqrMagnitude > 0.01f)
                {
                    Vector3 local = cam.transform.InverseTransformDirection(def.Notch.WorldNotchDir);
                    dir2D = new Vector2(local.x, local.y);
                    if (dir2D.sqrMagnitude < 0.001f)
                        dir2D = local.x >= 0f ? Vector2.right : Vector2.left;
                    else
                        dir2D.Normalize();
                }

                if (!_notchDirInit || !EffectsEnabled)
                {
                    _notchSmoothDir = dir2D;
                    _notchDirInit = true;
                }
                else
                {
                    _notchSmoothDir = Vector2.Lerp(_notchSmoothDir, dir2D, Mathf.Clamp01(Time.unscaledDeltaTime * 12f));
                    if (_notchSmoothDir.sqrMagnitude > 0.001f) _notchSmoothDir.Normalize();
                    else _notchSmoothDir = dir2D;
                }

                _notchRt.anchoredPosition = _notchSmoothDir * NotchOrbitRadius;
                _notchDegRt.anchoredPosition = _notchSmoothDir * (NotchOrbitRadius + 20f);
                _notchRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_notchSmoothDir.y, _notchSmoothDir.x) * Mathf.Rad2Deg);
            }
            else
            {
                _notchDirInit = false;
                if (_notchObj.activeSelf) _notchObj.SetActive(false);
            }
        }
    }
}
