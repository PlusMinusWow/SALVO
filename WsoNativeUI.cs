using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SALVO
{
    // Thin v4.0 facade owning the dual overlay Canvases (3D world-marker underlay +
    // interactive chrome), procedural avionics audio, WIZO perimeter Combat HUD,
    // and SALVO Blueprint MFD Console.
    public sealed class WsoNativeUI
    {
        private GameObject _root;
        private GameObject _worldRoot;
        private TMP_FontAsset _font;
        private float _nextFontRetry;
        private WsoCombatAudio _audio;
        private WsoCombatHud _hud;
        private WsoMfdConsole _mfd;

        // Callbacks wired by SalvoPlugin
        public Action OnOpenEditor;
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
        public Func<bool> GetShowSortieStats;
        public Action<bool> SetShowSortieStats;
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
        public Func<bool> GetShowNotch;
        public Action<bool> SetShowNotch;
        public Func<bool> GetShowResupply;
        public Action<bool> SetShowResupply;
        public Func<WsoResupply> GetResupply;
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
        public Func<bool> GetHideHud;
        public Action<bool> SetHideHud;
        public Action<bool> SetMfdExportEnabled;
        public Func<string> GetMfdExportUrl;

        public void EnsureBuilt()
        {
            if (_root != null) return;

            _font = WsoTheme.FindNativeFont();
            WsoProceduralSprites.EnsureLoaded();

            GameObject worldRoot = null;
            GameObject root = null;
            WsoCombatAudio audio = null;
            WsoCombatHud hud = null;
            WsoMfdConsole mfd = null;
            try
            {
                // Dedicated 3D world-marker underlay: renders strictly BENEATH KaceyTronic-RWR,
                // the vanilla HUD, the minimap and every other panel so markers stay locked to
                // their real world positions instead of being pushed onto RWR borders.
                worldRoot = new GameObject("SALVO_WorldCanvas");
                UnityEngine.Object.DontDestroyOnLoad(worldRoot);

                var worldCanvas = worldRoot.AddComponent<Canvas>();
                worldCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                worldCanvas.sortingOrder = -100;

                var worldScaler = worldRoot.AddComponent<CanvasScaler>();
                worldScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                worldScaler.referenceResolution = new Vector2(1920f, 1080f);
                worldScaler.matchWidthOrHeight = 0.5f;
                // NO GraphicRaycaster: the world-marker layer must never receive input.

                // Interactive chrome above everything: HUD strip, callouts, mini-stats, radial
                // wheel, notch chevron, threat banner, menu button and the MFD console.
                root = new GameObject("SALVO_ChromeCanvas");
                UnityEngine.Object.DontDestroyOnLoad(root);

                var canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 500;

                var scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                root.AddComponent<GraphicRaycaster>();

                audio = new WsoCombatAudio();
                audio.EnsureInitialized(root);

                hud = new WsoCombatHud
                {
                    OnOpenEditor = OnOpenEditor,
                    EffectsEnabled = GetHudEffects == null || GetHudEffects(),
                };
                hud.Build(worldRoot.transform, root.transform, _font, audio);

                mfd = new WsoMfdConsole
                {
                    OnCloseEditor = OnCloseEditor,
                    GetAircraft = GetAircraft,
                    GetIsMpClient = GetIsMpClient,
                    GetDoctrine = GetDoctrine,
                    SetDoctrine = SetDoctrine,
                    GetActivePreset = GetActivePreset,
                    SetActivePreset = SetActivePreset,
                    GetLanguage = GetLanguage,
                    SetLanguage = SetLanguage,
                    GetStore = GetStore,
                    GetFireControl = GetFireControl,
                    GetAdvisor = GetAdvisor,
                    GetTelemetry = GetTelemetry,
                    GetRecordTelemetry = GetRecordTelemetry,
                    SetRecordTelemetry = SetRecordTelemetry,
                    GetForceAllowTelemetry = GetForceAllowTelemetry,
                    SetForceAllowTelemetry = SetForceAllowTelemetry,
                    GetLearner = GetLearner,
                    GetPilotStats = GetPilotStats,
                    GetAdaptiveLearning = GetAdaptiveLearning,
                    SetAdaptiveLearning = SetAdaptiveLearning,
                    GetAutoFlares = GetAutoFlares,
                    SetAutoFlares = SetAutoFlares,
                    GetAutoJammer = GetAutoJammer,
                    SetAutoJammer = SetAutoJammer,
                    GetAutoLaserPd = GetAutoLaserPd,
                    SetAutoLaserPd = SetAutoLaserPd,
                    GetAutoJamPod = GetAutoJamPod,
                    SetAutoJamPod = SetAutoJamPod,
                    GetEnergyEw = GetEnergyEw,
                    GetResupply = GetResupply,
                    GetShowNotch = GetShowNotch,
                    SetShowNotch = SetShowNotch,
                    GetShowResupply = GetShowResupply,
                    SetShowResupply = SetShowResupply,
                    GetShowAaRings = GetShowAaRings,
                    SetShowAaRings = SetShowAaRings,
                    GetReserveAam = GetReserveAam,
                    SetReserveAam = SetReserveAam,
                    GetMfdScale = GetMfdScale,
                    SetMfdScale = SetMfdScale,
                    GetAaSalvoBonus = GetAaSalvoBonus,
                    SetAaSalvoBonus = SetAaSalvoBonus,
                    GetZoneRadius = GetZoneRadius,
                    SetZoneRadius = SetZoneRadius,
                    GetAudioEnabled = GetAudioEnabled,
                    SetAudioEnabled = v =>
                    {
                        SetAudioEnabled?.Invoke(v);
                        if (_audio != null) _audio.Enabled = v;
                    },
                    GetAudioVolume = GetAudioVolume,
                    SetAudioVolume = v =>
                    {
                        SetAudioVolume?.Invoke(v);
                        if (_audio != null) _audio.Volume = v;
                    },
                    GetAudioSoundPack = GetAudioSoundPack,
                    SetAudioSoundPack = v =>
                    {
                        SetAudioSoundPack?.Invoke(v);
                        if (_audio != null)
                        {
                            _audio.SetSoundPack(v);
                            _audio.PlayPreview();
                        }
                    },
                    GetHudEffects = GetHudEffects,
                    SetHudEffects = v =>
                    {
                        SetHudEffects?.Invoke(v);
                        if (_hud != null) _hud.EffectsEnabled = v;
                    },
                    GetShowSortieStats = GetShowSortieStats,
                    SetShowSortieStats = SetShowSortieStats,
                    GetFlareProfile = GetFlareProfile,
                    SetFlareProfile = SetFlareProfile,
                    GetAutoThrottleIr = GetAutoThrottleIr,
                    SetAutoThrottleIr = SetAutoThrottleIr,
                    GetLaserPriority = GetLaserPriority,
                    SetLaserPriority = SetLaserPriority,
                    GetAamIntercept = GetAamIntercept,
                    SetAamIntercept = SetAamIntercept,
                    GetEcmWindowProfile = GetEcmWindowProfile,
                    SetEcmWindowProfile = SetEcmWindowProfile,
                    GetLaserOffensiveBurn = GetLaserOffensiveBurn,
                    SetLaserOffensiveBurn = SetLaserOffensiveBurn,
                    GetJamPodScope = GetJamPodScope,
                    SetJamPodScope = SetJamPodScope,
                    GetAaRingsMode = GetAaRingsMode,
                    SetAaRingsMode = SetAaRingsMode,
                    GetNotchDisplayMode = GetNotchDisplayMode,
                    SetNotchDisplayMode = SetNotchDisplayMode,
                    GetSelfLearnApplyMode = GetSelfLearnApplyMode,
                    SetSelfLearnApplyMode = SetSelfLearnApplyMode,
                    GetReticleStyle = GetReticleStyle,
                    SetReticleStyle = v =>
                    {
                        SetReticleStyle?.Invoke(v);
                        if (_hud != null) _hud.ReticleStyle = v;
                    },
                    GetAccentPreset = GetAccentPreset,
                    SetAccentPreset = v =>
                    {
                        SetAccentPreset?.Invoke(v);
                        WsoTheme.CurrentAccent = v;
                        if (_hud != null) _hud.AccentPreset = v;
                    },
                    GetPlainLabels = GetPlainLabels,
                    SetPlainLabels = v =>
                    {
                        SetPlainLabels?.Invoke(v);
                        WsoTheme.PlainLabels = v;
                    },
                    GetHudAtTop = GetHudAtTop,
                    SetHudAtTop = v =>
                    {
                        SetHudAtTop?.Invoke(v);
                        WsoTheme.HudAtTop = v;
                    },
                    GetShowCombatStreak = GetShowCombatStreak,
                    SetShowCombatStreak = v =>
                    {
                        SetShowCombatStreak?.Invoke(v);
                        if (_hud != null) _hud.ShowCombatStreak = v;
                    },
                    GetShowKillFeed = GetShowKillFeed,
                    SetShowKillFeed = v =>
                    {
                        SetShowKillFeed?.Invoke(v);
                        if (_hud != null) _hud.ShowKillFeed = v;
                    },
                    GetHideVanillaKillFeed = GetHideVanillaKillFeed,
                    SetHideVanillaKillFeed = v =>
                    {
                        SetHideVanillaKillFeed?.Invoke(v);
                        if (_hud != null) _hud.HideVanillaKillFeed = v;
                    },
                    GetTutorialCompleted = GetTutorialCompleted,
                    SetTutorialCompleted = SetTutorialCompleted,
                    GetWsoArmed = GetWsoArmed,
                    OnToggleWsoArmed = OnToggleWsoArmed,
                    GetMfdExportEnabled = GetMfdExportEnabled,
                    SetMfdExportEnabled = SetMfdExportEnabled,
                    GetMfdExportUrl = GetMfdExportUrl,
                    GetHideHud = GetHideHud,
                    SetHideHud = SetHideHud,
                };
                mfd.Build(root.transform, _font, audio);
            }
            catch (Exception ex)
            {
                if (hud != null) { try { hud.Dispose(); } catch { } }
                if (audio != null) { try { audio.Dispose(); } catch { } }
                if (root != null) { try { UnityEngine.Object.Destroy(root); } catch { } }
                if (worldRoot != null) { try { UnityEngine.Object.Destroy(worldRoot); } catch { } }
                _root = null;
                _worldRoot = null;
                _audio = null;
                _hud = null;
                _mfd = null;
                SalvoPlugin.Logger?.LogError($"[SALVO] NativeUI EnsureBuilt failed (will retry): {ex}");
                return;
            }

            // Publish fields only after every sub-build succeeded, so a transient failure never
            // leaves a permanently half-built UI behind.
            _worldRoot = worldRoot;
            _root = root;
            _audio = audio;
            _hud = hud;
            _mfd = mfd;
            SyncAudioPrefs();
        }

        public void Destroy()
        {
            try { _hud?.Dispose(); } catch { }
            _audio?.Dispose();
            _audio = null;
            _hud = null;
            _mfd = null;
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
            if (_worldRoot != null)
            {
                UnityEngine.Object.Destroy(_worldRoot);
                _worldRoot = null;
            }
        }

        public void NotifyKill(WsoPilotStats.KillFeedEvent ev)
        {
            _hud?.NotifyKill(ev, GetStore?.Invoke());
        }

        public void ResetSortieOverlays()
        {
            _hud?.ResetSortieOverlays();
        }

        public void MarkMfdDirty() => _mfd?.MarkDirty();

        public void SetActiveTabForCapture(int tab)
        {
            EnsureBuilt();
            _mfd?.SetActiveTab(Mathf.Clamp(tab, 0, 4));
        }

        public bool TryHandleEscape() => _mfd != null && _mfd.TryHandleEscape();
#if DEBUG || SALVO_DIAG
        public void StartTutorialForDiag(int step = 1) { EnsureBuilt(); _mfd?.StartTutorialForDiag(step); }
        public void HideOverlaysForDiag() => _mfd?.HideOverlaysForDiag();
        public void ShowTileSettingsForDiag(int tileIdx) { EnsureBuilt(); _mfd?.ShowTileSettingsForDiag(tileIdx); }
        public void OpenTopMenuForDiag() { EnsureBuilt(); _mfd?.OpenTopMenuForDiag(); }
        public void OpenLearningDetailForDiag() { EnsureBuilt(); _mfd?.OpenLearningDetailForDiag(); }
        public void SelectScopeAndOpenUnitOrderForDiag() { EnsureBuilt(); _mfd?.SelectScopeAndOpenUnitOrderForDiag(); }
#endif

        public void SetMfdVisible(bool visible)
        {
            EnsureBuilt();
            SyncAudioPrefs();
            if (_hud != null)
            {
                _hud.InterfaceHidden = GetHideHud != null && GetHideHud();
                if (GetHudEffects != null) _hud.EffectsEnabled = GetHudEffects();
                if (GetReticleStyle != null) _hud.ReticleStyle = GetReticleStyle();
                if (GetAccentPreset != null)
                {
                    var ap = GetAccentPreset();
                    WsoTheme.CurrentAccent = ap;
                    _hud.AccentPreset = ap;
                }
                if (GetPlainLabels != null) WsoTheme.PlainLabels = GetPlainLabels();
                if (GetHudAtTop != null) WsoTheme.HudAtTop = GetHudAtTop();
                if (GetShowCombatStreak != null) _hud.ShowCombatStreak = GetShowCombatStreak();
                if (GetShowKillFeed != null) _hud.ShowKillFeed = GetShowKillFeed();
                if (GetHideVanillaKillFeed != null) _hud.HideVanillaKillFeed = GetHideVanillaKillFeed();
            }
            _mfd?.SetVisible(visible);
        }

        public void SetHudPreviewMode(bool preview)
        {
            EnsureBuilt();
            _hud?.SetHudPreviewMode(preview);
        }

        public void SyncAudioPrefs()
        {
            if (_audio == null) return;
            if (GetAudioEnabled != null) _audio.Enabled = GetAudioEnabled();
            if (GetAudioVolume != null) _audio.Volume = GetAudioVolume();
            if (GetAudioSoundPack != null) _audio.SetSoundPack(GetAudioSoundPack());
        }

        public void UpdateVisuals(
            Aircraft ac,
            bool armed,
            Doctrine doctrine,
            WsoFireControl fc,
            WsoDefense def,
            WsoDoctrineStore store,
            int reserveAam,
            bool showPanel,
            bool showNotch,
            bool radialOpen,
            Doctrine radialHover,
            bool editorOpen,
            bool ru,
            bool isMpClient = false)
        {
            EnsureBuilt();
            if (_font == null && Time.unscaledTime >= _nextFontRetry)
            {
                _nextFontRetry = Time.unscaledTime + 2.0f;
                _font = WsoTheme.FindNativeFont();
                if (_font != null)
                    _mfd?.RefreshFont(_font);
            }

            SyncAudioPrefs();
            if (_hud != null)
            {
                _hud.InterfaceHidden = GetHideHud != null && GetHideHud();
                if (GetHudEffects != null) _hud.EffectsEnabled = GetHudEffects();
                if (GetReticleStyle != null) _hud.ReticleStyle = GetReticleStyle();
                if (GetAccentPreset != null)
                {
                    var ap = GetAccentPreset();
                    WsoTheme.CurrentAccent = ap;
                    _hud.AccentPreset = ap;
                }
                if (GetPlainLabels != null) WsoTheme.PlainLabels = GetPlainLabels();
                if (GetHudAtTop != null) WsoTheme.HudAtTop = GetHudAtTop();
                if (GetShowCombatStreak != null) _hud.ShowCombatStreak = GetShowCombatStreak();
                if (GetShowKillFeed != null) _hud.ShowKillFeed = GetShowKillFeed();
                if (GetHideVanillaKillFeed != null) _hud.HideVanillaKillFeed = GetHideVanillaKillFeed();
            }

            _hud?.UpdateVisuals(
                ac,
                armed,
                doctrine,
                fc,
                def,
                GetEnergyEw?.Invoke(),
                GetPilotStats?.Invoke(),
                store,
                GetActivePreset != null ? GetActivePreset() : doctrine.ToString(),
                reserveAam,
                showPanel,
                GetShowSortieStats == null || GetShowSortieStats(),
                showNotch,
                radialOpen,
                radialHover,
                editorOpen,
                ru,
                isMpClient,
                GetNotchDisplayMode != null ? GetNotchDisplayMode() : NotchDisplayMode.ArrowAndBanner,
                GetResupply?.Invoke(),
                GetShowResupply != null && GetShowResupply());

            _mfd?.Tick();
        }

        public static Doctrine DoctrineFromWheelVector(Vector2 v) => WsoCombatHud.DoctrineFromWheelVector(v);
    }
}
