using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Heart of the Plague Inc. loop (GDD §3.2–§3.9): Bloom growth and seeding across the 7 hex sectors,
    /// the Purge ("cure") race, Bio-Points, game speed (Time.timeScale), sector selection,
    /// Patient Zero, difficulty scaling, and the single place where the run is won or lost.
    /// </summary>
    public class OutbreakManager : MonoBehaviour
    {
        public static OutbreakManager Instance { get; private set; }

        [Header("Board")]
        [SerializeField] private SectorNode[] sectors = new SectorNode[0];
        [SerializeField] private CycleManager cycle;

        [Header("Bloom (GDD §3.2)")]
        [SerializeField] private float baseRate = 0.62f;          // % per second (tuned for brisk 2-3 min runs)
        [SerializeField] private float patientZeroBloom = 6f;
        [SerializeField] private float seedDelay = 2.6f;
        [SerializeField] private float duskDawnMult = 1.2f;

        [Header("Purge (GDD §3.3)")]
        [SerializeField] private float purgeBase = 0.11f;          // % per second
        [SerializeField] private float purgeStartSpread = 10f;
        [SerializeField] private float purgeStartDelay = 45f;
        [SerializeField] private float eclipseResearchMult = 0.85f;

        [Header("End of run")]
        [SerializeField] private string endSceneName = "EndScreen";
        [SerializeField] private float endDelay = 2.5f;

        public IReadOnlyList<SectorNode> Sectors => sectors;
        public int TotalSectors => sectors != null ? sectors.Length : 0;
        public float GlobalSpread { get; private set; }        // 0..100 across all 7 hexes
        public float OuterSpread { get; private set; }         // 0..100 across the 6 non-core outer hexes
        public float Purge { get; private set; }               // 0..100
        public bool PurgeActive { get; private set; }
        public float PurgePausedRemaining { get; private set; }
        public float Alert { get; private set; }               // 0..100 Stealth vs Alert risk-reward meter
        public float SporeSurgeCooldownRemaining { get; private set; }
        public bool SporeSurgeReady => IsRunning && SporeSurgeCooldownRemaining <= 0.01f;
        public int BioPoints { get; private set; }
        public int Speed { get; private set; } = 1;             // 0 paused, 1..3
        public bool IsPausedByMenu => _pauseKeys.Count > 0;
        private readonly HashSet<string> _pauseKeys = new HashSet<string>();
        public bool IsRunning => _patientZero != null && !_ended;
        public bool HasEnded => _ended;
        public SectorNode Selected { get; private set; }
        public SectorNode PatientZero => _patientZero;
        public SectorNode CoreSector { get; private set; }
        public float ElapsedSinceStart { get; private set; }
        public CycleManager Cycle => cycle;

        public event Action<SectorNode> OnSelectionChanged;
        public event Action<SectorNode> OnSectorSeeded;
        public event Action<SectorNode> OnSectorConverted;
        public event Action<bool> OnRunEnded;

        private SectorNode _patientZero;
        private bool _ended;
        private float _endTimer = -1f;
        private float _leapTimer = 15f;
        private float _surgeAlertBonus;
        private float _rpgAlertOffset;
        private int _nextAlarm;
        private static readonly float[] Alarms = { 50f, 75f, 90f };
        private static readonly float[] Milestones = { 25f, 50f, 75f, 100f };

        private struct PendingSeed { public SectorNode From; public SectorNode To; public float Timer; }
        private readonly List<PendingSeed> _pending = new List<PendingSeed>();

        // ---- Difficulty scaling (GDD §3.7) -----------------------------------------------------
        private float G => GlobalSpread / 100f;
        public float DroneSpeed => Mathf.Lerp(14f, 26f, G);
        public float ShuttleInterval
        {
            get
            {
                float i = Mathf.Lerp(25f, 12f, G);
                if (cycle != null && cycle.IsEclipse) i *= 1.4f;
                var evo = EvolutionTreeManager.Instance;
                if (evo != null) i *= evo.ShuttleIntervalMult;
                return i;
            }
        }
        public int ActiveDroneCount => Purge >= 60f ? 5 : Purge >= 30f ? 3 : 2;

        private EvolutionTreeManager Evo => EvolutionTreeManager.Instance;

        private void Awake()
        {
            Instance = this;
            PlagueSession.Reset();
            foreach (SectorNode s in sectors) if (s != null && s.isCore) CoreSector = s;
            BioPoints = PlagueDifficulty.StartingBioPoints;
            PurgePausedRemaining = 0f;
            Alert = 0f;
            _surgeAlertBonus = 0f;
            _rpgAlertOffset = 0f;
            SporeSurgeCooldownRemaining = 0f;
            Time.timeScale = 1f;
            if (cycle == null) cycle = FindAnyObjectByType<CycleManager>();
            EnsureLayerCollisions();
            UmbraReach.Audio.ProceduralAudioManager.Instance?.ResetAdaptiveState(false);
        }

        /// <summary>Reticle, pods, drones and board walls must physically collide (rubric: physical collisions).</summary>
        private static void EnsureLayerCollisions()
        {
            string[] names = { "Shuttle", "Enemy", "Prop", "Boundary" };
            for (int i = 0; i < names.Length; i++)
                for (int j = i; j < names.Length; j++)
                {
                    int a = LayerMask.NameToLayer(names[i]), b = LayerMask.NameToLayer(names[j]);
                    if (a < 0 || b < 0) continue;
                    if (names[i] == "Boundary" && names[j] == "Boundary") continue;
                    Physics.IgnoreLayerCollision(a, b, false);
                }
        }

        private void Start()
        {
            // The cycle stays frozen until Patient Zero is chosen.
            if (cycle != null) cycle.enabled = false;
            PlagueNews.Post("Meridian Station: routine shift on TRAPPIST-1e — all 7 hex sectors report normal", NewsTone.Info);
            PlagueNews.Post("Quarantine Barrier Sealed — Hex 0 Core Citadel locked down as a precaution", NewsTone.Warning);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        // ---- Player actions ---------------------------------------------------------------------

        public void SelectSector(SectorNode s)
        {
            if (s == null) return;
            if (_patientZero == null && !_ended)
            {
                TryPickPatientZero(s);
                return;
            }
            Selected = s;
            OnSelectionChanged?.Invoke(s);
            PlagueUtil.Sfx(a => a.PlayUiClick());
        }

        public bool TryPickPatientZero(SectorNode s)
        {
            if (_patientZero != null || s == null) return false;
            if (s.isCore)
            {
                PlagueHUDController.Toast("Hex 0 Core Citadel is sealed — choose an outer hex (Hex 1–6)");
                return false;
            }
            _patientZero = s;
            s.SetBloom(patientZeroBloom);
            s.NextMilestone = 0;
            AddBioPoints(3);
            PlagueSession.PatientZero = s.sectorName;
            Selected = s;
            OnSelectionChanged?.Invoke(s);
            RecalculateAlert();
            if (cycle != null) cycle.enabled = true;
            PhaseQuestManager.Instance?.Advance(Phase.PatientZero);
            PlagueUtil.Sfx(a => a.PlayHexInfected());
            PlagueFeedbackFX.SpawnShockwave(s.Center(s.groundY + 1.5f), 58f, UmbraPalette.BloomEclipse, 0.9f);
            PlagueFeedbackFX.SpawnFloatingText(s.Center(22f), "PATIENT ZERO!", UmbraPalette.BloomEclipse, 20);
            PlagueNews.Post($"Unknown spores reported in {s.sectorName} — colony doctors puzzled", NewsTone.Bloom, true);
            return true;
        }

        public void SetSpeed(int speed)
        {
            if (_ended) return;
            Speed = Mathf.Clamp(speed, 0, 3);
            if (!IsPausedByMenu) Time.timeScale = Speed;
        }

        /// <summary>Pause menu shorthand.</summary>
        public void SetMenuPause(bool paused) => SetPause("menu", paused);

        /// <summary>
        /// Stackable pause requests (pause menu, tutorial…). Time only resumes, at the chosen speed,
        /// when every request is released.
        /// </summary>
        public void SetPause(string key, bool paused)
        {
            if (paused) _pauseKeys.Add(key); else _pauseKeys.Remove(key);
            Time.timeScale = IsPausedByMenu || _ended ? 0f : Speed;
        }

        public bool IsPausedBy(string key) => _pauseKeys.Contains(key);

        public void AddBioPoints(int amount)
        {
            if (amount <= 0) return;
            BioPoints += amount;
            PlagueSession.BioPointsEarned += amount;
        }

        public bool TrySpendBioPoints(int cost)
        {
            if (BioPoints < cost) return false;
            BioPoints -= cost;
            PlagueSession.BioPointsSpent += cost;
            return true;
        }

        public void AddPurge(float delta)
        {
            if (_ended) return;
            Purge = Mathf.Clamp(Purge + delta, 0f, 100f);
        }

        public void PausePurge(float seconds)
        {
            if (_ended || seconds <= 0f) return;
            PurgePausedRemaining = Mathf.Max(PurgePausedRemaining, seconds);
        }

        /// <summary>Removes Bloom from an unconverted sector (shuttles, drones, vents, pods).</summary>
        public void DamageSector(SectorNode s, float amount)
        {
            if (s == null || s.IsConverted || amount <= 0f) return;
            s.AddBloom(-amount);
        }

        /// <summary>Adds Bloom to an infected sector (violet bubbles, hijacked shuttles).</summary>
        public void BoostSector(SectorNode s, float amount)
        {
            if (s == null || !s.IsInfected || amount <= 0f) return;
            if (s.AddBloom(amount)) HandleConverted(s);
        }

        public bool CanSeed(SectorNode s)
        {
            if (s == null || s.IsInfected) return false;
            if (s.isCore) return PhaseQuestManager.Instance != null && PhaseQuestManager.Instance.Current == Phase.TotalConvergence;
            return true;
        }

        /// <summary>Seeds the Core from its most infected neighbour when the gate opens.</summary>
        public void SeedCore()
        {
            if (CoreSector == null || !CanSeed(CoreSector)) return;
            Seed(CoreSector, 2f);
            PlagueNews.Post("Bloom tendrils pour through the broken gate into the Core Citadel", NewsTone.Bloom, true);
        }

        public bool CoreOpen => PhaseQuestManager.Instance != null &&
                                (PhaseQuestManager.Instance.Current == Phase.TotalConvergence || PhaseQuestManager.Instance.Current == Phase.Won);

        public SectorNode HottestUnconverted()
        {
            SectorNode best = null;
            foreach (SectorNode s in sectors)
            {
                if (s == null || !s.IsInfected || s.IsConverted) continue;
                if (best == null || s.Bloom > best.Bloom) best = s;
            }
            return best;
        }

        public SectorNode CleanestSector()
        {
            SectorNode best = null;
            foreach (SectorNode s in sectors)
            {
                if (s == null || s.IsConverted) continue;
                if (s.isCore && !CoreOpen) continue;   // drones cannot patrol inside the sealed Core
                if (best == null || s.Bloom < best.Bloom) best = s;
            }
            return best;
        }

        /// <summary>
        /// Sector under a camera ray. Each sector is picked on its own ground plane (where its aura is drawn),
        /// so clicks match what the player sees even though decks and the canyon floor differ by ~12 m.
        /// </summary>
        public SectorNode SectorAtRay(Ray ray)
        {
            SectorNode best = null;
            float bestDist = float.MaxValue;
            foreach (SectorNode s in sectors)
            {
                if (s == null) continue;
                var plane = new Plane(Vector3.up, new Vector3(0f, s.groundY + 0.3f, 0f));
                if (!plane.Raycast(ray, out float d)) continue;
                if (!s.Contains(ray.GetPoint(d)) || d >= bestDist) continue;
                best = s; bestDist = d;
            }
            return best;
        }

        public SectorNode SectorAt(Vector3 worldPos)
        {
            foreach (SectorNode s in sectors) if (s != null && s.Contains(worldPos)) return s;
            return null;
        }

        public float CycleMultiplier
        {
            get
            {
                if (cycle == null) return 1f;
                switch (cycle.CurrentPhase)
                {
                    case CyclePhase.Eclipse: return Evo != null ? Evo.EclipseMult : 1.5f;
                    case CyclePhase.Dusk:
                    case CyclePhase.Dawn: return duskDawnMult;
                    default: return 1f;
                }
            }
        }

        public float PurgeRatePerSecond
        {
            get
            {
                if (!PurgeActive || PurgePausedRemaining > 0f) return 0f;
                float alertFactor = Mathf.Lerp(0.85f, 1.42f, Alert / 100f);
                float r = purgeBase * PlagueDifficulty.PurgeMultiplier * (1f + 1.5f * G) * alertFactor;
                if (Evo != null) r *= Evo.PurgeResearchMult;
                if (cycle != null && cycle.IsEclipse) r *= eclipseResearchMult;
                // H2 Relay Ridge (SIGNAL) boosts Purge research +18% while clean unless Signal Ghost is evolved
                if (IsSignalBoostActive()) r *= 1.18f;
                return r;
            }
        }

        public bool IsSignalBoostActive()
        {
            if (Evo != null && Evo.SignalGhost) return false;
            foreach (SectorNode s in sectors)
                if (s != null && s.biome == HexBiome.Signal && !s.IsInfected) return true;
            return false;
        }

        public void AddRpgAlertOffset(float delta)
        {
            _rpgAlertOffset = Mathf.Clamp(_rpgAlertOffset + delta, -40f, 45f);
            RecalculateAlert();
        }

        public void RecalculateAlert()
        {
            float traitAlert = Evo != null ? Evo.TraitAlertTotal : 0f;
            float spreadVis = GlobalSpread * (Evo != null && Evo.SignalGhost ? 0.22f : 0.42f);
            Alert = Mathf.Clamp(traitAlert + spreadVis + _surgeAlertBonus + _rpgAlertOffset, 0f, 100f);
            if (Alert > PlagueSession.PeakAlert) PlagueSession.PeakAlert = Alert;
        }

        /// <summary>Active tactical ability [R]: releases a violet Spore Surge shockwave from the active hex.</summary>
        public bool TryTriggerSporeSurge()
        {
            if (!IsRunning || IsPausedByMenu || !SporeSurgeReady) return false;

            var reticle = FindAnyObjectByType<CommandReticleController>();
            SectorNode target = reticle != null ? SectorAt(reticle.transform.position) : null;
            if (target == null || !target.IsInfected || target.IsConverted)
                target = Selected != null && Selected.IsInfected && !Selected.IsConverted ? Selected : HottestUnconverted();
            if (target == null) target = _patientZero;
            if (target == null) return false;

            bool eclipse = cycle != null && cycle.IsEclipse;
            float burst = eclipse ? 18f : 12f;
            BoostSector(target, burst);
            foreach (SectorNode nb in target.neighbors)
                if (nb != null && nb.IsInfected && !nb.IsConverted) BoostSector(nb, 4f);

            SporeSurgeCooldownRemaining = Evo != null ? Evo.SporeSurgeCooldown : 20f;
            _surgeAlertBonus = Mathf.Min(18f, _surgeAlertBonus + 4f);
            RecalculateAlert();

            PlagueUtil.Sfx(a => a.PlayHexInfected());
            PlagueFeedbackFX.SpawnShockwave(target.Center(target.groundY + 2f), 64f, new Color(0.84f, 0.36f, 1f, 1f), 0.95f);
            PlagueFeedbackFX.SpawnFloatingText(target.Center(24f), $"SPORE SURGE! +{PlagueCulture.Pct(burst)}", new Color(0.88f, 0.45f, 1f), 21);
            StrategicCameraController.Instance?.AddShake(1.3f, 0.26f);
            PlagueNews.Post($"SPORE SURGE unleashed in {target.sectorName} (+{PlagueCulture.Pct(burst)} Bloom)", NewsTone.Bloom, true);
            return true;
        }

        // ---- Simulation ---------------------------------------------------------------------------

        private void Update()
        {
            // Keep adaptive audio layers synchronized with Purge tension & menu/pause ducking
            var audio = UmbraReach.Audio.ProceduralAudioManager.Instance;
            if (audio != null)
            {
                bool ducked = _ended || _patientZero == null || IsPausedByMenu || Speed == 0;
                audio.SetAdaptiveState(PurgeActive && !_ended ? Purge : 0f, ducked);
            }

            if (_ended)
            {
                if (_endTimer >= 0f)
                {
                    _endTimer -= Time.unscaledDeltaTime;
                    if (_endTimer < 0f)
                    {
                        PlagueSceneFlow.Load(endSceneName);
                    }
                }
                return;
            }
            if (_patientZero == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            ElapsedSinceStart += dt;
            if (SporeSurgeCooldownRemaining > 0f) SporeSurgeCooldownRemaining = Mathf.Max(0f, SporeSurgeCooldownRemaining - dt);
            if (_surgeAlertBonus > 0f) _surgeAlertBonus = Mathf.Max(0f, _surgeAlertBonus - dt * 0.25f);

            TickBloom(dt);
            TickSeeds(dt);
            TickCanyonLeap(dt);
            RecalculateGlobal();
            RecalculateAlert();
            TickPurge(dt);
            CheckEnd();
        }

        private void TickBloom(float dt)
        {
            float transmission = Evo != null ? Evo.TransmissionMult : 1f;
            float cycleMult = CycleMultiplier;
            float seedThreshold = Evo != null ? Evo.SeedThreshold : 30f;

            foreach (SectorNode s in sectors)
            {
                if (s == null) continue;
                if (!s.IsInfected || s.IsConverted) { s.GrowthPerSecond = 0f; continue; }

                float biomeMult = s.GetBiomeGrowthMultiplier(Evo);
                float rate = baseRate * transmission * cycleMult * biomeMult * PlagueDifficulty.BloomMultiplier * (0.55f + s.Bloom / 100f);
                s.GrowthPerSecond = rate;
                if (s.AddBloom(rate * dt)) HandleConverted(s);

                // Milestone Bio-Points (25/50/75/100, +2 BP each + 1 Alert bonus when Alert >= 45%)
                while (s.NextMilestone < Milestones.Length && s.Bloom >= Milestones[s.NextMilestone] - 0.001f)
                {
                    float m = Milestones[s.NextMilestone];
                    s.NextMilestone++;
                    int bpGain = Alert >= 45f ? 3 : 2;
                    AddBioPoints(bpGain);
                    if (m >= 50f && m < 100f)
                        PlagueNews.Post($"{s.sectorName} passes {PlagueCulture.Pct(m)} Bloom — colonists report dark growth in the walls", NewsTone.Bloom, m >= 75f);
                }

                // Seed clean neighbours once past the threshold (Aquatic river current speeds/slows H4 transfers)
                if (s.Bloom >= seedThreshold)
                {
                    foreach (SectorNode n in s.neighbors)
                    {
                        if (!CanSeed(n) || IsPending(n)) continue;
                        float delay = seedDelay;
                        bool riverEdge = s.biome == HexBiome.Aquatic || n.biome == HexBiome.Aquatic;
                        if (riverEdge) delay *= (Evo != null && Evo.TidalCurrents) ? 0.50f : 1.55f;
                        _pending.Add(new PendingSeed { From = s, To = n, Timer = delay });
                    }
                }
            }
        }

        private bool IsPending(SectorNode to)
        {
            for (int i = 0; i < _pending.Count; i++) if (_pending[i].To == to) return true;
            return false;
        }

        public bool IsSeedInFlight(SectorNode a, SectorNode b, out float progress)
        {
            for (int i = 0; i < _pending.Count; i++)
            {
                PendingSeed p = _pending[i];
                if ((p.From == a && p.To == b) || (p.From == b && p.To == a))
                {
                    progress = 1f - Mathf.Clamp01(p.Timer / seedDelay);
                    return true;
                }
            }
            progress = 0f;
            return false;
        }

        private void TickSeeds(float dt)
        {
            float amount = Evo != null ? Evo.SeedAmount : 2f;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                PendingSeed p = _pending[i];
                p.Timer -= dt;
                if (p.Timer > 0f) { _pending[i] = p; continue; }
                _pending.RemoveAt(i);
                if (CanSeed(p.To)) Seed(p.To, amount);
            }
        }

        private void Seed(SectorNode s, float amount)
        {
            s.SetBloom(amount);
            s.NextMilestone = 0;
            if (Alert >= 45f) AddBioPoints(1);
            OnSectorSeeded?.Invoke(s);
            PlagueUtil.Sfx(a => a.PlayHexInfected());
            PlagueFeedbackFX.SpawnShockwave(s.Center(s.groundY + 1.5f), 58f, UmbraPalette.BloomEclipse, 0.85f);
            PlagueFeedbackFX.SpawnFloatingText(s.Center(22f), Alert >= 45f ? "HEX BREACHED! (+1 BP)" : "HEX BREACHED!", UmbraPalette.BloomEclipse, 18);
            PlagueNews.Post($"{s.sectorName} Breached — first Bloom cases reported", NewsTone.Bloom, true);
        }

        private void TickCanyonLeap(float dt)
        {
            if (Evo == null || !Evo.CanyonLeap) return;
            _leapTimer -= dt;
            if (_leapTimer > 0f) return;
            _leapTimer = 15f;
            if (UnityEngine.Random.value > 0.40f) return;

            var candidates = new List<SectorNode>();
            foreach (SectorNode s in sectors)
            {
                if (!CanSeed(s) || IsPending(s)) continue;
                bool adjacentToInfected = false;
                foreach (SectorNode n in s.neighbors) if (n != null && n.IsInfected) adjacentToInfected = true;
                if (!adjacentToInfected) candidates.Add(s);
            }
            if (candidates.Count == 0) return;
            SectorNode target = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            Seed(target, 3f);
            PlagueNews.Post($"Spores ride the canyon winds — {target.sectorName} infected by a long-range jump", NewsTone.Bloom, true);
        }

        private void HandleConverted(SectorNode s)
        {
            if (s.NextMilestone < Milestones.Length)
            {
                AddBioPoints(Milestones.Length - s.NextMilestone);
                s.NextMilestone = Milestones.Length;
            }
            OnSectorConverted?.Invoke(s);
            PlagueUtil.Sfx(a => a.PlayHexConverted());
            PlagueFeedbackFX.SpawnShockwave(s.Center(s.groundY + 1.8f), 62f, new Color(1f, 0.36f, 0.92f, 1f), 1.0f);
            PlagueFeedbackFX.SpawnFloatingText(s.Center(24f), "100% CONVERTED!", new Color(1f, 0.45f, 0.94f, 1f), 20);
            StrategicCameraController.Instance?.AddShake(1.1f, 0.25f);
            PlagueNews.Post($"{s.sectorName} CONVERTED — colonists evacuate the upper decks", NewsTone.Critical, true);
        }

        private void RecalculateGlobal()
        {
            float sum = 0f, outerSum = 0f;
            int n = 0, outerN = 0;
            foreach (SectorNode s in sectors)
            {
                if (s == null) continue;
                sum += s.Bloom;
                n++;
                if (!s.isCore) { outerSum += s.Bloom; outerN++; }
            }
            GlobalSpread = n > 0 ? sum / n : 0f;
            OuterSpread = outerN > 0 ? outerSum / outerN : GlobalSpread;
        }

        private void TickPurge(float dt)
        {
            float alertT = Alert / 100f;
            float effectiveSpread = Mathf.Lerp(purgeStartSpread + 4f, Mathf.Max(4f, purgeStartSpread - 6f), alertT);
            float effectiveDelay = Mathf.Lerp(purgeStartDelay + 10f, 18f, alertT);
            if (!PurgeActive && (GlobalSpread >= effectiveSpread || ElapsedSinceStart >= effectiveDelay))
            {
                PurgeActive = true;
                PlagueNews.Post("Colony Begins Purge Research — containment labs working around the clock", NewsTone.Warning, true);
            }
            if (!PurgeActive) return;

            if (PurgePausedRemaining > 0f)
            {
                PurgePausedRemaining = Mathf.Max(0f, PurgePausedRemaining - dt);
                return;
            }

            Purge = Mathf.Clamp(Purge + PurgeRatePerSecond * dt, 0f, 100f);

            if (_nextAlarm < Alarms.Length && Purge >= Alarms[_nextAlarm])
            {
                float a = Alarms[_nextAlarm];
                _nextAlarm++;
                PlagueUtil.Sfx(x => x.PlayLowResourceAlarm());
                PlagueNews.Post($"PURGE AT {PlagueCulture.Pct(a)} — the colony is closing in on a cure", NewsTone.Critical, true);
            }
        }

        private void CheckEnd()
        {
            if (Purge >= 100f)
            {
                EndRun(false, "PURGED", "The colony completed the Purge before the Bloom converged.");
                return;
            }

            bool anyInfected = false;
            foreach (SectorNode s in sectors) if (s != null && s.IsInfected) anyInfected = true;
            if (!anyInfected && _pending.Count == 0)
            {
                EndRun(false, "ERADICATED", "Every sector was scrubbed clean of the Bloom.");
                return;
            }

            var phase = PhaseQuestManager.Instance;
            if (phase != null && phase.Current == Phase.TotalConvergence)
            {
                bool all = true;
                foreach (SectorNode s in sectors) if (s != null && !s.IsConverted) all = false;
                if (all) EndRun(true, "CONVERGENCE", "All 7 hex sectors of Meridian Station belong to the Bloom.");
            }
        }

        public void EndRun(bool won, string headline, string reason)
        {
            if (_ended) return;
            _ended = true;
            PhaseQuestManager.Instance?.EndRun(won);

            int converted = 0;
            foreach (SectorNode s in sectors) if (s != null && s.IsConverted) converted++;
            PlagueSession.HasResult = true;
            PlagueSession.Won = won;
            PlagueSession.Headline = headline;
            PlagueSession.Reason = reason;
            PlagueSession.TimeSeconds = ElapsedSinceStart;
            PlagueSession.FinalBloom = GlobalSpread;
            PlagueSession.FinalPurge = Purge;
            PlagueSession.SectorsConverted = converted;

            PlagueUtil.Sfx(a => { a.ResetAdaptiveState(true); if (won) a.PlayWinFanfare(); else a.PlayLoseDrone(); });
            PlagueNews.Post(won ? "Meridian Station falls silent — the Reach belongs to the Bloom"
                                : "Purge complete — Meridian Station declares the canyon clean",
                            won ? NewsTone.Bloom : NewsTone.Good, true);
            OnRunEnded?.Invoke(won);
            Time.timeScale = 0f;
            _endTimer = endDelay;
        }

        // ---- Debug (development builds and editor only) ------------------------------------------
        public void DebugAddBioPoints(int n) => AddBioPoints(n);
    }
}
