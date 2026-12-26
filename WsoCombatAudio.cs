using System;
using UnityEngine;

namespace SALVO
{
    /// <summary>
    /// Procedural PCM cockpit audio synthesizer for SALVO v1.0.
    /// Generates 16 tiny mono 22,050 Hz clips, zero external files,
    /// with per-event unscaled cooldowns and silent visual-only degradation on error.
    /// </summary>
    public sealed class WsoCombatAudio : IDisposable
    {
        private const int SampleRate = 22050;
        private const float TwoPi = Mathf.PI * 2f;

        private const float CdLaunch = 0.60f;
        private const float CdLaser = 0.35f;
        private const float CdSplash = 0.30f;
        private const float CdThreat = 2.00f;
        private const float CdJamLock = 1.80f;
        private const float CdNotched = 1.50f;
        private const float CdThreatEvaded = 1.20f;
        private const float CdWinchester = 4.00f;
        private const float CdLastStand = 1.00f;
        private const float CdLowPower = 8.00f;
        private const float CdRearmed = 3.00f;

        private AudioSource _source;
        private bool _built;

        private AudioClip _clipClickSoft;
        private AudioClip _clipToggleOn;
        private AudioClip _clipToggleOff;
        private AudioClip _clipArmed;
        private AudioClip _clipSafe;
        private AudioClip _clipLaunch;
        private AudioClip _clipLaser;
        private AudioClip _clipSplash;
        private AudioClip _clipThreat;
        private AudioClip _clipJamLock;
        private AudioClip _clipNotched;
        private AudioClip _clipThreatEvaded;
        private AudioClip _clipWinchester;
        private AudioClip _clipLastStand;
        private AudioClip _clipLowPower;
        private AudioClip _clipRearmed;

        private float _lastLaunch = -10f;
        private float _lastLaser = -10f;
        private float _lastSplash = -10f;
        private float _lastThreat = -10f;
        private float _lastJamLock = -10f;
        private float _lastNotched = -10f;
        private float _lastThreatEvaded = -10f;
        private float _lastWinchester = -10f;
        private float _lastLastStand = -10f;
        private float _lastLowPower = -20f;
        private float _lastRearmed = -10f;

        private uint _rngState = 0x5A170001u;

        public bool Enabled { get; set; } = true;
        public float Volume { get; set; } = 0.70f;
        public AudioSoundPack SoundPack { get; private set; } = AudioSoundPack.Tactical;

        internal bool HasAllClips =>
            _clipClickSoft != null && _clipToggleOn != null && _clipToggleOff != null &&
            _clipArmed != null && _clipSafe != null && _clipLaunch != null &&
            _clipLaser != null && _clipSplash != null && _clipThreat != null &&
            _clipJamLock != null && _clipNotched != null && _clipThreatEvaded != null &&
            _clipWinchester != null && _clipLastStand != null && _clipLowPower != null &&
            _clipRearmed != null;

        public void SetSoundPack(AudioSoundPack pack)
        {
            if (_built && SoundPack == pack) return;
            SoundPack = pack;
            if (_built)
            {
                // Stop playback before destroying clips so a playing clip is never destroyed mid-flight.
                if (_source != null) { try { _source.Stop(); } catch { } }
                Dispose();
                RebuildClips();
            }
        }

        public void PlayPreview()
        {
            PlayClip(_clipLaunch != null ? _clipLaunch : _clipArmed, 0.88f);
        }

        public void EnsureInitialized(GameObject host)
        {
            if (host != null && _source == null)
            {
                try
                {
                    _source = host.GetComponent<AudioSource>();
                    if (_source == null)
                        _source = host.AddComponent<AudioSource>();

                    _source.spatialBlend = 0f;
                    _source.ignoreListenerPause = true;
                    _source.playOnAwake = false;
                }
                catch
                {
                    _source = null;
                }
            }

            if (_built) return;
            RebuildClips();
        }

        private void RebuildClips()
        {
            _clipClickSoft    = BuildClickSoft();
            _clipToggleOn     = BuildToggleClip(true);
            _clipToggleOff    = BuildToggleClip(false);
            _clipArmed        = BuildArmedClip(true);
            _clipSafe         = BuildArmedClip(false);
            _clipLaunch       = BuildLaunch();
            _clipLaser        = BuildLaserIntercept();
            _clipSplash       = BuildSplash();
            _clipThreat       = BuildThreatAlert();
            _clipJamLock      = BuildJamLock();
            _clipNotched      = BuildNotched();
            _clipThreatEvaded = BuildThreatEvaded();
            _clipWinchester   = BuildWinchester();
            _clipLastStand    = BuildLastStand();
            _clipLowPower     = BuildLowPower();
            _clipRearmed      = BuildRearmed();
            // Only mark built when every clip succeeded so transient failures can retry.
            _built = HasAllClips;
        }

        public void PlayClickSoft()
        {
            PlayClip(_clipClickSoft, 0.55f);
        }

        public void PlayToggle(bool on)
        {
            PlayClip(on ? _clipToggleOn : _clipToggleOff, 0.72f);
        }

        public void PlayArmed(bool armed)
        {
            PlayClip(armed ? _clipArmed : _clipSafe, 0.85f);
        }

        public void PlayLaunch()
        {
            float now = Time.unscaledTime;
            if (now - _lastLaunch < CdLaunch) return;
            _lastLaunch = now;
            PlayClip(_clipLaunch, 0.90f);
        }

        public void PlayLaserIntercept()
        {
            float now = Time.unscaledTime;
            if (now - _lastLaser < CdLaser) return;
            _lastLaser = now;
            PlayClip(_clipLaser, 0.70f);
        }

        public void PlaySplash()
        {
            float now = Time.unscaledTime;
            if (now - _lastSplash < CdSplash) return;
            _lastSplash = now;
            PlayClip(_clipSplash, 0.78f);
        }

        public void PlayThreatAlert()
        {
            float now = Time.unscaledTime;
            if (now - _lastThreat < CdThreat) return;
            _lastThreat = now;
            PlayClip(_clipThreat, 0.92f);
        }

        public void PlayJamLock()
        {
            float now = Time.unscaledTime;
            if (now - _lastJamLock < CdJamLock) return;
            _lastJamLock = now;
            PlayClip(_clipJamLock, 0.62f);
        }

        public void PlayNotched()
        {
            float now = Time.unscaledTime;
            if (now - _lastNotched < CdNotched) return;
            _lastNotched = now;
            PlayClip(_clipNotched, 0.72f);
        }

        public void PlayThreatEvaded()
        {
            float now = Time.unscaledTime;
            if (now - _lastThreatEvaded < CdThreatEvaded) return;
            _lastThreatEvaded = now;
            PlayClip(_clipThreatEvaded, 0.64f);
        }

        public void PlayWinchester()
        {
            float now = Time.unscaledTime;
            if (now - _lastWinchester < CdWinchester) return;
            _lastWinchester = now;
            PlayClip(_clipWinchester, 0.85f);
        }

        public void PlayLastStand()
        {
            float now = Time.unscaledTime;
            if (now - _lastLastStand < CdLastStand) return;
            _lastLastStand = now;
            PlayClip(_clipLastStand, 0.94f);
        }

        public void PlayLowPower()
        {
            float now = Time.unscaledTime;
            if (now - _lastLowPower < CdLowPower) return;
            _lastLowPower = now;
            PlayClip(_clipLowPower, 0.65f);
        }

        public void PlayRearmed()
        {
            float now = Time.unscaledTime;
            if (now - _lastRearmed < CdRearmed) return;
            _lastRearmed = now;
            PlayClip(_clipRearmed, 0.76f);
        }

        public void Dispose()
        {
            if (_source != null) { try { _source.Stop(); } catch { } }
            DestroyClip(ref _clipClickSoft);
            DestroyClip(ref _clipToggleOn);
            DestroyClip(ref _clipToggleOff);
            DestroyClip(ref _clipArmed);
            DestroyClip(ref _clipSafe);
            DestroyClip(ref _clipLaunch);
            DestroyClip(ref _clipLaser);
            DestroyClip(ref _clipSplash);
            DestroyClip(ref _clipThreat);
            DestroyClip(ref _clipJamLock);
            DestroyClip(ref _clipNotched);
            DestroyClip(ref _clipThreatEvaded);
            DestroyClip(ref _clipWinchester);
            DestroyClip(ref _clipLastStand);
            DestroyClip(ref _clipLowPower);
            DestroyClip(ref _clipRearmed);
            _built = false;
        }

        private void PlayClip(AudioClip clip, float gain)
        {
            if (!Enabled || clip == null || _source == null) return;
            float vol = Mathf.Clamp01(Volume) * gain;
            if (vol <= 0.001f) return;
            try
            {
                _source.PlayOneShot(clip, vol);
            }
            catch
            {
                // Silent visual-only fallback.
            }
        }

        private static AudioClip CreateClip(string name, float[] samples)
        {
            try
            {
                var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
                if (clip != null)
                {
                    clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    clip.SetData(samples, 0);
                }
                return clip;
            }
            catch
            {
                return null;
            }
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip == null) return;
            try { UnityEngine.Object.Destroy(clip); } catch { }
            clip = null;
        }

        private float NextNoise()
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x;
            return (x & 0xFFFFu) / 32767.5f - 1f;
        }

        private static float Envelope(float t, float dur, float attack, float decayPow)
        {
            if (t < 0f || t > dur) return 0f;
            float a = attack > 0f ? Mathf.Clamp01(t / attack) : 1f;
            float d = Mathf.Pow(Mathf.Clamp01(1f - t / dur), decayPow);
            return a * d;
        }

        private float PitchScale =>
            SoundPack == AudioSoundPack.AceCombat ? 1.18f :
            (SoundPack == AudioSoundPack.Analog ? 0.72f : 1.0f);

        private float ShapeWave(float phase)
        {
            if (SoundPack == AudioSoundPack.AceCombat)
                return Mathf.Sin(phase) * 0.70f + Mathf.Sin(phase * 2f) * 0.22f + Mathf.Sin(phase * 3f) * 0.08f;
            if (SoundPack == AudioSoundPack.Analog)
            {
                float s = Mathf.Sin(phase) + 0.30f * Mathf.Sin(phase * 3f);
                return (float)Math.Tanh(s * 1.15f);
            }
            return Mathf.Sin(phase);
        }

        private AudioClip BuildClickSoft()
        {
            float dur = SoundPack == AudioSoundPack.Analog ? 0.024f : (SoundPack == AudioSoundPack.AceCombat ? 0.016f : 0.018f);
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float lp = 0f;
            float f = 1800f * PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                lp = lp * (SoundPack == AudioSoundPack.Analog ? 0.75f : 0.65f) + NextNoise() * (SoundPack == AudioSoundPack.Analog ? 0.25f : 0.35f);
                float blip = ShapeWave(TwoPi * f * t);
                float env = Envelope(t, dur, 0.001f, SoundPack == AudioSoundPack.Analog ? 2.0f : 2.4f);
                data[i] = Mathf.Clamp((lp * 0.42f + blip * 0.58f) * env * 0.45f, -1f, 1f);
            }
            return CreateClip("SALVO_ClickSoft", data);
        }

        private AudioClip BuildToggleClip(bool on)
        {
            float ps = PitchScale;
            if (SoundPack == AudioSoundPack.AceCombat)
                return on ? BuildChirp("SALVO_ToggleOn", 0.062f, 980f * ps, 1520f * ps, 0.44f)
                          : BuildChirp("SALVO_ToggleOff", 0.068f, 760f * ps, 420f * ps, 0.42f);
            if (SoundPack == AudioSoundPack.Analog)
                return on ? BuildChirp("SALVO_ToggleOn", 0.088f, 720f * ps, 980f * ps, 0.44f)
                          : BuildChirp("SALVO_ToggleOff", 0.095f, 580f * ps, 360f * ps, 0.42f);
            return on ? BuildChirp("SALVO_ToggleOn", 0.070f, 880f, 1320f, 0.42f)
                      : BuildChirp("SALVO_ToggleOff", 0.080f, 660f, 440f, 0.40f);
        }

        private AudioClip BuildArmedClip(bool armed)
        {
            float ps = PitchScale;
            if (SoundPack == AudioSoundPack.AceCombat)
                return armed
                    ? BuildChordSeq("SALVO_Armed", new[] { 587.33f * ps, 880.00f * ps, 1174.66f * ps }, 0.058f, 0.44f)
                    : BuildChordSeq("SALVO_Safe", new[] { 493.88f * ps, 329.63f * ps }, 0.068f, 0.42f);
            if (SoundPack == AudioSoundPack.Analog)
                return armed
                    ? BuildChordSeq("SALVO_Armed", new[] { 392.00f, 493.88f, 587.33f }, 0.082f, 0.44f)
                    : BuildChordSeq("SALVO_Safe", new[] { 329.63f, 220.00f }, 0.090f, 0.42f);
            return armed
                ? BuildChordSeq("SALVO_Armed", new[] { 523.25f, 659.25f, 783.99f }, 0.070f, 0.42f)
                : BuildChordSeq("SALVO_Safe", new[] { 392.00f, 261.63f }, 0.080f, 0.40f);
        }

        private AudioClip BuildChirp(string name, float dur, float f0, float f1, float amp)
        {
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float k = t / dur;
                float freq = Mathf.Lerp(f0, f1, k);
                phase += TwoPi * freq / SampleRate;
                float env = Envelope(t, dur, 0.004f, 1.8f);
                data[i] = Mathf.Clamp(ShapeWave(phase) * env * amp, -1f, 1f);
            }
            return CreateClip(name, data);
        }

        private AudioClip BuildChordSeq(string name, float[] freqs, float stepDur, float amp)
        {
            float totalDur = stepDur * freqs.Length;
            int n = Mathf.RoundToInt(SampleRate * totalDur);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                int idx = Mathf.Min(freqs.Length - 1, (int)(t / stepDur));
                float localT = t - idx * stepDur;
                phase += TwoPi * freqs[idx] / SampleRate;
                float env = Envelope(localT, stepDur, 0.005f, 1.5f);
                float harmonic = ShapeWave(phase) * 0.80f + Mathf.Sin(phase * 2f) * 0.20f;
                data[i] = Mathf.Clamp(harmonic * env * amp, -1f, 1f);
            }
            return CreateClip(name, data);
        }

        private AudioClip BuildLaunch()
        {
            float dur = SoundPack == AudioSoundPack.AceCombat ? 0.145f : (SoundPack == AudioSoundPack.Analog ? 0.160f : 0.130f);
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float thudPhase = 0f;
            float pipPhase = 0f;
            float ps = PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float fThud = Mathf.Lerp(160f * ps, 58f * (SoundPack == AudioSoundPack.Analog ? 0.85f : 1f), Mathf.Clamp01(t / 0.075f));
                thudPhase += TwoPi * fThud / SampleRate;
                float thud = (ShapeWave(thudPhase) * 0.8f + NextNoise() * 0.2f) * Envelope(t, 0.085f, 0.002f, 2.2f);
                float pip = 0f;
                if (t >= 0.042f)
                {
                    float pt = t - 0.042f;
                    float fPip = SoundPack == AudioSoundPack.AceCombat ? Mathf.Lerp(1760f, 2350f, Mathf.Clamp01(pt / 0.08f))
                        : (SoundPack == AudioSoundPack.Analog ? 980f : 1568f);
                    pipPhase += TwoPi * fPip / SampleRate;
                    pip = ShapeWave(pipPhase) * Envelope(pt, dur - 0.042f, 0.003f, 1.9f) * 0.56f;
                }
                data[i] = Mathf.Clamp((thud * 0.58f + pip) * 0.86f, -1f, 1f);
            }
            return CreateClip("SALVO_Launch", data);
        }

        private AudioClip BuildLaserIntercept()
        {
            const float dur = 0.110f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float phase = 0f;
            float ps = PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(2400f * ps, 1100f * ps, t / dur);
                phase += TwoPi * freq / SampleRate;
                float sig = ShapeWave(phase) * 0.72f + Mathf.Sin(phase * 1.5f) * 0.28f;
                data[i] = Mathf.Clamp(sig * Envelope(t, dur, 0.002f, 1.9f) * 0.42f, -1f, 1f);
            }
            return CreateClip("SALVO_LaserIntercept", data);
        }

        private AudioClip BuildSplash()
        {
            if (SoundPack == AudioSoundPack.AceCombat)
                return BuildChordSeq("SALVO_Splash", new[] { 659.25f, 880.00f, 1318.51f }, 0.055f, 0.46f);
            const float dur = 0.140f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float f = 440f * PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                if (t < 0.062f)
                    s = ShapeWave(TwoPi * f * t) * Envelope(t, 0.060f, 0.004f, 1.7f);
                else if (t >= 0.072f)
                {
                    float t2 = t - 0.072f;
                    s = ShapeWave(TwoPi * f * t2) * Envelope(t2, 0.068f, 0.004f, 1.9f);
                }
                data[i] = Mathf.Clamp(s * 0.48f, -1f, 1f);
            }
            return CreateClip("SALVO_Splash", data);
        }

        private AudioClip BuildThreatAlert()
        {
            const float dur = 0.180f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float ps = PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                if (t < 0.068f)
                {
                    float env = Envelope(t, 0.068f, 0.003f, 1.2f);
                    s = (ShapeWave(TwoPi * 1175f * ps * t) * 0.72f + Mathf.Sin(TwoPi * 2350f * ps * t) * 0.28f) * env;
                }
                else if (t >= 0.100f)
                {
                    float t2 = t - 0.100f;
                    float env = Envelope(t2, 0.080f, 0.003f, 1.2f);
                    s = (ShapeWave(TwoPi * 1397f * ps * t2) * 0.72f + Mathf.Sin(TwoPi * 2794f * ps * t2) * 0.28f) * env;
                }
                data[i] = Mathf.Clamp(s * 0.46f, -1f, 1f);
            }
            return CreateClip("SALVO_ThreatAlert", data);
        }

        private AudioClip BuildJamLock()
        {
            const float dur = 0.160f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float p1 = 0f;
            float p2 = 0f;
            float ps = PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float k = t / dur;
                float f1 = Mathf.Lerp(520f * ps, 1080f * ps, k);
                float f2 = f1 * 1.5f;
                p1 += TwoPi * f1 / SampleRate;
                p2 += TwoPi * f2 / SampleRate;
                float mod = 0.80f + 0.20f * Mathf.Sin(TwoPi * 36f * t);
                float sig = (ShapeWave(p1) * 0.65f + Mathf.Sin(p2) * 0.35f) * mod;
                data[i] = Mathf.Clamp(sig * Envelope(t, dur, 0.012f, 1.6f) * 0.38f, -1f, 1f);
            }
            return CreateClip("SALVO_JamLock", data);
        }

        private AudioClip BuildNotched()
        {
            float ps = PitchScale;
            return BuildChordSeq("SALVO_Notched", new[] { 587.33f * ps, 880.00f * ps }, 0.068f, 0.42f);
        }

        private AudioClip BuildThreatEvaded()
        {
            const float dur = 0.150f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float ps = PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                if (t < 0.056f)
                {
                    s = ShapeWave(TwoPi * 659.25f * ps * t) * Envelope(t, 0.056f, 0.006f, 2.0f);
                }
                else if (t >= 0.078f)
                {
                    float t2 = t - 0.078f;
                    s = ShapeWave(TwoPi * 783.99f * ps * t2) * Envelope(t2, 0.072f, 0.006f, 2.0f);
                }
                data[i] = Mathf.Clamp(s * 0.36f, -1f, 1f);
            }
            return CreateClip("SALVO_ThreatEvaded", data);
        }

        private AudioClip BuildWinchester()
        {
            float ps = PitchScale;
            return BuildChordSeq("SALVO_Winchester", new[] { 415.30f * ps, 311.13f * ps }, 0.115f, 0.46f);
        }

        private AudioClip BuildLastStand()
        {
            const float dur = 0.165f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float phase = 0f;
            float ps = PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float localT = t < 0.078f ? t : (t >= 0.090f ? t - 0.090f : -1f);
                float s = 0f;
                if (localT >= 0f)
                {
                    float segDur = t < 0.078f ? 0.078f : 0.075f;
                    float f = Mathf.Lerp(980f * ps, 1960f * ps, localT / segDur);
                    phase += TwoPi * f / SampleRate;
                    float sig = ShapeWave(phase) * 0.68f + Mathf.Sin(phase * 2f) * 0.32f;
                    s = sig * Envelope(localT, segDur, 0.002f, 1.3f);
                }
                data[i] = Mathf.Clamp(s * 0.50f, -1f, 1f);
            }
            return CreateClip("SALVO_LastStand", data);
        }

        private AudioClip BuildLowPower()
        {
            const float dur = 0.210f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            var data = new float[n];
            float phase = 0f;
            float ps = PitchScale;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(320f * ps, 145f * ps, t / dur);
                phase += TwoPi * freq / SampleRate;
                float sig = ShapeWave(phase) * 0.85f + Mathf.Sin(phase * 0.5f) * 0.15f;
                data[i] = Mathf.Clamp(sig * Envelope(t, dur, 0.015f, 1.5f) * 0.42f, -1f, 1f);
            }
            return CreateClip("SALVO_LowPower", data);
        }

        private AudioClip BuildRearmed()
        {
            float ps = PitchScale;
            return BuildChordSeq("SALVO_Rearmed", new[] { 440.00f * ps, 554.37f * ps, 659.25f * ps }, 0.062f, 0.40f);
        }
    }
}
