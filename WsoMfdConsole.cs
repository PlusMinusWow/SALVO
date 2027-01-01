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
    /// <summary>
    /// SALVO v4.0 Blueprint MFD Console [6].
    /// Pure runtime Unity uGUI (1920x1080 ref), persistent non-destroying tab roots,
    /// in-place widget updates, strict 3-hue palette, zero missing Unicode glyphs.
    /// </summary>
    public sealed partial class WsoMfdConsole
    {
        private const float WinW = 1220f;
        private const float WinH = 740f;
        private const float HeaderH = 54f;
        private const float TabBarH = 46f;
        private const float PadX = 24f;
        private const float ContentW = 1172f;
        private const float ContentH = 616f;
        private const float ContentTop = 110f;

        // =====================================================================
        // Public Callbacks (wired by WsoNativeUI facade / SalvoPlugin)
        // =====================================================================
        public Action OnCloseEditor;
        public Func<Aircraft> GetAircraft;
        public Func<bool> GetIsMpClient;
        public Func<Doctrine> GetDoctrine;
        public Action<Doctrine> SetDoctrine;
        public Func<string> GetActivePreset;
        public Action<string> SetActivePreset;
        public Func<Language> GetLanguage;
        public Action<Language> SetLanguage;
        public Func<WsoDoctrineStore> GetStore;
        public Func<WsoFireControl> GetFireControl;
        public Func<WsoAdvisor> GetAdvisor;
        public Func<WsoTelemetry> GetTelemetry;
        public Func<bool> GetRecordTelemetry;
        public Action<bool> SetRecordTelemetry;
        public Func<bool> GetForceAllowTelemetry;
        public Action<bool> SetForceAllowTelemetry;
        public Func<WsoAdaptiveLearner> GetLearner;
        public Func<WsoPilotStats> GetPilotStats;
        public Func<bool> GetAdaptiveLearning;
        public Action<bool> SetAdaptiveLearning;
        public Func<bool> GetAutoFlares;
        public Action<bool> SetAutoFlares;
        public Func<bool> GetAutoJammer;
        public Action<bool> SetAutoJammer;
        public Func<bool> GetAutoLaserPd;
        public Action<bool> SetAutoLaserPd;
        public Func<bool> GetAutoJamPod;
        public Action<bool> SetAutoJamPod;
        public Func<WsoEnergyEW> GetEnergyEw;
        public Func<WsoResupply> GetResupply;
        public Func<bool> GetShowNotch;
        public Action<bool> SetShowNotch;
        public Func<bool> GetShowResupply;
        public Action<bool> SetShowResupply;
        public Func<bool> GetShowAaRings;
        public Action<bool> SetShowAaRings;
        public Func<int> GetReserveAam;
        public Action<int> SetReserveAam;
        public Func<int> GetMfdScale;
        public Action<int> SetMfdScale;
        public Func<int> GetAaSalvoBonus;
        public Action<int> SetAaSalvoBonus;
        public Func<float> GetZoneRadius;
        public Action<float> SetZoneRadius;
        public Func<bool> GetAudioEnabled;
        public Action<bool> SetAudioEnabled;
        public Func<float> GetAudioVolume;
        public Action<float> SetAudioVolume;
        public Func<AudioSoundPack> GetAudioSoundPack;
        public Action<AudioSoundPack> SetAudioSoundPack;
        public Func<bool> GetHudEffects;
        public Action<bool> SetHudEffects;
        public Func<bool> GetShowSortieStats;
        public Action<bool> SetShowSortieStats;
        public Func<FlareProfile> GetFlareProfile;
        public Action<FlareProfile> SetFlareProfile;
        public Func<bool> GetAutoThrottleIr;
        public Action<bool> SetAutoThrottleIr;
        public Func<bool> GetHideHud;
        public Action<bool> SetHideHud;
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
        public Func<MarkerReticleStyle> GetReticleStyle;
        public Action<MarkerReticleStyle> SetReticleStyle;
        public Func<HudAccentPreset> GetAccentPreset;
        public Action<HudAccentPreset> SetAccentPreset;
        public Func<bool> GetPlainLabels;
        public Action<bool> SetPlainLabels;
        public Func<bool> GetHudAtTop;
        public Action<bool> SetHudAtTop;
        public Func<bool> GetShowCombatStreak;
        public Action<bool> SetShowCombatStreak;
        public Func<bool> GetShowKillFeed;
        public Action<bool> SetShowKillFeed;
        public Func<bool> GetHideVanillaKillFeed;
        public Action<bool> SetHideVanillaKillFeed;
        public Func<bool> GetTutorialCompleted;
        public Action<bool> SetTutorialCompleted;
        public Func<bool> GetWsoArmed;
        public Action OnToggleWsoArmed;
        public Func<bool> GetMfdExportEnabled;
        public Action<bool> SetMfdExportEnabled;
        public Func<string> GetMfdExportUrl;
        public static bool SuppressAutoTutorial;

        // =====================================================================
        // Internal Types
        // =====================================================================
        private struct WeaponEntry
        {
            public string Key;
            public WeaponInfo Info;
            public string MountDesc;
            public bool OnBoard;
            public int Category; // 1=AGM, 2=BOMB, 3=AAM
        }

        private sealed class WeaponTileView
        {
            public string Key;
            public WeaponInfo Info;
            public bool OnBoard;
            public GameObject Root;
            public Image Bg;
            public Image Border;
            public Image TagBorder;
            public TMP_Text TagTxt;
            public Image CustomDot;
            public Image Led;
            public TMP_Text OnTxt;
            public Image Sil;
            public TMP_Text NameTxt;
            public TMP_Text RangeTxt;
            public RectTransform MiniFillRt;
            public Image MiniFillImg;
        }

        private sealed class ScopeRowView
        {
            public string WeaponKey; // "" = global
            public GameObject Root;
            public Image Bg;
            public Image Border;
            public Image Sil;
            public TMP_Text NameTxt;
            public Image OverrideDot;
        }

        private sealed class PriorityRowView
        {
            public int SlotIndex;
            public TargetCategory Category;
            public GameObject Root;
            public Image Bg;
            public Image Border;
            public Image RankBg;
            public TMP_Text RankTxt;
            public Image CatIcon;
            public TMP_Text TitleTxt;
            public TMP_Text ExampleTxt;
            public Image UpBg;
            public Image DownBg;
            public Image ToggleBg;
            public Image ToggleBorder;
            public TMP_Text ToggleTxt;
            public GameObject SubBtn;
            public PriorityRowDragHandler DragHandler;
        }

        private sealed class SwitchTileView
        {
            public GameObject Root;
            public Image Bg;
            public Image Border;
            public Image TopBar;
            public Image Icon;
            public Image Led;
            public TMP_Text TitleTxt;
            public TMP_Text SubTxt;
            public TMP_Text StateTxt;
            public GameObject HostBadge;
            public TMP_Text HostBadgeTxt;
            public GameObject GearBtn;
            public bool LastVal;
        }

        private sealed class LearningRowView
        {
            public GameObject Root;
            public TMP_Text WeaponTxt;
            public TMP_Text SubTxt;
            public Image ThreatBorder;
            public TMP_Text ThreatTxt;
            public Image[] Pips;
            public TMP_Text SalvoTxt;
            public TMP_Text ArcTxt;
            public RectTransform WrFillRt;
            public Image WrFillImg;
            public TMP_Text WrTxt;
        }

        private struct LearningDisplayItem
        {
            public bool Grouped;
            public string Weapon;
            public string Category;
            public int AaBucket;
            public int Salvo;
            public float ConeDeg;
            public float RangeScale;
            public int Kills;
            public int Fails;
            public float WinRate01;
            public int RuleCount;
        }

        private sealed class PriorityRowDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            public int SlotIndex;
            public RectTransform RowContainer;
            public float RowPitch;
            public int RowCount;
            public Action<int, bool> OnDragState;
            public Action<int, int> OnReorder;

            private int _targetSlot;
            private bool _dragging;

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (eventData == null || eventData.pointerDrag == null) return;
                _dragging = true;
                _targetSlot = SlotIndex;
                OnDragState?.Invoke(SlotIndex, true);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (!_dragging || RowContainer == null || RowPitch <= 1f) return;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    RowContainer, eventData.position, eventData.pressEventCamera, out Vector2 local))
                {
                    float fromTop = -local.y;
                    int idx = Mathf.Clamp(Mathf.FloorToInt(fromTop / RowPitch), 0, Mathf.Max(0, RowCount - 1));
                    _targetSlot = idx;
                }
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                if (!_dragging) return;
                _dragging = false;
                OnDragState?.Invoke(SlotIndex, false);
                if (_targetSlot != SlotIndex)
                    OnReorder?.Invoke(SlotIndex, _targetSlot);
            }

            private void OnDisable()
            {
                _dragging = false;
            }
        }

        // =====================================================================
        // State & Cached References
        // =====================================================================
        private TMP_FontAsset _font;
        private WsoCombatAudio _audio;
        private bool _built;
        private bool _visible;
        private bool _dirty = true;
        // Default landing tab is Tab 4 (Tactical Scope); any explicit SetActiveTab(0..3)
        // before the first SetVisible is preserved because it overwrites this field.
        private int _activeTab = 4;
        private int _wpnFilter;
        private string _selectedWeaponKey = "";
        private string _doctrineWeaponKey = "";
        private bool _groupLearning = true;
        private string _lastWeaponSig = "";
        private int _lastFilterSig = -1;
        private string _lastScopeSig = "";
        private bool _lastPresetSigRu;
        private bool _lastPresetSigPlain;
        private string _lastPresetSigActive = "";
        private readonly List<string> _lastPresetSigList = new List<string>(8);
        private bool _suppressSlider;

        // Animation state (zero CPU when idle)
        private bool _bootAnimating;
        private float _bootTimer;
        private Vector2 _lastViewportSize;
        private float _nextDeckRefresh;
        private int _lastLearningSignature = int.MinValue;
        private bool _eqStaticApplied;
        private Color _eqStaticAccent;
        private bool _rangeSavePending;
        private float _lastSliderTouch;
        private HudAccentPreset _lastAppliedAccent = (HudAccentPreset)(-1);
        private bool _railAnimating;
        private float _railTimer;
        private float _railStartX;
        private float _railTargetX;
        private float _glitchTimer;
        private RectTransform _glitchBarARt;
        private Image _glitchBarAImg;
        private RectTransform _glitchBarBRt;
        private Image _glitchBarBImg;
        private Image _scanlineImg;
        private readonly RectTransform[] _hdrSigBars = new RectTransform[4];
        private readonly Image[] _hdrSigImgs = new Image[4];
        private ScrollRect _heroDescScroll;

        // Hold-to-repeat for steppers: one step on press, then repeat while the button is held.
        // Used as the sole invoker for +/- buttons (no onClick wiring, so no double step).
        private sealed class MfdHoldRepeat : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public Action Step;
            public float InitialDelay = 0.45f;
            public float RepeatInterval = 0.09f;
            private bool _held;
            private float _nextRepeat;

            public void OnPointerDown(PointerEventData eventData)
            {
                if (!CanStep()) return;
                _held = true;
                _nextRepeat = Time.unscaledTime + InitialDelay;
                Step?.Invoke();
            }

            public void OnPointerUp(PointerEventData eventData) { _held = false; }
            public void OnPointerExit(PointerEventData eventData) { _held = false; }
            private void OnDisable() { _held = false; }

            private bool CanStep()
            {
                var btn = GetComponent<Button>();
                return btn == null || btn.interactable;
            }

            private void Update()
            {
                if (!_held) return;
                if (Time.unscaledTime < _nextRepeat) return;
                if (!CanStep()) { _held = false; return; }
                _nextRepeat = Time.unscaledTime + RepeatInterval;
                Step?.Invoke();
            }
        }

        private sealed class MfdInputAbsorber : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IScrollHandler
        {
            public void OnPointerDown(PointerEventData eventData) { }
            public void OnPointerUp(PointerEventData eventData) { }
            public void OnPointerClick(PointerEventData eventData) { }
            public void OnScroll(PointerEventData eventData) { }
        }

        private sealed class MfdWindowDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IPointerClickHandler
        {
            public RectTransform WindowRt;
            public Vector2 BoundsSize;
            public Action<Vector2> OnDragged;
            public Action OnResetPos;
            private Vector2 _offset;
            private bool _dragging;

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (WindowRt == null || eventData == null) return;
                if (!(WindowRt.parent is RectTransform prt)) return;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(prt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                {
                    _offset = WindowRt.anchoredPosition - local;
                    _dragging = true;
                }
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (!_dragging || WindowRt == null || eventData == null) return;
                if (!(WindowRt.parent is RectTransform prt)) return;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(prt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                {
                    Vector2 target = local + _offset;
                    Rect pr = prt.rect;
                    Rect wr = WindowRt.rect;
                    float bw = BoundsSize.x > 1f ? BoundsSize.x : wr.width;
                    float bh = BoundsSize.y > 1f ? BoundsSize.y : wr.height;
                    float effW = bw * Mathf.Abs(WindowRt.localScale.x);
                    float effH = bh * Mathf.Abs(WindowRt.localScale.y);
                    float maxX = Mathf.Max(0f, (pr.width - effW) * 0.5f - 4f);
                    float maxY = Mathf.Max(0f, (pr.height - effH) * 0.5f - 4f);
                    target.x = Mathf.Clamp(target.x, -maxX, maxX);
                    target.y = Mathf.Clamp(target.y, -maxY, maxY);
                    WindowRt.anchoredPosition = target;
                    OnDragged?.Invoke(target);
                }
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData != null && eventData.clickCount == 2)
                    OnResetPos?.Invoke();
            }

            private void OnDisable()
            {
                _dragging = false;
            }
        }

        private bool _windowUserDragged;
        private Vector2 _windowDraggedPos;
        private float _currentFitScale = 1f;

        // Frame & Header
        private GameObject _backdrop;
        private RectTransform _windowRt;
        private CanvasGroup _windowCg;
        private RectTransform _shutterRt;
        private Image _shutterImg;
        private readonly RectTransform[] _outerBrkRts = new RectTransform[4];
        private RectTransform _heroRadarSweepRt;
        private Image _heroRadarSweepImg;
        private TMP_Text _brandTitleTxt;
        private TMP_Text _breadcrumbTxt;
        private GameObject _topMenuRoot;
        private bool _topMenuOpen;
        private TMP_Text _tmTitle;
        private Image _tmAudioBg, _tmAudioBd, _tmFxBg, _tmFxBd, _tmStatsBg, _tmStatsBd, _tmTelBg, _tmTelBd, _tmHideBg, _tmHideBd;
        private TMP_Text _tmAudioTxt, _tmVolTxt, _tmFxTxt, _tmStatsTxt, _tmTelTxt, _tmHideTxt;
        private Image _tmAccentImg;
        private readonly Image[] _tmPackBg = new Image[3];
        private readonly Image[] _tmPackBd = new Image[3];
        private readonly TMP_Text[] _tmPackTxt = new TMP_Text[3];

        // Tab Bar
        private readonly Image[] _tabBgs = new Image[4];
        private readonly TMP_Text[] _tabTxts = new TMP_Text[4];
        private RectTransform _tabRailRt;
        private readonly GameObject[] _tabRoots = new GameObject[5];
        private Image _tabRailImg;
        private Image _hdrAccentImg;
        private TMP_Text _hdrStatusTxt;
        private WsoMfdOverlays _overlays;

        // Tab 3 (SETTINGS) UI refs
        private GameObject _sAccentCard, _sRetCard, _sLangCard;
        private TMP_Text _sAccentHdr, _sReticleHdr, _sLangHdr, _sDangerHdr, _sHintHdr, _sHintBody;
        private TMP_Text _sLangEnTxt, _sLangRuTxt, _sTourBtnTxt, _sLegendBtnTxt;
        private Image _sLegendBtnIcon;
        private Image _sLangEnBg, _sLangEnBd, _sLangRuBg, _sLangRuBd;
        private TMP_Text _sResetLearnTxt, _sResetStatsTxt;
        private readonly Image[] _sAccentBg = new Image[5];
        private readonly Image[] _sAccentBd = new Image[5];
        private readonly TMP_Text[] _sAccentTxt = new TMP_Text[5];
        private readonly Image[] _sRetBg = new Image[4];
        private readonly Image[] _sRetBd = new Image[4];
        private readonly Image[] _sRetPreview = new Image[4];
        private readonly TMP_Text[] _sRetTxt = new TMP_Text[4];
        private float _tabWidth;

        // Tab 3 — MFD interface scale (80-120%) + learned-rules save stamp
        private TMP_Text _sUiHdr, _sUiScaleLbl, _sUiScaleVal, _sUiStampTxt;
        // Tab 2 — learning matrix target-category filter (0 all, 1 air, 2 ground)
        private TMP_Text _learnCatFilterTxt;
        private int _learnCatFilter;

        // Tab 0 — Ordnance
        private RectTransform _presetBarRt;
        // "НОВЫЕ" filter strip codes: index in the strip -> store code (0 all, 4 NOW, 1 AGM, 2 BOMB, 3 AAM).
        private static readonly int[] OrdnanceChipCodes = { 0, 4, 1, 2, 3 };
        private readonly TMP_Text[] _filterTxts = new TMP_Text[5];
        private readonly Image[] _filterBgs = new Image[5];
        private readonly Image[] _filterBorders = new Image[5];
        private RectTransform _rackContentRt;
        private TMP_Text _rackEmptyTxt;
        private readonly List<WeaponTileView> _tileViews = new List<WeaponTileView>(36);
        private WeaponEntry _selWeapon;
        private bool _hasSelWeapon;
        private GameObject _heroStage;
        private GameObject _rulerStage;
        private GameObject _instStage;

        // Tab 0 — Hero refs
        private Image _heroSil;
        private TMP_Text _heroTitleTxt;
        private TMP_Text _heroRoleTxt;
        private TMP_Text _heroSpecsTxt;
        private TMP_Text _heroDescTxt;
        private Image _heroAutoBg;
        private Image _heroAutoBorder;
        private Image _heroAutoLed;
        private TMP_Text _heroAutoTxt;

        // Tab 0 — Ruler refs
        private TMP_Text _rulerTitleTxt;
        private TMP_Text _rulerBadgeTxt;
        private Image _rulerBadgeBorder;
        private TMP_Text _rulerYouTxt;
        private RectTransform _diagTrackRt;
        private RectTransform _diagHazardRt;
        private TMP_Text _diagHazardTxt;
        private RectTransform _diagActiveRt;
        private Image _diagActiveImg;
        private TMP_Text _diagActiveTxt;
        private TMP_Text _diagMaxLabelTxt;
        private TMP_Text _diagTick0;
        private TMP_Text _diagTickMid;
        private TMP_Text _diagTickMax;
        private TMP_Text _minLblTxt;
        private TMP_Text _maxLblTxt;
        private Slider _minSlider;
        private Slider _maxSlider;
        private Image _minFillImg;
        private Image _maxFillImg;
        private TMP_Text _minValTxt;
        private TMP_Text _maxValTxt;
        private readonly TMP_Text[] _rangePresetTxts = new TMP_Text[4];
        private readonly Image[] _rangePresetBorders = new Image[4];

        // Tab 0 — Instruments refs
        private Transform _instSalvoCard;
        private TMP_Text _instSalvoHdr;
        private GameObject _instSalvoResetBtn;
        private TMP_Text _instSalvoResetTxt;
        private readonly Image[] _instSalvoPips = new Image[8];
        private TMP_Text _instSalvoMinLbl;
        private TMP_Text _instSalvoMinVal;
        private TMP_Text _instSalvoMinHint;
        private TMP_Text _instSalvoMaxLbl;
        private TMP_Text _instSalvoMaxVal;
        private TMP_Text _instSalvoMaxHint;
        private GameObject _instSalvoMinDecBtn, _instSalvoMinIncBtn, _instSalvoMaxDecBtn, _instSalvoMaxIncBtn;
        private Image _instSalvoMinDecIc, _instSalvoMinIncIc, _instSalvoMaxDecIc, _instSalvoMaxIncIc;
        private TMP_Text _instArcHdr;
        private Image _instArcWedge;
        private TMP_Text _instArcVal;
        private TMP_Text _instArcSub;
        private TMP_Text _instRecHdr;
        private GameObject _instRecRingGroup;
        private Image _instRecRingFill;
        private TMP_Text _instRecPct;
        private TMP_Text _instRecSub;
        private TMP_Text _instRecEmptyTxt;
        private TMP_Text _instOrderStatusTxt;
        private TMP_Text _instOrderBtnTxt;

        // Tab 1 — Doctrine
        private readonly Image[] _missionCardBgs = new Image[5];
        private readonly Image[] _missionCardBorders = new Image[5];
        private readonly Image[] _missionTopBars = new Image[5];
        private readonly Image[] _missionIcons = new Image[5];
        private readonly TMP_Text[] _missionTitles = new TMP_Text[5];
        private readonly TMP_Text[] _missionSubs = new TMP_Text[5];
        private TMP_Text _scopeHdrTxt;
        private RectTransform _scopeContentRt;
        private readonly List<ScopeRowView> _scopeRows = new List<ScopeRowView>(36);
        private TMP_Text _orderHdrTxt;
        private GameObject _orderResetBtn;
        private TMP_Text _orderResetTxt;
        private GameObject _presetResetBtn;
        private TMP_Text _presetResetTxt;
        private RectTransform _priorityRowsRt;
        private readonly PriorityRowView[] _priorityRows = new PriorityRowView[8];

        // Tab 2 — Defense & AI
        private TMP_Text _swColLeftHdr;
        private TMP_Text _swColRightHdr;
        private readonly SwitchTileView[] _switchTiles = new SwitchTileView[9];
        private readonly TMP_Text[] _stepperLbls = new TMP_Text[3];
        private readonly TMP_Text[] _stepperVals = new TMP_Text[3];
        private readonly GameObject[] _stepperCards = new GameObject[3];
        private TMP_Text _learnHdrTxt;
        private TMP_Text _learnModeTxt;
        private Image _learnModeBorder;
        private TMP_Text _learnResetTxt;
        private GameObject _learnModeBtnGo;
        private GameObject _learnMatrixBody;
        private GameObject _pilotStatsBody;
        private bool _showPilotStatsTab;
        private TMP_Text _statsTabToggleTxt;
        private Image _statsTabToggleBorder;
        private readonly TMP_Text[] _kpiVals = new TMP_Text[3];
        private readonly TMP_Text[] _kpiLbls = new TMP_Text[3];
        private readonly TMP_Text[] _wStatRows = new TMP_Text[4];
        private readonly GameObject[] _wStatRowGos = new GameObject[4];
        private TMP_Text _wStatEmptyTxt;
        private TMP_Text _nemesisTxt;
        private readonly TMP_Text[] _coachTips = new TMP_Text[2];
        private readonly TMP_Text[] _learnColHdrs = new TMP_Text[5];
        private TMP_Text _learnEmptyTxt;
        private TMP_Text _learnHintTxt;
        private RectTransform _learnContentRt;
        private ScrollRect _learnScroll;
        private readonly List<LearningRowView> _learnRowPool = new List<LearningRowView>();
        private readonly List<LearningDisplayItem> _learnDisplayItems = new List<LearningDisplayItem>(64);
        private GameObject _hangarRightRoot;
        private TMP_Text _readyHdrTxt;
        private readonly TMP_Text[] _readyLabels = new TMP_Text[4];
        private readonly TMP_Text[] _readyValues = new TMP_Text[4];
        private readonly TMP_Text[] _readySubs = new TMP_Text[4];
        private readonly Image[] _readyDots = new Image[4];
        private readonly Image[] _readyBg = new Image[4];
        private readonly Image[] _readyBorders = new Image[4];
        private TMP_Text _presetHdrTxt;
        private TMP_Text _presetLineTxt;
        private TMP_Text _presetBadgeTxt;
        private Image _presetBadgeBd;
        private TMP_Text _presetHintTxt;
        private readonly TMP_Text[] _presetStatVals = new TMP_Text[4];
        private readonly TMP_Text[] _presetStatLbls = new TMP_Text[4];
        private GameObject _flightRightRoot;
        private TMP_Text _feedHdrTxt;
        private TMP_Text _feedEmptyTxt;
        private readonly TMP_Text[] _feedLines = new TMP_Text[6];
        private TMP_Text _snapHdrTxt;
        private readonly TMP_Text[] _snapVals = new TMP_Text[6];
        private readonly TMP_Text[] _snapLbls = new TMP_Text[6];
        private TMP_Text _snapApplyTxt;

        // Cached live weapon list
        private List<WeaponEntry> _allWeapons = new List<WeaponEntry>(36);
        private List<WeaponEntry> _filteredWeapons = new List<WeaponEntry>(36);

        // Reusable lists to avoid per-refresh allocs
        private static readonly Doctrine[] AllDoctrines =
        {
            Doctrine.AirFirst,
            Doctrine.SEADFirst,
            Doctrine.HeavyFirst,
            Doctrine.Economy,
            Doctrine.Custom
        };

        // Native weapon icons ship as dark opaque plates; cache one transparent white
        // silhouette per source sprite so previews read as pure neon (built once, zero per-frame work).
        private static readonly Dictionary<Sprite, Sprite> CleanWeaponSprites = new Dictionary<Sprite, Sprite>(64);
        internal static int CleanWeaponSpriteCount => CleanWeaponSprites.Count;

        // =====================================================================
        // Public API
        // =====================================================================
        public void Build(Transform canvasRoot, TMP_FontAsset font, WsoCombatAudio audio)
        {
            if (_built || canvasRoot == null) return;
            WsoProceduralSprites.EnsureLoaded();
            _font = font != null ? font : WsoTheme.FindNativeFont();
            _audio = audio;

            _backdrop = new GameObject("SALVO_MFD_Backdrop", typeof(RectTransform), typeof(Image));
            _backdrop.transform.SetParent(canvasRoot, false);
            var bdRt = _backdrop.GetComponent<RectTransform>();
            StretchFill(bdRt, 0f, 0f, 0f, 0f);
            var bdImg = _backdrop.GetComponent<Image>();
            bdImg.sprite = WsoProceduralSprites.Solid;
            bdImg.color = WsoTheme.ScrimBackdrop;
            bdImg.raycastTarget = true;
            _backdrop.AddComponent<MfdInputAbsorber>();

            // Inner rectangular glass panel (1220 x 740, flush with the hollow titanium bezel cutout)
            var winGo = new GameObject("SALVO_MFD_Window", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            winGo.transform.SetParent(_backdrop.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.anchorMin = new Vector2(0.5f, 0.5f);
            _windowRt.anchorMax = new Vector2(0.5f, 0.5f);
            _windowRt.pivot = new Vector2(0.5f, 0.5f);
            _windowRt.anchoredPosition = Vector2.zero;
            _windowRt.sizeDelta = new Vector2(WinW, WinH);
            var winImg = winGo.GetComponent<Image>();
            winImg.sprite = WsoProceduralSprites.Solid;
            winImg.type = Image.Type.Simple;
            winImg.color = WsoTheme.CarbonGlass;
            winImg.raycastTarget = true;
            winGo.AddComponent<MfdInputAbsorber>();
            _windowCg = winGo.GetComponent<CanvasGroup>();

            // Physical smoked cockpit glass layers (tiled micro-grid, frosted optical grain,
            // smooth recessed vignette, 1px top highlight; all raycastTarget=false).
            var microGridImg = WsoTheme.CreateImage(winGo.transform, "MicroGrid", WsoProceduralSprites.TacticalMicroGrid,
                new Color(WsoTheme.TextSub.r, WsoTheme.TextSub.g, WsoTheme.TextSub.b, 0.08f), false, Image.Type.Tiled);
            microGridImg.pixelsPerUnitMultiplier = 1f;
            StretchFill(microGridImg.rectTransform, 1f, 1f, -1f, -1f);

            var frostImg = WsoTheme.CreateImage(winGo.transform, "FrostedGlass", WsoProceduralSprites.FrostedGlassTile,
                new Color(0.85f, 0.92f, 0.95f, 0.06f), false, Image.Type.Tiled);
            frostImg.pixelsPerUnitMultiplier = 1f;
            StretchFill(frostImg.rectTransform, 1f, 1f, -1f, -1f);

            var glassVigImg = WsoTheme.CreateImage(winGo.transform, "GlassVignette", WsoProceduralSprites.DisplayGlassVignette,
                new Color(1f, 1f, 1f, 0.62f), false, Image.Type.Simple);
            StretchFill(glassVigImg.rectTransform, 1f, 1f, -1f, -1f);

            // Ultra-subtle accent-tinted tactical finish behind content (zero harsh white stripes)
            _scanlineImg = WsoTheme.CreateImage(winGo.transform, "Scanlines", WsoProceduralSprites.ScanlineTile,
                new Color(WsoTheme.Phosphor.r, WsoTheme.Phosphor.g, WsoTheme.Phosphor.b, 0.10f), false, Image.Type.Tiled);
            StretchFill(_scanlineImg.rectTransform, 1f, 1f, -1f, -1f);

            // Crisp 1px rectangular inner edge matching the hollow titanium bezel cutout
            Color innerEdgeCol = new Color(WsoTheme.FrameMuted.r, WsoTheme.FrameMuted.g, WsoTheme.FrameMuted.b, 0.22f);
            AddEdgeStrip(winGo.transform, "WinEdgeT", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), Vector2.zero, innerEdgeCol);
            AddEdgeStrip(winGo.transform, "WinEdgeB", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), innerEdgeCol);
            AddEdgeStrip(winGo.transform, "WinEdgeL", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1f, 0f), innerEdgeCol);
            AddEdgeStrip(winGo.transform, "WinEdgeR", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero, innerEdgeCol);

            // Physical brushed-graphite cockpit bezel + 20 tactile OSB buttons
            BuildPhysicalBezel(winGo.transform);

            // Header, TabBar, Persistent Tab Roots
            BuildHeader(winGo.transform);
            BuildTabBar(winGo.transform);
            BuildTabRoots(winGo.transform);
            BuildTopMenu(winGo.transform);

            // Brief subtle signal-interference pulse bars triggered on tab/weapon switch (HUD FX gated)
            var gAGo = new GameObject("GlitchBarA", typeof(RectTransform), typeof(Image));
            gAGo.transform.SetParent(winGo.transform, false);
            _glitchBarARt = gAGo.GetComponent<RectTransform>();
            _glitchBarARt.anchorMin = new Vector2(0f, 1f);
            _glitchBarARt.anchorMax = new Vector2(1f, 1f);
            _glitchBarARt.pivot = new Vector2(0.5f, 0.5f);
            _glitchBarARt.sizeDelta = new Vector2(-12f, 2f);
            _glitchBarAImg = gAGo.GetComponent<Image>();
            _glitchBarAImg.sprite = WsoProceduralSprites.Solid;
            _glitchBarAImg.raycastTarget = false;
            gAGo.SetActive(false);

            var gBGo = new GameObject("GlitchBarB", typeof(RectTransform), typeof(Image));
            gBGo.transform.SetParent(winGo.transform, false);
            _glitchBarBRt = gBGo.GetComponent<RectTransform>();
            _glitchBarBRt.anchorMin = new Vector2(0f, 1f);
            _glitchBarBRt.anchorMax = new Vector2(1f, 1f);
            _glitchBarBRt.pivot = new Vector2(0.5f, 0.5f);
            _glitchBarBRt.sizeDelta = new Vector2(-12f, 1f);
            _glitchBarBImg = gBGo.GetComponent<Image>();
            _glitchBarBImg.sprite = WsoProceduralSprites.Solid;
            _glitchBarBImg.raycastTarget = false;
            gBGo.SetActive(false);

            // Boot shutter wipe overlay (sweeps top-to-bottom on open)
            var shutterGo = new GameObject("BootShutter", typeof(RectTransform), typeof(Image));
            shutterGo.transform.SetParent(winGo.transform, false);
            _shutterRt = shutterGo.GetComponent<RectTransform>();
            _shutterRt.anchorMin = new Vector2(0f, 1f);
            _shutterRt.anchorMax = new Vector2(1f, 1f);
            _shutterRt.pivot = new Vector2(0.5f, 0.5f);
            _shutterRt.anchoredPosition = new Vector2(0f, 0f);
            _shutterRt.sizeDelta = new Vector2(-12f, 4f);
            _shutterImg = shutterGo.GetComponent<Image>();
            _shutterImg.sprite = WsoProceduralSprites.Solid;
            _shutterImg.color = WsoTheme.Phosphor;
            _shutterImg.raycastTarget = false;
            shutterGo.SetActive(false);

            _overlays = new WsoMfdOverlays
            {
                IsRu = IsRu,
                IsMpClient = GetIsMpClient,
                SetLanguage = v => { SetLanguage?.Invoke(v); _dirty = true; },
                GetAccent = () => GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor,
                GetFlareProfile = () => GetFlareProfile != null ? GetFlareProfile() : FlareProfile.Balanced,
                SetFlareProfile = v => { SetFlareProfile?.Invoke(v); _dirty = true; },
                GetAutoThrottleIr = () => GetAutoThrottleIr == null || GetAutoThrottleIr(),
                SetAutoThrottleIr = v => { SetAutoThrottleIr?.Invoke(v); _dirty = true; },
                GetLaserPriority = () => GetLaserPriority != null ? GetLaserPriority() : LaserPriorityMode.SelfFirst,
                SetLaserPriority = v => { SetLaserPriority?.Invoke(v); _dirty = true; },
                GetAamIntercept = () => GetAamIntercept != null ? GetAamIntercept() : AamInterceptMode.Auto,
                SetAamIntercept = v => { SetAamIntercept?.Invoke(v); _dirty = true; },
                GetEcmWindowProfile = () => GetEcmWindowProfile != null ? GetEcmWindowProfile() : EcmWindowProfile.Balanced,
                SetEcmWindowProfile = v => { SetEcmWindowProfile?.Invoke(v); _dirty = true; },
                GetLaserOffensiveBurn = () => GetLaserOffensiveBurn == null || GetLaserOffensiveBurn(),
                SetLaserOffensiveBurn = v => { SetLaserOffensiveBurn?.Invoke(v); _dirty = true; },
                GetJamPodScope = () => GetJamPodScope != null ? GetJamPodScope() : JamPodScope.AllRadars,
                SetJamPodScope = v => { SetJamPodScope?.Invoke(v); _dirty = true; },
                GetAaRingsMode = () => GetAaRingsMode != null ? GetAaRingsMode() : AaRingsMode.AllWithHeat,
                SetAaRingsMode = v => { SetAaRingsMode?.Invoke(v); _dirty = true; },
                GetNotchDisplayMode = () => GetNotchDisplayMode != null ? GetNotchDisplayMode() : NotchDisplayMode.ArrowAndBanner,
                SetNotchDisplayMode = v => { SetNotchDisplayMode?.Invoke(v); _dirty = true; },
                GetSelfLearnApplyMode = () => GetSelfLearnApplyMode != null ? GetSelfLearnApplyMode() : SelfLearnApplyMode.All,
                SetSelfLearnApplyMode = v => { SetSelfLearnApplyMode?.Invoke(v); _dirty = true; },
                GetForceAllowTelemetry = () => GetForceAllowTelemetry != null && GetForceAllowTelemetry(),
                SetForceAllowTelemetry = v => { SetForceAllowTelemetry?.Invoke(v); _dirty = true; },
                GetTelemetry = () => GetTelemetry != null ? GetTelemetry() : null,
                SetTutorialCompleted = v => SetTutorialCompleted?.Invoke(v),
                SwitchTab = SetActiveTab,
                SwitchTabSilent = tab => SetActiveTab(tab, false),
                MarkDirty = () => _dirty = true
            };
            _overlays.Build(_windowRt, _font, _audio);
            AttachHelpBadgesTab0();
            AttachHelpBadgesTab1();
            AttachHelpBadgesTab2();
            AttachHelpBadgesTab3();
            AttachHelpBadgesTab4AndBezel();

            _built = true;
            _backdrop.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (!_built) return;
            bool wasVisible = _visible;
            _visible = visible;
            _backdrop.SetActive(visible);
            if (!visible && _rangeSavePending)
            {
                // Flush the debounced range-slider save before the console stops ticking.
                _rangeSavePending = false;
                GetStore?.Invoke()?.Save();
            }

            if (visible)
            {
                if (!wasVisible && !_landedOnRadarOnce)
                {
                    _landedOnRadarOnce = true;
                    _activeTab = 4; // Open onto the live Tactical Scope (TAC)
                    ApplyTabVisibility();
                }
                _dirty = true;
                RefreshAll();
                if (!wasVisible)
                {
                    bool fx = GetHudEffects == null || GetHudEffects();
                    _currentFitScale = ComputeFitScale();
                    if (fx)
                    {
                        _bootAnimating = true;
                        _bootTimer = 0f;
                        _windowRt.localScale = new Vector3(0.98f * _currentFitScale, 0.90f * _currentFitScale, 1f);
                        _windowCg.alpha = 0f;
                        _shutterImg.gameObject.SetActive(true);
                        _shutterRt.anchoredPosition = new Vector2(0f, -2f);
                        _shutterImg.color = new Color(WsoTheme.Phosphor.r, WsoTheme.Phosphor.g, WsoTheme.Phosphor.b, 0.95f);
                        ApplyOuterBracketSpread(20f);
                    }
                    else
                    {
                        _bootAnimating = false;
                        _windowRt.localScale = Vector3.one * _currentFitScale;
                        _windowCg.alpha = 1f;
                        _shutterImg.gameObject.SetActive(false);
                        ApplyOuterBracketSpread(0f);
                    }
                    if (!SuppressAutoTutorial && GetTutorialCompleted != null && !GetTutorialCompleted())
                    {
                        _overlays?.StartTutorial(true);
                    }
                }
            }
            else
            {
                _overlays?.HideAll();
                _topMenuOpen = false;
                if (_topMenuRoot != null) _topMenuRoot.SetActive(false);
                _bootAnimating = false;
                _shutterImg.gameObject.SetActive(false);
            }
        }

        public bool TryHandleEscape()
        {
            if (_topMenuOpen)
            {
                _topMenuOpen = false;
                if (_topMenuRoot != null) _topMenuRoot.SetActive(false);
                _audio?.PlayClickSoft();
                return true;
            }
            return _overlays != null && _overlays.TryHandleEscape();
        }

#if DEBUG || SALVO_DIAG
        public void StartTutorialForDiag(int step = 1)
        {
            if (_overlays == null) return;
            _overlays.StartTutorialAtStep(step);
        }
#endif

#if DEBUG || SALVO_DIAG
        public void HideOverlaysForDiag()
        {
            _overlays?.HideAll();
            _topMenuOpen = false;
            if (_topMenuRoot != null) _topMenuRoot.SetActive(false);
        }

        public void ShowTileSettingsForDiag(int tileIdx)
        {
            _overlays?.ShowTileSettings(tileIdx);
        }

        public void OpenTopMenuForDiag()
        {
            _topMenuOpen = true;
            if (_topMenuRoot != null)
            {
                _topMenuRoot.SetActive(true);
                _topMenuRoot.transform.SetAsLastSibling();
                RefreshTopMenu();
            }
        }

        public void OpenLearningDetailForDiag()
        {
            if (_learnDisplayItems.Count > 0) OnLearningRowClicked(0);
        }

        public void SelectScopeAndOpenUnitOrderForDiag()
        {
            var store = GetStore?.Invoke();
            if (store == null) return;
            _allWeapons = CollectWeapons(GetAircraft?.Invoke());
            Doctrine curDoc = GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst;
            string pid = GetSafePresetId(store);
            for (int i = 0; i < _allWeapons.Count; i++)
            {
                var info = _allWeapons[i].Info;
                if (info == null) continue;
                var list = store.GetEffectiveWeaponOrder(pid, curDoc, info);
                for (int s = 0; s < list.Count; s++)
                {
                    if (!WsoDoctrineStore.IsCategoryValidForWeapon(info, list[s])) continue;
                    _doctrineWeaponKey = _allWeapons[i].Key;
                    _dirty = true;
                    RefreshAll();
                    OpenUnitSubOrder(s);
                    return;
                }
            }
        }
#endif

        public void SetActiveTab(int tab) => SetActiveTab(tab, true);

        internal void SetActiveTab(int tab, bool playSound)
        {
            _topMenuOpen = false;
            if (_topMenuRoot != null) _topMenuRoot.SetActive(false);
            _overlays?.HideTooltip();
            int next = Mathf.Clamp(tab, 0, 4);
            if (_activeTab != next)
            {
                if (next < 4)
                {
                    _railStartX = _tabRailRt != null ? _tabRailRt.anchoredPosition.x : (Mathf.Min(_activeTab, 3) * _tabWidth);
                    _activeTab = next;
                    _railTargetX = _activeTab * _tabWidth;
                    _railTimer = 0f;
                    _railAnimating = true;
                }
                else
                {
                    _activeTab = next;
                }
                TriggerGlitchPulse();
                if (playSound) _audio?.PlayClickSoft();
            }
            ApplyTabVisibility();
            _dirty = true;
            if (_visible) RefreshAll();
        }

        private void TriggerGlitchPulse()
        {
            if (GetHudEffects != null && !GetHudEffects()) return;
            _glitchTimer = 0.16f;
        }

        public void MarkDirty() => _dirty = true;

        public void Tick()
        {
            if (!_built || !_visible) return;

            if (_backdrop != null)
            {
                var vpRt = _backdrop.GetComponent<RectTransform>();
                if (vpRt != null)
                {
                    Vector2 vpSize = vpRt.rect.size;
                    if (vpSize.x > 1f && vpSize.y > 1f && (vpSize - _lastViewportSize).sqrMagnitude > 0.25f)
                    {
                        _lastViewportSize = vpSize;
                        _dirty = true;
                    }
                }
            }

            if (_activeTab == 2 && Time.unscaledTime >= _nextDeckRefresh)
            {
                _nextDeckRefresh = Time.unscaledTime + 0.5f;
                var deckAc = GetAircraft?.Invoke();
                if (deckAc != null && !deckAc.disabled)
                {
                    // Rebuild the learning matrix only when the learned data actually changed:
                    // the old unconditional dirty flag rebuilt every row twice a second in combat.
                    int sig = GetLearner?.Invoke()?.LearningSignature ?? 0;
                    if (sig != _lastLearningSignature)
                    {
                        _lastLearningSignature = sig;
                        _dirty = true;
                    }
                }
            }

            // Debounced doctrine save after a range-slider drag: dragging used to write the
            // config to disk on every tick; now one save 0.4 s after the last change.
            if (_rangeSavePending && Time.unscaledTime - _lastSliderTouch > 0.4f)
            {
                _rangeSavePending = false;
                var saveStore = GetStore?.Invoke();
                saveStore?.Save();
            }

            if (_dirty)
                RefreshAll();

            if (_bootAnimating)
            {
                _bootTimer += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(_bootTimer / WsoTheme.DurMfdBoot);
                float e = WsoTheme.EaseOutCubic(t);
                _windowCg.alpha = e;
                float fit = _currentFitScale;
                _windowRt.localScale = new Vector3(Mathf.Lerp(0.98f, 1f, e) * fit, Mathf.Lerp(0.90f, 1f, e) * fit, 1f);
                _shutterRt.anchoredPosition = new Vector2(0f, -Mathf.Lerp(2f, WinH - 2f, e));
                Color accSh = WsoTheme.GetAccentPrimary(GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor);
                _shutterImg.color = new Color(accSh.r, accSh.g, accSh.b, (1f - t) * 0.95f);
                ApplyOuterBracketSpread((1f - e) * 20f);
                if (t >= 1f)
                {
                    _bootAnimating = false;
                    _windowCg.alpha = 1f;
                    _shutterImg.gameObject.SetActive(false);
                    ApplyOuterBracketSpread(0f);
                    var finAc = GetAircraft?.Invoke();
                    ApplyFitAndClampPosition(finAc != null && !finAc.disabled);
                }
            }

            bool fxActive = GetHudEffects == null || GetHudEffects();
            Color liveAcc = WsoTheme.GetAccentPrimary(GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor);

            // Subtle header signal equalizer bars
            float uTime = Time.unscaledTime;
            if (fxActive)
            {
                _eqStaticApplied = false;
                for (int b = 0; b < 4; b++)
                {
                    if (_hdrSigBars[b] == null) continue;
                    float h = 5f + 11f * (0.5f + 0.5f * Mathf.Sin(uTime * (3.2f + b * 1.1f) + b * 1.7f));
                    _hdrSigBars[b].sizeDelta = new Vector2(2f, h);
                    _hdrSigImgs[b].color = new Color(liveAcc.r, liveAcc.g, liveAcc.b, 0.65f);
                }
            }
            else if (!_eqStaticApplied || _eqStaticAccent != liveAcc)
            {
                // Effects off: the bars are constant - write once, not every frame.
                _eqStaticApplied = true;
                _eqStaticAccent = liveAcc;
                for (int b = 0; b < 4; b++)
                {
                    if (_hdrSigBars[b] == null) continue;
                    _hdrSigBars[b].sizeDelta = new Vector2(2f, 7f + (b % 2) * 5f);
                    _hdrSigImgs[b].color = new Color(liveAcc.r, liveAcc.g, liveAcc.b, 0.35f);
                }
            }

            // Brief signal-interference sweep on tab / weapon switch
            if (_glitchTimer > 0f && fxActive && _glitchBarAImg != null && _glitchBarBImg != null)
            {
                _glitchTimer = Mathf.Max(0f, _glitchTimer - Time.unscaledDeltaTime);
                float p = 1f - (_glitchTimer / 0.16f);
                float a = Mathf.Sin(p * Mathf.PI) * 0.32f;
                bool showG = _glitchTimer > 0.001f && a > 0.01f;
                _glitchBarAImg.gameObject.SetActive(showG);
                _glitchBarBImg.gameObject.SetActive(showG);
                if (showG)
                {
                    float yA = -Mathf.Lerp(HeaderH + TabBarH, WinH - 20f, p);
                    float yB = -Mathf.Lerp(WinH - 40f, HeaderH + TabBarH + 10f, p * 0.85f);
                    _glitchBarARt.anchoredPosition = new Vector2(0f, yA);
                    _glitchBarBRt.anchoredPosition = new Vector2(0f, yB);
                    _glitchBarAImg.color = new Color(liveAcc.r, liveAcc.g, liveAcc.b, a);
                    _glitchBarBImg.color = new Color(liveAcc.r, liveAcc.g, liveAcc.b, a * 0.65f);
                }
            }
            else if (_glitchBarAImg != null && _glitchBarAImg.gameObject.activeSelf)
            {
                _glitchBarAImg.gameObject.SetActive(false);
                if (_glitchBarBImg != null) _glitchBarBImg.gameObject.SetActive(false);
            }

            if (_activeTab == 0 && _heroRadarSweepRt != null)
            {
                bool fx = GetHudEffects == null || GetHudEffects();
                if (_heroRadarSweepImg.enabled != fx) _heroRadarSweepImg.enabled = fx;
                if (fx)
                    _heroRadarSweepRt.Rotate(0f, 0f, -55f * Time.unscaledDeltaTime);
            }
            else if (_activeTab == 4 && _tacSweepRt != null)
            {
                bool fx = GetHudEffects == null || GetHudEffects();
                if (_tacSweepImg != null && _tacSweepImg.enabled != fx) _tacSweepImg.enabled = fx;
                if (fx)
                    _tacSweepRt.Rotate(0f, 0f, -68f * Time.unscaledDeltaTime);
                if (uTime >= _nextTacRefresh)
                {
                    _nextTacRefresh = uTime + 0.15f;
                    RefreshTab4Radar(IsRu());
                }
            }

            if (_railAnimating && _tabRailRt != null)
            {
                _railTimer += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(_railTimer / WsoTheme.DurMicroSnap);
                float e = WsoTheme.EaseOutCubic(t);
                _tabRailRt.anchoredPosition = new Vector2(Mathf.Lerp(_railStartX, _railTargetX, e), 0f);
                if (t >= 1f)
                {
                    _railAnimating = false;
                    _tabRailRt.anchoredPosition = new Vector2(_railTargetX, 0f);
                }
            }
        }

        public void RefreshFont(TMP_FontAsset font)
        {
            if (font == null || font == _font) return;
            _font = font;
            if (_backdrop == null) return;
            var texts = _backdrop.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
                if (texts[i] != null) texts[i].font = _font;
        }

        // =====================================================================
        // Frame, Header & Tab Bar
        // =====================================================================
        private void BuildOuterBrackets(Transform win)
        {
            const float sz = 28f;
            var tl = WsoTheme.CreateImage(win, "BrkTL", WsoProceduralSprites.BracketCorner, WsoTheme.Phosphor);
            tl.rectTransform.anchorMin = new Vector2(0f, 1f);
            tl.rectTransform.anchorMax = new Vector2(0f, 1f);
            tl.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            tl.rectTransform.anchoredPosition = new Vector2(sz * 0.5f - 2f, -sz * 0.5f + 2f);
            tl.rectTransform.sizeDelta = new Vector2(sz, sz);

            var tr = WsoTheme.CreateImage(win, "BrkTR", WsoProceduralSprites.BracketCorner, WsoTheme.Phosphor);
            tr.rectTransform.anchorMin = new Vector2(1f, 1f);
            tr.rectTransform.anchorMax = new Vector2(1f, 1f);
            tr.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            tr.rectTransform.anchoredPosition = new Vector2(-sz * 0.5f + 2f, -sz * 0.5f + 2f);
            tr.rectTransform.sizeDelta = new Vector2(sz, sz);
            tr.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);

            var bl = WsoTheme.CreateImage(win, "BrkBL", WsoProceduralSprites.BracketCorner, WsoTheme.Phosphor);
            bl.rectTransform.anchorMin = new Vector2(0f, 0f);
            bl.rectTransform.anchorMax = new Vector2(0f, 0f);
            bl.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            bl.rectTransform.anchoredPosition = new Vector2(sz * 0.5f - 2f, sz * 0.5f - 2f);
            bl.rectTransform.sizeDelta = new Vector2(sz, sz);
            bl.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            var br = WsoTheme.CreateImage(win, "BrkBR", WsoProceduralSprites.BracketCorner, WsoTheme.Phosphor);
            br.rectTransform.anchorMin = new Vector2(1f, 0f);
            br.rectTransform.anchorMax = new Vector2(1f, 0f);
            br.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            br.rectTransform.anchoredPosition = new Vector2(-sz * 0.5f + 2f, sz * 0.5f - 2f);
            br.rectTransform.sizeDelta = new Vector2(sz, sz);
            br.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);

            _outerBrkRts[0] = tl.rectTransform;
            _outerBrkRts[1] = tr.rectTransform;
            _outerBrkRts[2] = bl.rectTransform;
            _outerBrkRts[3] = br.rectTransform;
        }

        private void ApplyOuterBracketSpread(float spread)
        {
            const float sz = 28f;
            if (_outerBrkRts[0] != null) _outerBrkRts[0].anchoredPosition = new Vector2(sz * 0.5f - 2f - spread, -sz * 0.5f + 2f + spread);
            if (_outerBrkRts[1] != null) _outerBrkRts[1].anchoredPosition = new Vector2(-sz * 0.5f + 2f + spread, -sz * 0.5f + 2f + spread);
            if (_outerBrkRts[2] != null) _outerBrkRts[2].anchoredPosition = new Vector2(sz * 0.5f - 2f - spread, sz * 0.5f - 2f - spread);
            if (_outerBrkRts[3] != null) _outerBrkRts[3].anchoredPosition = new Vector2(-sz * 0.5f + 2f + spread, sz * 0.5f - 2f - spread);
        }

        private void BuildHeader(Transform win)
        {
            var hdr = CreateBox(win, "Header", WsoTheme.CarbonVoid);
            WsoTheme.SetRect(hdr.GetComponent<RectTransform>(), 2f, 2f, WinW - 4f, HeaderH - 2f);
            hdr.GetComponent<Image>().raycastTarget = true;
            var dragHandler = hdr.AddComponent<MfdWindowDragHandler>();
            dragHandler.WindowRt = _windowRt;
            dragHandler.BoundsSize = new Vector2(BezelW, BezelH);
            dragHandler.OnDragged = pos => { _windowUserDragged = true; _windowDraggedPos = pos; };
            dragHandler.OnResetPos = () => { _windowUserDragged = false; _windowDraggedPos = Vector2.zero; _audio?.PlayClickSoft(); _dirty = true; };
            AddBottomLine(hdr.transform, WsoTheme.Hairline);

            var accent = CreateSolidPanel(hdr.transform, "Accent", WsoTheme.Phosphor);
            WsoTheme.SetRect(accent.GetComponent<RectTransform>(), 22f, 13f, 3f, 26f);
            _hdrAccentImg = accent.GetComponent<Image>();

            _brandTitleTxt = MakeText(hdr.transform, "Brand", WsoTheme.BrandName, WsoTheme.FontTitleXL, WsoTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_brandTitleTxt.rectTransform, 34f, 10f, 108f, 32f);

            // Flat muted monospace version tag (no rounded green pill cloud)
            var verFlat = MakeText(hdr.transform, "VerFlat", WsoTheme.VersionTag, 11f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(verFlat.rectTransform, 144f, 12f, 44f, 28f);

            _breadcrumbTxt = MakeText(hdr.transform, "Breadcrumb", "", 13f, WsoTheme.TextSub, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_breadcrumbTxt.rectTransform, 198f, 12f, 760f, 28f);

            // Crisp right-aligned live avionics status readout (AUDIO / EN / EXIT live on bottom OSB rail)
            _hdrStatusTxt = MakeText(hdr.transform, "HdrStatus", "STANDBY", 12f, WsoTheme.TextMuted, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            SetTopRight(_hdrStatusTxt.rectTransform, 24f, 12f, 180f, 28f);
        }

        private void BuildTopMenu(Transform win)
        {
            // Full-window soft scrim so clicking outside closes the quick menu cleanly.
            var scrimGo = new GameObject("TopMenuScrim", typeof(RectTransform), typeof(Image), typeof(Button));
            scrimGo.transform.SetParent(win, false);
            StretchFill(scrimGo.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
            var scrimImg = scrimGo.GetComponent<Image>();
            scrimImg.sprite = WsoProceduralSprites.Solid;
            scrimImg.color = new Color(0.01f, 0.02f, 0.03f, 0.45f);
            scrimImg.raycastTarget = true;
            var scrimBtn = scrimGo.GetComponent<Button>();
            scrimBtn.transition = Selectable.Transition.None;
            scrimBtn.onClick.AddListener(() =>
            {
                _topMenuOpen = false;
                _topMenuRoot.SetActive(false);
                _audio?.PlayClickSoft();
            });
            _topMenuRoot = scrimGo;

            // Popup anchored right above the bottom [AUDIO] OSB key (x = -196 from center).
            var card = CreateChamferCard(scrimGo.transform, "TopMenu", WsoTheme.ModalSolid, WsoTheme.FrameMuted, out _, out _);
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(-196f, 12f);
            rt.sizeDelta = new Vector2(372f, 246f);
            card.AddComponent<MfdInputAbsorber>();

            // Subtle 3px top accent rule instead of boxing the whole popup in neon
            var tmAccent = CreateSolidPanel(card.transform, "TopAccent", WsoTheme.Phosphor);
            WsoTheme.SetRect(tmAccent.GetComponent<RectTransform>(), 6f, 0f, 360f, 3f);
            _tmAccentImg = tmAccent.GetComponent<Image>();

            _tmTitle = MakeText(card.transform, "Title", "", 13f, WsoTheme.Phosphor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            WsoTheme.SetRect(_tmTitle.rectTransform, 16f, 10f, 340f, 22f);

            var audioBtn = CreateChamferCard(card.transform, "TmAudio", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _tmAudioBg, out _tmAudioBd);
            WsoTheme.SetRect(audioBtn.GetComponent<RectTransform>(), 16f, 40f, 118f, 32f);
            _tmAudioTxt = MakeText(audioBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_tmAudioTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(audioBtn, () =>
            {
                bool cur = GetAudioEnabled != null ? GetAudioEnabled() : true;
                SetAudioEnabled?.Invoke(!cur);
                if (!cur) _audio?.PlayToggle(true);
                _dirty = true;
            });

            var volDown = CreateChamferButton(card.transform, "TmVolDown", 30f, 30f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () =>
            {
                float vol = GetAudioVolume != null ? GetAudioVolume() : 0.70f;
                SetAudioVolume?.Invoke(Mathf.Clamp(Mathf.Round((vol - 0.10f) * 100f) / 100f, 0f, 1f));
                _dirty = true;
            });
            SetTopRight(volDown.GetComponent<RectTransform>(), 116f, 40f, 30f, 32f);
            var vdIc = WsoTheme.CreateImage(volDown.transform, "Ic", WsoProceduralSprites.IconMinus, WsoTheme.TextPrimary);
            vdIc.preserveAspect = true; vdIc.rectTransform.anchorMin = vdIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); vdIc.rectTransform.sizeDelta = new Vector2(13f, 13f);

            _tmVolTxt = MakeText(card.transform, "TmVol", "70%", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTopRight(_tmVolTxt.rectTransform, 50f, 40f, 62f, 32f);

            var volUp = CreateChamferButton(card.transform, "TmVolUp", 30f, 30f, WsoTheme.GunmetalElev, WsoTheme.FrameMuted, () =>
            {
                float vol = GetAudioVolume != null ? GetAudioVolume() : 0.70f;
                SetAudioVolume?.Invoke(Mathf.Clamp(Mathf.Round((vol + 0.10f) * 100f) / 100f, 0f, 1f));
                _dirty = true;
            });
            SetTopRight(volUp.GetComponent<RectTransform>(), 16f, 40f, 30f, 32f);
            var vuIc = WsoTheme.CreateImage(volUp.transform, "Ic", WsoProceduralSprites.IconPlus, WsoTheme.TextPrimary);
            vuIc.preserveAspect = true; vuIc.rectTransform.anchorMin = vuIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); vuIc.rectTransform.sizeDelta = new Vector2(13f, 13f);

            for (int p = 0; p < 3; p++)
            {
                int capPack = p;
                var pCard = CreateChamferCard(card.transform, "TmPack_" + p, WsoTheme.CarbonVoid, WsoTheme.FrameMuted, out _tmPackBg[p], out _tmPackBd[p]);
                WsoTheme.SetRect(pCard.GetComponent<RectTransform>(), 16f + p * 116f, 80f, 108f, 32f);
                _tmPackTxt[p] = MakeText(pCard.transform, "Lbl", "", 11.5f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(_tmPackTxt[p].rectTransform, 2f, 0f, -2f, 0f);
                AttachClick(pCard, () =>
                {
                    SetAudioSoundPack?.Invoke((AudioSoundPack)capPack);
                    _dirty = true;
                });
            }

            var fxBtn = CreateChamferCard(card.transform, "TmFx", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _tmFxBg, out _tmFxBd);
            WsoTheme.SetRect(fxBtn.GetComponent<RectTransform>(), 16f, 120f, 166f, 32f);
            _tmFxTxt = MakeText(fxBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_tmFxTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(fxBtn, () =>
            {
                bool v = !(GetHudEffects == null || GetHudEffects());
                SetHudEffects?.Invoke(v);
                _audio?.PlayToggle(v);
                _dirty = true;
            });

            var stBtn = CreateChamferCard(card.transform, "TmStats", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _tmStatsBg, out _tmStatsBd);
            WsoTheme.SetRect(stBtn.GetComponent<RectTransform>(), 190f, 120f, 166f, 32f);
            _tmStatsTxt = MakeText(stBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_tmStatsTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(stBtn, () =>
            {
                bool v = !(GetShowSortieStats == null || GetShowSortieStats());
                SetShowSortieStats?.Invoke(v);
                _audio?.PlayToggle(v);
                _dirty = true;
            });

            var telBtn = CreateChamferCard(card.transform, "TmTel", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _tmTelBg, out _tmTelBd);
            WsoTheme.SetRect(telBtn.GetComponent<RectTransform>(), 16f, 160f, 340f, 32f);
            _tmTelTxt = MakeText(telBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_tmTelTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(telBtn, () =>
            {
                bool v = !(GetRecordTelemetry != null && GetRecordTelemetry());
                SetRecordTelemetry?.Invoke(v);
                _audio?.PlayToggle(v);
                _dirty = true;
            });

            var hideBtn = CreateChamferCard(card.transform, "TmHideHud", WsoTheme.GunmetalCard, WsoTheme.FrameMuted, out _tmHideBg, out _tmHideBd);
            WsoTheme.SetRect(hideBtn.GetComponent<RectTransform>(), 16f, 204f, 166f, 28f);
            _tmHideTxt = MakeText(hideBtn.transform, "Lbl", "", 12f, WsoTheme.Phosphor, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(_tmHideTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(hideBtn, () =>
            {
                bool v = !(GetHideHud != null && GetHideHud());
                SetHideHud?.Invoke(v);
                _audio?.PlayToggle(!v);
                _dirty = true;
            });

            var doneBtn = CreateChamferCard(card.transform, "TmDone", WsoTheme.GunmetalElev, WsoTheme.FrameMuted, out _, out _);
            WsoTheme.SetRect(doneBtn.GetComponent<RectTransform>(), 190f, 204f, 166f, 28f);
            var doneTxt = MakeText(doneBtn.transform, "Lbl", "OK", 12f, WsoTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            StretchFill(doneTxt.rectTransform, 2f, 0f, -2f, 0f);
            AttachClick(doneBtn, () =>
            {
                _topMenuOpen = false;
                _topMenuRoot.SetActive(false);
                _audio?.PlayClickSoft();
                _dirty = true;
            });

            _topMenuRoot.SetActive(false);
        }

        private void RefreshTopMenu()
        {
            if (_topMenuRoot == null) return;
            bool ru = IsRu();
            bool plain = IsPlain();
            Color acc = WsoTheme.GetAccentPrimary(GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor);
            Color wash = WsoTheme.GetAccentWash(GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor);
            if (_tmAccentImg != null) _tmAccentImg.color = acc;
            _tmTitle.text = ru
                ? (plain ? "ЗВУК, ЭФФЕКТЫ И ЗАПИСЬ" : "ЗВУК, ЭФФЕКТЫ И ТЕЛЕМЕТРИЯ")
                : (plain ? "SOUND, EFFECTS & LOG" : "AUDIO, EFFECTS & TELEMETRY");
            bool au = GetAudioEnabled != null ? GetAudioEnabled() : true;
            float vol = GetAudioVolume != null ? GetAudioVolume() : 0.70f;
            _tmAudioTxt.text = au ? (ru ? "ЗВУК: ВКЛ" : "AUDIO: ON") : (ru ? "ЗВУК: ВЫКЛ" : "AUDIO: OFF");
            _tmAudioTxt.color = au ? acc : WsoTheme.TextMuted;
            _tmAudioBg.color = au ? wash : WsoTheme.CarbonVoid;
            _tmAudioBd.color = au ? acc : WsoTheme.FrameMuted;
            _tmVolTxt.text = au ? $"{Mathf.RoundToInt(vol * 100f)}%" : (ru ? "ВЫКЛ" : "MUTE");
            _tmVolTxt.color = au ? acc : WsoTheme.TextMuted;

            AudioSoundPack pack = GetAudioSoundPack != null ? GetAudioSoundPack() : AudioSoundPack.Tactical;
            string[] pNames = ru ? new[] { "ТАКТИЧЕСКИЙ", "ACE COMBAT", "АНАЛОГОВЫЙ" } : new[] { "TACTICAL", "ACE COMBAT", "ANALOG" };
            for (int p = 0; p < 3; p++)
            {
                bool sel = (int)pack == p;
                _tmPackBg[p].color = sel ? wash : WsoTheme.CarbonVoid;
                _tmPackBd[p].color = sel ? acc : WsoTheme.FrameMuted;
                _tmPackTxt[p].text = pNames[p];
                _tmPackTxt[p].color = sel ? WsoTheme.TextPrimary : WsoTheme.TextSub;
            }

            bool fx = GetHudEffects == null || GetHudEffects();
            _tmFxTxt.text = (ru ? "ЭФФЕКТЫ: " : "HUD FX: ") + (fx ? (ru ? "ВКЛ" : "ON") : (ru ? "ВЫКЛ" : "OFF"));
            _tmFxTxt.color = fx ? acc : WsoTheme.TextMuted;
            _tmFxBg.color = fx ? wash : WsoTheme.CarbonVoid;
            _tmFxBd.color = fx ? acc : WsoTheme.FrameMuted;

            bool st = GetShowSortieStats == null || GetShowSortieStats();
            _tmStatsTxt.text = (ru ? "СТАТЫ: " : "STATS: ") + (st ? (ru ? "ВКЛ" : "ON") : (ru ? "ВЫКЛ" : "OFF"));
            _tmStatsTxt.color = st ? acc : WsoTheme.TextMuted;
            _tmStatsBg.color = st ? wash : WsoTheme.CarbonVoid;
            _tmStatsBd.color = st ? acc : WsoTheme.FrameMuted;

            bool tel = GetRecordTelemetry != null && GetRecordTelemetry();
            _tmTelTxt.text = (ru ? (plain ? "ЗАПИСЬ БОЯ: " : "ТЕЛЕМЕТРИЯ: ") : (plain ? "FLIGHT LOG: " : "TELEMETRY: ")) + (tel ? (ru ? "ВКЛ" : "ON") : (ru ? "ВЫКЛ" : "OFF"));
            _tmTelTxt.color = tel ? acc : WsoTheme.TextMuted;
            _tmTelBg.color = tel ? wash : WsoTheme.CarbonVoid;
            _tmTelBd.color = tel ? acc : WsoTheme.FrameMuted;

            bool hidden = GetHideHud != null && GetHideHud();
            if (_tmHideTxt != null)
            {
                _tmHideTxt.text = hidden
                    ? (ru ? "ИНТЕРФЕЙС СКРЫТ" : "INTERFACE HIDDEN")
                    : (ru ? "СКРЫТЬ ИНТЕРФЕЙС" : "HIDE INTERFACE");
                _tmHideTxt.color = hidden ? WsoTheme.TextMuted : acc;
                if (_tmHideBg != null) _tmHideBg.color = hidden ? WsoTheme.CarbonVoid : wash;
                if (_tmHideBd != null) _tmHideBd.color = hidden ? WsoTheme.FrameMuted : acc;
            }
        }

        private void BuildTabBar(Transform win)
        {
            var bar = CreateBox(win, "TabBar", WsoTheme.GunmetalPanel);
            WsoTheme.SetRect(bar.GetComponent<RectTransform>(), 2f, HeaderH, WinW - 4f, TabBarH);
            AddBottomLine(bar.transform, WsoTheme.Hairline);

            _tabWidth = ContentW / 4f;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var tb = new GameObject("Tab_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                tb.transform.SetParent(bar.transform, false);
                WsoTheme.SetRect(tb.GetComponent<RectTransform>(), (PadX - 2f) + i * _tabWidth, 0f, _tabWidth, TabBarH);
                var bg = tb.GetComponent<Image>();
                bg.sprite = WsoProceduralSprites.Solid;
                bg.color = WsoTheme.CarbonVoid;
                bg.raycastTarget = true;
                var btn = tb.GetComponent<Button>();
                ApplyButtonTint(btn);
                btn.onClick.AddListener(() => SetActiveTab(idx));
                _tabBgs[i] = bg;

                _tabTxts[i] = MakeText(tb.transform, "Lbl", "", 13f, WsoTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
                StretchFill(_tabTxts[i].rectTransform, 8f, 3f, -8f, 0f);
                if (i > 0)
                {
                    var sep = CreateSolidPanel(tb.transform, "Sep", WsoTheme.Hairline);
                    WsoTheme.SetRect(sep.GetComponent<RectTransform>(), 0f, 10f, 1f, TabBarH - 20f);
                }
            }

            // Sliding accent bottom rail
            var railHolder = new GameObject("RailHolder", typeof(RectTransform));
            railHolder.transform.SetParent(bar.transform, false);
            var rhRt = railHolder.GetComponent<RectTransform>();
            WsoTheme.SetRect(rhRt, PadX - 2f, TabBarH - 3f, ContentW, 3f);

            var rail = CreateSolidPanel(railHolder.transform, "TabRail", WsoTheme.Phosphor);
            _tabRailImg = rail.GetComponent<Image>();
            _tabRailRt = rail.GetComponent<RectTransform>();
            _tabRailRt.anchorMin = new Vector2(0f, 0f);
            _tabRailRt.anchorMax = new Vector2(0f, 0f);
            _tabRailRt.pivot = new Vector2(0f, 0f);
            bool railInBar = _activeTab >= 0 && _activeTab <= 3;
            _tabRailRt.anchoredPosition = new Vector2(railInBar ? _activeTab * _tabWidth : 0f, 0f);
            _tabRailRt.sizeDelta = new Vector2(_tabWidth, 3f);
            _tabRailImg.enabled = railInBar;
        }

        private void BuildTabRoots(Transform win)
        {
            for (int i = 0; i < 5; i++)
            {
                var root = new GameObject("TabRoot_" + i, typeof(RectTransform));
                root.transform.SetParent(win, false);
                WsoTheme.SetRect(root.GetComponent<RectTransform>(), PadX, ContentTop, ContentW, ContentH);
                _tabRoots[i] = root;
            }

            BuildTab0Ordnance(_tabRoots[0].transform);
            BuildTab1Doctrine(_tabRoots[1].transform);
            BuildTab2DefenseAI(_tabRoots[2].transform);
            BuildTab3Settings(_tabRoots[3].transform);
            BuildTab4Radar(_tabRoots[4].transform);
            ApplyTabVisibility();
        }

        private void ApplyTabVisibility()
        {
            for (int i = 0; i < 5; i++)
                if (_tabRoots[i] != null) _tabRoots[i].SetActive(i == _activeTab);
        }

        // =====================================================================
        // In-Place Refresh Orchestrator
        // =====================================================================
        private float ComputeFitScale()
        {
            if (_backdrop == null) return 1f;
            var canvasRt = _backdrop.GetComponent<RectTransform>();
            if (canvasRt == null || canvasRt.rect.width <= 1f || canvasRt.rect.height <= 1f) return 1f;
            float fitScale = Mathf.Min(1f, (canvasRt.rect.width - 28f) / BezelW, (canvasRt.rect.height - 28f) / BezelH);
            // User MFD scale (80-120%) multiplies the fit-to-viewport scale; everything that
            // reads _currentFitScale (boot animation, drag clamp) uses this one value.
            float userScale = Mathf.Clamp((GetMfdScale != null ? GetMfdScale() : 100) / 100f, 0.8f, 1.2f);
            return Mathf.Clamp(fitScale, 0.45f, 1f) * userScale;
        }

        private void ApplyFitAndClampPosition(bool inFlight)
        {
            if (_windowRt == null) return;
            float fitScale = ComputeFitScale();
            _currentFitScale = fitScale;
            if (!_bootAnimating)
                _windowRt.localScale = Vector3.one * fitScale;

            float effW = BezelW * fitScale;
            float effH = BezelH * fitScale;
            float maxX = 0f;
            float maxY = 0f;
            if (_windowRt.parent is RectTransform prt)
            {
                maxX = Mathf.Max(0f, (prt.rect.width - effW) * 0.5f - 8f);
                maxY = Mathf.Max(0f, (prt.rect.height - effH) * 0.5f - 8f);
            }

            if (_windowUserDragged)
            {
                _windowDraggedPos.x = Mathf.Clamp(_windowDraggedPos.x, -maxX, maxX);
                _windowDraggedPos.y = Mathf.Clamp(_windowDraggedPos.y, -maxY, maxY);
                _windowRt.anchoredPosition = _windowDraggedPos;
            }
            else if (inFlight)
            {
                _windowRt.anchoredPosition = Vector2.zero;
            }
            else
            {
                float xPos = Mathf.Clamp(186f, -maxX, maxX);
                float yPos = Mathf.Clamp(14f, -maxY, maxY);
                _windowRt.anchoredPosition = new Vector2(xPos, yPos);
            }
        }

        private void RefreshAll()
        {
            bool ru = IsRu();
            var ac = GetAircraft?.Invoke();
            bool inFlight = ac != null && !ac.disabled;
            var store = GetStore?.Invoke();
            if (store == null) return;
            _dirty = false;

            // Fit MFD inside viewport and respect user-dragged position with scaled clamping.
            ApplyFitAndClampPosition(inFlight);

            HudAccentPreset liveAccent = GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor;
            if (liveAccent != _lastAppliedAccent)
            {
                _lastAppliedAccent = liveAccent;
                _overlays?.ApplyAccent();
            }

            RefreshHeaderAndTabs(ru, inFlight, ac);

            if (_activeTab == 0) RefreshTab0Ordnance(ru, ac, store);
            else if (_activeTab == 1) RefreshTab1Doctrine(ru, ac, store);
            else if (_activeTab == 2) RefreshTab2DefenseAI(ru, inFlight, store);
            else if (_activeTab == 3) RefreshTab3Settings(ru);
            else RefreshTab4Radar(ru);
            RefreshOsbBezel(ru, WsoTheme.GetAccentPrimary(liveAccent));
        }

        private void RefreshHeaderAndTabs(bool ru, bool inFlight, Aircraft ac)
        {
            HudAccentPreset ap = GetAccentPreset != null ? GetAccentPreset() : HudAccentPreset.Phosphor;
            Color acc = WsoTheme.GetAccentPrimary(ap);
            Color wash = WsoTheme.GetAccentWash(ap);
            Color bdr = WsoTheme.GetAccentBorder(ap);
            if (_hdrAccentImg != null) _hdrAccentImg.color = acc;
            if (_tabRailImg != null) _tabRailImg.color = acc;
            if (_scanlineImg != null) _scanlineImg.color = new Color(acc.r, acc.g, acc.b, 0.14f);

            bool plain = IsPlain();
            string[] tabEnArr = plain
                ? new[] { "WEAPONS", "TARGETS", "DEFENSE", "SETTINGS", "RADAR" }
                : new[] { "ORDNANCE", "DOCTRINE", "DEFENSE & AI", "SETTINGS", "TAC SCOPE" };
            string[] tabRuArr = plain
                ? new[] { "ОРУЖИЕ", "ЦЕЛИ", "ЗАЩИТА", "НАСТРОЙКИ", "РАДАР" }
                : new[] { "АРСЕНАЛ", "ДОКТРИНА", "ЗАЩИТА И ИИ", "НАСТРОЙКИ", "ТАКТ. ЭКРАН" };
            string tabName = ru ? tabRuArr[Mathf.Clamp(_activeTab, 0, 4)] : tabEnArr[Mathf.Clamp(_activeTab, 0, 4)];

            if (inFlight && ac != null)
            {
                string acName = WsoTheme.SanitizeAscii(ac.unitName ?? "AIRCRAFT").ToUpperInvariant();
                _breadcrumbTxt.text = ru ? $"ПОЛЕТ / {acName} // {tabName}" : $"FLIGHT / {acName} // {tabName}";
                _breadcrumbTxt.color = acc;
            }
            else
            {
                _breadcrumbTxt.text = ru ? $"АНГАР // {tabName}" : $"HANGAR // {tabName}";
                _breadcrumbTxt.color = WsoTheme.TextSub;
            }

            if (_hdrStatusTxt != null)
            {
                bool mp = GetIsMpClient != null && GetIsMpClient();
                bool armed = GetWsoArmed != null && GetWsoArmed();
                if (mp) { _hdrStatusTxt.text = ru ? (plain ? "MP ОБЗОР" : "MP ПАССИВ") : (plain ? "MP WATCH" : "MP PASSIVE"); _hdrStatusTxt.color = WsoTheme.TextMuted; }
                else if (!inFlight) { _hdrStatusTxt.text = ru ? (plain ? "ГОТОВ" : "ОЖИДАНИЕ") : (plain ? "READY" : "STANDBY"); _hdrStatusTxt.color = WsoTheme.TextMuted; }
                else if (armed) { _hdrStatusTxt.text = ru ? (plain ? "АВТО ВКЛ" : "WSO БОЙ") : (plain ? "AUTO ON" : "WSO ARMED"); _hdrStatusTxt.color = acc; }
                else { _hdrStatusTxt.text = ru ? (plain ? "ПАУЗА" : "WSO СЕЙФ") : (plain ? "PAUSED" : "WSO SAFE"); _hdrStatusTxt.color = WsoTheme.CombatAmber; }
            }

            bool audioOn = GetAudioEnabled != null ? GetAudioEnabled() : true;
            RefreshTopMenu();

            string[] tabLabels = ru
                ? (plain ? new[] { "1. ОРУЖИЕ", "2. ЦЕЛИ", "3. ЗАЩИТА", "4. НАСТРОЙКИ" }
                         : new[] { "1. АРСЕНАЛ", "2. ДОКТРИНА", "3. ЗАЩИТА И ИИ", "4. НАСТРОЙКИ" })
                : (plain ? new[] { "1. WEAPONS", "2. TARGETS", "3. DEFENSE", "4. SETTINGS" }
                         : new[] { "1. ORDNANCE", "2. DOCTRINE", "3. DEFENSE & AI", "4. SETTINGS" });
            for (int i = 0; i < 4; i++)
            {
                bool active = i == _activeTab;
                _tabTxts[i].text = tabLabels[i];
                _tabTxts[i].color = active ? acc : WsoTheme.TextSub;
                _tabBgs[i].color = active
                    ? new Color(acc.r * 0.22f, acc.g * 0.22f, acc.b * 0.22f, 0.42f)
                    : new Color(0.035f, 0.045f, 0.052f, 0.55f);
            }

            if (_tabRailImg != null) _tabRailImg.enabled = _activeTab < 4;
            if (!_railAnimating && _tabRailRt != null && _activeTab < 4)
                _tabRailRt.anchoredPosition = new Vector2(_activeTab * _tabWidth, 0f);
        }

        // =====================================================================
        // Helpers (Weapons, Strings, uGUI Primitives)
        // =====================================================================
        private bool IsRu() => GetLanguage != null && GetLanguage() == Language.Russian;
        private bool IsPlain() => GetPlainLabels != null ? GetPlainLabels() : WsoTheme.PlainLabels;

        private string GetSafePresetId(WsoDoctrineStore store)
        {
            string active = GetActivePreset != null ? GetActivePreset() : (GetDoctrine != null ? GetDoctrine().ToString() : "AirFirst");
            var all = store.GetAllPresetIds();
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i], active, StringComparison.OrdinalIgnoreCase))
                    return all[i];
            return "AirFirst";
        }

        private static string BuildWeaponSig(List<WeaponEntry> list)
        {
            var sb = new System.Text.StringBuilder(list.Count * 12);
            for (int i = 0; i < list.Count; i++)
            {
                sb.Append(list[i].OnBoard ? '1' : '0');
                sb.Append(list[i].Key);
                sb.Append(';');
            }
            return sb.ToString();
        }

        private static string ShortRoleTag(WeaponInfo info)
        {
            if (info == null) return "AGM";
            if (info.nuclear) return "NUK";
            if (info.effectiveness.antiRadar > 0.5f) return "ARM";
            if (WsoFireControl.IsAam(info)) return "AA";
            if (info.laserGuided) return "LSR";
            if (info.glideBomb) return "GLD";
            if (info.overHorizon || info.strategic || info.targetRequirements.maxRange >= 50000f) return "CRZ";
            if (info.bomb) return "BMB";
            return "AGM";
        }

        private static string ShortCatName(TargetCategory cat, bool ru) => ShortCatName(cat.ToString(), ru);

        private static string ShortCatName(string cat, bool ru = false)
        {
            if (string.IsNullOrEmpty(cat)) return "";
            if (ru)
            {
                return cat
                    .Replace("IncomingMissile", "РАК")
                    .Replace("SamRadarAA", "ПВО")
                    .Replace("ProductionBuilding", "БАЗА")
                    .Replace("HeavyArmor", "ТАНК")
                    .Replace("LightArtillery", "ТЕХН")
                    .Replace("LogisticsOther", "ПЕХ")
                    .Replace("Aircraft", "АВИА")
                    .Replace("Ship", "КОР");
            }
            return cat
                .Replace("IncomingMissile", "MSL")
                .Replace("SamRadarAA", "SAM/AA")
                .Replace("ProductionBuilding", "BASE")
                .Replace("HeavyArmor", "MBT")
                .Replace("LightArtillery", "VEH")
                .Replace("LogisticsOther", "SOFT")
                .Replace("Aircraft", "AIR")
                .Replace("Ship", "SHIP");
        }

        private static string CategoryExample(TargetCategory cat, bool ru)
        {
            switch (cat)
            {
                case TargetCategory.IncomingMissile:    return ru ? "Ракеты В-В, ЗУР, крылатые" : "AAMs, SAMs, cruise missiles";
                case TargetCategory.SamRadarAA:         return ru ? "Linebreaker, Stratolance, РЛС" : "Linebreaker, Stratolance, Radars";
                case TargetCategory.Aircraft:           return ru ? "Истребители, вертолеты, штурм." : "Fighters, helicopters, bombers";
                case TargetCategory.Ship:               return ru ? "Корветы, эсминцы, авианосцы" : "Corvettes, destroyers, carriers";
                case TargetCategory.HeavyArmor:         return ru ? "Танки Spearhead и Type-12" : "Spearhead & Type-12 MBTs";
                case TargetCategory.LightArtillery:     return ru ? "БМП, БТР, САУ, РСЗО, ТБР" : "IFVs, APCs, SPGs, MLRS, TBMs";
                case TargetCategory.ProductionBuilding: return ru ? "Заводы, ангары, бункеры, РЛС" : "Factories, hangars, bunkers";
                default:                                return ru ? "Грузовики, топливо, разведка" : "Trucks, fuel, recon, MRAPs";
            }
        }

        private static string PresetShortLabel(string presetId, bool ru)
        {
            if (Enum.TryParse(presetId, true, out Doctrine d))
                return DoctrineShort(d, ru);
            return string.IsNullOrEmpty(presetId) ? (ru ? "ВОЗДУХ" : "AIR") : presetId;
        }

        private static Color DoctrineColor(Doctrine d)
        {
            switch (d)
            {
                case Doctrine.AirFirst:   return WsoTheme.TacticalBlue;
                case Doctrine.SEADFirst:  return WsoTheme.EwViolet;
                case Doctrine.HeavyFirst: return WsoTheme.CombatAmber;
                case Doctrine.Economy:    return WsoTheme.Phosphor;
                case Doctrine.Custom:     return WsoTheme.AmberBright;
                default:                  return WsoTheme.Phosphor;
            }
        }

        private static string DoctrineShort(Doctrine d, bool ru)
        {
            if (WsoTheme.PlainLabels)
            {
                switch (d)
                {
                    case Doctrine.SEADFirst:  return ru ? "ПРОТ.ПВО" : "ANTI-AA";
                    case Doctrine.HeavyFirst: return ru ? "ТАНКИ" : "TANKS";
                    case Doctrine.Economy:    return ru ? "ЭКОНОМ" : "SAVE";
                    case Doctrine.Custom:     return ru ? "СВОЙ" : "MY LIST";
                    default:                  return ru ? "АВИА" : "PLANES";
                }
            }
            switch (d)
            {
                case Doctrine.SEADFirst:  return ru ? "ПВО" : "SEAD";
                case Doctrine.HeavyFirst: return ru ? "БРОНЯ" : "HEAVY";
                case Doctrine.Economy:    return ru ? "ЭКОНОМ" : "ECON";
                case Doctrine.Custom:     return ru ? "СВОЯ" : "CUSTOM";
                default:                  return ru ? "ВОЗДУХ" : "AIR";
            }
        }

        private static List<WeaponEntry> CollectWeapons(Aircraft ac)
        {
            var list = new List<WeaponEntry>(36);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (ac != null && ac.weaponStations != null)
            {
                for (int i = 0; i < ac.weaponStations.Count; i++)
                {
                    var ws = ac.weaponStations[i];
                    if (ws == null || ws.WeaponInfo == null || !WsoFireControl.IsUsableWeapon(ws.WeaponInfo)) continue;
                    string k = WsoDoctrineStore.WeaponKey(ws.WeaponInfo);
                    if (string.IsNullOrEmpty(k) || !seen.Add(k)) continue;
                    list.Add(new WeaponEntry
                    {
                        Key = k,
                        Info = ws.WeaponInfo,
                        MountDesc = ws.WeaponInfo.description ?? "",
                        OnBoard = true,
                        Category = ClassifyWeapon(ws.WeaponInfo)
                    });
                }
            }

            try
            {
                var enc = Encyclopedia.i;
                if (enc != null && enc.aircraft != null)
                {
                    for (int a = 0; a < enc.aircraft.Count; a++)
                    {
                        var acDef = enc.aircraft[a];
                        if (acDef == null || acDef.unitPrefab == null) continue;
                        var wm = acDef.unitPrefab.GetComponentInChildren<WeaponManager>(true);
                        if (wm == null || wm.hardpointSets == null) continue;
                        for (int h = 0; h < wm.hardpointSets.Length; h++)
                        {
                            var hs = wm.hardpointSets[h];
                            if (hs == null || hs.weaponOptions == null) continue;
                            for (int o = 0; o < hs.weaponOptions.Count; o++)
                            {
                                var opt = hs.weaponOptions[o];
                                if (opt == null || opt.info == null || !WsoFireControl.IsUsableWeapon(opt.info)) continue;
                                string k = WsoDoctrineStore.WeaponKey(opt.info);
                                if (string.IsNullOrEmpty(k) || !seen.Add(k)) continue;
                                list.Add(new WeaponEntry
                                {
                                    Key = k,
                                    Info = opt.info,
                                    MountDesc = opt.description ?? "",
                                    OnBoard = false,
                                    Category = ClassifyWeapon(opt.info)
                                });
                            }
                        }
                    }
                }
            }
            catch { }

            list.Sort((a, b) =>
            {
                if (a.OnBoard != b.OnBoard) return a.OnBoard ? -1 : 1;
                if (a.Category != b.Category) return a.Category.CompareTo(b.Category);
                return string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static int ClassifyWeapon(WeaponInfo info)
        {
            if (info == null) return 1;
            if (info.bomb || info.glideBomb) return 2;
            if (WsoFireControl.IsAam(info)) return 3;
            return 1;
        }

        // =====================================================================
        // Procedural uGUI Primitives
        // =====================================================================
        private GameObject CreateBox(Transform parent, string name, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = WsoProceduralSprites.Solid;
            img.color = col;
            img.raycastTarget = false;
            return go;
        }

        private GameObject CreateSolidPanel(Transform parent, string name, Color col) => CreateBox(parent, name, col);

        private GameObject CreateChamferCard(Transform parent, string name, Color fillCol, Color borderCol, out Image fillImg, out Image borderImg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            fillImg = go.GetComponent<Image>();
            fillImg.sprite = WsoProceduralSprites.ChamferFill6;
            fillImg.type = Image.Type.Sliced;
            fillImg.color = fillCol;
            fillImg.raycastTarget = false;

            borderImg = WsoTheme.CreateImage(go.transform, "Border", WsoProceduralSprites.ChamferBorder6, borderCol, false, Image.Type.Sliced);
            StretchFill(borderImg.rectTransform, 0f, 0f, 0f, 0f);
            return go;
        }

        private GameObject CreateChamferPill(Transform parent, string name, Color fillCol, Color borderCol, out Image borderImg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = WsoProceduralSprites.ChamferPill4;
            img.type = Image.Type.Sliced;
            img.color = fillCol;
            img.raycastTarget = false;

            borderImg = WsoTheme.CreateImage(go.transform, "Border", WsoProceduralSprites.ChamferPillBorder4, borderCol, false, Image.Type.Sliced);
            StretchFill(borderImg.rectTransform, 0f, 0f, 0f, 0f);
            return go;
        }

        private GameObject CreateChamferButton(Transform parent, string name, float w, float h, Color fillCol, Color borderCol, Action onClick)
        {
            var go = CreateChamferCard(parent, name, fillCol, borderCol, out _, out _);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(w, h);
            AttachClick(go, onClick);
            return go;
        }

        private GameObject CreateHoldRepeatButton(Transform parent, string name, float w, float h, Color fillCol, Color borderCol, Action onStep)
        {
            var go = CreateChamferCard(parent, name, fillCol, borderCol, out _, out _);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;
            var btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
            ApplyButtonTint(btn);
            var hold = go.AddComponent<MfdHoldRepeat>();
            hold.Step = onStep;
            return go;
        }

        private static void AttachClick(GameObject go, Action onClick)
        {
            var img = go.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;
            var btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
            ApplyButtonTint(btn);
            btn.onClick.AddListener(() => onClick?.Invoke());
        }

        private static void ApplyButtonTint(Button btn)
        {
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.22f, 1.20f, 1f);
            cb.pressedColor = new Color(0.84f, 0.88f, 0.86f, 1f);
            cb.fadeDuration = 0.06f;
            btn.colors = cb;
        }

        private TMP_Text MakeText(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align, FontStyles style)
        {
            var tmp = WsoTheme.CreateText(parent, name, text, Mathf.Max(WsoTheme.FontMicro, size), color, align, _font);
            tmp.fontStyle = style;
            return tmp;
        }

        private void AddBottomLine(Transform parent, Color col)
        {
            var line = CreateSolidPanel(parent, "BotLine", col);
            var rt = line.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 1f);
        }

        // Convert a native weapon icon into a tight transparent white silhouette.
        // Cached per source sprite: at most one GPU readback per icon, never in a hot path.
        internal static Sprite GetCleanWeaponSprite(Sprite src)
        {
            if (src == null || src.texture == null) return src;
            if (CleanWeaponSprites.TryGetValue(src, out Sprite cached)) return cached;

            try
            {
                Texture2D tex = src.texture;
                int texW = tex.width, texH = tex.height;
                if (texW <= 0 || texH <= 0)
                {
                    CleanWeaponSprites[src] = src;
                    return src;
                }
                Rect r = src.rect;
                int rx = Mathf.Clamp(Mathf.FloorToInt(r.x), 0, texW - 1);
                int ry = Mathf.Clamp(Mathf.FloorToInt(r.y), 0, texH - 1);
                int rw = Mathf.Clamp(Mathf.CeilToInt(r.width), 1, texW - rx);
                int rh = Mathf.Clamp(Mathf.CeilToInt(r.height), 1, texH - ry);

                RenderTexture prev = RenderTexture.active;
                RenderTexture rt = null;
                Texture2D tmp = null;
                Color32[] px;
                try
                {
                    rt = RenderTexture.GetTemporary(texW, texH, 0, RenderTextureFormat.ARGB32);
                    Graphics.Blit(tex, rt);
                    RenderTexture.active = rt;
                    tmp = new Texture2D(rw, rh, TextureFormat.RGBA32, false);
                    // Texture2D.ReadPixels origin is always bottom-left for RenderTextures written by Graphics.Blit.
                    int readY = ry;
                    tmp.ReadPixels(new Rect(rx, readY, rw, rh), 0, 0, false);
                    px = tmp.GetPixels32();
                }
                finally
                {
                    RenderTexture.active = prev;
                    if (rt != null) RenderTexture.ReleaseTemporary(rt);
                    if (tmp != null) UnityEngine.Object.Destroy(tmp);
                }

                if (px == null || px.Length < rw * rh || rw <= 0 || rh <= 0)
                {
                    CleanWeaponSprites[src] = src;
                    return src;
                }

                int minCornerA = Mathf.Min(Mathf.Min(px[0].a, px[rw - 1].a), Mathf.Min(px[(rh - 1) * rw].a, px[rh * rw - 1].a));
                if (minCornerA < 120)
                {
                    // Already transparent: keep the native sprite untouched.
                    CleanWeaponSprites[src] = src;
                    return src;
                }

                var outPx = new Color32[rw * rh];
                int minX = rw, maxX = -1, minY = rh, maxY = -1;
                for (int y = 0; y < rh; y++)
                {
                    int row = y * rw;
                    for (int x = 0; x < rw; x++)
                    {
                        Color32 c = px[row + x];
                        int mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                        int mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                        float a01 = Mathf.Clamp01((mx - 16f) / 48f);
                        byte na = (byte)Mathf.RoundToInt(a01 * 255f);
                        if (mx - mn > 35 && mx > 64)
                            outPx[row + x] = new Color32(c.r, c.g, c.b, na);
                        else
                            outPx[row + x] = new Color32(255, 255, 255, na);
                        if (na > 18)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX < minX || maxY < minY)
                {
                    // Nothing visible after alpha cleanup: keep the native sprite.
                    CleanWeaponSprites[src] = src;
                    return src;
                }

                minX = Mathf.Clamp(minX - 2, 0, rw - 1);
                maxX = Mathf.Clamp(maxX + 2, 0, rw - 1);
                minY = Mathf.Clamp(minY - 2, 0, rh - 1);
                maxY = Mathf.Clamp(maxY + 2, 0, rh - 1);
                int cw = maxX - minX + 1;
                int ch = maxY - minY + 1;

                var cropped = new Color32[cw * ch];
                for (int y = 0; y < ch; y++)
                {
                    int srcRow = (minY + y) * rw + minX;
                    int dstRow = y * cw;
                    for (int x = 0; x < cw; x++)
                        cropped[dstRow + x] = outPx[srcRow + x];
                }

                var cleanTex = new Texture2D(cw, ch, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontUnloadUnusedAsset
                };
                cleanTex.SetPixels32(cropped);
                cleanTex.Apply(false, false);

                var clean = Sprite.Create(cleanTex, new Rect(0f, 0f, cw, ch), new Vector2(0.5f, 0.5f), 100f);
                clean.hideFlags = HideFlags.DontUnloadUnusedAsset;
                CleanWeaponSprites[src] = clean;
                return clean;
            }
            catch
            {
                CleanWeaponSprites[src] = src;
                return src;
            }
        }

        private static void StretchFill(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
        }

        private static void SetTopRight(RectTransform rt, float rightInset, float topInset, float w, float h)
        {
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-rightInset, -topInset);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void CreateScrollGrid(Transform parent, out RectTransform contentRt, float cellW, float cellH, int padX, int padY, float spacing)
        {
            var srGo = new GameObject("ScrollGrid", typeof(RectTransform), typeof(ScrollRect));
            srGo.transform.SetParent(parent, false);
            StretchFill(srGo.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vpGo.transform.SetParent(srGo.transform, false);
            var vpRt = vpGo.GetComponent<RectTransform>();
            StretchFill(vpRt, 0f, 0f, 0f, 0f);
            vpGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            var glg = contentGo.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(cellW, cellH);
            glg.spacing = new Vector2(spacing, spacing);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.padding = new RectOffset(padX, padX, padY, padY);

            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = srGo.GetComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = contentRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 36f;
            sr.movementType = ScrollRect.MovementType.Clamped;
        }

        private static void CreateScrollList(Transform parent, out RectTransform contentRt, int pad, float spacing)
        {
            var srGo = new GameObject("ScrollList", typeof(RectTransform), typeof(ScrollRect));
            srGo.transform.SetParent(parent, false);
            StretchFill(srGo.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vpGo.transform.SetParent(srGo.transform, false);
            var vpRt = vpGo.GetComponent<RectTransform>();
            StretchFill(vpRt, 0f, 0f, 0f, 0f);
            vpGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(pad, pad, pad, pad);
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = srGo.GetComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = contentRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 36f;
            sr.movementType = ScrollRect.MovementType.Clamped;
        }

    }
}
