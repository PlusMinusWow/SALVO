using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SALVO
{
    /// <summary>
    /// SALVO v4.0 combat HUD layer (WIZO Airy Perimeter HMD aesthetic).
    /// Pure runtime Unity uGUI on a 1920x1080 reference canvas with zero LayoutGroup rebuilds,
    /// zero IMGUI, strict 3-hue palette (Phosphor / CombatAmber / ThreatCrimson),
    /// pre-allocated pools, and dirty-checked text/color updates.
    /// </summary>
    public sealed partial class WsoCombatHud
    {
        // =====================================================================
        // Constants & Static Lookup Tables (zero runtime allocations)
        // =====================================================================
        private const int BracketPoolSize = 16;
        private const int PlacedTagsCap = 20;
        private const float TagSeparationX = 138f;
        private const float TagSeparationY = 14f;
        // Combat HUD shrink (owner: "слишком огромный"): widget roots scale in place around their
        // own anchors; world markers shrink their geometry so position math stays exact.
        private const float HudWidgetScale = 0.86f;
        private static readonly Vector2 CalloutFlightPos = new Vector2(253f, 38f);
        private static readonly Vector2 CalloutPreviewPos = new Vector2(253f, 174f);
        private static readonly Vector2 MiniStatsFlightPos = new Vector2(253f, 18f);
        private static readonly Vector2 MiniStatsPreviewPos = new Vector2(253f, 154f);
        private const float NotchOrbitRadius = 62f;
        private const float WheelRadius = 102f;
        private const float WheelPopDist = 6f;
        private const float HudRangeBarW = 148f;
        private const float HudEwBarW = 44f;

        private static readonly Doctrine[] WheelDoctrines =
        {
            Doctrine.AirFirst,
            Doctrine.SEADFirst,
            Doctrine.HeavyFirst,
            Doctrine.Economy,
            Doctrine.Custom
        };

        private static readonly TargetCategory[] WheelCategories =
        {
            TargetCategory.Aircraft,
            TargetCategory.SamRadarAA,
            TargetCategory.HeavyArmor,
            TargetCategory.LightArtillery,
            TargetCategory.ProductionBuilding
        };

        // Matches DoctrineFromWheelVector: Air=90 (UP), SEAD=18, Heavy=-54, Econ=-126, Custom=162
        private static readonly float[] WheelAnglesDeg = { 90f, 18f, -54f, -126f, 162f };
        private static readonly float[] WheelRotZ = { 0f, -72f, -144f, -216f, -288f };

        private static readonly Vector2[] WheelDirs = BuildWheelDirs();
        private static readonly string[] DegreeStrings = BuildDegreeStrings();
        private static readonly string[] AamStrings = BuildPrefixStrings("AAM ", 0, 64);

        // Pre-built label fragments: zero string concatenation in the per-frame marker path.
        private static readonly string[] SecStrings = BuildSuffixIntStrings("s", 0, 1000);
        private static readonly string[] RangeKStrings = BuildRangeKStrings();
        private const string SarhTag = "SARH";
        private const string ArhTag = "ARH";

        private static string[] BuildSuffixIntStrings(string suffix, int min, int max)
        {
            var arr = new string[max - min + 1];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = (min + i) + suffix;
            return arr;
        }

        private static string[] BuildRangeKStrings()
        {
            var arr = new string[1000];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = WsoTheme.FmtKm(i * 0.1f) + "k";
            return arr;
        }

        private static Vector2[] BuildWheelDirs()
        {
            var dirs = new Vector2[5];
            for (int i = 0; i < 5; i++)
            {
                float rad = WheelAnglesDeg[i] * Mathf.Deg2Rad;
                dirs[i] = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            }
            return dirs;
        }

        private static string[] BuildDegreeStrings()
        {
            var arr = new string[181];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = i + "\u00B0";
            return arr;
        }

        private static string[] BuildPrefixStrings(string prefix, int min, int max)
        {
            var arr = new string[max - min + 1];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = prefix + (min + i);
            return arr;
        }

        // =====================================================================
        // Public Callback & State
        // =====================================================================
        public Action OnOpenEditor;
        public bool EffectsEnabled { get; set; } = true;
        public MarkerReticleStyle ReticleStyle { get; set; } = MarkerReticleStyle.Brackets;
        public HudAccentPreset AccentPreset { get; set; } = HudAccentPreset.Phosphor;
        private MarkerReticleStyle _appliedReticleStyle = (MarkerReticleStyle)(-1);
        private HudAccentPreset _hudLastAccent = (HudAccentPreset)(-1);

        private TMP_FontAsset _font;
        private WsoCombatAudio _audio;
        private float _nextFontRetry;
        private bool _built;
        private bool _previewMode;
        private bool _lastRu;

        // Cached TMP_Text list for late font discovery retry
        private readonly List<TMP_Text> _allTexts = new List<TMP_Text>(48);

        // =====================================================================
        // 0. World-Space Overlay Pool (lives on the underlay world canvas)
        // =====================================================================
        private struct LockBracketSlot
        {
            public GameObject Root;
            public RectTransform Rt;
            public Image[] Corners;
            public Image SingleReticle;
            public Image Symbol;
            public TMP_Text Label;
            public Color LastColor;
            public string LastText;
            public string LastBaseLabel;
            public string LastReasonTag;
            public string LastComposedLabel;
            public Sprite LastSymbol;
            public PersistentID TargetId;
            public RectTransform TagRow;
            public string LastTag;
            public string LastIncomingText;
            public int LastDistTenths;
            public int LastTtiSec;
            public bool LastPdMerged;
            public bool HasDistCache;
            public int LastAlign;
            public bool LastCompact;
            public int LastConvoyCount;
            public string LastConvoySuffix;
            public bool LastConvoyRu;
            public string LastTagConvoySuffix;
        }

        // One frame's marker request, collected before stable slot binding.
        private struct WorldMarkerReq
        {
            public Vector2 Pt;
            public PersistentID TargetId;
            public Color Col;
            public Sprite Symbol;
            public string Label;
            public bool HasLabel;
            public bool IsIncoming;
            public int DistTenths;
            public int TtiSec;
            public bool PdMerged;
            public string RawTag;
            public string ReasonTag;
            public byte Tier;
            public bool Compact;
        }

        private const int OverflowBinsCap = 8;
        private readonly Vector2[] _overflowCenters = new Vector2[OverflowBinsCap];
        private readonly int[] _overflowCounts = new int[OverflowBinsCap];
        private int _overflowBinCount;
        private TMP_Text _clusterCountLabel;
        private int _lastClusterCountShown = -1;
        private static readonly string[] PlusNStrings = BuildPlusNStrings(32);

        private static string[] BuildPlusNStrings(int max)
        {
            var arr = new string[max + 2];
            for (int i = 0; i <= max; i++) arr[i] = "+" + i;
            arr[max + 1] = "+" + max + "+";
            return arr;
        }

        // User "HIDE INTERFACE" master visual switch: every SALVO HUD element (chrome, world markers,
        // native 3D HUD strip) is hidden while the mod logic keeps running untouched.
        public bool InterfaceHidden;

        // The weapon-radius ring drawn over the aircraft nose was unclear and flickered; kept in code
        // but switched off until it only shows a truly active capture radius.
        private const bool CursorRadiusRingEnabled = false;

        private GameObject _worldOverlayRoot;
        private RectTransform _worldOverlayRt;
        private readonly LockBracketSlot[] _brackets = new LockBracketSlot[BracketPoolSize];
        private readonly Vector2[] _placedTags = new Vector2[PlacedTagsCap];
        private int _placedTagCount;
        private Vector2 _pendingTagOffset;
        private int _pendingTagAlign;
        private bool _pendingTagCrowded;

        // Pre-allocated stable-binding scratch (zero per-frame allocations).
        private readonly WorldMarkerReq[] _markerReqs = new WorldMarkerReq[BracketPoolSize];
        private readonly bool[] _slotUsed = new bool[BracketPoolSize];
        private readonly bool[] _reqAssigned = new bool[BracketPoolSize];
        private readonly int[] _reqToSlot = new int[BracketPoolSize];
        private int _reqCount;

        // Tiny spotted-target mini-dots ("does the WSO see this enemy?"): 24 static 7x7 discs.
        private const int SpotDotPoolSize = 24;
        private readonly Image[] _spotDots = new Image[SpotDotPoolSize];

        // Compact above-unit allied resupply badges (no target-selection bracket around allies).
        private struct ResupplyTagSlot
        {
            public GameObject Root;
            public RectTransform Rt;
            public Image Icon;
            public TextMeshProUGUI Label;
            public string LastText;
            public Color LastColor;
        }
        private const int ResupplyTagPoolSize = 12;
        private readonly ResupplyTagSlot[] _resupplyTags = new ResupplyTagSlot[ResupplyTagPoolSize];

        // 8-Slot Nose-Focus Target Square (distant/nose-aimed enemy readiness & hold reason):
        // Slots: 0=TL(Status), 1=T(HoldReason), 2=TR(Salvo/PD), 3=L(EW/Laser),
        //        4=R(Weapon), 5=BL(Mode), 6=B(Distance), 7=BR(Readiness/Pk).
        private GameObject _noseFocusRoot;
        private RectTransform _noseFocusRt;
        private Image[] _noseFocusCorners;
        private readonly TMP_Text[] _noseFocusSlots = new TMP_Text[8];
        private readonly string[] _noseFocusLastText = new string[8];
        private Color _noseFocusLastColor = Color.clear;

        // Planned-Target Pre-Intent Diamond Marker
        private GameObject _plannedRoot;
        private RectTransform _plannedRt;
        private Image _plannedDiamond;
        private Image _plannedIntentIcon;
        private TMP_Text _plannedLabel;
        private TMP_Text _plannedReasonLabel;
        private Color _plannedLastColor = Color.clear;
        private string _plannedLastWpnCode;
        private string _plannedLastAction;
        private WsoIntentIcon _plannedLastIntentIcon = (WsoIntentIcon)(-1);
        private PriorityReason _plannedLastReason = (PriorityReason)(-1);
        private bool _plannedLastLowValue;
        private bool _plannedLastReasonRu;
        private bool _plannedLastEmpty;

        // Priority Zone Beacon
        private GameObject _zoneRoot;
        private RectTransform _zoneRt;
        private TMP_Text _zoneLabel;
        private int _lastZoneTenthKm = -1;
        private bool _lastZoneRu;

        // =====================================================================
        // 1. Main Menu Entry Button
        // =====================================================================
        private GameObject _menuButton;
        private Image _menuBtnBorder;
        private Image _menuBtnLed;
        private Image _menuBtnPillBorder;
        private TMP_Text _menuBtnPillTxt;
        private Image _hudKey6Border;
        private TMP_Text _hudKey6Txt;

        // Proportional flank HUD micro-cues (anchored near native pilot HUD)
        private GameObject _flankLeftRoot;
        private Image _flankLeftBar;
        private Image _flankLeftIcon;
        private TMP_Text _flankLeftTxt;
        private string _lastFlankLeft;
        private Color _lastFlankLeftCol;
        private bool _flankLeftValid;
        private bool _lastFlLeftArmed;
        private bool _lastFlLeftMpClient;
        private WsoIntentIcon _lastFlLeftIcon = (WsoIntentIcon)(-1);
        private WeaponInfo _lastFlLeftWpn;
        private int _lastFlLeftDistTenths = -1;
        private bool _lastFlLeftRu;
        private bool _lastFlLeftPlain;
        private HudAccentPreset _lastFlLeftAccent = (HudAccentPreset)(-1);

        private GameObject _flankRightRoot;
        private Image _flankRightGlass;
        private Image _flankRightBar;
        private Image _flankRightIcon;
        private TMP_Text _flankRightTxt;
        private string _lastTopL1;
        private Color _lastTopL1Col;
        private string _lastTopL2;
        private Color _lastTopL2Col;
        private string _lastFlankRight;
        private Color _lastFlankRightCol;
        private Sprite _lastFlRightIcon;
        private bool _flankRightValid;
        private int _lastFlRightState = -1;
        private int _lastFlRightPct = -1;
        private bool _lastFlRightRu;
        private bool _lastFlRightPlain;
        private HudAccentPreset _lastFlRightAccent = (HudAccentPreset)(-1);

        // =====================================================================
        // 2. Bottom-Center Combat Avionics Strip (436x30)
        // =====================================================================
        private readonly WsoPhysicalHud _physicalHud = new WsoPhysicalHud();
        private bool _hudLayoutInit;
        private bool _appliedHudTop;
        private bool _appliedPreviewLayout;
        private Image _hudBarFillImg;
        private GameObject _hudBar;
        private Image _hudLeftBar;
        private Image _hudArmLed;
        private TMP_Text _hudArmText;
        private Image _hudDocIcon;
        private TMP_Text _hudDocText;
        private Image _hudWpnIcon;
        private TMP_Text _hudWpnText;
        private RectTransform _hudRangeFillRt;
        private Image _hudRangeFillImg;
        private RectTransform _hudRangeTickRt;
        private Image _hudRangeTickImg;
        private TMP_Text _hudAamText;
        private TMP_Text _hudEwLabel;
        private RectTransform _hudEwFillRt;
        private Image _hudEwFillImg;
        private Image _hudBorderImg;
        private RectTransform _hudScanBarRt;
        private Image _hudScanBarImg;
        private float _hudCurEw01 = 1f;
        private float _hudTargetEw01 = 1f;
        private float _hudCurTickX;
        private float _hudTargetTickX;
        private bool _hudHasTick;
        private bool _hudTickInRange;
        private float _hudLaunchFlash;
        private float _hudScanPhase;
        private bool _hudIsArmed;

        private bool _hudCacheValid;
        private bool _hudLastArmed;
        private bool _hudLastMpClient;
        private Doctrine _hudLastDoc;
        private string _hudLastPresetId;
        private bool _hudLastRu;
        private bool _hudLastPlain;
        private WeaponInfo _hudLastWpn;
        private string _hudLastStatus;
        private int _hudLastStatusColorKey = -1;
        private int _hudLastAam = -1;
        private int _hudLastAamColorKey = -1;
        private int _hudLastEwMode = -1;
        private int _hudLastEwPct = -1;
        private int _hudLastRangeHash = -1;

        // =====================================================================
        // 3. Actionable Flight Cue (borderless floating neon text)
        // =====================================================================
        private GameObject _flightCue;
        private Image _flightCueGlass;
        private RectTransform _flightCueRt;
        // Thin cursor-centre radius ring: the active weapon's max range drawn at the planned
        // target's distance (vanilla-green, no fill). Radius 0 / no target = hidden.
        private Image _cursorRadiusImg;
        private GameObject _cursorRadiusRoot;
        private int _cursorRingPx = -1;
        private static readonly Color CursorRingCol = new Color(0.35f, 1f, 0.45f, 0.55f);
        private TMP_Text _flightCueText;
        private bool _cueCacheValid;
        private string _lastCueRaw;
        private int _lastCueLevel = -1;

        // Optional external aim vector (WT Mouse Aim "AimRig.AimForward"), resolved lazily via reflection.
        // Cached typed getter: no per-frame boxing of the Vector3 struct.
        private static Func<Vector3> _aimForwardGetter;
        private static float _nextAimRigProbe;

        // Camera.main does a tag search on every access; cache it and re-resolve if destroyed.
        private static Camera _cachedMainCam;
        internal static Camera MainCamera()
        {
            if (_cachedMainCam == null) _cachedMainCam = Camera.main;
            return _cachedMainCam;
        }

        // Persistent Winchester marker + gun fallback badge
        private GameObject _winchBadge;
        private Image _winchBadgeBorder;
        private TMP_Text _winchBadgeTxt;
        private bool _winchBadgeGun;
        private bool _winchBadgeRu;
        private bool _winchBadgePlain;

        // =====================================================================
        // 4. Top-Center Ace Combat Tactical Callout Ribbon
        // =====================================================================
        private GameObject _calloutRoot;
        private RectTransform _calloutRt;
        private CanvasGroup _calloutGroup;
        private Image _calloutBorder;
        private TMP_Text _calloutTitle;
        private TMP_Text _calloutSub;

        // Compact live sortie kills + Pk% strip docked right above the pilot-HUD callout
        private GameObject _miniStatsRoot;
        private Image _miniStatsGlass;
        private RectTransform _miniStatsRt;
        private TMP_Text _miniStatsText;
        private string _lastMiniStatsText;
        private Color _lastMiniStatsColor;
        private int _lastMsTotal = -1, _lastMsSam, _lastMsAir, _lastMsArmor, _lastMsShip, _lastMsOther, _lastMsPk;
        private bool _lastMsLastStand, _lastMsRu;

        private bool _calloutActive;
        private float _calloutTimer;
        private int _calloutPriority = int.MaxValue;
        private TacticalCallout _calloutData;
        private bool _calloutLangRu;

        // =====================================================================
        // 5. 5-Wedge Chamfered Radial Doctrine Wheel
        // =====================================================================
        private GameObject _wheelRoot;
        private CanvasGroup _wheelGroup;
        private float _wheelAlpha;
        private RectTransform _wheelHubRt;
        private TMP_Text _wheelHubTitle;
        private TMP_Text _wheelHubRole;
        private Doctrine _wheelLastHover;
        private bool _wheelLastRu;
        private bool _wheelLastPlain;
        private bool _wheelCacheValid;

        private struct WedgeRefs
        {
            public RectTransform SlotRt;
            public Image Fill;
            public Image Border;
            public Image Icon;
            public TMP_Text Label;
            public TMP_Text Sub;
            public float Pop;
            public bool HotCached;
            public bool Valid;
        }

        private readonly WedgeRefs[] _wedges = new WedgeRefs[5];

        // =====================================================================
        // 6. 3D Notch Vector, Threat Banner & 4-Corner Edge Pulse
        // =====================================================================
        private GameObject _notchObj;
        private RectTransform _notchRt;
        private TMP_Text _notchDegText;
        private RectTransform _notchDegRt;
        private int _lastNotchDeg = -1;
        private bool _notchDirInit;
        private Vector2 _notchSmoothDir = Vector2.right;
        private Color _threatBorderCur = Color.clear;

        private GameObject _threatBanner;
        private Image _threatBannerBorder;
        private TMP_Text _threatBannerText;
        private bool _threatWasNotched;
        private int _threatLastDistTenth = -1;
        private bool _threatLastRu;
        private bool _threatLastPlain;
        private bool _threatCacheValid;

        private GameObject _edgePulseRoot;
        private readonly Image[] _edgeCorners = new Image[4];

        // =====================================================================
        // Public API
        // =====================================================================
        public void Build(Transform worldCanvasRoot, Transform chromeCanvasRoot, TMP_FontAsset font, WsoCombatAudio audio)
        {
            if (_built || worldCanvasRoot == null || chromeCanvasRoot == null) return;

            WsoProceduralSprites.EnsureLoaded();
            _font = font != null ? font : WsoTheme.FindNativeFont();
            _audio = audio;

            // 3D world markers live on the dedicated underlay canvas (sortingOrder = -100)
            // so they render strictly beneath the vanilla HUD, RWR and minimap.
            BuildWorldOverlays(worldCanvasRoot);

            // Interactive chrome (sortingOrder = 500): everything above the vanilla HUD.
            BuildThreatEdgePulse(chromeCanvasRoot);
            BuildNotchAndThreatBanner(chromeCanvasRoot);
            BuildMainMenuButton(chromeCanvasRoot);
            BuildCombatHudBar(chromeCanvasRoot);
            BuildFlankHudCues(chromeCanvasRoot);
            BuildFlightCuePill(chromeCanvasRoot);
            BuildWinchesterBadge(chromeCanvasRoot);
            BuildCalloutRibbon(chromeCanvasRoot);
            BuildMiniStatsStrip(chromeCanvasRoot);
            BuildStreakAndKillFeed(chromeCanvasRoot);
            BuildRadialWheel(chromeCanvasRoot);
            BuildCursorRadiusRing(chromeCanvasRoot);

            // Combat HUD shrink: anchored widgets scale in place around their own pivot/anchors.
            ApplyHudWidgetScale(_hudBar);
            ApplyHudWidgetScale(_flankLeftRoot);
            ApplyHudWidgetScale(_flankRightRoot);
            ApplyHudWidgetScale(_flightCue);
            ApplyHudWidgetScale(_winchBadge);
            ApplyHudWidgetScale(_miniStatsRoot);
            ApplyHudWidgetScale(_threatBanner);
            ApplyHudWidgetScale(_notchObj);

            _built = true;
        }

        private static Sprite _thinRingSprite;

        public void Dispose()
        {
            try { _physicalHud.Dispose(); } catch { }
            _built = false;
        }

        private static void ApplyHudWidgetScale(GameObject go)
        {
            if (go == null) return;
            go.transform.localScale = new Vector3(HudWidgetScale, HudWidgetScale, 1f);
        }

        public void SetHudPreviewMode(bool preview)
        {
            if (!_built) return;
            _previewMode = preview;

            if (preview)
            {
                _hudLayoutInit = false;
                ApplyHudDockLayout(WsoTheme.HudAtTop);
                if (!WsoTheme.HudAtTop && _hudBar != null)
                    _hudBar.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 154f);
                if (_menuButton != null) _menuButton.SetActive(false);
                if (_flankLeftRoot != null) _flankLeftRoot.SetActive(true);
                if (_flankRightRoot != null) _flankRightRoot.SetActive(true);
                if (_flightCue != null) _flightCue.SetActive(false);
                if (_winchBadge != null) _winchBadge.SetActive(false);
                if (_worldOverlayRoot != null) _worldOverlayRoot.SetActive(false);
                if (_notchObj != null) _notchObj.SetActive(false);
                if (_threatBanner != null) _threatBanner.SetActive(false);
                if (_edgePulseRoot != null) _edgePulseRoot.SetActive(false);
                if (_streakRoot != null) _streakRoot.SetActive(false);
                if (_feedRoot != null) _feedRoot.SetActive(false);
                if (_cursorRadiusRoot != null) _cursorRadiusRoot.SetActive(false);

                ApplyPreviewState(_lastRu);
            }
            else
            {
                _calloutActive = false;
                _calloutPriority = int.MaxValue;
                _calloutTimer = 0f;
                if (_calloutRoot != null) _calloutRoot.SetActive(false);
                if (_miniStatsRoot != null) _miniStatsRoot.SetActive(false);
                if (_flankLeftRoot != null) _flankLeftRoot.SetActive(false);
                if (_flankRightRoot != null) _flankRightRoot.SetActive(false);
                if (_winchBadge != null) _winchBadge.SetActive(false);
                if (_wheelRoot != null) _wheelRoot.SetActive(false);
                _wheelAlpha = 0f;
                _hudLayoutInit = false;
                ApplyHudDockLayout(WsoTheme.HudAtTop);
                if (_hudBar != null)
                    _hudBar.SetActive(false);
                _hudCacheValid = false;
                _cueCacheValid = false;
                _wheelCacheValid = false;
                _threatCacheValid = false;
                _flankLeftValid = false;
                _flankRightValid = false;
                _lastFlLeftIcon = (WsoIntentIcon)(-1);
                _lastFlRightIcon = null;
                _lastMiniStatsText = null;
                _lastMiniStatsColor = default; // preview mode writes the color directly; force a rewrite after it
            }
        }

        private void HideUserInterface()
        {
            _physicalHud.HideAll();
            SetActiveSafe(_worldOverlayRoot, false);
            SetActiveSafe(_noseFocusRoot, false);
            SetActiveSafe(_plannedRoot, false);
            SetActiveSafe(_zoneRoot, false);
            SetActiveSafe(_menuButton, false);
            SetActiveSafe(_flankLeftRoot, false);
            SetActiveSafe(_flankRightRoot, false);
            SetActiveSafe(_hudBar, false);
            SetActiveSafe(_flightCue, false);
            SetActiveSafe(_cursorRadiusRoot, false);
            SetActiveSafe(_winchBadge, false);
            SetActiveSafe(_calloutRoot, false);
            SetActiveSafe(_miniStatsRoot, false);
            SetActiveSafe(_wheelRoot, false);
            SetActiveSafe(_notchObj, false);
            SetActiveSafe(_threatBanner, false);
            SetActiveSafe(_edgePulseRoot, false);
            SetActiveSafe(_streakRoot, false);
            SetActiveSafe(_feedRoot, false);
            _calloutActive = false;
            _calloutPriority = int.MaxValue;
            _calloutTimer = 0f;
            _wheelAlpha = 0f;
            _hudCacheValid = false;
            _cueCacheValid = false;
            _wheelCacheValid = false;
            _threatCacheValid = false;
            _flankLeftValid = false;
            _flankRightValid = false;
            _lastMiniStatsText = null;
            _lastMiniStatsColor = default;
        }

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        public void UpdateVisuals(
            Aircraft ac,
            bool armed,
            Doctrine doctrine,
            WsoFireControl fc,
            WsoDefense def,
            WsoEnergyEW ew,
            WsoPilotStats stats,
            WsoDoctrineStore store,
            string activePresetId,
            int reserveAam,
            bool showPanel,
            bool showSortieStats,
            bool showNotch,
            bool radialOpen,
            Doctrine radialHover,
            bool editorOpen,
            bool ru,
            bool isMpClient = false,
            NotchDisplayMode notchMode = NotchDisplayMode.ArrowAndBanner,
            WsoResupply resupply = null,
            bool showResupply = false)
        {
            if (!_built) return;

            _lastRu = ru;
            RetryFontIfNeeded();

            if (InterfaceHidden)
            {
                HideUserInterface();
                return;
            }

            if (_previewMode)
            {
                _physicalHud.HideAll();
                ApplyHudDockLayout(WsoTheme.HudAtTop);
                ApplyPreviewState(ru);
                return;
            }

            ApplyHudDockLayout(WsoTheme.HudAtTop);

            bool inFlight = ac != null && !ac.disabled;
            bool mapOpen = IsMapMaximized();

            // Always poll tactical callout queue (even when HUD bar is toggled off, skip only in editor).
            bool notchBannerEnabled = showNotch && notchMode != NotchDisplayMode.ArrowOnly;
            PollAndAnimateCallout(editorOpen, inFlight, notchBannerEnabled, mapOpen, def, ru);

            // Resolve flight cue once so both 3D HMD visor and 2D cursor cue share the exact same state.
            string cueRaw = fc != null ? fc.FlightCue : null;
            int cueLevel = fc != null ? fc.FlightCueLevel : 0;
            bool cueFromFc = fc != null && !string.IsNullOrEmpty(fc.FlightCue);
            bool nearCursor = cueFromFc && fc.FlightCueNearCursor;
            if (string.IsNullOrEmpty(cueRaw))
            {
                // Never overrides fire-control cues (DIVE / ALIGN CCIP ...): only fills an empty cue.
                if (ew != null && ew.SuggestRadarOffForCharge)
                {
                    cueRaw = ru ? "НИЗКИЙ ЗАРЯД · ВЫКЛ РЛС" : "LOW CAP · RADAR OFF";
                    cueLevel = 2; // amber
                }
                else if (ew != null && ew.JamPodActive && !string.IsNullOrEmpty(ew.JamPodSummary))
                {
                    cueRaw = ew.JamPodSummary;
                    cueLevel = -1; // violet
                }
            }

            // Pure native 3D HUD: left above Airspeed, right above Climbrate, alerts above Bearing.
            bool try3DHud = inFlight && showPanel && !editorOpen && !mapOpen && WsoTheme.HudAtTop;
            string activeCalloutTitle = _calloutActive ? (ru ? _calloutData.TitleRu : _calloutData.TitleEn) : "";
            string activeCalloutSub = _calloutActive ? (ru ? _calloutData.SubRu : _calloutData.SubEn) : "";
            Color activeCalloutCol = _calloutActive ? CalloutAccent(_calloutData.Kind) : WsoTheme.WorldAmber;
            bool using3DHud = try3DHud && _physicalHud.Update3D(
                ac, true, armed, doctrine, fc, def, ew, stats, store, activePresetId, reserveAam,
                showSortieStats, notchBannerEnabled, _calloutActive, activeCalloutTitle, activeCalloutSub,
                activeCalloutCol, cueRaw, cueLevel, nearCursor, AccentPreset, ru, isMpClient);
            if (!using3DHud)
                _physicalHud.HideAll();

            // 1. Main Menu Entry Button (ONLY in actual Main Menu, NEVER over spectator/bomb-cam!)
            if (_menuButton != null)
            {
                bool showMenuBtn = IsMainMenu() && !editorOpen;
                if (_menuButton.activeSelf != showMenuBtn)
                    _menuButton.SetActive(showMenuBtn);
                if (showMenuBtn)
                    UpdateMenuButtonAccent();
            }

            // 2. Combat Avionics Strip (hidden when native 3D HUD or maximized 2D map is active)
            if (_hudBar != null)
            {
                bool showHud = inFlight && showPanel && !editorOpen && !mapOpen && !using3DHud;
                if (_hudBar.activeSelf != showHud)
                {
                    _hudBar.SetActive(showHud);
                    _hudCacheValid = false;
                }
                if (showHud)
                    UpdateHudBar(ac, armed, doctrine, fc, ew, store, activePresetId, reserveAam, ru, isMpClient);
            }

            // 2b. Perimeter Avionics Micro-Cues (hidden in 3D mode — all status lives on native 3D HUD)
            if (using3DHud)
            {
                if (_flankLeftRoot != null && _flankLeftRoot.activeSelf) _flankLeftRoot.SetActive(false);
                if (_flankRightRoot != null && _flankRightRoot.activeSelf) _flankRightRoot.SetActive(false);
                if (_miniStatsRoot != null && _miniStatsRoot.activeSelf) _miniStatsRoot.SetActive(false);
            }
            else
            {
                bool showFlank = inFlight && showPanel && !mapOpen && !editorOpen;
                UpdateFlankHudCues(showFlank, showFlank, armed, ac, fc, def, ew, store, activePresetId, reserveAam, ru, isMpClient, false);
            }

            // 3. Actionable Flight Cue Pill (in 3D HUD mode, compact cues lock beneath boresight)
            bool showWinch = inFlight && showPanel && !editorOpen && !mapOpen && !isMpClient && fc != null && fc.IsWinchester && !using3DHud;
            UpdateWinchesterBadge(showWinch, fc, ru);
            if (using3DHud && _calloutRoot != null && _calloutRoot.activeSelf)
                _calloutRoot.SetActive(false);
            if (_flightCue != null)
            {
                bool showCue = inFlight && armed && showPanel && !editorOpen && !radialOpen && !mapOpen && !string.IsNullOrEmpty(cueRaw) && (!using3DHud || nearCursor);
                if (_flightCue.activeSelf != showCue)
                {
                    _flightCue.SetActive(showCue);
                    _cueCacheValid = false;
                }
                if (showCue && _flightCueRt != null && ac != null)
                {
                    var parentRt = _flightCueRt.parent as RectTransform;
                    float w = parentRt != null ? parentRt.rect.width : 1920f;
                    float h = parentRt != null ? parentRt.rect.height : 1080f;
                    float pillW = _flightCueRt.sizeDelta.x;
                    float pillH = _flightCueRt.sizeDelta.y;
                    float halfW = pillW * 0.5f;
                    Vector2 pos;
                    bool placed = false;
                    if (nearCursor && WsoTheme.HudAtTop)
                    {
                        Camera cam = MainCamera();
                        if (cam != null)
                        {
                            Vector3 sp = cam.WorldToScreenPoint(ac.transform.position + ac.transform.forward * 2000f);
                            if (sp.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, new Vector2(sp.x, sp.y), null, out Vector2 boreLocal))
                            {
                                float x = Mathf.Clamp(boreLocal.x, -w * 0.5f + halfW + 14f, w * 0.5f - halfW - 14f);
                                float y = Mathf.Clamp(boreLocal.y - 56f, -h * 0.5f + 96f, h * 0.5f - pillH - 16f);
                                pos = new Vector2(x, y);
                                placed = true;
                            }
                            else pos = Vector2.zero;
                        }
                        else pos = Vector2.zero;
                    }
                    else if (nearCursor && TryGetAimCursorCanvasPos(ac, parentRt, out Vector2 cursorLocal))
                    {
                        float x = Mathf.Clamp(cursorLocal.x, -w * 0.5f + halfW + 14f, w * 0.5f - halfW - 14f);
                        float minY = -h * 0.5f + 96f;
                        float y = cursorLocal.y - 40f;
                        if (y < minY) y = cursorLocal.y + 40f;
                        y = Mathf.Clamp(y, minY, h * 0.5f - pillH - 16f);
                        pos = new Vector2(x, y);
                        placed = true;
                    }
                    else pos = Vector2.zero;

                    if (!placed)
                    {
                        pos = WsoTheme.HudAtTop
                            ? new Vector2(0f, -h * 0.5f + 78f + pillH * 0.5f)
                            : new Vector2(0f, -h * 0.5f + (showWinch ? 80f : 56f) + pillH * 0.5f);
                    }
                    Vector2 cur = _flightCueRt.anchoredPosition;
                    float dx = pos.x - cur.x;
                    float dy = pos.y - cur.y;
                    if (dx * dx + dy * dy > 0.01f)
                        _flightCueRt.anchoredPosition = pos;
                }
                if (showCue)
                    UpdateFlightCue(cueRaw, cueLevel);
            }

            // 4. 5-Wedge Chamfered Radial Doctrine Wheel
            UpdateCursorRadiusRing(inFlight && armed && showPanel && !editorOpen && !radialOpen && !mapOpen, ac, fc);
            bool showWheel = inFlight && radialOpen && !editorOpen;
            UpdateRadialWheel(showWheel, radialHover, ru);

            // 5. World-Space Overlays (16 brackets: incoming threats, PD, jam links, outbound salvos + Priority Zone)
            bool showWorld = inFlight && !mapOpen && !editorOpen;
            if (_worldOverlayRoot != null)
            {
                if (_worldOverlayRoot.activeSelf != showWorld)
                    _worldOverlayRoot.SetActive(showWorld);
                if (showWorld)
                    UpdateWorldOverlays(fc, def, ew, ru, resupply, showResupply);
                else
                    HideSpotDots();
            }

            // 6. 3D Notch Vector, Threat Banner & 4-Corner Viewport Edge Pulse
            bool underAttack = def != null && def.UnderAttack;
            bool showThreatChrome = inFlight && !mapOpen && !editorOpen;
            UpdateThreatAndNotch(showThreatChrome, showNotch, using3DHud ? NotchDisplayMode.ArrowOnly : notchMode, underAttack, def, ru);

            // 7. Compact Live Sortie Mini-Stats & Pk% (in 3D mode UpdateTopRightStatus drives Line 2)
            if (!using3DHud && _miniStatsRoot != null)
            {
                bool showStats = inFlight && showSortieStats && !mapOpen && !editorOpen;
                if (_miniStatsRoot.activeSelf != showStats)
                    _miniStatsRoot.SetActive(showStats);
                if (showStats)
                    UpdateMiniStatsStrip(stats, fc, ru);
            }

            // 8. Combat Streak & WoT-Style Kill-Feed (borderless, toggleable in 4. SETTINGS)
            UpdateStreakAndKillFeed(inFlight && !mapOpen && !editorOpen, ru);
        }

        public static Doctrine DoctrineFromWheelVector(Vector2 v)
        {
            float a = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
            if (a >= 54f && a < 126f) return Doctrine.AirFirst;
            if (a >= -18f && a < 54f) return Doctrine.SEADFirst;
            if (a >= -90f && a < -18f) return Doctrine.HeavyFirst;
            if (a >= -162f && a < -90f) return Doctrine.Economy;
            return Doctrine.Custom;
        }

        // =====================================================================
        // Preview Showcase Mode (Menu Backdrop Verification)
        // =====================================================================
        private void ApplyPreviewState(bool ru)
        {
            // 1. Radial wheel with SEAD wedge popped outward (+10px)
            if (_wheelRoot != null)
            {
                if (!_wheelRoot.activeSelf) _wheelRoot.SetActive(true);
                _wheelAlpha = 1f;
                if (_wheelGroup != null) _wheelGroup.alpha = 1f;
                _wheelRoot.transform.localScale = Vector3.one;
                UpdateWheelVisuals(Doctrine.SEADFirst, ru, true);
            }

            // 2. Pilot-HUD-Docked Compact Callout Annunciator (mirrors real dock position)
            if (_calloutRoot != null)
            {
                if (!_calloutRoot.activeSelf) _calloutRoot.SetActive(true);
                if (_calloutGroup != null) _calloutGroup.alpha = 1f;
                _calloutRt.anchoredPosition = GetCalloutBasePos();
                _calloutRt.localScale = Vector3.one;
                _calloutBorder.color = WsoTheme.WorldAmber;
                _calloutTitle.color = WsoTheme.WorldAmber;
                _calloutTitle.text = ru ? "MAGNUM x2" : "MAGNUM x2";
                _calloutSub.text = ru ? "ARAD-116 -> РЛС 18.4k" : "ARAD-116 -> SAM 18.4k";
            }

            if (_miniStatsRoot != null)
            {
                if (!_miniStatsRoot.activeSelf) _miniStatsRoot.SetActive(true);
                _miniStatsRt.anchoredPosition = _appliedHudTop ? new Vector2(-28f, -318f) : MiniStatsPreviewPos;
                _miniStatsText.alignment = _appliedHudTop ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                _miniStatsText.color = WsoTheme.WorldBlue;
                _miniStatsText.text = ru ? "УБИТО 4 (ПВО 2 В-В 1)  |  PK 78%" : "KILLS 4 (SAM 2 AIR 1)  |  PK 78%";
            }

            // 3. Bottom-Center Combat Avionics Strip (468x34)
            Color acc = WsoTheme.GetAccentWorld(AccentPreset);
            if (_flankLeftRoot != null && _flankLeftTxt != null && _flankLeftBar != null)
            {
                _flankLeftBar.color = acc;
                if (_flankLeftIcon != null)
                {
                    _flankLeftIcon.sprite = WsoProceduralSprites.IconActFire;
                    _flankLeftIcon.color = acc;
                }
                _flankLeftTxt.color = WsoTheme.TextPrimary;
                _flankLeftTxt.text = ru ? "AGM 18\u043A" : "AGM 18k";
            }
            if (_flankRightRoot != null && _flankRightTxt != null && _flankRightBar != null)
            {
                _flankRightBar.color = WsoTheme.WorldViolet;
                if (_flankRightIcon != null)
                {
                    _flankRightIcon.sprite = WsoProceduralSprites.IconJamWave;
                    _flankRightIcon.color = WsoTheme.WorldViolet;
                }
                _flankRightTxt.color = WsoTheme.WorldViolet;
                _flankRightTxt.text = ru ? "\u0420\u042D\u0411 78%" : "JAM 78%";
            }
            if (_hudBar != null)
            {
                if (!_hudBar.activeSelf) _hudBar.SetActive(true);
                _hudLeftBar.color = acc;
                _hudArmLed.color = acc;
                _hudArmText.text = ru ? "\u0410\u041A\u0422\u0418\u0412" : "ARMED";
                _hudArmText.color = acc;
                if (_hudKey6Border != null) _hudKey6Border.color = WsoTheme.GetAccentBorder(AccentPreset);
                if (_hudKey6Txt != null) _hudKey6Txt.color = acc;

                _hudDocIcon.sprite = WsoProceduralSprites.GetCategorySprite(TargetCategory.SamRadarAA);
                _hudDocIcon.color = WsoTheme.WorldViolet;
                _hudDocText.text = HudDocShort(Doctrine.SEADFirst, ru);
                _hudDocText.color = WsoTheme.WorldViolet;

                if (_hudWpnIcon != null) _hudWpnIcon.enabled = false;
                _hudWpnText.text = ru ? "AGM-48 \u0412 \u0417\u041E\u041D\u0415" : "AGM-48 IN RANGE";
                _hudWpnText.color = WsoTheme.TextPrimary;

                SetRangeBarVisual(12f, 42f, 60f, 18.4f);

                _hudAamText.text = AamStrings[4];
                _hudAamText.color = WsoTheme.WorldBlue;

                _hudEwLabel.text = "JAM";
                _hudEwLabel.color = WsoTheme.WorldViolet;
                _hudEwFillRt.sizeDelta = new Vector2(HudEwBarW * 0.78f, 4f);
                _hudEwFillImg.color = WsoTheme.WorldViolet;
            }
        }

        private static readonly Vector2[] TagCandOffsets =
        {
            new Vector2( 23f,   0f), // 0: right of reticle (clears vanilla top/bottom text)
            new Vector2( 23f,  15f), // 1: right-up
            new Vector2( 23f, -15f), // 2: right-down
            new Vector2(-23f,   0f), // 3: left of reticle (right-aligned)
            new Vector2(  0f, -36f), // 4: centered cleanly below vanilla distance
            new Vector2(  0f,  36f)  // 5: centered cleanly above vanilla unit name
        };
        private static readonly int[] TagCandAligns = { 0, 0, 0, 1, 2, 2 };
        private static readonly Vector2[] TagCandCenters =
        {
            new Vector2( 70f,   0f),
            new Vector2( 70f,  15f),
            new Vector2( 70f, -15f),
            new Vector2(-70f,   0f),
            new Vector2(  0f, -36f),
            new Vector2(  0f,  36f)
        };

        private void SeparateTag2D(Vector2 pt, int selfReqIdx, bool allowCrowdedCollapse)
        {
            _pendingTagCrowded = false;
            int chosen = -1;
            for (int c = 0; c < TagCandOffsets.Length; c++)
            {
                Vector2 center = pt + TagCandCenters[c];
                bool collided = false;
                for (int j = 0; j < _placedTagCount; j++)
                {
                    if (Mathf.Abs(_placedTags[j].x - center.x) < 96f &&
                        Mathf.Abs(_placedTags[j].y - center.y) < 15f)
                    {
                        collided = true;
                        break;
                    }
                }
                if (!collided)
                {
                    for (int m = 0; m < _reqCount; m++)
                    {
                        if (m == selfReqIdx) continue;
                        Vector2 mp = _markerReqs[m].Pt;
                        if (Mathf.Abs(mp.x - center.x) < 38f &&
                            Mathf.Abs(mp.y - center.y) < 24f)
                        {
                            collided = true;
                            break;
                        }
                    }
                }
                if (!collided) { chosen = c; break; }
            }

            if (chosen < 0)
            {
                if (allowCrowdedCollapse)
                {
                    _pendingTagOffset = new Vector2(21f, 0f);
                    _pendingTagAlign = 0;
                    _pendingTagCrowded = true;
                    return;
                }
                // Incoming threats always stay visible: stagger vertically by index to avoid stacking.
                float ySpread = ((selfReqIdx % 3) - 1) * 18f;
                _pendingTagOffset = new Vector2(0f, -36f + ySpread);
                _pendingTagAlign = 2;
                if (_placedTagCount < PlacedTagsCap)
                    _placedTags[_placedTagCount++] = pt + _pendingTagOffset;
                return;
            }

            _pendingTagOffset = TagCandOffsets[chosen];
            _pendingTagAlign = TagCandAligns[chosen];
            if (_placedTagCount < PlacedTagsCap)
                _placedTags[_placedTagCount++] = pt + TagCandCenters[chosen];
        }

        // =====================================================================
        // Small Helpers
        // =====================================================================
        private void RetryFontIfNeeded()
        {
            if (_font != null || Time.unscaledTime < _nextFontRetry) return;
            _nextFontRetry = Time.unscaledTime + 2.0f;
            var found = WsoTheme.FindNativeFont();
            if (found == null) return;
            _font = found;
            for (int i = 0; i < _allTexts.Count; i++)
            {
                if (_allTexts[i] != null)
                    _allTexts[i].font = found;
            }
            for (int i = 0; i < BracketPoolSize; i++)
                _brackets[i].LastText = null;
        }

        private TextMeshProUGUI TrackText(TextMeshProUGUI tmp)
        {
            _allTexts.Add(tmp);
            return tmp;
        }

        private bool TryProjectToCanvas(Camera cam, Vector3 worldPos, int sw, int sh, out Vector2 localPt)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0f || sp.x < -16f || sp.x > sw + 16f || sp.y < -16f || sp.y > sh + 16f)
            {
                localPt = Vector2.zero;
                return false;
            }
            // Markers sit on the underlay world canvas (sortingOrder = -100): no vanilla-HUD
            // exclusion push is needed, they stay exactly on their real 3D world positions.
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(_worldOverlayRt, new Vector2(sp.x, sp.y), null, out localPt);
        }

        private static bool IsMapMaximized()
        {
            try { return DynamicMap.mapMaximized; }
            catch { return false; }
        }

        private static bool IsMainMenu()
        {
            try { return DynamicMap.i == null; }
            catch { return true; }
        }

        private static readonly float[] CornerSignX = { -1f, 1f, 1f, -1f };
        private static readonly float[] CornerSignY = { 1f, 1f, -1f, -1f };
        private static readonly float[] CornerRotZ = { 0f, -90f, 180f, 90f };

        private static Image[] CreateFourCornerBracket(Transform parent, Sprite cornerSp, float armSize, float halfSpan, Color col)
        {
            var corners = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var img = WsoTheme.CreateImage(parent, "C" + i, cornerSp, col);
                img.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                corners[i] = img;
            }
            PositionFourCornerBracket(corners, halfSpan, halfSpan, armSize);
            return corners;
        }

        // Symmetric center pivot: -90/180/90 rotations never swing corners inward into a double-box.
        // Shared by standard squares and wide convoy boxes (dirty-checked, zero per-frame allocation).
        private static void PositionFourCornerBracket(Image[] corners, float halfSpanX, float halfSpanY, float armSize)
        {
            if (corners == null || corners.Length < 4) return;
            // Sprite corner sits at 0.24*size + half thickness from the edge => 0.235*armSize from quad center.
            float inset = armSize * 0.235f;
            for (int i = 0; i < 4; i++)
            {
                var c = corners[i];
                if (c == null) continue;
                var rt = c.rectTransform;
                if (rt.pivot != new Vector2(0.5f, 0.5f)) rt.pivot = new Vector2(0.5f, 0.5f);
                Vector2 pos = new Vector2(CornerSignX[i] * (halfSpanX - inset), CornerSignY[i] * (halfSpanY - inset));
                Vector2 sz = new Vector2(armSize, armSize);
                Quaternion rot = Quaternion.Euler(0f, 0f, CornerRotZ[i]);
                if (rt.anchoredPosition != pos) rt.anchoredPosition = pos;
                if (rt.sizeDelta != sz) rt.sizeDelta = sz;
                if (rt.localRotation != rot) rt.localRotation = rot;
            }
        }

        private static void CreateHudDivider(Transform parent, float x)
        {
            var d = WsoTheme.CreateImage(parent, "Div_" + (int)x, WsoProceduralSprites.Solid, WsoTheme.Hairline);
            WsoTheme.SetRect(d.rectTransform, x, 6f, 1f, 22f);
        }

        private static void ApplyCrispButtonColors(Button btn)
        {
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.18f, 1.15f, 1f);
            cb.pressedColor = new Color(0.84f, 0.92f, 0.88f, 1f);
            cb.selectedColor = Color.white;
            cb.fadeDuration = WsoTheme.DurPress;
            btn.colors = cb;
        }

        private static void StretchFill(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
        }

        private static int ClassifyStatusColor(string status, bool armed)
        {
            if (!armed) return 1;
            if (status.IndexOf("WINCHESTER", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("\u041F\u0423\u0421\u0422", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("RADAR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("\u0420\u0410\u0414\u0410\u0420", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2;
            if (status.IndexOf("HOLD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("OUT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("ALIGN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("NEED", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("TERRAIN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("\u0416\u0414\u0423", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("\u0414\u041E\u0412\u0415\u0420", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("\u0425\u041E\u041B\u041C", StringComparison.OrdinalIgnoreCase) >= 0)
                return 1;
            return 0;
        }

        private static Color CalloutAccent(CalloutKind kind)
        {
            switch (kind)
            {
                case CalloutKind.Alert:
                case CalloutKind.LastStand:
                    return WsoTheme.WorldCrimson;
                case CalloutKind.Jam:
                case CalloutKind.Notched:
                case CalloutKind.LowPower:
                    return WsoTheme.WorldViolet;
                case CalloutKind.Launch:
                    return WsoTheme.WorldAmber;
                case CalloutKind.Winchester:
                    // Out-of-ammo notice is red so it reads as an alarm over the pilot's own labels.
                    return WsoTheme.WorldCrimson;
                case CalloutKind.ThreatEvaded:
                case CalloutKind.Rearmed:
                    return WsoTheme.WorldBlue;
                default:
                    return WsoTheme.WorldPhosphor;
            }
        }

        private static Color DoctrineAccent(Doctrine d)
        {
            switch (d)
            {
                case Doctrine.AirFirst:   return WsoTheme.WorldBlue;
                case Doctrine.SEADFirst:  return WsoTheme.WorldViolet;
                case Doctrine.HeavyFirst: return WsoTheme.WorldAmber;
                case Doctrine.Economy:    return WsoTheme.WorldPhosphor;
                case Doctrine.Custom:     return WsoTheme.WorldAmber;
                default:                  return WsoTheme.WorldPhosphor;
            }
        }

        private static TargetCategory CategoryForDoctrine(Doctrine d)
        {
            switch (d)
            {
                case Doctrine.SEADFirst:  return TargetCategory.SamRadarAA;
                case Doctrine.HeavyFirst: return TargetCategory.HeavyArmor;
                case Doctrine.Economy:    return TargetCategory.LightArtillery;
                case Doctrine.Custom:     return TargetCategory.ProductionBuilding;
                default:                  return TargetCategory.Aircraft;
            }
        }

        private static string HudDocShort(Doctrine d, bool ru)
        {
            if (WsoTheme.PlainLabels)
            {
                switch (d)
                {
                    case Doctrine.SEADFirst:  return ru ? "\u041F\u0412\u041E" : "ANTI-AA";
                    case Doctrine.HeavyFirst: return ru ? "\u0422\u0410\u041D\u041A\u0418" : "TANKS";
                    case Doctrine.Economy:    return ru ? "\u042D\u041A\u041E\u041D" : "SAVE";
                    case Doctrine.Custom:     return ru ? "\u0421\u0412\u041E\u0419" : "MY";
                    default:                  return ru ? "\u0410\u0412\u0418\u0410" : "PLANES";
                }
            }
            switch (d)
            {
                case Doctrine.SEADFirst:  return ru ? "\u041F\u0412\u041E" : "SEAD";
                case Doctrine.HeavyFirst: return ru ? "\u0411\u0420\u041E\u041D" : "HEAVY";
                case Doctrine.Economy:    return ru ? "\u042D\u041A\u041E\u041D" : "ECON";
                case Doctrine.Custom:     return ru ? "\u0421\u0412\u041E\u042F" : "CUSTOM";
                default:                  return ru ? "\u0412\u041E\u0417\u0414" : "AIR";
            }
        }

        private static string WheelDocLabel(Doctrine d, bool ru)
        {
            if (WsoTheme.PlainLabels)
            {
                switch (d)
                {
                    case Doctrine.SEADFirst:  return ru ? "\u041F\u0420\u041E\u0422.\u041F\u0412\u041E" : "ANTI-AA";
                    case Doctrine.HeavyFirst: return ru ? "\u0422\u0410\u041D\u041A\u0418" : "TANKS";
                    case Doctrine.Economy:    return ru ? "\u042D\u041A\u041E\u041D\u041E\u041C" : "SAVE";
                    case Doctrine.Custom:     return ru ? "\u0421\u0412\u041E\u0419" : "MY LIST";
                    default:                  return ru ? "\u0410\u0412\u0418\u0410" : "PLANES";
                }
            }
            switch (d)
            {
                case Doctrine.SEADFirst:  return ru ? "\u041F\u0412\u041E" : "SEAD";
                case Doctrine.HeavyFirst: return ru ? "\u0411\u0420\u041E\u041D\u042F" : "HEAVY";
                case Doctrine.Economy:    return ru ? "\u042D\u041A\u041E\u041D\u041E\u041C" : "ECON";
                case Doctrine.Custom:     return ru ? "\u0421\u0412\u041E\u042F" : "CUSTOM";
                default:                  return ru ? "\u0412\u041E\u0417\u0414\u0423\u0425" : "AIR";
            }
        }

        private Vector2 GetCalloutBasePos()
        {
            if (_appliedHudTop)
                return _previewMode ? new Vector2(-28f, -284f) : new Vector2(-14f, -190f);
            return CalloutFlightPos;
        }

        private void ApplyHudDockLayout(bool top)
        {
            if (_hudLayoutInit && _appliedHudTop == top && _appliedPreviewLayout == _previewMode) return;
            _hudLayoutInit = true;
            _appliedHudTop = top;
            _appliedPreviewLayout = _previewMode;

            if (_hudBar != null)
            {
                var rt = _hudBar.GetComponent<RectTransform>();
                if (top)
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = _previewMode ? new Vector2(-28f, -245f) : new Vector2(-14f, -152f);
                }
                else
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                    rt.pivot = new Vector2(0.5f, 0f);
                    rt.anchoredPosition = new Vector2(0f, 18f);
                }
            }
            if (_hudBarFillImg != null)
            {
                _hudBarFillImg.color = new Color(WsoTheme.HudGlass.r, WsoTheme.HudGlass.g, WsoTheme.HudGlass.b, top ? 0.50f : 0.72f);
            }
            if (_winchBadge != null)
            {
                var rt = _winchBadge.GetComponent<RectTransform>();
                if (top)
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = new Vector2(-14f, -186f);
                }
                else
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                    rt.pivot = new Vector2(0.5f, 0f);
                    rt.anchoredPosition = new Vector2(0f, 56f);
                }
            }
            if (_threatBanner != null)
            {
                var rt = _threatBanner.GetComponent<RectTransform>();
                if (top)
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
                    rt.pivot = new Vector2(0f, 0.5f);
                    rt.anchoredPosition = new Vector2(16f, -148f);
                }
                else
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                    rt.pivot = new Vector2(1f, 0f);
                    rt.anchoredPosition = new Vector2(-253f, 22f);
                }
            }
            if (_threatBannerBorder != null)
            {
                var tbAccRt = _threatBannerBorder.rectTransform;
                if (top)
                {
                    tbAccRt.anchorMin = new Vector2(0f, 0f);
                    tbAccRt.anchorMax = new Vector2(0f, 1f);
                    tbAccRt.pivot = new Vector2(0f, 0.5f);
                }
                else
                {
                    tbAccRt.anchorMin = new Vector2(1f, 0f);
                    tbAccRt.anchorMax = new Vector2(1f, 1f);
                    tbAccRt.pivot = new Vector2(1f, 0.5f);
                }
                tbAccRt.anchoredPosition = Vector2.zero;
                tbAccRt.sizeDelta = new Vector2(2f, 0f);
            }
            if (_threatBannerText != null)
            {
                _threatBannerText.alignment = top ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
                StretchFill(_threatBannerText.rectTransform, top ? 8f : 0f, 0f, top ? 0f : -8f, 0f);
            }
            if (_calloutRt != null)
            {
                if (top)
                {
                    _calloutRt.anchorMin = _calloutRt.anchorMax = new Vector2(1f, 1f);
                    _calloutRt.pivot = new Vector2(1f, 1f);
                }
                else
                {
                    _calloutRt.anchorMin = _calloutRt.anchorMax = new Vector2(0.5f, 0f);
                    _calloutRt.pivot = new Vector2(0f, 0f);
                }
                _calloutRt.anchoredPosition = GetCalloutBasePos();
            }
            if (_flankRightRoot != null)
            {
                var rt = _flankRightRoot.GetComponent<RectTransform>();
                bool borderlessTop = top && !_previewMode;
                if (borderlessTop)
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = new Vector2(-14f, -152f);
                    rt.sizeDelta = new Vector2(340f, 20f);
                }
                else
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(0.614f, 0.395f);
                    rt.pivot = new Vector2(0f, 0.5f);
                    rt.anchoredPosition = Vector2.zero;
                    rt.sizeDelta = new Vector2(126f, 24f);
                }
                if (_flankRightGlass != null) _flankRightGlass.enabled = !borderlessTop;
                if (_flankRightBar != null) _flankRightBar.enabled = !borderlessTop;
                if (_flankRightIcon != null) _flankRightIcon.enabled = !borderlessTop;
                if (_flankRightTxt != null)
                {
                    _flankRightTxt.fontSize = borderlessTop ? 13f : WsoTheme.FontMicro;
                    _flankRightTxt.alignment = borderlessTop ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                    StretchFill(_flankRightTxt.rectTransform, borderlessTop ? 0f : 29f, 0f, borderlessTop ? 0f : -6f, 0f);
                }
            }
            if (_miniStatsRt != null)
            {
                bool borderlessTop = top && !_previewMode;
                if (_miniStatsText != null)
                    _miniStatsText.fontSize = borderlessTop ? 12f : WsoTheme.FontMicro;
                if (top)
                {
                    _miniStatsRt.anchorMin = _miniStatsRt.anchorMax = new Vector2(1f, 1f);
                    _miniStatsRt.pivot = new Vector2(1f, 1f);
                    _miniStatsRt.anchoredPosition = _previewMode ? new Vector2(-28f, -318f) : new Vector2(-14f, -174f);
                    _miniStatsRt.sizeDelta = borderlessTop ? new Vector2(360f, 18f) : new Vector2(330f, 18f);
                }
                else
                {
                    _miniStatsRt.anchorMin = _miniStatsRt.anchorMax = new Vector2(0.5f, 0f);
                    _miniStatsRt.pivot = new Vector2(0f, 0f);
                    _miniStatsRt.anchoredPosition = MiniStatsFlightPos;
                    _miniStatsRt.sizeDelta = new Vector2(330f, 18f);
                }
                if (_miniStatsGlass != null) _miniStatsGlass.enabled = !borderlessTop;
            }
            if (_miniStatsText != null)
                _miniStatsText.alignment = top ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
        }

        private static string WheelDocHint(Doctrine d, bool ru)
        {
            switch (d)
            {
                case Doctrine.SEADFirst:  return ru ? "\u0417\u0420\u041A" : "SAMS";
                case Doctrine.HeavyFirst: return ru ? "\u0422\u0410\u041D\u041A\u0418" : "ARMOR";
                case Doctrine.Economy:    return ru ? "\u0411\u0415\u0420\u0415\u0427\u042C" : "SAVE";
                case Doctrine.Custom:     return ru ? "\u0421\u0412\u041E\u0419" : "YOURS";
                default:                  return ru ? "\u0410\u0412\u0418\u0410" : "JETS";
            }
        }

        private static string DoctrineRoleLine(Doctrine d, bool ru)
        {
            if (WsoTheme.PlainLabels)
            {
                switch (d)
                {
                    case Doctrine.SEADFirst:  return ru ? "\u041F\u0412\u041E // \u0420\u0410\u0414\u0410\u0420\u042B" : "ANTI-AA // KILL RADARS";
                    case Doctrine.HeavyFirst: return ru ? "\u0422\u0410\u041D\u041A\u0418 // \u0422\u042F\u0416\u0415\u041B\u042B\u0415" : "TANKS // HEAVY UNITS";
                    case Doctrine.Economy:    return ru ? "\u042D\u041A\u041E\u041D // \u0411\u0415\u0420\u0415\u0427\u042C \u0411\u041A" : "SAVE // CONSERVE AMMO";
                    case Doctrine.Custom:     return ru ? "\u0421\u0412\u041E\u0419 // \u0412\u0420\u0423\u0427\u041D\u0423\u042E" : "MY LIST // MANUAL";
                    default:                  return ru ? "\u0410\u0412\u0418\u0410 // \u0421\u0410\u041C\u041E\u041B\u0401\u0422\u042B" : "PLANES // AIR FIRST";
                }
            }
            switch (d)
            {
                case Doctrine.SEADFirst:  return ru ? "\u041F\u0412\u041E // \u041F\u041E\u0414\u0410\u0412\u041B\u0415\u041D\u0418\u0415" : "SEAD // HUNT SAMS";
                case Doctrine.HeavyFirst: return ru ? "\u0411\u0420\u041E\u041D // \u0422\u042F\u0416\u0415\u041B\u042B\u0415" : "HEAVY // ARMOR";
                case Doctrine.Economy:    return ru ? "\u042D\u041A\u041E\u041D // \u042D\u041A\u041E\u041D\u041E\u041C\u0418\u042F" : "ECON // SAVE AMMO";
                case Doctrine.Custom:     return ru ? "\u0421\u0412\u041E\u042F // \u0412\u0420\u0423\u0427\u041D\u0423\u042E" : "CUSTOM // MANUAL";
                default:                  return ru ? "\u0412\u041E\u0417\u0414 // \u041F\u0415\u0420\u0415\u0425\u0412\u0410\u0422" : "AIR // INTERCEPT";
            }
        }
    }
}
