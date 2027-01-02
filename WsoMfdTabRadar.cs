using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SALVO
{
    public sealed partial class WsoMfdConsole
    {
        // =====================================================================
        // Physical Hollow 4-Rail 20-OSB Cockpit Bezel + Interactive TAC Scope
        // =====================================================================
        private const float BezelW = 1356f;
        private const float BezelH = 852f;
        private const int RadarBlipPool = 24;
        private const float RadarScopeDiam = 456f;
        private float _tacRangeM = 36000f;
        private bool _hangarDemoZoneActive;
        private Vector2 _hangarDemoZoneNorm;
        private float _hangarDemoZoneKm;

        private sealed class TacScopePointerHandler : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            public Action<Vector2> OnPlaceZone;
            private RectTransform _rt;

            private void Awake() { _rt = transform as RectTransform; }

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData == null) return;
                if (eventData.button == PointerEventData.InputButton.Right)
                    Emit(eventData);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (eventData == null) return;
                Emit(eventData);
            }

            private void Emit(PointerEventData eventData)
            {
                if (_rt == null) _rt = transform as RectTransform;
                if (_rt == null) return;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                    OnPlaceZone?.Invoke(local);
            }
        }

        private struct TacBlipInfo
        {
            public bool Active;
            public Unit TargetUnit;
            public string Name;
            public string KindLabel;
            public float DistKm;
            public string Status;
            public string Plan;
            public Color Col;
            public Vector2 Pos;
        }

        // 20 physical OSB bezel buttons (0..4 top presets, 5..9 left EW, 10..14 right pages, 15..19 bottom ctrl)
        private readonly GameObject[] _osbGo = new GameObject[20];
        private readonly Image[] _osbBg = new Image[20];
        private readonly Image[] _osbBd = new Image[20];
        private readonly Image[] _osbGlow = new Image[20];
        private readonly Image[] _osbLed = new Image[20];
        private readonly Image[] _osbLedHalo = new Image[20];
        private readonly TMP_Text[] _osbTxt = new TMP_Text[20];
        private bool _landedOnRadarOnce;
        private float _nextTacRefresh;

        // Tab 4: Tactical Scope UI refs
        private GameObject _tacScopeCard, _tacProfCard, _tacStatCard, _tacJumpCard, _tacRngBtn;
        private RectTransform _tacSweepRt;
        private Image _tacSweepImg;
        private RectTransform _tacZoneRt;
        private Image _tacZoneImg;
        private RectTransform _tacSelRingRt;
        private Image _tacSelRingImg;
        private TMP_Text _tacModeTag, _tacSensorTxt, _tacRangeLbl, _tacInspTxt, _tacFooterTxt;
        private readonly TMP_Text[] _tacLegendLbl = new TMP_Text[4];
        private readonly Image[] _tacBlips = new Image[RadarBlipPool];
        private readonly TacBlipInfo[] _tacBlipData = new TacBlipInfo[RadarBlipPool];
        private readonly TMP_Text[] _tacBlipLabels = new TMP_Text[5];
        private int _tacSelectedBlip = -1;
        private int _tacHoveredBlip = -1;
        private TMP_Text _tacBandC, _tacBandM, _tacBandF;
        private TMP_Text _tacProfHdr, _tacPresetBig, _tacDocLine, _tacPillsLine;
        private TMP_Text _tacStatHdr;
        private readonly TMP_Text[] _tacStatVal = new TMP_Text[4];
        private readonly TMP_Text[] _tacStatLbl = new TMP_Text[4];
        private TMP_Text _tacJumpHdr;
        private readonly TMP_Text[] _tacJumpTitle = new TMP_Text[4];
        private readonly TMP_Text[] _tacJumpSub = new TMP_Text[4];

        // 5 clearly labeled tactical examples shown in Hangar / Main Menu
        private static readonly Vector2[] HangarExPos =
        {
            new Vector2(0.09f, -0.02f),  // Close <6k: CI-22 Cricket (clear of CLOSE 6k ring label)
            new Vector2(-0.38f, 0.34f),  // Mid 6-18k: SAM Radar
            new Vector2(0.42f, 0.48f),   // Far >18k: Cruise Missile
            new Vector2(-0.32f, -0.26f), // Mid: Empty MBT
            new Vector2(0.32f, -0.32f),  // Ally low ammo
        };
        private static readonly Vector2[] HangarExLabelOff =
        {
            new Vector2(72f, -15f),
            new Vector2(-10f, 16f),
            new Vector2(26f, 15f),
            new Vector2(0f, -15f),
            new Vector2(0f, -15f),
        };
        private static readonly int[] HangarExKind = { 0, 0, 0, 2, 3 }; // 0=red threat, 2=gray empty, 3=blue ammo

        private void BuildPhysicalBezel(Transform win)
        {
            // Transparent container so the 1220x740 glass center is 100% hollow & translucent!
            var chassis = new GameObject("SALVO_OSB_Bezel", typeof(RectTransform));
            chassis.transform.SetParent(win, false);
            chassis.transform.SetAsFirstSibling();
            var crt = chassis.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = new Vector2(BezelW, BezelH);

            float railH = (BezelH - WinH) * 0.5f; // 56px
            float railW = (BezelW - WinW) * 0.5f; // 68px

            // 4 solid machined anodized-metal rail bars around the hollow glass opening
            // (no ChamferBorder12 overlay -> razor-clean 90-degree corners with zero artifacts!)
            BuildBezelRail(chassis.transform, "TopRail", new Vector2(0f, WinH * 0.5f + railH * 0.5f), new Vector2(BezelW, railH), 0);
            BuildBezelRail(chassis.transform, "BotRail", new Vector2(0f, -(WinH * 0.5f + railH * 0.5f)), new Vector2(BezelW, railH), 1);
            BuildBezelRail(chassis.transform, "LeftRail", new Vector2(-(WinW * 0.5f + railW * 0.5f), 0f), new Vector2(railW, WinH), 2);
            BuildBezelRail(chassis.transform, "RightRail", new Vector2(WinW * 0.5f + railW * 0.5f, 0f), new Vector2(railW, WinH), 3);

            // 4 corner hardware hex bolts (recessed washer + brushed head + slot + specular dot)
            Vector2[] boltAnchors = { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
            Vector2[] boltOffsets = { new Vector2(20f, -20f), new Vector2(-20f, -20f), new Vector2(20f, 20f), new Vector2(-20f, 20f) };
            for (int i = 0; i < 4; i++)
            {
                var washer = WsoTheme.CreateImage(chassis.transform, "Washer_" + i, WsoProceduralSprites.Circle,
                    new Color(0.03f, 0.035f, 0.04f, 0.92f), false, Image.Type.Simple);
                var wrt = washer.rectTransform;
                wrt.anchorMin = boltAnchors[i];
                wrt.anchorMax = boltAnchors[i];
                wrt.pivot = new Vector2(0.5f, 0.5f);
                wrt.anchoredPosition = boltOffsets[i];
                wrt.sizeDelta = new Vector2(14f, 14f);

                var bolt = WsoTheme.CreateImage(washer.transform, "Head", WsoProceduralSprites.Circle,
                    new Color(0.30f, 0.34f, 0.36f, 0.96f), false, Image.Type.Simple);
                bolt.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                bolt.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                bolt.rectTransform.sizeDelta = new Vector2(10f, 10f);

                var slot = WsoTheme.CreateImage(bolt.transform, "Slot", WsoProceduralSprites.Solid,
                    new Color(0.06f, 0.07f, 0.08f, 0.95f), false, Image.Type.Simple);
                slot.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                slot.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                slot.rectTransform.sizeDelta = new Vector2(7f, 1.5f);
                slot.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 37f + 18f);

                var spec = WsoTheme.CreateImage(bolt.transform, "Spec", WsoProceduralSprites.Circle,
                    new Color(0.88f, 0.92f, 0.94f, 0.36f), false, Image.Type.Simple);
                spec.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                spec.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                spec.rectTransform.anchoredPosition = new Vector2(-2f, 2f);
                spec.rectTransform.sizeDelta = new Vector2(2.5f, 2.5f);
            }

            // Etched silkscreen corner labels on machined bezel
            Color silkCol = new Color(0.76f, 0.80f, 0.79f, 0.42f);
            var silkTL = MakeText(chassis.transform, "SilkTL", "MFD-1", 9f, silkCol, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(silkTL.rectTransform, 44f, 19f, 64f, 16f);
            var silkBR = MakeText(chassis.transform, "SilkBR", "[6] MFD", 9f, silkCol, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            var sbrRt = silkBR.rectTransform;
            sbrRt.anchorMin = new Vector2(1f, 0f);
            sbrRt.anchorMax = new Vector2(1f, 0f);
            sbrRt.pivot = new Vector2(1f, 0f);
            sbrRt.anchoredPosition = new Vector2(-44f, 19f);
            sbrRt.sizeDelta = new Vector2(68f, 16f);

            // TOP RAIL (5 OSB Presets: AIR / SEAD / HEAVY / ECON / CUST)
            string[] topLbl = { "AIR", "SEAD", "HEAVY", "ECON", "CUST" };
            Doctrine[] topDocs = { Doctrine.AirFirst, Doctrine.SEADFirst, Doctrine.HeavyFirst, Doctrine.Economy, Doctrine.Custom };
            string[] topPresets = { "AirFirst", "SEADFirst", "HeavyFirst", "Economy", "Custom" };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                float x = (i - 2) * 196f;
                CreateOsbButton(chassis.transform, i, new Vector2(x, BezelH * 0.5f - 28f), new Vector2(142f, 34f), 0,
                    topLbl[i], () =>
                    {
                        SetDoctrine?.Invoke(topDocs[idx]);
                        SetActivePreset?.Invoke(topPresets[idx]);
                        _audio?.PlayToggle(true);
                        _dirty = true;
                    });
            }

            // LEFT RAIL (5 OSB Combat/EW switches: FLR / ECM / LSR / POD / AAM)
            string[] leftLbl = { "FLR", "ECM", "LSR", "POD", "AAM" };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                float y = (2 - i) * 124f;
                CreateOsbButton(chassis.transform, 5 + i, new Vector2(-BezelW * 0.5f + 35f, y), new Vector2(54f, 66f), 2,
                    leftLbl[i], () => OnOsbLeftClick(idx));
            }

            // RIGHT RAIL (5 OSB Pages: TAC / ORDN / PRIO / DEF / CFG)
            string[] rightLbl = { "TAC", "ORDN", "PRIO", "DEF", "CFG" };
            int[] rightTabs = { 4, 0, 1, 2, 3 };
            for (int i = 0; i < 5; i++)
            {
                int targetTab = rightTabs[i];
                float y = (2 - i) * 124f;
                CreateOsbButton(chassis.transform, 10 + i, new Vector2(BezelW * 0.5f - 35f, y), new Vector2(54f, 66f), 3,
                    rightLbl[i], () => SetActiveTab(targetTab));
            }

            // BOTTOM RAIL (5 OSB Cockpit controls: ARM / AUDIO / EN/RU / TOUR / EXIT)
            string[] botLbl = { "ARM", "AUDIO", "EN/RU", "TOUR", "EXIT" };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                float x = (i - 2) * 196f;
                CreateOsbButton(chassis.transform, 15 + i, new Vector2(x, -BezelH * 0.5f + 28f), new Vector2(142f, 34f), 1,
                    botLbl[i], () => OnOsbBottomClick(idx));
            }
        }

        // side: 0=top, 1=bottom, 2=left, 3=right
        private void BuildBezelRail(Transform parent, string name, Vector2 pos, Vector2 size, int side)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = WsoProceduralSprites.Solid;
            img.color = new Color(0.085f, 0.094f, 0.104f, 0.98f);
            img.raycastTarget = true;
            go.AddComponent<MfdInputAbsorber>();

            // Entire MFD is draggable by any of the 4 bezel rails; double-click resets to center.
            var dh = go.AddComponent<MfdWindowDragHandler>();
            dh.WindowRt = _windowRt;
            dh.BoundsSize = new Vector2(BezelW, BezelH);
            dh.OnDragged = p => { _windowUserDragged = true; _windowDraggedPos = p; };
            dh.OnResetPos = () => { _windowUserDragged = false; _windowDraggedPos = Vector2.zero; _audio?.PlayClickSoft(); _dirty = true; };

            // Tiled brushed anodized titanium texture
            var brushed = WsoTheme.CreateImage(go.transform, "Brushed", WsoProceduralSprites.BrushedMetalTile,
                new Color(1f, 1f, 1f, 0.14f), false, Image.Type.Tiled);
            brushed.pixelsPerUnitMultiplier = 1f;
            StretchFill(brushed.rectTransform, 0f, 0f, 0f, 0f);

            // Outer machined bevels (top/left highlight, bottom/right shadow)
            Color hi = new Color(1f, 1f, 1f, 0.22f);
            Color lo = new Color(0f, 0f, 0f, 0.65f);
            if (side == 0)
            {
                AddEdgeStrip(go.transform, "OutHi", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), Vector2.zero, hi);
                AddEdgeStrip(go.transform, "OutSideL", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1f, 0f), hi);
                AddEdgeStrip(go.transform, "OutSideR", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero, lo);
                AddEdgeStrip(go.transform, "InShad", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(68f, 0f), new Vector2(-68f, 4f), new Color(0.01f, 0.012f, 0.015f, 0.82f));
            }
            else if (side == 1)
            {
                AddEdgeStrip(go.transform, "OutLo", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), lo);
                AddEdgeStrip(go.transform, "OutSideL", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1f, 0f), hi);
                AddEdgeStrip(go.transform, "OutSideR", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero, lo);
                AddEdgeStrip(go.transform, "InShad", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(68f, -4f), new Vector2(-68f, 0f), new Color(0.01f, 0.012f, 0.015f, 0.82f));
            }
            else if (side == 2)
            {
                AddEdgeStrip(go.transform, "OutHi", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1f, 0f), hi);
                AddEdgeStrip(go.transform, "InShad", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-4f, 0f), Vector2.zero, new Color(0.01f, 0.012f, 0.015f, 0.82f));
            }
            else
            {
                AddEdgeStrip(go.transform, "OutLo", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero, lo);
                AddEdgeStrip(go.transform, "InShad", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f), new Color(0.01f, 0.012f, 0.015f, 0.82f));
            }
        }

        private static void AddEdgeStrip(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Color col)
        {
            var img = WsoTheme.CreateImage(parent, name, WsoProceduralSprites.Solid, col, false, Image.Type.Simple);
            var rt = img.rectTransform;
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
        }

        // side: 0=top, 1=bottom, 2=left, 3=right
        private void CreateOsbButton(Transform parent, int idx, Vector2 pos, Vector2 size, int side, string label, Action onClick)
        {
            // Recessed dark cutout socket behind keycap
            var sock = new GameObject("OSB_Sock_" + idx, typeof(RectTransform), typeof(Image));
            sock.transform.SetParent(parent, false);
            var srt = sock.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.5f, 0.5f);
            srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = pos;
            srt.sizeDelta = new Vector2(size.x + 4f, size.y + 4f);
            var sImg = sock.GetComponent<Image>();
            sImg.sprite = WsoProceduralSprites.ChamferFill6;
            sImg.type = Image.Type.Sliced;
            sImg.color = new Color(0.02f, 0.024f, 0.028f, 0.95f);
            sImg.raycastTarget = false;

            // Subtle backlit cockpit key aura around recessed socket (alive hardware feel)
            var glow = WsoTheme.CreateImage(parent, "OSB_Glow_" + idx, WsoProceduralSprites.ChamferBorder6,
                new Color(0.55f, 0.65f, 0.62f, 0.14f), false, Image.Type.Sliced);
            var grt = glow.rectTransform;
            grt.anchorMin = new Vector2(0.5f, 0.5f);
            grt.anchorMax = new Vector2(0.5f, 0.5f);
            grt.pivot = new Vector2(0.5f, 0.5f);
            grt.anchoredPosition = pos;
            grt.sizeDelta = new Vector2(size.x + 8f, size.y + 8f);
            _osbGlow[idx] = glow;

            // Engraved pointer tick pointing from the button toward the inner glass edge
            var tick = WsoTheme.CreateImage(parent, "OSB_Tick_" + idx, WsoProceduralSprites.Solid,
                new Color(0.76f, 0.80f, 0.79f, 0.40f), false, Image.Type.Simple);
            var trt = tick.rectTransform;
            trt.anchorMin = new Vector2(0.5f, 0.5f);
            trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            if (side == 0) { trt.anchoredPosition = pos + new Vector2(0f, -size.y * 0.5f - 6f); trt.sizeDelta = new Vector2(2f, 6f); }
            else if (side == 1) { trt.anchoredPosition = pos + new Vector2(0f, size.y * 0.5f + 6f); trt.sizeDelta = new Vector2(2f, 6f); }
            else if (side == 2) { trt.anchoredPosition = pos + new Vector2(size.x * 0.5f + 6f, 0f); trt.sizeDelta = new Vector2(6f, 2f); }
            else { trt.anchoredPosition = pos + new Vector2(-size.x * 0.5f - 6f, 0f); trt.sizeDelta = new Vector2(6f, 2f); }

            // 3D raised keycap
            var go = new GameObject("OSB_" + idx, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            _osbGo[idx] = go;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var bg = go.GetComponent<Image>();
            bg.sprite = WsoProceduralSprites.ChamferFill6;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.071f, 0.082f, 0.094f, 0.99f); // #121518
            bg.raycastTarget = true;
            _osbBg[idx] = bg;

            // 1px bright top bevel + 2px dark bottom shadow (inset 7px inside 6px keycap chamfers)
            AddEdgeStrip(go.transform, "KeyHi", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(7f, -2f), new Vector2(-7f, -1f), new Color(1f, 1f, 1f, 0.16f));
            AddEdgeStrip(go.transform, "KeyLo", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(7f, 0f), new Vector2(-7f, 2f), new Color(0f, 0f, 0f, 0.60f));

            var bd = WsoTheme.CreateImage(go.transform, "Bd", WsoProceduralSprites.ChamferBorder6,
                new Color(0.62f, 0.67f, 0.66f, 0.28f), false, Image.Type.Sliced);
            StretchFill(bd.rectTransform, 0f, 0f, 0f, 0f);
            _osbBd[idx] = bd;

            // Soft LED glow halo + crisp recessed LED lens
            var halo = WsoTheme.CreateImage(go.transform, "LedHalo", WsoProceduralSprites.Solid,
                new Color(0.25f, 0.28f, 0.30f, 0f), false, Image.Type.Simple);
            var hrt = halo.rectTransform;
            var led = WsoTheme.CreateImage(go.transform, "Led", WsoProceduralSprites.Solid,
                new Color(0.25f, 0.28f, 0.30f, 0.9f), false, Image.Type.Simple);
            var lrt = led.rectTransform;
            if (size.x > size.y)
            {
                hrt.anchorMin = new Vector2(0.5f, 0f);
                hrt.anchorMax = new Vector2(0.5f, 0f);
                hrt.anchoredPosition = new Vector2(0f, 4f);
                hrt.sizeDelta = new Vector2(34f, 7f);

                lrt.anchorMin = new Vector2(0.5f, 0f);
                lrt.anchorMax = new Vector2(0.5f, 0f);
                lrt.anchoredPosition = new Vector2(0f, 4f);
                lrt.sizeDelta = new Vector2(28f, 3f);
            }
            else
            {
                bool isLeft = pos.x < 0f;
                hrt.anchorMin = new Vector2(isLeft ? 1f : 0f, 0.5f);
                hrt.anchorMax = new Vector2(isLeft ? 1f : 0f, 0.5f);
                hrt.anchoredPosition = new Vector2(isLeft ? -4f : 4f, 0f);
                hrt.sizeDelta = new Vector2(7f, 34f);

                lrt.anchorMin = new Vector2(isLeft ? 1f : 0f, 0.5f);
                lrt.anchorMax = new Vector2(isLeft ? 1f : 0f, 0.5f);
                lrt.anchoredPosition = new Vector2(isLeft ? -4f : 4f, 0f);
                lrt.sizeDelta = new Vector2(3f, 28f);
            }
            _osbLedHalo[idx] = halo;
            _osbLed[idx] = led;

            var txt = MakeText(go.transform, "Txt", label, size.x > size.y ? 12f : 11f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
            txt.enableAutoSizing = true;
            txt.fontSizeMin = 8.5f;
            txt.fontSizeMax = size.x > size.y ? 12f : 11f;
            txt.textWrappingMode = TextWrappingModes.Normal;
            StretchFill(txt.rectTransform, 4f, 4f, -4f, -4f);
            _osbTxt[idx] = txt;

            var btn = go.GetComponent<Button>();
            ApplyButtonTint(btn);
            btn.onClick.AddListener(() => onClick?.Invoke());
        }

        private void OnOsbLeftClick(int idx)
        {
            if (GetIsMpClient != null && GetIsMpClient())
            {
                _audio?.PlayClickSoft();
                WsoUiEvents.Push(CalloutKind.State,
                    "MP CLIENT // PASSIVE",
                    "MP-КЛИЕНТ // ПАССИВ",
                    "DEFENSE SWITCHES REQUIRE HOST OR SP",
                    "ПЕРЕКЛЮЧАТЕЛИ ЗАЩИТЫ: ТОЛЬКО ХОСТ/SP");
                return;
            }
            switch (idx)
            {
                case 0: SetAutoFlares?.Invoke(!(GetAutoFlares != null && GetAutoFlares())); break;
                case 1: SetAutoJammer?.Invoke(!(GetAutoJammer != null && GetAutoJammer())); break;
                case 2: SetAutoLaserPd?.Invoke(!(GetAutoLaserPd != null && GetAutoLaserPd())); break;
                case 3: SetAutoJamPod?.Invoke(!(GetAutoJamPod != null && GetAutoJamPod())); break;
                case 4:
                    {
                        var cur = GetAamIntercept != null ? GetAamIntercept() : AamInterceptMode.Auto;
                        AamInterceptMode next = cur == AamInterceptMode.Auto ? AamInterceptMode.SelfOnly
                            : (cur == AamInterceptMode.SelfOnly ? AamInterceptMode.AlliesAndSelf
                            : (cur == AamInterceptMode.AlliesAndSelf ? AamInterceptMode.Off : AamInterceptMode.Auto));
                        SetAamIntercept?.Invoke(next);
                        break;
                    }
            }
            _audio?.PlayToggle(true);
            _dirty = true;
        }

        private void OnOsbBottomClick(int idx)
        {
            switch (idx)
            {
                case 0:
                    if (GetAircraft?.Invoke() != null)
                    {
                        OnToggleWsoArmed?.Invoke();
                        _audio?.PlayToggle(GetWsoArmed != null && GetWsoArmed());
                        _dirty = true;
                    }
                    else
                    {
                        SetActiveTab(2);
                    }
                    break;
                case 1:
                    _topMenuOpen = !_topMenuOpen;
                    if (_topMenuRoot != null)
                    {
                        _topMenuRoot.SetActive(_topMenuOpen);
                        _topMenuRoot.transform.SetAsLastSibling();
                        RefreshTopMenu();
                    }
                    _audio?.PlayClickSoft();
                    break;
                case 2:
                    SetLanguage?.Invoke(IsRu() ? Language.English : Language.Russian);
                    _audio?.PlayClickSoft();
                    _dirty = true;
                    break;
                case 3:
                    _overlays?.StartTutorial(true);
                    break;
                case 4:
                    OnCloseEditor?.Invoke();
                    break;
            }
        }

        private void SetOsbLed(int idx, bool active, Color col)
        {
            Color offLed = new Color(0.22f, 0.25f, 0.27f, 0.85f);
            _osbLed[idx].color = active ? col : offLed;
            if (_osbLedHalo[idx] != null)
                _osbLedHalo[idx].color = active ? new Color(col.r, col.g, col.b, 0.36f) : new Color(0f, 0f, 0f, 0f);
            if (_osbGlow[idx] != null)
                _osbGlow[idx].color = active ? new Color(col.r, col.g, col.b, 0.34f) : new Color(0.55f, 0.65f, 0.62f, 0.14f);
        }

        private void RefreshOsbBezel(bool ru, Color acc)
        {
            if (_osbBg[0] == null) return;
            bool plain = IsPlain();
            var store = GetStore?.Invoke();
            string activePreset = store != null ? GetSafePresetId(store) : "AirFirst";
            bool mpClient = GetIsMpClient != null && GetIsMpClient();
            Color idleBd = new Color(0.62f, 0.67f, 0.66f, 0.26f);

            // Top 5 presets
            string[] topIds = { "AirFirst", "SEADFirst", "HeavyFirst", "Economy", "Custom" };
            string[] topLbls = ru
                ? (plain ? new[] { "АВИА", "ПРОТ.ПВО", "ТАНКИ", "ЭКОНОМ", "СВОЙ" }
                         : new[] { "ВОЗД", "ПВО", "ТЯЖ", "ЭКОН", "СВОЙ" })
                : (plain ? new[] { "PLANES", "ANTI-AA", "TANKS", "SAVE", "MY LIST" }
                         : new[] { "AIR", "SEAD", "HEAVY", "ECON", "CUST" });
            for (int i = 0; i < 5; i++)
            {
                bool on = string.Equals(activePreset, topIds[i], StringComparison.OrdinalIgnoreCase);
                _osbTxt[i].text = topLbls[i];
                _osbTxt[i].color = on ? WsoTheme.TextPrimary : WsoTheme.TextMuted;
                SetOsbLed(i, on, acc);
                _osbBd[i].color = on ? acc : idleBd;
            }

            // Left 5 live switches
            bool flr = GetAutoFlares != null && GetAutoFlares();
            bool ecm = GetAutoJammer != null && GetAutoJammer();
            bool lsr = GetAutoLaserPd != null && GetAutoLaserPd();
            bool pod = GetAutoJamPod != null && GetAutoJamPod();
            var aam = GetAamIntercept != null ? GetAamIntercept() : AamInterceptMode.Auto;
            string aamShort = aam == AamInterceptMode.Auto ? (ru ? "АВТО" : "AUTO")
                : (aam == AamInterceptMode.SelfOnly ? (ru ? "СВОИ" : "SELF")
                : (aam == AamInterceptMode.AlliesAndSelf ? (ru ? "СОЮЗ" : "ALLY") : (ru ? "ВЫКЛ" : "OFF")));

            bool[] lOn = { flr, ecm, lsr, pod, aam != AamInterceptMode.Off };
            Color[] lCol = { WsoTheme.Phosphor, WsoTheme.EwViolet, WsoTheme.Phosphor, WsoTheme.EwViolet, WsoTheme.TacticalBlue };
            string[] lTxt = plain
                ? (ru ? new[] { "ЛОВУШ", "ПОМЕХ", "ЛАЗЕР", "ГЛУШ", "ПРО-Р\n" + aamShort }
                      : new[] { "FLARE", "JAM", "LASER", "BLIND", "ANTI-M\n" + aamShort })
                : new[] { "FLR", "ECM", "LSR", "POD", "AAM\n" + aamShort };
            for (int i = 0; i < 5; i++)
            {
                int oi = 5 + i;
                bool active = !mpClient && lOn[i];
                _osbTxt[oi].text = lTxt[i];
                _osbTxt[oi].color = active ? WsoTheme.TextPrimary : WsoTheme.TextMuted;
                SetOsbLed(oi, active, lCol[i]);
                _osbBd[oi].color = active ? new Color(lCol[i].r, lCol[i].g, lCol[i].b, 0.55f) : idleBd;
            }

            // Right 5 pages
            int[] rightTabs = { 4, 0, 1, 2, 3 };
            string[] rTxt = ru
                ? (plain ? new[] { "РАДАР", "ОРУЖ", "ЦЕЛИ", "ЗАЩ", "НАСТР" }
                         : new[] { "ТАКТ", "АРСЕН", "ДОКТР", "ЗАЩ", "ОПЦ" })
                : (plain ? new[] { "RADAR", "ARMS", "GOALS", "DEF", "OPT" }
                         : new[] { "TAC", "ORDN", "PRIO", "DEF", "CFG" });
            for (int i = 0; i < 5; i++)
            {
                int oi = 10 + i;
                bool active = _activeTab == rightTabs[i];
                _osbTxt[oi].text = rTxt[i];
                _osbTxt[oi].color = active ? WsoTheme.TextPrimary : WsoTheme.TextSub;
                SetOsbLed(oi, active, acc);
                _osbBd[oi].color = active ? acc : idleBd;
            }

            // Bottom 5 quick controls
            bool inFlight = GetAircraft?.Invoke() != null;
            bool armedNow = inFlight && (GetWsoArmed != null && GetWsoArmed());
            string armLbl = plain
                ? (!inFlight ? (ru ? "ГОТОВ" : "READY") : (armedNow ? (ru ? "АВТО ВКЛ" : "AUTO ON") : (ru ? "ПАУЗА" : "PAUSED")))
                : (!inFlight ? (ru ? "ОЖИД." : "STBY") : (armedNow ? (ru ? "WSO ВКЛ" : "WSO ON") : (ru ? "СЕЙФ" : "SAFE")));
            Color armCol = !inFlight ? WsoTheme.TextMuted : (armedNow ? acc : WsoTheme.CombatAmber);
            string[] bTxt = ru
                ? (plain ? new[] { armLbl, "ЗВУК", "RU", "ГИД", "ЗАКРЫТЬ" }
                         : new[] { armLbl, "ЗВУК", "RU", "ТУР", "ВЫХОД" })
                : (plain ? new[] { armLbl, "SOUND", "EN", "GUIDE", "CLOSE" }
                         : new[] { armLbl, "AUDIO", "EN", "TOUR", "EXIT" });
            for (int i = 0; i < 5; i++)
            {
                int oi = 15 + i;
                _osbTxt[oi].text = bTxt[i];
                _osbTxt[oi].color = i == 4 ? WsoTheme.CrimsonBright : (i == 0 && inFlight ? armCol : WsoTheme.TextSub);
                if (i == 0) SetOsbLed(oi, inFlight, armCol);
                else if (i == 4) SetOsbLed(oi, true, WsoTheme.ThreatCrimson);
                else SetOsbLed(oi, false, acc);
                _osbBd[oi].color = i == 4
                    ? new Color(WsoTheme.ThreatCrimson.r, WsoTheme.ThreatCrimson.g, WsoTheme.ThreatCrimson.b, 0.45f)
                    : (i == 0 && inFlight ? new Color(armCol.r, armCol.g, armCol.b, 0.50f) : idleBd);
            }
        }

        // Attach hover tooltips to ALL 20 physical OSB bezel buttons + "?" badges on all 4 TAC cards
        private void AttachHelpBadgesTab4AndBezel()
        {
            if (_overlays == null) return;

            string[] pEn =
            {
                "Air-first: engage enemy jets and missiles before ground targets.",
                "SEAD-first: suppress SAM radars and heavy AA defenses first.",
                "Heavy-first: prioritize ships, heavy armor, and key buildings.",
                "Economy: conserve expensive missiles and avoid overkill.",
                "Custom: apply your personal saved target priority order."
            };
            string[] pRu =
            {
                "Воздух: сначала вражеские самолёты и ракеты, потом земля.",
                "ПВО: сначала подавлять радары ЗРК и опасные установки.",
                "Тяжёлые: корабли, тяжёлая бронетехника и важные цели первыми.",
                "Экономия: беречь дорогие ракеты и избегать избыточных залпов.",
                "Свой: использовать ваш личный порядок приоритета целей."
            };
            string[] pTitleEn = { "PRESET: AIR", "PRESET: SEAD", "PRESET: HEAVY", "PRESET: ECON", "PRESET: CUSTOM" };
            string[] pTitleRu = { "ПРЕСЕТ: ВОЗДУХ", "ПРЕСЕТ: ПВО", "ПРЕСЕТ: ТЯЖ", "ПРЕСЕТ: ЭКОН", "ПРЕСЕТ: СВОЙ" };
            string[] pTitleEnPl = { "MODE: PLANES", "MODE: ANTI-AA", "MODE: TANKS", "MODE: SAVE", "MODE: MY LIST" };
            string[] pTitleRuPl = { "РЕЖИМ: АВИА", "РЕЖИМ: ПРОТ.ПВО", "РЕЖИМ: ТАНКИ", "РЕЖИМ: ЭКОНОМ", "РЕЖИМ: СВОЙ" };

            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                _overlays.AttachHoverTooltip(_osbGo[i],
                    () => IsRu() ? (IsPlain() ? pTitleRuPl[idx] : pTitleRu[idx]) : (IsPlain() ? pTitleEnPl[idx] : pTitleEn[idx]),
                    () => IsRu() ? pRu[idx] : pEn[idx]);
            }

            string[] lTitleEn = { "AUTO FLARES (FLR)", "AUTO JAMMER (ECM)", "LASER PD (LSR)", "EW JAM POD (POD)", "AAM INTERCEPT" };
            string[] lTitleRu = { "АВТО-ЛТЦ (FLR)", "АВТО-РЭБ (ECM)", "ЛАЗЕР ПРО (LSR)", "ПОД РЭБ (POD)", "ПЕРЕХВАТ В-В (AAM)" };
            string[] lTitleEnPl = { "AUTO FLARES", "RADAR JAMMER", "DEFENSE LASER", "JAMMING POD", "SHOOT MISSILES" };
            string[] lTitleRuPl = { "АВТО-ЛОВУШКИ", "ПОМЕХИ ПРИ 90°", "ЗАЩИТНЫЙ ЛАЗЕР", "ГЛУШИЛКА ПВО", "СБИВАТЬ РАКЕТЫ" };
            string[] lBodyEn =
            {
                "Automatically drops flares/chaff against incoming missiles.",
                "Auto-engages cockpit ECM jammer with 90-deg notch timing.",
                "Point-defense laser intercepts incoming missiles automatically.",
                "Cycles EW jam pod target scope: Self / Allies / All radars.",
                "Cycles AAM missile defense: Auto > Self > Allies > Off."
            };
            string[] lBodyRu =
            {
                "Автоматически сбрасывает ЛТЦ/ДО при подлёте ракет.",
                "Автоматически включает РЭБ с учётом отворота на 90°.",
                "Лазерная ПРО автоматически сбивает подлетающие ракеты.",
                "Переключает цели контейнера РЭБ: Свои / Союзники / Все радары.",
                "Перехват ракет ракетами В-В: Авто > Свои > Союз > Выкл."
            };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                _overlays.AttachHoverTooltip(_osbGo[5 + i],
                    () => IsRu() ? (IsPlain() ? lTitleRuPl[idx] : lTitleRu[idx]) : (IsPlain() ? lTitleEnPl[idx] : lTitleEn[idx]),
                    () =>
                    {
                        bool ru = IsRu();
                        bool mp = GetIsMpClient != null && GetIsMpClient();
                        string b = ru ? lBodyRu[idx] : lBodyEn[idx];
                        return mp ? b + (ru ? " (Только хост/SP)" : " (Host/SP only)") : b;
                    });
            }

            string[] rTitleEn = { "PAGE: TAC SCOPE", "PAGE: ORDNANCE", "PAGE: DOCTRINE", "PAGE: DEFENSE & AI", "PAGE: SETTINGS" };
            string[] rTitleRu = { "СТР: РАДАР (TAC)", "СТР: АРСЕНАЛ", "СТР: ДОКТРИНА", "СТР: ЗАЩИТА И ИИ", "СТР: НАСТРОЙКИ" };
            string[] rTitleEnPl = { "PAGE: RADAR", "PAGE: WEAPONS", "PAGE: TARGETS", "PAGE: DEFENSE", "PAGE: SETTINGS" };
            string[] rTitleRuPl = { "СТР: РАДАР", "СТР: ОРУЖИЕ", "СТР: ЦЕЛИ", "СТР: ЗАЩИТА", "СТР: НАСТРОЙКИ" };
            string[] rBodyEn =
            {
                "Open the live nose-up tactical radar scope and target inspector.",
                "Configure per-weapon min/max ranges, salvos, and ON/OFF switches.",
                "Edit target category priority order, skips, and unit sub-orders.",
                "Toggle 9 defense/AI switches, self-learning matrix, and gear modals.",
                "Change HUD accent, world reticle style, UI scale, language, and legend."
            };
            string[] rBodyRu =
            {
                "Открыть живой тактический радар (нос вверх) и инспектор целей.",
                "Настроить дальности MIN..MAX, размер залпов и ВКЛ/ВЫКЛ оружия.",
                "Изменить приоритет категорий, пропуски и подприоритеты моделей.",
                "9 переключателей защиты/ИИ, матрица обучения и шестерёнки.",
                "Цвет акцента, стиль меток, масштаб, язык и легенда иконок."
            };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                _overlays.AttachHoverTooltip(_osbGo[10 + i],
                    () => IsRu() ? (IsPlain() ? rTitleRuPl[idx] : rTitleRu[idx]) : (IsPlain() ? rTitleEnPl[idx] : rTitleEn[idx]),
                    () => IsRu() ? rBodyRu[idx] : rBodyEn[idx]);
            }

            string[] bTitleEn = { "WSO ARM / SAFE", "AUDIO & QUICK MENU", "LANGUAGE EN / RU", "INTERACTIVE TOUR", "CLOSE MFD" };
            string[] bTitleRu = { "WSO ВКЛ / СЕЙФ", "ЗВУК И МЕНЮ", "ЯЗЫК EN / RU", "ОБУЧАЮЩИЙ ТУР", "ЗАКРЫТЬ MFD" };
            string[] bTitleEnPl = { "AUTO ON / PAUSE", "SOUND & QUICK MENU", "LANGUAGE EN / RU", "QUICK GUIDE", "CLOSE PANEL" };
            string[] bTitleRuPl = { "АВТО ВКЛ / ПАУЗА", "ЗВУК И МЕНЮ", "ЯЗЫК EN / RU", "БЫСТРЫЙ ГИД", "ЗАКРЫТЬ ОКНО" };
            string[] bBodyEn =
            {
                "In flight: toggles WSO Armed/Safe (same as [2]). In hangar: jumps to Defense & AI.",
                "Opens quick menu: volume, sound pack, HUD FX, telemetry, and sortie stats.",
                "Switches the entire SALVO+ interface between English and Russian.",
                "Replays the 6-step spotlight tour covering the scope, OSB keys, and hotkeys.",
                "Closes the MFD console and returns to flight (hotkey [6] or Esc)."
            };
            string[] bBodyRu =
            {
                "В полёте: включает/ставит на сейф WSO (как [2]). В ангаре: открывает Защиту и ИИ.",
                "Быстрое меню: громкость, пакет звуков, эффекты, телеметрия и статы вылета.",
                "Переключает весь интерфейс SALVO+ между английским и русским.",
                "Повторяет 6-шаговый тур по радару, кнопкам OSB и горячим клавишам.",
                "Закрывает консоль MFD и возвращает в игру (клавиша [6] или Esc)."
            };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                _overlays.AttachHoverTooltip(_osbGo[15 + i],
                    () => IsRu() ? (IsPlain() ? bTitleRuPl[idx] : bTitleRu[idx]) : (IsPlain() ? bTitleEnPl[idx] : bTitleEn[idx]),
                    () => IsRu() ? bBodyRu[idx] : bBodyEn[idx]);
            }

            if (_tacRngBtn != null)
            {
                _overlays.AttachHoverTooltip(_tacRngBtn,
                    () => IsRu() ? "МАСШТАБ РАДАРА" : "RADAR ZOOM",
                    () => IsRu() ? "Клик переключает радиус обзора: 18 / 36 / 72 км." : "Click to cycle scope range: 18 / 36 / 72 km.");
            }
            if (_tacScopeCard != null)
            {
                _overlays.AttachHelpBadge(_tacScopeCard.transform, 14f, 12f,
                    () => IsRu() ? "ТАКТИЧЕСКИЙ РАДАР (TAC)" : "TACTICAL SCOPE (TAC)",
                    () => IsRu()
                        ? "Радар ориентирован носом вверх с кольцами 6 / 18 / 36 км. Наведите или кликните любую точку, чтобы увидеть название, дистанцию и план WSO. В ангаре показаны 5 обучающих примеров."
                        : "Nose-up radar scope with 6 / 18 / 36 km rings. Hover or click any blip to inspect unit name, range, and WSO plan. Hangar mode shows 5 labeled learning examples.");
            }
            if (_tacProfCard != null)
            {
                _overlays.AttachHelpBadge(_tacProfCard.transform, 14f, 12f,
                    () => IsRu() ? "АКТИВНЫЙ ПРОФИЛЬ" : "ACTIVE PROFILE",
                    () => IsRu()
                        ? "Показывает выбранный пресет, доктрину, режим перехвата AAM, резерв ракет В-В и радиус приоритетной зоны [5]."
                        : "Displays active preset, doctrine, AAM intercept mode, air-to-air reserve, and priority zone radius [5].");
            }
            if (_tacStatCard != null)
            {
                _overlays.AttachHelpBadge(_tacStatCard.transform, 14f, 10f,
                    () => IsRu() ? "СВОДКА СИСТЕМЫ" : "LIVE TELEMETRY",
                    () => IsRu()
                        ? "Текущие обнаруженные цели, число выученных правил ИИ, остаток патронов пушки и статус записи телеметрии."
                        : "Live spotted enemy count, learned AI rule count, remaining gun ammo, and telemetry recorder status.");
            }
            if (_tacJumpCard != null)
            {
                _overlays.AttachHelpBadge(_tacJumpCard.transform, 14f, 10f,
                    () => IsRu() ? "БЫСТРЫЙ ПЕРЕХОД" : "QUICK ACCESS",
                    () => IsRu()
                        ? "Открывает основные разделы настройки: Арсенал, Доктрину, Защиту и Настройки."
                        : "Jump straight to Ordnance, Doctrine, Defense & AI, or Settings.");
            }
        }

        // =====================================================================
        // TAB 4: LIVE INTERACTIVE TACTICAL SCOPE (TAC)
        // =====================================================================
        private void BuildTab4Radar(Transform root)
        {
            const float LeftW = 690f;
            const float RightX = 710f;
            const float RightW = 462f;

            // Left translucent recessed phosphor glass scope well
            _tacScopeCard = CreateChamferCard(root, "TacScopeCard", new Color(0.014f, 0.035f, 0.022f, 0.74f), WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_tacScopeCard.GetComponent<RectTransform>(), 0f, 0f, LeftW, ContentH);

            var grid = WsoTheme.CreateImage(_tacScopeCard.transform, "ScopeMicroGrid", WsoProceduralSprites.TacticalMicroGrid,
                new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.11f), false, Image.Type.Tiled);
            StretchFill(grid.rectTransform, 6f, 6f, -6f, -6f);

            var vig = WsoTheme.CreateImage(_tacScopeCard.transform, "ScopeVig", WsoProceduralSprites.DisplayGlassVignette,
                new Color(1f, 1f, 1f, 0.55f), false, Image.Type.Simple);
            StretchFill(vig.rectTransform, 6f, 6f, -6f, -6f);

            _tacModeTag = MakeText(_tacScopeCard.transform, "ModeTag", "", 12f, WsoTheme.WorldPhosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tacModeTag.rectTransform, 18f, 12f, 380f, 22f);

            _tacSensorTxt = MakeText(_tacScopeCard.transform, "SensorRange", "", 9.5f, new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.72f),
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tacSensorTxt.rectTransform, 18f, 34f, 380f, 16f);

            _tacRngBtn = CreateChamferCard(_tacScopeCard.transform, "RngBtn", new Color(0.025f, 0.055f, 0.038f, 0.85f), WsoTheme.FrameMuted, out _, out _);
            SetTopRight(_tacRngBtn.GetComponent<RectTransform>(), 40f, 10f, 78f, 24f);
            _tacRangeLbl = MakeText(_tacRngBtn.transform, "RngLbl", "36 km", 11.5f, WsoTheme.WorldPhosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_tacRangeLbl.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(_tacRngBtn, () =>
            {
                _tacRangeM = _tacRangeM < 20000f ? 36000f : (_tacRangeM < 50000f ? 72000f : 18000f);
                _audio?.PlayClickSoft();
                _dirty = true;
            });

            // Centered square radar dial (y=28 puts top at 52, bottom at 508 inside 616px height)
            var dialGo = new GameObject("TacDial", typeof(RectTransform), typeof(Image));
            dialGo.transform.SetParent(_tacScopeCard.transform, false);
            var dialHit = dialGo.GetComponent<Image>();
            dialHit.sprite = WsoProceduralSprites.Circle;
            dialHit.color = new Color(0f, 0f, 0f, 0.002f);
            dialHit.raycastTarget = true;
            var dialHandler = dialGo.AddComponent<TacScopePointerHandler>();
            dialHandler.OnPlaceZone = localPt => HandleScopeZonePlacement(localPt);
            var dialRt = dialGo.GetComponent<RectTransform>();
            dialRt.anchorMin = new Vector2(0.5f, 0.5f);
            dialRt.anchorMax = new Vector2(0.5f, 0.5f);
            dialRt.pivot = new Vector2(0.5f, 0.5f);
            dialRt.anchoredPosition = new Vector2(0f, 28f);
            dialRt.sizeDelta = new Vector2(RadarScopeDiam, RadarScopeDiam);

            var radarGrid = WsoTheme.CreateImage(dialGo.transform, "TacScopeGrid", WsoProceduralSprites.TacScopeGrid,
                new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.78f), false, Image.Type.Simple);
            radarGrid.preserveAspect = true;
            StretchFill(radarGrid.rectTransform, 0f, 0f, 0f, 0f);

            _tacBandC = MakeText(dialGo.transform, "BandC", "CLOSE 6k", 11f, new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.80f), TextAlignmentOptions.Center, FontStyles.Bold);
            _tacBandC.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _tacBandC.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _tacBandC.rectTransform.anchoredPosition = new Vector2(0f, RadarScopeDiam * (6000f / 36000f) * 0.5f + 9f);
            _tacBandC.rectTransform.sizeDelta = new Vector2(96f, 14f);

            _tacBandM = MakeText(dialGo.transform, "BandM", "MID 18k", 11f, new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.80f), TextAlignmentOptions.Center, FontStyles.Bold);
            _tacBandM.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _tacBandM.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _tacBandM.rectTransform.anchoredPosition = new Vector2(0f, RadarScopeDiam * (18000f / 36000f) * 0.5f + 9f);
            _tacBandM.rectTransform.sizeDelta = new Vector2(96f, 14f);

            _tacBandF = MakeText(dialGo.transform, "BandF", "FAR 36k", 11f, new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.80f), TextAlignmentOptions.Center, FontStyles.Bold);
            _tacBandF.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _tacBandF.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _tacBandF.rectTransform.anchoredPosition = new Vector2(0f, RadarScopeDiam * 0.5f - 12f);
            _tacBandF.rectTransform.sizeDelta = new Vector2(96f, 14f);

            // Rotating radar sweep
            _tacSweepImg = WsoTheme.CreateImage(dialGo.transform, "Sweep", WsoProceduralSprites.RadarSweep,
                new Color(WsoTheme.WorldPhosphor.r, WsoTheme.WorldPhosphor.g, WsoTheme.WorldPhosphor.b, 0.28f), false, Image.Type.Simple);
            _tacSweepImg.preserveAspect = true;
            _tacSweepRt = _tacSweepImg.rectTransform;
            StretchFill(_tacSweepRt, 3f, 3f, -3f, -3f);

            // Priority zone marker on scope
            _tacZoneImg = WsoTheme.CreateImage(dialGo.transform, "ZoneBlip", WsoProceduralSprites.Circle,
                new Color(WsoTheme.WorldAmber.r, WsoTheme.WorldAmber.g, WsoTheme.WorldAmber.b, 0.22f), false, Image.Type.Simple);
            _tacZoneRt = _tacZoneImg.rectTransform;
            _tacZoneRt.anchorMin = new Vector2(0.5f, 0.5f);
            _tacZoneRt.anchorMax = new Vector2(0.5f, 0.5f);
            _tacZoneImg.gameObject.SetActive(false);

            // Own-ship triangle at center
            var own = WsoTheme.CreateImage(dialGo.transform, "OwnShip", WsoProceduralSprites.ReticleTriangle, WsoTheme.TextPrimary, false, Image.Type.Simple);
            own.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            own.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            own.rectTransform.sizeDelta = new Vector2(18f, 18f);

            // Selection ring for hovered/pinned blip
            _tacSelRingImg = WsoTheme.CreateImage(dialGo.transform, "SelRing", WsoProceduralSprites.ReticleAceBox,
                WsoTheme.TextPrimary, false, Image.Type.Simple);
            _tacSelRingRt = _tacSelRingImg.rectTransform;
            _tacSelRingRt.anchorMin = new Vector2(0.5f, 0.5f);
            _tacSelRingRt.anchorMax = new Vector2(0.5f, 0.5f);
            _tacSelRingRt.pivot = new Vector2(0.5f, 0.5f);
            _tacSelRingRt.sizeDelta = new Vector2(22f, 22f);
            _tacSelRingImg.gameObject.SetActive(false);

            // Pre-allocated pool of 24 interactive tactical blips (zero GC!)
            for (int i = 0; i < RadarBlipPool; i++)
            {
                int idx = i;
                var blip = WsoTheme.CreateImage(dialGo.transform, "Blip_" + i, WsoProceduralSprites.Circle, WsoTheme.WorldCrimson, true, Image.Type.Simple);
                var brt = blip.rectTransform;
                brt.anchorMin = new Vector2(0.5f, 0.5f);
                brt.anchorMax = new Vector2(0.5f, 0.5f);
                brt.pivot = new Vector2(0.5f, 0.5f);
                brt.sizeDelta = new Vector2(14f, 14f);

                var btn = blip.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() =>
                {
                    if (!_tacBlipData[idx].Active) return;
                    _tacSelectedBlip = (_tacSelectedBlip == idx) ? -1 : idx;
                    if (_tacSelectedBlip == idx && _tacBlipData[idx].TargetUnit != null && !_tacBlipData[idx].TargetUnit.disabled)
                    {
                        try { if (CombatHUD.i != null) CombatHUD.i.SelectUnit(_tacBlipData[idx].TargetUnit); } catch { }
                    }
                    _audio?.PlayClickSoft();
                    UpdateInspectorAndRing(IsRu());
                });

                var trig = blip.gameObject.AddComponent<WsoPassiveHoverTrigger>();
                trig.OnEnter = anchor =>
                {
                    if (!_tacBlipData[idx].Active) return;
                    _tacHoveredBlip = idx;
                    UpdateInspectorAndRing(IsRu());
                    _overlays?.ShowTooltip(anchor, () => FormatBlipTitle(idx), () => FormatBlipBody(idx));
                };
                trig.OnExit = () =>
                {
                    if (_tacHoveredBlip == idx) _tacHoveredBlip = -1;
                    UpdateInspectorAndRing(IsRu());
                    _overlays?.HideTooltip();
                };

                // Wire tooltip directly on creation so very first hover shows immediately
                _tacBlips[i] = blip;
                blip.gameObject.SetActive(false);
            }

            // 5 static callout labels for Hangar tactical example dots (hidden in flight)
            for (int i = 0; i < 5; i++)
            {
                var lbl = MakeText(dialGo.transform, "ExLbl_" + i, "", 9.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                lbl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                lbl.rectTransform.sizeDelta = new Vector2(185f, 15f);
                lbl.gameObject.SetActive(false);
                _tacBlipLabels[i] = lbl;
            }

            // Inline Target Inspector strip directly beneath the dial (y=516..544)
            var inspBar = CreateChamferCard(_tacScopeCard.transform, "InspBar", new Color(0.025f, 0.045f, 0.036f, 0.86f), WsoTheme.Hairline, out _, out _);
            WsoTheme.SetRect(inspBar.GetComponent<RectTransform>(), 16f, 514f, LeftW - 32f, 28f);
            _tacInspTxt = MakeText(inspBar.transform, "Txt", "", 11f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _tacInspTxt.overflowMode = TextOverflowModes.Ellipsis;
            StretchFill(_tacInspTxt.rectTransform, 12f, 0f, -12f, 0f);

            // Compact on-scope color legend strip (y=550..572)
            Color[] legCols = { WsoTheme.WorldCrimson, WsoTheme.WorldAmber, WsoTheme.TextMuted, WsoTheme.WorldBlue };
            float legStartX = 64f;
            float legStep = 148f;
            for (int i = 0; i < 4; i++)
            {
                var dot = WsoTheme.CreateImage(_tacScopeCard.transform, "LegDot_" + i, WsoProceduralSprites.Circle, legCols[i], false, Image.Type.Simple);
                WsoTheme.SetRect(dot.rectTransform, legStartX + i * legStep, 555f, 10f, 10f);
                _tacLegendLbl[i] = MakeText(_tacScopeCard.transform, "LegTxt_" + i, "", 10.5f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(_tacLegendLbl[i].rectTransform, legStartX + i * legStep + 15f, 549f, 124f, 22f);
            }

            _tacFooterTxt = MakeText(_tacScopeCard.transform, "Footer", "", 11f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_tacFooterTxt.rectTransform, 14f, ContentH - 34f, LeftW - 28f, 22f);

            // Right Card 1: Active Profile & Status (h=160)
            _tacProfCard = CreateChamferCard(root, "TacProfileCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_tacProfCard.GetComponent<RectTransform>(), RightX, 0f, RightW, 160f);
            _tacProfHdr = MakeText(_tacProfCard.transform, "Hdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tacProfHdr.rectTransform, 16f, 12f, RightW - 56f, 18f);
            _tacPresetBig = MakeText(_tacProfCard.transform, "Big", "AIR", 28f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tacPresetBig.rectTransform, 16f, 38f, RightW - 32f, 40f);
            _tacDocLine = MakeText(_tacProfCard.transform, "Doc", "", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tacDocLine.rectTransform, 16f, 84f, RightW - 32f, 22f);
            _tacPillsLine = MakeText(_tacProfCard.transform, "Pills", "", 11.5f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            _tacPillsLine.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_tacPillsLine.rectTransform, 16f, 112f, RightW - 32f, 36f);

            // Right Card 2: Live Readiness & Stats (h=156)
            _tacStatCard = CreateChamferCard(root, "TacStatCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_tacStatCard.GetComponent<RectTransform>(), RightX, 174f, RightW, 156f);
            _tacStatHdr = MakeText(_tacStatCard.transform, "Hdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tacStatHdr.rectTransform, 16f, 10f, RightW - 56f, 18f);
            float sw = (RightW - 32f - 10f) * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                var cell = CreateChamferCard(_tacStatCard.transform, "Cell_" + i, WsoTheme.CarbonVoid, WsoTheme.Hairline, out _, out _);
                WsoTheme.SetRect(cell.GetComponent<RectTransform>(), 16f + col * (sw + 10f), 36f + row * 56f, sw, 48f);
                _tacStatVal[i] = MakeText(cell.transform, "V", "-", 17f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_tacStatVal[i].rectTransform, 4f, 4f, sw - 8f, 22f);
                _tacStatLbl[i] = MakeText(cell.transform, "L", "", 10.5f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(_tacStatLbl[i].rectTransform, 4f, 26f, sw - 8f, 16f);
            }

            // Right Card 3: Quick Access to all 4 configuration tabs (h=272)
            _tacJumpCard = CreateChamferCard(root, "TacJumpCard", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_tacJumpCard.GetComponent<RectTransform>(), RightX, 344f, RightW, 272f);
            _tacJumpHdr = MakeText(_tacJumpCard.transform, "Hdr", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tacJumpHdr.rectTransform, 16f, 10f, RightW - 56f, 18f);

            Color[] jCols = { WsoTheme.Phosphor, WsoTheme.CombatAmber, WsoTheme.EwViolet, WsoTheme.TacticalBlue };
            for (int i = 0; i < 4; i++)
            {
                int targetTab = i;
                var btn = CreateChamferCard(_tacJumpCard.transform, "Jump_" + i, WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _, out _);
                WsoTheme.SetRect(btn.GetComponent<RectTransform>(), 16f, 36f + i * 56f, RightW - 32f, 48f);
                var bar = CreateSolidPanel(btn.transform, "Bar", jCols[i]);
                WsoTheme.SetRect(bar.GetComponent<RectTransform>(), 1f, 6f, 3f, 36f);
                _tacJumpTitle[i] = MakeText(btn.transform, "T", "", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(_tacJumpTitle[i].rectTransform, 14f, 6f, RightW - 76f, 20f);
                _tacJumpSub[i] = MakeText(btn.transform, "S", "", 10.5f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                WsoTheme.SetRect(_tacJumpSub[i].rectTransform, 14f, 24f, RightW - 76f, 18f);
                var arrow = MakeText(btn.transform, "A", ">", 14f, jCols[i], TextAlignmentOptions.Center, FontStyles.Bold);
                SetTopRight(arrow.rectTransform, 8f, 12f, 24f, 24f);
                AttachClick(btn, () => SetActiveTab(targetTab));
            }
        }

        private void HandleScopeZonePlacement(Vector2 localPt)
        {
            float halfR = RadarScopeDiam * 0.5f - 10f;
            float nx = Mathf.Clamp(localPt.x / halfR, -1f, 1f);
            float ny = Mathf.Clamp(localPt.y / halfR, -1f, 1f);
            var ac = GetAircraft?.Invoke();
            var fc = GetFireControl?.Invoke();
            bool ru = IsRu();
            if (ac != null && !ac.disabled && fc != null)
            {
                Vector3 fwd = ac.transform.forward;
                float yaw = Mathf.Atan2(fwd.x, fwd.z);
                float cosY = Mathf.Cos(yaw);
                float sinY = Mathf.Sin(yaw);
                float rx = nx * _tacRangeM;
                float rz = ny * _tacRangeM;
                // Inverse nose-up rotation back to world XZ
                float wx = rx * cosY + rz * sinY;
                float wz = -rx * sinY + rz * cosY;
                Vector3 localPos = ac.transform.position + new Vector3(wx, 0f, wz);
                Vector3 gVec = localPos - Datum.originPosition;
                fc.SetPriorityZone(new GlobalPosition(gVec.x, gVec.y, gVec.z));
                float km = Mathf.Sqrt(rx * rx + rz * rz) / 1000f;
                if (_tacInspTxt != null)
                {
                    _tacInspTxt.text = ru ? $"ЗОНА ПРИОРИТЕТА УСТАНОВЛЕНА: {km:0.0} км" : $"PRIORITY ZONE SET: {km:0.0} km";
                    _tacInspTxt.color = WsoTheme.WorldAmber;
                }
            }
            else
            {
                _hangarDemoZoneActive = true;
                _hangarDemoZoneNorm = new Vector2(nx, ny);
                _hangarDemoZoneKm = Mathf.Sqrt(nx * nx + ny * ny) * (_tacRangeM / 1000f);
                if (_tacInspTxt != null)
                {
                    _tacInspTxt.text = ru ? $"ПРЕВЬЮ ЗОНЫ: {_hangarDemoZoneKm:0.0} км (перетащите по радару)" : $"PRIORITY ZONE PREVIEW: {_hangarDemoZoneKm:0.0} km (drag on scope)";
                    _tacInspTxt.color = WsoTheme.WorldAmber;
                }
            }
            _dirty = true;
        }

        private string FormatBlipTitle(int idx)
        {
            if (idx < 0 || idx >= RadarBlipPool || !_tacBlipData[idx].Active) return "";
            var d = _tacBlipData[idx];
            return $"{d.Name}  ({d.DistKm:0.0} km)";
        }

        private string FormatBlipBody(int idx)
        {
            if (idx < 0 || idx >= RadarBlipPool || !_tacBlipData[idx].Active) return "";
            bool ru = IsRu();
            var d = _tacBlipData[idx];
            return ru
                ? $"Тип: {d.KindLabel}\nСтатус: {d.Status}\nПлан WSO: {d.Plan}"
                : $"Type: {d.KindLabel}\nStatus: {d.Status}\nWSO Plan: {d.Plan}";
        }

        private void UpdateInspectorAndRing(bool ru)
        {
            int activeIdx = _tacHoveredBlip >= 0 ? _tacHoveredBlip : _tacSelectedBlip;
            if (activeIdx >= 0 && activeIdx < RadarBlipPool && _tacBlipData[activeIdx].Active)
            {
                var d = _tacBlipData[activeIdx];
                if (_tacSelRingImg != null)
                {
                    _tacSelRingImg.gameObject.SetActive(true);
                    _tacSelRingRt.anchoredPosition = d.Pos;
                    _tacSelRingImg.color = d.Col;
                }
                if (_tacInspTxt != null)
                {
                    bool sel = _tacSelectedBlip == activeIdx && d.TargetUnit != null;
                    string tag = sel ? (ru ? "  [ВЫБРАНО]" : "  [SELECTED]") : "";
                    _tacInspTxt.text = ru
                        ? $"{d.Name}  -  {d.DistKm:0.0} км  -  {d.Status}  -  {d.Plan}{tag}"
                        : $"{d.Name}  -  {d.DistKm:0.0} km  -  {d.Status}  -  {d.Plan}{tag}";
                    _tacInspTxt.color = d.Col;
                }
            }
            else if (_hangarDemoZoneActive && (GetAircraft?.Invoke() == null))
            {
                if (_tacSelRingImg != null) _tacSelRingImg.gameObject.SetActive(false);
                if (_tacInspTxt != null)
                {
                    _tacInspTxt.text = ru ? $"ЗОНА ПРИОРИТЕТА [5]: {_hangarDemoZoneKm:0.0} км (драг по радару)" : $"PRIORITY ZONE [5]: {_hangarDemoZoneKm:0.0} km (drag anywhere)";
                    _tacInspTxt.color = WsoTheme.WorldAmber;
                }
            }
            else
            {
                if (_tacSelRingImg != null) _tacSelRingImg.gameObject.SetActive(false);
                if (_tacInspTxt != null)
                {
                    _tacInspTxt.text = ru
                        ? "КЛИК: ЦЕЛЬ  -  ДРАГ / ПКМ: ЗОНА [5]"
                        : "CLICK: SELECT  -  DRAG / RMB: ZONE [5]";
                    _tacInspTxt.color = WsoTheme.TextSub;
                }
            }
        }

        private void RefreshTab4Radar(bool ru)
        {
            if (_tacModeTag == null) return;
            var ac = GetAircraft?.Invoke();
            var fc = GetFireControl?.Invoke();
            var store = GetStore?.Invoke();
            var learner = GetLearner?.Invoke();
            var tel = GetTelemetry?.Invoke();
            var resupply = GetResupply?.Invoke();
            bool inFlight = ac != null && !ac.disabled;

            HudAccentPreset ap = GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor;
            Color acc = WsoTheme.GetAccentPrimary(ap);

            bool plain = IsPlain();
            int rngKm = Mathf.RoundToInt(_tacRangeM / 1000f);
            if (_tacRangeLbl != null) _tacRangeLbl.text = rngKm + " km";
            _tacModeTag.text = inFlight
                ? (ru ? (plain ? "РАДАР // ВПЕРЁД" : "ТАКТ // НОС ВВЕРХ") : (plain ? "RADAR // FORWARD" : "TAC // NOSE UP"))
                : (ru ? (plain ? "РАДАР // ГОТОВ" : "ТАКТ // ОЖИДАНИЕ") : (plain ? "RADAR // READY" : "TAC // STANDBY"));
            _tacModeTag.color = acc;
            if (_tacSensorTxt != null)
            {
                if (inFlight)
                {
                    WsoMapOverlay.ComputeOwnSensorRanges(ac, out float smallRangeM, out float largeRangeM, out bool radOn);
                    string sKm = WsoTheme.FmtKm(smallRangeM * 0.001f);
                    string lKm = WsoTheme.FmtKm(largeRangeM * 0.001f);
                    string lTag = radOn ? (ru ? "РАД" : "RAD") : (ru ? "ОПТ" : "OPT");
                    _tacSensorTxt.text = ru
                        ? $"ВИЗ {sKm}км · {lTag} {lKm}км"
                        : $"VIS {sKm}km · {lTag} {lKm}km";
                }
                else _tacSensorTxt.text = "";
            }
            _tacBandC.text = ru ? $"БЛИЗ {rngKm / 6}k" : (plain ? $"NEAR {rngKm / 6}k" : $"CLOSE {rngKm / 6}k");
            _tacBandM.text = ru ? $"СРЕД {rngKm / 2}k" : $"MID {rngKm / 2}k";
            _tacBandF.text = ru ? $"ДАЛЬ {rngKm}k" : $"FAR {rngKm}k";

            string[] legTxt = ru
                ? (plain ? new[] { "ПВО / АВИА", "ЗЕМЛЯ", "БЕЗ БОЕЗАП.", "БОЕЗАП. СВОИХ" }
                         : new[] { "ЗРК / ВОЗДУХ", "ЗЕМЛЯ", "ПУСТ (ПРОПУСК)", "СОЮЗ БК" })
                : (plain ? new[] { "AA / AIR", "GROUND", "NO AMMO", "ALLY AMMO" }
                         : new[] { "SAM / AIR", "GROUND", "EMPTY (SKIP)", "ALLY AMMO" });
            for (int i = 0; i < 4; i++)
                _tacLegendLbl[i].text = legTxt[i];

            int spottedCount = 0;
            int used = 0;
            float halfR = RadarScopeDiam * 0.5f - 10f;

            for (int i = 0; i < RadarBlipPool; i++)
                _tacBlipData[i].Active = false;

            if (inFlight && fc != null)
            {
                for (int i = 0; i < 5; i++) _tacBlipLabels[i].gameObject.SetActive(false);

                Vector3 acPos = ac.transform.position;
                Vector3 fwd = ac.transform.forward;
                float yaw = Mathf.Atan2(fwd.x, fwd.z);
                float cosY = Mathf.Cos(yaw);
                float sinY = Mathf.Sin(yaw);

                var spotted = fc.SpottedEnemies;
                spottedCount = spotted != null ? spotted.Count : 0;
                for (int i = 0; i < spottedCount && used < RadarBlipPool; i++)
                {
                    Unit u = spotted[i];
                    if (u == null || u.disabled) continue;
                    Vector3 rel = u.transform.position - acPos;
                    float rx = rel.x * cosY - rel.z * sinY;
                    float rz = rel.x * sinY + rel.z * cosY;
                    float distM = Mathf.Sqrt(rx * rx + rz * rz);
                    float distKm = distM / 1000f;
                    float scale = distM > _tacRangeM ? (halfR / distM) : (halfR / _tacRangeM);
                    Vector2 bp = new Vector2(rx * scale, rz * scale);

                    bool empty = fc.IsUnitEmptyEnemy(u);
                    var cat = WsoDoctrineStore.Classify(u);
                    bool highThreat = u is Aircraft || cat == TargetCategory.SamRadarAA;
                    bool inZone = fc.HasPriorityZone && Vector3.Distance(u.transform.position, fc.PriorityZonePos.ToLocalPosition()) <= fc.PriorityZoneRadius;
                    Color col = empty ? WsoTheme.TextMuted : (highThreat ? WsoTheme.WorldCrimson : WsoTheme.WorldAmber);

                    string rawName = u.unitName;
                    if (string.IsNullOrEmpty(rawName) && u.definition != null) rawName = u.definition.unitName;
                    if (string.IsNullOrEmpty(rawName)) rawName = u.name;

                    string status = empty ? (ru ? "ПУСТ (0 БК)" : "EMPTY 0 AMMO")
                        : (inZone ? (ru ? "БОЕГОТОВ / В ЗОНЕ" : "ARMED / IN ZONE") : (ru ? "БОЕГОТОВ" : "ARMED"));
                    string plan = empty ? (ru ? "ПРОПУСК" : "SKIP")
                        : (distKm <= 4.8f && u is Aircraft ? (ru ? "ПУШКА ЭКО" : "GUN-ECO")
                        : (cat == TargetCategory.SamRadarAA ? "ARAD / SEAD"
                        : (distKm > 18f ? (ru ? "ДАЛЬНИЙ ПУСК" : "FAR ENGAGE") : (ru ? "СРЕД. ДИСТ." : "MID ENGAGE"))));

                    var blip = _tacBlips[used];
                    blip.gameObject.SetActive(true);
                    blip.rectTransform.anchoredPosition = bp;
                    blip.rectTransform.sizeDelta = new Vector2(empty ? 10f : 13f, empty ? 10f : 13f);
                    blip.color = col;

                    _tacBlipData[used] = new TacBlipInfo
                    {
                        Active = true,
                        TargetUnit = u,
                        Name = WsoTheme.SanitizeAscii(rawName),
                        KindLabel = WsoTheme.SanitizeAscii(WsoDoctrineStore.CategoryLabel(cat, ru)),
                        DistKm = distKm,
                        Status = status,
                        Plan = plan,
                        Col = col,
                        Pos = bp
                    };
                    used++;
                }

                // Up to 4 allies needing ammo
                if (resupply != null && resupply.UnitsNeedingSupply != null)
                {
                    int cap = Mathf.Min(resupply.MaxDisplayedMarkers, resupply.UnitsNeedingSupply.Count);
                    for (int i = 0; i < cap && used < RadarBlipPool; i++)
                    {
                        var info = resupply.UnitsNeedingSupply[i];
                        Unit au = info.Unit;
                        if (au == null || au.disabled) continue;
                        Vector3 rel = au.transform.position - acPos;
                        float rx = rel.x * cosY - rel.z * sinY;
                        float rz = rel.x * sinY + rel.z * cosY;
                        float distM = Mathf.Sqrt(rx * rx + rz * rz);
                        float scale = distM > _tacRangeM ? (halfR / distM) : (halfR / _tacRangeM);
                        Vector2 bp = new Vector2(rx * scale, rz * scale);

                        string rawName = au.unitName;
                        if (string.IsNullOrEmpty(rawName)) rawName = au.name;

                        var blip = _tacBlips[used];
                        blip.gameObject.SetActive(true);
                        blip.rectTransform.anchoredPosition = bp;
                        blip.rectTransform.sizeDelta = new Vector2(12f, 12f);
                        blip.color = WsoTheme.WorldBlue;

                        _tacBlipData[used] = new TacBlipInfo
                        {
                            Active = true,
                            TargetUnit = au,
                            Name = WsoTheme.SanitizeAscii(rawName),
                            KindLabel = ru ? "СОЮЗНИК" : "ALLY",
                            DistKm = distM / 1000f,
                            Status = ru ? "МАЛО БК" : "LOW AMMO",
                            Plan = ru ? "СНАБЖЕНИЕ" : "RESUPPLY",
                            Col = WsoTheme.WorldBlue,
                            Pos = bp
                        };
                        used++;
                    }
                }

                if (_tacZoneImg != null)
                {
                    _tacZoneImg.gameObject.SetActive(fc.HasPriorityZone);
                    if (fc.HasPriorityZone)
                    {
                        Vector3 zRel = fc.PriorityZonePos.ToLocalPosition() - acPos;
                        float zrx = zRel.x * cosY - zRel.z * sinY;
                        float zrz = zRel.x * sinY + zRel.z * cosY;
                        float zd = Mathf.Sqrt(zrx * zrx + zrz * zrz);
                        float zScale = zd > _tacRangeM ? (halfR / zd) : (halfR / _tacRangeM);
                        float zDiam = Mathf.Clamp(fc.PriorityZoneRadius * 2f * (halfR / _tacRangeM), 22f, 140f);
                        _tacZoneRt.anchoredPosition = new Vector2(zrx * zScale, zrz * zScale);
                        _tacZoneRt.sizeDelta = new Vector2(zDiam, zDiam);
                    }
                }
            }
            else
            {
                if (_tacZoneImg != null)
                {
                    _tacZoneImg.gameObject.SetActive(_hangarDemoZoneActive);
                    if (_hangarDemoZoneActive)
                    {
                        float zDiam = Mathf.Clamp(4000f * 2f * (halfR / _tacRangeM), 26f, 120f);
                        _tacZoneRt.anchoredPosition = _hangarDemoZoneNorm * halfR;
                        _tacZoneRt.sizeDelta = new Vector2(zDiam, zDiam);
                    }
                }

                string[] exNames = ru
                    ? (plain ? new[] { "CI-22 CRICKET", "РАДАР ПВО", "КРЫЛАТАЯ РАКЕТА", "ПУСТОЙ ТАНК", "СОЮЗНИК 15% БОЕЗАП." }
                             : new[] { "CI-22 CRICKET", "ЗРК РАДАР", "КРЫЛАТАЯ РАКЕТА", "ПУСТОЙ ТАНК", "СОЮЗНИК 15% БК" })
                    : (plain ? new[] { "CI-22 CRICKET", "AA RADAR", "CRUISE MISSILE", "EMPTY TANK", "ALLY 15% AMMO" }
                             : new[] { "CI-22 CRICKET", "SAM RADAR", "CRUISE MSL", "EMPTY MBT", "ALLY 15% AMMO" });
                string[] exShort = ru
                    ? (plain ? new[] { "CRICKET 3.4k > ПУШКА", "ПВО 14k > РАДАР", "РАК 22k > СБИТЬ", "ПУСТ 9k > ПРОП", "СОЮЗ 15% БЗ" }
                             : new[] { "CRICKET 3.4k > ПУШКА", "ЗРК 14k > ARAD", "КР 22k > AAM", "ПУСТОЙ 9k > ПРОПУСК", "СОЮЗ 15% БК" })
                    : (plain ? new[] { "CRICKET 3.4k > GUN", "AA 14k > ANTI-R", "MSL 22k > HIT", "EMPTY 9k > SKIP", "ALLY 15% AMMO" }
                             : new[] { "CRICKET 3.4k > GUN", "SAM 14k > ARAD", "CRZ 22k > AAM", "EMPTY 9k > SKIP", "ALLY 15% AMMO" });
                string[] exKind = ru
                    ? new[] { "Лёгкий самолёт", "ПВО / Радар", "Крылатая ракета", "Бронетехника", "Союзник" }
                    : new[] { "Light Aircraft", "AA / Radar", "Cruise Missile", "Armor", "Ally" };
                float[] exDist = { 3.4f, 14.0f, 22.0f, 9.0f, 12.6f };
                string[] exStat = ru
                    ? (plain ? new[] { "Близко (<6k)", "Готов (6-18k)", "Готов (>18k)", "Пустой (0 патрон.)", "Мало боезапаса" }
                             : new[] { "Близко (<6k)", "Боеготов (6-18k)", "Боеготов (>18k)", "ПУСТ (0 БК)", "Низкий БК" })
                    : (plain ? new[] { "Near (<6k)", "Armed (6-18k)", "Armed (>18k)", "Empty (0 ammo)", "Low ammo" }
                             : new[] { "CLOSE (<6k)", "ARMED (6-18k)", "ARMED (>18k)", "EMPTY 0 AMMO", "LOW AMMO" });
                string[] exPlan = ru
                    ? (plain ? new[] { "Пушка (беречь ракеты)", "Бить противорадарной", "Автосбитие ракеты", "Пропустить (беречь ракету)", "Метка снабжения" }
                             : new[] { "Пушка (экономия ракет)", "Приоритет ARAD", "Перехват AAM АВТО", "ПРОПУСК (сохранить ракету)", "Подсветка снабжения" })
                    : (plain ? new[] { "Use gun (save missile)", "Anti-radar priority", "Auto-intercept missile", "Skip (save missile)", "Resupply marker" }
                             : new[] { "GUN-ECO (save missile)", "ARAD priority strike", "AAM AUTO intercept", "SKIP (save missile)", "Resupply marker" });

                for (int i = 0; i < HangarExPos.Length && used < RadarBlipPool; i++)
                {
                    int k = HangarExKind[i];
                    Color col = k == 0 ? WsoTheme.WorldCrimson : (k == 2 ? WsoTheme.TextMuted : WsoTheme.WorldBlue);
                    Vector2 bp = HangarExPos[i] * halfR;

                    var blip = _tacBlips[used];
                    blip.gameObject.SetActive(true);
                    blip.rectTransform.anchoredPosition = bp;
                    blip.rectTransform.sizeDelta = new Vector2(k == 2 ? 10f : 13f, k == 2 ? 10f : 13f);
                    blip.color = col;

                    _tacBlipLabels[i].gameObject.SetActive(true);
                    _tacBlipLabels[i].text = exShort[i];
                    _tacBlipLabels[i].color = col;
                    _tacBlipLabels[i].rectTransform.anchoredPosition = bp + HangarExLabelOff[i];

                    _tacBlipData[used] = new TacBlipInfo
                    {
                        Active = true,
                        Name = exNames[i],
                        KindLabel = exKind[i],
                        DistKm = exDist[i],
                        Status = exStat[i],
                        Plan = exPlan[i],
                        Col = col,
                        Pos = bp
                    };
                    used++;
                }
            }

            for (int i = used; i < RadarBlipPool; i++)
                _tacBlips[i].gameObject.SetActive(false);

            if (_tacSelectedBlip >= used) _tacSelectedBlip = -1;
            if (_tacHoveredBlip >= used) _tacHoveredBlip = -1;
            UpdateInspectorAndRing(ru);

            var aam = GetAamIntercept != null ? GetAamIntercept() : AamInterceptMode.Auto;
            string aamLbl = aam == AamInterceptMode.Auto ? (ru ? "АВТО" : "AUTO")
                : (aam == AamInterceptMode.SelfOnly ? (ru ? "СВОИ" : "SELF")
                : (aam == AamInterceptMode.AlliesAndSelf ? (ru ? "СОЮЗ+СВОИ" : "ALLY+SELF") : (ru ? "ВЫКЛ" : "OFF")));
            _tacFooterTxt.text = ru
                ? (plain ? $"ПУШКА <4.8k  -  СБИТИЕ РАКЕТ: {aamLbl}  -  ПУСТЫЕ: ПРОПУСК  -  ВИДИТ: {spottedCount}"
                         : $"ПУШКА <4.8k  -  AAM: {aamLbl}  -  ПУСТЫЕ: ПРОПУСК  -  ВИДИТ: {spottedCount}")
                : (plain ? $"GUN <4.8k  -  ANTI-MSL: {aamLbl}  -  EMPTY: SKIP  -  SEEN: {spottedCount}"
                         : $"GUN-ECO <4.8k  -  AAM: {aamLbl}  -  EMPTY: SKIP  -  SPOTTED: {spottedCount}");

            // Right card 1: profile
            string presetId = store != null ? GetSafePresetId(store) : "AirFirst";
            Doctrine doc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            _tacProfHdr.text = ru ? "АКТИВНЫЙ ПРОФИЛЬ" : "ACTIVE PROFILE";
            _tacPresetBig.text = PresetShortLabel(presetId, ru).ToUpperInvariant();
            _tacPresetBig.color = acc;
            _tacDocLine.text = (ru ? (plain ? "Режим: " : "Доктрина: ") : (plain ? "Mode: " : "Doctrine: ")) + DoctrineShort(doc, ru);
            int resv = GetReserveAam != null ? GetReserveAam() : 0;
            float zkm = GetZoneRadius != null ? GetZoneRadius() / 1000f : 4f;
            _tacPillsLine.text = ru
                ? (plain ? $"Сбитие ракет: {aamLbl}  -  Запас: {resv}  -  Зона: {zkm:0.#} км"
                         : $"AAM Перехват: {aamLbl}  -  Резерв: {resv}  -  Зона: {zkm:0.#} км")
                : (plain ? $"Anti-missile: {aamLbl}  -  Keep: {resv}  -  Zone: {zkm:0.#} km"
                         : $"AAM Intercept: {aamLbl}  -  Reserve: {resv}  -  Zone: {zkm:0.#} km");

            // Right card 2: live stats
            _tacStatHdr.text = ru ? "СВОДКА СИСТЕМЫ" : "LIVE TELEMETRY";
            _tacStatVal[0].text = inFlight ? spottedCount.ToString(CultureInfo.InvariantCulture) : "DEMO";
            _tacStatLbl[0].text = ru ? "ВИДИТ ВРАГОВ" : "SPOTTED";
            _tacStatVal[1].text = learner != null ? learner.RuleCount.ToString(CultureInfo.InvariantCulture) : "0";
            _tacStatLbl[1].text = ru ? "ПРАВИЛ ИИ" : "AI RULES";
            _tacStatVal[2].text = fc != null && inFlight ? fc.GunAmmoCount.ToString(CultureInfo.InvariantCulture) : "-";
            _tacStatLbl[2].text = ru ? "ПАТРОНЫ ПУШКИ" : "GUN AMMO";
            bool telOk = tel != null && !tel.IsPaused && (GetRecordTelemetry == null || GetRecordTelemetry());
            _tacStatVal[3].text = telOk ? (ru ? "ГОТОВА" : "READY") : (ru ? "ПАУЗА" : "PAUSED");
            _tacStatVal[3].color = telOk ? WsoTheme.Phosphor : WsoTheme.CombatAmber;
            _tacStatLbl[3].text = ru ? (plain ? "ЗАПИСЬ БОЯ" : "ТЕЛЕМЕТРИЯ") : (plain ? "FLIGHT LOG" : "TELEMETRY");

            // Right card 3: quick jumps
            _tacJumpHdr.text = ru ? "РАЗДЕЛЫ" : "SYSTEM PAGES";
            string[] jT = ru
                ? (plain ? new[] { "1. ОРУЖИЕ", "2. ЦЕЛИ", "3. ЗАЩИТА", "4. НАСТРОЙКИ" }
                         : new[] { "1. АРСЕНАЛ", "2. ДОКТРИНА", "3. ЗАЩИТА И ИИ", "4. НАСТРОЙКИ" })
                : (plain ? new[] { "1. WEAPONS", "2. TARGETS", "3. DEFENSE", "4. SETTINGS" }
                         : new[] { "1. ORDNANCE", "2. DOCTRINE", "3. DEFENSE & AI", "4. SETTINGS" });
            string[] jS = ru
                ? (plain ? new[] { "Дальность / Залп / Вкл", "Порядок целей / Пресеты", "Ловушки / Помехи / Лазер", "Цвета / Масштаб / Экран" }
                         : new[] { "Дальность / Залп", "Приоритет / Пресеты", "РЭБ / Лазер / ИИ", "HUD / Масштаб / Экспорт" })
                : (plain ? new[] { "Range / Shots / On-Off", "Target Order / Presets", "Flares / Jammer / Laser", "Colors / Scale / Screen" }
                         : new[] { "Range / Salvo / Lock", "Priority / Presets", "EW / Laser / AI", "HUD / Scale / Export" });
            for (int i = 0; i < 4; i++)
            {
                _tacJumpTitle[i].text = jT[i];
                _tacJumpSub[i].text = jS[i];
            }
        }
    }
}
