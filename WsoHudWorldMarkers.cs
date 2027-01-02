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
        private static readonly Color SpotSeenCol = new Color(0.28f, 0.96f, 0.74f, 0.84f);
        private static readonly Color SpotHarmlessCol = new Color(0.68f, 0.74f, 0.78f, 0.70f);
        private readonly List<Unit> _convoyScratch = new List<Unit>(16);
        private readonly List<int> _framedConvoys = new List<int>(16);
        private const float StandardHalfSpan = 16f;
        private const float StandardArmSize = 13f;

        // =====================================================================
        // Builders
        // =====================================================================

        private void BuildCursorRadiusRing(Transform canvasRoot)
        {
            _cursorRadiusRoot = new GameObject("SALVO_CursorRadius", typeof(RectTransform));
            _cursorRadiusRoot.transform.SetParent(canvasRoot, false);
            var rt = _cursorRadiusRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(40f, 40f);
            _cursorRadiusImg = WsoTheme.CreateImage(_cursorRadiusRoot.transform, "Ring", ThinRingSprite(), CursorRingCol, false, Image.Type.Simple);
            _cursorRadiusImg.raycastTarget = false;
            StretchFill(_cursorRadiusImg.rectTransform, 0f, 0f, 0f, 0f);
            _cursorRadiusRoot.SetActive(false);
        }

        // Thin outline ring (the shared Circle sprite is a filled disc — wrong for a radius ring).
        private static Sprite ThinRingSprite()
        {
            if (_thinRingSprite != null) return _thinRingSprite;
            const int size = 512;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float outer = half - 3f;
            float borderW = 2.5f;
            for (int y = 0; y < size; y++)
            {
                int row = y * size;
                float dy = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ringDist = Mathf.Abs(d - (outer - borderW * 0.5f));
                    float ringAlpha = Mathf.Clamp01((borderW * 0.5f + 0.8f - ringDist) / 1.2f);
                    byte a = (byte)Mathf.RoundToInt(ringAlpha * 255f);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }
            t.SetPixels32(pixels);
            t.Apply(true, false);
            _thinRingSprite = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _thinRingSprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _thinRingSprite;
        }

        // Ring diameter in canvas pixels for a world radius at fov/dist. 0 when not drawable.
        internal static int CursorRingDiameterPx(float rangeM, float targetDistM, float fovYDeg, float canvasH)
        {
            if (rangeM <= 0f || targetDistM <= 1f || fovYDeg <= 1f || canvasH <= 0f) return 0;
            float tanHalf = Mathf.Tan(fovYDeg * 0.5f * Mathf.Deg2Rad);
            if (tanHalf <= 0.001f) return 0;
            float pxPerMeter = (canvasH * 0.5f) / (tanHalf * targetDistM);
            float diam = rangeM * 2f * pxPerMeter * 0.45f;
            if (diam < 24f) return 0;
            if (diam > canvasH * 0.30f) diam = canvasH * 0.30f;
            return Mathf.RoundToInt(diam);
        }

        private void UpdateCursorRadiusRing(bool show, Aircraft ac, WsoFireControl fc)
        {
            if (_cursorRadiusRoot == null) return;
            if (!CursorRadiusRingEnabled)
            {
                if (_cursorRadiusRoot.activeSelf) _cursorRadiusRoot.SetActive(false);
                _cursorRingPx = -1;
                return;
            }
            bool on = show && ac != null && fc != null && fc.ActiveTargetDistKm > 0.05f &&
                      fc.ActiveWeaponMaxKm > 0.05f && !fc.IsWinchester;
            if (!on)
            {
                if (_cursorRadiusRoot.activeSelf) _cursorRadiusRoot.SetActive(false);
                _cursorRingPx = -1;
                return;
            }
            Camera cam = MainCamera();
            if (cam == null) { if (_cursorRadiusRoot.activeSelf) _cursorRadiusRoot.SetActive(false); return; }
            var parentRt = _cursorRadiusRoot.transform.parent as RectTransform;
            float canvasH = parentRt != null ? parentRt.rect.height : Screen.height;
            int px = CursorRingDiameterPx(fc.ActiveWeaponMaxKm * 1000f, fc.ActiveTargetDistKm * 1000f, cam.fieldOfView, canvasH);
            if (px <= 0)
            {
                if (_cursorRadiusRoot.activeSelf) _cursorRadiusRoot.SetActive(false);
                _cursorRingPx = -1;
                return;
            }
            if (!_cursorRadiusRoot.activeSelf) _cursorRadiusRoot.SetActive(true);
            var rt = _cursorRadiusRoot.GetComponent<RectTransform>();
            if (rt != null && px != _cursorRingPx)
            {
                rt.sizeDelta = new Vector2(px, px);
                _cursorRingPx = px;
            }
            if (parentRt != null)
            {
                // Anchor weapon-radius ring to the 3D HUD aircraft boresight, not the mouse cursor.
                Vector3 sp = cam.WorldToScreenPoint(ac.transform.position + ac.transform.forward * 2000f);
                if (sp.z <= 0f)
                {
                    if (_cursorRadiusRoot.activeSelf) _cursorRadiusRoot.SetActive(false);
                    return;
                }
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, new Vector2(sp.x, sp.y), null, out Vector2 boreLocal))
                    rt.anchoredPosition = boreLocal;
            }
        }

        private void BuildWorldOverlays(Transform canvasRoot)
        {
            _worldOverlayRoot = new GameObject("SALVO_WorldOverlays", typeof(RectTransform));
            _worldOverlayRoot.transform.SetParent(canvasRoot, false);
            _worldOverlayRt = _worldOverlayRoot.GetComponent<RectTransform>();
            StretchFill(_worldOverlayRt, 0f, 0f, 0f, 0f);

            Sprite cornerSp = WsoProceduralSprites.BracketCorner;

            for (int i = 0; i < BracketPoolSize; i++)
            {
                var go = new GameObject("LockBracket_" + i, typeof(RectTransform));
                go.transform.SetParent(_worldOverlayRoot.transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(36f, 36f);

                // Pure razor-sharp neon corner brackets (zero outlines, zero drop shadows).
                var corners = CreateFourCornerBracket(go.transform, cornerSp, 10f, 14.5f, WsoTheme.WorldAmber);

                // Single-sprite classic reticle (Ace Box / Triangle / Diamond), toggled via Settings tab.
                var singleRet = WsoTheme.CreateImage(go.transform, "SingleReticle", WsoProceduralSprites.ReticleAceBox, WsoTheme.WorldAmber);
                singleRet.preserveAspect = true;
                singleRet.raycastTarget = false;
                StretchFill(singleRet.rectTransform, 0f, 0f, 0f, 0f);
                singleRet.gameObject.SetActive(false);

                // Airy transparent icon + compact label directly beneath the bracket (ZERO fill, ZERO outline!)
                var tagRow = new GameObject("MiniTag", typeof(RectTransform));
                tagRow.transform.SetParent(go.transform, false);
                var trRt = tagRow.GetComponent<RectTransform>();
                trRt.anchorMin = new Vector2(0.5f, 0.5f);
                trRt.anchorMax = new Vector2(0.5f, 0.5f);
                trRt.pivot = new Vector2(0.5f, 0.5f);
                trRt.anchoredPosition = new Vector2(23f, 0f);
                trRt.sizeDelta = Vector2.zero;

                // No dark pill backing on world markers: pure neon icon + text only.
                var symImg = WsoTheme.CreateImage(tagRow.transform, "Sym", WsoProceduralSprites.CatMissile, WsoTheme.WorldAmber);
                symImg.preserveAspect = true;
                symImg.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                symImg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                symImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                symImg.rectTransform.anchoredPosition = new Vector2(0f, 0f);
                symImg.rectTransform.sizeDelta = new Vector2(16f, 16f);

                var lbl = TrackText(WsoTheme.CreateText(tagRow.transform, "Txt", "", 10.5f, WsoTheme.WorldAmber, TextAlignmentOptions.MidlineLeft, _font));
                lbl.textWrappingMode = TextWrappingModes.NoWrap;
                lbl.fontStyle = FontStyles.Bold;
                lbl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.pivot = new Vector2(0f, 0.5f);
                lbl.rectTransform.anchoredPosition = new Vector2(0f, 0f);
                lbl.rectTransform.sizeDelta = new Vector2(152f, 14f);
                ApplyWorldTextLegibility(lbl);

                go.SetActive(false);
                _brackets[i] = new LockBracketSlot
                {
                    Root = go,
                    Rt = rt,
                    Corners = corners,
                    SingleReticle = singleRet,
                    Symbol = symImg,
                    Label = lbl,
                    TagRow = trRt,
                    LastColor = Color.clear,
                    LastText = null,
                    LastBaseLabel = null,
                    LastReasonTag = null,
                    LastComposedLabel = null,
                    LastSymbol = null,
                    TargetId = default,
                    LastTag = null,
                    LastIncomingText = null,
                    LastDistTenths = -1,
                    LastTtiSec = -1,
                    LastPdMerged = false,
                    HasDistCache = false,
                    LastAlign = -1
                };
            }

            // Planned-Target Pre-Intent Marker (native hollow diamond + pure neon label, zero outline)
            _plannedRoot = new GameObject("PlannedTargetDiamond", typeof(RectTransform));
            _plannedRoot.transform.SetParent(_worldOverlayRoot.transform, false);
            _plannedRt = _plannedRoot.GetComponent<RectTransform>();
            _plannedRt.anchorMin = new Vector2(0.5f, 0.5f);
            _plannedRt.anchorMax = new Vector2(0.5f, 0.5f);
            _plannedRt.pivot = new Vector2(0.5f, 0.5f);
            _plannedRt.sizeDelta = new Vector2(38f, 38f);

            // No dark pill backing on planned marker: pure neon diamond + intent icon + text only.
            _plannedDiamond = WsoTheme.CreateImage(_plannedRoot.transform, "Diamond", WsoProceduralSprites.PreLockDiamond, WsoTheme.WorldBlue);
            StretchFill(_plannedDiamond.rectTransform, 0f, 0f, 0f, 0f);

            _plannedIntentIcon = WsoTheme.CreateImage(_plannedRoot.transform, "IntentIcon", WsoProceduralSprites.IconActStandby, WsoTheme.WorldBlue, false);
            _plannedIntentIcon.preserveAspect = true;
            _plannedIntentIcon.raycastTarget = false;
            _plannedIntentIcon.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _plannedIntentIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _plannedIntentIcon.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _plannedIntentIcon.rectTransform.anchoredPosition = new Vector2(31f, 0f);
            _plannedIntentIcon.rectTransform.sizeDelta = new Vector2(14f, 14f);
            _plannedIntentIcon.gameObject.SetActive(false);

            _plannedLabel = TrackText(WsoTheme.CreateText(_plannedRoot.transform, "Txt", "", 10.5f, WsoTheme.WorldBlue, TextAlignmentOptions.MidlineLeft, _font));
            _plannedLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _plannedLabel.fontStyle = FontStyles.Bold;
            _plannedLabel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _plannedLabel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _plannedLabel.rectTransform.pivot = new Vector2(0f, 0.5f);
            _plannedLabel.rectTransform.anchoredPosition = new Vector2(41f, 0f);
            _plannedLabel.rectTransform.sizeDelta = new Vector2(152f, 14f);
            ApplyWorldTextLegibility(_plannedLabel);

            // Explicit "! <reason>" line cleanly above vanilla unit name (+20px).
            _plannedReasonLabel = TrackText(WsoTheme.CreateText(_plannedRoot.transform, "Why", "", 10f, WsoTheme.WorldAmber, TextAlignmentOptions.Center, _font));
            _plannedReasonLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _plannedReasonLabel.fontStyle = FontStyles.Bold;
            _plannedReasonLabel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _plannedReasonLabel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _plannedReasonLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _plannedReasonLabel.rectTransform.anchoredPosition = new Vector2(0f, 36f);
            _plannedReasonLabel.rectTransform.sizeDelta = new Vector2(122f, 14f);
            ApplyWorldTextLegibility(_plannedReasonLabel);
            _plannedReasonLabel.gameObject.SetActive(false);

            _plannedRoot.SetActive(false);

            // Priority Zone Beacon (pure neon, zero outline)
            _zoneRoot = new GameObject("PriorityZoneBeacon", typeof(RectTransform));
            _zoneRoot.transform.SetParent(_worldOverlayRoot.transform, false);
            _zoneRt = _zoneRoot.GetComponent<RectTransform>();
            _zoneRt.anchorMin = new Vector2(0.5f, 0.5f);
            _zoneRt.anchorMax = new Vector2(0.5f, 0.5f);
            _zoneRt.pivot = new Vector2(0.5f, 0.5f);
            _zoneRt.sizeDelta = new Vector2(64f, 64f);

            CreateFourCornerBracket(_zoneRoot.transform, cornerSp, 15f, 32f, WsoTheme.WorldAmber);

            _zoneLabel = TrackText(WsoTheme.CreateText(_zoneRoot.transform, "ZoneLbl", "ZONE 0.0 km", 10.5f, WsoTheme.WorldAmber, TextAlignmentOptions.Center, _font));
            _zoneLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _zoneLabel.fontStyle = FontStyles.Bold;
            _zoneLabel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _zoneLabel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _zoneLabel.rectTransform.pivot = new Vector2(0.5f, 0f);
            _zoneLabel.rectTransform.anchoredPosition = new Vector2(0f, 36f);
            _zoneLabel.rectTransform.sizeDelta = new Vector2(130f, 16f);

            _zoneRoot.SetActive(false);

            // Spotted-target mini ticks: crisp hollow diamond (seen) / slashed circle (harmless), ZERO pill / text / pulse.
            Sprite spotSp = WsoProceduralSprites.SpotSeen;
            for (int i = 0; i < SpotDotPoolSize; i++)
            {
                var dot = WsoTheme.CreateImage(_worldOverlayRoot.transform, "SpotDot_" + i, spotSp, SpotSeenCol, false);
                dot.raycastTarget = false;
                var drt = dot.rectTransform;
                drt.anchorMin = new Vector2(0.5f, 0.5f);
                drt.anchorMax = new Vector2(0.5f, 0.5f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.sizeDelta = new Vector2(10f, 10f);
                drt.localScale = Vector3.one;
                dot.gameObject.SetActive(false);
                _spotDots[i] = dot;
            }

            // Compact above-unit resupply tags (icon + short ammo label above the ally, no selection bracket).
            Sprite resupplySp = WsoProceduralSprites.CatLogistics;
            for (int i = 0; i < ResupplyTagPoolSize; i++)
            {
                var rgo = new GameObject("ResupplyTag_" + i, typeof(RectTransform));
                rgo.transform.SetParent(_worldOverlayRoot.transform, false);
                var rrt = rgo.GetComponent<RectTransform>();
                rrt.anchorMin = new Vector2(0.5f, 0.5f);
                rrt.anchorMax = new Vector2(0.5f, 0.5f);
                rrt.pivot = new Vector2(0.5f, 0.5f);
                rrt.sizeDelta = new Vector2(68f, 14f);

                var rIcon = WsoTheme.CreateImage(rgo.transform, "Ico", resupplySp, WsoTheme.WorldBlue, false);
                rIcon.raycastTarget = false;
                rIcon.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                rIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                rIcon.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                rIcon.rectTransform.anchoredPosition = new Vector2(-20f, 0f);
                rIcon.rectTransform.sizeDelta = new Vector2(12f, 12f);

                var rLbl = TrackText(WsoTheme.CreateText(rgo.transform, "Lbl", "", 9.5f, WsoTheme.WorldBlue, TextAlignmentOptions.MidlineLeft, _font));
                rLbl.textWrappingMode = TextWrappingModes.NoWrap;
                rLbl.fontStyle = FontStyles.Bold;
                rLbl.raycastTarget = false;
                rLbl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                rLbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                rLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
                rLbl.rectTransform.anchoredPosition = new Vector2(-11f, 0f);
                rLbl.rectTransform.sizeDelta = new Vector2(54f, 14f);
                ApplyWorldTextLegibility(rLbl);

                rgo.SetActive(false);
                _resupplyTags[i] = new ResupplyTagSlot
                {
                    Root = rgo,
                    Rt = rrt,
                    Icon = rIcon,
                    Label = rLbl,
                    LastText = null
                };
            }

            // Single pooled "+N" overflow cluster counter (zero-GC, shown only when >= 2 markers overflow a dense sector).
            _clusterCountLabel = TrackText(WsoTheme.CreateText(_worldOverlayRoot.transform, "ClusterOverflow", "", 11f, WsoTheme.WorldAmber, TextAlignmentOptions.Center, _font));
            _clusterCountLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _clusterCountLabel.fontStyle = FontStyles.Bold;
            _clusterCountLabel.raycastTarget = false;
            var clRt = _clusterCountLabel.rectTransform;
            clRt.anchorMin = new Vector2(0.5f, 0.5f);
            clRt.anchorMax = new Vector2(0.5f, 0.5f);
            clRt.pivot = new Vector2(0.5f, 0.5f);
            clRt.sizeDelta = new Vector2(46f, 16f);
            _clusterCountLabel.gameObject.SetActive(false);

            // 8-Slot Nose-Focus Target Square (shows distant enemy visibility, switching, weapon, distance & hold reason).
            _noseFocusRoot = new GameObject("NoseFocus8Slot", typeof(RectTransform));
            _noseFocusRoot.transform.SetParent(_worldOverlayRoot.transform, false);
            _noseFocusRt = _noseFocusRoot.GetComponent<RectTransform>();
            _noseFocusRt.anchorMin = new Vector2(0.5f, 0.5f);
            _noseFocusRt.anchorMax = new Vector2(0.5f, 0.5f);
            _noseFocusRt.pivot = new Vector2(0.5f, 0.5f);
            _noseFocusRt.sizeDelta = new Vector2(42f, 42f);
            _noseFocusCorners = CreateFourCornerBracket(_noseFocusRoot.transform, cornerSp, 10f, 17f, WsoTheme.WorldBlue);

            Vector2[] slotPos =
            {
                new Vector2(-24f,  21f), // 0: TL (Status)
                new Vector2(  0f,  30f), // 1: T  (Hold reason / intent)
                new Vector2( 24f,  21f), // 2: TR (Salvo / PD)
                new Vector2(-30f,   0f), // 3: L  (EW / Laser)
                new Vector2( 30f,   0f), // 4: R  (Weapon)
                new Vector2(-24f, -21f), // 5: BL (Mode / Gate)
                new Vector2(  0f, -30f), // 6: B  (Distance)
                new Vector2( 24f, -21f)  // 7: BR (Ready / Wait)
            };
            TextAlignmentOptions[] slotAlign =
            {
                TextAlignmentOptions.MidlineRight,
                TextAlignmentOptions.Center,
                TextAlignmentOptions.MidlineLeft,
                TextAlignmentOptions.MidlineRight,
                TextAlignmentOptions.MidlineLeft,
                TextAlignmentOptions.MidlineRight,
                TextAlignmentOptions.Center,
                TextAlignmentOptions.MidlineLeft
            };
            Vector2[] slotPivot =
            {
                new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(0f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0f, 0.5f)
            };
            for (int si = 0; si < 8; si++)
            {
                var st = TrackText(WsoTheme.CreateText(_noseFocusRoot.transform, "Slot_" + si, "", 9.5f, WsoTheme.WorldBlue, slotAlign[si], _font));
                st.textWrappingMode = TextWrappingModes.NoWrap;
                st.fontStyle = FontStyles.Bold;
                st.raycastTarget = false;
                var srt = st.rectTransform;
                srt.anchorMin = new Vector2(0.5f, 0.5f);
                srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.pivot = slotPivot[si];
                srt.anchoredPosition = slotPos[si];
                srt.sizeDelta = new Vector2(96f, 14f);
                ApplyWorldTextLegibility(st);
                st.gameObject.SetActive(false);
                _noseFocusSlots[si] = st;
                _noseFocusLastText[si] = null;
            }
            _noseFocusRoot.SetActive(false);

            _worldOverlayRoot.SetActive(false);
        }

        // Subtle dark TMP outline keeps bright world-marker text crisp over white clouds (zero background box).
        private static void ApplyWorldTextLegibility(TMP_Text t)
        {
            if (t == null) return;
            try
            {
                t.outlineWidth = 0.16f;
                t.outlineColor = new Color32(6, 10, 14, 225);
            }
            catch
            {
                // Font material may lack an outline sub-mesh; leave plain crisp text.
            }
        }

        private void HideSpotDots()
        {
            for (int i = 0; i < SpotDotPoolSize; i++)
            {
                var dot = _spotDots[i];
                if (dot != null && dot.gameObject.activeSelf) dot.gameObject.SetActive(false);
            }
            HideResupplyTags();
        }

        private void HideResupplyTags()
        {
            for (int i = 0; i < ResupplyTagPoolSize; i++)
            {
                var rt = _resupplyTags[i].Root;
                if (rt != null && rt.activeSelf) rt.SetActive(false);
            }
            if (_noseFocusRoot != null && _noseFocusRoot.activeSelf)
                _noseFocusRoot.SetActive(false);
        }

        private static string FormatHoldReasonTag(WsoFireControl.TargetHoldReason reason, bool ru)
        {
            switch (reason)
            {
                case WsoFireControl.TargetHoldReason.Range:    return ru ? "ДАЛЕКО" : "FAR";
                case WsoFireControl.TargetHoldReason.Angle:    return ru ? "УГОЛ" : "TURN";
                case WsoFireControl.TargetHoldReason.Terrain:  return ru ? "СКАЛА" : "ROCK";
                case WsoFireControl.TargetHoldReason.Reload:   return ru ? "КД" : "RELD";
                case WsoFireControl.TargetHoldReason.Doctrine: return ru ? "ДОКТР." : "DOCT";
                case WsoFireControl.TargetHoldReason.NoAmmo:   return ru ? "НЕТ БК" : "NO AMMO";
                case WsoFireControl.TargetHoldReason.Salvo:    return ru ? "ЗАЛП" : "SALVO";
                case WsoFireControl.TargetHoldReason.Laser:    return ru ? "ЛАЗЕР" : "LASER";
                case WsoFireControl.TargetHoldReason.Armor:    return ru ? "БРОНЯ" : "ARMOR";
                case WsoFireControl.TargetHoldReason.Speed:    return ru ? "СКОРОСТЬ" : "SPEED";
                default: return "";
            }
        }

        private void SetNoseSlot(int idx, string text, Color col)
        {
            var tmp = _noseFocusSlots[idx];
            if (tmp == null) return;
            if (string.IsNullOrEmpty(text))
            {
                if (tmp.gameObject.activeSelf) tmp.gameObject.SetActive(false);
                return;
            }
            if (!tmp.gameObject.activeSelf) tmp.gameObject.SetActive(true);
            if (_noseFocusLastText[idx] != text)
            {
                tmp.text = text;
                _noseFocusLastText[idx] = text;
            }
            if (tmp.color != col) tmp.color = col;
        }

        private void UpdateNoseFocusMarker(Camera cam, WsoFireControl fc, WsoEnergyEW ew, bool ru, int sw, int sh)
        {
            if (_noseFocusRoot == null || fc == null) return;
            var nf = fc.NoseFocus;
            if (nf.Target == null || nf.Target.disabled)
            {
                if (_noseFocusRoot.activeSelf) _noseFocusRoot.SetActive(false);
                return;
            }
            // Skip if already rendered as an active engagement bracket or planned diamond.
            PersistentID nfId = nf.Target.persistentID;
            if (fc.PlannedIntent.Target == nf.Target)
            {
                if (_noseFocusRoot.activeSelf) _noseFocusRoot.SetActive(false);
                return;
            }
            for (int r = 0; r < _reqCount; r++)
            {
                if (_markerReqs[r].TargetId == nfId)
                {
                    if (_noseFocusRoot.activeSelf) _noseFocusRoot.SetActive(false);
                    return;
                }
            }
            if (!TryProjectToCanvas(cam, nf.Target.transform.position, sw, sh, out Vector2 pt))
            {
                if (_noseFocusRoot.activeSelf) _noseFocusRoot.SetActive(false);
                return;
            }

            if (!_noseFocusRoot.activeSelf) _noseFocusRoot.SetActive(true);
            _noseFocusRt.anchoredPosition = pt;

            Color mainCol = nf.ReadyToFire
                ? WsoTheme.WorldPhosphor
                : (nf.HoldReason == WsoFireControl.TargetHoldReason.Terrain || nf.HoldReason == WsoFireControl.TargetHoldReason.NoAmmo ||
                   nf.HoldReason == WsoFireControl.TargetHoldReason.Speed
                    ? WsoTheme.WorldAmber
                    : WsoTheme.WorldBlue);
            Color bracketCol = new Color(mainCol.r, mainCol.g, mainCol.b, 0.78f);
            if (_noseFocusLastColor != bracketCol)
            {
                _noseFocusLastColor = bracketCol;
                if (_noseFocusCorners != null)
                {
                    for (int c = 0; c < _noseFocusCorners.Length; c++)
                        if (_noseFocusCorners[c] != null) _noseFocusCorners[c].color = bracketCol;
                }
            }

            // 8-slot layout: show only active cues (typically 3-4 compact tags).
            string tlStatus = nf.ReadyToFire
                ? (ru ? "ГОТОВ" : "RDY")
                : (nf.Switching ? (ru ? "ПЕРЕХ" : "NEXT") : (ru ? "ВИЖУ" : "SEEN"));
            string tReason = FormatHoldReasonTag(nf.HoldReason, ru);
            bool isJammed = false;
            if (ew != null && ew.ActiveJamLinks != null)
            {
                var links = ew.ActiveJamLinks;
                for (int li = 0; li < links.Count; li++)
                    if (links[li].Target == nf.Target) { isJammed = true; break; }
            }
            string lEw = isJammed ? "JAM" : "";
            string rWpn = !string.IsNullOrEmpty(nf.WeaponCode) ? nf.WeaponCode : "";
            int d10 = Mathf.Clamp(Mathf.RoundToInt(nf.DistKm * 10f), 0, 500);
            string bDist = d10 < RangeKStrings.Length ? RangeKStrings[d10] : "";
            string brState = nf.ReadyToFire ? (ru ? "ПУСК" : "GO") : "";

            SetNoseSlot(0, tlStatus, mainCol);
            SetNoseSlot(1, tReason, WsoTheme.WorldAmber);
            SetNoseSlot(2, "", mainCol);
            SetNoseSlot(3, lEw, WsoTheme.WorldViolet);
            SetNoseSlot(4, rWpn, mainCol);
            SetNoseSlot(5, "", mainCol);
            SetNoseSlot(6, bDist, WsoTheme.TextSub);
            SetNoseSlot(7, brState, WsoTheme.WorldPhosphor);
        }

        private void UpdateWorldOverlays(WsoFireControl fc, WsoDefense def, WsoEnergyEW ew, bool ru,
            WsoResupply resupply = null, bool showResupply = false)
        {
            Camera cam = MainCamera();
            if (cam == null)
            {
                for (int s = 0; s < BracketPoolSize; s++)
                {
                    if (_brackets[s].Root.activeSelf) _brackets[s].Root.SetActive(false);
                    _brackets[s].TargetId = default;
                    _brackets[s].HasDistCache = false;
                }
                if (_plannedRoot.activeSelf) _plannedRoot.SetActive(false);
                if (_zoneRoot.activeSelf) _zoneRoot.SetActive(false);
                HideSpotDots();
                return;
            }

            _placedTagCount = 0;
            _reqCount = 0;
            _overflowBinCount = 0;
            _framedConvoys.Clear();
            int incomingCount = 0;
            int activeUsed = 0;
            int ewUsed = 0;
            bool laserTargetMerged = false; // Laser target already drawn on an incoming missile bracket (no overlapping duplicate)
            int sw = Screen.width, sh = Screen.height;

            // 1. Incoming Enemy Missiles Targeting YOU (Tier 0 — highest urgency, never evicted)
            if (def != null && def.IncomingThreats != null)
            {
                var inc = def.IncomingThreats;
                for (int i = 0; i < inc.Count; i++)
                {
                    var th = inc[i];
                    if (th.Missile == null || th.Missile.disabled) continue;
                    if (!TryProjectToCanvas(cam, th.Missile.transform.position, sw, sh, out Vector2 pt)) continue;

                    int d10 = Mathf.RoundToInt(th.DistMeters * 0.01f);
                    int ttiSec = th.Tti <= 15f ? Mathf.Clamp(Mathf.RoundToInt(th.Tti), 0, 999) : -1;
                    bool isLaserTarget = ew != null && ew.LaserActive && ew.LaserTargetRef == th.Missile;
                    if (isLaserTarget) laserTargetMerged = true;

                    AddMarkerReq(pt, th.Missile.persistentID, WsoTheme.WorldCrimson,
                        WsoProceduralSprites.IconAlert, null, true, true, d10, ttiSec, isLaserTarget, th.Tag, null, 0);
                    incomingCount++;
                }
            }

            // 2. Laser Point-Defense Intercept target (Tier 1)
            if (ew != null && ew.LaserActive && ew.LaserTargetRef != null && !ew.LaserTargetRef.disabled &&
                !laserTargetMerged && !IsAlreadyEngaged(fc, ew.LaserTargetRef))
            {
                if (TryProjectToCanvas(cam, ew.LaserTargetRef.transform.position, sw, sh, out Vector2 pt))
                {
                    AddMarkerReq(pt, ew.LaserTargetRef.persistentID, WsoTheme.WorldPhosphor,
                        WsoProceduralSprites.IconLaser, string.Empty, false, false, 0, -1, false, null, null, 1);
                    activeUsed++;
                }
            }

            // 3. Active Player Fire Control Engagements (Tier 1 — capped to 8 slots so threats always have room)
            if (fc != null && fc.ActiveEngagements != null)
            {
                var eng = fc.ActiveEngagements;
                for (int i = 0; i < eng.Count; i++)
                {
                    var item = eng[i];
                    if (item.Target == null || item.Target.disabled) continue;
                    if (!TryProjectToCanvas(cam, item.Target.transform.position, sw, sh, out Vector2 pt)) continue;
                    if (activeUsed >= 8) { RecordOverflow(pt); continue; }

                    int n = Mathf.Clamp(item.InboundCount, 0, 32);
                    string reasonTag = item.Reason != PriorityReason.None ? PriorityReasonText.BracketTag(ru, item.Reason) : null;
                    string emptyTag = string.IsNullOrEmpty(reasonTag) && fc.IsUnitEmptyEnemy(item.Target) ? EmptyEnemyTag(ru) : null;
                    if (item.IsGunTarget)
                    {
                        string gunTag = !string.IsNullOrEmpty(reasonTag)
                            ? reasonTag
                            : (!string.IsNullOrEmpty(emptyTag)
                                ? emptyTag
                                : (item.LowValue ? PriorityReasonText.LowValueTag(ru) : null));
                        AddMarkerReq(pt, item.Target.persistentID, WsoTheme.WorldAmber,
                            WsoProceduralSprites.IconGun, "GUN", true, false, 0, -1, false, null, gunTag, 1);
                        activeUsed++;
                    }
                    else if (n > 0)
                    {
                        Color cCol = item.IsLaser ? WsoTheme.WorldPhosphor : (item.IsAam ? WsoTheme.WorldBlue : WsoTheme.WorldAmber);
                        string chkTag = item.WeaponShort ?? "";
                        AddMarkerReq(pt, item.Target.persistentID, cCol,
                            WsoProceduralSprites.IconCheck, chkTag, !string.IsNullOrEmpty(chkTag), false, 0, -1, false, null,
                            !string.IsNullOrEmpty(reasonTag) ? reasonTag : emptyTag, 1);
                        activeUsed++;
                    }
                    else if (item.HasLaserLock)
                    {
                        AddMarkerReq(pt, item.Target.persistentID, WsoTheme.WorldPhosphor,
                            WsoProceduralSprites.IconLaser, string.Empty, false, false, 0, -1, false, null,
                            !string.IsNullOrEmpty(reasonTag) ? reasonTag : emptyTag, 1);
                        activeUsed++;
                    }
                }
            }

            // 4. Offensive EW Jam Links (Tier 2 — capped to 3 slots)
            if (ew != null && ew.ActiveJamLinks != null)
            {
                var links = ew.ActiveJamLinks;
                for (int i = 0; i < links.Count; i++)
                {
                    var lk = links[i];
                    var u = lk.Target;
                    if (u == null || u.disabled) continue;
                    if (!TryProjectToCanvas(cam, u.transform.position, sw, sh, out Vector2 pt)) continue;
                    if (ewUsed >= 3) { RecordOverflow(pt); continue; }

                    bool activeThreat = lk.IsSarhSource || lk.IsArh;
                    string jTag = activeThreat ? (lk.IsSarhSource ? SarhTag : ArhTag) : string.Empty;
                    string jamReason = null;
                    if (fc != null && fc.PlannedIntent.Target == u && fc.PlannedIntent.Reason != PriorityReason.None)
                        jamReason = PriorityReasonText.BracketTag(ru, fc.PlannedIntent.Reason);
                    AddMarkerReq(pt, u.persistentID, WsoTheme.WorldViolet,
                        WsoProceduralSprites.IconJamWave, jTag, activeThreat, false, 0, -1, false, null, jamReason, 2);
                    ewUsed++;
                }
            }

            // 4b. Allied Resupply Tags (compact icon + ammo label cleanly above the ally — NO target selection bracket).
            bool combatSuppressResupply = incomingCount > 0 || (def != null && def.UnderAttack);
            int resupplyUsed = 0;
            if (!combatSuppressResupply && showResupply && resupply != null && resupply.UnitsNeedingSupply != null)
            {
                var needList = resupply.UnitsNeedingSupply;
                int maxResupply = Mathf.Clamp(resupply.MaxDisplayedMarkers, 0, ResupplyTagPoolSize);
                for (int i = 0; i < needList.Count && resupplyUsed < maxResupply; i++)
                {
                    var info = needList[i];
                    if (info.Unit == null || info.Unit.disabled) continue;
                    if (!TryProjectToCanvas(cam, info.Unit.transform.position, sw, sh, out Vector2 rPt)) continue;

                    Vector2 tagPt = rPt + new Vector2(0f, 24f);
                    bool crowded = false;
                    for (int r = 0; r < _reqCount; r++)
                    {
                        if ((_markerReqs[r].Pt - tagPt).sqrMagnitude < 22f * 22f)
                        {
                            crowded = true;
                            break;
                        }
                    }
                    if (!crowded)
                    {
                        for (int k = 0; k < resupplyUsed; k++)
                        {
                            if ((_resupplyTags[k].Rt.anchoredPosition - tagPt).sqrMagnitude < 28f * 28f)
                            {
                                crowded = true;
                                break;
                            }
                        }
                    }
                    if (crowded) continue;

                    string rLabel;
                    if (info.SupplyKind != 0)
                    {
                        // Allied supply vehicle: icon + very short ammo-stock percent (БК 78% / AMMO 78%);
                        // fuel-only vehicle has no ammo stock -> short "ТОПЛ" / "FUEL".
                        if (info.AmmoPercent >= 0f)
                            rLabel = (ru ? RuAmmoTagStrings : EnAmmoTagStrings)[Mathf.Clamp(Mathf.RoundToInt(info.AmmoPercent * 100f), 0, 100)];
                        else
                            rLabel = ru ? "\u0422\u041E\u041F\u041B" : "FUEL";
                    }
                    else if (info.AmmoPercent < 0f)
                        rLabel = (ru ? RuAmmoTagStrings : EnAmmoTagStrings)[101];
                    else
                        rLabel = (ru ? RuAmmoTagStrings : EnAmmoTagStrings)[Mathf.Clamp(Mathf.RoundToInt(info.AmmoPercent * 100f), 0, 100)];

                    ref var slot = ref _resupplyTags[resupplyUsed];
                    if (slot.Root == null) continue;
                    if (!slot.Root.activeSelf) slot.Root.SetActive(true);
                    slot.Rt.anchoredPosition = tagPt;
                    // Color coding: blue = ally needs supply, green = can rearm me, amber = fuel provider.
                    Color rCol = info.SupplyKind == 0 ? WsoTheme.WorldBlue
                        : (info.SupplyKind == 1 ? WsoTheme.WorldAmber : WsoTheme.WorldPhosphor);
                    if (slot.LastColor != rCol)
                    {
                        slot.LastColor = rCol;
                        slot.Label.color = rCol;
                        if (slot.Icon != null) slot.Icon.color = rCol;
                    }
                    if (slot.LastText != rLabel)
                    {
                        slot.Label.text = rLabel;
                        slot.LastText = rLabel;
                    }
                    resupplyUsed++;
                }
            }
            if (!combatSuppressResupply && showResupply && resupply != null && resupply.Providers != null && resupply.Providers.Count > 0)
            {
                int provBudget = Mathf.Clamp(resupply.MaxDisplayedMarkers, 1, ResupplyTagPoolSize);
                int provEnd = Mathf.Min(ResupplyTagPoolSize, resupplyUsed + provBudget);
                for (int i = 0; i < resupply.Providers.Count && resupplyUsed < provEnd; i++)
                {
                    var prov = resupply.Providers[i];
                    if (prov.Unit == null || prov.Unit.disabled) continue;
                    if (!TryProjectToCanvas(cam, prov.Unit.transform.position, sw, sh, out Vector2 pPt)) continue;
                    Vector2 pTag = pPt + new Vector2(0f, 24f);
                    bool crowded = false;
                    for (int r = 0; r < _reqCount; r++)
                    {
                        if ((_markerReqs[r].Pt - pTag).sqrMagnitude < 22f * 22f)
                        {
                            crowded = true;
                            break;
                        }
                    }
                    if (!crowded)
                    {
                        for (int k = 0; k < resupplyUsed; k++)
                        {
                            if ((_resupplyTags[k].Rt.anchoredPosition - pTag).sqrMagnitude < 28f * 28f)
                            {
                                crowded = true;
                                break;
                            }
                        }
                    }
                    if (crowded) continue;
                    string pLbl;
                    if (prov.AmmoPercent >= 0f)
                        pLbl = (ru ? RuAmmoTagStrings : EnAmmoTagStrings)[Mathf.Clamp(Mathf.RoundToInt(prov.AmmoPercent * 100f), 0, 100)];
                    else
                        pLbl = (prov.SupplyKind & 2) != 0 ? (ru ? "БК" : "AMMO") : (ru ? "ТОПЛ" : "FUEL");
                    ref var pslot = ref _resupplyTags[resupplyUsed];
                    if (pslot.Root == null) continue;
                    if (!pslot.Root.activeSelf) pslot.Root.SetActive(true);
                    pslot.Rt.anchoredPosition = pTag;
                    Color pCol = (prov.SupplyKind & 2) != 0 ? WsoTheme.WorldPhosphor : WsoTheme.WorldAmber;
                    if (pslot.LastColor != pCol) { pslot.LastColor = pCol; pslot.Label.color = pCol; if (pslot.Icon != null) pslot.Icon.color = pCol; }
                    if (pslot.LastText != pLbl) { pslot.Label.text = pLbl; pslot.LastText = pLbl; }
                    resupplyUsed++;
                }
            }
            for (int i = resupplyUsed; i < ResupplyTagPoolSize; i++)
            {
                var rt = _resupplyTags[i].Root;
                if (rt != null && rt.activeSelf) rt.SetActive(false);
            }

            // 4c. 8-Slot Nose-Focus Target Square (distant/nose-aimed enemy readiness & hold reason).
            UpdateNoseFocusMarker(cam, fc, ew, ru, sw, sh);

            // Observed-only mini-dots (Tier 4 — spatial dedup 18px dot-to-dot, 24px dot-to-bracket; capped to 8 under heavy threat).
            int spotCap = incomingCount >= 4 ? Mathf.Min(8, SpotDotPoolSize) : SpotDotPoolSize;
            int spotUsed = 0;
            if (fc != null && fc.SpottedEnemies != null)
            {
                var spotted = fc.SpottedEnemies;
                PlannedIntentView plannedView = fc.PlannedIntent;
                Unit plannedTarget = plannedView.Target;
                PersistentID plannedPid = plannedTarget != null ? plannedTarget.persistentID : default;
                bool hasPlanned = plannedTarget != null;
                for (int i = 0; i < spotted.Count && spotUsed < spotCap; i++)
                {
                    Unit su = spotted[i];
                    if (su == null || su.disabled) continue;
                    PersistentID sid = su.persistentID;
                    if (hasPlanned && sid == plannedPid) continue;
                    if (!TryProjectToCanvas(cam, su.transform.position, sw, sh, out Vector2 pt)) continue;
                    bool nearBracket = false;
                    for (int r = 0; r < _reqCount; r++)
                    {
                        if (_markerReqs[r].TargetId == sid || (_markerReqs[r].Pt - pt).sqrMagnitude < 24f * 24f)
                        {
                            nearBracket = true;
                            break;
                        }
                    }
                    if (nearBracket) continue;
                    Vector2 dotPt = pt + new Vector2(0f, 16f);
                    bool nearDot = false;
                    for (int d = 0; d < spotUsed; d++)
                    {
                        if ((_spotDots[d].rectTransform.anchoredPosition - dotPt).sqrMagnitude < 18f * 18f)
                        {
                            nearDot = true;
                            break;
                        }
                    }
                    if (nearDot) continue;
                    Image dot = _spotDots[spotUsed];
                    if (dot == null) continue;
                    if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);
                    dot.rectTransform.anchoredPosition = dotPt;
                    dot.rectTransform.localScale = Vector3.one;
                    bool harmless = fc.IsHarmlessEnemy(su);
                    Sprite useSp = harmless ? WsoProceduralSprites.SpotHarmless : WsoProceduralSprites.SpotSeen;
                    if (dot.sprite != useSp) dot.sprite = useSp;
                    dot.color = harmless ? SpotHarmlessCol : SpotSeenCol;
                    spotUsed++;
                }
            }
            for (int i = spotUsed; i < SpotDotPoolSize; i++)
            {
                var dot = _spotDots[i];
                if (dot != null && dot.gameObject.activeSelf) dot.gameObject.SetActive(false);
            }

            // Stable PersistentID slot binding (zero slot-churn flicker).
            // Pass 1: keep every req on the slot already locked to its target.
            for (int s = 0; s < BracketPoolSize; s++) _slotUsed[s] = false;
            for (int r = 0; r < _reqCount; r++)
            {
                _reqAssigned[r] = false;
                _reqToSlot[r] = -1;
            }
            for (int r = 0; r < _reqCount; r++)
            {
                for (int s = 0; s < BracketPoolSize; s++)
                {
                    if (_slotUsed[s] || !_brackets[s].Root.activeSelf || _brackets[s].TargetId != _markerReqs[r].TargetId) continue;
                    _reqToSlot[r] = s;
                    _slotUsed[s] = true;
                    _reqAssigned[r] = true;
                    break;
                }
            }

            // Pass 2: any remaining req takes the first free slot.
            for (int r = 0; r < _reqCount; r++)
            {
                if (_reqAssigned[r]) continue;
                for (int s = 0; s < BracketPoolSize; s++)
                {
                    if (_slotUsed[s]) continue;
                    _reqToSlot[r] = s;
                    _slotUsed[s] = true;
                    _reqAssigned[r] = true;
                    break;
                }
            }

            for (int r = 0; r < _reqCount; r++)
            {
                if (!_reqAssigned[r]) continue;
                ref var req = ref _markerReqs[r];
                int slotIdx = _reqToSlot[r];

                // Dense cluster collapse: when >= 3 brackets sit within 36 px, collapse Tier >= 2 to icon-only.
                bool compact = false;
                if (req.Tier >= 2)
                {
                    int neighbors = 0;
                    for (int m = 0; m < _reqCount; m++)
                    {
                        if (m == r) continue;
                        if ((_markerReqs[m].Pt - req.Pt).sqrMagnitude <= 36f * 36f)
                        {
                            neighbors++;
                            if (neighbors >= 2) { compact = true; break; }
                        }
                    }
                }
                req.Compact = compact;

                if (compact)
                {
                    _pendingTagOffset = new Vector2(0f, 0f);
                    _pendingTagAlign = 0;
                    _pendingTagCrowded = true;
                }
                else if (req.HasLabel || !string.IsNullOrEmpty(req.ReasonTag))
                    SeparateTag2D(req.Pt, r, !req.IsIncoming);
                else
                {
                    _pendingTagOffset = new Vector2(21f, 0f);
                    _pendingTagAlign = 0;
                    _pendingTagCrowded = false;
                }

                string label = _pendingTagCrowded ? string.Empty : req.Label;
                if (!_pendingTagCrowded && req.IsIncoming)
                    label = IncomingLabel(slotIdx, in req);

                // Whole-convoy framing: one frame per convoy, observed live members only, never on JAM marks.
                ref var slot = ref _brackets[slotIdx];
                Vector2 bracketPt = req.Pt;
                string convoySuffix = null;
                bool convoyFramed = false;
                if (fc != null && req.Tier != 2 &&
                    fc.TryGetConvoyId(req.TargetId, out int convoyId) &&
                    !_framedConvoys.Contains(convoyId))
                {
                    int convoyN = fc.CopyConvoyMembers(req.TargetId, _convoyScratch);
                    if (convoyN >= 2)
                    {
                        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                        int vis = 0;
                        for (int ci = 0; ci < convoyN; ci++)
                        {
                            Unit mu = _convoyScratch[ci];
                            if (mu == null || mu.disabled) continue;
                            if (!TryProjectToCanvas(cam, mu.transform.position, sw, sh, out Vector2 mp)) continue;
                            if (mp.x < minX) minX = mp.x;
                            if (mp.x > maxX) maxX = mp.x;
                            if (mp.y < minY) minY = mp.y;
                            if (mp.y > maxY) maxY = mp.y;
                            vis++;
                        }
                        if (vis >= 2)
                        {
                            float halfW = Mathf.Clamp((maxX - minX) * 0.5f + 16f, 18f, 140f);
                            float halfH = Mathf.Clamp((maxY - minY) * 0.5f + 14f, 16f, 90f);
                            bracketPt = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
                            PositionFourCornerBracket(slot.Corners, halfW, halfH, 13f);
                            _pendingTagAlign = 0;
                            if (!compact) _pendingTagOffset = new Vector2(halfW + 10f, 0f);
                            convoyFramed = true;
                            _framedConvoys.Add(convoyId);
                            if (!compact && !_pendingTagCrowded)
                            {
                                if (slot.LastConvoyCount != convoyN || slot.LastConvoyRu != ru)
                                {
                                    slot.LastConvoyCount = convoyN;
                                    slot.LastConvoyRu = ru;
                                    slot.LastConvoySuffix = ru
                                        ? "\u041A\u041E\u041D\u0412\u041E\u0419 x" + convoyN
                                        : "CONVOY x" + convoyN;
                                }
                                convoySuffix = slot.LastConvoySuffix;
                            }
                        }
                    }
                }
                if (!convoyFramed)
                {
                    // Pooled slots never stay stretched after the convoy dies or leaves view.
                    PositionFourCornerBracket(slot.Corners, StandardHalfSpan, StandardHalfSpan, StandardArmSize);
                    if (slot.LastConvoyCount != 0 || slot.LastConvoySuffix != null)
                    {
                        slot.LastConvoyCount = 0;
                        slot.LastConvoySuffix = null;
                        slot.LastConvoyRu = false;
                    }
                }

                SetBracketSlot(slotIdx, bracketPt, req.TargetId, req.Col, req.Symbol, label,
                    _pendingTagCrowded ? null : req.ReasonTag, compact, convoySuffix);
            }

            // Recycle every slot that this frame's reqs did not claim.
            for (int s = 0; s < BracketPoolSize; s++)
            {
                if (_slotUsed[s]) continue;
                if (_brackets[s].Root.activeSelf) _brackets[s].Root.SetActive(false);
                _brackets[s].TargetId = default;
                _brackets[s].HasDistCache = false;
                _brackets[s].LastIncomingText = null;
            }

            // 5. Planned-Target Pre-Intent Marker (only if not already covered by an active bracket)
            if (fc != null && fc.PlannedIntent.Target != null && !fc.PlannedIntent.Target.disabled)
            {
                PlannedIntentView pi = fc.PlannedIntent;
                PersistentID pid = pi.Target.persistentID;
                bool alreadyShown = false;
                for (int s = 0; s < BracketPoolSize; s++)
                {
                    if (_slotUsed[s] && _brackets[s].TargetId == pid)
                    {
                        alreadyShown = true;
                        break;
                    }
                }

                if (!alreadyShown)
                {
                    bool onScreen = TryProjectToCanvas(cam, pi.Target.transform.position, sw, sh, out Vector2 pPt);
                    if (!onScreen)
                    {
                        // Off-screen pre-intent: clamp to the actual logical canvas rect so ultrawide/4:3
                        // never clip or float inward, and guard NaN/Inf/zero-vector behind camera.
                        Rect wr = _worldOverlayRt != null ? _worldOverlayRt.rect : new Rect(-960f, -540f, 1920f, 1080f);
                        float edgeX = Mathf.Max(100f, wr.width * 0.5f - 96f);
                        float edgeY = Mathf.Max(80f, wr.height * 0.5f - 72f);
                        Vector3 sp = cam.WorldToScreenPoint(pi.Target.transform.position);
                        if (float.IsNaN(sp.x) || float.IsInfinity(sp.x) || float.IsNaN(sp.y) || float.IsInfinity(sp.y) || float.IsNaN(sp.z) || float.IsInfinity(sp.z))
                        {
                            pPt = new Vector2(0f, -edgeY);
                        }
                        else
                        {
                            bool behind = sp.z < 0f;
                            if (behind)
                            {
                                sp.x = sw - sp.x;
                                sp.y = sh - sp.y;
                            }
                            float dx = sp.x - sw * 0.5f;
                            float dy = sp.y - sh * 0.5f;
                            if (Mathf.Abs(dx) < 0.001f && Mathf.Abs(dy) < 0.001f)
                            {
                                pPt = new Vector2(0f, behind ? -edgeY : 0f);
                            }
                            else
                            {
                                float sx = Mathf.Abs(dx) > 0.0001f ? edgeX / Mathf.Abs(dx) : float.MaxValue;
                                float sy = Mathf.Abs(dy) > 0.0001f ? edgeY / Mathf.Abs(dy) : float.MaxValue;
                                float s = Mathf.Min(sx, sy);
                                if (s == float.MaxValue) s = 0f;
                                pPt = new Vector2(Mathf.Clamp(dx * s, -edgeX, edgeX), Mathf.Clamp(dy * s, -edgeY, edgeY));
                            }
                        }
                    }

                    if (!_plannedRoot.activeSelf) _plannedRoot.SetActive(true);
                    _plannedRt.anchoredPosition = pPt;
                    // Static marker: no acquire zoom, no breathing pulse ("ближе-дальше").
                    _plannedRt.localScale = Vector3.one;

                    string act = pi.ActionShort ?? string.Empty;
                    string wpn = pi.WeaponCode ?? string.Empty;
                    WsoIntentIcon pIcon = pi.IntentIcon;
                    bool ready = act.StartsWith("CCIP", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(act, "FIRING", StringComparison.OrdinalIgnoreCase);
                    bool turning = act.StartsWith("ALIGN", StringComparison.OrdinalIgnoreCase) ||
                                   act.StartsWith("TURN", StringComparison.OrdinalIgnoreCase) ||
                                   act.StartsWith("CLIMB", StringComparison.OrdinalIgnoreCase);
                    Color pCol = ready ? WsoTheme.WorldPhosphor : (turning ? WsoTheme.WorldAmber : WsoTheme.WorldBlue);

                    if (_plannedLastColor != pCol)
                    {
                        _plannedLastColor = pCol;
                        _plannedDiamond.color = pCol;
                        _plannedIntentIcon.color = pCol;
                        _plannedLabel.color = pCol;
                    }

                    if (_plannedLastIntentIcon != pIcon ||
                        !string.Equals(_plannedLastWpnCode, wpn, StringComparison.Ordinal) ||
                        !string.Equals(_plannedLastAction, act, StringComparison.Ordinal))
                    {
                        _plannedLastIntentIcon = pIcon;
                        _plannedLastWpnCode = wpn;
                        _plannedLastAction = act;
                        string txt;
                        if (wpn.Length > 0 && act.Length > 0)
                            txt = wpn + " " + act;
                        else if (wpn.Length > 0)
                            txt = wpn;
                        else if (act.Length > 0)
                            txt = act;
                        else
                            txt = string.Empty;

                        _plannedLabel.text = txt;
                        bool hasIcon = pIcon != WsoIntentIcon.None;
                        bool hasTxt = txt.Length > 0;
                        if (_plannedIntentIcon.gameObject.activeSelf != hasIcon)
                            _plannedIntentIcon.gameObject.SetActive(hasIcon);
                        if (_plannedLabel.gameObject.activeSelf != hasTxt)
                            _plannedLabel.gameObject.SetActive(hasTxt);
                        if (hasIcon)
                            _plannedIntentIcon.sprite = WsoProceduralSprites.GetIntentIcon(pIcon);

                        if (hasIcon && hasTxt)
                        {
                            // Place intent icon + weapon/action to the RIGHT of diamond (clears vanilla distance below).
                            _plannedIntentIcon.rectTransform.anchoredPosition = new Vector2(31f, 0f);
                            _plannedLabel.rectTransform.anchoredPosition = new Vector2(41f, 0f);
                        }
                        else if (hasIcon)
                        {
                            _plannedIntentIcon.rectTransform.anchoredPosition = new Vector2(31f, 0f);
                        }
                        else if (hasTxt)
                        {
                            _plannedLabel.rectTransform.anchoredPosition = new Vector2(24f, 0f);
                        }
                    }

                    // Explicit "! <reason>" line above the diamond (zero alloc: dirty-checked).
                    // Empty-enemy cue shows when no priority reason overrides it; low-value note is fallback.
                    bool plannedEmpty = fc.IsUnitEmptyEnemy(pi.Target);
                    if (_plannedLastReason != pi.Reason || _plannedLastLowValue != pi.LowValue ||
                        _plannedLastReasonRu != ru || _plannedLastEmpty != plannedEmpty)
                    {
                        _plannedLastReason = pi.Reason;
                        _plannedLastLowValue = pi.LowValue;
                        _plannedLastReasonRu = ru;
                        _plannedLastEmpty = plannedEmpty;
                        bool hasReason = pi.Reason != PriorityReason.None;
                        bool showEmpty = !hasReason && plannedEmpty;
                        bool showLow = !hasReason && !showEmpty && pi.LowValue;
                        bool show = hasReason || showEmpty || showLow;
                        if (_plannedReasonLabel.gameObject.activeSelf != show)
                            _plannedReasonLabel.gameObject.SetActive(show);
                        if (show)
                        {
                            _plannedReasonLabel.text = hasReason
                                ? "! " + PriorityReasonText.Short(ru, pi.Reason)
                                : (showEmpty ? EmptyEnemyTag(ru) : PriorityReasonText.LowValueTag(ru));
                            _plannedReasonLabel.color = (pi.Reason == PriorityReason.Incoming || pi.Reason == PriorityReason.Urgent)
                                ? WsoTheme.WorldCrimson : WsoTheme.WorldAmber;
                            float rw = Mathf.Min(150f, _plannedReasonLabel.preferredWidth);
                            _plannedReasonLabel.rectTransform.sizeDelta = new Vector2(rw + 4f, 16f);
                        }
                    }
                }
                else if (_plannedRoot.activeSelf)
                {
                    _plannedRoot.SetActive(false);
                }
            }
            else if (_plannedRoot.activeSelf)
            {
                _plannedRoot.SetActive(false);
            }

            // 6. Priority Zone Beacon
            if (fc != null && fc.HasPriorityZone)
            {
                Vector3 zoneWorld = fc.PriorityZonePos.AsVector3() + Datum.originPosition;
                if (TryProjectToCanvas(cam, zoneWorld, sw, sh, out Vector2 zPt))
                {
                    if (!_zoneRoot.activeSelf) _zoneRoot.SetActive(true);
                    _zoneRt.anchoredPosition = zPt;
                    // Radius is the missing information (the beacon position already shows where it is).
                    int tenthKm = Mathf.RoundToInt(fc.PriorityZoneRadius * 0.01f);
                    if (tenthKm != _lastZoneTenthKm || ru != _lastZoneRu)
                    {
                        _lastZoneTenthKm = tenthKm;
                        _lastZoneRu = ru;
                        _zoneLabel.text = (ru ? "\u0417\u041E\u041D\u0410 " : "ZONE ") + WsoTheme.FmtKm(fc.PriorityZoneRadius * 0.001f) + (ru ? " \u043A\u043C \u00B7 x2.0" : " km \u00B7 x2.0");
                    }
                }
                else if (_zoneRoot.activeSelf)
                {
                    _zoneRoot.SetActive(false);
                }
            }
            else if (_zoneRoot.activeSelf)
            {
                _zoneRoot.SetActive(false);
            }

            // Single "+N" cluster overflow badge over the densest suppressed 160px cell (when N >= 2).
            if (_clusterCountLabel != null)
            {
                int bestBin = -1;
                int bestCnt = 1;
                for (int b = 0; b < _overflowBinCount; b++)
                {
                    if (_overflowCounts[b] > bestCnt)
                    {
                        bestCnt = _overflowCounts[b];
                        bestBin = b;
                    }
                }
                if (bestBin >= 0)
                {
                    if (!_clusterCountLabel.gameObject.activeSelf) _clusterCountLabel.gameObject.SetActive(true);
                    _clusterCountLabel.rectTransform.anchoredPosition = _overflowCenters[bestBin] + new Vector2(0f, 34f);
                    int idx = Mathf.Min(bestCnt, PlusNStrings.Length - 1);
                    if (_lastClusterCountShown != idx)
                    {
                        _lastClusterCountShown = idx;
                        _clusterCountLabel.text = PlusNStrings[idx];
                    }
                }
                else if (_clusterCountLabel.gameObject.activeSelf)
                {
                    _clusterCountLabel.gameObject.SetActive(false);
                    _lastClusterCountShown = -1;
                }
            }
        }

        private void RecordOverflow(Vector2 pt)
        {
            for (int b = 0; b < _overflowBinCount; b++)
            {
                if ((_overflowCenters[b] - pt).sqrMagnitude <= 160f * 160f)
                {
                    int n = _overflowCounts[b];
                    _overflowCenters[b] = (_overflowCenters[b] * n + pt) / (n + 1);
                    _overflowCounts[b] = n + 1;
                    return;
                }
            }
            if (_overflowBinCount < OverflowBinsCap)
            {
                _overflowCenters[_overflowBinCount] = pt;
                _overflowCounts[_overflowBinCount] = 1;
                _overflowBinCount++;
            }
        }

        private void AddMarkerReq(
            Vector2 pt, PersistentID targetId, Color col, Sprite symbol, string label,
            bool hasLabel, bool isIncoming, int distTenths, int ttiSec, bool pdMerged, string rawTag, string reasonTag = null, byte tier = 1)
        {
            for (int i = 0; i < _reqCount; i++)
            {
                if (_markerReqs[i].TargetId == targetId) return;
            }
            if (_reqCount >= BracketPoolSize)
            {
                RecordOverflow(pt);
                return;
            }
            ref var r = ref _markerReqs[_reqCount++];
            r.Pt = pt;
            r.TargetId = targetId;
            r.Col = col;
            r.Symbol = symbol;
            r.Label = label;
            r.HasLabel = hasLabel;
            r.IsIncoming = isIncoming;
            r.DistTenths = distTenths;
            r.TtiSec = ttiSec;
            r.PdMerged = pdMerged;
            r.RawTag = rawTag;
            r.ReasonTag = reasonTag;
            r.Tier = tier;
            r.Compact = false;
        }

        // Zero-GC incoming label cache: compare primitive fields instead of allocating a composed key.
        private string IncomingLabel(int slotIdx, in WorldMarkerReq req)
        {
            ref var b = ref _brackets[slotIdx];
            if (b.HasDistCache &&
                b.LastDistTenths == req.DistTenths &&
                b.LastTtiSec == req.TtiSec &&
                b.LastPdMerged == req.PdMerged &&
                string.Equals(b.LastTag, req.RawTag, StringComparison.Ordinal) &&
                b.LastIncomingText != null)
            {
                return b.LastIncomingText;
            }

            // Ultra-short high-value cue: seconds when the hit is near, else range.
            string label = req.TtiSec >= 0
                ? SecStrings[req.TtiSec]
                : (req.DistTenths >= 0 && req.DistTenths < RangeKStrings.Length
                    ? RangeKStrings[req.DistTenths]
                    : (WsoTheme.FmtKm(Mathf.Max(0, req.DistTenths) * 0.1f) + "k"));
            if (req.PdMerged) label += " PD";

            b.LastTag = req.RawTag;
            b.LastDistTenths = req.DistTenths;
            b.LastTtiSec = req.TtiSec;
            b.LastPdMerged = req.PdMerged;
            b.HasDistCache = true;
            b.LastIncomingText = label;
            return label;
        }

        private void SetBracketSlot(int idx, Vector2 localPt, PersistentID targetId, Color col, Sprite symbol, string label,
            string reasonTag, bool compact = false, string convoySuffix = null)
        {
            ref var slot = ref _brackets[idx];
            if (!slot.Root.activeSelf) slot.Root.SetActive(true);
            slot.TargetId = targetId;
            if ((slot.Rt.anchoredPosition - localPt).sqrMagnitude > 0.25f)
                slot.Rt.anchoredPosition = localPt;
            // Static marker: always unit scale, no acquire zoom, no breathing pulse.
            if (slot.Rt.localScale != Vector3.one) slot.Rt.localScale = Vector3.one;
            if (slot.TagRow != null)
            {
                if ((slot.TagRow.anchoredPosition - _pendingTagOffset).sqrMagnitude > 0.25f)
                    slot.TagRow.anchoredPosition = _pendingTagOffset;
            }

            if (slot.LastColor != col)
            {
                slot.LastColor = col;
                for (int c = 0; c < 4; c++) slot.Corners[c].color = col;
                if (slot.SingleReticle != null) slot.SingleReticle.color = col;
                slot.Symbol.color = col;
                slot.Label.color = col;
            }

            if (_appliedReticleStyle != ReticleStyle)
            {
                _appliedReticleStyle = ReticleStyle;
                Sprite retSp = ReticleStyle == MarkerReticleStyle.AceBox ? WsoProceduralSprites.ReticleAceBox
                    : (ReticleStyle == MarkerReticleStyle.Triangle ? WsoProceduralSprites.ReticleTriangle
                    : (ReticleStyle == MarkerReticleStyle.Diamond ? WsoProceduralSprites.ReticleDiamond : null));
                bool useSingle = retSp != null;
                for (int s = 0; s < BracketPoolSize; s++)
                {
                    if (_brackets[s].Corners != null)
                        for (int c = 0; c < 4; c++)
                            _brackets[s].Corners[c].gameObject.SetActive(!useSingle);
                    if (_brackets[s].SingleReticle != null)
                    {
                        _brackets[s].SingleReticle.gameObject.SetActive(useSingle);
                        if (useSingle) _brackets[s].SingleReticle.sprite = retSp;
                    }
                }
            }

            if (slot.LastCompact != compact || _appliedReticleStyle != ReticleStyle)
            {
                slot.LastCompact = compact;
                bool useSingle = ReticleStyle != MarkerReticleStyle.Brackets && slot.SingleReticle != null;
                if (slot.Corners != null)
                    for (int c = 0; c < 4; c++)
                        slot.Corners[c].gameObject.SetActive(!compact && !useSingle);
                if (slot.SingleReticle != null)
                    slot.SingleReticle.gameObject.SetActive(!compact && useSingle);
            }

            if (slot.LastSymbol != symbol)
            {
                slot.LastSymbol = symbol;
                slot.Symbol.sprite = symbol;
            }

            // Compose "label !REASON" only when either part changes (zero per-frame allocations).
            string baseLabel = label;
            bool hasReason = !string.IsNullOrEmpty(reasonTag);
            if (!string.Equals(slot.LastBaseLabel, baseLabel, StringComparison.Ordinal) ||
                !string.Equals(slot.LastReasonTag, reasonTag, StringComparison.Ordinal) ||
                !string.Equals(slot.LastTagConvoySuffix, convoySuffix, StringComparison.Ordinal))
            {
                slot.LastBaseLabel = baseLabel;
                slot.LastReasonTag = reasonTag;
                slot.LastTagConvoySuffix = convoySuffix;
                // Reason first so a truncated tag can never hide the "! <why>" marker.
                if (!hasReason) slot.LastComposedLabel = baseLabel;
                else if (string.IsNullOrEmpty(baseLabel)) slot.LastComposedLabel = reasonTag;
                else slot.LastComposedLabel = reasonTag + " " + baseLabel;
                if (!string.IsNullOrEmpty(convoySuffix))
                    slot.LastComposedLabel = string.IsNullOrEmpty(slot.LastComposedLabel)
                        ? convoySuffix : slot.LastComposedLabel + " " + convoySuffix;
            }
            string composedLabel = slot.LastComposedLabel;
            if (!string.Equals(slot.LastText, composedLabel, StringComparison.Ordinal) || slot.LastAlign != _pendingTagAlign)
            {
                slot.LastText = composedLabel;
                slot.LastAlign = _pendingTagAlign;
                slot.Label.text = composedLabel;

                bool hasLabel = !string.IsNullOrEmpty(composedLabel);
                if (slot.Label.gameObject.activeSelf != hasLabel) slot.Label.gameObject.SetActive(hasLabel);

                if (hasLabel)
                {
                    if (_pendingTagAlign == 0)
                    {
                        // Right of reticle (clears vanilla top unit name & bottom distance).
                        slot.Label.rectTransform.pivot = new Vector2(0f, 0.5f);
                        slot.Label.alignment = TextAlignmentOptions.MidlineLeft;
                        slot.Symbol.rectTransform.anchoredPosition = new Vector2(8f, 0f);
                        slot.Label.rectTransform.anchoredPosition = new Vector2(20f, 0f);
                    }
                    else if (_pendingTagAlign == 1)
                    {
                        // Left of reticle, right-aligned.
                        slot.Label.rectTransform.pivot = new Vector2(1f, 0.5f);
                        slot.Label.alignment = TextAlignmentOptions.MidlineRight;
                        slot.Symbol.rectTransform.anchoredPosition = new Vector2(-8f, 0f);
                        slot.Label.rectTransform.anchoredPosition = new Vector2(-20f, 0f);
                    }
                    else
                    {
                        // Centered cleanly below (-36) or above (+36).
                        slot.Label.rectTransform.pivot = new Vector2(0f, 0.5f);
                        slot.Label.alignment = TextAlignmentOptions.MidlineLeft;
                        float tw = Mathf.Min(132f, slot.Label.preferredWidth);
                        float totalW = 19f + 3f + tw;
                        float leftX = -totalW * 0.5f;
                        slot.Symbol.rectTransform.anchoredPosition = new Vector2(leftX + 9.5f, 0f);
                        slot.Label.rectTransform.anchoredPosition = new Vector2(leftX + 22f, 0f);
                    }
                }
                else
                {
                    // Icon-only marker: symbol cleanly placed beside reticle (never colliding with vanilla text).
                    slot.Symbol.rectTransform.anchoredPosition = _pendingTagAlign == 1 ? new Vector2(-8f, 0f) : new Vector2(8f, 0f);
                }
            }
        }

        private const string EmptyTagRu = "\u0412\u0420\u0410\u0413 \u041F\u0423\u0421\u0422";
        private const string EmptyTagEn = "TGT EMPTY";

        private static string EmptyEnemyTag(bool ru) => ru ? EmptyTagRu : EmptyTagEn;

        // Pre-built resupply label fragments: zero per-frame string allocation.
        private static readonly string[] RuAmmoTagStrings = BuildPercentTagStrings("\u0411\u041A ");
        private static readonly string[] EnAmmoTagStrings = BuildPercentTagStrings("AMMO ");

        private static string[] BuildPercentTagStrings(string prefix)
        {
            var arr = new string[102];
            for (int i = 0; i <= 100; i++)
                arr[i] = prefix + i + "%";
            arr[101] = prefix.Trim();
            return arr;
        }

        private static bool IsAlreadyEngaged(WsoFireControl fc, Unit target)
        {
            if (fc == null || target == null || fc.ActiveEngagements == null) return false;
            var list = fc.ActiveEngagements;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Target == target) return true;
            return false;
        }
    }
}
