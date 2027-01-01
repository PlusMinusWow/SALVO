using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace SALVO
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class SalvoPlugin : BaseUnityPlugin
    {
        public const string PluginGuid    = "salvo.nuclearoption";
        public const string PluginName    = WsoTheme.BrandName;
        public const string PluginVersion = "1.0.8";

        internal static new ManualLogSource Logger;

        // Default local data directory inside the mod's own plugin folder (<mod folder>/data).
        internal static string GetModDataDir()
        {
            string modDir = null;
            try
            {
                string loc = typeof(SalvoPlugin).Assembly.Location;
                if (!string.IsNullOrWhiteSpace(loc))
                    modDir = Path.GetDirectoryName(loc);
            }
            catch { }
            if (string.IsNullOrWhiteSpace(modDir))
                modDir = Path.Combine(BepInEx.Paths.PluginPath, "SALVO");
            string dir = Path.Combine(modDir, "data");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        private ConfigEntry<bool>             _enabled;
        private ConfigEntry<bool>             _wsoArmed;
        private ConfigEntry<bool>             _allowMpClientActive;
        private ConfigEntry<Language>         _language;
        private ConfigEntry<Doctrine>         _doctrine;
        private ConfigEntry<string>           _activePreset;
        private ConfigEntry<float>            _engageRange;
        private ConfigEntry<float>            _thinkInterval;
        private ConfigEntry<int>              _reserveAam;
        private ConfigEntry<int>              _aaSalvoBonus;
        private ConfigEntry<float>            _priorityZoneRadius;
        private ConfigEntry<bool>             _autoFlares;
        private ConfigEntry<bool>             _autoJammer;
        private ConfigEntry<bool>             _autoLaserPd;
        private ConfigEntry<bool>             _autoJamPod;
        private ConfigEntry<bool>             _showNotchArrow;
        private ConfigEntry<bool>             _showResupply;
        private ConfigEntry<float>            _resupplyThreshold;
        private ConfigEntry<bool>             _showMapAaRings;
        private ConfigEntry<bool>             _autoThrottleIr;
        private ConfigEntry<bool>             _mfdExportEnabled;
        private ConfigEntry<FlareProfile>     _flareProfile;
        private ConfigEntry<LaserPriorityMode> _laserPriority;
        private ConfigEntry<AamInterceptMode> _aamIntercept;
        private ConfigEntry<EcmWindowProfile> _ecmWindowProfile;
        private ConfigEntry<bool>             _laserOffensiveBurn;
        private ConfigEntry<JamPodScope>      _jamPodScope;
        private ConfigEntry<AaRingsMode>      _aaRingsMode;
        private ConfigEntry<NotchDisplayMode> _notchDisplayMode;
        private ConfigEntry<SelfLearnApplyMode> _selfLearnApplyMode;
        private ConfigEntry<MarkerReticleStyle> _reticleStyle;
        private ConfigEntry<HudAccentPreset>  _accentPreset;
        private ConfigEntry<bool>             _plainLabels;
        private ConfigEntry<bool>             _hudAtTop;
        private ConfigEntry<bool>             _showCombatStreak;
        private ConfigEntry<bool>             _showKillFeed;
        private ConfigEntry<bool>             _hideVanillaKillFeed;
        private ConfigEntry<int>              _mfdScale;
        private ConfigEntry<bool>             _tutorialCompleted;
        private ConfigEntry<bool>             _showPanel;
        private ConfigEntry<bool>             _hideHud;
        private ConfigEntry<bool>             _showSortieStats;
        private ConfigEntry<bool>             _hudEffects;
        private ConfigEntry<bool>             _audioEnabled;
        private ConfigEntry<float>            _audioVolume;
        private ConfigEntry<AudioSoundPack>   _audioSoundPack;
        private ConfigEntry<bool>             _logDecisions;
        private ConfigEntry<bool>             _recordTelemetry;
        private ConfigEntry<bool>             _forceAllowTelemetry;
        private ConfigEntry<bool>             _flightRecorderCfg;
        private ConfigEntry<bool>             _adaptiveLearning;
        private ConfigEntry<KeyboardShortcut> _armedKey;
        private ConfigEntry<KeyboardShortcut> _wheelKey;
        private ConfigEntry<KeyboardShortcut> _cycleKey;
        private ConfigEntry<KeyboardShortcut> _zoneKey;
        private ConfigEntry<KeyboardShortcut> _editorKey;
        private ConfigEntry<KeyboardShortcut> _hideHudKey;

        private WsoDoctrineStore _store;
        private WsoFireControl _fireControl;
        private WsoDefense _defense;
        private WsoEnergyEW _energyEw;
        private WsoResupply _resupply;
        private WsoMapOverlay _mapOverlay;
        private WsoAdvisor _advisor;
        private WsoTelemetry _telemetry;
        private WsoFlightRecorder _flightRecorder;
        private WsoAdaptiveLearner _learner;
        private WsoPilotStats _pilotStats;
        private WsoNativeUI _nativeUi;
        private WsoMfdCompanionServer _companion;
#if SALVO_DIAG
        private readonly WsoDiagnostics _diag = new WsoDiagnostics();
#endif

        private Aircraft _local;
        private bool _armed;
        private object _missionRef;
        private float _nextThink;

        // Radial wheel state
        private bool _radialOpen;
        private bool _radialMoved;
        private Vector2 _radialDelta;
        private Doctrine _radialHover;

        // Native MFD Editor state (uGUI backdrop natively blocks click-through!)
        private bool _editorOpen;
        private bool _editorHadCursorFlag;
        private bool _cursorFlagWarned;
        private bool _updateErrorLogged;
        private bool _disabledUiCleared;
        private float _nextCrippledGunCheck;
        private bool _zoneAdjusting;
        private float _lastZoneScrollCallout;
        private Aircraft _mfdLastAc;
        private bool _mfdLastMpClient;
        private Language _mfdLastLang;
        private HudAccentPreset _mfdLastAccent;
        private bool _mfdLastPlainLabels;
        private bool _mfdLastHudAtTop;
        private MarkerReticleStyle _mfdLastReticle;
        private string _mfdLastPreset = "";

        // Rewired key conflict check
        private readonly HashSet<KeyCode> _gameKeys = new HashSet<KeyCode>();
        private float _nextKeyCheck;
        private bool _keyMapLogged;

        private void Awake()
        {
            Logger = base.Logger;

            _enabled            = Config.Bind("General", "Enabled", true, "Master switch.");
            _wsoArmed           = Config.Bind("General", "WsoArmed", true, "Remember WSO ARMED / SAFE state across sorties and game restarts (still stays safe on the ground < 4 m AGL and passive in MP client mode).");
            _allowMpClientActive = Config.Bind("Multiplayer", "AllowClientActiveMode", false, "F1-only option: allow active WSO automation (fire control, flares, jammer, auto-throttle, Laser PD) when joined as a multiplayer client. Disabled by default (passive read-only). Note: JammingPod.FixedUpdate is server-side in base Nuclear Option.");
            _armed              = _wsoArmed.Value;
            _language           = Config.Bind("General", "Language", Language.English, "Overlay language. English is default; Russian available.");
            _doctrine           = Config.Bind("General", "Doctrine", Doctrine.AirFirst, "Active targeting doctrine.");
            _activePreset       = Config.Bind("General", "ActivePreset", "AirFirst", "Active weapon range preset (built-in doctrine or custom profile).");
            _engageRange        = Config.Bind("General", "EngageRange", 300000f, new ConfigDescription("Maximum target engagement range (metres).", new AcceptableValueRange<float>(1000f, 500000f)));
            _thinkInterval      = Config.Bind("General", "ThinkInterval", 0.35f, new ConfigDescription("Seconds between fire-control evaluations.", new AcceptableValueRange<float>(0.1f, 2f)));
            _showPanel          = Config.Bind("General", "ShowPanel", true, "Show compact tactical HUD strip.");
            _hideHud            = Config.Bind("General", "HideHud", false, "Hide the entire SALVO interface (all HUD visuals). Mod logic keeps running; same as HIDE INTERFACE in the MFD top menu.");
            _showSortieStats    = Config.Bind("General", "ShowSortieStats", true, "Show compact live sortie kills & Pk% strip near the pilot HUD.");
            _mfdExportEnabled   = Config.Bind("General", "MfdExportEnabled", false, "Enable opt-in localhost-only (127.0.0.1:7842) 2nd-screen / hardware MFD web mirror.");
            _hudEffects         = Config.Bind("General", "HudEffects", true, "Enable alive cockpit animations, radar sweep, 3D lock snap-in & launch pulses.");
            _audioEnabled       = Config.Bind("Audio",   "AudioEnabled", true, "Play procedural avionics audio feedback cues.");
            _audioVolume        = Config.Bind("Audio",   "AudioVolume", 0.70f, new ConfigDescription("Procedural avionics audio volume (0..1).", new AcceptableValueRange<float>(0f, 1f)));
            _audioSoundPack     = Config.Bind("Audio",   "SoundPack", AudioSoundPack.Tactical, "Procedural avionics sound pack (Tactical / AceCombat / Analog).");
            _logDecisions       = Config.Bind("Debug",   "LogDecisions", false, "Log fire decisions to BepInEx log (off by default: verbose).");
            _recordTelemetry    = Config.Bind("Telemetry", "RecordCombatTelemetry", true, "Record native global missile/bomb outcomes to Documents/SALVO/combat_telemetry.csv (100% vanilla only).");
            _forceAllowTelemetry = Config.Bind("Telemetry", "ForceAllowTelemetry", false, "Override mod/mission vanilla checks and force combat telemetry recording (tagged FORCED in CSV).");
            _flightRecorderCfg = Config.Bind("Telemetry", "FlightRecorder", true, "Black-box flight recorder: 4 Hz aircraft/decision timeline to Documents/SALVO/flight_recorder.csv for reconstruction.");
            _adaptiveLearning   = Config.Bind("Tactics",   "AdaptiveSelfLearning", true, "Adapt salvo sizes & launch angles live from combat outcomes and save personal profile.");

            _reserveAam         = Config.Bind("Tactics", "ReserveAam", 0, new ConfigDescription("Pure air-to-air missiles kept in reserve for incoming missiles.", new AcceptableValueRange<int>(0, 12)));
            _aaSalvoBonus       = Config.Bind("Tactics", "AASalvoBonus", 1, new ConfigDescription("Extra missiles allowed in flight against AA/SAM/Ships.", new AcceptableValueRange<int>(0, 3)));
            _priorityZoneRadius = Config.Bind("Tactics", "PriorityZoneRadius", 4000f, new ConfigDescription("Priority zone radius (metres).", new AcceptableValueRange<float>(1000f, 15000f)));

            _autoFlares         = Config.Bind("Defense", "AutoFlares", true, "Automatically deploy flares against incoming IR missiles.");
            _autoThrottleIr     = Config.Bind("Defense", "AutoThrottleIr", true, "Automatically cut throttle to 0% while an IR missile is closing in (>65 m AGL), then restore previous throttle.");
            _autoJammer         = Config.Bind("Defense", "AutoJammer", true, "Automatically activate notch radar jammer (up to 26 km).");
            _autoLaserPd        = Config.Bind("Defense", "AutoLaserPD", true, "Automatically intercept threats, nukes & allied-bound missiles with aircraft lasers (conserves battery).");
            _autoJamPod         = Config.Bind("Defense", "AutoJamPod", true, "Automatically hold offensive EW jamming pods onto enemy SAM/radar shooters.");
            _showNotchArrow     = Config.Bind("Defense", "ShowNotchArrow", true, "Show 3D camera-aware red notch arrow.");

            _showResupply       = Config.Bind("Resupply", "ShowResupplyMarkers", true, "Highlight friendly units needing ammo/resupply.");
            _resupplyThreshold  = Config.Bind("Resupply", "ResupplyAmmoThreshold", 0.50f, new ConfigDescription("Ammo ratio threshold for resupply.", new AcceptableValueRange<float>(0.1f, 0.9f)));

            _showMapAaRings     = Config.Bind("Map", "ShowEnemyAARings", true, "Show enemy SAM/AA weapon range rings on minimap and 2D map.");

            _flareProfile       = Config.Bind("Defense", "FlareProfile", FlareProfile.Balanced, "IR flare cadence profile (Conservative / Balanced / Aggressive).");
            _laserPriority      = Config.Bind("Defense", "LaserPriority", LaserPriorityMode.SelfFirst, "Laser PD target priority (SelfFirst / AlliesFirst / Balanced).");
            _aamIntercept       = Config.Bind("Defense", "AamIntercept", AamInterceptMode.Auto, "AAM incoming-missile intercept mode (Auto / SelfOnly / AlliesAndSelf / Off).");
            _ecmWindowProfile   = Config.Bind("Defense", "EcmWindowProfile", EcmWindowProfile.Balanced, "ECM notch firing window (Earlier / Balanced / Later).");
            _laserOffensiveBurn = Config.Bind("Defense", "LaserOffensiveBurn", true, "Allow safe Tier-4 laser burn against enemy aircraft at >= 15 MJ.");
            _jamPodScope        = Config.Bind("Defense", "JamPodScope", JamPodScope.AllRadars, "Offensive jam pod target scope (SelfOnly / AlliesAndSelf / AllRadars).");
            _aaRingsMode        = Config.Bind("Map", "AaRingsMode", AaRingsMode.AllWithHeat, "Map threat overlay mode (SamOnly / SamAndAa / AllWithHeat).");
            _notchDisplayMode   = Config.Bind("Defense", "NotchDisplayMode", NotchDisplayMode.ArrowAndBanner, "3D notch display mode (ArrowAndBanner / ArrowOnly / BannerOnly).");
            _selfLearnApplyMode = Config.Bind("Tactics", "SelfLearnApplyMode", SelfLearnApplyMode.All, "What adaptive learning applies (All / SalvoOnly / AngleOnly / Observe).");
            _reticleStyle       = Config.Bind("Visual",  "MarkerReticle", MarkerReticleStyle.Brackets, "World target marker style (Brackets / AceBox / Triangle / Diamond).");
            _accentPreset       = Config.Bind("Visual",  "HudAccent", HudAccentPreset.Phosphor, "UI accent token preset (Phosphor / Amber / IceBlue / Crimson / Violet).");
            _plainLabels        = Config.Bind("Visual",  "PlainLabels", false, "Use plain labels instead of military terms (EN/RU).");
            _hudAtTop           = Config.Bind("Visual",  "HudAtTop", true, "Place combat HUD strip near upper eye-line instead of bottom edge.");
            _showCombatStreak   = Config.Bind("Visual",  "ShowCombatStreak", true, "Show borderless combat streak rank & decay bar under CAPACITOR.");
            _showKillFeed       = Config.Bind("Visual",  "ShowKillFeed", true, "Show compact kill-feed right of minimap.");
            _hideVanillaKillFeed = Config.Bind("Visual", "HideVanillaKillFeed", false, "Hide Nuclear Option's built-in kill-feed lines (keeps chat & objectives intact).");
            _mfdScale           = Config.Bind("Visual",  "MfdScale", 100, new ConfigDescription("MFD interface scale percent (80-120).", new AcceptableValueRange<int>(80, 120)));
            _tutorialCompleted  = Config.Bind("General", "TutorialCompleted", false, "True once the quick 5-step onboarding tour has been completed or skipped.");
            WsoTheme.CurrentAccent = _accentPreset.Value;
            WsoTheme.PlainLabels = _plainLabels.Value;
            WsoTheme.HudAtTop = _hudAtTop.Value;

            _armedKey           = Config.Bind("Keys", "ArmedKey", new KeyboardShortcut(KeyCode.Alpha2), "Toggle ARMED / SAFE.");
            _wheelKey           = Config.Bind("Keys", "DoctrineWheelKey", new KeyboardShortcut(KeyCode.Alpha3), "Hold to open radial doctrine wheel.");
            _cycleKey           = Config.Bind("Keys", "NextDoctrineKey", new KeyboardShortcut(KeyCode.Alpha4), "Cycle doctrine.");
            _zoneKey            = Config.Bind("Keys", "PriorityZoneKey", new KeyboardShortcut(KeyCode.Alpha5), "Set Priority Zone at map cursor / look point; Shift+5 clears.");
            _editorKey          = Config.Bind("Keys", "EditorKey", new KeyboardShortcut(KeyCode.Alpha6), $"Open / close {WsoTheme.BrandName} Tactical MFD.");
            _hideHudKey         = Config.Bind("Keys", "HideHudKey", new KeyboardShortcut(KeyCode.Alpha7), "Hide / show the whole SALVO interface.");

            // Old 60 km default silently blocked 100-300 km weapons; migrate it once.
            if (Mathf.Abs(_engageRange.Value - 60000f) < 0.5f)
            {
                _engageRange.Value = 300000f;
                Logger.LogInfo("[SALVO] EngageRange migrated 60 km -> 300 km for long-range weapons.");
            }

            try
            {
                _store       = new WsoDoctrineStore();
                bool presetValid = false;
                var knownPresets = _store.GetAllPresetIds();
                for (int i = 0; i < knownPresets.Count; i++)
                    if (string.Equals(knownPresets[i], _activePreset.Value, StringComparison.OrdinalIgnoreCase)) { presetValid = true; break; }
                if (!presetValid)
                    _activePreset.Value = _doctrine.Value.ToString();
                else if (!WsoDoctrineStore.IsBuiltInPreset(_activePreset.Value))
                    _doctrine.Value = Doctrine.Custom;

                _fireControl = new WsoFireControl
                {
                    PriorityZoneRadius = _priorityZoneRadius.Value,
                    ResolveAimDirection = WsoCombatHud.ResolveAimDirection
                };
                WsoFireControl.LogReflectionHealth();
                _defense     = new WsoDefense();
                _energyEw    = new WsoEnergyEW();
                _energyEw.OnLaserKill += (ownerAc, victim, wpn) => _learner?.NotifyDirectPlayerKill(ownerAc, victim, wpn, false);
                _resupply    = new WsoResupply();
                _mapOverlay  = new WsoMapOverlay();
                _advisor     = new WsoAdvisor();
                _telemetry   = new WsoTelemetry { ForceAllow = _forceAllowTelemetry.Value };
                _flightRecorder = new WsoFlightRecorder(_flightRecorderCfg.Value);
                _learner     = new WsoAdaptiveLearner();
                _pilotStats  = new WsoPilotStats();
                _pilotStats.OnPlayerKill += ev => _nativeUi?.NotifyKill(ev);
                _learner.PilotStats = _pilotStats;
                _nativeUi    = new WsoNativeUI
                {
                    OnOpenEditor = OpenEditor,
                    OnCloseEditor = CloseEditor,
                    GetAircraft = () => _local,
                    GetIsMpClient = () => IsMpPassive(_local),
                    GetDoctrine = () => _doctrine.Value,
                    SetDoctrine = d => { _doctrine.Value = d; _activePreset.Value = d.ToString(); },
                    GetActivePreset = () => _activePreset.Value,
                    SetActivePreset = ApplyPreset,
                    GetLanguage = () => _language.Value,
                    SetLanguage = l => _language.Value = l,
                    GetStore = () => _store,
                    GetFireControl = () => _fireControl,
                    GetAdvisor = () => _advisor,
                    GetTelemetry = () => _telemetry,
                    GetRecordTelemetry = () => _recordTelemetry.Value,
                    SetRecordTelemetry = v => _recordTelemetry.Value = v,
                    GetForceAllowTelemetry = () => _forceAllowTelemetry.Value,
                    SetForceAllowTelemetry = v =>
                    {
                        _forceAllowTelemetry.Value = v;
                        if (_telemetry != null)
                        {
                            _telemetry.ForceAllow = v;
                            _telemetry.ForceReauditMods();
                        }
                    },
                    GetLearner = () => _learner,
                    GetPilotStats = () => _pilotStats,
                    GetShowSortieStats = () => _showSortieStats.Value,
                    SetShowSortieStats = v => _showSortieStats.Value = v,
                    GetAdaptiveLearning = () => _adaptiveLearning.Value,
                    SetAdaptiveLearning = v => _adaptiveLearning.Value = v,
                    GetAutoFlares = () => _autoFlares.Value,
                    SetAutoFlares = v => _autoFlares.Value = v,
                    GetAutoJammer = () => _autoJammer.Value,
                    SetAutoJammer = v => _autoJammer.Value = v,
                    GetAutoLaserPd = () => _autoLaserPd.Value,
                    SetAutoLaserPd = v => _autoLaserPd.Value = v,
                    GetAutoJamPod = () => _autoJamPod.Value,
                    SetAutoJamPod = v => _autoJamPod.Value = v,
                    GetEnergyEw = () => _energyEw,
                    GetHideHud = () => _hideHud.Value,
                    SetHideHud = v => { _hideHud.Value = v; try { Config.Save(); } catch { } },
                    GetShowNotch = () => _showNotchArrow.Value,
                    SetShowNotch = v => _showNotchArrow.Value = v,
                    GetShowResupply = () => _showResupply.Value,
                    SetShowResupply = v => _showResupply.Value = v,
                    GetResupply = () => _resupply,
                    GetShowAaRings = () => _showMapAaRings.Value,
                    SetShowAaRings = v => _showMapAaRings.Value = v,
                    GetReserveAam = () => _reserveAam.Value,
                    SetReserveAam = v => _reserveAam.Value = v,
                    GetMfdScale = () => _mfdScale.Value,
                    SetMfdScale = v => _mfdScale.Value = Mathf.Clamp(v, 80, 120),
                    GetAaSalvoBonus = () => _aaSalvoBonus.Value,
                    SetAaSalvoBonus = v => _aaSalvoBonus.Value = v,
                    GetZoneRadius = () => _priorityZoneRadius.Value,
                    SetZoneRadius = v => { _priorityZoneRadius.Value = v; _fireControl.PriorityZoneRadius = v; },
                    GetAudioEnabled = () => _audioEnabled.Value,
                    SetAudioEnabled = v => _audioEnabled.Value = v,
                    GetAudioVolume = () => _audioVolume.Value,
                    SetAudioVolume = v => _audioVolume.Value = Mathf.Clamp01(v),
                    GetAudioSoundPack = () => _audioSoundPack.Value,
                    SetAudioSoundPack = v => _audioSoundPack.Value = v,
                    GetHudEffects = () => _hudEffects.Value,
                    SetHudEffects = v => _hudEffects.Value = v,
                    GetFlareProfile = () => _flareProfile.Value,
                    SetFlareProfile = v => _flareProfile.Value = v,
                    GetAutoThrottleIr = () => _autoThrottleIr.Value,
                    SetAutoThrottleIr = v => _autoThrottleIr.Value = v,
                    GetLaserPriority = () => _laserPriority.Value,
                    SetLaserPriority = v => _laserPriority.Value = v,
                    GetAamIntercept = () => _aamIntercept.Value,
                    SetAamIntercept = v => _aamIntercept.Value = v,
                    GetEcmWindowProfile = () => _ecmWindowProfile.Value,
                    SetEcmWindowProfile = v => _ecmWindowProfile.Value = v,
                    GetLaserOffensiveBurn = () => _laserOffensiveBurn.Value,
                    SetLaserOffensiveBurn = v => _laserOffensiveBurn.Value = v,
                    GetJamPodScope = () => _jamPodScope.Value,
                    SetJamPodScope = v => _jamPodScope.Value = v,
                    GetAaRingsMode = () => _aaRingsMode.Value,
                    SetAaRingsMode = v => _aaRingsMode.Value = v,
                    GetNotchDisplayMode = () => _notchDisplayMode.Value,
                    SetNotchDisplayMode = v => _notchDisplayMode.Value = v,
                    GetSelfLearnApplyMode = () => _selfLearnApplyMode.Value,
                    SetSelfLearnApplyMode = v => _selfLearnApplyMode.Value = v,
                    GetReticleStyle = () => _reticleStyle.Value,
                    SetReticleStyle = v => _reticleStyle.Value = v,
                    GetAccentPreset = () => _accentPreset.Value,
                    SetAccentPreset = v => { _accentPreset.Value = v; WsoTheme.CurrentAccent = v; },
                    GetPlainLabels = () => _plainLabels.Value,
                    SetPlainLabels = v => { _plainLabels.Value = v; WsoTheme.PlainLabels = v; },
                    GetHudAtTop = () => _hudAtTop.Value,
                    SetHudAtTop = v => { _hudAtTop.Value = v; WsoTheme.HudAtTop = v; },
                    GetShowCombatStreak = () => _showCombatStreak.Value,
                    SetShowCombatStreak = v => _showCombatStreak.Value = v,
                    GetShowKillFeed = () => _showKillFeed.Value,
                    SetShowKillFeed = v => _showKillFeed.Value = v,
                    GetHideVanillaKillFeed = () => _hideVanillaKillFeed.Value,
                    SetHideVanillaKillFeed = v => _hideVanillaKillFeed.Value = v,
                    GetTutorialCompleted = () => _tutorialCompleted.Value,
                    SetTutorialCompleted = v => _tutorialCompleted.Value = v,
                    GetWsoArmed = () => _armed,
                    OnToggleWsoArmed = ToggleWsoArmed,
                    GetMfdExportEnabled = () => _mfdExportEnabled.Value,
                    SetMfdExportEnabled = v =>
                    {
                        _mfdExportEnabled.Value = v;
                        _companion?.SetEnabled(v);
                    },
                    GetMfdExportUrl = () => WsoMfdCompanionServer.Url,
                };

                _companion = new WsoMfdCompanionServer
                {
                    GetArmed = () => _armed,
                    OnToggleArmed = ToggleWsoArmed,
                    SetDoctrine = d => { _doctrine.Value = d; _activePreset.Value = d.ToString(); },
                    SetPreset = ApplyPreset,
                    GetPreset = () => _activePreset.Value,
                    GetDoctrine = () => _doctrine.Value,
                    GetFlr = () => _autoFlares.Value,
                    SetFlr = v => _autoFlares.Value = v,
                    GetEcm = () => _autoJammer.Value,
                    SetEcm = v => _autoJammer.Value = v,
                    GetLsr = () => _autoLaserPd.Value,
                    SetLsr = v => _autoLaserPd.Value = v,
                    GetPod = () => _autoJamPod.Value,
                    SetPod = v => _autoJamPod.Value = v,
                    GetAam = () => _aamIntercept.Value,
                    SetAam = v => _aamIntercept.Value = v,
                    GetAircraft = () => _local,
                    GetFireControl = () => _fireControl,
                    GetLearner = () => _learner,
                };
                if (_mfdExportEnabled.Value) _companion.Start();

                Logger.LogInfo($"{PluginName} v{PluginVersion} (WIZO HMD + {WsoTheme.BrandName} Blueprint MFD + Audio) loaded - keys: 2=Armed, 3=Wheel, 4=Cycle, 5=Zone, 6=MFD.");
            }
            catch (Exception ex)
            {
                Logger?.LogError($"[SALVO] Awake initialization failed: {ex}");
            }
        }

        private bool IsMpPassive(Aircraft ac) =>
            ac != null && ac.IsClientOnly && (_allowMpClientActive == null || !_allowMpClientActive.Value);

        private void FixedUpdate()
        {
            if (_enabled != null && _enabled.Value && _armed && _local != null && !_local.disabled && !IsMpPassive(_local))
                _defense?.EnforceAutoThrottle(_local);
        }

        private void LateUpdate()
        {
            if (_enabled != null && _enabled.Value && _armed && _local != null && !_local.disabled && !IsMpPassive(_local))
                _defense?.EnforceAutoThrottle(_local);
        }

        private void OnApplicationQuit()
        {
            try { Config.Save(); } catch { }
            try { _companion?.Dispose(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnApplicationQuit companion: {ex.Message}"); }
            try { _pilotStats?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnApplicationQuit pilotStats: {ex.Message}"); }
            try { _learner?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnApplicationQuit learner: {ex.Message}"); }
            try { _telemetry?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnApplicationQuit telemetry: {ex.Message}"); }
            try { _flightRecorder?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnApplicationQuit blackBox: {ex.Message}"); }
        }

        private void OnDestroy()
        {
            try { Config.Save(); } catch { }
            try { CloseEditor(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy CloseEditor: {ex.Message}"); }
            try { _mapOverlay?.Dispose(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy mapOverlay: {ex.Message}"); }
            try { WsoUiEvents.Clear(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy uiEvents: {ex.Message}"); }
            try { _pilotStats?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy pilotStats: {ex.Message}"); }
            try { _learner?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy learner: {ex.Message}"); }
            try { _telemetry?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy telemetry: {ex.Message}"); }
            try { _flightRecorder?.Shutdown(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy blackBox: {ex.Message}"); }
            try { _nativeUi?.Destroy(); } catch (Exception ex) { Logger?.LogWarning($"[SALVO] OnDestroy nativeUi: {ex.Message}"); }
        }

        private static bool IsTextInputFocused()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return false;
            var go = es.currentSelectedGameObject;
            if (go == null) return false;
            var tmp = go.GetComponent<TMPro.TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            var legacy = go.GetComponent<UnityEngine.UI.InputField>();
            return legacy != null && legacy.isFocused;
        }

        private void LogUpdateErrorOnce(string phase, Exception ex)
        {
            if (_updateErrorLogged) return;
            _updateErrorLogged = true;
            Logger?.LogError($"[SALVO] Update/{phase} error (further update errors suppressed): {ex}");
        }

        private void Update()
        {
            _companion?.TickMainThread();
            if (!_enabled.Value)
            {
                CloseEditor();
                _armed = false;
                _radialOpen = false;
                _radialMoved = false;
                _defense?.Reset();
                _energyEw?.Reset();
                _resupply?.UnitsNeedingSupply.Clear();
                _resupply?.Providers.Clear();
                _mapOverlay?.Update(null, false);
                WsoUiEvents.Clear();
                if (_advisor != null) _advisor.Snapshot = default;
                _telemetry?.SetEnabled(false);
                _learner?.Update(null, _mapOverlay, false);
                if (!_disabledUiCleared)
                {
                    _disabledUiCleared = true;
                    _fireControl?.ClearSafeState(null);
                    _nativeUi?.UpdateVisuals(null, false, _doctrine.Value, _fireControl, _defense, _store, 0, false, false, false, _doctrine.Value, false, _language.Value == Language.Russian, false);
                }
                return;
            }
            _disabledUiCleared = false;

            Aircraft rawAc = null;
            bool isMpClient = false;
            bool isMpClientRaw = false;
            bool rawAcIsMpClient = false;
            try
            {
            if (!_keyMapLogged && Time.time > _nextKeyCheck)
            {
                _nextKeyCheck = Time.time + 5f;
                CollectGameKeys();
                if (_gameKeys.Count > 0)
                {
                    _keyMapLogged = true;
                    CheckKeyConflicts();
                    Logger.LogInfo($"[SALVO] keybind map loaded: {_gameKeys.Count} game keys checked.");
                }
            }

            rawAc = (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null) ? ac : null;
            Aircraft prevLocal = _local;
            _local = (rawAc != null && !rawAc.disabled) ? rawAc : null;
            if (rawAc != null && rawAc.disabled && !IsMpPassive(rawAc) && !_editorOpen && Time.time >= _nextCrippledGunCheck)
            {
                _nextCrippledGunCheck = Time.time + 0.25f;
                _fireControl?.UpdateCrippledGunAssist(rawAc, _language.Value == Language.Russian);
            }
            if (!ReferenceEquals(prevLocal, _local))
            {
                // Keep player's chosen ARMED/SAFE state across sorties; ground (<4 m AGL) and MP-client guards still apply.
                _armed = _wsoArmed != null && _wsoArmed.Value;
                _nativeUi?.ResetSortieOverlays();
            }
            // A priority zone is valid only for the mission it was placed in.
            object curMission = MissionManager.CurrentMission;
            if (!ReferenceEquals(curMission, _missionRef))
            {
                _missionRef = curMission;
                _fireControl?.ClearPriorityZone();
                _fireControl?.ClearSpottedEnemies();
            }
            isMpClientRaw = _local != null && _local.IsClientOnly;
            rawAcIsMpClient = rawAc != null && rawAc.IsClientOnly;
            isMpClient = IsMpPassive(_local);
            if (isMpClient)
            {
                _armed = false;
                _fireControl?.ClearSpottedEnemies();
            }

            bool inputFocused = IsTextInputFocused();
            bool flightKeysAllowed = !inputFocused && _local != null && (Time.timeScale > 0f || DynamicMap.mapMaximized);

            if (!inputFocused && _editorKey.Value.IsDown())
            {
                if (_editorOpen) CloseEditor();
                else OpenEditor();
            }
            else if (!inputFocused && _editorOpen && Input.GetKeyDown(KeyCode.Escape))
            {
                if (_nativeUi == null || !_nativeUi.TryHandleEscape()) CloseEditor();
            }

            if (_editorOpen && (!Cursor.visible || Cursor.lockState != CursorLockMode.None))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (!_editorOpen && flightKeysAllowed && _armedKey.Value.IsDown())
            {
                ToggleWsoArmed();
            }

            if (!_editorOpen && !inputFocused && _hideHudKey.Value.IsDown())
            {
                _hideHud.Value = !_hideHud.Value;
                try { Config.Save(); } catch { }
            }

            // A disarmed WSO must not leave stale planned-target, WINCHESTER or gun-hold markers
            // on screen (Think stops running when not armed, so nothing else would clear them).
            if (!_armed) _fireControl?.ClearSafeState(_local);

            if (!_editorOpen && flightKeysAllowed && _cycleKey.Value.IsDown() && _store != null)
            {
                var allPresets = _store.GetAllPresetIds();
                if (allPresets.Count > 0)
                {
                    int idx = allPresets.FindIndex(p => string.Equals(p, _activePreset.Value, StringComparison.OrdinalIgnoreCase));
                    ApplyPreset(allPresets[(idx + 1) % allPresets.Count]);
                }
            }

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!_editorOpen && flightKeysAllowed &&
                (_zoneKey.Value.IsDown() || (shiftHeld && _zoneKey.Value.MainKey != KeyCode.None && Input.GetKeyDown(_zoneKey.Value.MainKey))))
            {
                HandlePriorityZoneHotkey();
                if (DynamicMap.mapMaximized && !shiftHeld)
                    _zoneAdjusting = true;
            }

            if (!_editorOpen && flightKeysAllowed && DynamicMap.mapMaximized && DynamicMap.i != null)
            {
                if (Input.GetMouseButtonDown(2) && DynamicMap.i.TryGetCursorCoordinates(out GlobalPosition mmPos))
                {
                    _fireControl.SetPriorityZone(mmPos);
                    _zoneAdjusting = true;
                    PushZoneCallout();
                }

                if (_zoneAdjusting && (_zoneKey.Value.IsPressed() || Input.GetMouseButton(2)))
                {
                    float scroll = Input.mouseScrollDelta.y;
                    if (Mathf.Abs(scroll) > 0.01f)
                    {
                        float nextR = Mathf.Clamp(_priorityZoneRadius.Value + (scroll > 0f ? 1000f : -1000f), 1000f, 15000f);
                        if (Mathf.Abs(nextR - _priorityZoneRadius.Value) > 1f)
                        {
                            _priorityZoneRadius.Value = nextR;
                            _fireControl.PriorityZoneRadius = nextR;
                            PushZoneToMapOverlay();
                            if (Time.unscaledTime - _lastZoneScrollCallout >= 0.35f)
                            {
                                _lastZoneScrollCallout = Time.unscaledTime;
                                PushZoneCallout();
                            }
                        }
                    }
                }
                else
                {
                    _zoneAdjusting = false;
                }
            }
            else
            {
                _zoneAdjusting = false;
            }

            if (!_editorOpen && flightKeysAllowed && !DynamicMap.mapMaximized)
            {
                if (_wheelKey.Value.IsPressed())
                {
                    if (!_radialOpen)
                    {
                        _radialOpen = true;
                        _radialMoved = false;
                        _radialDelta = Vector2.zero;
                        _radialHover = _doctrine.Value;
                    }
                    _radialDelta += new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 12f;
                    if (_radialDelta.sqrMagnitude > 1.5f)
                    {
                        Doctrine nextHover = WsoNativeUI.DoctrineFromWheelVector(_radialDelta);
                        if (nextHover != _doctrine.Value)
                            _radialMoved = true;
                        _radialHover = nextHover;
                    }
                }
                else if (_radialOpen)
                {
                    _radialOpen = false;
                    if (_radialMoved && _radialHover != _doctrine.Value)
                        ApplyPreset(_radialHover.ToString());
                    _radialMoved = false;
                }
            }
            else if (_radialOpen)
            {
                _radialOpen = false;
                _radialMoved = false;
            }
            }
            catch (Exception ex) { LogUpdateErrorOnce("InputState", ex); }

            try
            {
                if (_local == null)
                {
                    if (rawAc != null && rawAc.disabled)
                        _defense?.FlushDisabledAircraft(rawAc, (!rawAcIsMpClient && _adaptiveLearning.Value) ? _learner : null);
                    _flightRecorder?.Sample(isMpClientRaw ? null : _local, _fireControl, _defense, _energyEw, _armed);
                    _defense?.Reset();
                    _energyEw?.Reset();
                    _resupply?.UnitsNeedingSupply.Clear();
                    _resupply?.Providers.Clear();
                    _mapOverlay?.Update(null, false);
                    WsoUiEvents.Clear();
                    if (_advisor != null) _advisor.Snapshot = default;
                }
                else if (Time.timeScale > 0f)
                {
                    // Sample live capacitor first, then run Defense so ECM/Notch state is same-frame
                    // when Energy/EW decides whether to hand a notched missile off to RadarJammer.
                    _energyEw?.SamplePower(_local);
                    // Null-safe: a failed constructor of _defense/_energyEw must not NRE every
                    // frame and permanently skip the rest of the update.
                    float ewCharge01 = _energyEw != null ? _energyEw.PowerCharge01 : 0f;
                    float ewChargeKJ = _energyEw != null ? _energyEw.ChargeKJ : 0f;
                    bool ewNotched = _defense != null && _defense.Notch.Active && _defense.Notch.IsNotched;
                    bool reserveForLaser = _energyEw != null && _energyEw.HasLaser && (_energyEw.LaserActive || _energyEw.LaserCriticalBusy) && !ewNotched;
                    _defense?.Update(_local, _armed && !isMpClient && _autoFlares.Value, _armed && !isMpClient && _autoJammer.Value, _showNotchArrow.Value, ewCharge01, ewChargeKJ, reserveForLaser, (!isMpClientRaw && _adaptiveLearning.Value) ? _learner : null, _flareProfile.Value, _ecmWindowProfile.Value, _armed && _autoThrottleIr.Value, _allowMpClientActive != null && _allowMpClientActive.Value);
                    _flightRecorder?.Sample(isMpClientRaw ? null : _local, _fireControl, _defense, _energyEw, _armed);
                    // Laser.FixedUpdate and JammingPod.FixedUpdate are server-authoritative in Nuclear Option:
                    // keep them off on MP clients so we never drain capacitor without dealing damage.
                    _energyEw?.Update(_local, _defense, isMpClientRaw ? null : _learner, _armed && !isMpClientRaw && _autoLaserPd.Value, _armed && !isMpClientRaw && _autoJamPod.Value, _laserPriority.Value, _laserOffensiveBurn.Value, _jamPodScope.Value);
                    _resupply?.Update(_local, _showResupply.Value, _resupplyThreshold.Value);
                    UpdateMapOverlay();
                    PushZoneToMapOverlay();
                    _advisor?.Update(_local, _resupply);
                    _fireControl?.RefreshEngagementsOverlay(_local);
                }
                else if (DynamicMap.mapMaximized)
                {
                    UpdateMapOverlay();
                    PushZoneToMapOverlay();
                }
            }
            catch (Exception ex) { LogUpdateErrorOnce("DefenseEW", ex); }

            // Native global combat telemetry, online adaptive self-learner & persistent pilot stats
            // Strictly disabled on MP clients because Unit.damageCredit is server-only (always empty on clients).
            try
            {
                _telemetry?.Update(isMpClientRaw ? null : _local, !isMpClientRaw && _recordTelemetry.Value);
                _learner?.Update(isMpClientRaw ? null : _local, _mapOverlay, !isMpClientRaw && _adaptiveLearning.Value);
                _pilotStats?.Update(rawAcIsMpClient ? null : rawAc, _defense);
            }
            catch (Exception ex) { LogUpdateErrorOnce("TelemetryStats", ex); }

            // Live MFD dirty check while editor is open (covers F1 config edits & MP/aircraft changes)
            if (_editorOpen)
            {
                // ReferenceEquals avoids Unity's destroyed-object != overload masking destroyed -> null.
                if (!ReferenceEquals(_mfdLastAc, _local) ||
                    _mfdLastMpClient != isMpClient ||
                    _mfdLastLang != _language.Value ||
                    _mfdLastAccent != _accentPreset.Value ||
                    _mfdLastPlainLabels != _plainLabels.Value ||
                    _mfdLastHudAtTop != _hudAtTop.Value ||
                    _mfdLastReticle != _reticleStyle.Value ||
                    !string.Equals(_mfdLastPreset, _activePreset.Value, StringComparison.Ordinal))
                {
                    _mfdLastAc = _local;
                    _mfdLastMpClient = isMpClient;
                    _mfdLastLang = _language.Value;
                    _mfdLastAccent = _accentPreset.Value;
                    _mfdLastPlainLabels = _plainLabels.Value;
                    WsoTheme.PlainLabels = _plainLabels.Value;
                    _mfdLastHudAtTop = _hudAtTop.Value;
                    WsoTheme.HudAtTop = _hudAtTop.Value;
                    _mfdLastReticle = _reticleStyle.Value;
                    _mfdLastPreset = _activePreset.Value;
                    _nativeUi?.MarkMfdDirty();
                }
            }

            // Update 100% Native Unity uGUI HUD, Notch Arrow, Radial Wheel & MFD Console
            try
            {
#if SALVO_DIAG
                _diag.Tick(_nativeUi, OpenEditor, CloseEditor);
#endif
                if (_hideHud.Value) WsoUiEvents.Clear();
                _mapOverlay?.SetVisualHidden(_hideHud.Value);
                _nativeUi?.UpdateVisuals(
                    _local,
                    _armed,
                    _doctrine.Value,
                    _fireControl,
                    _defense,
                    _store,
                    _reserveAam.Value,
                    _showPanel.Value,
                    _showNotchArrow.Value,
                    _radialOpen,
                    _radialHover,
                    _editorOpen,
                    _language.Value == Language.Russian,
                    isMpClient);
            }
            catch (Exception ex) { LogUpdateErrorOnce("NativeUI", ex); }

            // Fire Control (strictly disabled for MP clients)
            if (isMpClient || !_armed || _local == null || Time.timeScale == 0f || _editorOpen) return;
            if (CursorManager.GetFlags() != CursorFlags.None && !DynamicMap.mapMaximized) return;
            if (Time.time < _nextThink) return;

            try
            {
                _nextThink = Time.time + (_fireControl.SalvoBurstActive ? 0.08f : _thinkInterval.Value);
                _fireControl.PriorityZoneRadius = _priorityZoneRadius.Value;
                _fireControl.Think(
                    _local,
                    _store,
                    _defense,
                    _mapOverlay,
                    (!isMpClientRaw && _adaptiveLearning.Value) ? _learner : null,
                    _doctrine.Value,
                    _activePreset.Value,
                    _engageRange.Value,
                    _reserveAam.Value,
                    _aaSalvoBonus.Value,
                    _logDecisions.Value,
                    _language.Value == Language.Russian,
                    _aamIntercept.Value,
                    _selfLearnApplyMode.Value);
            }
            catch (Exception ex) { LogUpdateErrorOnce("FireControl", ex); }
        }

        private void ApplyPreset(string presetId)
        {
            if (string.IsNullOrWhiteSpace(presetId)) presetId = "AirFirst";
            _activePreset.Value = presetId;
            if (Enum.TryParse(presetId, true, out Doctrine parsed))
                _doctrine.Value = parsed;
            else
                _doctrine.Value = Doctrine.Custom;
        }

        private void HandlePriorityZoneHotkey()
        {
          try
          {
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
            {
                _fireControl.ClearPriorityZone();
                if (_local == null || !_local.IsClientOnly)
                    _flightRecorder?.Event("ZONE_CLEAR", "");
                Logger.LogInfo("[SALVO] priority zone cleared.");
                WsoUiEvents.Push(CalloutKind.State, "ZONE CLEARED", "ЗОНА СНЯТА", "PRIORITY OFF", "ПРИОРИТЕТ ВЫКЛ");
                return;
            }

            if (DynamicMap.mapMaximized && DynamicMap.i != null &&
                DynamicMap.i.TryGetCursorCoordinates(out GlobalPosition mapPos))
            {
                _fireControl.SetPriorityZone(mapPos);
                Logger.LogInfo($"[SALVO] priority zone set on map at ({mapPos.x:0}, {mapPos.z:0}).");
                PushZoneCallout();
                return;
            }

            Camera cam = Camera.main;
            if (cam != null && _local != null)
            {
                Vector3 hitWorld;
                if (Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit hit, 25000f, 1 << 0))
                    hitWorld = hit.point;
                else
                    hitWorld = _local.transform.position + cam.transform.forward * 6000f;

                Vector3 globalVec = hitWorld - Datum.originPosition;
                _fireControl.SetPriorityZone(new GlobalPosition(globalVec.x, globalVec.y, globalVec.z));
                Logger.LogInfo($"[SALVO] priority zone set in flight.");
                PushZoneCallout();
            }
          }
          catch (Exception ex) { LogUpdateErrorOnce("ZoneHotkey", ex); }
        }

        // Visible confirmation of the zone radius (the HUD beacon shows it too, but a callout
        // makes the placement/unplacement obvious the moment the key is pressed).
        // Keep scanning/Bubbles alive even when the HUD is hidden; only the visuals are suppressed.
        private void UpdateMapOverlay()
        {
            if (_mapOverlay == null) return;
            bool hidden = _hideHud.Value;
            _mapOverlay.SetVisualHidden(hidden);
            _mapOverlay.Update(_local, !hidden && _showMapAaRings.Value, _aaRingsMode.Value, _resupply, !hidden && _showResupply.Value, _language.Value == Language.Russian);
        }

        // Priority zone shown on the map plane (radius ring), fed from the fire-control state.
        private void PushZoneToMapOverlay()
        {
            if (_mapOverlay == null || _fireControl == null) return;
            if (_fireControl.HasPriorityZone)
            {
                var gp = _fireControl.PriorityZonePos;
                var local = new Vector3(gp.x, gp.y, gp.z) + Datum.originPosition;
                _mapOverlay.SetPriorityZoneDisplay(true, local, _fireControl.PriorityZoneRadius);
            }
            else _mapOverlay.SetPriorityZoneDisplay(false, Vector3.zero, 0f);
        }

        private void PushZoneCallout()
        {
            string km = WsoTheme.FmtKm(_priorityZoneRadius.Value * 0.001f);
            if (_local == null || !_local.IsClientOnly)
                _flightRecorder?.Event("ZONE_SET", km + " km");
            WsoUiEvents.Push(CalloutKind.State,
                $"ZONE {km} km · x2.0-4.5", $"ЗОНА {km} км · x2.0-4.5",
                "PRIORITY ENGINE", "ПРИОРИТЕТ ДВИГАТЕЛЮ");
        }

        private void ToggleWsoArmed()
        {
            if (IsMpPassive(_local))
            {
                _armed = false;
                Logger.LogInfo($"[{WsoTheme.BrandName}] MP client passive mode - arm blocked.");
                WsoUiEvents.Push(CalloutKind.State,
                    "MP CLIENT // PASSIVE ONLY",
                    "MP-\u041A\u041B\u0418\u0415\u041D\u0422 // \u0422\u041E\u041B\u042C\u041A\u041E \u041F\u0420\u041E\u0421\u041C\u041E\u0422\u0420",
                    "ACTIVE WSO REQUIRES HOST OR SP",
                    "\u0410\u041A\u0422\u0418\u0412\u041D\u042B\u0419 WSO \u0422\u041E\u041B\u042C\u041A\u041E \u0414\u041B\u042F \u0425\u041E\u0421\u0422\u0410/SP",
                    stateAudio: 1);
                return;
            }
            _armed = !_armed;
            if (_wsoArmed != null) _wsoArmed.Value = _armed;
            try { Config.Save(); } catch { }
            Logger.LogInfo($"[{WsoTheme.BrandName}] {(_armed ? "ARMED" : "SAFE")}");
            if (_armed)
                WsoUiEvents.Push(CalloutKind.State, $"{WsoTheme.HudCallsign} ONLINE // WEAPONS FREE", $"{WsoTheme.HudCallsign} АКТИВЕН // ОГОНЬ РАЗРЕШЕН", "AUTO-ENGAGE ENABLED", "АВТОПУСК ВКЛЮЧЕН", stateAudio: 2);
            else
                WsoUiEvents.Push(CalloutKind.State, $"{WsoTheme.HudCallsign} SAFE", $"{WsoTheme.HudCallsign} ВЫКЛ", "WEAPONS ON STANDBY", "ОРУЖИЕ В РЕЖИМЕ ОЖИДАНИЯ", stateAudio: 3);
        }

        private void OpenEditor()
        {
            if (_editorOpen) return;
            _editorOpen = true;
            try
            {
                _editorHadCursorFlag = CursorManager.GetFlag(CursorFlags.GameMenu);
                CursorManager.SetFlag(CursorFlags.GameMenu, true);
            }
            catch (Exception ex)
            {
                _editorHadCursorFlag = false;
                if (!_cursorFlagWarned)
                {
                    _cursorFlagWarned = true;
                    Logger?.LogWarning($"[SALVO] CursorManager.SetFlag(true) failed: {ex.Message}");
                }
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _mfdLastAc = _local;
            _mfdLastMpClient = IsMpPassive(_local);
            _mfdLastLang = _language.Value;
            _mfdLastAccent = _accentPreset.Value;
            _mfdLastPlainLabels = _plainLabels.Value;
            WsoTheme.PlainLabels = _plainLabels.Value;
            _mfdLastHudAtTop = _hudAtTop.Value;
            WsoTheme.HudAtTop = _hudAtTop.Value;
            _mfdLastReticle = _reticleStyle.Value;
            _mfdLastPreset = _activePreset.Value;
            _nativeUi?.SetMfdVisible(true);
        }

        private void CloseEditor()
        {
            if (!_editorOpen) return;
            _editorOpen = false;
            try { Config.Save(); } catch { }
            _nativeUi?.SetMfdVisible(false);
            try
            {
                if (!_editorHadCursorFlag) CursorManager.SetFlag(CursorFlags.GameMenu, false);
            }
            catch (Exception ex)
            {
                if (!_cursorFlagWarned)
                {
                    _cursorFlagWarned = true;
                    Logger?.LogWarning($"[SALVO] CursorManager.SetFlag(false) failed: {ex.Message}");
                }
            }
        }

        private void CollectGameKeys()
        {
            try
            {
                if (Rewired.ReInput.players == null) return;
                var player = Rewired.ReInput.players.GetPlayer(0);
                if (player == null || player.controllers == null || player.controllers.maps == null) return;
                var maps = player.controllers.maps.GetAllMaps(Rewired.ControllerType.Keyboard);
                if (maps == null) return;
                foreach (var map in maps)
                {
                    if (map == null || map.AllMaps == null) continue;
                    foreach (Rewired.ActionElementMap aem in map.AllMaps)
                        if (aem != null) _gameKeys.Add((KeyCode)(int)aem.keyboardKeyCode);
                }
            }
            catch { }
        }

        private void CheckKeyConflicts()
        {
            CheckOne("ArmedKey", _armedKey.Value);
            CheckOne("DoctrineWheelKey", _wheelKey.Value);
            CheckOne("NextDoctrineKey", _cycleKey.Value);
            CheckOne("PriorityZoneKey", _zoneKey.Value);
            CheckOne("EditorKey", _editorKey.Value);
            CheckOne("HideHudKey", _hideHudKey.Value);
        }

        private void CheckOne(string name, KeyboardShortcut sc)
        {
            if (_gameKeys.Contains(sc.MainKey))
                Logger.LogWarning($"[SALVO] {name} = {sc} uses {sc.MainKey}, already bound in game; rebind in F1.");
        }
    }
}
