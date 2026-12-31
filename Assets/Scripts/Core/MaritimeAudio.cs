using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stormwatch.Core
{
    /// <summary>
    /// Maritime soundscape engine.
    /// Plays real recorded CC0 audio clips (Resources/Audio: ocean surf, storm breakers, heavy rain, gale wind,
    /// seagulls, marine diesel idle, high-speed motorboat engine, prop wash, electric winch, ship foghorn, thunder,
    /// metal hull impact, big water splash, distress flare rocket, ship bell, VHF radio chirp & UI click),
    /// with procedural C# synthesis only as an automatic fallback if a clip is missing.
    /// Continuous loops are mixed & pitch-modulated in real time from throttle, speed, wind, rain and winch state.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class MaritimeAudio : MonoBehaviour
    {
        public bool SoundEnabled = true;
        public float MasterVolume = 1f;
        public string Diagnostics { get; private set; } = "audio: not initialized";
        public int PlayedOneShots { get; private set; }
        public string LastPlayed { get; private set; } = "";
        public float EngineVolume => (_engineIdleSrc != null ? _engineIdleSrc.volume : 0f) + (_engineDriveSrc != null ? _engineDriveSrc.volume : 0f);
        public float OceanVolume => (_oceanSrc != null ? _oceanSrc.volume : 0f) + (_stormSrc != null ? _stormSrc.volume : 0f);
        public float WakeVolume => _wakeSrc != null ? _wakeSrc.volume : 0f;
        public float RainVolume => _rainSrc != null ? _rainSrc.volume : 0f;

        private AudioSource _sfxSrc;
        private AudioSource _oceanSrc, _stormSrc, _windSrc, _rainSrc, _gullSrc;
        private AudioSource _engineIdleSrc, _engineDriveSrc, _wakeSrc, _winchSrc;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private AudioClip _hornClip, _echoHornClip, _slamClip, _impactClip, _radioClip, _rescueClip, _flareClip, _thunderClip, _clickClip;
        private AudioClip _engineIdleClip, _engineDriveClip, _wakeClip, _winchClip, _oceanClip, _stormClip, _windClip, _rainClip, _gullClip;
        private int _realClipCount, _synthClipCount;

        private float _throttle, _speed, _wind = 0.55f, _rain;
        private bool _winch, _gameActive;
        private float _gullProximity;
        private int _sampleRate = 48000;
        private uint _rng = 0x9E3779B9u;

        private void Awake()
        {
            _sampleRate = AudioSettings.outputSampleRate;
            if (_sampleRate <= 0) _sampleRate = 48000;

            AudioSource legacy = GetComponent<AudioSource>();
            if (legacy != null) { legacy.playOnAwake = false; legacy.volume = 0f; }

            EnsureListener();
            LoadAllClips();

            _oceanSrc = MakeLoop("OceanSurf", _oceanClip, 0.42f);
            _stormSrc = MakeLoop("StormBreakers", _stormClip, 0f);
            _windSrc = MakeLoop("WindGale", _windClip, 0f);
            _rainSrc = MakeLoop("RainHeavy", _rainClip, 0f);
            _gullSrc = MakeLoop("Seagulls", _gullClip, 0f);
            _engineIdleSrc = MakeLoop("EngineDieselIdle", _engineIdleClip, 0f);
            _engineDriveSrc = MakeLoop("EngineDrive", _engineDriveClip, 0f);
            _wakeSrc = MakeLoop("PropWash", _wakeClip, 0f);
            _winchSrc = MakeLoop("WinchMotor", _winchClip, 0f);

            GameObject sfxObj = new GameObject("MaritimeSFX");
            sfxObj.transform.SetParent(transform, false);
            _sfxSrc = sfxObj.AddComponent<AudioSource>();
            _sfxSrc.spatialBlend = 0f;
            _sfxSrc.playOnAwake = false;
            _sfxSrc.volume = 0.95f;
            _sfxSrc.ignoreListenerPause = true;

            Diagnostics = $"realClips={_realClipCount}/{_clips.Count} synthFallback={_synthClipCount} listeners={FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length} outRate={_sampleRate} " +
                          $"ocean={Sec(_oceanClip)}s(oceanVol={OceanVolume:0.00}) engineIdle={Sec(_engineIdleClip)}s engineDrive={Sec(_engineDriveClip)}s storm={Sec(_stormClip)}s";
            Debug.Log("[MaritimeAudio] " + Diagnostics);
        }

        private static float Sec(AudioClip c) { return c != null ? c.length : 0f; }

        private void Start()
        {
            EnsurePlaying();
        }

        private void EnsureListener()
        {
            var listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            if (listeners.Length == 0)
            {
                Camera cam = Camera.main;
                if (cam != null) cam.gameObject.AddComponent<AudioListener>();
                else gameObject.AddComponent<AudioListener>();
            }
            else
            {
                for (int i = 1; i < listeners.Length; i++) listeners[i].enabled = false;
                listeners[0].enabled = true;
            }
        }

        private AudioClip LoadClip(string name)
        {
            AudioClip c = Resources.Load<AudioClip>("Audio/" + name);
            if (c != null) { _clips[name] = c; _realClipCount++; }
            else { _clips[name] = null; }
            return c;
        }

        private AudioSource MakeLoop(string name, AudioClip clip, float vol)
        {
            var go = new GameObject("Audio_" + name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = vol;
            src.ignoreListenerPause = true;
            return src;
        }

        private void LoadAllClips()
        {
            _oceanClip = LoadClip("ocean_loop");
            _stormClip = LoadClip("storm_sea_loop");
            _rainClip = LoadClip("rain_loop");
            _windClip = LoadClip("wind_loop");
            _gullClip = LoadClip("gulls_loop");
            _engineIdleClip = LoadClip("engine_idle_loop");
            _engineDriveClip = LoadClip("engine_drive_loop");
            _wakeClip = LoadClip("wake_loop");
            _winchClip = LoadClip("winch_loop");
            _hornClip = LoadClip("horn");
            _echoHornClip = LoadClip("horn_echo");
            _thunderClip = LoadClip("thunder");
            _impactClip = LoadClip("impact");
            _slamClip = LoadClip("slam");
            _flareClip = LoadClip("flare");
            _rescueClip = LoadClip("bell");
            _clickClip = LoadClip("click");
            _radioClip = LoadClip("radio_chirp");

            // Automatic procedural fallbacks for any missing clip
            if (_oceanClip == null) { _oceanClip = SynthOcean(); _synthClipCount++; }
            if (_stormClip == null) { _stormClip = SynthStorm(); _synthClipCount++; }
            if (_rainClip == null) { _rainClip = SynthRain(); _synthClipCount++; }
            if (_windClip == null) { _windClip = SynthWind(); _synthClipCount++; }
            if (_gullClip == null) { _gullClip = _windClip; _synthClipCount++; }
            if (_engineIdleClip == null) { _engineIdleClip = SynthEngine(); _synthClipCount++; }
            if (_engineDriveClip == null) { _engineDriveClip = _engineIdleClip; _synthClipCount++; }
            if (_wakeClip == null) { _wakeClip = SynthWake(); _synthClipCount++; }
            if (_winchClip == null) { _winchClip = SynthWinch(); _synthClipCount++; }
            if (_hornClip == null) { _hornClip = SynthHorn(110f, 138.6f, 1.8f, 0.55f, false); _synthClipCount++; }
            if (_echoHornClip == null) { _echoHornClip = SynthHorn(92.5f, 116.5f, 2.5f, 0.36f, true); _synthClipCount++; }
            if (_thunderClip == null) { _thunderClip = SynthThunder(); _synthClipCount++; }
            if (_impactClip == null) { _impactClip = SynthImpact(); _synthClipCount++; }
            if (_slamClip == null) { _slamClip = SynthSlam(); _synthClipCount++; }
            if (_flareClip == null) { _flareClip = SynthFlare(); _synthClipCount++; }
            if (_rescueClip == null) { _rescueClip = SynthChime(); _synthClipCount++; }
            if (_clickClip == null) { _clickClip = SynthClick(); _synthClipCount++; }
            if (_radioClip == null) { _radioClip = SynthRadio(); _synthClipCount++; }
        }

        private float NextWhite(ref uint state)
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            return (state & 0xFFFFu) / 32768f - 1f;
        }

        private static void CrossfadeLoop(float[] buf, int fade)
        {
            int n = buf.Length;
            if (fade <= 0 || fade * 2 >= n) return;
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                float head = buf[i];
                float tail = buf[n - fade + i];
                buf[n - fade + i] = tail * (1f - k) + head * k;
            }
        }

        private AudioClip MakeClip(string name, float[] buf)
        {
            var clip = AudioClip.Create(name, buf.Length, 1, _sampleRate, false);
            clip.SetData(buf, 0);
            return clip;
        }

        // ---------------- Procedural fallbacks (used only if a recorded clip is absent) ----------------
        private AudioClip SynthEngine()
        {
            int n = Mathf.RoundToInt(_sampleRate * 2.0f); float[] buf = new float[n]; uint r = 0x1234ABCDu; float invSr = 1f / _sampleRate;
            double p1 = 0, p2 = 0, p3 = 0; float lp = 0f; float f0 = 42f;
            for (int i = 0; i < n; i++)
            {
                float t = i * invSr;
                double wob = 1.0 + 0.012 * Math.Sin(6.2831853 * 2.0 * t);
                p1 += f0 * wob * invSr; if (p1 >= 1.0) p1 -= 1.0;
                p2 += f0 * 2.0 * wob * invSr; if (p2 >= 1.0) p2 -= 1.0;
                p3 += f0 * 3.0 * wob * invSr; if (p3 >= 1.0) p3 -= 1.0;
                float raw = (float)(p1 * 2 - 1) * 0.62f + (float)(p2 * 2 - 1) * 0.30f + (float)(p3 * 2 - 1) * 0.16f + NextWhite(ref r) * 0.22f;
                lp += (raw - lp) * 0.055f;
                buf[i] = (float)Math.Tanh(lp * 1.4f) * (0.72f + 0.28f * (float)Math.Sin(6.2831853 * 21.0 * t)) * 0.55f;
            }
            CrossfadeLoop(buf, Mathf.RoundToInt(_sampleRate * 0.08f));
            return MakeClip("EngineSynth", buf);
        }

        private AudioClip SynthOcean()
        {
            int n = Mathf.RoundToInt(_sampleRate * 4.0f); float[] buf = new float[n]; uint r = 0x22334455u; float invSr = 1f / _sampleRate;
            float lp1 = 0, lp2 = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i * invSr; float w = NextWhite(ref r);
                lp1 += (w - lp1) * 0.035f; lp2 += (lp1 - lp2) * 0.018f;
                buf[i] = (lp1 * 0.8f + lp2 * 1.8f) * (0.55f + 0.45f * (float)Math.Sin(6.2831853 * 2.0 * t - 1.2)) * (0.75f + 0.25f * (float)Math.Sin(6.2831853 * 0.75 * t)) * 1.15f;
            }
            CrossfadeLoop(buf, Mathf.RoundToInt(_sampleRate * 0.25f));
            return MakeClip("OceanSynth", buf);
        }

        private AudioClip SynthStorm()
        {
            int n = Mathf.RoundToInt(_sampleRate * 4.0f); float[] buf = new float[n]; uint r = 0x33445566u; float invSr = 1f / _sampleRate;
            float lp = 0, lp2 = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i * invSr; float w = NextWhite(ref r);
                lp += (w - lp) * 0.09f; lp2 += (lp - lp2) * 0.02f;
                float surge = (float)Math.Pow(0.5 + 0.5 * Math.Sin(6.2831853 * 1.0 * t), 2.2);
                buf[i] = (lp * 0.55f + lp2 * 1.4f) * (0.35f + 0.65f * surge) * 0.95f;
            }
            CrossfadeLoop(buf, Mathf.RoundToInt(_sampleRate * 0.22f));
            return MakeClip("StormSynth", buf);
        }

        private AudioClip SynthWind()
        {
            int n = Mathf.RoundToInt(_sampleRate * 3.0f); float[] buf = new float[n]; uint r = 0x44556677u; float invSr = 1f / _sampleRate;
            float lp = 0, bp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i * invSr; float w = NextWhite(ref r);
                lp += (w - lp) * 0.12f; bp += (lp - bp) * 0.025f;
                buf[i] = (lp - bp) * (0.62f + 0.38f * (float)Math.Sin(6.2831853 * 1.0 * t + 0.7)) * 0.75f;
            }
            CrossfadeLoop(buf, Mathf.RoundToInt(_sampleRate * 0.2f));
            return MakeClip("WindSynth", buf);
        }

        private AudioClip SynthRain()
        {
            int n = Mathf.RoundToInt(_sampleRate * 2.0f); float[] buf = new float[n]; uint r = 0x55667788u; float invSr = 1f / _sampleRate;
            float prev = 0, lp = 0;
            for (int i = 0; i < n; i++)
            {
                float w = NextWhite(ref r); float hp = w - prev; prev = w; lp += (hp - lp) * 0.42f;
                buf[i] = lp * 0.32f;
            }
            CrossfadeLoop(buf, Mathf.RoundToInt(_sampleRate * 0.1f));
            return MakeClip("RainSynth", buf);
        }

        private AudioClip SynthWake()
        {
            int n = Mathf.RoundToInt(_sampleRate * 2.0f); float[] buf = new float[n]; uint r = 0x66778899u; float invSr = 1f / _sampleRate;
            float lp = 0; float pp = 0;
            for (int i = 0; i < n; i++)
            {
                float w = NextWhite(ref r);
                pp += 35.0f * invSr; if (pp >= 1f) pp -= 1f;
                float bubble = (float)Math.Sin(pp * 6.2831853 + Math.Sin(i * 0.001f) * 2f) * 0.25f;
                lp += (w * 0.6f + bubble - lp) * 0.2f;
                buf[i] = lp * 0.65f;
            }
            CrossfadeLoop(buf, Mathf.RoundToInt(_sampleRate * 0.1f));
            return MakeClip("WakeSynth", buf);
        }

        private AudioClip SynthWinch()
        {
            int n = Mathf.RoundToInt(_sampleRate * 0.5f); float[] buf = new float[n]; float invSr = 1f / _sampleRate;
            for (int i = 0; i < n; i++)
            {
                float t = i * invSr;
                float tri = Math.Abs((float)((t * 195.0 * 2.0) % 2.0) - 1f) * 2f - 1f;
                float tri2 = Math.Abs((float)((t * 390.0 * 2.0) % 2.0) - 1f) * 2f - 1f;
                buf[i] = (tri * 0.55f + tri2 * 0.2f) * 0.38f;
            }
            CrossfadeLoop(buf, Mathf.RoundToInt(_sampleRate * 0.02f));
            return MakeClip("WinchSynth", buf);
        }

        private AudioClip SynthHorn(float f1, float f2, float dur, float peak, bool soft)
        {
            int n = Mathf.CeilToInt(_sampleRate * dur); float[] buf = new float[n]; float lp = 0f; float lpRate = soft ? 0.042f : 0.095f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate;
                float env = Mathf.Clamp01(t / 0.22f) * Mathf.Clamp01((dur - t) / 0.45f);
                float raw = ((Mathf.Repeat(t * f1, 1f) * 2f - 1f) + (Mathf.Repeat(t * f2, 1f) * 2f - 1f)) * 0.5f;
                lp += (raw - lp) * lpRate;
                buf[i] = lp * env * peak;
            }
            return MakeClip("HornSynth", buf);
        }

        private AudioClip SynthSlam()
        {
            int n = Mathf.CeilToInt(_sampleRate * 0.55f); float[] buf = new float[n]; uint r = 12345u; float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate;
                float thump = Mathf.Sin(6.2831853f * (92f * t - 65f * t * t)) * Mathf.Exp(-t * 11f);
                lp += (NextWhite(ref r) - lp) * 0.22f;
                buf[i] = Mathf.Clamp((thump * 0.65f + lp * Mathf.Exp(-t * 5.2f) * 0.65f) * 0.72f, -1f, 1f);
            }
            return MakeClip("SlamSynth", buf);
        }

        private AudioClip SynthImpact()
        {
            int n = Mathf.CeilToInt(_sampleRate * 0.55f); float[] buf = new float[n]; uint r = 77777u; float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate;
                float metallic = Mathf.Sin(6.2831853f * 78f * t) + 0.5f * Mathf.Sin(6.2831853f * 164f * t);
                lp += (NextWhite(ref r) - lp) * 0.16f;
                buf[i] = Mathf.Clamp((metallic * 0.35f + lp * 0.65f) * Mathf.Exp(-t * 5.5f) * 0.78f, -1f, 1f);
            }
            return MakeClip("ImpactSynth", buf);
        }

        private AudioClip SynthRadio()
        {
            int n = Mathf.CeilToInt(_sampleRate * 0.18f); float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate;
                buf[i] = Mathf.Sin(6.2831853f * (t < 0.065f ? 1480f : 1120f) * t) * Mathf.Clamp01((0.18f - t) / 0.03f) * 0.28f;
            }
            return MakeClip("RadioSynth", buf);
        }

        private AudioClip SynthChime()
        {
            int n = Mathf.CeilToInt(_sampleRate * 0.9f); float[] buf = new float[n]; float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate; float sum = 0f;
                for (int k = 0; k < notes.Length; k++) { float st = t - k * 0.095f; if (st > 0f) sum += Mathf.Sin(6.2831853f * notes[k] * st) * Mathf.Exp(-st * 6.5f); }
                buf[i] = Mathf.Clamp(sum * 0.28f, -1f, 1f);
            }
            return MakeClip("ChimeSynth", buf);
        }

        private AudioClip SynthFlare()
        {
            int n = Mathf.CeilToInt(_sampleRate * 0.9f); float[] buf = new float[n]; uint r = 54321u; float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate;
                lp += (NextWhite(ref r) - lp) * (0.28f - t * 0.18f);
                buf[i] = lp * Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 2.5f) * 0.38f;
            }
            return MakeClip("FlareSynth", buf);
        }

        private AudioClip SynthThunder()
        {
            int n = Mathf.CeilToInt(_sampleRate * 3.2f); float[] buf = new float[n]; uint r = 99991u; float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate;
                lp += (NextWhite(ref r) - lp) * 0.025f;
                buf[i] = Mathf.Clamp(lp * Mathf.Exp(-t * 1.15f) * (0.75f + 0.25f * Mathf.Sin(t * 11f)) * 1.6f, -1f, 1f);
            }
            return MakeClip("ThunderSynth", buf);
        }

        private AudioClip SynthClick()
        {
            int n = Mathf.CeilToInt(_sampleRate * 0.055f); float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)_sampleRate;
                buf[i] = (Mathf.Sin(6.2831853f * 960f * t) * 0.6f + Mathf.Sin(6.2831853f * 1920f * t) * 0.22f) * Mathf.Exp(-t * 85f) * 0.42f;
            }
            return MakeClip("ClickSynth", buf);
        }

        // ---------------- Mixing & API ----------------

        public void EnsurePlaying()
        {
            if (!SoundEnabled) return;
            PlayIfStopped(_oceanSrc); PlayIfStopped(_stormSrc); PlayIfStopped(_windSrc); PlayIfStopped(_rainSrc); PlayIfStopped(_gullSrc);
            PlayIfStopped(_engineIdleSrc); PlayIfStopped(_engineDriveSrc); PlayIfStopped(_wakeSrc); PlayIfStopped(_winchSrc);
        }

        private static void PlayIfStopped(AudioSource s)
        {
            if (s != null && s.clip != null && !s.isPlaying) s.Play();
        }

        public void SetEnabled(bool on)
        {
            SoundEnabled = on;
            ApplyMute(_sfxSrc, on); ApplyMute(_oceanSrc, on); ApplyMute(_stormSrc, on); ApplyMute(_windSrc, on); ApplyMute(_rainSrc, on);
            ApplyMute(_gullSrc, on); ApplyMute(_engineIdleSrc, on); ApplyMute(_engineDriveSrc, on); ApplyMute(_wakeSrc, on); ApplyMute(_winchSrc, on);
            if (on) EnsurePlaying();
        }

        private static void ApplyMute(AudioSource s, bool on) { if (s != null) s.mute = !on; }

        public void SetMasterVolume(float v)
        {
            MasterVolume = Mathf.Clamp(v, 0f, 1.5f);
            if (_sfxSrc != null) _sfxSrc.volume = 0.95f * MasterVolume;
            ApplyLoopMix();
        }

        public void SetGullProximity(float amount01)
        {
            _gullProximity = Mathf.Clamp01(amount01);
        }

        public void UpdateParams(float throttle, float speed, float windStrength, float rainIntensity, bool winchActive, bool gameActive)
        {
            _throttle = Mathf.Clamp(Mathf.Abs(throttle), 0f, 1.35f);
            _speed = Mathf.Abs(speed);
            _wind = windStrength;
            _rain = rainIntensity;
            _winch = winchActive;
            _gameActive = gameActive;
            EnsurePlaying();
            ApplyLoopMix();
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(0.0001f, b - a));
            return t * t * (3f - 2f * t);
        }

        private void ApplyLoopMix()
        {
            float mv = MasterVolume;
            float duck = _gameActive ? 1f : 0.72f;
            float spdN = Mathf.Clamp01(_speed / 15f);
            float thrN = Mathf.Clamp01(_throttle / 1.32f);

            // Prominent real ocean wave layer (deep swells + breaking surf) blended with heavier storm breakers
            float stormAmt = SmoothStep(0.60f, 1.25f, _wind) * 0.85f;
            if (_oceanSrc != null)
            {
                _oceanSrc.volume = Mathf.Clamp(0.62f + _wind * 0.12f, 0f, 0.78f) * (1f - stormAmt * 0.25f) * mv * duck;
                _oceanSrc.pitch = 0.94f + _wind * 0.08f;
            }
            if (_stormSrc != null)
            {
                _stormSrc.volume = stormAmt * 0.72f * mv * duck;
                _stormSrc.pitch = 0.92f + stormAmt * 0.10f;
            }
            if (_windSrc != null)
            {
                float windAmt = SmoothStep(0.35f, 1.20f, _wind);
                _windSrc.volume = Mathf.Clamp(0.04f + windAmt * 0.28f, 0f, 0.38f) * mv * duck;
                _windSrc.pitch = 0.88f + windAmt * 0.24f;
            }
            if (_rainSrc != null)
                _rainSrc.volume = Mathf.Clamp(_rain * 0.56f, 0f, 0.56f) * mv * (0.75f + 0.25f * duck);
            if (_gullSrc != null)
                _gullSrc.volume = _gullProximity * 0.38f * mv * duck;

            // Marine diesel idle + high-speed drive layer + prop wash (idle kept gentle so waves stay clearly audible)
            if (_engineIdleSrc != null)
            {
                float vol = _gameActive ? (0.14f + thrN * 0.46f + spdN * 0.12f) : 0f;
                _engineIdleSrc.volume = Mathf.Clamp(vol, 0f, 0.70f) * mv;
                _engineIdleSrc.pitch = 0.86f + thrN * 0.42f + spdN * 0.18f;
            }
            if (_engineDriveSrc != null)
            {
                float drive = _gameActive ? Mathf.Clamp01(thrN * 0.85f + spdN * 0.45f) : 0f;
                _engineDriveSrc.volume = drive * 0.58f * mv;
                _engineDriveSrc.pitch = 0.74f + thrN * 0.42f + spdN * 0.34f;
            }
            if (_wakeSrc != null)
            {
                float wake = _gameActive ? Mathf.Clamp01(spdN * 0.95f + thrN * 0.12f) : 0f;
                _wakeSrc.volume = wake * 0.50f * mv;
                _wakeSrc.pitch = 0.88f + spdN * 0.28f;
            }
            if (_winchSrc != null)
                _winchSrc.volume = (_winch && _gameActive ? 0.55f : 0f) * mv;
        }

        public void PlayClick() { PlayOneShot(_clickClip, 0.85f, "click"); }
        public void PlayFoghorn(bool echo = false) { PlayOneShot(echo ? _echoHornClip : _hornClip, echo ? 0.65f : 0.95f, echo ? "horn_echo" : "horn"); }
        public void PlayWaveSlam(float intensity) { PlayOneShot(_slamClip, Mathf.Clamp(intensity, 0.25f, 1.0f), "slam"); }
        public void PlayCollision(float intensity) { PlayOneShot(_impactClip, Mathf.Clamp(intensity, 0.30f, 1.0f), "impact"); }
        public void PlayRadioChirp() { PlayOneShot(_radioClip, 0.75f, "radio_chirp"); }
        public void PlayRescueSuccess() { PlayOneShot(_rescueClip, 0.85f, "bell"); }
        public void PlayFlareLaunch() { PlayOneShot(_flareClip, 0.55f, "flare"); }
        public void PlayThunder() { PlayOneShot(_thunderClip, 0.95f, "thunder"); }

        private void PlayOneShot(AudioClip clip, float vol, string tag)
        {
            if (!SoundEnabled || _sfxSrc == null || clip == null) return;
            _sfxSrc.PlayOneShot(clip, vol);
            PlayedOneShots++;
            LastPlayed = tag;
        }
    }
}
