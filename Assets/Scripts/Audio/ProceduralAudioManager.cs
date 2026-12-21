using UnityEngine;
using UnityEngine.SceneManagement;
using UmbraReach.Core;

namespace UmbraReach.Audio
{
    /// <summary>
    /// Layered procedural audio engine synthesizing warm, non-fatiguing adaptive music beds
    /// and multi-variation tactile sci-fi SFX entirely in C# (zero external audio dependencies).
    ///
    /// Adaptive Music (3 crossfading seamless layers):
    ///   1. Base Ambient Bed — warm detuned deep-space drone/pad (softens during Pause / Menus).
    ///   2. Eclipse Layer    — resonant sub-bass + ethereal upper shimmer fading in with EclipseWeight.
    ///   3. Purge Tension    — restrained rhythmic synth pulse fading in past 35% Purge and rising past 70%.
    ///
    /// Tactile SFX:
    ///   2-3 subtle clip variations per action, played on a pooled multi-voice array with gentle
    ///   pitch (±6%) and volume jitter so rapid actions never sound robotic.
    /// </summary>
    public class ProceduralAudioManager : MonoBehaviour
    {
        public static ProceduralAudioManager Instance { get; private set; }

        private const int SfxPoolSize = 6;
        private const string PrefMuted = "UmbraReach_Muted";

        private AudioSource[] _sfxPool;
        private int _sfxCursor;

        private AudioSource _baseBedSource;
        private AudioSource _eclipseSource;
        private AudioSource _purgeSource;

        private AudioClip[] _uiClick;
        private AudioClip[] _uiHover;
        private AudioClip[] _bubblePop;
        private AudioClip[] _hexInfected;
        private AudioClip[] _hexConverted;
        private AudioClip[] _evolutionUnlock;
        private AudioClip[] _wallThud;
        private AudioClip[] _shuttleLaunch;
        private AudioClip[] _shuttleIntercept;
        private AudioClip[] _ventHiss;
        private AudioClip[] _consoleCharge;
        private AudioClip[] _gateOpen;
        private AudioClip[] _warningAlert;
        private AudioClip[] _eventChime;
        private AudioClip _winFanfare;
        private AudioClip _loseDrone;

        private AudioClip _baseBedClip;
        private AudioClip _eclipseLayerClip;
        private AudioClip _purgeTensionClip;

        private CycleManager _cycle;
        private float _ventCooldown;
        private float _hoverCooldown;
        private float _purgeTension;       // 0..1 smoothed from Purge %
        private float _targetPurge;        // 0..100
        private float _duckFactor = 1f;    // smoothly softens music in Pause / Menu
        private bool _isMuted;
        private bool _isMenuOrPaused;

        public bool IsMuted => _isMuted;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            _isMuted = PlayerPrefs.GetInt(PrefMuted, 0) == 1;

            _sfxPool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                _sfxPool[i] = s;
            }

            _baseBedSource = MakeMusicSource();
            _eclipseSource = MakeMusicSource();
            _purgeSource = MakeMusicSource();

            SynthesizeAllClips();

            _baseBedSource.clip = _baseBedClip;
            _eclipseSource.clip = _eclipseLayerClip;
            _purgeSource.clip = _purgeTensionClip;

            _baseBedSource.Play();
            _eclipseSource.Play();
            _purgeSource.Play();

            ApplyVolumes();
            GameSession.OnOptionsChanged += ApplyVolumes;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private AudioSource MakeMusicSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = 0f;
            return s;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                GameSession.OnOptionsChanged -= ApplyVolumes;
                SceneManager.sceneLoaded -= OnSceneLoaded;
                Instance = null;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _cycle = null;
            // Reset tension whenever entering MainMenu, EndScreen, or starting a fresh level
            ResetAdaptiveState(scene.name != "ColonyOutpost_Level1");
        }

        /// <summary>Resets adaptive tension layers (called on Restart / EndScreen / scene transitions).</summary>
        public void ResetAdaptiveState(bool menuMode = false)
        {
            _targetPurge = 0f;
            _purgeTension = 0f;
            _isMenuOrPaused = menuMode;
            if (_purgeSource != null) _purgeSource.volume = 0f;
        }

        /// <summary>Updates live Purge tension (0..100) and menu/pause ducking.</summary>
        public void SetAdaptiveState(float purgePercent, bool pausedOrMenu)
        {
            _targetPurge = Mathf.Clamp(purgePercent, 0f, 100f);
            _isMenuOrPaused = pausedOrMenu;
        }

        public void ToggleMute()
        {
            SetMuted(!_isMuted);
        }

        public void SetMuted(bool muted)
        {
            _isMuted = muted;
            PlayerPrefs.SetInt(PrefMuted, _isMuted ? 1 : 0);
            PlayerPrefs.Save();
            ApplyVolumes();
        }

        public void SetMasterVolume(float volume)
        {
            GameSession.MasterVolume = Mathf.Clamp01(volume);
            if (_isMuted && volume > 0.01f) SetMuted(false);
            else ApplyVolumes();
        }

        public void ApplyVolumes()
        {
            AudioListener.volume = _isMuted ? 0f : 1f;
            float sfxVol = GameSession.MasterVolume * GameSession.SfxVolume;
            if (_sfxPool != null)
            {
                for (int i = 0; i < _sfxPool.Length; i++)
                    if (_sfxPool[i] != null) _sfxPool[i].volume = sfxVol;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_ventCooldown > 0f) _ventCooldown -= dt;
            if (_hoverCooldown > 0f) _hoverCooldown -= dt;

            if (_cycle == null) _cycle = FindAnyObjectByType<CycleManager>();
            float eclipseT = _cycle != null ? Mathf.Clamp01(_cycle.EclipseWeight) : 0f;

            // Smooth tension curve: silent below 35%, fades in 35..70%, intensifies 70..100%
            float rawTension = 0f;
            if (_targetPurge > 35f)
            {
                float lo = Mathf.InverseLerp(35f, 70f, _targetPurge) * 0.55f;
                float hi = Mathf.InverseLerp(70f, 100f, _targetPurge) * 0.45f;
                rawTension = Mathf.Clamp01(lo + hi);
            }
            _purgeTension = Mathf.MoveTowards(_purgeTension, rawTension, dt * 0.45f);

            float targetDuck = _isMenuOrPaused ? 0.52f : 1f;
            _duckFactor = Mathf.MoveTowards(_duckFactor, targetDuck, dt * 1.8f);

            float musicBase = GameSession.MasterVolume * GameSession.MusicVolume * _duckFactor;
            if (_baseBedSource != null)
            {
                _baseBedSource.volume = musicBase * Mathf.Lerp(0.24f, 0.16f, eclipseT * 0.6f);
                _baseBedSource.pitch = Mathf.Lerp(1.0f, 0.96f, eclipseT);
            }
            if (_eclipseSource != null)
            {
                _eclipseSource.volume = musicBase * 0.25f * Mathf.SmoothStep(0f, 1f, eclipseT);
                _eclipseSource.pitch = 1.0f;
            }
            if (_purgeSource != null)
            {
                _purgeSource.volume = musicBase * 0.24f * _purgeTension * (_isMenuOrPaused ? 0.35f : 1f);
                _purgeSource.pitch = Mathf.Lerp(0.96f, 1.12f, Mathf.InverseLerp(0.55f, 1f, _purgeTension));
            }
        }

        // ---- Public SFX API (backward compatible + enriched) -----------------------------------

        public void PlayUiClick() => PlayVariant(_uiClick, 0.48f, 1.0f, 0.05f);
        public void PlayUiHover()
        {
            if (_hoverCooldown > 0f) return;
            _hoverCooldown = 0.08f;
            PlayVariant(_uiHover, 0.22f, 1.0f, 0.06f);
        }

        /// <summary>Ultra-soft muted terminal key-tick for RPG typewriter text (respects mute toggle).</summary>
        public void PlayTypeTick()
        {
            if (_hoverCooldown > 0f) return;
            _hoverCooldown = 0.045f;
            PlayVariant(_uiHover, 0.11f, 1.18f, 0.10f);
        }

        public void PlayPickupChime() => PlayBubblePop(1);

        /// <summary>Glassy/woody harmonic bubble pop whose pitch climbs with rapid pop combos (1..3+).</summary>
        public void PlayBubblePop(int comboCount)
        {
            int c = Mathf.Clamp(comboCount, 1, 4);
            float comboPitch = c == 1 ? 1.0f : c == 2 ? 1.1225f : c == 3 ? 1.26f : 1.335f;
            PlayVariant(_bubblePop, 0.62f + 0.05f * (c - 1), comboPitch, 0.045f);
        }

        public void PlayHexInfected() => PlayVariant(_hexInfected, 0.68f, 1.0f, 0.06f);
        public void PlayHexConverted() => PlayVariant(_hexConverted, 0.78f, 1.0f, 0.05f);
        public void PlayEvolutionUnlock() => PlayVariant(_evolutionUnlock, 0.72f, 1.0f, 0.04f);
        public void PlayShuttleLaunch() => PlayVariant(_shuttleLaunch, 0.45f, 1.0f, 0.07f);
        public void PlayShuttleIntercept() => PlayVariant(_shuttleIntercept, 0.74f, 1.0f, 0.06f);
        public void PlayEventAlert() => PlayVariant(_eventChime, 0.56f, 1.0f, 0.04f);

        public void PlayWallThud() => PlayVariant(_wallThud, 0.55f, 1.0f, 0.08f);
        public void PlayEmpHit() => PlayShuttleIntercept();
        public void PlayPylonPulse() => PlayHexInfected();
        public void PlayConsoleCharge() => PlayVariant(_consoleCharge, 0.75f, 1.0f, 0.03f);
        public void PlayGateOpen() => PlayVariant(_gateOpen, 0.85f, 1.0f, 0.03f);
        public void PlayLowResourceAlarm() => PlayVariant(_warningAlert, 0.50f, 1.0f, 0.03f);
        public void PlayQuestStageComplete() => PlayEvolutionUnlock();
        public void PlayWinFanfare() => PlayDirect(_winFanfare, 0.82f, 1.0f);
        public void PlayLoseDrone() => PlayDirect(_loseDrone, 0.78f, 1.0f);

        public void PlayVentHiss(Vector3 worldPos)
        {
            if (_ventCooldown > 0f) return;
            _ventCooldown = 0.75f;
            PlayVariant(_ventHiss, 0.42f, 1.0f, 0.08f);
        }

        private void PlayVariant(AudioClip[] set, float volumeScale, float basePitch, float pitchJitter)
        {
            if (set == null || set.Length == 0 || _isMuted) return;
            AudioClip clip = set[Random.Range(0, set.Length)];
            float pitch = basePitch * (1f + Random.Range(-pitchJitter, pitchJitter));
            float vol = volumeScale * Random.Range(0.92f, 1.06f);
            PlayDirect(clip, vol, pitch);
        }

        private void PlayDirect(AudioClip clip, float volumeScale, float pitch)
        {
            if (clip == null || _sfxPool == null || _isMuted) return;
            AudioSource src = _sfxPool[_sfxCursor];
            _sfxCursor = (_sfxCursor + 1) % _sfxPool.Length;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            src.volume = GameSession.MasterVolume * GameSession.SfxVolume * Mathf.Clamp01(volumeScale);
            src.clip = clip;
            src.Play();
        }

        // ============================================================================================
        // Procedural Synthesis (ADSR + Detuned Harmonics + One-Pole Low-Pass Filter)
        // ============================================================================================

        private void SynthesizeAllClips()
        {
            _uiClick = new[]
            {
                MakeSoftClick("UI_Click_0", 0.048f, 920f, 1340f, 0.42f),
                MakeSoftClick("UI_Click_1", 0.045f, 980f, 1420f, 0.40f),
                MakeSoftClick("UI_Click_2", 0.052f, 860f, 1260f, 0.42f),
            };
            _uiHover = new[]
            {
                MakeSoftClick("UI_Hover_0", 0.028f, 1280f, 1440f, 0.28f),
                MakeSoftClick("UI_Hover_1", 0.026f, 1360f, 1500f, 0.26f),
            };
            _bubblePop = new[]
            {
                MakeBubblePop("Bubble_Pop_0", 523.25f, 783.99f),
                MakeBubblePop("Bubble_Pop_1", 587.33f, 880.00f),
                MakeBubblePop("Bubble_Pop_2", 659.25f, 987.77f),
            };
            _hexInfected = new[]
            {
                MakeChordSwell("Hex_Infect_0", new[] { 146.83f, 220.00f, 329.63f, 349.23f }, 0.65f, 0.48f, 82f),
                MakeChordSwell("Hex_Infect_1", new[] { 146.83f, 220.00f, 293.66f, 392.00f }, 0.68f, 0.48f, 78f),
            };
            _hexConverted = new[]
            {
                MakeChordSwell("Hex_Convert_0", new[] { 146.83f, 220.00f, 293.66f, 440.00f, 554.37f }, 0.95f, 0.56f, 65f),
                MakeChordSwell("Hex_Convert_1", new[] { 146.83f, 220.00f, 329.63f, 440.00f, 587.33f }, 0.95f, 0.56f, 62f),
            };
            _evolutionUnlock = new[]
            {
                MakeLushArp("Evo_Unlock_0", new[] { 293.66f, 369.99f, 440.00f, 587.33f, 739.99f }, 0.085f, 0.50f),
                MakeLushArp("Evo_Unlock_1", new[] { 329.63f, 415.30f, 493.88f, 659.25f, 830.61f }, 0.085f, 0.50f),
            };
            _wallThud = new[]
            {
                MakeLowThud("Wall_Thud_0", 0.17f, 118f, 44f, 0.58f),
                MakeLowThud("Wall_Thud_1", 0.16f, 108f, 40f, 0.55f),
            };
            _shuttleLaunch = new[]
            {
                MakeWhoosh("Shuttle_Launch_0", 0.52f, 180f, 520f, 0.40f),
                MakeWhoosh("Shuttle_Launch_1", 0.48f, 200f, 560f, 0.38f),
            };
            _shuttleIntercept = new[]
            {
                MakeStaticIntercept("Shuttle_Intercept_0", 0.34f, 680f, 220f),
                MakeStaticIntercept("Shuttle_Intercept_1", 0.32f, 740f, 250f),
            };
            _ventHiss = new[]
            {
                MakeSteamHiss("Vent_Hiss_0", 0.65f, 0.14f, 0.45f),
                MakeSteamHiss("Vent_Hiss_1", 0.72f, 0.18f, 0.42f),
            };
            _consoleCharge = new[]
            {
                MakePowerSweep("Console_Charge_0", 0.68f, 190f, 620f, 0.48f),
                MakePowerSweep("Console_Charge_1", 0.68f, 210f, 660f, 0.48f),
            };
            _gateOpen = new[]
            {
                MakeBarrierDrop("Barrier_Drop_0", 1.15f),
                MakeBarrierDrop("Barrier_Drop_1", 1.10f),
            };
            _warningAlert = new[]
            {
                MakeTwoToneAlert("Alert_0", 520f, 415f, 0.36f),
                MakeTwoToneAlert("Alert_1", 500f, 395f, 0.36f),
            };
            _eventChime = new[]
            {
                MakeLushArp("Event_Alert_0", new[] { 440f, 554.37f, 659.25f }, 0.09f, 0.42f),
                MakeLushArp("Event_Alert_1", new[] { 392f, 493.88f, 587.33f }, 0.09f, 0.42f),
            };

            _winFanfare = MakeLushArp("Win_Fanfare", new[] { 293.66f, 369.99f, 440f, 587.33f, 739.99f, 880f }, 0.15f, 0.56f);
            _loseDrone = MakePowerSweep("Lose_Drone", 1.45f, 196f, 55f, 0.56f);

            // 8-second seamless adaptive music layers (frequencies chosen to loop smoothly with crossfade)
            _baseBedClip = MakeBaseAmbientBed("Music_BaseBed", 8.0f);
            _eclipseLayerClip = MakeEclipseLayer("Music_EclipseLayer", 8.0f);
            _purgeTensionClip = MakePurgeTensionLayer("Music_PurgeTension", 4.0f);
        }

        private static float Adsr(float t, float a, float d, float s, float r)
        {
            if (t < a) return a > 0f ? t / a : 1f;
            if (t < a + d) return Mathf.Lerp(1f, s, (t - a) / Mathf.Max(0.0001f, d));
            if (t < 1f - r) return s;
            return Mathf.Lerp(s, 0f, (t - (1f - r)) / Mathf.Max(0.0001f, r));
        }

        private static void LowPass(float[] data, float alpha)
        {
            float y = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                y += alpha * (data[i] - y);
                data[i] = y;
            }
        }

        private static AudioClip MakeClip(string name, float[] data, int sr = 44100)
        {
            var clip = AudioClip.Create(name, data.Length, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeSoftClick(string name, float dur, float f0, float f1, float gain)
        {
            const int sr = 44100;
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * dur));
            var data = new float[n];
            float p = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                p += Mathf.Lerp(f0, f1, t) * Mathf.PI * 2f / sr;
                float env = Adsr(t, 0.08f, 0.45f, 0.15f, 0.45f);
                float clickNoise = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 28f) * 0.22f;
                data[i] = (Mathf.Sin(p) * 0.75f + Mathf.Sin(p * 2.01f) * 0.18f + clickNoise) * env * gain;
            }
            LowPass(data, 0.45f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeBubblePop(string name, float fRoot, float fFifth)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.24f);
            var data = new float[n];
            float p1 = 0f, p2 = 0f, pWood = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                // Crisp woody pop transient + glassy harmonic chime tail
                float woodHz = Mathf.Lerp(fRoot * 0.65f, fRoot * 1.45f, Mathf.Clamp01(t * 9f));
                pWood += woodHz * Mathf.PI * 2f / sr;
                p1 += fRoot * Mathf.PI * 2f / sr;
                p2 += fFifth * Mathf.PI * 2f / sr;

                float woodEnv = Mathf.Exp(-t * 24f);
                float chimeEnv = Mathf.Sin(Mathf.Min(1f, t * 22f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 6.5f);
                float air = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 36f) * 0.16f;

                float sig = Mathf.Sin(pWood) * woodEnv * 0.45f
                          + (Mathf.Sin(p1) * 0.58f + Mathf.Sin(p2) * 0.30f + Mathf.Sin(p1 * 3f) * 0.12f) * chimeEnv
                          + air;
                data[i] = Mathf.Clamp(sig * 0.55f, -1f, 1f);
            }
            LowPass(data, 0.55f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeChordSwell(string name, float[] freqs, float dur, float gain, float thumpHz)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float pSub = 0f;
            for (int i = 0; i < n; i++)
            {
                float sec = (float)i / sr;
                float t = (float)i / n;
                float chordEnv = Adsr(t, 0.16f, 0.28f, 0.52f, 0.48f);
                float sum = 0f;
                for (int k = 0; k < freqs.Length; k++)
                {
                    float f = freqs[k];
                    sum += Mathf.Sin(2f * Mathf.PI * f * sec) * 0.55f
                         + Mathf.Sin(2f * Mathf.PI * (f * 1.004f) * sec) * 0.45f;
                }
                sum /= Mathf.Max(1, freqs.Length);

                pSub += Mathf.Lerp(thumpHz * 1.35f, thumpHz * 0.65f, Mathf.Clamp01(t * 4f)) * Mathf.PI * 2f / sr;
                float subEnv = Mathf.Sin(Mathf.Min(1f, t * 28f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 7.5f);
                data[i] = Mathf.Clamp((sum * chordEnv * 0.78f + Mathf.Sin(pSub) * subEnv * 0.48f) * gain, -1f, 1f);
            }
            LowPass(data, 0.28f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeLushArp(string name, float[] freqs, float noteStep, float gain)
        {
            const int sr = 44100;
            float tail = 0.45f;
            float totalDur = freqs.Length * noteStep + tail;
            int n = Mathf.RoundToInt(sr * totalDur);
            var data = new float[n];
            for (int idx = 0; idx < freqs.Length; idx++)
            {
                int start = Mathf.RoundToInt(idx * noteStep * sr);
                int len = Mathf.RoundToInt((noteStep + tail) * sr);
                float f = freqs[idx];
                for (int i = 0; i < len && start + i < n; i++)
                {
                    float sec = (float)i / sr;
                    float t = (float)i / len;
                    float env = Mathf.Sin(Mathf.Min(1f, t * 24f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 4.5f);
                    float v = (Mathf.Sin(2f * Mathf.PI * f * sec) * 0.65f
                             + Mathf.Sin(2f * Mathf.PI * (f * 1.003f) * sec) * 0.25f
                             + Mathf.Sin(2f * Mathf.PI * (f * 2f) * sec) * 0.12f) * env;
                    data[start + i] += v * gain * 0.55f;
                }
            }
            LowPass(data, 0.40f);
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeLowThud(string name, float dur, float f0, float f1, float gain)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float p = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                p += Mathf.Lerp(f0, f1, Mathf.Sqrt(t)) * Mathf.PI * 2f / sr;
                float env = Mathf.Sin(Mathf.Min(1f, t * 26f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.8f);
                float grit = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 18f) * 0.25f;
                data[i] = Mathf.Clamp((Mathf.Sin(p) * 0.85f + grit) * env * gain, -1f, 1f);
            }
            LowPass(data, 0.22f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeWhoosh(string name, float dur, float f0, float f1, float gain)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float p = 0f, lp = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = Mathf.Sin(t * Mathf.PI) * Mathf.Pow(1f - t * 0.4f, 1.2f);
                float white = (float)rng.NextDouble() * 2f - 1f;
                lp = Mathf.Lerp(lp, white, Mathf.Lerp(0.06f, 0.22f, t));
                p += Mathf.Lerp(f0, f1, t) * Mathf.PI * 2f / sr;
                data[i] = Mathf.Clamp((lp * 0.72f + Mathf.Sin(p) * 0.22f) * env * gain, -1f, 1f);
            }
            LowPass(data, 0.26f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeStaticIntercept(string name, float dur, float f0, float f1)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float p = 0f, lp = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                p += Mathf.Lerp(f0, f1, Mathf.Sqrt(t)) * Mathf.PI * 2f / sr;
                float white = (float)rng.NextDouble() * 2f - 1f;
                lp = Mathf.Lerp(lp, white, 0.35f);
                float pop = Mathf.Sin(p) * Mathf.Exp(-t * 9f) * 0.58f;
                float staticBurst = lp * Mathf.Exp(-t * 14f) * 0.42f;
                float chime = Mathf.Sin(2f * Mathf.PI * 880f * i / sr) * Mathf.Exp(-Mathf.Max(0f, t - 0.15f) * 10f) * (t > 0.12f ? 0.28f : 0f);
                data[i] = Mathf.Clamp((pop + staticBurst + chime) * 0.68f, -1f, 1f);
            }
            LowPass(data, 0.42f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeSteamHiss(string name, float dur, float filterAlpha, float gain)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float lp = 0f, lp2 = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = Adsr(t, 0.12f, 0.25f, 0.55f, 0.45f);
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp = Mathf.Lerp(lp, w, filterAlpha);
                lp2 = Mathf.Lerp(lp2, lp, filterAlpha * 0.6f);
                float band = lp - lp2 * 0.55f; // muffled steam hiss
                data[i] = Mathf.Clamp(band * env * gain, -1f, 1f);
            }
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakePowerSweep(string name, float dur, float f0, float f1, float gain)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float f = Mathf.Lerp(f0, f1, t);
                p1 += f * Mathf.PI * 2f / sr;
                p2 += (f * 1.502f) * Mathf.PI * 2f / sr;
                float env = Adsr(t, 0.10f, 0.20f, 0.65f, 0.35f);
                data[i] = Mathf.Clamp((Mathf.Sin(p1) * 0.65f + Mathf.Sin(p2) * 0.30f) * env * gain, -1f, 1f);
            }
            LowPass(data, 0.30f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeBarrierDrop(string name, float dur)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float pSweep = 0f, pSub = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                // Mechanical latch release at start + deep resonant power-down sweep
                float f = Mathf.Lerp(340f, 52f, Mathf.Pow(t, 0.72f));
                pSweep += f * Mathf.PI * 2f / sr;
                pSub += (f * 0.5f) * Mathf.PI * 2f / sr;
                float sweepEnv = Adsr(t, 0.04f, 0.25f, 0.62f, 0.42f);
                float latch = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 32f) * 0.38f;
                float clunk = Mathf.Sin(2f * Mathf.PI * 125f * i / sr) * Mathf.Exp(-t * 22f) * 0.45f;
                float sig = (Mathf.Sin(pSweep) * 0.50f + Mathf.Sin(pSub) * 0.45f) * sweepEnv + latch + clunk;
                data[i] = Mathf.Clamp(sig * 0.60f, -1f, 1f);
            }
            LowPass(data, 0.24f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeTwoToneAlert(string name, float fA, float fB, float dur)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            int half = n / 2;
            for (int i = 0; i < n; i++)
            {
                bool second = i >= half;
                float localT = (float)(second ? i - half : i) / half;
                float sec = (float)i / sr;
                float f = second ? fB : fA;
                float env = Adsr(localT, 0.12f, 0.25f, 0.45f, 0.40f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * f * sec) * 0.78f + Mathf.Sin(2f * Mathf.PI * f * 2f * sec) * 0.14f) * env * 0.42f;
            }
            LowPass(data, 0.32f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeBaseAmbientBed(string name, float dur)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            // Quantize frequencies to exact cycles per loop duration so the loop seam is mathematically click-free
            float Q(float hz) => Mathf.Round(hz * dur) / dur;
            float f1 = Q(73.42f);   // D2
            float f2 = Q(110.0f);   // A2
            float f3 = Q(164.81f);  // E3 (open lush space fifth/ninth)
            float f4 = Q(220.0f);   // A3
            for (int i = 0; i < n; i++)
            {
                float sec = (float)i / sr;
                float breathe = 0.80f + 0.20f * Mathf.Sin(2f * Mathf.PI * sec / dur);
                float drift = 0.88f + 0.12f * Mathf.Sin(2f * Mathf.PI * 2f * sec / dur + 1.1f);
                float v = (Mathf.Sin(2f * Mathf.PI * f1 * sec) * 0.40f
                         + Mathf.Sin(2f * Mathf.PI * f2 * sec) * 0.30f * drift
                         + Mathf.Sin(2f * Mathf.PI * f3 * sec) * 0.18f
                         + Mathf.Sin(2f * Mathf.PI * f4 * sec) * 0.10f * breathe) * breathe * 0.36f;
                data[i] = v;
            }
            LowPass(data, 0.14f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakeEclipseLayer(string name, float dur)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float Q(float hz) => Mathf.Round(hz * dur) / dur;
            float sub1 = Q(36.71f);  // D1 deep sub-bass
            float sub2 = Q(55.00f);  // A1
            float shim1 = Q(440.0f); // A4 ethereal shimmer
            float shim2 = Q(587.33f);// D5
            for (int i = 0; i < n; i++)
            {
                float sec = (float)i / sr;
                float slow = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * sec / dur);
                float shimmerLfo = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 3f * sec / dur);
                float v = Mathf.Sin(2f * Mathf.PI * sub1 * sec) * 0.46f
                        + Mathf.Sin(2f * Mathf.PI * sub2 * sec) * 0.26f * slow
                        + (Mathf.Sin(2f * Mathf.PI * shim1 * sec) * 0.10f + Mathf.Sin(2f * Mathf.PI * shim2 * sec) * 0.07f) * shimmerLfo;
                data[i] = v * 0.38f;
            }
            LowPass(data, 0.18f);
            return MakeClip(name, data, sr);
        }

        private static AudioClip MakePurgeTensionLayer(string name, float dur)
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            // 8 restrained soft synth pulses across 4 seconds (120 BPM subtle pulse)
            int pulses = 8;
            int step = n / pulses;
            for (int p = 0; p < pulses; p++)
            {
                bool accent = (p % 2 == 0);
                float hz = accent ? 110f : 146.83f;
                int start = p * step;
                for (int i = 0; i < step && start + i < n; i++)
                {
                    float t = (float)i / step;
                    float sec = (float)i / sr;
                    float env = Mathf.Sin(Mathf.Min(1f, t * 24f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 7.5f);
                    float tick = Mathf.Sin(2f * Mathf.PI * hz * sec) * 0.65f
                               + Mathf.Sin(2f * Mathf.PI * hz * 2f * sec) * 0.18f;
                    data[start + i] = tick * env * (accent ? 0.34f : 0.22f);
                }
            }
            LowPass(data, 0.20f);
            return MakeClip(name, data, sr);
        }
    }
}
