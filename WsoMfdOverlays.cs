using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SALVO
{
    public sealed class WsoHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Action<RectTransform> OnEnter;
        public Action OnExit;

        public void OnPointerEnter(PointerEventData eventData)
        {
            OnEnter?.Invoke(transform as RectTransform);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            OnExit?.Invoke();
        }

        // Consume clicks so clicking "?" on a SwitchTile never bubbles up and toggles the switch.
        public void OnPointerClick(PointerEventData eventData)
        {
        }
    }

    // Non-blocking hover trigger: shows tooltips on hover while letting clicks pass through to Buttons.
    public sealed class WsoPassiveHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<RectTransform> OnEnter;
        public Action OnExit;

        public void OnPointerEnter(PointerEventData eventData)
        {
            OnEnter?.Invoke(transform as RectTransform);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            OnExit?.Invoke();
        }
    }

    // Modular overlay layer living inside the SALVO MFD window:
    // - Hover "?" help tooltips (clamped inside MFD bounds)
    // - Confirmation modal for destructive actions
    // - Defense sub-settings modal (flare cadence, laser priority, AAM missile intercept)
    // - HUD Icon Legend modal (intent + defense symbols, EN/RU)
    // - Interactive 4-panel cutout spotlight tutorial with initial EN/RU choice
    public sealed class WsoMfdOverlays
    {
        private const float WinW = 1220f;
        private const float WinH = 740f;

        private RectTransform _winRt;
        private TMP_FontAsset _font;
        private WsoCombatAudio _audio;

        // Callbacks
        public Func<bool> IsRu;
        public Func<bool> IsMpClient;
        public Action<Language> SetLanguage;
        public Func<HudAccentPreset> GetAccent;
        public Func<FlareProfile> GetFlareProfile;
        public Action<FlareProfile> SetFlareProfile;
        public Func<bool> GetAutoThrottleIr;
        public Action<bool> SetAutoThrottleIr;
        public Func<LaserPriorityMode> GetLaserPriority;
        public Action<LaserPriorityMode> SetLaserPriority;
        public Func<AamInterceptMode> GetAamIntercept;
        public Action<AamInterceptMode> SetAamIntercept;
        public Func<EcmWindowProfile> GetEcmWindowProfile;
        public Action<EcmWindowProfile> SetEcmWindowProfile;
        public Func<bool> GetLaserOffensiveBurn;
        public Action<bool> SetLaserOffensiveBurn;
        public Func<JamPodScope> GetJamPodScope;
        public Action<JamPodScope> SetJamPodScope;
        public Func<AaRingsMode> GetAaRingsMode;
        public Action<AaRingsMode> SetAaRingsMode;
        public Func<NotchDisplayMode> GetNotchDisplayMode;
        public Action<NotchDisplayMode> SetNotchDisplayMode;
        public Func<SelfLearnApplyMode> GetSelfLearnApplyMode;
        public Action<SelfLearnApplyMode> SetSelfLearnApplyMode;
        public Func<bool> GetForceAllowTelemetry;
        public Action<bool> SetForceAllowTelemetry;
        public Func<WsoTelemetry> GetTelemetry;
        public Action<bool> SetTutorialCompleted;
        public Action<int> SwitchTab;
        public Action<int> SwitchTabSilent;
        public Action MarkDirty;

        // Hover Tooltip
        private GameObject _tooltipRoot;
        private RectTransform _tooltipRt;
        private Image _tooltipBorder;
        private TMP_Text _tooltipTitle;
        private TMP_Text _tooltipBody;
        private Func<string> _tipGetTitle;
        private Func<string> _tipGetBody;

        // Confirm Modal
        private GameObject _confirmRoot;
        private Image _confirmBorder;
        private TMP_Text _confirmTitle;
        private TMP_Text _confirmBody;
        private TMP_Text _confirmOkTxt;
        private TMP_Text _confirmCancelTxt;
        private Image _confirmOkBg;
        private Image _confirmOkBorder;
        private Action _confirmAction;

        // Defense Tile Settings Modal
        private GameObject _subRoot;
        private RectTransform _subCardRt;
        private Image _subBorder;
        private TMP_Text _subTitle;
        private GameObject _subHostBadge;
        private TMP_Text _subHostBadgeTxt;
        private TMP_Text _subCloseTxt;
        private TMP_Text _subNote;
        private RectTransform _subNoteRt;
        private TMP_Text _subFlareHdr;
        private TMP_Text _subLaserHdr;
        private TMP_Text _subAamHdr;
        private readonly Image[] _subFlareBg = new Image[4];
        private readonly Image[] _subFlareBd = new Image[4];
        private readonly TMP_Text[] _subFlareTxt = new TMP_Text[4];
        private readonly Image[] _subLaserBg = new Image[4];
        private readonly Image[] _subLaserBd = new Image[4];
        private readonly TMP_Text[] _subLaserTxt = new TMP_Text[4];
        private readonly Image[] _subAamBg = new Image[4];
        private readonly Image[] _subAamBd = new Image[4];
        private readonly TMP_Text[] _subAamTxt = new TMP_Text[4];
        private int _subTile = 0;

        // Generic Detail Modal (learning rule breakdown, hotkeys)
        private GameObject _detailRoot;
        private Image _detailBorder;
        private TMP_Text _detailTitle;
        private TMP_Text _detailBody;
        private ScrollRect _detailScroll;

        // Unit sub-order modal (double priority: specific unit types inside one category)
        private GameObject _unitRoot;
        private RectTransform _unitCardRt;
        private RectTransform _unitScrollRt;
        private Image _unitBorder;
        private TMP_Text _unitTitle;
        private TMP_Text _unitSub;
        private RectTransform _unitContentRt;
        private ScrollRect _unitScroll;
        private Func<System.Collections.Generic.List<WsoDoctrineStore.UnitTypeOption>> _unitGetItems;
        private Action<int, int> _unitMove;
        private Action _unitReset;

        // HUD Icon Legend Modal (12 rows: 2 cols x 6 rows, incl. SpotSeen / SpotHarmless)
        private GameObject _legendRoot;
        private Image _legendBorder;
        private TMP_Text _legendTitle;
        private TMP_Text _legendCloseTxt;
        private Image _legendCloseBd;
        private TMP_Text _legendPageBtnTxt;
        private Image _legendPageBtnBd;
        private int _legendPage; // 0 = HUD Status Icons, 1 = 8-Slot Target Square
        private GameObject _legendPage0Root;
        private GameObject _legendPage1Root;
        private readonly Image[] _legendRowBds = new Image[12];
        private readonly Image[] _legendIcons = new Image[12];
        private readonly TMP_Text[] _legendTitles = new TMP_Text[12];
        private readonly TMP_Text[] _legendDescs = new TMP_Text[12];
        private readonly TMP_Text[] _slotLegendTitles = new TMP_Text[8];
        private readonly TMP_Text[] _slotLegendDescs = new TMP_Text[8];
        private readonly TMP_Text[] _slotDiagramTags = new TMP_Text[8];
        private TMP_Text _slotCodesNote;

        // Interactive Spotlight Tutorial
        private GameObject _tourRoot;
        private readonly Image[] _tourScrims = new Image[4]; // Top, Bottom, Left, Right
        private GameObject _tourHighlight;
        private RectTransform _tourHighlightRt;
        private Image _tourHighlightImg;
        private GameObject _tourWelcomeCard;
        private Image _tourWelcomeBorder;
        private TMP_Text _tourWelcomeTitle;
        private TMP_Text _tourWelcomeAuthor;
        private TMP_Text _tourWelcomeBody;
        private Image _tourLangEnBg;
        private Image _tourLangEnBd;
        private TMP_Text _tourLangEnTxt;
        private Image _tourLangRuBg;
        private Image _tourLangRuBd;
        private TMP_Text _tourLangRuTxt;
        private TMP_Text _tourStartTxt;
        private TMP_Text _tourWelcomeSkipTxt;
        private GameObject _tourCallout;
        private RectTransform _tourCalloutRt;
        private Image _tourCalloutBorder;
        private TMP_Text _tourStepBadge;
        private TMP_Text _tourStepTitle;
        private TMP_Text _tourStepBody;
        private TMP_Text _tourBackTxt;
        private TMP_Text _tourNextTxt;
        private TMP_Text _tourSkipTxt;
        private int _tourStep = -1; // -1 = closed, 0 = welcome, 1..5 = spotlight steps

        public bool IsModalOpen =>
            (_confirmRoot != null && _confirmRoot.activeSelf) ||
            (_subRoot != null && _subRoot.activeSelf) ||
            (_detailRoot != null && _detailRoot.activeSelf) ||
            (_unitRoot != null && _unitRoot.activeSelf) ||
            (_legendRoot != null && _legendRoot.activeSelf) ||
            (_tourRoot != null && _tourRoot.activeSelf);

        public bool IsTourOpen => _tourRoot != null && _tourRoot.activeSelf;

        public void Build(RectTransform winRt, TMP_FontAsset font, WsoCombatAudio audio)
        {
            _winRt = winRt;
            _font = font;
            _audio = audio;

            BuildConfirmModal(winRt);
            BuildDefenseSubModal(winRt);
            BuildDetailModal(winRt);
            BuildUnitOrderModal(winRt);
            BuildLegendModal(winRt);
            BuildTutorialOverlay(winRt);
            BuildTooltip(winRt);
        }

        public void RaiseToTop()
        {
            if (_confirmRoot != null) _confirmRoot.transform.SetAsLastSibling();
            if (_subRoot != null) _subRoot.transform.SetAsLastSibling();
            if (_detailRoot != null) _detailRoot.transform.SetAsLastSibling();
            if (_unitRoot != null) _unitRoot.transform.SetAsLastSibling();
            if (_legendRoot != null) _legendRoot.transform.SetAsLastSibling();
            if (_tourRoot != null) _tourRoot.transform.SetAsLastSibling();
            if (_tooltipRoot != null) _tooltipRoot.transform.SetAsLastSibling();
        }

        public void HideAll()
        {
            HideTooltip();
            if (_confirmRoot != null) _confirmRoot.SetActive(false);
            if (_subRoot != null) _subRoot.SetActive(false);
            if (_detailRoot != null) _detailRoot.SetActive(false);
            if (_unitRoot != null) _unitRoot.SetActive(false);
            if (_legendRoot != null) _legendRoot.SetActive(false);
            if (_tourRoot != null) _tourRoot.SetActive(false);
            _confirmAction = null;
            _tourStep = -1;
        }

        // Returns true if Escape consumed a modal instead of closing the entire MFD.
        public bool TryHandleEscape()
        {
            if (_confirmRoot != null && _confirmRoot.activeSelf)
            {
                _confirmRoot.SetActive(false);
                _confirmAction = null;
                _audio?.PlayClickSoft();
                return true;
            }
            if (_subRoot != null && _subRoot.activeSelf)
            {
                _subRoot.SetActive(false);
                _audio?.PlayClickSoft();
                return true;
            }
            if (_detailRoot != null && _detailRoot.activeSelf)
            {
                _detailRoot.SetActive(false);
                _audio?.PlayClickSoft();
                return true;
            }
            if (_unitRoot != null && _unitRoot.activeSelf)
            {
                _unitRoot.SetActive(false);
                _audio?.PlayClickSoft();
                return true;
            }
            if (_legendRoot != null && _legendRoot.activeSelf)
            {
                _legendRoot.SetActive(false);
                _audio?.PlayClickSoft();
                return true;
            }
            if (_tourRoot != null && _tourRoot.activeSelf)
            {
                FinishTutorial(true);
                return true;
            }
            return false;
        }

        public void ApplyAccent()
        {
            Color acc = GetActiveAccent();
            if (_tooltipBorder != null) _tooltipBorder.color = acc;
            if (_subBorder != null) _subBorder.color = acc;
            if (_detailBorder != null) _detailBorder.color = acc;
            if (_unitBorder != null) _unitBorder.color = acc;
            if (_legendBorder != null) _legendBorder.color = acc;
            if (_tourHighlightImg != null) _tourHighlightImg.color = acc;
            if (_tourCalloutBorder != null) _tourCalloutBorder.color = acc;
            if (_tourWelcomeBorder != null) _tourWelcomeBorder.color = acc;
            if (_subRoot != null && _subRoot.activeSelf) RefreshSubModal();
            if (_unitRoot != null && _unitRoot.activeSelf) RefreshUnitOrder();
            if (_legendRoot != null && _legendRoot.activeSelf) RefreshLegendModal();
            if (_tourRoot != null && _tourRoot.activeSelf) RefreshTourStep();
        }

        // Attach a clean "?" hover badge anywhere inside a card (top-right anchored).
        public GameObject AttachHelpBadge(Transform parent, float rightInset, float topY, Func<string> getTitle, Func<string> getBody)
        {
            var go = new GameObject("HelpQ", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-rightInset, -topY);
            rt.sizeDelta = new Vector2(18f, 18f);

            var img = go.GetComponent<Image>();
            img.sprite = WsoProceduralSprites.IconHelpQ;
            img.preserveAspect = true;
            img.color = WsoTheme.TextMuted;
            img.raycastTarget = true;

            var trig = go.AddComponent<WsoHoverTrigger>();
            trig.OnEnter = anchor =>
            {
                img.color = WsoTheme.BlueBright;
                ShowTooltip(anchor, getTitle, getBody);
            };
            trig.OnExit = () =>
            {
                img.color = WsoTheme.TextMuted;
                HideTooltip();
            };
            return go;
        }

        // Attach a non-blocking hover tooltip to any interactive button (OSB, radar blip, etc.).
        public void AttachHoverTooltip(GameObject target, Func<string> getTitle, Func<string> getBody)
        {
            if (target == null) return;
            var trig = target.GetComponent<WsoPassiveHoverTrigger>();
            if (trig == null) trig = target.AddComponent<WsoPassiveHoverTrigger>();
            trig.OnEnter = anchor => ShowTooltip(anchor, getTitle, getBody);
            trig.OnExit = HideTooltip;
        }

        // =====================================================================
        // Hover Tooltip
        // =====================================================================
        private void BuildTooltip(Transform parent)
        {
            _tooltipRoot = new GameObject("SALVO_Tooltip", typeof(RectTransform), typeof(Image));
            _tooltipRoot.transform.SetParent(parent, false);
            _tooltipRt = _tooltipRoot.GetComponent<RectTransform>();
            _tooltipRt.anchorMin = new Vector2(0f, 1f);
            _tooltipRt.anchorMax = new Vector2(0f, 1f);
            _tooltipRt.pivot = new Vector2(0f, 1f);
            _tooltipRt.sizeDelta = new Vector2(290f, 84f);

            var bg = _tooltipRoot.GetComponent<Image>();
            bg.sprite = WsoProceduralSprites.ChamferFill6;
            bg.type = Image.Type.Sliced;
            bg.color = WsoTheme.CarbonVoid;
            bg.raycastTarget = false;

            _tooltipBorder = WsoTheme.CreateImage(_tooltipRoot.transform, "Border", WsoProceduralSprites.ChamferBorder6, WsoTheme.TacticalBlue, false, Image.Type.Sliced);
            Stretch(_tooltipBorder.rectTransform);
            _tooltipBorder.raycastTarget = false;

            _tooltipTitle = MakeText(_tooltipRoot.transform, "Title", "", 12f, WsoTheme.BlueBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tooltipTitle.rectTransform, 12f, 8f, 266f, 18f);

            _tooltipBody = MakeText(_tooltipRoot.transform, "Body", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            _tooltipBody.textWrappingMode = TextWrappingModes.Normal;
            _tooltipBody.overflowMode = TextOverflowModes.Overflow;
            WsoTheme.SetRect(_tooltipBody.rectTransform, 12f, 28f, 266f, 66f);

            _tooltipRoot.SetActive(false);
        }

        public void ShowTooltip(RectTransform anchor, Func<string> getTitle, Func<string> getBody)
        {
            if (_tooltipRoot == null || _winRt == null || anchor == null) return;
            _tipGetTitle = getTitle;
            _tipGetBody = getBody;
            _tooltipTitle.text = _tipGetTitle != null ? _tipGetTitle() : "";
            _tooltipBody.text = _tipGetBody != null ? _tipGetBody() : "";
            _tooltipBorder.color = GetActiveAccent();

            float cardW = 300f;
            float prefH = _tooltipBody.GetPreferredValues(_tooltipBody.text, cardW - 24f, 0f).y;
            float bodyH = Mathf.Clamp(prefH + 10f, 36f, 210f);
            float cardH = 32f + bodyH;
            _tooltipRt.sizeDelta = new Vector2(cardW, cardH);
            _tooltipTitle.rectTransform.sizeDelta = new Vector2(cardW - 24f, 18f);
            _tooltipBody.rectTransform.sizeDelta = new Vector2(cardW - 24f, bodyH);

            // Convert anchor center to MFD window top-left coordinates.
            Vector3 worldPos = anchor.TransformPoint(anchor.rect.center);
            Vector2 localPt = _winRt.InverseTransformPoint(worldPos);
            float xFromLeft = localPt.x + WinW * 0.5f;
            float yFromTop = WinH * 0.5f - localPt.y;

            float tx = xFromLeft + 14f;
            if (tx + cardW > WinW - 14f) tx = xFromLeft - cardW - 14f;
            float ty = yFromTop + 10f;
            if (ty + cardH > WinH - 14f) ty = yFromTop - cardH - 10f;
            tx = Mathf.Clamp(tx, 14f, WinW - cardW - 14f);
            ty = Mathf.Clamp(ty, 14f, WinH - cardH - 14f);

            _tooltipRt.anchoredPosition = new Vector2(tx, -ty);
            _tooltipRoot.transform.SetAsLastSibling();
            _tooltipRoot.SetActive(true);
        }

        public void HideTooltip()
        {
            if (_tooltipRoot != null) _tooltipRoot.SetActive(false);
        }

        // =====================================================================
        // Confirmation Modal (for destructive actions)
        // =====================================================================
        private void BuildConfirmModal(Transform parent)
        {
            _confirmRoot = new GameObject("SALVO_ConfirmModal", typeof(RectTransform), typeof(Image));
            _confirmRoot.transform.SetParent(parent, false);
            Stretch(_confirmRoot.GetComponent<RectTransform>());
            var scrim = _confirmRoot.GetComponent<Image>();
            scrim.sprite = WsoProceduralSprites.Solid;
            scrim.color = WsoTheme.ScrimBackdrop;
            scrim.raycastTarget = true;

            var card = MakeCard(_confirmRoot.transform, "Card", WsoTheme.ModalSolid, WsoTheme.CombatAmber, out _, out _confirmBorder);
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(440f, 198f);

            _confirmTitle = MakeText(card.transform, "Title", "", 15f, WsoTheme.CombatAmber, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_confirmTitle.rectTransform, 22f, 18f, 396f, 26f);

            _confirmBody = MakeText(card.transform, "Body", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            _confirmBody.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_confirmBody.rectTransform, 22f, 52f, 396f, 76f);

            var cancelBtn = MakeCard(card.transform, "CancelBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(cancelBtn.GetComponent<RectTransform>(), 22f, 138f, 188f, 40f);
            _confirmCancelTxt = MakeText(cancelBtn.transform, "Txt", "CANCEL", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_confirmCancelTxt.rectTransform);
            AddClick(cancelBtn, () =>
            {
                _confirmRoot.SetActive(false);
                _confirmAction = null;
                _audio?.PlayClickSoft();
            });

            var okBtn = MakeCard(card.transform, "OkBtn", WsoTheme.AmberWash, WsoTheme.CombatAmber, out _confirmOkBg, out _confirmOkBorder);
            WsoTheme.SetRect(okBtn.GetComponent<RectTransform>(), 230f, 138f, 188f, 40f);
            _confirmOkTxt = MakeText(okBtn.transform, "Txt", "CONFIRM", 13f, WsoTheme.AmberBright, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_confirmOkTxt.rectTransform);
            AddClick(okBtn, () =>
            {
                Action act = _confirmAction;
                _confirmAction = null;
                _confirmRoot.SetActive(false);
                _audio?.PlayToggle(true);
                act?.Invoke();
                MarkDirty?.Invoke();
            });

            _confirmRoot.SetActive(false);
        }

        public void ShowConfirm(string title, string body, string confirmText, string cancelText, Color accent, Action onConfirm)
        {
            if (_confirmRoot == null) return;
            HideTooltip();
            _confirmTitle.text = title ?? "";
            _confirmTitle.color = accent;
            _confirmBody.text = body ?? "";
            _confirmOkTxt.text = confirmText ?? "CONFIRM";
            _confirmOkTxt.color = accent;
            _confirmCancelTxt.text = cancelText ?? "CANCEL";
            _confirmBorder.color = accent;
            _confirmOkBorder.color = accent;
            _confirmOkBg.color = new Color(accent.r, accent.g, accent.b, 0.20f);
            _confirmAction = onConfirm;
            _confirmRoot.transform.SetAsLastSibling();
            _confirmRoot.SetActive(true);
            _audio?.PlayClickSoft();
        }

        // =====================================================================
        // Per-Tile Settings Modal (one gear per Defense/AI tile, no shared duplicates)
        // =====================================================================
        private void BuildDefenseSubModal(Transform parent)
        {
            _subRoot = new GameObject("SALVO_DefenseSubModal", typeof(RectTransform), typeof(Image));
            _subRoot.transform.SetParent(parent, false);
            Stretch(_subRoot.GetComponent<RectTransform>());
            var scrim = _subRoot.GetComponent<Image>();
            scrim.sprite = WsoProceduralSprites.Solid;
            scrim.color = WsoTheme.ScrimBackdrop;
            scrim.raycastTarget = true;

            var card = MakeCard(_subRoot.transform, "Card", WsoTheme.ModalSolid, WsoTheme.Phosphor, out _, out _subBorder);
            var crt = card.GetComponent<RectTransform>();
            _subCardRt = crt;
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(560f, 384f);

            _subTitle = MakeText(card.transform, "Title", "", 15f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_subTitle.rectTransform, 22f, 16f, 344f, 26f);

            _subHostBadge = MakeCard(card.transform, "HostBadge", WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(_subHostBadge.GetComponent<RectTransform>(), 372f, 17f, 86f, 24f);
            _subHostBadgeTxt = MakeText(_subHostBadge.transform, "Txt", "HOST ONLY", 11f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_subHostBadgeTxt.rectTransform);
            _subHostBadge.SetActive(false);

            var closeBtn = MakeCard(card.transform, "CloseBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(closeBtn.GetComponent<RectTransform>(), 466f, 14f, 72f, 30f);
            _subCloseTxt = MakeText(closeBtn.transform, "Txt", "DONE", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_subCloseTxt.rectTransform);
            AddClick(closeBtn, () =>
            {
                _subRoot.SetActive(false);
                _audio?.PlayClickSoft();
                MarkDirty?.Invoke();
            });

            _subFlareHdr = MakeText(card.transform, "FHdr", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_subFlareHdr.rectTransform, 22f, 56f, 516f, 20f);
            BuildSegmentedRow(card.transform, "Row0", 80f, _subFlareBg, _subFlareBd, _subFlareTxt, idx => OnSubPick(0, idx));

            _subLaserHdr = MakeText(card.transform, "LHdr", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_subLaserHdr.rectTransform, 22f, 138f, 516f, 20f);
            BuildSegmentedRow(card.transform, "Row1", 162f, _subLaserBg, _subLaserBd, _subLaserTxt, idx => OnSubPick(1, idx));

            _subAamHdr = MakeText(card.transform, "AHdr", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_subAamHdr.rectTransform, 22f, 220f, 516f, 20f);
            BuildSegmentedRow(card.transform, "Row2", 244f, _subAamBg, _subAamBd, _subAamTxt, idx => OnSubPick(2, idx));

            _subNote = MakeText(card.transform, "Note", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            _subNote.textWrappingMode = TextWrappingModes.Normal;
            _subNoteRt = _subNote.rectTransform;
            WsoTheme.SetRect(_subNoteRt, 22f, 142f, 516f, 200f);

            _subRoot.SetActive(false);
        }

        private void BuildSegmentedRow(Transform parent, string tag, float y, Image[] bgs, Image[] bds, TMP_Text[] txts, Action<int> onPick)
        {
            const float Gap = 8f;
            const float W = (516f - Gap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var seg = MakeCard(parent, tag + "_" + i, WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out bgs[i], out bds[i]);
                WsoTheme.SetRect(seg.GetComponent<RectTransform>(), 22f + i * (W + Gap), y, W, 42f);
                txts[i] = MakeText(seg.transform, "Txt", "", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                Stretch(txts[i].rectTransform);
                AddClick(seg, () => onPick(idx));
            }
        }

        public void ShowTileSettings(int tileIdx)
        {
            if (_subRoot == null) return;
            _subTile = Mathf.Clamp(tileIdx, 0, 8);
            HideTooltip();
            RefreshSubModal();
            _subRoot.transform.SetAsLastSibling();
            _subRoot.SetActive(true);
            _audio?.PlayClickSoft();
        }

        // Kept for compatibility: old shared entry now opens the first tile's own settings.
        public void ShowDefenseSubSettings() => ShowTileSettings(0);

        private void OnSubPick(int row, int idx)
        {
            switch (_subTile)
            {
                case 0:
                    if (row == 0) SetFlareProfile?.Invoke((FlareProfile)idx);
                    else if (row == 1) SetAutoThrottleIr?.Invoke(idx == 0);
                    break;
                case 1:
                    if (row == 0) SetEcmWindowProfile?.Invoke((EcmWindowProfile)idx);
                    break;
                case 2:
                    if (row == 0) SetLaserPriority?.Invoke((LaserPriorityMode)idx);
                    else if (row == 1) SetLaserOffensiveBurn?.Invoke(idx == 0);
                    break;
                case 3:
                    if (row == 0) SetJamPodScope?.Invoke((JamPodScope)idx);
                    break;
                case 4:
                    if (row == 0) SetAaRingsMode?.Invoke((AaRingsMode)idx);
                    break;
                case 5:
                    if (row == 0) SetNotchDisplayMode?.Invoke((NotchDisplayMode)idx);
                    break;
                case 6:
                    if (row == 0) SetSelfLearnApplyMode?.Invoke((SelfLearnApplyMode)idx);
                    break;
                case 7:
                    if (row == 0) SetForceAllowTelemetry?.Invoke(idx == 0);
                    break;
                case 8:
                    if (row == 0) SetAamIntercept?.Invoke((AamInterceptMode)idx);
                    break;
            }
            _audio?.PlayToggle(true);
            RefreshSubModal();
            MarkDirty?.Invoke();
        }

        private void ApplySubRow(int row, bool visible, string header, string[] labels, int selected, Color acc, Color wash)
        {
            TMP_Text hdr = row == 0 ? _subFlareHdr : (row == 1 ? _subLaserHdr : _subAamHdr);
            Image[] bgs = row == 0 ? _subFlareBg : (row == 1 ? _subLaserBg : _subAamBg);
            Image[] bds = row == 0 ? _subFlareBd : (row == 1 ? _subLaserBd : _subAamBd);
            TMP_Text[] txts = row == 0 ? _subFlareTxt : (row == 1 ? _subLaserTxt : _subAamTxt);
            if (hdr != null)
            {
                hdr.gameObject.SetActive(visible);
                if (visible) hdr.text = header ?? "";
            }
            int n = visible && labels != null ? labels.Length : 0;
            for (int i = 0; i < 4; i++)
            {
                bool on = i < n;
                if (bgs[i] != null) bgs[i].gameObject.SetActive(on);
                if (!on) continue;
                bool sel = i == selected;
                txts[i].text = labels[i];
                txts[i].color = sel ? WsoTheme.TextPrimary : WsoTheme.TextMuted;
                bgs[i].color = sel ? wash : WsoTheme.GunmetalCard;
                bds[i].color = sel ? acc : WsoTheme.FrameMuted;
            }
        }

        private void RefreshSubModal()
        {
            bool ru = IsRu != null && IsRu();
            bool mpClient = IsMpClient != null && IsMpClient();
            Color acc = GetActiveAccent();
            Color wash = WsoTheme.GetAccentWash(GetAccent != null ? GetAccent() : HudAccentPreset.Phosphor);
            _subBorder.color = acc;
            _subCloseTxt.text = ru ? "ГОТОВО" : "DONE";
            bool mpHostOnlyTile = mpClient && (_subTile < 4 || _subTile == 8);
            if (_subHostBadge != null)
            {
                _subHostBadge.SetActive(mpHostOnlyTile);
                if (mpHostOnlyTile && _subHostBadgeTxt != null)
                    _subHostBadgeTxt.text = ru ? "ХОСТ" : "HOST ONLY";
            }

            string title = "";
            string note = "";
            int rows = 1;
            switch (_subTile)
            {
                case 0:
                    title = ru ? "АВТО-ЛТЦ" : "AUTO-FLARES";
                    ApplySubRow(0, true, ru ? "ТЕМП СБРОСА ЛОВУШЕК" : "FLARE CADENCE",
                        ru ? new[] { "ЭКОНОМНО", "БАЛАНС", "АГРЕССИВНО" } : new[] { "CONSERVATIVE", "BALANCED", "AGGRESSIVE" },
                        GetFlareProfile != null ? (int)GetFlareProfile() : 1, acc, wash);
                    ApplySubRow(1, true, ru ? "АВТОТЯГА ОТ ИК-РАКЕТ" : "AUTO-THROTTLE ON IR",
                        ru ? new[] { "ВКЛ", "ВЫКЛ" } : new[] { "ON", "OFF" },
                        (GetAutoThrottleIr != null && !GetAutoThrottleIr()) ? 1 : 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "Экономно — реже и ближе к ракете; Агрессивно — раньше и чаще. Автотяга сбрасывает газ в 0% при ИК-ракете (выше 65 м AGL) и возвращает прежнюю тягу после ухода угрозы."
                        : "Conservative drops later and less often; Aggressive drops earlier and faster. Auto-throttle cuts power to 0% against incoming IR missiles (>65 m AGL) and restores your prior throttle once clear.";
                    rows = 2;
                    break;
                case 1:
                    title = ru ? "ОТВОРОТ РЭБ" : "ECM NOTCH";
                    ApplySubRow(0, true, ru ? "ОКНО СРАБАТЫВАНИЯ РЭБ" : "ECM FIRING WINDOW",
                        ru ? new[] { "РАНЬШЕ", "БАЛАНС", "ПОЗЖЕ" } : new[] { "EARLIER", "BALANCED", "LATER" },
                        GetEcmWindowProfile != null ? (int)GetEcmWindowProfile() : 1, acc, wash);
                    ApplySubRow(1, false, "", null, 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "Раньше — РЭБ включается на большем расстоянии и раньше по времени; Позже — экономит заряд, включаясь ближе. При отвороте 90° окно расширяется автоматически."
                        : "Earlier starts ECM farther/longer before impact; Later saves charge by starting closer. A 90-degree notch widens the window automatically.";
                    rows = 1;
                    break;
                case 2:
                    title = ru ? "ЛАЗЕРНОЕ ПРО" : "LASER PD";
                    ApplySubRow(0, true, ru ? "ПРИОРИТЕТ ЦЕЛИ" : "TARGET PRIORITY",
                        ru ? new[] { "СНАЧАЛА Я", "СОЮЗНИКИ", "БАЛАНС" } : new[] { "SELF FIRST", "ALLIES FIRST", "BALANCED" },
                        GetLaserPriority != null ? (int)GetLaserPriority() : 0, acc, wash);
                    ApplySubRow(1, true, ru ? "ЖЕЧЬ САМОЛЁТЫ ПРИ 15 МДЖ" : "BURN AIRCRAFT AT 15 MJ",
                        ru ? new[] { "ВКЛ", "ВЫКЛ" } : new[] { "ON", "OFF" },
                        (GetLaserOffensiveBurn != null && !GetLaserOffensiveBurn()) ? 1 : 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "Лазер не тратит энергию на недосягаемые углы. Даже при выборе «Союзники» близкая угроза по вам получает приоритет. Прожиг самолётов работает только когда нет входящих ракет."
                        : "Laser never wastes energy on unreachable angles. Even under Allies First, an urgent threat to you takes priority. Aircraft burn runs only when no incoming missiles are tracked.";
                    rows = 2;
                    break;
                case 3:
                    title = ru ? "ПОД РЭБ" : "EW JAM POD";
                    ApplySubRow(0, true, ru ? "ОХВАТ ЦЕЛЕЙ" : "TARGET SCOPE",
                        ru ? new[] { "САМОЗАЩИТА", "СОЮЗ+СВОИ", "ВСЕ РАДАРЫ" } : new[] { "SELF ONLY", "ALLIES+SELF", "ALL RADARS" },
                        GetJamPodScope != null ? (int)GetJamPodScope() : 2, acc, wash);
                    ApplySubRow(1, false, "", null, 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "Самозащита — только ракеты по вам; Союз+свои — ещё и ракеты по союзникам; Все радары — плюс проактивное глушение радаров ПВО/кораблей при запасе энергии."
                        : "Self Only — threats to you; Allies+Self — also threats to allies; All Radars — plus proactive jamming of SAM/ship radars when energy allows.";
                    rows = 1;
                    break;
                case 4:
                    title = ru ? "КРУГИ ПВО" : "AA RINGS";
                    ApplySubRow(0, true, ru ? "ЧТО РИСОВАТЬ НА КАРТЕ" : "MAP OVERLAY MODE",
                        ru ? new[] { "ТОЛЬКО ЗРК", "ЗРК + ПВО", "ВСЁ + ЗОНЫ" } : new[] { "SAM ONLY", "SAM + AA", "ALL + HEAT" },
                        GetAaRingsMode != null ? (int)GetAaRingsMode() : 2, acc, wash);
                    ApplySubRow(1, false, "", null, 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "ЗРК — дальние ракетные комплексы; ПВО — зенитки/CRAM/МАНПАДС; Зоны — тепловая карта скоплений и активных угроз."
                        : "SAM — long-range missile sites; AA — guns/CRAM/MANPADS; Heat — combat hot zones from AA overlap, missiles and enemy groups.";
                    rows = 1;
                    break;
                case 5:
                    title = ru ? "СТРЕЛКА 90" : "NOTCH 3D";
                    ApplySubRow(0, true, ru ? "ЧТО ПОКАЗЫВАТЬ" : "WHAT TO SHOW",
                        ru ? new[] { "СТРЕЛКА+БАННЕР", "ТОЛЬКО СТРЕЛКА", "ТОЛЬКО БАННЕР" } : new[] { "ARROW+BANNER", "ARROW ONLY", "BANNER ONLY" },
                        GetNotchDisplayMode != null ? (int)GetNotchDisplayMode() : 0, acc, wash);
                    ApplySubRow(1, false, "", null, 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "Стрелка показывает направление отворота у носа; баннер — текст «ОТВОРОТ 90» с углом и дистанцией."
                        : "Arrow shows the break direction near the nose; banner shows the BREAK 90 text with angle and distance.";
                    rows = 1;
                    break;
                case 6:
                    title = ru ? "САМООБУЧЕНИЕ" : "SELF-LEARN";
                    ApplySubRow(0, true, ru ? "ЧТО ПРИМЕНЯТЬ" : "WHAT TO APPLY",
                        ru ? new[] { "ВСЁ", "ТОЛЬКО ЗАЛП", "ТОЛЬКО УГОЛ", "НАБЛЮДАТЬ" } : new[] { "ALL", "SALVO ONLY", "ANGLE ONLY", "OBSERVE" },
                        GetSelfLearnApplyMode != null ? (int)GetSelfLearnApplyMode() : 0, acc, wash);
                    ApplySubRow(1, false, "", null, 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "Всё — применять залп, угол и дальность; Наблюдать — только собирать статистику, не меняя поведение. Сброс профиля — на вкладке «Настройки» или в матрице."
                        : "All — apply salvo, angle and range; Observe — collect stats without changing behavior. Profile reset stays in Settings / matrix.";
                    rows = 1;
                    break;
                case 7:
                    title = ru ? "ТЕЛЕМЕТРИЯ" : "TELEMETRY";
                    ApplySubRow(0, true, ru ? "ПРИНУДИТЕЛЬНАЯ ЗАПИСЬ" : "FORCE RECORDING",
                        ru ? new[] { "ВКЛ", "ВЫКЛ" } : new[] { "ON", "OFF" },
                        (GetForceAllowTelemetry != null && GetForceAllowTelemetry()) ? 0 : 1, acc, wash);
                    ApplySubRow(1, false, "", null, 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    var tel = GetTelemetry != null ? GetTelemetry() : null;
                    string status = tel == null ? (ru ? "недоступна" : "unavailable")
                        : (tel.IsPaused ? (ru ? "пауза: " + WsoTheme.SanitizeAscii(tel.PauseReason) : "paused: " + WsoTheme.SanitizeAscii(tel.PauseReason))
                        : (ru ? "активна" : "active"));
                    note = ru
                        ? "Пишет статистику чистой игры в <папка мода>/data/combat_telemetry.csv. Принудительная запись игнорирует проверку модов. Сейчас: " + status + "."
                        : "Writes vanilla combat outcomes to <mod folder>/data/combat_telemetry.csv. Force ignores mod checks. Now: " + status + ".";
                    rows = 1;
                    break;
                case 8:
                    title = ru ? "ПЕРЕХВАТ РАКЕТ В-В" : "AAM MISSILE INTERCEPT";
                    ApplySubRow(0, true, ru ? "КОГО ПЕРЕХВАТЫВАТЬ" : "INTERCEPT SCOPE",
                        ru ? new[] { "ТОЛЬКО СВОИ", "СОЮЗ+СВОИ", "ВЫКЛ", "АВТО" } : new[] { "SELF ONLY", "ALLIES+SELF", "OFF", "AUTO" },
                        GetAamIntercept != null ? (int)GetAamIntercept() : 0, acc, wash);
                    ApplySubRow(1, false, "", null, 0, acc, wash);
                    ApplySubRow(2, false, "", null, 0, acc, wash);
                    note = ru
                        ? "По умолчанию — АВТО (выбирает себя или союзника по угрозе и держит резерв). В режиме «Союз+свои»: если по вам летит радарная (не ИК) ракета, а вы уже отвернуты/глушите РЭБ, приоритет уходит на ракету, летящую в союзника."
                        : "Default is AUTO (picks self or ally per threat and keeps a reserve). In Allies+Self, if a radar-guided (not IR) missile is aimed at you and your notch/ECM already handles it, priority shifts to a missile aimed at an ally.";
                    rows = 1;
                    break;
            }
            _subTitle.text = title;
            if (_subCardRt != null)
            {
                float cardH = rows == 1 ? 236f : (rows == 2 ? 316f : 384f);
                _subCardRt.sizeDelta = new Vector2(560f, cardH);
            }
            if (_subNoteRt != null)
                WsoTheme.SetRect(_subNoteRt, 22f, rows == 1 ? 138f : (rows == 2 ? 222f : 300f), 516f, rows == 1 ? 80f : 76f);
            string mpPrefix = mpHostOnlyTile
                ? (ru ? "ХОСТ: активная защита работает только у хоста или в одиночной игре. " : "HOST ONLY: active defense runs only on host or single-player. ")
                : string.Empty;
            _subNote.text = mpPrefix + note;
        }

        // =====================================================================
        // Generic Detail Modal (scrollable text: rule breakdown, hotkeys)
        // =====================================================================
        private void BuildDetailModal(Transform parent)
        {
            _detailRoot = new GameObject("SALVO_DetailModal", typeof(RectTransform), typeof(Image));
            _detailRoot.transform.SetParent(parent, false);
            Stretch(_detailRoot.GetComponent<RectTransform>());
            var scrim = _detailRoot.GetComponent<Image>();
            scrim.sprite = WsoProceduralSprites.Solid;
            scrim.color = WsoTheme.ScrimBackdrop;
            scrim.raycastTarget = true;

            var card = MakeCard(_detailRoot.transform, "Card", WsoTheme.ModalSolid, WsoTheme.Phosphor, out _, out _detailBorder);
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(720f, 500f);

            _detailTitle = MakeText(card.transform, "Title", "", 15f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_detailTitle.rectTransform, 22f, 16f, 580f, 26f);

            var closeBtn = MakeCard(card.transform, "CloseBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(closeBtn.GetComponent<RectTransform>(), 626f, 14f, 72f, 30f);
            var closeTxt = MakeText(closeBtn.transform, "Txt", "OK", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(closeTxt.rectTransform);
            AddClick(closeBtn, () =>
            {
                _detailRoot.SetActive(false);
                _audio?.PlayClickSoft();
            });

            var srGo = new GameObject("DetailScroll", typeof(RectTransform), typeof(ScrollRect));
            srGo.transform.SetParent(card.transform, false);
            WsoTheme.SetRect(srGo.GetComponent<RectTransform>(), 22f, 58f, 676f, 420f);

            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vpGo.transform.SetParent(srGo.transform, false);
            var vpRt = vpGo.GetComponent<RectTransform>();
            Stretch(vpRt);
            vpGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(2, 8, 2, 12);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _detailBody = MakeText(contentGo.transform, "Body", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            _detailBody.textWrappingMode = TextWrappingModes.Normal;
            _detailBody.overflowMode = TextOverflowModes.Overflow;

            _detailScroll = srGo.GetComponent<ScrollRect>();
            _detailScroll.viewport = vpRt;
            _detailScroll.content = contentRt;
            _detailScroll.horizontal = false;
            _detailScroll.vertical = true;
            _detailScroll.scrollSensitivity = 34f;
            _detailScroll.movementType = ScrollRect.MovementType.Clamped;

            _detailRoot.SetActive(false);
        }

        public void ShowDetailModal(string title, string body)
        {
            if (_detailRoot == null) return;
            HideTooltip();
            _detailTitle.text = title ?? "";
            _detailBody.text = body ?? "";
            _detailRoot.transform.SetAsLastSibling();
            _detailRoot.SetActive(true);
            if (_detailScroll != null) _detailScroll.verticalNormalizedPosition = 1f;
            _audio?.PlayClickSoft();
        }

        // =====================================================================
        // Double-Priority Unit Sub-Order Modal
        // =====================================================================
        private void BuildUnitOrderModal(Transform parent)
        {
            _unitRoot = new GameObject("SALVO_UnitOrderModal", typeof(RectTransform), typeof(Image));
            _unitRoot.transform.SetParent(parent, false);
            Stretch(_unitRoot.GetComponent<RectTransform>());
            var scrim = _unitRoot.GetComponent<Image>();
            scrim.sprite = WsoProceduralSprites.Solid;
            scrim.color = WsoTheme.ScrimBackdrop;
            scrim.raycastTarget = true;

            var card = MakeCard(_unitRoot.transform, "Card", WsoTheme.ModalSolid, WsoTheme.Phosphor, out _, out _unitBorder);
            var crt = card.GetComponent<RectTransform>();
            _unitCardRt = crt;
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(640f, 540f);

            _unitTitle = MakeText(card.transform, "Title", "", 15f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_unitTitle.rectTransform, 22f, 14f, 420f, 26f);
            _unitSub = MakeText(card.transform, "Sub", "", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            WsoTheme.SetRect(_unitSub.rectTransform, 22f, 40f, 590f, 20f);

            var resetBtn = MakeCard(card.transform, "ResetBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(resetBtn.GetComponent<RectTransform>(), 462f, 14f, 86f, 30f);
            var resetTxt = MakeText(resetBtn.transform, "Txt", "AUTO", 12f, WsoTheme.CombatAmber, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(resetTxt.rectTransform);
            AddClick(resetBtn, () =>
            {
                _unitReset?.Invoke();
                RefreshUnitOrder();
                _audio?.PlayClickSoft();
            });

            var closeBtn = MakeCard(card.transform, "CloseBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(closeBtn.GetComponent<RectTransform>(), 556f, 14f, 62f, 30f);
            var closeTxt = MakeText(closeBtn.transform, "Txt", "OK", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(closeTxt.rectTransform);
            AddClick(closeBtn, () =>
            {
                _unitRoot.SetActive(false);
                _audio?.PlayClickSoft();
                MarkDirty?.Invoke();
            });

            var srGo = new GameObject("UnitScroll", typeof(RectTransform), typeof(ScrollRect));
            srGo.transform.SetParent(card.transform, false);
            _unitScrollRt = srGo.GetComponent<RectTransform>();
            WsoTheme.SetRect(_unitScrollRt, 22f, 74f, 596f, 444f);

            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vpGo.transform.SetParent(srGo.transform, false);
            var vpRt = vpGo.GetComponent<RectTransform>();
            Stretch(vpRt);
            vpGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            _unitContentRt = contentGo.GetComponent<RectTransform>();
            _unitContentRt.anchorMin = new Vector2(0f, 1f);
            _unitContentRt.anchorMax = new Vector2(1f, 1f);
            _unitContentRt.pivot = new Vector2(0.5f, 1f);
            _unitContentRt.anchoredPosition = Vector2.zero;
            _unitContentRt.sizeDelta = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(2, 8, 2, 8);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _unitScroll = srGo.GetComponent<ScrollRect>();
            _unitScroll.viewport = vpRt;
            _unitScroll.content = _unitContentRt;
            _unitScroll.horizontal = false;
            _unitScroll.vertical = true;
            _unitScroll.scrollSensitivity = 34f;
            _unitScroll.movementType = ScrollRect.MovementType.Clamped;

            _unitRoot.SetActive(false);
        }

        public void ShowUnitOrder(
            string title,
            string subtitle,
            Func<System.Collections.Generic.List<WsoDoctrineStore.UnitTypeOption>> getItems,
            Action<int, int> move,
            Action reset)
        {
            if (_unitRoot == null) return;
            _unitGetItems = getItems;
            _unitMove = move;
            _unitReset = reset;
            _unitTitle.text = title ?? "";
            _unitSub.text = subtitle ?? "";
            RefreshUnitOrder();
            _unitRoot.transform.SetAsLastSibling();
            _unitRoot.SetActive(true);
            if (_unitScroll != null) _unitScroll.verticalNormalizedPosition = 1f;
            _audio?.PlayClickSoft();
        }

        private void RefreshUnitOrder()
        {
            if (_unitContentRt == null) return;
            for (int i = _unitContentRt.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_unitContentRt.GetChild(i).gameObject);

            bool ru = IsRu != null && IsRu();
            var items = _unitGetItems != null ? _unitGetItems() : null;
            int cnt = Mathf.Max(1, items != null ? items.Count : 1);
            if (_unitCardRt != null)
            {
                float cardH = Mathf.Clamp(98f + cnt * 46f, 210f, 520f);
                _unitCardRt.sizeDelta = new Vector2(640f, cardH);
                if (_unitScrollRt != null)
                    WsoTheme.SetRect(_unitScrollRt, 22f, 74f, 596f, cardH - 92f);
            }
            if (items == null || items.Count == 0)
            {
                var empty = MakeText(_unitContentRt, "Empty", ru ? "Нет типов целей" : "No target types", 13f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
                var le = empty.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 40f;
                return;
            }

            const float RowH = 42f;
            Color acc = GetActiveAccent();
            for (int i = 0; i < items.Count; i++)
            {
                int idx = i;
                var item = items[i];
                var row = MakeCard(_unitContentRt, "URow_" + i, WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
                row.AddComponent<LayoutElement>().preferredHeight = RowH;

                var rank = MakeText(row.transform, "Rank", (i + 1).ToString("00"), 13f, acc, TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(rank.rectTransform, 8f, 0f, 28f, RowH);

                float nameX = 40f;
                bool badgeVisible = !string.IsNullOrEmpty(item.Badge) &&
                    !string.Equals(item.Badge, item.Name, StringComparison.OrdinalIgnoreCase) &&
                    item.Name.IndexOf(item.Badge, StringComparison.OrdinalIgnoreCase) < 0;
                if (badgeVisible)
                {
                    float badgeW = Mathf.Clamp(16f + item.Badge.Length * 8f, 44f, 92f);
                    var badge = MakeCard(row.transform, "Badge",
                        new Color(acc.r, acc.g, acc.b, 0.16f),
                        new Color(acc.r, acc.g, acc.b, 0.55f), out Image badgeBg, out _);
                    badgeBg.raycastTarget = false;
                    WsoTheme.SetRect(badge.GetComponent<RectTransform>(), 40f, 10f, badgeW, 22f);
                    var badgeTxt = MakeText(badge.transform, "T", item.Badge, 11f, acc, TextAlignmentOptions.Center, FontStyles.Bold);
                    Stretch(badgeTxt.rectTransform);
                    nameX = 40f + badgeW + 10f;
                }

                var nm = MakeText(row.transform, "Name", WsoTheme.SanitizeAscii(item.Name).ToUpperInvariant(), 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                nm.textWrappingMode = TextWrappingModes.NoWrap;
                nm.overflowMode = TextOverflowModes.Ellipsis;
                var nmRt = nm.rectTransform;
                nmRt.anchorMin = new Vector2(0f, 0f);
                nmRt.anchorMax = new Vector2(1f, 1f);
                nmRt.pivot = new Vector2(0f, 0.5f);
                nmRt.offsetMin = new Vector2(nameX, 0f);
                nmRt.offsetMax = new Vector2(-98f, 0f);

                bool canUp = i > 0;
                bool canDown = i < items.Count - 1;

                var up = MakeCard(row.transform, "Up", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
                SetTopRight(up.GetComponent<RectTransform>(), 48f, 6f, 34f, 30f);
                var upIc = WsoTheme.CreateImage(up.transform, "Ic", WsoProceduralSprites.IconArrowUp, canUp ? WsoTheme.TextPrimary : WsoTheme.TextMuted);
                upIc.preserveAspect = true;
                upIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                upIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                upIc.rectTransform.sizeDelta = new Vector2(16f, 16f);
                if (canUp) AddClick(up, () => { _unitMove?.Invoke(idx, -1); RefreshUnitOrder(); });

                var down = MakeCard(row.transform, "Down", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
                SetTopRight(down.GetComponent<RectTransform>(), 10f, 6f, 34f, 30f);
                var downIc = WsoTheme.CreateImage(down.transform, "Ic", WsoProceduralSprites.IconArrowDown, canDown ? WsoTheme.TextPrimary : WsoTheme.TextMuted);
                downIc.preserveAspect = true;
                downIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                downIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                downIc.rectTransform.sizeDelta = new Vector2(16f, 16f);
                if (canDown) AddClick(down, () => { _unitMove?.Invoke(idx, 1); RefreshUnitOrder(); });
            }
        }

        // =====================================================================
        // HUD Icon Legend Modal (2 cols x 6 rows, 12 exact sprite swatches)
        // =====================================================================
        private void BuildLegendModal(Transform parent)
        {
            _legendRoot = new GameObject("SALVO_IconLegendModal", typeof(RectTransform), typeof(Image));
            _legendRoot.transform.SetParent(parent, false);
            Stretch(_legendRoot.GetComponent<RectTransform>());
            var scrim = _legendRoot.GetComponent<Image>();
            scrim.sprite = WsoProceduralSprites.Solid;
            scrim.color = WsoTheme.ScrimBackdrop;
            scrim.raycastTarget = true;

            var card = MakeCard(_legendRoot.transform, "Card", WsoTheme.ModalSolid, WsoTheme.Phosphor, out _, out _legendBorder);
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(660f, 514f);

            _legendTitle = MakeText(card.transform, "Title", "", 15f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_legendTitle.rectTransform, 22f, 16f, 380f, 26f);

            var pageBtn = MakeCard(card.transform, "PageToggleBtn", WsoTheme.GunmetalElev, WsoTheme.Phosphor, out _, out _legendPageBtnBd);
            WsoTheme.SetRect(pageBtn.GetComponent<RectTransform>(), 424f, 12f, 214f, 32f);
            _legendPageBtnTxt = MakeText(pageBtn.transform, "Txt", "", 11.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_legendPageBtnTxt.rectTransform);
            AddClick(pageBtn, () =>
            {
                _legendPage = 1 - _legendPage;
                RefreshLegendModal();
                _audio?.PlayClickSoft();
            });

            _legendPage0Root = new GameObject("Page0_Icons", typeof(RectTransform));
            _legendPage0Root.transform.SetParent(card.transform, false);
            Stretch(_legendPage0Root.GetComponent<RectTransform>());

            const float StartX = 22f;
            const float StartY = 56f;
            const float ColW = 302f;
            const float RowH = 58f;
            const float GapX = 12f;
            const float GapY = 8f;

            for (int i = 0; i < 12; i++)
            {
                int col = i / 6;
                int row = i % 6;
                float rx = StartX + col * (ColW + GapX);
                float ry = StartY + row * (RowH + GapY);

                var rowCard = MakeCard(_legendPage0Root.transform, "LegendRow_" + i, WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _legendRowBds[i]);
                WsoTheme.SetRect(rowCard.GetComponent<RectTransform>(), rx, ry, ColW, RowH);

                var icon = WsoTheme.CreateImage(rowCard.transform, "Icon", WsoProceduralSprites.Solid, Color.white);
                icon.preserveAspect = true;
                WsoTheme.SetRect(icon.rectTransform, 14f, (RowH - 24f) * 0.5f, 24f, 24f);
                _legendIcons[i] = icon;

                var ttl = MakeText(rowCard.transform, "Title", "", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                ttl.textWrappingMode = TextWrappingModes.NoWrap;
                ttl.overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(ttl.rectTransform, 50f, 8f, ColW - 60f, 20f);
                _legendTitles[i] = ttl;

                var dsc = MakeText(rowCard.transform, "Desc", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                dsc.textWrappingMode = TextWrappingModes.NoWrap;
                dsc.overflowMode = TextOverflowModes.Ellipsis;
                WsoTheme.SetRect(dsc.rectTransform, 50f, 29f, ColW - 60f, 20f);
                _legendDescs[i] = dsc;
            }

            // Page 1: 8-Slot Target Square Visual Diagram + 8 slot explanations
            _legendPage1Root = new GameObject("Page1_8Slot", typeof(RectTransform));
            _legendPage1Root.transform.SetParent(card.transform, false);
            Stretch(_legendPage1Root.GetComponent<RectTransform>());

            var diagCard = MakeCard(_legendPage1Root.transform, "SquareDiagram", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(diagCard.GetComponent<RectTransform>(), 22f, 56f, 224f, 250f);

            var sqBox = MakeCard(diagCard.transform, "TargetSquare", new Color(0.06f, 0.11f, 0.16f, 0.97f), WsoTheme.WorldBlue, out _, out _);
            WsoTheme.SetRect(sqBox.GetComponent<RectTransform>(), 82f, 95f, 60f, 60f);
            var sqCenter = MakeText(sqBox.transform, "Tgt", "TGT", 11f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(sqCenter.rectTransform);

            // 8 numbered corner/side labels around the preview square
            Vector2[] diagPos =
            {
                new Vector2( 16f,  58f), // 0: TL
                new Vector2( 76f,  34f), // 1: T
                new Vector2(146f,  58f), // 2: TR
                new Vector2(  8f, 114f), // 3: L
                new Vector2(150f, 114f), // 4: R
                new Vector2( 16f, 174f), // 5: BL
                new Vector2( 76f, 198f), // 6: B
                new Vector2(146f, 174f)  // 7: BR
            };
            Color[] slotCols =
            {
                WsoTheme.WorldBlue, WsoTheme.WorldAmber, WsoTheme.WorldAmber, WsoTheme.WorldViolet,
                WsoTheme.WorldBlue, WsoTheme.TextSub, WsoTheme.TextSub, WsoTheme.WorldPhosphor
            };
            for (int si = 0; si < 8; si++)
            {
                var dt = MakeText(diagCard.transform, "DiagTag_" + si, "", 10.5f, slotCols[si], TextAlignmentOptions.Center, FontStyles.Bold);
                WsoTheme.SetRect(dt.rectTransform, diagPos[si].x, diagPos[si].y, 70f, 20f);
                _slotDiagramTags[si] = dt;
            }

            // Right side: 8 compact explanation rows (2 columns x 4 rows)
            for (int si = 0; si < 8; si++)
            {
                int col = si / 4;
                int row = si % 4;
                float rx = 258f + col * 194f;
                float ry = 56f + row * 64f;
                var sc = MakeCard(_legendPage1Root.transform, "SlotExplain_" + si, WsoTheme.GunmetalCard, new Color(slotCols[si].r, slotCols[si].g, slotCols[si].b, 0.35f), out _, out _);
                WsoTheme.SetRect(sc.GetComponent<RectTransform>(), rx, ry, 186f, 58f);

                var st = MakeText(sc.transform, "T", "", 11.5f, slotCols[si], TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                WsoTheme.SetRect(st.rectTransform, 10f, 6f, 166f, 18f);
                _slotLegendTitles[si] = st;

                var sd = MakeText(sc.transform, "D", "", 11f, WsoTheme.TextSub, TextAlignmentOptions.TopLeft, FontStyles.Normal);
                sd.textWrappingMode = TextWrappingModes.Normal;
                WsoTheme.SetRect(sd.rectTransform, 10f, 25f, 166f, 30f);
                _slotLegendDescs[si] = sd;
            }

            _slotCodesNote = MakeText(_legendPage1Root.transform, "HoldCodesNote", "", 11.5f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            _slotCodesNote.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_slotCodesNote.rectTransform, 22f, 316f, 616f, 68f);

            _legendPage1Root.SetActive(false);

            var closeBtn = MakeCard(card.transform, "CloseBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _legendCloseBd);
            WsoTheme.SetRect(closeBtn.GetComponent<RectTransform>(), (660f - 180f) * 0.5f, 454f, 180f, 40f);
            _legendCloseTxt = MakeText(closeBtn.transform, "Txt", "CLOSE", 12.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_legendCloseTxt.rectTransform);
            AddClick(closeBtn, () =>
            {
                _legendRoot.SetActive(false);
                _audio?.PlayClickSoft();
            });

            _legendRoot.SetActive(false);
        }

        public void ShowIconLegend()
        {
            if (_legendRoot == null) return;
            HideTooltip();
            if (_confirmRoot != null) _confirmRoot.SetActive(false);
            if (_subRoot != null) _subRoot.SetActive(false);
            RefreshLegendModal();
            _legendRoot.transform.SetAsLastSibling();
            _legendRoot.SetActive(true);
            _audio?.PlayClickSoft();
        }

        private void RefreshLegendModal()
        {
            bool ru = IsRu != null && IsRu();
            bool plain = WsoTheme.PlainLabels;
            HudAccentPreset ap = GetAccent != null ? GetAccent() : HudAccentPreset.Phosphor;
            Color acc = WsoTheme.GetAccentPrimary(ap);
            if (_legendBorder != null) _legendBorder.color = acc;
            if (_legendCloseBd != null) _legendCloseBd.color = new Color(acc.r, acc.g, acc.b, 0.55f);
            if (_legendPageBtnBd != null) _legendPageBtnBd.color = new Color(acc.r, acc.g, acc.b, 0.70f);

            if (_legendPage0Root != null) _legendPage0Root.SetActive(_legendPage == 0);
            if (_legendPage1Root != null) _legendPage1Root.SetActive(_legendPage == 1);

            if (_legendTitle != null)
            {
                _legendTitle.text = _legendPage == 0
                    ? (ru ? "ЛЕГЕНДА ИКОНОК HUD (1/2)" : "HUD ICON LEGEND (1/2)")
                    : (ru ? "8 МЕТОК ВОКРУГ ЦЕЛИ (2/2)" : "8-SLOT TARGET SQUARE (2/2)");
            }
            if (_legendPageBtnTxt != null)
            {
                _legendPageBtnTxt.text = _legendPage == 0
                    ? (ru ? "8 МЕТОК ЦЕЛИ  >" : "8-SLOT MARKERS  >")
                    : (ru ? "<  ИКОНКИ HUD" : "<  HUD ICONS");
            }
            if (_legendCloseTxt != null)
                _legendCloseTxt.text = ru ? "ЗАКРЫТЬ" : "CLOSE";

            if (_legendPage == 1)
            {
                string[] diag = ru
                    ? new[] { "1. ВИЖУ", "2. ПРИЧИНА", "3. ЗАЛП", "4. РЭБ", "5. ОРУЖИЕ", "6. РЕЖИМ", "7. ДИСТ.", "8. ГОТОВ" }
                    : new[] { "1. SEEN", "2. HOLD", "3. SALVO", "4. EW", "5. WEAPON", "6. MODE", "7. DIST", "8. READY" };
                string[] sTitles = ru
                    ? new[] { "1. ЛВ · СТАТУС", "2. ВЕРХ · ПРИЧИНА", "3. ПВ · ЗАЛП", "4. ЛЕВО · РЭБ", "5. ПРАВО · ОРУЖИЕ", "6. ЛН · РЕЖИМ", "7. НИЗ · ДИСТАНЦИЯ", "8. ПН · ГОТОВНОСТЬ" }
                    : new[] { "1. TL · STATUS", "2. TOP · HOLD / WHY", "3. TR · SALVO", "4. LEFT · EW", "5. RIGHT · WEAPON", "6. BL · MODE", "7. BOTTOM · DIST", "8. BR · READY" };
                string[] sDescs = ru
                    ? (plain
                        ? new[]
                        {
                            "ВИЖУ / ПЕРЕХ / ГОТОВ — видит ли помощник цель",
                            "Почему ждёт: ДАЛЕКО, УГОЛ, СКОРОСТЬ, СКАЛА, ДОКТР.",
                            "Сколько ракет уже летит (пусто, когда нет активных)",
                            "Активная помеха РЭБ (JAM) по этой цели",
                            "Совместимый с целью подвес (ракета / бомба / пушка)",
                            "Особый режим (пусто в рамке носового фокуса)",
                            "Дистанция до цели в км или время подлёта",
                            "ПУСК / % попадания — цель готова к огню"
                        }
                        : new[]
                        {
                            "SEEN / NEXT / RDY — захват и статус WSO",
                            "Гейт: ДАЛЕКО, УГОЛ, СКОРОСТЬ, СКАЛА, КД, ДОКТР., БРОНЯ",
                            "Летящий залп (x2) или приоритет (пусто без активных)",
                            "Активный канал РЭБ (JAM) по этой цели",
                            "Совместимый с целью подвес (AAM, AGM, GUN, CCIP)",
                            "Режим пуска (пусто в рамке носового фокуса)",
                            "Дальность (12.4k) или TTI подлёта ракеты",
                            "Шанс поражения Pk% или готовность к пуску"
                        })
                    : (plain
                        ? new[]
                        {
                            "SEEN / NEXT / RDY — whether WSO tracks this target",
                            "Why holding: FAR, TURN, SPEED, ROCK, DOCT, NO AMMO",
                            "Missiles already inbound (empty when none)",
                            "Active ECM jam link (JAM) on this target",
                            "Compatible store for this target (missile / gun)",
                            "Launch mode (empty in nose-focus bracket)",
                            "Distance in km or missile impact timer",
                            "GO / hit chance — target ready to fire"
                        }
                        : new[]
                        {
                            "SEEN / NEXT / RDY — WSO track & switch state",
                            "Gate: FAR, TURN, SPEED, ROCK, RELD, DOCT, ARMOR",
                            "Inbound salvo count (x2) or priority (empty if none)",
                            "Active ECM jam link (JAM) only",
                            "Compatible store (only weapons able to hit this target)",
                            "Launch mode tag (empty in nose-focus bracket)",
                            "Range (12.4k) or incoming missile TTI",
                            "Ready state (GO) or estimated Pk%"
                        });
                for (int si = 0; si < 8; si++)
                {
                    if (_slotDiagramTags[si] != null) _slotDiagramTags[si].text = diag[si];
                    if (_slotLegendTitles[si] != null) _slotLegendTitles[si].text = sTitles[si];
                    if (_slotLegendDescs[si] != null) _slotLegendDescs[si].text = sDescs[si];
                }
                if (_slotCodesNote != null)
                {
                    _slotCodesNote.text = ru
                        ? "Коды ожидания (слот 2, только для этой цели): ДАЛЕКО · УГОЛ · СКОРОСТЬ · СКАЛА · КД · ЗАЛП · ЛАЗЕР (только при лазерном подвесе) · ДОКТР. · НЕТ БК · БРОНЯ. Слот 5 показывает только оружие, совместимое с целью; слот 4 — JAM только при активной помехе."
                        : "Hold codes (slot 2, per target only): FAR · TURN · SPEED · ROCK · RELD · SALVO · LASER (laser-guided store only) · DOCT · NO AMMO · ARMOR. Slot 5 shows only weapons compatible with this target; slot 4 shows JAM only for an active jam link.";
                }
                return;
            }

            Sprite[] sprites =
            {
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.Firing),
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.ClosingRange),
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.AlignNose),
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.ClimbLoft),
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.HoldSalvo),
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.RtbWinchester),
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.Standby),
                WsoProceduralSprites.GetIntentIcon(WsoIntentIcon.MpPassive),
                WsoProceduralSprites.IconLaser,
                WsoProceduralSprites.IconJamWave,
                WsoProceduralSprites.SpotSeen,
                WsoProceduralSprites.SpotHarmless
            };

            Color[] colors =
            {
                WsoTheme.GetIntentColor(WsoIntentIcon.Firing, ap),
                WsoTheme.GetIntentColor(WsoIntentIcon.ClosingRange, ap),
                WsoTheme.GetIntentColor(WsoIntentIcon.AlignNose, ap),
                WsoTheme.GetIntentColor(WsoIntentIcon.ClimbLoft, ap),
                WsoTheme.GetIntentColor(WsoIntentIcon.HoldSalvo, ap),
                WsoTheme.GetIntentColor(WsoIntentIcon.RtbWinchester, ap),
                WsoTheme.GetIntentColor(WsoIntentIcon.Standby, ap),
                WsoTheme.GetIntentColor(WsoIntentIcon.MpPassive, ap),
                WsoTheme.Phosphor,
                WsoTheme.EwViolet,
                new Color(0.28f, 0.96f, 0.74f, 0.84f),
                new Color(0.68f, 0.74f, 0.78f, 0.70f)
            };

            string[] titles = ru
                ? new[] { "ПУСК", "ДИСТ.", "ДОВЕРНИ", "НАБОР", "ЗАЛП", "БАЗА", "ОЖИД.", "ПАССИВ", "ЛАЗЕР", "РЭБ / 90°", "ВИЖУ", "БЕЗВРЕДНАЯ" }
                : new[] { "FIRE", "RANGE", "ALIGN", "CLIMB", "HOLD", "RTB", "SAFE", "MP", "LASER PD", "ECM / 90°", "SEEN", "HARMLESS" };

            string[] descs = ru
                ? new[]
                {
                    "Идет пуск ракеты / бомбы",
                    "Сближение · IN/FAR/CLS дальность",
                    "Доверни нос / CCIP на цель",
                    "Набор высоты / обход рельефа",
                    "Ждёт залп / лазер / ARMOR",
                    "Пуст / на базу для БП",
                    "Ожидание · враг виден",
                    "MP-клиент (только просмотр)",
                    "Перехват ракет лазером",
                    "РЭБ / AUTO-THR 0% от ИК",
                    "Мод видит врага",
                    "Безвредная цель (без вооружения или игнорируется)"
                }
                : new[]
                {
                    "Missile/bomb launching now",
                    "Closing · IN/FAR/CLS range gate",
                    "Turn nose / CCIP onto target",
                    "Climb / clear terrain arc",
                    "Waiting salvo / laser / ARMOR",
                    "Winchester / rearm at base",
                    "Standby · enemy seen",
                    "Read-only MP client",
                    "Intercepting incoming missiles",
                    "ECM jam / AUTO-THR 0% on IR",
                    "WSO tracks this enemy",
                    "Harmless target (unarmed or ignored low-threat unit)"
                };

            for (int i = 0; i < 12; i++)
            {
                Color c = colors[i];
                if (_legendIcons[i] != null)
                {
                    _legendIcons[i].sprite = sprites[i];
                    _legendIcons[i].color = c;
                }
                if (_legendRowBds[i] != null)
                    _legendRowBds[i].color = new Color(c.r, c.g, c.b, 0.32f);
                if (_legendTitles[i] != null)
                {
                    _legendTitles[i].text = titles[i];
                    _legendTitles[i].color = c;
                }
                if (_legendDescs[i] != null)
                    _legendDescs[i].text = descs[i];
            }
        }

        // =====================================================================
        // Interactive 4-Panel Cutout Spotlight Tutorial
        // =====================================================================
        private void BuildTutorialOverlay(Transform parent)
        {
            _tourRoot = new GameObject("SALVO_TutorialOverlay", typeof(RectTransform));
            _tourRoot.transform.SetParent(parent, false);
            Stretch(_tourRoot.GetComponent<RectTransform>());

            for (int i = 0; i < 4; i++)
            {
                var sc = new GameObject("Scrim_" + i, typeof(RectTransform), typeof(Image));
                sc.transform.SetParent(_tourRoot.transform, false);
                var img = sc.GetComponent<Image>();
                img.sprite = WsoProceduralSprites.Solid;
                img.color = WsoTheme.ScrimBackdrop;
                img.raycastTarget = true;
                _tourScrims[i] = img;
            }

            _tourHighlight = new GameObject("Highlight", typeof(RectTransform), typeof(Image));
            _tourHighlight.transform.SetParent(_tourRoot.transform, false);
            _tourHighlightRt = _tourHighlight.GetComponent<RectTransform>();
            _tourHighlightImg = _tourHighlight.GetComponent<Image>();
            _tourHighlightImg.sprite = WsoProceduralSprites.ChamferBorder6;
            _tourHighlightImg.type = Image.Type.Sliced;
            _tourHighlightImg.color = WsoTheme.Phosphor;
            _tourHighlightImg.raycastTarget = false;

            // Step 0: Welcome & Language Choice card
            _tourWelcomeCard = MakeCard(_tourRoot.transform, "WelcomeCard", WsoTheme.ModalSolid, WsoTheme.Phosphor, out _, out _tourWelcomeBorder);
            var wrt = _tourWelcomeCard.GetComponent<RectTransform>();
            wrt.anchorMin = new Vector2(0.5f, 0.5f);
            wrt.anchorMax = new Vector2(0.5f, 0.5f);
            wrt.pivot = new Vector2(0.5f, 0.5f);
            wrt.sizeDelta = new Vector2(540f, 282f);

            _tourWelcomeTitle = MakeText(_tourWelcomeCard.transform, "Title", "", 17f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            WsoTheme.SetRect(_tourWelcomeTitle.rectTransform, 24f, 16f, 492f, 28f);

            _tourWelcomeAuthor = MakeText(_tourWelcomeCard.transform, "Author", WsoTheme.AuthorTag, WsoTheme.FontMicro, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            WsoTheme.SetRect(_tourWelcomeAuthor.rectTransform, 24f, 44f, 492f, 18f);

            _tourWelcomeBody = MakeText(_tourWelcomeCard.transform, "Body", "", 13f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Normal);
            _tourWelcomeBody.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_tourWelcomeBody.rectTransform, 28f, 70f, 484f, 64f);

            var enBtn = MakeCard(_tourWelcomeCard.transform, "LangEN", WsoTheme.GunmetalCard, WsoTheme.Phosphor, out _tourLangEnBg, out _tourLangEnBd);
            WsoTheme.SetRect(enBtn.GetComponent<RectTransform>(), 70f, 144f, 190f, 44f);
            _tourLangEnTxt = MakeText(enBtn.transform, "Txt", "ENGLISH", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_tourLangEnTxt.rectTransform);
            AddClick(enBtn, () =>
            {
                SetLanguage?.Invoke(Language.English);
                _audio?.PlayClickSoft();
                RefreshTourStep();
                MarkDirty?.Invoke();
            });

            var ruBtn = MakeCard(_tourWelcomeCard.transform, "LangRU", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _tourLangRuBg, out _tourLangRuBd);
            WsoTheme.SetRect(ruBtn.GetComponent<RectTransform>(), 280f, 144f, 190f, 44f);
            _tourLangRuTxt = MakeText(ruBtn.transform, "Txt", "\u0420\u0423\u0421\u0421\u041A\u0418\u0419", 13f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_tourLangRuTxt.rectTransform);
            AddClick(ruBtn, () =>
            {
                SetLanguage?.Invoke(Language.Russian);
                _audio?.PlayClickSoft();
                RefreshTourStep();
                MarkDirty?.Invoke();
            });

            var skip0 = MakeCard(_tourWelcomeCard.transform, "Skip0", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(skip0.GetComponent<RectTransform>(), 70f, 210f, 160f, 42f);
            _tourWelcomeSkipTxt = MakeText(skip0.transform, "Txt", "SKIP", 12f, WsoTheme.TextSub, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_tourWelcomeSkipTxt.rectTransform);
            AddClick(skip0, () => FinishTutorial(true));

            var startBtn = MakeCard(_tourWelcomeCard.transform, "StartBtn", WsoTheme.PhosphorWash, WsoTheme.Phosphor, out _, out _);
            WsoTheme.SetRect(startBtn.GetComponent<RectTransform>(), 246f, 210f, 224f, 42f);
            _tourStartTxt = MakeText(startBtn.transform, "Txt", "START TOUR (6 STEPS)", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_tourStartTxt.rectTransform);
            AddClick(startBtn, () =>
            {
                _tourStep = 1;
                _audio?.PlayToggle(true);
                RefreshTourStep();
            });

            // Steps 1..6: Floating Spotlight Callout Card
            _tourCallout = MakeCard(_tourRoot.transform, "CalloutCard", WsoTheme.ModalSolid, WsoTheme.Phosphor, out _, out _tourCalloutBorder);
            _tourCalloutRt = _tourCallout.GetComponent<RectTransform>();
            _tourCalloutRt.sizeDelta = new Vector2(416f, 194f);

            _tourStepBadge = MakeText(_tourCallout.transform, "Badge", "1 / 6", 12f, WsoTheme.BlueBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tourStepBadge.rectTransform, 18f, 12f, 80f, 20f);

            var skipBtn = MakeCard(_tourCallout.transform, "SkipBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(skipBtn.GetComponent<RectTransform>(), 326f, 10f, 74f, 24f);
            _tourSkipTxt = MakeText(skipBtn.transform, "Txt", "SKIP", 11f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_tourSkipTxt.rectTransform);
            AddClick(skipBtn, () => FinishTutorial(true));

            _tourStepTitle = MakeText(_tourCallout.transform, "Title", "", 15f, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tourStepTitle.rectTransform, 18f, 36f, 380f, 24f);

            _tourStepBody = MakeText(_tourCallout.transform, "Body", "", 12f, WsoTheme.TextSub, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            _tourStepBody.textWrappingMode = TextWrappingModes.Normal;
            WsoTheme.SetRect(_tourStepBody.rectTransform, 18f, 66f, 380f, 76f);

            var backBtn = MakeCard(_tourCallout.transform, "BackBtn", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(backBtn.GetComponent<RectTransform>(), 18f, 146f, 118f, 34f);
            _tourBackTxt = MakeText(backBtn.transform, "Txt", "BACK", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_tourBackTxt.rectTransform);
            AddClick(backBtn, () =>
            {
                if (_tourStep > 0) _tourStep--;
                _audio?.PlayClickSoft();
                RefreshTourStep(true);
            });

            var nextBtn = MakeCard(_tourCallout.transform, "NextBtn", WsoTheme.GunmetalElev, WsoTheme.Phosphor, out _, out _);
            WsoTheme.SetRect(nextBtn.GetComponent<RectTransform>(), 244f, 146f, 154f, 34f);
            _tourNextTxt = MakeText(nextBtn.transform, "Txt", "NEXT", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_tourNextTxt.rectTransform);
            AddClick(nextBtn, () =>
            {
                if (_tourStep >= 6) FinishTutorial(true);
                else
                {
                    _tourStep++;
                    _audio?.PlayClickSoft();
                    RefreshTourStep(true);
                }
            });

            _tourRoot.SetActive(false);
        }

        public void StartTutorial(bool startAtWelcome) => StartTutorialAtStep(startAtWelcome ? 0 : 1);

        public void StartTutorialAtStep(int step)
        {
            if (_tourRoot == null) return;
            HideTooltip();
            if (_confirmRoot != null) _confirmRoot.SetActive(false);
            if (_subRoot != null) _subRoot.SetActive(false);
            if (_legendRoot != null) _legendRoot.SetActive(false);
            _tourStep = Mathf.Clamp(step, 0, 6);
            _tourRoot.transform.SetAsLastSibling();
            _tourRoot.SetActive(true);
            RefreshTourStep(true);
        }

        private void FinishTutorial(bool markDone)
        {
            if (markDone) SetTutorialCompleted?.Invoke(true);
            if (_tourRoot != null) _tourRoot.SetActive(false);
            _tourStep = -1;
            _audio?.PlayClickSoft();
            MarkDirty?.Invoke();
        }

        private void RefreshTourStep(bool silentTab = false)
        {
            bool ru = IsRu != null && IsRu();
            HudAccentPreset ap = GetAccent != null ? GetAccent() : HudAccentPreset.Phosphor;
            Color acc = WsoTheme.GetAccentPrimary(ap);
            Color wash = WsoTheme.GetAccentWash(ap);

            _tourWelcomeBorder.color = acc;
            _tourHighlightImg.color = acc;
            _tourCalloutBorder.color = acc;

            if (_tourStep == 0)
            {
                SetFullScrim();
                _tourHighlight.SetActive(false);
                _tourWelcomeCard.SetActive(true);
                _tourCallout.SetActive(false);

                _tourWelcomeTitle.text = ru ? $"ДОБРО ПОЖАЛОВАТЬ В {WsoTheme.BrandName}" : $"WELCOME TO {WsoTheme.BrandName}";
                if (_tourWelcomeAuthor != null) _tourWelcomeAuthor.text = WsoTheme.AuthorTag;
                _tourWelcomeBody.text = ru
                    ? "Выберите язык интерфейса. Короткий тур за 6 шагов покажет радар, кнопки OSB, разделы и горячие клавиши."
                    : "Choose your interface language. A quick 6-step tour highlights the tactical scope, 20 OSB keys, controls, and hotkeys.";
                _tourStartTxt.text = ru ? "НАЧАТЬ ТУР (6 ШАГОВ)" : "START TOUR (6 STEPS)";
                _tourWelcomeSkipTxt.text = ru ? "ПРОПУСТИТЬ" : "SKIP";

                _tourLangEnBg.color = !ru ? wash : WsoTheme.GunmetalCard;
                _tourLangEnBd.color = !ru ? acc : WsoTheme.FrameMuted;
                _tourLangRuBg.color = ru ? wash : WsoTheme.GunmetalCard;
                _tourLangRuBd.color = ru ? acc : WsoTheme.FrameMuted;
                return;
            }

            _tourWelcomeCard.SetActive(false);
            _tourCallout.SetActive(true);
            _tourStepBadge.text = $"{_tourStep} / 6";
            _tourSkipTxt.text = ru ? "ПРОПУСК" : "SKIP";
            _tourBackTxt.text = ru ? "НАЗАД" : "BACK";
            _tourNextTxt.text = _tourStep == 6 ? (ru ? "ГОТОВО" : "FINISH") : (ru ? "ДАЛЕЕ" : "NEXT");

            // (hx, hy, hw, hh) inside 1220x740 window
            if (_tourStep == 1)
            {
                if (silentTab && SwitchTabSilent != null) SwitchTabSilent(4); else SwitchTab?.Invoke(4);
                PlaceSpotlight(20f, 106f, 690f, 616f, 726f, 180f);
                _tourStepTitle.text = ru ? "ТАКТИЧЕСКИЙ РАДАР И 20 OSB" : "TAC SCOPE & 20 OSB KEYS";
                _tourStepBody.text = ru
                    ? "Живой радар носом вверх (6 / 18 / 36 км). Наведите или кликните любую метку для деталей. Наведите на любую кнопку OSB на рамке для подсказки."
                    : "Live nose-up radar (6 / 18 / 36 km). Hover or click any blip to inspect it. Hover any of the 20 physical OSB bezel keys for instant tooltips.";
            }
            else if (_tourStep == 2)
            {
                if (silentTab && SwitchTabSilent != null) SwitchTabSilent(0); else SwitchTab?.Invoke(0);
                PlaceSpotlight(470f, 334f, 726f, 242f, 470f, 140f);
                _tourStepTitle.text = ru ? "ДАЛЬНОСТЬ АВТО-ОГНЯ" : "AUTO-FIRE RANGE SLIDERS";
                _tourStepBody.text = ru
                    ? "Выберите оружие слева и настройте диапазон MIN..MAX для текущего пресета. Стреляет только внутри окна и физической дальности."
                    : $"Pick any weapon on the left and dial MIN..MAX km for the active preset. {WsoTheme.BrandName} stays inside both the slider and real weapon reach.";
            }
            else if (_tourStep == 3)
            {
                if (silentTab && SwitchTabSilent != null) SwitchTabSilent(1); else SwitchTab?.Invoke(1);
                PlaceSpotlight(20f, 106f, 1180f, 106f, 402f, 224f);
                _tourStepTitle.text = ru ? "ПРЕСЕТЫ ДОКТРИН" : "DOCTRINE PRESETS";
                _tourStepBody.text = ru
                    ? "Переключайте приоритет целей (Воздух, ПВО, Тяжёлые, Эконом, Свой) — быстро клавишей [3] (колесо) или [4]."
                    : "Switch target priority profiles (Air, SEAD, Heavy, Econ, Custom). In flight, hold [3] for the wheel or tap [4] to cycle.";
            }
            else if (_tourStep == 4)
            {
                if (silentTab && SwitchTabSilent != null) SwitchTabSilent(2); else SwitchTab?.Invoke(2);
                PlaceSpotlight(20f, 106f, 588f, 198f, 628f, 112f);
                _tourStepTitle.text = ru ? "АВТО-ЗАЩИТА, ? И НАСТР." : "AUTO-DEFENSE, ? & GEAR";
                _tourStepBody.text = ru
                    ? "Наведите на (?) для подсказки. Нажмите значок шестерёнки на ЛТЦ или Лазере для тонкой настройки темпа сброса и приоритетов."
                    : "Hover (?) for instant help tooltips. Click the gear icon on Flares or Laser PD to tune flare cadence, laser priority, and AAM intercept.";
            }
            else if (_tourStep == 5)
            {
                if (silentTab && SwitchTabSilent != null) SwitchTabSilent(3); else SwitchTab?.Invoke(3);
                PlaceSpotlight(20f, 106f, 584f, 426f, 624f, 190f);
                _tourStepTitle.text = ru ? "СТИЛЬ МЕТОК И ЦВЕТ" : "RETICLES & ACCENT COLOR";
                _tourStepBody.text = ru
                    ? "Настройки: акцент и метки (Скобки, Квадрат, Треугольник, Ромб). Малые тики: бирюзовый ромб — мод видит врага, серый перечёркнутый круг — безвредная цель без вооружения. См. легенду иконок [?]."
                    : "Settings: HUD accent + reticles (Brackets, Ace Box, Triangle, Diamond). World ticks: cyan diamond = WSO sees this enemy, grey slashed circle = harmless / unarmed or ignored low-threat. See the Icon Legend ([?]).";
            }
            else
            {
                SetFullScrim();
                _tourHighlight.SetActive(false);
                WsoTheme.SetRect(_tourCalloutRt, (WinW - 416f) * 0.5f, (WinH - 194f) * 0.5f, 416f, 194f);
                _tourStepTitle.text = ru ? "КЛАВИШИ ПОЛЁТА" : "FLIGHT HOTKEYS";
                _tourStepBody.text = ru
                    ? "[2] Боевой/Сейф   [3] Колесо доктрин   [4] След. пресет\n[5] Зона (Shift+5 сброс)   [6] Консоль   [F1] Конфиг"
                    : "[2] Arm / Safe   [3] Doctrine Wheel   [4] Cycle Preset\n[5] Priority Zone (Shift+5 clear)   [6] MFD   [F1] Config";
            }
        }

        private void SetFullScrim()
        {
            WsoTheme.SetRect(_tourScrims[0].rectTransform, 0f, 0f, WinW, WinH);
            _tourScrims[0].gameObject.SetActive(true);
            for (int i = 1; i < 4; i++) _tourScrims[i].gameObject.SetActive(false);
        }

        private void PlaceSpotlight(float hx, float hy, float hw, float hh, float cx, float cy)
        {
            // 4-panel cutout scrim around [hx, hy, hx+hw, hy+hh]
            _tourScrims[0].gameObject.SetActive(true);
            _tourScrims[1].gameObject.SetActive(true);
            _tourScrims[2].gameObject.SetActive(true);
            _tourScrims[3].gameObject.SetActive(true);
            WsoTheme.SetRect(_tourScrims[0].rectTransform, 0f, 0f, WinW, hy);                                 // Top
            WsoTheme.SetRect(_tourScrims[1].rectTransform, 0f, hy + hh, WinW, Mathf.Max(0f, WinH - hy - hh)); // Bottom
            WsoTheme.SetRect(_tourScrims[2].rectTransform, 0f, hy, hx, hh);                                 // Left
            WsoTheme.SetRect(_tourScrims[3].rectTransform, hx + hw, hy, Mathf.Max(0f, WinW - hx - hw), hh); // Right

            _tourHighlight.SetActive(true);
            WsoTheme.SetRect(_tourHighlightRt, hx - 3f, hy - 3f, hw + 6f, hh + 6f);
            WsoTheme.SetRect(_tourCalloutRt, Mathf.Clamp(cx, 16f, WinW - 432f), Mathf.Clamp(cy, 16f, WinH - 210f), 416f, 194f);
        }

        private Color GetActiveAccent()
        {
            return WsoTheme.GetAccentPrimary(GetAccent != null ? GetAccent() : HudAccentPreset.Phosphor);
        }

        private GameObject MakeCard(Transform parent, string name, Color fill, Color border, out Image bgImg, out Image bdImg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            bgImg = go.GetComponent<Image>();
            bgImg.sprite = WsoProceduralSprites.ChamferFill6;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = fill;
            bgImg.raycastTarget = true;

            bdImg = WsoTheme.CreateImage(go.transform, "Border", WsoProceduralSprites.ChamferBorder6, border, false, Image.Type.Sliced);
            Stretch(bdImg.rectTransform);
            bdImg.raycastTarget = false;
            return go;
        }

        private void AddClick(GameObject go, Action onClick)
        {
            var btn = go.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());
        }

        private TMP_Text MakeText(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align, FontStyles style)
        {
            var t = WsoTheme.CreateText(parent, name, text, size, color, align, _font);
            t.fontStyle = style;
            t.raycastTarget = false;
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void SetTopRight(RectTransform rt, float rightInset, float topInset, float w, float h)
        {
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-rightInset, -topInset);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
