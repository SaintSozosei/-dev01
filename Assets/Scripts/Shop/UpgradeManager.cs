using System;
using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Resources;

namespace UmbraReach.Shop
{
    /// <summary>
    /// Tracks all 6 run-scoped ship upgrades from GDD §3.8 and exposes clean stat modifiers.
    /// </summary>
    public class UpgradeManager : MonoBehaviour
    {
        public static UpgradeManager Instance { get; private set; }

        [SerializeField] private List<UpgradeData> catalog = new List<UpgradeData>();

        private readonly HashSet<UpgradeType> _owned = new HashSet<UpgradeType>();

        public IReadOnlyList<UpgradeData> Catalog => catalog;
        public event Action OnUpgradesChanged;

        public float MaxOxygen => HasUpgrade(UpgradeType.ExpandedO2Reserve) ? 125f : 100f;
        public float SolarGainMultiplier => HasUpgrade(UpgradeType.SolarFilm) ? 1.30f : 1.0f;
        public float DamageTakenMultiplier => HasUpgrade(UpgradeType.ReinforcedHull) ? 0.70f : 1.0f;
        public float SpeedMultiplier => HasUpgrade(UpgradeType.IonThrusters) ? 1.15f : 1.0f;
        public float PickupRadius => HasUpgrade(UpgradeType.CargoMagnet) ? 3.5f : 1.8f;
        public int CargoCap => HasUpgrade(UpgradeType.CargoMagnet) ? 15 : 10;
        public float PylonBloomReduction => HasUpgrade(UpgradeType.BloomInhibitor) ? 70f : 50f;
        public float PylonFreezeDuration => HasUpgrade(UpgradeType.BloomInhibitor) ? 45f : 30f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EnsureDefaultCatalog();
        }

        public void SetCatalog(List<UpgradeData> items)
        {
            catalog = items;
        }

        public bool HasUpgrade(UpgradeType type) => _owned.Contains(type);

        public bool TryPurchase(UpgradeData item)
        {
            if (item == null || HasUpgrade(item.type)) return false;
            if (ResourceManager.Instance == null || !ResourceManager.Instance.TrySpendShards(item.shardCost))
                return false;

            _owned.Add(item.type);
            GameSession.UpgradesBought++;

            if (item.type == UpgradeType.ExpandedO2Reserve)
            {
                ResourceManager.Instance.AddOxygen(25f);
            }

            ProceduralAudioManager.Instance?.PlayQuestStageComplete();
            GameManager.Instance?.PostLanternMessage($"Upgrade installed: {item.displayName} ({item.effectSummary}).");
            OnUpgradesChanged?.Invoke();
            return true;
        }

        public List<string> GetOwnedUpgradeNames()
        {
            var names = new List<string>();
            for (int i = 0; i < catalog.Count; i++)
            {
                if (catalog[i] != null && _owned.Contains(catalog[i].type))
                    names.Add(catalog[i].displayName);
            }
            return names;
        }

        private void EnsureDefaultCatalog()
        {
            if (catalog != null && catalog.Count > 0) return;
            catalog = new List<UpgradeData>
            {
                MakeRuntime(UpgradeType.ExpandedO2Reserve, "Expanded O2 Reserve", 6, "Max O2 100 -> 125 (+25 O2 now)", "More time between scrubber runs."),
                MakeRuntime(UpgradeType.SolarFilm, "Solar Film", 5, "Day Solar Gain +30%", "Stronger daytime grid economy."),
                MakeRuntime(UpgradeType.ReinforcedHull, "Reinforced Hull", 5, "Vent, Radiation & Hit Damage -30%", "Cut through canyon hazards safely."),
                MakeRuntime(UpgradeType.IonThrusters, "Ion Thrusters", 4, "Base Speed +15%", "Faster routes & easier Stage 3 switch timing."),
                MakeRuntime(UpgradeType.CargoMagnet, "Cargo Magnet", 3, "Pickup Radius 3.5m · Cargo Cap 10 -> 15", "Rapid crystal farming across cliffs."),
                MakeRuntime(UpgradeType.BloomInhibitor, "Bloom Inhibitor", 6, "Pylons: -70% Bloom & 45s Freeze", "Superior colony outbreak containment.")
            };
        }

        private static UpgradeData MakeRuntime(UpgradeType type, string name, int cost, string effect, string note)
        {
            var u = ScriptableObject.CreateInstance<UpgradeData>();
            u.type = type;
            u.displayName = name;
            u.shardCost = cost;
            u.effectSummary = effect;
            u.tacticalNote = note;
            return u;
        }
    }
}
