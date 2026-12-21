using System;
using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.Colony
{
    /// <summary>
    /// Coordinates the 6 colony sectors, 90-second grace period, Eclipse acceleration (1.5x),
    /// and quest-stage escalation (1.15x per completed stage) (GDD §3.9).
    /// </summary>
    public class AnomalyManager : MonoBehaviour
    {
        public static AnomalyManager Instance { get; private set; }

        [Header("Spread Rules")]
        [SerializeField] private float gracePeriodSeconds = 90f;
        [SerializeField] private float baseSpreadRate = 0.40f;
        [SerializeField] private float eclipseSpreadMultiplier = 1.5f;
        [SerializeField] private float stageEscalationFactor = 1.15f;

        [Header("Sectors (1..6)")]
        [SerializeField] private List<Sector> sectors = new List<Sector>();

        public IReadOnlyList<Sector> Sectors => sectors;
        public float GraceRemaining { get; private set; }
        public bool IsGracePeriodActive => GraceRemaining > 0f;
        public int LostSectorCount { get; private set; }
        public float AverageBloomPercent { get; private set; }
        public Sector CurrentPlayerSector { get; private set; }

        public event Action<Sector> OnSectorLost;

        private float _stageMultiplier = 1f;
        private CycleManager _cycle;
        private bool _graceEndedAnnounced;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            GraceRemaining = gracePeriodSeconds;
        }

        private void Start()
        {
            _cycle = FindAnyObjectByType<CycleManager>();
            if (sectors.Count == 0)
            {
                sectors.AddRange(FindObjectsByType<Sector>(FindObjectsSortMode.None));
                sectors.Sort((a, b) => a.sectorIndex.CompareTo(b.sectorIndex));
            }

            foreach (Sector s in sectors)
            {
                if (s != null) s.OnSectorLost += HandleSectorLost;
            }
            RecalculateSummary();
        }

        public void SetSectors(List<Sector> sectorList)
        {
            sectors = sectorList;
        }

        public void ApplyDifficulty(DifficultyProfile profile)
        {
            if (profile == null) return;
            baseSpreadRate = profile.bloomSpreadBaseRate;
        }

        public void ApplyStageEscalation(int completedStages)
        {
            _stageMultiplier = Mathf.Pow(stageEscalationFactor, Mathf.Max(0, completedStages));
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            float dt = Time.deltaTime;
            if (GraceRemaining > 0f)
            {
                GraceRemaining = Mathf.Max(0f, GraceRemaining - dt);
                if (GraceRemaining <= 0f && !_graceEndedAnnounced)
                {
                    _graceEndedAnnounced = true;
                    GameManager.Instance?.PostLanternMessage(
                        "Umbral Bloom is now spreading from Hydro Docks! Use Stabilizer Pylons to contain outbreaks.");
                }
            }
            else
            {
                float eclipseMult = (_cycle != null && _cycle.IsEclipse) ? eclipseSpreadMultiplier : 1f;
                float effectiveRate = baseSpreadRate * eclipseMult * _stageMultiplier;

                for (int i = 0; i < sectors.Count; i++)
                {
                    if (sectors[i] != null)
                        sectors[i].TickBloom(effectiveRate, dt);
                }
            }

            RecalculateSummary();
        }

        private void RecalculateSummary()
        {
            int lost = 0;
            float sum = 0f;
            Sector playerSec = null;

            for (int i = 0; i < sectors.Count; i++)
            {
                Sector s = sectors[i];
                if (s == null) continue;
                if (s.IsLost) lost++;
                sum += s.BloomPercent;
                if (s.PlayerInside) playerSec = s;
            }

            LostSectorCount = lost;
            AverageBloomPercent = sectors.Count > 0 ? sum / sectors.Count : 0f;
            CurrentPlayerSector = playerSec;
        }

        private void HandleSectorLost(Sector s)
        {
            RecalculateSummary();
            OnSectorLost?.Invoke(s);
        }

        public List<Sector> GetSwarmSpawningSectors()
        {
            var result = new List<Sector>();
            for (int i = 0; i < sectors.Count; i++)
            {
                Sector s = sectors[i];
                if (s != null && !s.IsLost && s.BloomPercent >= 50f)
                    result.Add(s);
            }
            return result;
        }
    }
}
