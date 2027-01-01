#if DEBUG || SALVO_DIAG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SALVO
{
    // Flag-gated diagnostic utility: dumps real Encyclopedia weapons/units and captures live MFD screenshots
    // ONLY when scratch/diag_trigger.flag exists. Zero overhead during normal gameplay.
    internal sealed class WsoDiagnostics
    {
        private static readonly string ScratchDir = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SALVO_DIAG_DIR"))
            ? Environment.GetEnvironmentVariable("SALVO_DIAG_DIR")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SALVO");
        private static readonly string FlagPath = Path.Combine(ScratchDir, "diag_trigger.flag");
        private static readonly string DumpPath = Path.Combine(ScratchDir, "game_encyclopedia.txt");

        private int _stage; // 0=idle/check, 1=open tab0, 2=cap0, 3=tab1, 4=cap1, 5=tab2, 6=cap2, 7=done
        private float _nextTime;
        private string _prefix = "shot";
        private bool _selfTestsRun;
        private int _lastWeaponCount;
        private float _weaponStableSince;
        private bool _savedPlainLabels;

        public void Tick(WsoNativeUI ui, Action openEditor, Action closeEditor)
        {
            if (_stage == 7) return;
            if (_stage == 0)
            {
                if (!File.Exists(FlagPath)) { _stage = 7; return; }
                var enc = Encyclopedia.i;
                if (enc == null || enc.aircraft == null || enc.aircraft.Count == 0) return;
                if (Time.unscaledTime < 15f) return;
                // Weapons load asynchronously: wait until the weapon mount list stops growing,
                // otherwise encyclopedia-data selftests run on a partial list (flaky 15/19).
                int wc = enc.weaponMounts != null ? enc.weaponMounts.Count : 0;
                if (wc == 0 || wc != _lastWeaponCount)
                {
                    _lastWeaponCount = wc;
                    _weaponStableSince = Time.unscaledTime;
                    return;
                }
                if (Time.unscaledTime - _weaponStableSince < 3f) return;

                try
                {
                    string txt = File.ReadAllText(FlagPath).Trim();
                    string clean = Path.GetFileName(txt);
                    if (!string.IsNullOrEmpty(clean)) _prefix = clean;
                }
                catch { }

                try
                {
                    Directory.CreateDirectory(ScratchDir);
                    if (!File.Exists(DumpPath) || new FileInfo(DumpPath).Length < 50000)
                        DumpEncyclopedia(enc);
                }
                catch (Exception e)
                {
                    SalvoPlugin.Logger.LogWarning("[SALVO] Diag encyclopedia dump failed: " + e.Message);
                }

                if (!_selfTestsRun)
                {
                    _selfTestsRun = true;
                    RunSelfTestSuite(enc);
                }

                _stage = 1;
                _nextTime = Time.unscaledTime + 0.6f;
                return;
            }

            if (Time.unscaledTime < _nextTime) return;

            try
            {
                if (_stage == 1)
                {
                    WsoMfdConsole.SuppressAutoTutorial = true;
                    _savedPlainLabels = ui.GetPlainLabels != null ? ui.GetPlainLabels() : WsoTheme.PlainLabels;
                    ui.SetPlainLabels?.Invoke(false);
                    WsoTheme.PlainLabels = false;
                    WsoTheme.HudAtTop = true;
                    ui.SetActiveTabForCapture(4);
                    openEditor();
                    _stage = 100;
                    _nextTime = Time.unscaledTime + 0.8f;
                }
                else if (_stage == 100)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_radar.png"));
                    _stage = 101;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 101)
                {
                    ui.SetActiveTabForCapture(0);
                    _stage = 2;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 2)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tab0.png"));
                    _stage = 3;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 3)
                {
                    ui.SetActiveTabForCapture(1);
                    _stage = 4;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 4)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tab1.png"));
                    _stage = 5;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 5)
                {
                    ui.SetActiveTabForCapture(2);
                    _stage = 6;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 6)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tab2.png"));
                    _stage = 20;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 20)
                {
                    ui.ShowTileSettingsForDiag(2);
                    _stage = 21;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 21)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tileset.png"));
                    _stage = 22;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 22)
                {
                    ui.HideOverlaysForDiag();
                    ui.SetActiveTabForCapture(1);
                    _stage = 23;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 23)
                {
                    ui.SelectScopeAndOpenUnitOrderForDiag();
                    _stage = 24;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 24)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_unitorder.png"));
                    _stage = 25;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 25)
                {
                    ui.HideOverlaysForDiag();
                    ui.SetActiveTabForCapture(2);
                    _stage = 26;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 26)
                {
                    ui.OpenLearningDetailForDiag();
                    _stage = 27;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 27)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_detail.png"));
                    _stage = 28;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 28)
                {
                    ui.HideOverlaysForDiag();
                    ui.OpenTopMenuForDiag();
                    _stage = 29;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 29)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_topmenu.png"));
                    _stage = 12;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 12)
                {
                    ui.HideOverlaysForDiag();
                    ui.SetActiveTabForCapture(3);
                    _stage = 13;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 13)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tab3.png"));
                    _stage = 130;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 130)
                {
                    ui.SetPlainLabels?.Invoke(true);
                    WsoTheme.PlainLabels = true;
                    ui.MarkMfdDirty();
                    _stage = 30;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 30)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tab3_plain.png"));
                    ui.SetActiveTabForCapture(4);
                    _stage = 31;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 31)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_radar_plain.png"));
                    ui.SetActiveTabForCapture(2);
                    _stage = 32;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 32)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tab2_plain.png"));
                    ui.SetPlainLabels?.Invoke(_savedPlainLabels);
                    WsoTheme.PlainLabels = _savedPlainLabels;
                    ui.SetActiveTabForCapture(3);
                    ui.MarkMfdDirty();
                    _stage = 14;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 14)
                {
                    ui.StartTutorialForDiag(3);
                    _stage = 15;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 15)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_tour.png"));
                    _stage = 16;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 16)
                {
                    ui.HideOverlaysForDiag();
                    WsoMfdConsole.SuppressAutoTutorial = false;
                    _stage = 8;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 8)
                {
                    closeEditor();
                    WsoTheme.HudAtTop = true;
                    ui.SetHudPreviewMode(true);
                    _stage = 10;
                    _nextTime = Time.unscaledTime + 0.6f;
                }
                else if (_stage == 10)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_wheel.png"));
                    _stage = 11;
                    _nextTime = Time.unscaledTime + 0.4f;
                }
                else if (_stage == 11)
                {
                    ui.SetHudPreviewMode(false);
                    _stage = 9;
                    _nextTime = Time.unscaledTime + 0.5f;
                }
                else if (_stage == 9)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(ScratchDir, _prefix + "_menu.png"));
                    try { File.Delete(FlagPath); } catch { }
                    _stage = 7;
                    SalvoPlugin.Logger.LogInfo($"[{WsoTheme.BrandName}] Diagnostic 14 live UI screenshots captured.");
                }
            }
            catch (Exception e)
            {
                WsoTheme.PlainLabels = _savedPlainLabels;
                WsoMfdConsole.SuppressAutoTutorial = false;
                SalvoPlugin.Logger.LogWarning("[SALVO] Diag failed: " + e.Message);
                _stage = 7;
            }
        }

        private static void DumpEncyclopedia(Encyclopedia enc)
        {
            var sb = new StringBuilder(32768);
            var ic = CultureInfo.InvariantCulture;

            sb.AppendLine("=== PLAYER AIRCRAFT WEAPONS (via Aircraft -> GetComponentInChildren<WeaponManager> -> HardpointSets) ===");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var acList = new List<WeaponInfo>();
            var mountMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var acOwners = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var acDef in enc.aircraft)
            {
                if (acDef == null || acDef.unitPrefab == null) continue;
                var wm = acDef.unitPrefab.GetComponentInChildren<WeaponManager>(true);
                if (wm == null || wm.hardpointSets == null) continue;
                foreach (var hs in wm.hardpointSets)
                {
                    if (hs == null || hs.weaponOptions == null) continue;
                    foreach (var opt in hs.weaponOptions)
                    {
                        if (opt == null || opt.info == null) continue;
                        string key = WsoDoctrineStore.WeaponKey(opt.info);
                        if (string.IsNullOrEmpty(key)) continue;
                        if (!acOwners.TryGetValue(key, out var olist)) { olist = new List<string>(); acOwners[key] = olist; }
                        if (!olist.Contains(acDef.code)) olist.Add(acDef.code);
                        if (seen.Add(key))
                        {
                            acList.Add(opt.info);
                            mountMap[key] = opt.description ?? "";
                        }
                    }
                }
            }

            // Also list any WeaponMounts not found on aircraft hardpoints for comparison
            sb.AppendLine($"Found {acList.Count} aircraft weapons across {enc.aircraft.Count} aircraft.");

            acList.Sort((a, b) => string.Compare(WsoDoctrineStore.WeaponKey(a), WsoDoctrineStore.WeaponKey(b), StringComparison.OrdinalIgnoreCase));

            foreach (var w in acList)
            {
                string key = WsoDoctrineStore.WeaponKey(w);
                float rcs = -1f;
                string seeker = "";
                float dv = -1f;
                float topSpd = -1f;
                try
                {
                    var m = w.weaponPrefab != null ? w.weaponPrefab.GetComponent<Missile>() : null;
                    if (m != null)
                    {
                        if (m.definition != null) rcs = m.definition.radarSize;
                        seeker = m.GetSeekerType() ?? "";
                        dv = m.CalcDeltaV();
                        topSpd = m.GetTopSpeed(1500f, 0f);
                    }
                }
                catch { }

                string flags = "";
                if (w.missile) flags += "M";
                if (w.bomb) flags += "B";
                if (w.glideBomb) flags += "G";
                if (w.laserGuided) flags += "L";
                if (w.overHorizon) flags += "OH";
                if (w.strategic) flags += "STR";
                if (w.nuclear) flags += "NUC";
                if (w.boresight) flags += "BS";
                if (w.gun) flags += "GUN";
                if (w.energy) flags += "ENG";
                if (w.jammer) flags += "JAM";
                if (w.cargo) flags += "CRG";

                string desc = (w.description ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (string.IsNullOrEmpty(desc) && mountMap.TryGetValue(key, out string md))
                    desc = md.Replace("\r", " ").Replace("\n", " ").Trim();

                sb.AppendLine(string.Format(ic,
                    "WPN | {0} ({1}) | flags={2} | rng={3:0.0}..{4:0.0}km | spd={5:0}/{6:0}m/s | rcs={7:0.000} | seeker={8} | pK={9:0.00} | cost={10:0.0} | armEff={11:0.0} | eff(AA={12:0.00},AS={13:0.00},AR={14:0.00},AM={15:0.00}) | minVal={16:0} | align={17:0} | los={18} | ac=[{19}] | desc={20}",
                    key, w.shortName, flags,
                    w.targetRequirements.minRange / 1000f, w.targetRequirements.maxRange / 1000f,
                    w.maxSpeed, topSpd, rcs, seeker, w.pK, w.costPerRound, w.armorTierEffectiveness,
                    w.effectiveness.antiAir, w.effectiveness.antiSurface, w.effectiveness.antiRadar, w.effectiveness.antiMissile,
                    w.targetRequirements.minValue, w.targetRequirements.minAlignment, w.targetRequirements.lineOfSight,
                    acOwners.TryGetValue(key, out var ol) ? string.Join(",", ol) : "", desc));
            }

            sb.AppendLine();
            sb.AppendLine("=== UNITS (VEHICLES, SHIPS, BUILDINGS, AIRCRAFT) ===");
            void DumpUnits(string kind, List<UnitDefinition> defs)
            {
                if (defs == null) return;
                foreach (var u in defs)
                {
                    if (u == null) continue;
                    string desc = (u.description ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                    sb.AppendLine(string.Format(ic,
                        "{0} | {1} ({2}) | val={3:0} | armor={4:0.0} | rcs={5:0.00} | type(surf={6:0.0},air={7:0.0},rad={8:0.0},str={9:0.0}) | role(AA={10:0.0},AS={11:0.0},AM={12:0.0}) | desc={13}",
                        kind, u.unitName, u.code, u.value, u.armorTier, u.radarSize,
                        u.typeIdentity.surface, u.typeIdentity.air, u.typeIdentity.radar, u.typeIdentity.strategic,
                        u.roleIdentity.antiAir, u.roleIdentity.antiSurface, u.roleIdentity.antiMissile, desc));
                }
            }

            if (enc.vehicles != null) DumpUnits("VEH", enc.vehicles.ConvertAll(x => (UnitDefinition)x));
            if (enc.ships != null) DumpUnits("SHIP", enc.ships.ConvertAll(x => (UnitDefinition)x));
            if (enc.buildings != null) DumpUnits("BLDG", enc.buildings.ConvertAll(x => (UnitDefinition)x));
            if (enc.aircraft != null) DumpUnits("AIR", enc.aircraft.ConvertAll(x => (UnitDefinition)x));

            try
            {
                Directory.CreateDirectory(ScratchDir);
                File.WriteAllText(DumpPath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception e)
            {
                SalvoPlugin.Logger.LogWarning("[SALVO] Diag dump write failed: " + e.Message);
            }
        }

        // =================================================================
        // Automated bug-tester scenario suite (runs once, diagnostic mode only)
        // Each scenario is isolated in its own try/catch by RunSelfTest so one
        // failure can never skip the remaining tests.
        // =================================================================
        private static void RunSelfTestSuite(Encyclopedia enc)
        {
            const int total = 21;
            int passed = 0;

            if (RunSelfTest("1/19 C-75 Mercator kill-burst laser gate", SelfTestLaserPowerGate)) passed++;
            if (RunSelfTest("2/19 Adaptive jammer power budget", SelfTestJammerPowerBudget)) passed++;
            if (RunSelfTest("3/19 Encyclopedia doctrine domain guard", () => SelfTestDoctrineDomainGuard(enc))) passed++;
            if (RunSelfTest("4/19 Bomb CCIP low/mid/loft sweep", () => SelfTestBombCcipSweep(enc))) passed++;
            if (RunSelfTest("5/19 Transparent weapon blueprint extractor", () => SelfTestWeaponSpriteSweep(enc))) passed++;
            if (RunSelfTest("6/19 Adaptive learner kill-range invariant", SelfTestLearnerRangeInvariant)) passed++;
            if (RunSelfTest("7/19 Offensive anti-aircraft laser gate", SelfTestOffensiveLaserGate)) passed++;
            if (RunSelfTest("8/19 Coasting Mach 4 SAM radar-threat continuity", SelfTestRadarThreatContinuity)) passed++;
            if (RunSelfTest("9/19 Ally-missile Tier-2 kJ laser gate", SelfTestAllyLaserGate)) passed++;
            if (RunSelfTest("10/19 Notched 90 deg ECM priority window", SelfTestNotchedEcmWindow)) passed++;
            if (RunSelfTest("11/19 Flare cadence profiles", SelfTestFlareCadenceProfiles)) passed++;
            if (RunSelfTest("12/19 Reticle sprites & accent tokens", SelfTestReticleAndAccentTokens)) passed++;
            if (RunSelfTest("13/19 Smart per-weapon defaults & max range invariant", () => SelfTestSmartWeaponDefaultsAndRanges(enc))) passed++;
            if (RunSelfTest("14/19 Sound packs & telemetry force override", SelfTestSoundPacksAndTelemetryOverride)) passed++;
            if (RunSelfTest("15/19 Per-weapon salvo rules & 1-shot adaptive floor", () => SelfTestSalvoRulesAndFloor(enc))) passed++;
            if (RunSelfTest("16/19 Priority proximity, cone, cue & reason rules", SelfTestPrioritySelectionRules)) passed++;
            if (RunSelfTest("17/19 Laser rocket cone, release & miss attribution", () => SelfTestLaserRocketRules(enc))) passed++;
            if (RunSelfTest("18/19 Armor destructibility, gun scoring & ignore tag", () => SelfTestArmorGunAndTrashRules(enc))) passed++;
            if (RunSelfTest("19/19 IR stagger, range/cone floors, gun inbound & ИГН tag", () => SelfTestWave17Rules(enc))) passed++;
            if (RunSelfTest("20/20 Ground 4m lock, nuke gate, glide cap, dense-AA, HOJ & learner decay", SelfTestPhase12Hardening)) passed++;
            if (RunSelfTest("21/21 Master SAFE/hide flags, resupply providers, bomb path, rotorcraft & gun gate", SelfTestWave18Features)) passed++;

            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] SUMMARY: {passed}/{total} PASSED");
        }

        private static bool SelfTestWave18Features()
        {
            bool ok = true;

            // Resupply providers: SupplyKind bits, provider ordering by distance/stock.
            var near = new ResupplyUnitInfo { Name = "Near", Distance = 500f, AmmoPercent = 0.20f, SupplyKind = 2 };
            var far = new ResupplyUnitInfo { Name = "Far", Distance = 9000f, AmmoPercent = 1.0f, SupplyKind = 2 };
            var sameDistEmpty = new ResupplyUnitInfo { Name = "Empty", Distance = 1000f, AmmoPercent = 0.10f, SupplyKind = 3 };
            var sameDistFull = new ResupplyUnitInfo { Name = "Full", Distance = 1000f, AmmoPercent = 1.0f, SupplyKind = 1 };
            ok &= WsoResupply.CompareProviderPriority(near, far) < 0;
            ok &= WsoResupply.CompareProviderPriority(sameDistFull, sameDistEmpty) < 0;
            ok &= (near.SupplyKind & 2) != 0 && (sameDistFull.SupplyKind & 1) != 0;
            var resupply = new WsoResupply();
            ok &= resupply.Providers.Count == 0 && resupply.UnitsNeedingSupply.Count == 0;

            // Bomb path sampling: exactly 24 samples for the production array, clipped for smaller buffers.
            var samples = new Vector3[24];
            int n = WsoBombBallistics.SampleBombPath(
                new Vector3(0f, 1000f, 0f), new Vector3(0f, 0f, 200f), Vector3.forward,
                1000f, 0f, null, null, samples);
            ok &= n == 24;
            ok &= samples[0].y > 950f;
            ok &= samples[n - 1].y <= 25f && samples[n - 1].y >= -25f;
            ok &= samples[n - 1].z > samples[0].z;
            var small = new Vector3[4];
            ok &= WsoBombBallistics.SampleBombPath(
                new Vector3(0f, 1000f, 0f), new Vector3(0f, 0f, 200f), Vector3.forward,
                1000f, 0f, null, null, small) == 4;
            ok &= WsoBombBallistics.SampleBombPath(Vector3.zero, Vector3.zero, Vector3.forward, 0f, 0f, null, null, null) == 0;

            // Rotorcraft name heuristic: helicopters/tiltrotors only.
            ok &= WsoDefense.LooksLikeRotorcraftName("Chicane") && WsoDefense.LooksLikeRotorcraftName("Ibis")
               && WsoDefense.LooksLikeRotorcraftName("Tarantula") && WsoDefense.LooksLikeRotorcraftName("AH-64 Heli");
            ok &= !WsoDefense.LooksLikeRotorcraftName("Medusa") && !WsoDefense.LooksLikeRotorcraftName("")
               && !WsoDefense.LooksLikeRotorcraftName(null);

            // Hide-interface flag and explicit state audio tag (no substring SAFE guessing).
            var hud = new WsoCombatHud();
            ok &= hud.InterfaceHidden == false;
            hud.InterfaceHidden = true;
            ok &= hud.InterfaceHidden;
            var callout = new TacticalCallout(CalloutKind.State, "S", "S", "A", "A", 4, 0f, false, 3);
            ok &= callout.StateAudio == 3;
            var armedCallout = new TacticalCallout(CalloutKind.State, "S", "S", "A", "A", 4, 0f, false, 2);
            ok &= armedCallout.StateAudio == 2;

            // Gun gate helpers remain null-safe.
            ok &= !WsoFireControl.IsGunStation(null);
            ok &= !WsoFireControl.HasGunComponent(null);
            return ok;
        }

        private static bool SelfTestPhase12Hardening()
        {
            bool ok = true;
            // Ground lock: strictly 4 m AGL (4.1 m flying stays armed).
            ok &= WsoFireControl.IsOnGroundSafe(true, 10f, 10f) == true;
            ok &= WsoFireControl.IsOnGroundSafe(false, 3.9f, 20f) == true;
            ok &= WsoFireControl.IsOnGroundSafe(false, 4.1f, 20f) == false;
            ok &= WsoFireControl.IsOnGroundSafe(false, 2.0f, 90f) == false;

            // Moving-target glide bomb TOF cap vs stationary uncapped.
            ok &= WsoFireControl.ComputeMovingGlideCapMeters(0f, 250f) > 100000f;
            ok &= WsoFireControl.ComputeMovingGlideCapMeters(12f, 250f) <= 16000f;

            // Dense AA: ignore 1 lone doomed ally missile; keep own inbound.
            ok &= WsoFireControl.ResolveEffectiveInbound(true, 2, 0, 1) == 0;
            ok &= WsoFireControl.ResolveEffectiveInbound(true, 2, 1, 2) == 1;
            ok &= WsoFireControl.ResolveEffectiveInbound(true, 2, 0, 3) == 3;
            ok &= WsoFireControl.ResolveEffectiveInbound(true, 1, 0, 1) == 1;

            // HOJ vs non-HOJ ECM selection.
            ok &= WsoDefense.CanJamRadarThreat(false, 10f, true, 10f) == true;
            ok &= WsoDefense.CanJamRadarThreat(true, 8f, true, 7f) == false;
            ok &= WsoDefense.CanJamRadarThreat(true, 10f, true, 7f) == true;
            ok &= WsoDefense.CanJamRadarThreat(true, 10f, false, 99f) == false;

            // Anti-overlearning high-salvo decay.
            ok &= WsoAdaptiveLearner.DecayFailedSalvoFloor(5, 6, 3, 0) == 4;
            ok &= WsoAdaptiveLearner.DecayFailedSalvoFloor(5, 4, 3, 0) == 5;
            ok &= WsoAdaptiveLearner.DecayFailedSalvoFloor(5, 6, 2, 0) == 5;
            ok &= WsoAdaptiveLearner.DecayFailedSalvoFloor(5, 6, 4, 1) == 5;
            return ok;
        }

        private static bool RunSelfTest(string name, Func<bool> test)
        {
            try
            {
                bool ok = test();
                SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] {(ok ? "PASS" : "FAIL")} {name}");
                return ok;
            }
            catch (Exception e)
            {
                SalvoPlugin.Logger.LogWarning($"[SALVO][SELFTEST] FAIL {name} :: EXCEPTION {e.GetType().Name}: {e.Message}");
                return false;
            }
        }

        // 1. C-75 Mercator kill-burst capacitor gate: hard floor, anti-stutter 2.2s burst, continuous hold, cut.
        private static bool SelfTestLaserPowerGate()
        {
            bool ok = true;
            // C-75 (max=20400, min=2000, pow=1100): killBurstKJ = 2400 + 2420 = 4820, emergEngageKJ = 2400 + 990 = 3390
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 20f, true, 146f / 20400f, 146f, 20400f, 2000f, 1100f, 0.65f, false) == false;  // hard floor
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 2.0f, true, 1760f / 20400f, 1760f, 20400f, 2000f, 1100f, 0.65f, false) == false; // even critical
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 20f, true, 2050f / 20400f, 2050f, 20400f, 2000f, 1100f, 0.65f, false) == false;  // below 1.03x
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 20f, true, 3050f / 20400f, 3050f, 20400f, 2000f, 1100f, 0.65f, false) == false;  // wait for kill-burst (no stutter)
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 20f, true, 4900f / 20400f, 4900f, 20400f, 2000f, 1100f, 0.65f, false) == true;   // full kill-burst engage
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 20f, true, 2200f / 20400f, 2200f, 20400f, 2000f, 1100f, 0.65f, true) == true;    // hold down to 1.08x
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 20f, true, 2020f / 20400f, 2020f, 20400f, 2000f, 1100f, 0.65f, true) == false;   // cut before zero-damage
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 2.0f, true, 3500f / 20400f, 3500f, 20400f, 2000f, 1100f, 0.65f, false) == true;  // critical TTI engage
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(1, 2.0f, true, 2200f / 20400f, 2200f, 20400f, 2000f, 1100f, 0.65f, false) == false; // critical still avoids 0.1s stutter
            return ok;
        }

        // 2. Adaptive jammer power budget: surplus, energy-limited, high-charge, laser-reserve protection.
        private static bool SelfTestJammerPowerBudget()
        {
            bool ok = true;
            ok &= WsoEnergyEW.EvaluateProactiveJamGate(true, 0.50f, 5000f, 0f, true, false) == true;    // surplus modded
            ok &= WsoEnergyEW.EvaluateProactiveJamGate(true, 0.50f, 5000f, 0f, false, false) == false;  // energy-limited Medusa/C-75
            ok &= WsoEnergyEW.EvaluateProactiveJamGate(true, 0.76f, 7600f, 0f, false, false) == true;   // energy-limited, high charge
            ok &= WsoEnergyEW.EvaluateProactiveJamGate(true, 0.80f, 2200f, 2700f, true, false) == false; // laser reserve protection
            return ok;
        }

        // 3. Domain guard: ground-only ordnance never targets air, AAMs never target surface.
        private static bool SelfTestDoctrineDomainGuard(Encyclopedia enc)
        {
            var weapons = CollectEncyclopediaWeapons(enc);
            if (weapons.Count == 0) return false;

            // Read-only store: the constructor only Load()s config; Save() is never called here.
            var store = new WsoDoctrineStore();
            var doctrines = new[] { Doctrine.AirFirst, Doctrine.SEADFirst, Doctrine.HeavyFirst, Doctrine.Economy, Doctrine.Custom };
            var surface = new[]
            {
                TargetCategory.SamRadarAA, TargetCategory.Ship, TargetCategory.HeavyArmor,
                TargetCategory.LightArtillery, TargetCategory.ProductionBuilding, TargetCategory.LogisticsOther
            };

            int checks = 0;
            int violations = 0;
            for (int wi = 0; wi < weapons.Count; wi++)
            {
                WeaponInfo w = weapons[wi];
                bool groundOnly = WsoFireControl.IsGroundOnlyOrdnance(w);
                bool isAam = WsoFireControl.IsAam(w);
                if (!groundOnly && !isAam) continue;

                for (int di = 0; di < doctrines.Length; di++)
                {
                    Doctrine d = doctrines[di];
                    if (groundOnly)
                    {
                        checks += 2;
                        if (store.GetWeight(d, TargetCategory.Aircraft, w) != 0f) violations++;
                        if (store.GetWeight(d, TargetCategory.IncomingMissile, w) != 0f) violations++;
                    }
                    if (isAam)
                    {
                        for (int si = 0; si < surface.Length; si++)
                        {
                            checks++;
                            if (store.GetWeight(d, surface[si], w) != 0f) violations++;
                        }
                    }
                }
            }

            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] domain-guard: weapons={weapons.Count} checks={checks} violations={violations}");
            return checks > 0 && violations == 0;
        }

        // 4. Bomb CCIP: low / mid / 35-deg loft must impact, stay finite, and order by range.
        private static bool SelfTestBombCcipSweep(Encyclopedia enc)
        {
            var weapons = CollectEncyclopediaWeapons(enc);
            WeaponInfo bomb = null;
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponInfo w = weapons[i];
                if (w == null || !w.bomb || w.glideBomb) continue;
                if (bomb == null) bomb = w;
                string key = WsoDoctrineStore.WeaponKey(w) ?? "";
                if (key.IndexOf("PAB-250", StringComparison.OrdinalIgnoreCase) >= 0) { bomb = w; break; }
            }
            if (bomb == null)
            {
                SalvoPlugin.Logger.LogWarning("[SALVO][SELFTEST] ccip: no free-fall bomb found in encyclopedia");
                return false;
            }

            Missile prefab = bomb.weaponPrefab != null ? bomb.weaponPrefab.GetComponent<Missile>() : null;
            try
            {
                string seekerName = "none";
                if (prefab != null)
                {
                    var sk = prefab.GetComponent<MissileSeeker>();
                    if (sk != null) seekerName = sk.GetType().Name;
                }
                SalvoPlugin.Logger.LogInfo(
                    "[SALVO][SELFTEST] ccip bomb: " + (WsoDoctrineStore.WeaponKey(bomb) ?? "?") +
                    " massPerRound=" + bomb.massPerRound.ToString("0.#", CultureInfo.InvariantCulture) +
                    " prefabMass=" + (prefab != null ? prefab.GetPrefabMass() : 0f).ToString("0.#", CultureInfo.InvariantCulture) +
                    " finArea=" + (prefab != null ? prefab.GetFinArea() : 0f).ToString("0.###", CultureInfo.InvariantCulture) +
                    " seeker=" + seekerName);
            }
            catch { }
            float sin35 = Mathf.Sin(35f * Mathf.Deg2Rad);
            float cos35 = Mathf.Cos(35f * Mathf.Deg2Rad);
            Vector3 loftVel = new Vector3(0f, 350f * sin35, 350f * cos35);

            // cachedMass/cachedFinArea = 0 -> EstimateBombCcip reads them once from the prefab itself.
            bool lowOk = RunCcipCase(bomb, prefab, new Vector3(0f, 250f, 0f), new Vector3(0f, 0f, 260f), Vector3.forward, 250f, 0f, "low", out float dLow);
            bool midOk = RunCcipCase(bomb, prefab, new Vector3(0f, 1800f, 0f), new Vector3(0f, 0f, 400f), Vector3.forward, 1800f, 0f, "mid", out float dMid);
            bool loftOk = RunCcipCase(bomb, prefab, new Vector3(0f, 1200f, 0f), loftVel, loftVel.normalized, 1200f, 0f, "loft", out float dLoft);

            bool ordered = dLow < dMid && dLoft > dLow;
            if (!ordered)
                SalvoPlugin.Logger.LogWarning(
                    "[SALVO][SELFTEST] ccip ordering violated: low=" + dLow.ToString("0", CultureInfo.InvariantCulture) +
                    "m mid=" + dMid.ToString("0", CultureInfo.InvariantCulture) +
                    "m loft=" + dLoft.ToString("0", CultureInfo.InvariantCulture) + "m");
            return lowOk && midOk && loftOk && ordered;
        }

        private static bool RunCcipCase(
            WeaponInfo info, Missile prefab,
            Vector3 pos, Vector3 vel, Vector3 fwd,
            float altAsl, float targetY, string label,
            out float horizDist)
        {
            horizDist = 0f;
            bool hit = WsoFireControl.EstimateBombCcip(pos, vel, fwd, altAsl, targetY, info, prefab,
                out Vector3 impactPos, out float tof, 0f, 0f);
            bool finite = IsFinite(impactPos.x) && IsFinite(impactPos.y) && IsFinite(impactPos.z) && IsFinite(tof);
            horizDist = new Vector2(impactPos.x - pos.x, impactPos.z - pos.z).magnitude;
            bool tofOk = tof > 2f && tof < 45f;
            // Independent oracle: the game's own HUD CCIP loop (massPerRound, no drag clamp).
            // A wrong mass/drag source shows up as a large disagreement here.
            float refDist = ReferenceGameCcipHoriz(info, prefab, pos, vel, fwd, altAsl, targetY);
            float diff = Mathf.Abs(horizDist - refDist);
            float tol = Mathf.Max(80f, refDist * 0.12f);
            bool matchesGame = diff <= tol;
            SalvoPlugin.Logger.LogInfo(
                "[SALVO][SELFTEST] ccip " + label + ": hit=" + hit +
                " d=" + horizDist.ToString("0", CultureInfo.InvariantCulture) + "m" +
                " game=" + refDist.ToString("0", CultureInfo.InvariantCulture) + "m" +
                (matchesGame ? "" : " MISMATCH") +
                " tof=" + tof.ToString("0.0", CultureInfo.InvariantCulture) + "s");
            return hit && finite && tofOk && matchesGame;
        }

        // Literal transcription of the game's HUDBombingState.CCIPTrajectory loop (explicit Euler,
        // growing step, mass = WeaponInfo.massPerRound, drag never clamped) as an independent oracle.
        private static float ReferenceGameCcipHoriz(WeaponInfo info, Missile prefab, Vector3 pos, Vector3 vel, Vector3 fwd, float altAsl, float targetY)
        {
            float mass = info != null && info.massPerRound > 0f ? info.massPerRound : 250f;
            float finArea = 0.15f;
            float dragCoef = 0f;
            if (prefab != null)
            {
                try { finArea = prefab.GetFinArea(); } catch { }
                try { dragCoef = prefab.GetDragCoef(0.008726646f); } catch { }
            }
            float density = 1.225f;
            try { density = LevelInfo.GetAirDensity(altAsl); } catch { }
            const float g = 9.81f;
            float dragK = 0.5f * dragCoef * density * finArea / Mathf.Max(25f, mass);
            Vector3 p = pos;
            Vector3 v = vel - Vector3.up * (g * 0.25f) + fwd * (info != null ? info.muzzleVelocity : 0f);
            float dt = 0.5f;
            // The HUD loop stops after 32 steps (~36 s); keep the same law (step capped at 1.74 s)
            // longer so long lofted drops can be compared at all.
            for (int step = 0; step < 240; step++)
            {
                dt = step < 31 ? dt + 0.04f : 1.74f;
                Vector3 prev = p;
                p += v * dt;
                if (p.y <= targetY && prev.y > targetY)
                {
                    float frac = Mathf.Clamp01((prev.y - targetY) / Mathf.Max(0.01f, prev.y - p.y));
                    Vector3 hitP = Vector3.Lerp(prev, p, frac);
                    return new Vector2(hitP.x - pos.x, hitP.z - pos.z).magnitude;
                }
                v -= (Vector3.up * g + v.normalized * (dragK * v.sqrMagnitude)) * dt;
            }
            return new Vector2(p.x - pos.x, p.z - pos.z).magnitude;
        }

        // 5. Blueprint extractor: every usable weapon icon cleans without throwing.
        private static bool SelfTestWeaponSpriteSweep(Encyclopedia enc)
        {
            var weapons = CollectEncyclopediaWeapons(enc);
            int processed = 0;
            int exceptions = 0;
            int okIcons = 0;
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponInfo w = weapons[i];
                if (w == null || w.weaponIcon == null) continue;
                if (!WsoFireControl.IsUsableWeapon(w)) continue;
                processed++;
                try
                {
                    if (WsoMfdConsole.GetCleanWeaponSprite(w.weaponIcon) != null)
                        okIcons++;
                }
                catch { exceptions++; }
            }
            int clean = WsoMfdConsole.CleanWeaponSpriteCount;
            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] sprite-extract: icons={processed} ok={okIcons} exceptions={exceptions} cleanCache={clean}");
            return exceptions == 0 && processed > 0 && okIcons == processed && clean > 0;
        }

        // 6. Learner range invariant. Read-only: constructor only LOADs the profile,
        // ResetProfile()/Save() are never called, the profile file is never written or deleted.
        private static bool SelfTestLearnerRangeInvariant()
        {
            var learner = new WsoAdaptiveLearner();
            bool baseline = learner.GetRangeScale("NONEXISTENT_TEST", TargetCategory.HeavyArmor, 0) == 1.0f;
            var rules = learner.GetTopLearnedRules(Mathf.Max(200, learner.RuleCount + 16));
            int outOfBand = 0;
            for (int i = 0; i < rules.Count; i++)
            {
                float rs = rules[i].RangeScale;
                if (!IsFinite(rs) || rs < 0.22f || rs > 1.05f) outOfBand++;
            }
            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] learner-range: rules={rules.Count} outOfBand={outOfBand} baseline={(baseline ? "ok" : "bad")}");
            return baseline && outOfBand == 0;
        }

        // 7. Offensive anti-aircraft laser gate: C-75 gate thresholds and low-cap platform behavior.
        private static bool SelfTestOffensiveLaserGate()
        {
            bool ok = true;
            // C-75 (max=20400, min=2000, pow=1100)
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(true, 9500f, 20400f, 2000f, 1100f, false) == false;
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(true, 14000f, 20400f, 2000f, 1100f, false) == false;
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(true, 15500f, 20400f, 2000f, 1100f, false) == true;
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(true, 11000f, 20400f, 2000f, 1100f, true) == true;
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(true, 9800f, 20400f, 2000f, 1100f, true) == false;
            // Low-cap Medusa (max=500, min=0, pow=50) + no power supply + extreme minCharge floor
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(true, 500f, 500f, 0f, 50f, false) == false;
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(false, 20000f, 20400f, 2000f, 1100f, false) == false;
            ok &= WsoEnergyEW.EvaluateOffensiveLaserGate(true, 15000f, 20400f, 14800f, 1100f, false) == false;
            return ok;
        }

        // 8. Coasting radar-threat continuity: keep tracking live coasting/lofting SAMs, drop receding or invalid ones.
        private static bool SelfTestRadarThreatContinuity()
        {
            bool ok = true;
            ok &= WsoDefense.ShouldTrackRadarMissile(false, false, false, 950f, 31000f) == true;   // live coasting 31 km Mach 3.5 SAM
            ok &= WsoDefense.ShouldTrackRadarMissile(false, false, false, 10f, 25000f) == true;    // live lofting slow-closing SAM
            ok &= WsoDefense.ShouldTrackRadarMissile(false, false, false, -220f, 5000f) == false;  // receding spent SAM
            ok &= WsoDefense.ShouldTrackRadarMissile(false, false, false, -220f, 1200f) == true;   // close-range boundary kept
            ok &= WsoDefense.ShouldTrackRadarMissile(false, false, true, 950f, 12000f) == false;   // losing ground dropped
            ok &= WsoDefense.ShouldTrackRadarMissile(false, true, false, 950f, 12000f) == false;   // missed SAM
            ok &= WsoDefense.ShouldTrackRadarMissile(true, false, false, 950f, 12000f) == false;   // disabled SAM
            return ok;
        }

        // 9. Ally-missile Tier-2 kJ gate (C-75 engages at ~5.9 MJ, holds to ~3.3 MJ keeping self-defense reserve).
        private static bool SelfTestAllyLaserGate()
        {
            bool ok = true;
            // C-75 (max=20400, min=2000, pow=1100): allyEngageKJ = 5920, allyHoldKJ = 3280
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(2, 12f, true, 5000f / 20400f, 5000f, 20400f, 2000f, 1100f, 0.65f, false) == false;
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(2, 12f, true, 6100f / 20400f, 6100f, 20400f, 2000f, 1100f, 0.65f, false) == true;
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(2, 12f, true, 3500f / 20400f, 3500f, 20400f, 2000f, 1100f, 0.65f, true) == true;
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(2, 12f, true, 3000f / 20400f, 3000f, 20400f, 2000f, 1100f, 0.65f, true) == false;
            // Medusa (min=0): percent-based gate preserved
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(2, 12f, true, 0.45f, 225f, 500f, 0f, 50f, 0.50f, false) == true;
            ok &= WsoEnergyEW.EvaluateLaserChargeGate(2, 12f, true, 0.30f, 150f, 500f, 0f, 50f, 0.50f, true) == true;
            return ok;
        }

        // 10. Notched 90 deg ECM priority window: C-75 at 2.8 MJ / 22 km jams immediately and never yields to laser while notched.
        private static bool SelfTestNotchedEcmWindow()
        {
            bool ok = true;
            ok &= WsoDefense.EvaluateEcmFireWindow(true, 10f, 22000f, 24f, 7500f, 8f, 0.14f, 2800f, false) == true;   // C-75 notched 2.8 MJ / 22 km
            ok &= WsoDefense.EvaluateEcmFireWindow(false, 60f, 22000f, 24f, 7500f, 8f, 0.14f, 2800f, false) == false; // not notched at 22 km
            ok &= WsoDefense.EvaluateEcmFireWindow(true, 10f, 22000f, 24f, 7500f, 8f, 0.02f, 200f, false) == false;   // empty battery
            ok &= WsoDefense.EvaluateEcmFireWindow(true, 10f, 22000f, 24f, 7500f, 8f, 0.14f, 2800f, true) == true;    // never yields while notched
            return ok;
        }

        // 11. Flare cadence profiles: Conservative < Balanced < Aggressive window, strictly shorter cooldowns.
        private static bool SelfTestFlareCadenceProfiles()
        {
            WsoDefense.GetFlareTimings(FlareProfile.Conservative, out float cTti, out float cDist, out float cCd, out _, out _, out _, out _);
            WsoDefense.GetFlareTimings(FlareProfile.Balanced, out float bTti, out float bDist, out float bCd, out _, out _, out _, out _);
            WsoDefense.GetFlareTimings(FlareProfile.Aggressive, out float aTti, out float aDist, out float aCd, out _, out _, out _, out _);
            return cTti < bTti && bTti < aTti &&
                   cDist < bDist && bDist < aDist &&
                   cCd > bCd && bCd > aCd;
        }

        // 12. New procedural sprites & accent palette tokens all valid, non-null, full alpha, distinct.
        private static bool SelfTestReticleAndAccentTokens()
        {
            WsoProceduralSprites.EnsureLoaded();
            bool ok = WsoProceduralSprites.ReticleAceBox != null &&
                      WsoProceduralSprites.ReticleTriangle != null &&
                      WsoProceduralSprites.ReticleDiamond != null &&
                      WsoProceduralSprites.IconGear != null &&
                      WsoProceduralSprites.IconHelpQ != null;
            for (int i = 0; i < 5; i++)
            {
                Color p = WsoTheme.GetAccentPrimary((HudAccentPreset)i);
                Color w = WsoTheme.GetAccentWorld((HudAccentPreset)i);
                ok &= p.a > 0.99f && w.a > 0.99f;
                for (int j = i + 1; j < 5; j++)
                    ok &= WsoTheme.GetAccentPrimary((HudAccentPreset)j) != p;
            }
            return ok;
        }

        // 13. Smart per-weapon default target priorities & full max-range invariant (only Economy trims max range).
        private static bool SelfTestSmartWeaponDefaultsAndRanges(Encyclopedia enc)
        {
            var weapons = CollectEncyclopediaWeapons(enc);
            if (weapons.Count == 0) return false;
            var store = new WsoDoctrineStore();
            int checkedGround = 0, checkedAam = 0;
            bool ok = true;

            for (int i = 0; i < weapons.Count; i++)
            {
                var w = weapons[i];
                if (w == null || !WsoFireControl.IsUsableWeapon(w)) continue;

                // Full physical max range invariant on all non-Economy presets
                WsoDoctrineStore.GetDefaultRangeKm("AirFirst", w, out _, out float airMax, out _, out float cap);
                WsoDoctrineStore.GetDefaultRangeKm("SEADFirst", w, out _, out float seadMax, out _, out _);
                WsoDoctrineStore.GetDefaultRangeKm("HeavyFirst", w, out _, out float hvyMax, out _, out _);
                WsoDoctrineStore.GetDefaultRangeKm("Custom", w, out _, out float cusMax, out _, out _);
                WsoDoctrineStore.GetDefaultRangeKm("Economy", w, out _, out float econMax, out _, out _);
                ok &= Mathf.Abs(airMax - cap) < 0.01f && Mathf.Abs(seadMax - cap) < 0.01f &&
                      Mathf.Abs(hvyMax - cap) < 0.01f && Mathf.Abs(cusMax - cap) < 0.01f &&
                      econMax <= cap + 0.01f;

                var order = WsoDoctrineStore.GetSmartDefaultWeaponOrder(Doctrine.AirFirst, w);
                ok &= order.Count == 8;

                if (WsoFireControl.IsGroundOnlyOrdnance(w))
                {
                    checkedGround++;
                    ok &= !WsoDoctrineStore.IsCategoryValidForWeapon(w, TargetCategory.IncomingMissile);
                    ok &= !WsoDoctrineStore.IsCategoryValidForWeapon(w, TargetCategory.Aircraft);
                    ok &= order[0] != TargetCategory.IncomingMissile && order[0] != TargetCategory.Aircraft;
                    ok &= store.GetWeight(Doctrine.AirFirst, TargetCategory.IncomingMissile, w) == 0f;
                    ok &= store.GetWeight(Doctrine.AirFirst, TargetCategory.Aircraft, w) == 0f;
                }
                else if (WsoFireControl.IsAam(w))
                {
                    checkedAam++;
                    ok &= WsoDoctrineStore.IsCategoryValidForWeapon(w, TargetCategory.IncomingMissile);
                    ok &= WsoDoctrineStore.IsCategoryValidForWeapon(w, TargetCategory.Aircraft);
                    ok &= !WsoDoctrineStore.IsCategoryValidForWeapon(w, TargetCategory.HeavyArmor);
                    ok &= order[0] == TargetCategory.IncomingMissile || order[0] == TargetCategory.Aircraft;
                    ok &= store.GetWeight(Doctrine.AirFirst, TargetCategory.HeavyArmor, w) == 0f;
                }
            }
            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] smart-defaults: ground={checkedGround} aam={checkedAam} ok={ok}");
            return ok && checkedGround > 0 && checkedAam > 0;
        }

        // 14. All 3 procedural audio sound packs build 16 valid clips; ForceAllow unpauses telemetry cleanly.
        private static bool SelfTestSoundPacksAndTelemetryOverride()
        {
            bool ok = true;
            using (var audio = new WsoCombatAudio())
            {
                audio.EnsureInitialized(null);
                ok &= audio.HasAllClips && audio.SoundPack == AudioSoundPack.Tactical;
                audio.SetSoundPack(AudioSoundPack.AceCombat);
                ok &= audio.HasAllClips && audio.SoundPack == AudioSoundPack.AceCombat;
                audio.SetSoundPack(AudioSoundPack.Analog);
                ok &= audio.HasAllClips && audio.SoundPack == AudioSoundPack.Analog;
            }

            var tel = new WsoTelemetry();
            tel.ForceAllow = true;
            ok &= !tel.IsPaused;
            tel.ForceReauditMods();
            if (tel.BlockedByCheatMod || tel.BlockedByMissionSettings)
                ok &= tel.ModProfile == "FORCED" && !tel.IsPaused;
            else
                ok &= !tel.IsPaused;
            return ok;
        }

        // 15. Per-weapon persistent salvo [min, max] rules & 1-shot adaptive floor (never writes real user config).
        private static bool SelfTestSalvoRulesAndFloor(Encyclopedia enc)
        {
            var weapons = CollectEncyclopediaWeapons(enc);
            WeaponInfo sample = null;
            for (int i = 0; i < weapons.Count; i++)
                if (weapons[i] != null && WsoFireControl.IsUsableWeapon(weapons[i])) { sample = weapons[i]; break; }
            if (sample == null) return false;

            const string testPreset = "__SELFTEST_SALVO__";
            var store = new WsoDoctrineStore();
            bool ok = true;

            store.GetWeaponSalvo(testPreset, sample, out int dMin, out int dMax, out bool dCust);
            int sampleDefaultMin = WsoDoctrineStore.GetDefaultMinSalvo(sample);
            ok &= dMin == sampleDefaultMin && dMax == 6 && !dCust;

            store.SetWeaponSalvo(testPreset, sample, 2, 4, false);
            store.GetWeaponSalvo(testPreset, sample, out int cMin, out int cMax, out bool cCust);
            ok &= cMin == 2 && cMax == 4 && cCust;

            // Clamp test: min > max must clamp safely
            store.SetWeaponSalvo(testPreset, sample, 5, 2, false);
            store.GetWeaponSalvo(testPreset, sample, out int kMin, out int kMax, out bool kCust);
            ok &= kMin == 5 && kMax == 5 && kCust;

            // Back to default removes entry
            store.SetWeaponSalvo(testPreset, sample, sampleDefaultMin, 6, false);
            store.GetWeaponSalvo(testPreset, sample, out int rMin, out int rMax, out bool rCust);
            ok &= rMin == sampleDefaultMin && rMax == 6 && !rCust;

            // Small weapons (GS25 explicitly) default to a minimum salvo of 2 and can never be nudged below 2.
            bool sawGs25 = false;
            bool sawAgr18 = false;
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponInfo w = weapons[i];
                if (w == null) continue;
                string wk = WsoDoctrineStore.WeaponKey(w) ?? "";
                if (!sawGs25 && wk.IndexOf("GS25", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawGs25 = true;
                    ok &= WsoDoctrineStore.IsSmallSalvoWeapon(w);
                    store.GetWeaponSalvo(testPreset, w, out int gMin, out int gMax, out bool gCust);
                    ok &= gMin == 2 && gMax == 6 && !gCust;
                    // Explicit min=1 is clamped up to 2 for small weapons (max=5 keeps it a custom rule).
                    store.SetWeaponSalvo(testPreset, w, 1, 5, false);
                    store.GetWeaponSalvo(testPreset, w, out int gClampMin, out int gClampMax, out bool gClampCust);
                    ok &= gClampMin == 2 && gClampMax == 5 && gClampCust;
                    // Back to default removes the entry again.
                    store.SetWeaponSalvo(testPreset, w, 2, 6, false);
                    store.GetWeaponSalvo(testPreset, w, out _, out _, out bool gResetCust);
                    ok &= !gResetCust;
                }
                if (!sawAgr18 && wk.IndexOf("AGR-18", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawAgr18 = true;
                    ok &= WsoDoctrineStore.IsSmallSalvoWeapon(w);
                    ok &= WsoDoctrineStore.GetDefaultMinSalvo(w) == 2;
                }
            }
            // GS25 lives in an optional weapon pack absent on vanilla 0.35.4: verify it whenever present,
            // but only require AGR-18 from the base game.
            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] salvoRules: sawGs25={sawGs25} sawAgr18={sawAgr18}");
            ok &= sawAgr18;
            ok &= WsoDoctrineStore.GetDefaultMinSalvoByKey("GS25") == 2;
            ok &= WsoDoctrineStore.GetDefaultMinSalvoByKey("AGR-18") == 2;
            ok &= WsoDoctrineStore.GetDefaultMinSalvoByKey("AGM-48") == 1;

            // Learner 1-shot floor & custom [min, max] clamp (read-only!)
            var learner = new WsoAdaptiveLearner();
            ok &= learner.AdjustSalvo("NONEXISTENT_SALVO_TEST", TargetCategory.SamRadarAA, 2, 1, false, 1, 6) == 1;
            ok &= learner.AdjustSalvo("NONEXISTENT_SALVO_TEST", TargetCategory.SamRadarAA, 2, 1, false, 2, 4) == 2;
            ok &= learner.AdjustSalvo("NONEXISTENT_SALVO_TEST", TargetCategory.SamRadarAA, 2, 7, false, 2, 4) == 4;
            return ok;
        }

        // 16. Wave 15: weapon-aware proximity (no fixed 1 km rule), forward gaze cone, priority zone,
        // far-CCIP range classification and the explicit "! <reason>" priority resolver.
        private static bool SelfTestPrioritySelectionRules()
        {
            bool ok = true;
            // Bombs use their release envelope (ballistic TOF * speed), never a fixed 1 km radius.
            float bombNear = WsoFireControl.ComputeNearScaleMeters(null, false, true, 4000f, 250f, 9f, 0f);
            float glideNear = WsoFireControl.ComputeNearScaleMeters(null, true, false, 10000f, 250f, 9f, 20000f);
            float rocketNear = WsoFireControl.ComputeNearScaleMeters(null, false, false, 6000f, 250f, 9f, 0f);
            float missileNear = WsoFireControl.ComputeNearScaleMeters(null, false, false, 15000f, 250f, 9f, 0f);
            ok &= Mathf.Abs(bombNear - 3250f) < 0.1f;          // 250*9+1000
            ok &= Mathf.Abs(glideNear - 9000f) < 0.1f;         // 20000*0.45
            ok &= Mathf.Abs(rocketNear - 2100f) < 0.1f;        // 6000*0.35
            ok &= Mathf.Abs(missileNear - 5250f) < 0.1f;       // 15000*0.35
            ok &= Mathf.Abs(WsoFireControl.ComputeNearScaleMeters(null, false, true, 4000f, 50f, 2f, 0f) - 2000f) < 0.1f;   // low-speed floor
            ok &= Mathf.Abs(WsoFireControl.ComputeNearScaleMeters(null, false, true, 4000f, 400f, 20f, 0f) - 6500f) < 0.1f; // fast-bomb ceiling
            ok &= Mathf.Abs(WsoFireControl.ComputeNearScaleMeters(null, true, false, 1000f, 250f, 9f, 0f) - 1500f) < 0.1f;  // short glide floor

            // Anti-flicker cue hold: a more urgent new cue must never be hidden; equal-level hold
            // only while the new rank is within 12% and the target is not much closer.
            ok &= !WsoFireControl.ShouldHoldPreviousCue(0.2f, 2, 1, 100f, 500f, 5000f, 4000f); // more urgent -> switch now
            ok &= WsoFireControl.ShouldHoldPreviousCue(0.2f, 1, 2, 100f, 500f, 5000f, 4000f);   // less urgent -> hold briefly
            ok &= !WsoFireControl.ShouldHoldPreviousCue(0.2f, 1, 1, 600f, 500f, 5000f, 4000f);  // 20% better rank -> switch
            ok &= WsoFireControl.ShouldHoldPreviousCue(0.2f, 1, 1, 520f, 500f, 5000f, 4000f);   // 4% better rank -> hold
            ok &= !WsoFireControl.ShouldHoldPreviousCue(0.2f, 1, 1, 520f, 500f, 2500f, 4000f);  // much closer -> switch
            ok &= !WsoFireControl.ShouldHoldPreviousCue(1.0f, 1, 1, 520f, 500f, 5000f, 4000f);  // hold window over

            // Forward gaze cone: strong ahead, weak behind, monotonic.
            float fwdAhead = WsoFireControl.ComputeForwardMult(1f, 1.65f);
            float fwdMid = WsoFireControl.ComputeForwardMult(0.5f, 1.65f);
            float fwdSide = WsoFireControl.ComputeForwardMult(0f, 1.65f);
            float fwdBehind = WsoFireControl.ComputeForwardMult(-1f, 1.65f);
            ok &= fwdAhead > fwdMid && fwdMid > fwdSide && fwdSide > fwdBehind;
            ok &= Mathf.Abs(fwdAhead - 1.65f) < 0.001f;

            // Proximity boost only inside the forward cone; never for incoming missiles.
            float proxClose = WsoFireControl.ComputeProximityMult(0.9f, 500f, 2000f, false);
            float proxFar = WsoFireControl.ComputeProximityMult(0.9f, 5000f, 2000f, false);
            float proxBehind = WsoFireControl.ComputeProximityMult(0.1f, 500f, 2000f, false);
            float proxMissile = WsoFireControl.ComputeProximityMult(0.9f, 500f, 2000f, true);
            ok &= proxClose > 1.5f && Mathf.Abs(proxFar - 1f) < 0.001f && Mathf.Abs(proxBehind - 1f) < 0.001f && Mathf.Abs(proxMissile - 1f) < 0.001f;

            // Priority zone scales with distance to zone centre (no blind x10).
            float zoneCenter = WsoFireControl.ComputeZoneMult(0f, 4000f);
            float zoneEdge = WsoFireControl.ComputeZoneMult(4000f, 4000f);
            ok &= zoneCenter > zoneEdge && zoneEdge >= 1.99f && zoneCenter <= 4.51f;

            // Explicit reason resolver priority order (incl. any SamRadarAA target, not only >= 12 km).
            ok &= WsoFireControl.ResolvePriorityReason(true, true, true, true, 20000f, true, 500f) == PriorityReason.Incoming;
            ok &= WsoFireControl.ResolvePriorityReason(false, true, true, true, 20000f, true, 500f) == PriorityReason.Zone;
            ok &= WsoFireControl.ResolvePriorityReason(false, false, true, true, 20000f, true, 500f) == PriorityReason.Urgent;
            ok &= WsoFireControl.ResolvePriorityReason(false, false, false, false, 12000f, true, 500f) == PriorityReason.LrSam;
            ok &= WsoFireControl.ResolvePriorityReason(false, false, false, true, 5000f, true, 500f) == PriorityReason.LrSam;
            ok &= WsoFireControl.ResolvePriorityReason(false, false, false, false, 3000f, true, 500f) == PriorityReason.CloseFwd;
            ok &= WsoFireControl.ResolvePriorityReason(false, false, false, false, 3000f, false, 50f) == PriorityReason.HighValue;
            ok &= WsoFireControl.ResolvePriorityReason(false, false, false, false, 3000f, false, 25f) == PriorityReason.HighValue;
            ok &= WsoFireControl.ResolvePriorityReason(false, false, false, false, 3000f, false, 10f) == PriorityReason.None;

            // Far CCIP rejection is a range problem (no stuck "ALIGN CCIP" cue at 14 km).
            ok &= WsoFireControl.IsCcipOutOfForwardReach(-5000f, 2000f);
            ok &= !WsoFireControl.IsCcipOutOfForwardReach(-1500f, 2000f);
            // Every non-None reason has RU+EN text and a "!" bracket tag; None stays empty.
            for (int r = 0; r <= (int)PriorityReason.HighValue; r++)
            {
                var pr = (PriorityReason)r;
                bool isNone = pr == PriorityReason.None;
                ok &= isNone ? (PriorityReasonText.Short(true, pr).Length == 0 && PriorityReasonText.Short(false, pr).Length == 0)
                             : (PriorityReasonText.Short(true, pr).Length > 0 && PriorityReasonText.Short(false, pr).Length > 0);
                string tag = PriorityReasonText.BracketTag(true, pr);
                ok &= isNone ? tag.Length == 0 : tag.StartsWith("!", StringComparison.Ordinal);
            }
            return ok;
        }

        // 17. Wave 15: laser rocket launch cone must respect real align=8 (AGR-18/24), early release
        // must wait for minimum guidance, and laser misses must not shrink range at close range.
        private static bool SelfTestLaserRocketRules(Encyclopedia enc)
        {
            var weapons = CollectEncyclopediaWeapons(enc);
            bool sawAgr18 = false, sawAgr24 = false;
            bool ok = true;
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponInfo w = weapons[i];
                if (w == null) continue;
                string wk = WsoDoctrineStore.WeaponKey(w) ?? "";
                if (wk.IndexOf("AGR-18", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawAgr18 = true;
                    ok &= Mathf.Abs(WsoFireControl.LaserConeBase(w) - 8f) < 0.01f;
                }
                if (wk.IndexOf("AGR-24", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawAgr24 = true;
                    ok &= Mathf.Abs(WsoFireControl.LaserConeBase(w) - 8f) < 0.01f;
                }
            }
            ok &= sawAgr18 && sawAgr24;
            ok &= Mathf.Abs(WsoFireControl.LaserConeBase(null) - 8f) < 0.001f;

            // Learner may only tighten below the weapon base cone, never widen it.
            ok &= Mathf.Abs(WsoFireControl.ResolveLaserCone(8f, 0f) - 8f) < 0.001f;
            ok &= Mathf.Abs(WsoFireControl.ResolveLaserCone(8f, 20f) - 8f) < 0.001f;
            ok &= Mathf.Abs(WsoFireControl.ResolveLaserCone(8f, 34f) - 8f) < 0.001f;
            ok &= Mathf.Abs(WsoFireControl.ResolveLaserCone(8f, 6f) - 6f) < 0.001f;
            ok &= Mathf.Abs(WsoFireControl.ResolveLaserCone(8f, 5f) - 5f) < 0.001f;

            // Early release: Hexhound 0.7 km shot (flight 0.2 s, tti 1.8 s) must keep the laser.
            ok &= !WsoFireControl.IsLaserEarlyRelease(true, 0.2f, 1.8f, false);
            ok &= WsoFireControl.IsLaserEarlyRelease(true, 1.2f, 1.8f, false);
            ok &= !WsoFireControl.IsLaserEarlyRelease(true, 2.0f, 2.5f, false);
            ok &= !WsoFireControl.IsLaserEarlyRelease(false, 5f, 0.5f, false); // moving target stays lased
            ok &= WsoFireControl.IsLaserEarlyRelease(false, 0.1f, 1f, true);   // manual drop always releases

            // Lock expiry: never while a fired missile is still inbound; extend to impact + margin.
            ok &= !WsoFireControl.IsLaserLockExpired(true, 1, 10f, 11f);
            ok &= WsoFireControl.IsLaserLockExpired(true, 0, 10f, 11f);
            ok &= WsoFireControl.IsLaserLockExpired(false, 0, 10f, 11f);
            ok &= !WsoFireControl.IsLaserLockExpired(true, 1, 10f, 9f);
            ok &= Mathf.Abs(WsoFireControl.ExtendLaserExpireTime(100f, 12f) - 114f) < 0.001f;
            ok &= Mathf.Abs(WsoFireControl.ExtendLaserExpireTime(100f, 1f) - 105f) < 0.001f;
            ok &= Mathf.Abs(WsoFireControl.ExtendLaserExpireTime(100f, float.MaxValue) - 110f) < 0.001f;

            // Lost-lase: debounce one stale designator sample; never before min guidance / terminal.
            ok &= !WsoFireControl.IsLaserLostRelease(false, 2f, false, 10f, 10.2f);  // inside grace
            ok &= WsoFireControl.IsLaserLostRelease(false, 2f, false, 10f, 10.6f);   // sustained loss
            ok &= !WsoFireControl.IsLaserLostRelease(false, 2f, true, 10f, 10.6f);   // lased now
            ok &= !WsoFireControl.IsLaserLostRelease(false, 0.8f, false, 10f, 10.6f); // min guidance
            ok &= !WsoFireControl.IsLaserLostRelease(true, 2f, false, 10f, 10.6f);   // terminal handled separately
            ok &= !WsoFireControl.IsLaserLostRelease(false, 2f, false, 0f, 10.6f);   // no loss timestamp

            // Laser miss attribution: near-edge (or legacy over-cone) miss tightens the cone;
            // a well-inside close miss does nothing; an inside-cone long miss shrinks range.
            ok &= WsoAdaptiveLearner.ClassifyLaserMiss(20f, 8f, 0.8f) == WsoAdaptiveLearner.LaserMissAction.TightenCone;
            ok &= WsoAdaptiveLearner.ClassifyLaserMiss(7.5f, 8f, 0.8f) == WsoAdaptiveLearner.LaserMissAction.TightenCone;
            ok &= WsoAdaptiveLearner.ClassifyLaserMiss(6.5f, 8f, 4f) == WsoAdaptiveLearner.LaserMissAction.TightenCone;
            ok &= WsoAdaptiveLearner.ClassifyLaserMiss(6f, 8f, 0.8f) == WsoAdaptiveLearner.LaserMissAction.None;
            ok &= WsoAdaptiveLearner.ClassifyLaserMiss(6.4f, 8f, 4f) == WsoAdaptiveLearner.LaserMissAction.ShrinkRange;
            ok &= WsoAdaptiveLearner.ClassifyLaserMiss(6f, 8f, 4f) == WsoAdaptiveLearner.LaserMissAction.ShrinkRange;
            return ok;
        }

        // 18. Wave 16: armor destructibility gate (game rule armorTierEffectiveness >= armorTier),
        // gun-fallback scoring (close dead-ahead trash beats a far SAM) and the low-value ignore tag.
        private static bool SelfTestArmorGunAndTrashRules(Encyclopedia enc)
        {
            bool ok = true;
            // Real unit armors from the live encyclopedia (no hardcoded tier assumptions).
            float mbtArmor = FindUnitArmor(enc, "Type-12 MBT");
            float ifvArmor = FindUnitArmor(enc, "Linebreaker IFV");
            float bunkerArmor = FindUnitArmor(enc, "Munitions Bunker");
            float airArmor = FindUnitArmor(enc, "Medusa");
            ok &= mbtArmor >= 5.5f && ifvArmor >= 3.5f && bunkerArmor >= 7.5f && airArmor >= 0.5f;

            // Game rule (CombatHUD.TargetSelect -> CombatAI.AnalyzeTarget, zero optimism):
            // pass iff armorTierEffectiveness >= target armorTier.
            ok &= !WsoFireControl.CanPenetrateArmor(5.1f, mbtArmor); // AGR-18 vs Type-12 MBT
            ok &= WsoFireControl.CanPenetrateArmor(5.1f, ifvArmor);  // AGR-18 vs Linebreaker IFV
            ok &= WsoFireControl.CanPenetrateArmor(4.0f, ifvArmor);  // 25mm gun vs IFV (exact match allowed)
            ok &= !WsoFireControl.CanPenetrateArmor(4.0f, mbtArmor); // 25mm gun vs MBT
            ok &= WsoFireControl.CanPenetrateArmor(7.0f, mbtArmor);  // AGM-48 vs MBT
            ok &= !WsoFireControl.CanPenetrateArmor(7.0f, bunkerArmor); // PAB-250 vs hardened bunker
            ok &= WsoFireControl.CanPenetrateArmor(3.0f, airArmor);  // AAM vs real aircraft armor
            ok &= WsoFireControl.CanPenetrateArmor(0.0f, 0.0f);      // armorless target
            ok &= !WsoFireControl.CanPenetrateArmor(0.0f, 0.5f);     // zero weapon vs 0.5 armor (strict game rule)

            // Real encyclopedia data matches the rule (AGR-18 ~5.1, AGM-48 ~7.0, 25mm ~4.0,
            // CBO-400 carrier 4.0 but GS25 submunitions 7.0).
            var weapons = CollectEncyclopediaWeapons(enc);
            bool sawAgr18 = false, sawAgm48 = false, sawCbo = false, sawGun = false;
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponInfo w = weapons[i];
                if (w == null) continue;
                string wk = WsoDoctrineStore.WeaponKey(w) ?? "";
                if (!sawAgr18 && wk.IndexOf("AGR-18", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawAgr18 = true;
                    ok &= !WsoFireControl.CanPenetrateArmor(WsoFireControl.EffectiveArmorTierEffectiveness(w), mbtArmor);
                    ok &= WsoFireControl.CanPenetrateArmor(WsoFireControl.EffectiveArmorTierEffectiveness(w), ifvArmor);
                    ok &= Mathf.Abs(WsoFireControl.EffectiveArmorTierEffectiveness(w) - w.armorTierEffectiveness) < 0.01f;
                }
                if (!sawAgm48 && wk.IndexOf("AGM-48", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawAgm48 = true;
                    ok &= WsoFireControl.CanPenetrateArmor(WsoFireControl.EffectiveArmorTierEffectiveness(w), mbtArmor);
                }
                if (!sawGun && wk.IndexOf("25mm Rotary Cannon", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawGun = true;
                    ok &= !WsoFireControl.CanPenetrateArmor(WsoFireControl.EffectiveArmorTierEffectiveness(w), mbtArmor);
                    ok &= WsoFireControl.CanPenetrateArmor(WsoFireControl.EffectiveArmorTierEffectiveness(w), ifvArmor);
                }
                if (!sawCbo && wk.IndexOf("CBO-400", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sawCbo = true;
                    float cboEff = WsoFireControl.EffectiveArmorTierEffectiveness(w);
                    SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] armor: CBO-400 carrier={w.armorTierEffectiveness:0.0} effective={cboEff:0.0}");
                    ok &= cboEff >= 6.0f;
                    ok &= WsoFireControl.CanPenetrateArmor(cboEff, mbtArmor);
                    ok &= !WsoFireControl.CanPenetrateArmor(cboEff, bunkerArmor);
                }
            }
            ok &= sawAgr18 && sawAgm48 && sawCbo && sawGun;

            // Gun scoring: the target the pilot is flying at (dead ahead, close) beats a far SAM.
            // Exact values (tolerance 0.002) pin the formula so a silent rebalance cannot pass.
            float trashClose = WsoFireControl.ComputeGunTargetScore(TargetCategory.LogisticsOther, 1f, 1f, 300f, 1800f);
            float trash800 = WsoFireControl.ComputeGunTargetScore(TargetCategory.LogisticsOther, 1f, 1f, 800f, 1800f);
            float trash1km = WsoFireControl.ComputeGunTargetScore(TargetCategory.LogisticsOther, 1f, 1f, 1000f, 1800f);
            float samFar = WsoFireControl.ComputeGunTargetScore(TargetCategory.SamRadarAA, 10f, 0.94f, 5000f, 1800f);
            float samMid = WsoFireControl.ComputeGunTargetScore(TargetCategory.SamRadarAA, 10f, 0.94f, 1500f, 1800f);
            float samAhead = WsoFireControl.ComputeGunTargetScore(TargetCategory.SamRadarAA, 10f, 1f, 1000f, 1800f);
            float samOffAxis = WsoFireControl.ComputeGunTargetScore(TargetCategory.SamRadarAA, 10f, 0.70f, 1000f, 1800f);
            float samFarSameAxis = WsoFireControl.ComputeGunTargetScore(TargetCategory.SamRadarAA, 10f, 1f, 5000f, 1800f);
            // Phase 9 gun scoring: in-range + closest distance + closest angle dominate.
            ok &= Mathf.Abs(trashClose - 18.0851f) < 0.002f;
            ok &= Mathf.Abs(trash800 - 9.9533f) < 0.002f;
            ok &= Mathf.Abs(samAhead - 8.0550f) < 0.002f;
            ok &= Mathf.Abs(samMid - 3.3326f) < 0.002f;
            ok &= Mathf.Abs(samFar - 0.1538f) < 0.002f;
            ok &= trashClose > samFar * 3f;  // diving at a truck: gun picks the truck, not a far SAM
            ok &= trashClose > samMid;       // 300 m dead ahead beats a 1.5 km SAM
            ok &= trash800 > samMid * 1.12f; // 800 m dead ahead crosses the diving-switch bypass
            ok &= samAhead > samOffAxis;     // dead ahead beats off-axis at the same distance
            ok &= samAhead > samFarSameAxis; // inside gun range beats far
            ok &= samAhead > trash1km;       // at equal distance a SAM beats trash (tie-break only)
            ok &= WsoFireControl.ComputeGunTargetScore(TargetCategory.LogisticsOther, 1f, 1f, 0f, 0f) > 0f; // safe defaults
            // Catch-up / overtake kinematics check
            ok &= WsoGunFallback.CanCatchWithGun(Vector3.zero, new Vector3(0f, 0f, 320f), 320f, new Vector3(0f, 0f, 2500f), new Vector3(0f, 0f, 220f), 1800f);
            ok &= !WsoGunFallback.CanCatchWithGun(Vector3.zero, new Vector3(0f, 0f, 200f), 200f, new Vector3(0f, 0f, 3500f), new Vector3(0f, 0f, 350f), 1800f);
            ok &= WsoGunFallback.CanCatchWithGun(Vector3.zero, new Vector3(0f, 0f, 180f), 180f, new Vector3(0f, 0f, 1400f), new Vector3(0f, 0f, 350f), 1800f);

            // Planned reason: a close "trash" target shows the plain ИГН note, not !CLOSE.
            ok &= WsoFireControl.ResolvePlanReason(false, false, false, false, 3000f, true, 1f, true) == PriorityReason.None;
            ok &= WsoFireControl.ResolvePlanReason(false, false, false, false, 3000f, true, 1f, false) == PriorityReason.CloseFwd;
            ok &= WsoFireControl.ResolvePlanReason(false, true, false, false, 3000f, true, 1f, true) == PriorityReason.Zone;
            ok &= WsoFireControl.ResolvePlanReason(false, false, false, true, 3000f, true, 1f, true) == PriorityReason.LrSam;

            // Trash classification: only low-value surface "LogisticsOther" targets.
            ok &= WsoFireControl.IsLowValueCategory(TargetCategory.LogisticsOther, false, false);
            ok &= !WsoFireControl.IsLowValueCategory(TargetCategory.SamRadarAA, false, false);
            ok &= !WsoFireControl.IsLowValueCategory(TargetCategory.HeavyArmor, false, false);
            ok &= !WsoFireControl.IsLowValueCategory(TargetCategory.LogisticsOther, false, true);  // aircraft exempt
            ok &= !WsoFireControl.IsLowValueCategory(TargetCategory.LogisticsOther, true, false);  // missiles exempt
            string ruTag = PriorityReasonText.LowValueTag(true);
            string enTag = PriorityReasonText.LowValueTag(false);
            ok &= ruTag == "ИГН";
            ok &= enTag == "IGN";
            ok &= ruTag.Length > 0 && enTag.Length > 0 && ruTag != enTag;
            ok &= !ruTag.StartsWith("!", StringComparison.Ordinal) && !enTag.StartsWith("!", StringComparison.Ordinal);
            return ok;
        }

        // 19. Wave 17: IR stagger, range/cone learner floors, gun inbound penalty and ИГН tag.
        private static bool SelfTestWave17Rules(Encyclopedia enc)
        {
            bool ok = true;

            // IR staggered salvo budget.
            ok &= WsoFireControl.ComputeIrStaggerPlanned(0) == 2;
            ok &= WsoFireControl.ComputeIrStaggerPlanned(1) == 2;
            ok &= WsoFireControl.ComputeIrStaggerPlanned(2) == 2;
            ok &= WsoFireControl.ComputeIrStaggerPlanned(3) == 3;
            ok &= WsoFireControl.ComputeIrStaggerPlanned(5) == 5;

            // Learner floors.
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(true, 10000f) - 1.0f) < 0.001f;
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(true, 30000f) - 1.0f) < 0.001f;
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(false, 30000f) - 0.85f) < 0.001f;
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(false, 20000f) - 0.85f) < 0.001f;
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(false, 15000f) - 0.72f) < 0.001f;
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(false, 12000f) - 0.72f) < 0.001f;
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(false, 6000f) - 0.58f) < 0.001f;
            ok &= Mathf.Abs(WsoAdaptiveLearner.RangeScaleFloor(false, 8000f) - 0.58f) < 0.001f;

            // Cone tightening.
            ok &= WsoAdaptiveLearner.ShouldTightenConeOnMiss(true, false, 10000f, 0, 8f, 20f) == false;   // heat-seeker
            ok &= WsoAdaptiveLearner.ShouldTightenConeOnMiss(false, true, 10000f, 0, 8f, 20f) == false;   // over-horizon
            ok &= WsoAdaptiveLearner.ShouldTightenConeOnMiss(false, false, 35000f, 0, 16f, 20f) == false; // long-range BVR
            ok &= WsoAdaptiveLearner.ShouldTightenConeOnMiss(false, false, 10000f, 1, 8f, 20f) == false;  // AA bucket
            ok &= WsoAdaptiveLearner.ShouldTightenConeOnMiss(false, false, 10000f, 0, 26f, 20f) == false; // dist
            ok &= WsoAdaptiveLearner.ShouldTightenConeOnMiss(false, false, 10000f, 0, 8f, 17f) == false;
            ok &= WsoAdaptiveLearner.ShouldTightenConeOnMiss(false, false, 10000f, 0, 8f, 20f) == true;

            // Gun inbound penalty.
            ok &= Mathf.Abs(WsoFireControl.ApplyGunInboundPenalty(1f, false) - 1f) < 0.0001f;
            ok &= Mathf.Abs(WsoFireControl.ApplyGunInboundPenalty(1f, true) - 0.55f) < 0.0001f;
            ok &= WsoFireControl.ApplyGunInboundPenalty(WsoFireControl.ComputeGunTargetScore(TargetCategory.LogisticsOther, 1f, 1f, 800f, 1800f), true)
                > WsoFireControl.ComputeGunTargetScore(TargetCategory.SamRadarAA, 10f, 0.70f, 5000f, 1800f);

            // Real encyclopedia weapon classification.
            var weapons = CollectEncyclopediaWeapons(enc);
            WeaponInfo irmS2 = FindWeaponByNamePart(weapons, "IRM-S2");
            WeaponInfo irmS5 = FindWeaponByNamePart(weapons, "IRM-S5");
            WeaponInfo mmrS3 = FindWeaponByNamePart(weapons, "MMR-S3");
            WeaponInfo mrmS4 = FindWeaponByNamePart(weapons, "MRM-S4");
            WeaponInfo agm48 = FindWeaponByNamePart(weapons, "AGM-48");
            WeaponInfo aam29 = FindWeaponByNamePart(weapons, "AAM-29");
            WeaponInfo agr18 = FindWeaponByNamePart(weapons, "AGR-18");
            bool sawIrmS2 = irmS2 != null;
            bool sawIrmS5 = irmS5 != null;
            bool sawMmrS3 = mmrS3 != null;
            bool sawMrmS4 = mrmS4 != null;
            bool sawAgm48 = agm48 != null;
            bool sawAam29 = aam29 != null;
            bool sawAgr18 = agr18 != null;
            // Vanilla 0.35.4 always has IRM-S2/MMR-S3/AGM-48/AAM-29/AGR-18; IRM-S5 & MRM-S4 live in
            // optional weapon packs, so verify them whenever present but do not fail when absent.
            ok &= sawIrmS2 && sawMmrS3 && sawAgm48 && sawAam29 && sawAgr18;
            if (sawIrmS2) ok &= WsoFireControl.IsHeatSeekerWeapon(irmS2) == true;
            if (sawIrmS5) ok &= WsoFireControl.IsHeatSeekerWeapon(irmS5) == true;
            if (sawMmrS3) ok &= WsoFireControl.IsHeatSeekerWeapon(mmrS3) == true;
            if (sawMrmS4) ok &= WsoFireControl.IsHeatSeekerWeapon(mrmS4) == true;
            if (sawAgm48) ok &= WsoFireControl.IsHeatSeekerWeapon(agm48) == false;
            if (sawAam29) ok &= WsoFireControl.IsHeatSeekerWeapon(aam29) == false;
            if (sawAgr18) ok &= WsoFireControl.IsHeatSeekerWeapon(agr18) == false;
            ok &= WsoFireControl.IsHeatSeekerWeapon(null) == false;
            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] wave17: weapons ok={ok} sawIrmS2={sawIrmS2} sawIrmS5={sawIrmS5} sawMmrS3={sawMmrS3} sawMrmS4={sawMrmS4} sawAgm48={sawAgm48} sawAam29={sawAam29} sawAgr18={sawAgr18}");

            // Every real armored unit must be killable by at least one real weapon: the armor
            // gate must never make a whole unit class unkillable.
            var armorTiers = new List<float>();
            void CollectTier(UnitDefinition d)
            {
                if (d != null && d.armorTier > 0f && !armorTiers.Contains(d.armorTier)) armorTiers.Add(d.armorTier);
            }
            if (enc != null)
            {
                if (enc.vehicles != null) for (int i = 0; i < enc.vehicles.Count; i++) CollectTier(enc.vehicles[i]);
                if (enc.aircraft != null) for (int i = 0; i < enc.aircraft.Count; i++) CollectTier(enc.aircraft[i]);
                if (enc.ships != null) for (int i = 0; i < enc.ships.Count; i++) CollectTier(enc.ships[i]);
                if (enc.buildings != null) for (int i = 0; i < enc.buildings.Count; i++) CollectTier(enc.buildings[i]);
            }
            int unkillableTiers = 0;
            for (int ti = 0; ti < armorTiers.Count; ti++)
            {
                bool killer = false;
                for (int wi = 0; wi < weapons.Count && !killer; wi++)
                    if (weapons[wi] != null &&
                        WsoFireControl.CanPenetrateArmor(WsoFireControl.EffectiveArmorTierEffectiveness(weapons[wi]), armorTiers[ti]))
                        killer = true;
                if (!killer) unkillableTiers++;
            }
            SalvoPlugin.Logger.LogInfo($"[SALVO][SELFTEST] wave17: armor tiers={armorTiers.Count} unkillable={unkillableTiers}");
            ok &= armorTiers.Count > 0 && unkillableTiers == 0;

            // Tag.
            ok &= PriorityReasonText.LowValueTag(true) == "ИГН";
            ok &= PriorityReasonText.LowValueTag(false) == "IGN";
            ok &= PriorityReasonText.LowValueTag(true).Length == 3;
            ok &= PriorityReasonText.LowValueTag(false).Length == 3;
            // The plate only when nothing of ours is already on the target.
            ok &= WsoFireControl.ShouldShowIgnoreTag(true, false) == true;
            ok &= WsoFireControl.ShouldShowIgnoreTag(true, true) == false;
            ok &= WsoFireControl.ShouldShowIgnoreTag(false, false) == false;

            // Learner default.
            var learner = new WsoAdaptiveLearner();
            ok &= Mathf.Abs(learner.GetRangeScale("NONEXISTENT_TEST", TargetCategory.HeavyArmor, 0, 1.0f) - 1.0f) < 0.001f;

            // HUD wait line: the dominant gate is named, nothing holding -> null.
            ok &= (WsoFireControl.DominantWaitReason(false, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0) ?? "").Contains("RANGE");
            ok &= (WsoFireControl.DominantWaitReason(false, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0) ?? "").Contains("ANGLE");
            ok &= (WsoFireControl.DominantWaitReason(false, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0) ?? "").Contains("SALVO");
            ok &= (WsoFireControl.DominantWaitReason(false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1) ?? "").Contains("EFFECT");
            ok &= WsoFireControl.DominantWaitReason(false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0) == null;

            // Gun cue reach: a long dive window at winchester, a tight one while missiles remain.
            ok &= Mathf.Abs(WsoFireControl.GunCueMaxDist(true, 1800f) - 7000f) < 0.01f;
            ok &= Mathf.Abs(WsoFireControl.GunCueMaxDist(false, 1800f) - 3200f) < 0.01f;
            ok &= Mathf.Abs(WsoFireControl.GunCueMaxDist(false, 5000f) - 6000f) < 0.01f;
            ok &= Mathf.Abs(WsoFireControl.GunCueMaxDist(true, 20000f) - 25000f) < 0.01f;

            // Learning matrix category filter: ALL / AIR / GROUND over enum-name rows.
            ok &= WsoMfdConsole.LearningCategoryMatches(0, "HeavyArmor");
            ok &= WsoMfdConsole.LearningCategoryMatches(1, "Aircraft");
            ok &= WsoMfdConsole.LearningCategoryMatches(1, "IncomingMissile");
            ok &= !WsoMfdConsole.LearningCategoryMatches(1, "HeavyArmor");
            ok &= WsoMfdConsole.LearningCategoryMatches(2, "SamRadarAA");
            ok &= !WsoMfdConsole.LearningCategoryMatches(2, "Aircraft");
            ok &= WsoMfdConsole.LearningCategoryMatches(2, "UnknownThing");

            // Cursor radius ring: sane diameters only, degenerate inputs hidden.
            ok &= WsoCombatHud.CursorRingDiameterPx(0f, 1000f, 70f, 1080f) == 0;
            ok &= WsoCombatHud.CursorRingDiameterPx(5000f, 0f, 70f, 1080f) == 0;
            int ringPx = WsoCombatHud.CursorRingDiameterPx(1000f, 8000f, 70f, 1080f);
            ok &= ringPx > 24 && ringPx < 1080;

            // Auto tuner rules (pure): reserve scales with threats/stock, flare/ECM from urgency.
            ok &= WsoAutoTuner.AutoReserveAam(0, 3) == 0;
            ok &= WsoAutoTuner.AutoReserveAam(6, 0) == 0;
            ok &= WsoAutoTuner.AutoReserveAam(6, 1) == 2;
            ok &= WsoAutoTuner.AutoReserveAam(12, 4) == 4;
            ok &= WsoAutoTuner.AutoReserveAam(30, 9) == 4;
            ok &= WsoAutoTuner.AutoFlareProfile(3f, 0, 0.9f) == FlareProfile.Aggressive;
            ok &= WsoAutoTuner.AutoFlareProfile(20f, 2, 0.9f) == FlareProfile.Aggressive;
            ok &= WsoAutoTuner.AutoFlareProfile(20f, 0, 0.1f) == FlareProfile.Conservative;
            ok &= WsoAutoTuner.AutoFlareProfile(20f, 1, 0.9f) == FlareProfile.Balanced;
            ok &= WsoAutoTuner.AutoEcmWindowProfile(0.9f) == EcmWindowProfile.Earlier;
            ok &= WsoAutoTuner.AutoEcmWindowProfile(0.1f) == EcmWindowProfile.Later;
            ok &= WsoAutoTuner.AutoEcmWindowProfile(0.5f) == EcmWindowProfile.Balanced;

            // Dataset manifest: schema v2 header, sources inventoried, unknown dir stays valid.
            string manifest = WsoTelemetry.BuildManifestJson(Path.GetTempPath(), new string[0], 0);
            ok &= manifest.Contains("\"schema_version\": 2");
            ok &= manifest.Contains("\"sources\"");

            // Black-box row: fixed column count, hostile text cannot break the CSV shape.
            string bbRow = WsoFlightRecorder.BuildSampleRow("S1", 12.5f, new DateTime(2026, 12, 24, 12, 0, 0),
                1, 2, 3, 4, 5, 6, 7, 90, 10, 20, true, "GUN", "42", "TGT,X", 3.5f, "AIM-9", "WAIT, RANGE", 1, 0, 300, true, false, 0.75f, "", "");
            ok &= bbRow.StartsWith("S1,12.50,");
            ok &= !bbRow.Contains("WAIT, RANGE");
            ok &= bbRow.Split(',').Length == WsoFlightRecorder.Header.Split(',').Length;
            string bbEvt = WsoFlightRecorder.BuildSampleRow("S1", 1f, new DateTime(2026, 12, 24),
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false, "", "", "", 0f, "", "", 0, 0, 0, false, false, 1f, "ZONE_SET", "4.0 km");
            ok &= bbEvt.Contains(",EVENT,") && bbEvt.Contains("ZONE_SET");

            return ok;
        }

        private static WeaponInfo FindWeaponByNamePart(List<WeaponInfo> weapons, string namePart)
        {
            if (weapons == null || string.IsNullOrEmpty(namePart)) return null;
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponInfo w = weapons[i];
                if (w == null) continue;
                string key = WsoDoctrineStore.WeaponKey(w) ?? "";
                if (key.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return w;
                string name = w.name ?? "";
                if (name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return w;
            }
            return null;
        }

        // Armor tier of the first unit whose name contains namePart (vehicles, aircraft, ships, buildings).
        private static float FindUnitArmor(Encyclopedia enc, string namePart)
        {
            if (enc == null) return 0f;
            if (enc.vehicles != null)
                for (int i = 0; i < enc.vehicles.Count; i++)
                {
                    UnitDefinition d = enc.vehicles[i];
                    if (d != null && (d.unitName ?? "").IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return d.armorTier;
                }
            if (enc.aircraft != null)
                for (int i = 0; i < enc.aircraft.Count; i++)
                {
                    UnitDefinition d = enc.aircraft[i];
                    if (d != null && (d.unitName ?? "").IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return d.armorTier;
                }
            if (enc.ships != null)
                for (int i = 0; i < enc.ships.Count; i++)
                {
                    UnitDefinition d = enc.ships[i];
                    if (d != null && (d.unitName ?? "").IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return d.armorTier;
                }
            if (enc.buildings != null)
                for (int i = 0; i < enc.buildings.Count; i++)
                {
                    UnitDefinition d = enc.buildings[i];
                    if (d != null && (d.unitName ?? "").IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return d.armorTier;
                }
            return 0f;
        }

        // Encyclopedia in NO 0.35.x exposes weaponMounts (List<WeaponMount>), each carrying a WeaponInfo.
        // Deduplicate so every weapon is tested exactly once.
        private static List<WeaponInfo> CollectEncyclopediaWeapons(Encyclopedia enc)
        {
            var list = new List<WeaponInfo>(256);
            if (enc == null || enc.weaponMounts == null) return list;
            var seen = new HashSet<WeaponInfo>();
            for (int i = 0; i < enc.weaponMounts.Count; i++)
            {
                var wm = enc.weaponMounts[i];
                if (wm == null || wm.info == null) continue;
                if (seen.Add(wm.info)) list.Add(wm.info);
            }
            return list;
        }

        private static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }
    }
}
#endif
