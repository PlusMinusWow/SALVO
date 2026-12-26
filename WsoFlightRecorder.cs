using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SALVO
{
    // Black-box flight recorder: a continuous, append-only timeline of the player's aircraft
    // state and the assistant's decisions, so any sortie (including a crash) can be
    // reconstructed point by point after the fact. Outcome telemetry (WsoTelemetry) records
    // what shots did; this records what was happening between them.
    // - Samples the live aircraft + fire-control intent at 4 Hz (sim time).
    // - Discrete events (sortie start/loss, priority zone) are written immediately.
    // - Append-only on disk (Documents/SALVO/flight_recorder.csv); rotation archives with a
    //   timestamp and NEVER deletes (same rule as combat telemetry).
    public sealed class WsoFlightRecorder
    {
        internal const string Header =
            "sortie_id,t_sim,t_wall,kind,x,y,z,vx,vy,vz,speed,hdg,pitch,roll,armed,station," +
            "planned_id,planned_name,planned_dist_km,wpn,status,in_radar,in_ir,flares,jammer,laser,charge01,evt,detail";
        private const long MaxCsvBytes = 32L * 1024L * 1024L;
        private const float SampleIntervalSec = 0.25f;
        private const int MaxPendingRows = 8192;
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly string _csvPath;
        private readonly List<string> _pending = new List<string>(512);
        private bool _enabled;
        private bool _flushWarned;
        private bool _dropWarned;
        private float _nextSampleAt;
        private float _nextFlushAt;
        private string _sortieId = "";
        private Aircraft _lastAc;

        public int TotalDropped { get; private set; }

        public WsoFlightRecorder(bool enabled)
        {
            _enabled = enabled;
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrWhiteSpace(docs))
                docs = BepInEx.Paths.BepInExRootPath;
            string dir = Path.Combine(docs, "SALVO");
            _csvPath = Path.Combine(dir, "flight_recorder.csv");
        }

        public void SetEnabled(bool on)
        {
            _enabled = on;
            if (!on) Flush();
        }

        // Called every frame from the plugin update; internally throttled to 4 Hz sim time.
        // ac == null means no live aircraft (death/menu): a loss edge flushes the timeline.
        public void Sample(Aircraft ac, WsoFireControl fc, WsoDefense def, WsoEnergyEW ew, bool armed)
        {
            if (!_enabled) return;
            try
            {
                if (ac == null)
                {
                    if (_lastAc != null)
                    {
                        Event("AIRCRAFT_LOST", _lastAc.unitName ?? "");
                        _lastAc = null;
                        Flush();
                    }
                    return;
                }

                if (!ReferenceEquals(ac, _lastAc))
                {
                    _lastAc = ac;
                    _sortieId = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                    _nextSampleAt = 0f;
                    Event("NEW_SORTIE", ac.unitName ?? "");
                }

                if (Time.time < _nextSampleAt) return;
                _nextSampleAt = Time.time + SampleIntervalSec;

                Vector3 p = ac.transform.position;
                Vector3 v = ac.rb != null ? ac.rb.linearVelocity : Vector3.zero;
                Vector3 e = ac.transform.eulerAngles;
                string station = "";
                try
                {
                    var st = ac.weaponManager != null ? ac.weaponManager.currentWeaponStation : null;
                    if (st != null) station = st.WeaponInfo != null ? (st.WeaponInfo.shortName ?? st.WeaponInfo.weaponName ?? "") : "";
                }
                catch { }

                var plan = fc != null ? fc.PlannedIntent : default;
                string plannedId = "";
                string plannedName = "";
                try
                {
                    if (plan.Target != null)
                    {
                        plannedId = plan.Target.persistentID.ToString();
                        plannedName = plan.Target.unitName ?? "";
                    }
                }
                catch { }

                Enqueue(BuildSampleRow(
                    _sortieId, Time.time, DateTime.Now,
                    p.x, p.y, p.z, v.x, v.y, v.z, v.magnitude, e.y, e.x, e.z,
                    armed, station,
                    plannedId, plannedName,
                    fc != null ? fc.ActiveTargetDistKm : 0f,
                    fc != null && fc.LastWeapon != null ? (fc.LastWeapon.shortName ?? fc.LastWeapon.weaponName ?? "") : (plan.WeaponCode ?? ""),
                    fc != null ? fc.LastStatus : "",
                    def != null ? def.IncomingRadarCount : 0,
                    def != null ? def.IncomingIrCount : 0,
                    def != null ? def.FlareAmmo : 0,
                    def != null && def.JammerActive,
                    ew != null && ew.LaserActive,
                    ew != null ? ew.PowerCharge01 : 1f, "", ""));

                if (Time.unscaledTime >= _nextFlushAt)
                {
                    _nextFlushAt = Time.unscaledTime + 5f;
                    Flush();
                }
            }
            catch { /* recorder must never disturb the game loop */ }
        }

        public void Event(string name, string detail)
        {
            if (!_enabled) return;
            try
            {
                if (string.IsNullOrEmpty(_sortieId))
                    _sortieId = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                Enqueue(BuildSampleRow(
                    _sortieId, Time.time, DateTime.Now,
                    0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                    false, "", "", "", 0f, "", "", 0, 0, 0, false, false, 1f,
                    name ?? "", detail ?? ""));
                if (_pending.Count >= 64) Flush();
            }
            catch { }
        }

        private void Enqueue(string row)
        {
            _pending.Add(row);
            if (_pending.Count > MaxPendingRows)
            {
                _pending.RemoveRange(0, 1024);
                TotalDropped += 1024;
                if (!_dropWarned)
                {
                    _dropWarned = true;
                    SalvoPlugin.Logger?.LogWarning($"[SALVO][BlackBox] pending buffer overflow; dropping oldest rows (TotalDropped={TotalDropped}).");
                }
            }
        }

        public void Shutdown() => Flush();

        public void Flush()
        {
            if (_pending.Count == 0) return;
            try
            {
                string dir = Path.GetDirectoryName(_csvPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                if (File.Exists(_csvPath) && new FileInfo(_csvPath).Length > MaxCsvBytes)
                {
                    string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                    string prevPath = Path.Combine(dir ?? "", "flight_recorder_" + stamp + ".csv");
                    int suffix = 1;
                    while (File.Exists(prevPath))
                        prevPath = Path.Combine(dir ?? "", "flight_recorder_" + stamp + "_" + suffix++ + ".csv");
                    File.Move(_csvPath, prevPath);
                }

                if (!File.Exists(_csvPath) || new FileInfo(_csvPath).Length == 0)
                    File.WriteAllText(_csvPath, Header + Environment.NewLine, Utf8NoBom);

                int written = 0;
                bool flushed = false;
                using (var fs = new FileStream(_csvPath, FileMode.Append, FileAccess.Write, FileShare.Read))
                {
                    try
                    {
                        for (int i = 0; i < _pending.Count; i++)
                        {
                            byte[] bytes = Utf8NoBom.GetBytes(_pending[i] + "\n");
                            fs.Write(bytes, 0, bytes.Length);
                            written++;
                        }
                        fs.Flush();
                        flushed = true;
                    }
                    finally
                    {
                        // Drop only rows guaranteed written+flushed so a partial/tail I/O error never loses rows.
                        if (flushed && written > 0) _pending.RemoveRange(0, written);
                    }
                }
                _flushWarned = false;
            }
            catch (Exception ex)
            {
                if (!_flushWarned)
                {
                    _flushWarned = true;
                    SalvoPlugin.Logger.LogWarning($"[SALVO][BlackBox] flush failed: {ex.Message}");
                }
            }
        }

        internal static string BuildSampleRow(
            string sortieId, float tSim, DateTime tWall,
            float x, float y, float z, float vx, float vy, float vz, float speed,
            float hdg, float pitch, float roll, bool armed, string station,
            string plannedId, string plannedName, float plannedDistKm,
            string wpn, string status, int inRadar, int inIr, int flares,
            bool jammer, bool laser, float charge01, string evt, string detail)
        {
            var c = CultureInfo.InvariantCulture;
            bool isEvent = !string.IsNullOrEmpty(evt);
            var sb = new StringBuilder(256);
            sb.Append(Clean(sortieId)).Append(',')
              .Append(Finite(tSim).ToString("0.00", c)).Append(',')
              .Append(tWall.ToString("o", c)).Append(',')
              .Append(isEvent ? "EVENT" : "SAMPLE").Append(',')
              .Append(Finite(x).ToString("0", c)).Append(',').Append(Finite(y).ToString("0", c)).Append(',').Append(Finite(z).ToString("0", c)).Append(',')
              .Append(Finite(vx).ToString("0", c)).Append(',').Append(Finite(vy).ToString("0", c)).Append(',').Append(Finite(vz).ToString("0", c)).Append(',')
              .Append(Finite(speed).ToString("0", c)).Append(',')
              .Append(Finite(hdg).ToString("0", c)).Append(',').Append(Finite(pitch).ToString("0", c)).Append(',').Append(Finite(roll).ToString("0", c)).Append(',')
              .Append(armed ? "1" : "0").Append(',')
              .Append(Clean(station)).Append(',')
              .Append(Clean(plannedId)).Append(',')
              .Append(Clean(plannedName)).Append(',')
              .Append(Finite(plannedDistKm).ToString("0.00", c)).Append(',')
              .Append(Clean(wpn)).Append(',')
              .Append(Clean(status)).Append(',')
              .Append(inRadar).Append(',').Append(inIr).Append(',').Append(flares).Append(',')
              .Append(jammer ? "1" : "0").Append(',')
              .Append(laser ? "1" : "0").Append(',')
              .Append(Finite(charge01).ToString("0.00", c)).Append(',')
              .Append(Clean(evt)).Append(',')
              .Append(Clean(detail));
            return sb.ToString();
        }

        private static float Finite(float v) => (float.IsNaN(v) || float.IsInfinity(v)) ? 0f : v;

        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string clean = s.Replace(',', ' ').Replace('"', '\'').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (clean.Length > 0 && (clean[0] == '=' || clean[0] == '+' || clean[0] == '-' || clean[0] == '@'))
                clean = "'" + clean;
            return clean;
        }
    }
}
