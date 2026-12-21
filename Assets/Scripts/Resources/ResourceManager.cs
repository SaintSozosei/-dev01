using System;
using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Colony;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Shop;

namespace UmbraReach.Resources
{
    /// <summary>
    /// Owns Oxygen (O2), Energy, and Crystal Shards (GDD §3.3).
    /// Handles passive day/eclipse/lost-sector drain, solar recharge, 10s grid-collapse countdown,
    /// low-resource alerts (30% pulse, 15% alarm), and shard refining.
    /// </summary>
    public class ResourceManager : MonoBehaviour
    {
        public static ResourceManager Instance { get; private set; }

        [Header("Base Capacities")]
        [SerializeField] private float baseMaxO2 = 100f;
        [SerializeField] private float maxEnergy = 100f;
        [SerializeField] private int baseCargoCap = 10;

        [Header("Passive Rates (Colonist Base)")]
        [SerializeField] private float o2DayDrainPerSec = 0.25f;
        [SerializeField] private float o2EclipseDrainPerSec = 0.35f;
        [SerializeField] private float o2LostSectorDrainPerSec = 0.05f;
        [SerializeField] private float energySolarGainPerSec = 0.40f;
        [SerializeField] private float energyEclipseDrainPerSec = 0.20f;
        [SerializeField] private float gridCollapseDuration = 10f;

        public float Oxygen { get; private set; } = 100f;
        public float MaxOxygen => _upgrades != null ? _upgrades.MaxOxygen : baseMaxO2;
        public float Energy { get; private set; } = 60f;
        public float MaxEnergy => maxEnergy;
        public int Shards { get; private set; }
        public int CargoCap => _upgrades != null ? _upgrades.CargoCap : baseCargoCap;

        public bool IsGridCollapsing => _gridCollapseTimer > 0f;
        public float GridCollapseRemaining => Mathf.Max(0f, gridCollapseDuration - _gridCollapseTimer);
        public bool GridCollapseTriggered { get; private set; }

        public bool IsLowO2 => Oxygen <= MaxOxygen * 0.30f;
        public bool IsCriticalO2 => Oxygen <= MaxOxygen * 0.15f;
        public bool IsLowEnergy => Energy <= MaxEnergy * 0.30f;
        public bool IsCriticalEnergy => Energy <= MaxEnergy * 0.15f;

        public event Action OnResourcesChanged;

        private float _o2DrainMultiplier = 1f;
        private float _gridCollapseTimer;
        private bool _warnedLowO2;
        private bool _warnedLowEnergy;
        private float _alarmBeepTimer;

        private CycleManager _cycle;
        private AnomalyManager _anomaly;
        private UpgradeManager _upgrades;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            _cycle = FindAnyObjectByType<CycleManager>();
            _anomaly = FindAnyObjectByType<AnomalyManager>();
            _upgrades = FindAnyObjectByType<UpgradeManager>();
            OnResourcesChanged?.Invoke();
        }

        public void ApplyDifficulty(DifficultyProfile profile)
        {
            if (profile == null) return;
            _o2DrainMultiplier = profile.o2DrainMultiplier;
            Oxygen = Mathf.Clamp(profile.startingO2, 0f, MaxOxygen);
            Energy = Mathf.Clamp(profile.startingEnergy, 0f, MaxEnergy);
            OnResourcesChanged?.Invoke();
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            float dt = Time.deltaTime;
            float eclipseT = _cycle != null ? _cycle.EclipseWeight : 0f;
            int lostSectors = _anomaly != null ? _anomaly.LostSectorCount : 0;

            // Passive O2 drain
            float o2Rate = Mathf.Lerp(o2DayDrainPerSec, o2EclipseDrainPerSec, eclipseT) * _o2DrainMultiplier;
            o2Rate += lostSectors * o2LostSectorDrainPerSec;
            Oxygen = Mathf.Clamp(Oxygen - o2Rate * dt, 0f, MaxOxygen);

            // Passive Energy flow (Day solar vs Eclipse station lighting drain)
            float solarMult = _upgrades != null ? _upgrades.SolarGainMultiplier : 1f;
            float energyDelta = (1f - eclipseT) * energySolarGainPerSec * solarMult - eclipseT * energyEclipseDrainPerSec;
            Energy = Mathf.Clamp(Energy + energyDelta * dt, 0f, MaxEnergy);

            // Grid Collapse 10-second timer when Energy == 0
            if (Energy <= 0.001f)
            {
                Energy = 0f;
                _gridCollapseTimer += dt;
                if (_gridCollapseTimer >= gridCollapseDuration)
                    GridCollapseTriggered = true;
            }
            else
            {
                _gridCollapseTimer = 0f;
            }

            UpdateWarnings(dt);
            OnResourcesChanged?.Invoke();
        }

        private void UpdateWarnings(float dt)
        {
            if (IsLowO2 && !_warnedLowO2)
            {
                _warnedLowO2 = true;
                GameManager.Instance?.PostLanternMessage("Warning: Colony Oxygen below 30%. Activate an O2 Scrubber!");
            }
            else if (Oxygen > MaxOxygen * 0.40f)
            {
                _warnedLowO2 = false;
            }

            if (IsLowEnergy && !_warnedLowEnergy)
            {
                _warnedLowEnergy = true;
                GameManager.Instance?.PostLanternMessage("Warning: Grid Energy below 30%. Refine Crystal Shards at a Docking Pad.");
            }
            else if (Energy > MaxEnergy * 0.40f)
            {
                _warnedLowEnergy = false;
            }

            if (IsCriticalO2 || IsCriticalEnergy)
            {
                _alarmBeepTimer -= dt;
                if (_alarmBeepTimer <= 0f)
                {
                    _alarmBeepTimer = 1.15f;
                    ProceduralAudioManager.Instance?.PlayLowResourceAlarm();
                }
            }
        }

        public void AddOxygen(float amount)
        {
            Oxygen = Mathf.Clamp(Oxygen + amount, 0f, MaxOxygen);
            OnResourcesChanged?.Invoke();
        }

        public void DamageOxygen(float rawAmount, bool affectedByHullUpgrade = true)
        {
            float mult = affectedByHullUpgrade && _upgrades != null ? _upgrades.DamageTakenMultiplier : 1f;
            Oxygen = Mathf.Clamp(Oxygen - rawAmount * mult, 0f, MaxOxygen);
            OnResourcesChanged?.Invoke();
        }

        public void AddEnergy(float amount)
        {
            Energy = Mathf.Clamp(Energy + amount, 0f, MaxEnergy);
            if (Energy > 0.01f) _gridCollapseTimer = 0f;
            OnResourcesChanged?.Invoke();
        }

        public bool TrySpendEnergy(float amount)
        {
            if (Energy + 0.001f < amount) return false;
            Energy = Mathf.Clamp(Energy - amount, 0f, MaxEnergy);
            OnResourcesChanged?.Invoke();
            return true;
        }

        public void DamageEnergy(float rawAmount, bool affectedByHullUpgrade = true)
        {
            float mult = affectedByHullUpgrade && _upgrades != null ? _upgrades.DamageTakenMultiplier : 1f;
            Energy = Mathf.Clamp(Energy - rawAmount * mult, 0f, MaxEnergy);
            OnResourcesChanged?.Invoke();
        }

        public bool TryAddShard(int count = 1)
        {
            if (Shards >= CargoCap) return false;
            int added = Mathf.Min(count, CargoCap - Shards);
            Shards += added;
            GameSession.TotalShardsCollected += added;
            OnResourcesChanged?.Invoke();
            return added > 0;
        }

        public void AddShards(int count)
        {
            Shards = Mathf.Clamp(Shards + count, 0, CargoCap);
            GameSession.TotalShardsCollected += count;
            OnResourcesChanged?.Invoke();
        }

        public bool TrySpendShards(int cost)
        {
            if (Shards < cost) return false;
            Shards -= cost;
            OnResourcesChanged?.Invoke();
            return true;
        }

        public bool TryRefineOneShard()
        {
            if (Shards <= 0 || Energy >= MaxEnergy - 0.01f) return false;
            Shards--;
            AddEnergy(6f);
            ProceduralAudioManager.Instance?.PlayPickupChime();
            return true;
        }

        public bool TrySynthesizeShardFromEnergy()
        {
            if (Shards >= CargoCap || Energy < 6f) return false;
            if (!TrySpendEnergy(6f)) return false;
            Shards++;
            ProceduralAudioManager.Instance?.PlayPickupChime();
            OnResourcesChanged?.Invoke();
            return true;
        }

        public int RefineAllShards()
        {
            int refined = 0;
            while (Shards > 0 && Energy < MaxEnergy - 0.01f)
            {
                Shards--;
                Energy = Mathf.Clamp(Energy + 6f, 0f, MaxEnergy);
                refined++;
            }
            if (refined > 0)
            {
                _gridCollapseTimer = 0f;
                ProceduralAudioManager.Instance?.PlayPickupChime();
                OnResourcesChanged?.Invoke();
            }
            return refined;
        }

        public void FillAllResources()
        {
            Oxygen = MaxOxygen;
            Energy = MaxEnergy;
            _gridCollapseTimer = 0f;
            OnResourcesChanged?.Invoke();
        }

        public void SetOxygenZeroDebug()
        {
            Oxygen = 0f;
            OnResourcesChanged?.Invoke();
        }
    }
}
