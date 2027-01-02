using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace SALVO
{
    /// <summary>
    /// Opt-in localhost-only (127.0.0.1:7842) companion web server that mirrors the
    /// SALVO+ 20-OSB MFD and interactive TAC scope to a 2nd monitor, tablet, or USB LCD MFD
    /// (WinWing MIP / Thrustmaster Cougar). Strictly OFF by default; uses TcpListener so it
    /// works cleanly inside Mono without Windows HttpListener URLACL permissions.
    /// </summary>
    internal sealed class WsoMfdCompanionServer : IDisposable
    {
        public const int Port = 7842;
        public const string Url = "http://127.0.0.1:7842/";

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _acceptGeneration;

        private sealed class AcceptLoopState
        {
            public TcpListener Listener;
            public int Generation;
        }
        private volatile string _latestStateJson = "{\"inFlight\":false,\"armed\":false,\"preset\":\"AirFirst\",\"doctrine\":\"AirFirst\",\"flr\":true,\"ecm\":true,\"lsr\":true,\"pod\":true,\"aam\":\"Auto\",\"gunAmmo\":0,\"spotted\":0,\"rules\":0,\"rangeM\":36000,\"zone\":null,\"blips\":[]}";
        private float _nextSnapshotTime;
        private float _remoteRangeM = 36000f;

        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();

        // Wired by SalvoPlugin on main thread
        public Func<bool> GetArmed;
        public Action OnToggleArmed;
        public Action<Doctrine> SetDoctrine;
        public Action<string> SetPreset;
        public Func<string> GetPreset;
        public Func<Doctrine> GetDoctrine;
        public Func<bool> GetFlr;
        public Action<bool> SetFlr;
        public Func<bool> GetEcm;
        public Action<bool> SetEcm;
        public Func<bool> GetLsr;
        public Action<bool> SetLsr;
        public Func<bool> GetPod;
        public Action<bool> SetPod;
        public Func<AamInterceptMode> GetAam;
        public Action<AamInterceptMode> SetAam;
        public Func<Aircraft> GetAircraft;
        public Func<WsoFireControl> GetFireControl;
        public Func<WsoAdaptiveLearner> GetLearner;

        public bool IsRunning => _running;

        public void SetEnabled(bool enabled)
        {
            if (enabled && !_running) Start();
            else if (!enabled && _running) Stop();
        }

        public void Start()
        {
            if (_running) return;
            TcpListener listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, Port);
                listener.Start();
                int generation = Interlocked.Increment(ref _acceptGeneration);
                _listener = listener;
                _running = true;
                var thread = new Thread(AcceptLoop)
                {
                    IsBackground = true,
                    Name = "SALVO_MFD_Companion"
                };
                _acceptThread = thread;
                thread.Start(new AcceptLoopState { Listener = listener, Generation = generation });
                SalvoPlugin.Logger?.LogInfo($"[SALVO] MFD Export server started at {Url}");
            }
            catch (Exception ex)
            {
                _running = false;
                try { listener?.Stop(); } catch { }
                if (ReferenceEquals(_listener, listener)) _listener = null;
                SalvoPlugin.Logger?.LogWarning($"[SALVO] MFD Export server failed to bind {Url}: {ex.Message}");
            }
        }

        public void Stop(bool blocking = false)
        {
            _running = false;
            Interlocked.Increment(ref _acceptGeneration);
            var listener = _listener;
            _listener = null;
            try { listener?.Stop(); } catch { }
            var thread = _acceptThread;
            _acceptThread = null;
            // Never block the Unity main thread on a normal MFD toggle: closing the listener
            // wakes AcceptLoop, which exits asynchronously. Only brief-join on shutdown.
            if (blocking && thread != null && thread.IsAlive && thread != Thread.CurrentThread)
            {
                try { thread.Join(1000); } catch { }
            }
            while (_mainThreadQueue.TryDequeue(out _)) { }
        }

        public void Dispose() => Stop(true);

        public void TickMainThread()
        {
            if (!_running) return;
            int drained = 0;
            while (drained < 16 && _mainThreadQueue.TryDequeue(out Action act))
            {
                drained++;
                try { act?.Invoke(); } catch { }
            }
            if (Time.unscaledTime >= _nextSnapshotTime)
            {
                _nextSnapshotTime = Time.unscaledTime + 0.1f;
                _latestStateJson = BuildStateJson();
            }
        }

        private void AcceptLoop(object state)
        {
            var st = state as AcceptLoopState;
            if (st == null || st.Listener == null) return;
            TcpListener listener = st.Listener;
            int generation = st.Generation;
            while (_running && generation == Volatile.Read(ref _acceptGeneration))
            {
                TcpClient client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                    if (!_running || generation != Volatile.Read(ref _acceptGeneration))
                    {
                        try { client.Close(); } catch { }
                        break;
                    }
                    client.ReceiveTimeout = 2000;
                    client.SendTimeout = 2000;
                    ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                }
                catch
                {
                    try { client?.Close(); } catch { }
                    if (!_running || generation != Volatile.Read(ref _acceptGeneration)) break;
                    Thread.Sleep(50);
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                using (client)
                using (var ns = client.GetStream())
                {
                    byte[] buf = new byte[4096];
                    int read = ns.Read(buf, 0, buf.Length);
                    if (read <= 0) return;
                    string req = Encoding.UTF8.GetString(buf, 0, read);
                    int nl = req.IndexOf('\n');
                    if (nl < 0) return;
                    string firstLine = req.Substring(0, nl).Trim();
                    string[] parts = firstLine.Split(' ');
                    if (parts.Length < 2) return;
                    string method = parts[0];
                    string path = parts[1];

                    // Strict local-only origin gate: reject any foreign Origin before dispatch.
                    string origin = null;
                    string host = null;
                    int headerEnd = req.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    string headerBlock = headerEnd >= 0 ? req.Substring(0, headerEnd) : req;
                    string[] headerLines = headerBlock.Split('\n');
                    for (int li = 1; li < headerLines.Length; li++)
                    {
                        string line = headerLines[li].Trim();
                        if (origin == null && line.StartsWith("Origin:", StringComparison.OrdinalIgnoreCase))
                            origin = line.Substring(7).Trim();
                        else if (host == null && line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                            host = line.Substring(5).Trim();
                    }
                    if (origin != null &&
                        !string.Equals(origin, "http://127.0.0.1:7842", StringComparison.Ordinal) &&
                        !string.Equals(origin, "http://localhost:7842", StringComparison.Ordinal))
                    {
                        WriteHttp(ns, "403 Forbidden", "text/plain", "forbidden");
                        return;
                    }

                    if (method == "GET" && (path == "/" || path.StartsWith("/index", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (!IsAllowedHost(host))
                        {
                            WriteHttp(ns, "403 Forbidden", "text/plain", "forbidden");
                            return;
                        }
                        WriteHttp(ns, "200 OK", "text/html; charset=utf-8", HtmlPage);
                    }
                    else if (method == "GET" && path.StartsWith("/api/state", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!IsAllowedHost(host))
                        {
                            WriteHttp(ns, "403 Forbidden", "text/plain", "forbidden");
                            return;
                        }
                        WriteHttp(ns, "200 OK", "application/json; charset=utf-8", _latestStateJson);
                    }
                    else if (method == "POST" && path.StartsWith("/api/cmd", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!IsAllowedHost(host))
                        {
                            WriteHttp(ns, "403 Forbidden", "text/plain", "forbidden");
                            return;
                        }
                        int bodyIdx = req.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                        string body = bodyIdx >= 0 ? req.Substring(bodyIdx + 4) : "";
                        EnqueueCommand(body);
                        WriteHttp(ns, "200 OK", "application/json; charset=utf-8", "{\"ok\":true}");
                    }
                    else if (method == "OPTIONS")
                    {
                        WriteHttp(ns, "204 No Content", "text/plain", "");
                    }
                    else
                    {
                        WriteHttp(ns, "404 Not Found", "text/plain", "not found");
                    }
                }
            }
            catch { }
        }

        private static bool IsAllowedHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            return string.Equals(host, "127.0.0.1:7842", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(host, "localhost:7842", StringComparison.OrdinalIgnoreCase);
        }

        private static void WriteHttp(NetworkStream ns, string status, string contentType, string body)
        {
            byte[] payload = Encoding.UTF8.GetBytes(body ?? "");
            string hdr =
                "HTTP/1.1 " + status + "\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + payload.Length + "\r\n" +
                "Cache-Control: no-store\r\n" +
                "Access-Control-Allow-Origin: http://127.0.0.1:7842\r\n" +
                "Access-Control-Allow-Headers: Content-Type\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
            ns.Write(hdrBytes, 0, hdrBytes.Length);
            if (payload.Length > 0) ns.Write(payload, 0, payload.Length);
        }

        private void EnqueueCommand(string raw)
        {
            // Tiny key=value parser (zero JSON dependency): cmd=preset&val=SEADFirst
            string cmd = GetQueryVal(raw, "cmd");
            string val = GetQueryVal(raw, "val");
            if (string.IsNullOrEmpty(cmd)) return;

            if (cmd == "preset" && !string.IsNullOrEmpty(val))
            {
                _mainThreadQueue.Enqueue(() =>
                {
                    if (Enum.TryParse(val, true, out Doctrine doc)) SetDoctrine?.Invoke(doc);
                    SetPreset?.Invoke(val);
                });
            }
            else if (cmd == "ew")
            {
                _mainThreadQueue.Enqueue(() =>
                {
                    switch (val)
                    {
                        case "flr": SetFlr?.Invoke(!(GetFlr != null && GetFlr())); break;
                        case "ecm": SetEcm?.Invoke(!(GetEcm != null && GetEcm())); break;
                        case "lsr": SetLsr?.Invoke(!(GetLsr != null && GetLsr())); break;
                        case "pod": SetPod?.Invoke(!(GetPod != null && GetPod())); break;
                        case "aam":
                            {
                                var cur = GetAam != null ? GetAam() : AamInterceptMode.Auto;
                                var next = cur == AamInterceptMode.Auto ? AamInterceptMode.SelfOnly
                                    : (cur == AamInterceptMode.SelfOnly ? AamInterceptMode.AlliesAndSelf
                                    : (cur == AamInterceptMode.AlliesAndSelf ? AamInterceptMode.Off : AamInterceptMode.Auto));
                                SetAam?.Invoke(next);
                                break;
                            }
                    }
                });
            }
            else if (cmd == "arm")
            {
                _mainThreadQueue.Enqueue(() => OnToggleArmed?.Invoke());
            }
            else if (cmd == "zoom")
            {
                _mainThreadQueue.Enqueue(() =>
                {
                    _remoteRangeM = _remoteRangeM < 20000f ? 36000f : (_remoteRangeM < 50000f ? 72000f : 18000f);
                });
            }
            else if (cmd == "zone")
            {
                if (float.TryParse(GetQueryVal(raw, "nx"), NumberStyles.Float, CultureInfo.InvariantCulture, out float nx) &&
                    float.TryParse(GetQueryVal(raw, "ny"), NumberStyles.Float, CultureInfo.InvariantCulture, out float ny))
                {
                    nx = Mathf.Clamp(nx, -1f, 1f);
                    ny = Mathf.Clamp(ny, -1f, 1f);
                    _mainThreadQueue.Enqueue(() =>
                    {
                        var ac = GetAircraft?.Invoke();
                        var fc = GetFireControl?.Invoke();
                        if (ac == null || ac.disabled || fc == null) return;
                        Vector3 fwd = ac.transform.forward;
                        float yaw = Mathf.Atan2(fwd.x, fwd.z);
                        float cosY = Mathf.Cos(yaw);
                        float sinY = Mathf.Sin(yaw);
                        float rx = nx * _remoteRangeM;
                        float rz = ny * _remoteRangeM;
                        float wx = rx * cosY + rz * sinY;
                        float wz = -rx * sinY + rz * cosY;
                        Vector3 localPos = ac.transform.position + new Vector3(wx, 0f, wz);
                        Vector3 gVec = localPos - Datum.originPosition;
                        fc.SetPriorityZone(new GlobalPosition(gVec.x, gVec.y, gVec.z));
                    });
                }
            }
        }

        private static string GetQueryVal(string raw, string key)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string[] pairs = raw.Trim().Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                int eq = pairs[i].IndexOf('=');
                if (eq <= 0) continue;
                if (string.Equals(pairs[i].Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(pairs[i].Substring(eq + 1).Trim());
            }
            return "";
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", "");
        }

        private string BuildStateJson()
        {
            var ac = GetAircraft?.Invoke();
            var fc = GetFireControl?.Invoke();
            var lrn = GetLearner?.Invoke();
            bool inFlight = ac != null && !ac.disabled;
            bool armed = GetArmed != null && GetArmed();
            string preset = GetPreset != null ? GetPreset() : "AirFirst";
            string doc = (GetDoctrine != null ? GetDoctrine() : Doctrine.AirFirst).ToString();
            bool flr = GetFlr != null && GetFlr();
            bool ecm = GetEcm != null && GetEcm();
            bool lsr = GetLsr != null && GetLsr();
            bool pod = GetPod != null && GetPod();
            string aam = (GetAam != null ? GetAam() : AamInterceptMode.Auto).ToString();
            int gunAmmo = fc != null && inFlight ? fc.GunAmmoCount : 0;
            int rules = lrn != null ? lrn.RuleCount : 0;

            var sb = new StringBuilder(1024);
            sb.Append("{\"inFlight\":").Append(inFlight ? "true" : "false")
              .Append(",\"armed\":").Append(armed ? "true" : "false")
              .Append(",\"preset\":\"").Append(Esc(preset))
              .Append("\",\"doctrine\":\"").Append(Esc(doc))
              .Append("\",\"flr\":").Append(flr ? "true" : "false")
              .Append(",\"ecm\":").Append(ecm ? "true" : "false")
              .Append(",\"lsr\":").Append(lsr ? "true" : "false")
              .Append(",\"pod\":").Append(pod ? "true" : "false")
              .Append(",\"aam\":\"").Append(aam)
              .Append("\",\"gunAmmo\":").Append(gunAmmo)
              .Append(",\"rules\":").Append(rules)
              .Append(",\"rangeM\":").Append(Mathf.RoundToInt(_remoteRangeM));

            int spottedCount = 0;
            if (inFlight && fc != null)
            {
                Vector3 acPos = ac.transform.position;
                Vector3 fwd = ac.transform.forward;
                float yaw = Mathf.Atan2(fwd.x, fwd.z);
                float cosY = Mathf.Cos(yaw);
                float sinY = Mathf.Sin(yaw);

                if (fc.HasPriorityZone)
                {
                    Vector3 zr = fc.PriorityZonePos.ToLocalPosition() - acPos;
                    float zrx = zr.x * cosY - zr.z * sinY;
                    float zrz = zr.x * sinY + zr.z * cosY;
                    sb.Append(",\"zone\":{\"x\":").Append((zrx / _remoteRangeM).ToString("0.000", CultureInfo.InvariantCulture))
                      .Append(",\"y\":").Append((zrz / _remoteRangeM).ToString("0.000", CultureInfo.InvariantCulture))
                      .Append(",\"r\":").Append((fc.PriorityZoneRadius / _remoteRangeM).ToString("0.000", CultureInfo.InvariantCulture)).Append("}");
                }
                else sb.Append(",\"zone\":null");

                sb.Append(",\"blips\":[");
                var list = fc.SpottedEnemies;
                spottedCount = list != null ? list.Count : 0;
                int max = Mathf.Min(32, spottedCount);
                bool first = true;
                for (int i = 0; i < max; i++)
                {
                    var u = list[i];
                    if (u == null || u.disabled) continue;
                    Vector3 rel = u.transform.position - acPos;
                    float rx = rel.x * cosY - rel.z * sinY;
                    float rz = rel.x * sinY + rel.z * cosY;
                    bool empty = fc.IsUnitEmptyEnemy(u);
                    bool hi = u is Aircraft || WsoDoctrineStore.Classify(u) == TargetCategory.SamRadarAA;
                    string col = empty ? "#7d9690" : (hi ? "#ff3b52" : "#ff9e2c");
                    string nm = u.unitName;
                    if (string.IsNullOrEmpty(nm) && u.definition != null) nm = u.definition.unitName;
                    if (string.IsNullOrEmpty(nm)) nm = u.name;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"x\":").Append((rx / _remoteRangeM).ToString("0.000", CultureInfo.InvariantCulture))
                      .Append(",\"y\":").Append((rz / _remoteRangeM).ToString("0.000", CultureInfo.InvariantCulture))
                      .Append(",\"c\":\"").Append(col)
                      .Append("\",\"n\":\"").Append(Esc(nm)).Append("\"}");
                }
                sb.Append("]");
            }
            else
            {
                sb.Append(",\"zone\":null,\"blips\":[")
                  .Append("{\"x\":0.09,\"y\":-0.02,\"c\":\"#ff3b52\",\"n\":\"CRICKET 3.4k\"},")
                  .Append("{\"x\":-0.38,\"y\":0.34,\"c\":\"#ff3b52\",\"n\":\"SAM 14k\"},")
                  .Append("{\"x\":0.42,\"y\":0.48,\"c\":\"#ff3b52\",\"n\":\"CRZ 22k\"},")
                  .Append("{\"x\":-0.32,\"y\":-0.26,\"c\":\"#7d9690\",\"n\":\"EMPTY 9k\"},")
                  .Append("{\"x\":0.32,\"y\":-0.32,\"c\":\"#4dd2ff\",\"n\":\"ALLY 15%\"}")
                  .Append("]");
            }
            sb.Append(",\"spotted\":").Append(spottedCount).Append("}");
            return sb.ToString();
        }

        private const string HtmlPage = @"<!doctype html><html><head><meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1'>
<title>SALVO+ MFD</title>
<style>
*{box-sizing:border-box;margin:0;padding:0;font-family:Consolas,monospace;user-select:none}
body{background:#0b0d0f;color:#eaf4f1;display:flex;align-items:center;justify-content:center;min-height:100vh}
.bezel{background:linear-gradient(180deg,#1e2226,#15181b);border:2px solid #3a4045;border-radius:10px;padding:12px;display:grid;grid-template-rows:44px 1fr 44px;grid-template-columns:64px 1fr 64px;gap:8px;width:min(98vw,960px);height:min(98vh,740px);box-shadow:0 12px 40px #000}
.rail-h{grid-column:1/4;display:flex;justify-content:space-around;align-items:center;gap:6px}
.rail-v{display:flex;flex-direction:column;justify-content:space-around;gap:6px}
button{background:#121518;color:#a9c0ba;border:1px solid #3d4448;border-radius:5px;padding:6px 10px;font-weight:700;font-size:12px;cursor:pointer;min-width:56px;min-height:32px;transition:.1s}
button:hover{border-color:#52ed82;color:#fff}
button.on{border-color:#52ed82;color:#eaf4f1;box-shadow:inset 0 -3px 0 #52ed82}
button.ew{border-color:#b06bfa;box-shadow:inset 0 -3px 0 #b06bfa}
button.arm{border-color:#fa9424;color:#ffb447}
.screen{background:#06110a;border:2px solid #020403;border-radius:6px;position:relative;display:flex;flex-direction:column;align-items:center;justify-content:center;overflow:hidden}
canvas{width:100%;height:100%;display:block;cursor:crosshair}
.hud{position:absolute;top:8px;left:12px;right:12px;display:flex;justify-content:space-between;font-size:12px;color:#5cff96;pointer-events:none}
.bot{position:absolute;bottom:8px;left:12px;right:12px;display:flex;justify-content:space-between;font-size:11px;color:#a9c0ba;pointer-events:none}
</style></head><body><div class='bezel'>
<div class='rail-h'>
<button id='p_AirFirst' onclick=""cmd('preset','AirFirst')"">AIR</button>
<button id='p_SEADFirst' onclick=""cmd('preset','SEADFirst')"">SEAD</button>
<button id='p_HeavyFirst' onclick=""cmd('preset','HeavyFirst')"">HEAVY</button>
<button id='p_Economy' onclick=""cmd('preset','Economy')"">ECON</button>
<button id='p_Custom' onclick=""cmd('preset','Custom')"">CUST</button>
</div>
<div class='rail-v'>
<button id='e_flr' onclick=""cmd('ew','flr')"">FLR</button>
<button id='e_ecm' onclick=""cmd('ew','ecm')"">ECM</button>
<button id='e_lsr' onclick=""cmd('ew','lsr')"">LSR</button>
<button id='e_pod' onclick=""cmd('ew','pod')"">POD</button>
<button id='e_aam' onclick=""cmd('ew','aam')"">AAM</button>
</div>
<div class='screen'>
<div class='hud'><span id='mode'>SALVO+ MFD</span><span id='rng'>36 km</span></div>
<canvas id='c' width='600' height='600'></canvas>
<div class='bot'><span id='stat'>SPOT: 0 | GUN: 0</span><span>CLICK: ZONE [5]</span></div>
</div>
<div class='rail-v'>
<button onclick=""cmd('zoom','')"">ZOOM</button>
<button id='b_arm' onclick=""cmd('arm','')"">WSO</button>
</div>
<div class='rail-h'>
<span style='font-size:11px;color:#7d9690'>SALVO+ v1.0.9 2ND-SCREEN / HARDWARE MFD (127.0.0.1:7842)</span>
</div></div>
<script>
const cv=document.getElementById('c'),ctx=cv.getContext('2d');
let st=null,ang=0;
function cmd(c,v){fetch('/api/cmd',{method:'POST',body:'cmd='+c+'&val='+encodeURIComponent(v||'')})}
cv.addEventListener('pointerdown',e=>{
 const r=cv.getBoundingClientRect();
 const nx=((e.clientX-r.left)/r.width-0.5)*2;
 const ny=(0.5-(e.clientY-r.top)/r.height)*2;
 fetch('/api/cmd',{method:'POST',body:'cmd=zone&nx='+nx.toFixed(3)+'&ny='+ny.toFixed(3)});
});
async function poll(){
 try{
  const res=await fetch('/api/state',{cache:'no-store'});
  st=await res.json();
  document.getElementById('mode').textContent=st.inFlight?'LIVE SCOPE // '+st.preset.toUpperCase():'HANGAR // 3-BAND DEMO';
  document.getElementById('rng').textContent=Math.round(st.rangeM/1000)+' km';
  document.getElementById('stat').textContent='SPOT: '+st.spotted+' | GUN: '+st.gunAmmo+' | RULES: '+st.rules;
  ['AirFirst','SEADFirst','HeavyFirst','Economy','Custom'].forEach(p=>document.getElementById('p_'+p).classList.toggle('on',st.preset.toLowerCase()==p.toLowerCase()));
  document.getElementById('e_flr').classList.toggle('on',st.flr);
  document.getElementById('e_ecm').classList.toggle('ew',st.ecm);
  document.getElementById('e_lsr').classList.toggle('on',st.lsr);
  document.getElementById('e_pod').classList.toggle('ew',st.pod);
  document.getElementById('e_aam').textContent='AAM\n'+st.aam.substring(0,4).toUpperCase();
  document.getElementById('e_aam').classList.toggle('on',st.aam!=='Off');
  const arm=document.getElementById('b_arm');arm.textContent=st.armed?'ON':'SAFE';arm.classList.toggle('on',st.armed);arm.classList.toggle('arm',!st.armed);
 }catch{}
 setTimeout(poll,100);
}
function draw(){
 const w=cv.width,h=cv.height,cx=w/2,cy=h/2,R=Math.min(w,h)*0.45;
 ctx.fillStyle='#06110a';ctx.fillRect(0,0,w,h);
 ctx.strokeStyle='rgba(92,255,150,0.35)';ctx.lineWidth=1.5;
 [1/6,0.5,1].forEach(f=>{ctx.beginPath();ctx.arc(cx,cy,R*f,0,Math.PI*2);ctx.stroke();});
 ctx.beginPath();ctx.moveTo(cx-R,cy);ctx.lineTo(cx+R,cy);ctx.moveTo(cx,cy-R);ctx.lineTo(cx,cy+R);ctx.stroke();
 ang=(ang+0.02)%6.283;
 const g=ctx.createLinearGradient(cx,cy,cx+Math.sin(ang)*R,cy-Math.cos(ang)*R);
 g.addColorStop(0,'rgba(92,255,150,0.35)');g.addColorStop(1,'rgba(92,255,150,0)');
 ctx.strokeStyle=g;ctx.lineWidth=3;ctx.beginPath();ctx.moveTo(cx,cy);ctx.lineTo(cx+Math.sin(ang)*R,cy-Math.cos(ang)*R);ctx.stroke();
 if(st){
  if(st.zone){ctx.fillStyle='rgba(255,158,44,0.22)';ctx.strokeStyle='#ff9e2c';ctx.beginPath();ctx.arc(cx+st.zone.x*R,cy-st.zone.y*R,Math.max(12,st.zone.r*R),0,Math.PI*2);ctx.fill();ctx.stroke();}
  st.blips.forEach(b=>{
   const d=Math.hypot(b.x,b.y);const s=d>1?1/d:1;
   const x=cx+b.x*s*R,y=cy-b.y*s*R;
   ctx.fillStyle=b.c;ctx.beginPath();ctx.arc(x,y,5,0,Math.PI*2);ctx.fill();
   ctx.fillStyle='#eaf4f1';ctx.font='11px Consolas';ctx.fillText(b.n,x+7,y+4);
  });
 }
 ctx.strokeStyle='#fff';ctx.lineWidth=2;ctx.beginPath();ctx.moveTo(cx,cy-8);ctx.lineTo(cx-6,cy+6);ctx.lineTo(cx+6,cy+6);ctx.closePath();ctx.stroke();
 requestAnimationFrame(draw);
}
poll();draw();
</script></body></html>";
    }
}
