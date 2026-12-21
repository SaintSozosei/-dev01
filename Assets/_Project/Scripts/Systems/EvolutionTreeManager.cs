using System;
using System.Collections.Generic;
using UnityEngine;

namespace UmbraReach.Plague
{
    public enum EvolutionBranch { Transmission, Adaptation, Disruption, Dominion }

    /// <summary>One node of the 14-node branching Evolution Tree (plus visual origin hub).</summary>
    public class EvolutionTrait
    {
        public string Id;
        public string ShortCode;          // 2-3 char emblem inside the circular node
        public EvolutionBranch Branch;
        public int Tier;                  // 1..4
        public int Cost;
        public int AlertDelta;            // positive = raises colony Alert; negative = stealth/suppression
        public string Name;
        public string BiomeBadge;         // e.g. "[BREAKS H6 THERMAL]" or ""
        public string Effect;
        public string ReqText;            // human-readable prerequisite summary
        public Vector2 GraphPos;          // normalized [0..1, 0..1] position inside the branching node graph
        public string[] VisualParents;    // edge sources for the graph canvas ("origin" or trait Id)
        public bool Owned;
    }

    /// <summary>
    /// Owns the 14-node branching Evolution Tree (3 wings with real forks + 2 cross-branch Dominion Apex nodes),
    /// supports Devolve (+65% BP refund when no owned node depends solely on it), and exposes all live modifiers
    /// for hex biome adaptation, Alert/Visibility, Purge defense, bubble chain-pops, and Spore Surge cooldown.
    /// </summary>
    public class EvolutionTreeManager : MonoBehaviour
    {
        public static EvolutionTreeManager Instance { get; private set; }

        public const int TotalEvolvableNodes = 14;

        public event Action<EvolutionTrait> OnTraitBought;
        public event Action<EvolutionTrait> OnTraitDevolved;

        private readonly List<EvolutionTrait> _traits = new List<EvolutionTrait>
        {
            // ---- TRANSMISSION WING (4 nodes: T1 -> Fork T2a/T2b -> Reconverge T3) -----------------
            new EvolutionTrait
            {
                Id = "spore_drift", ShortCode = "DRF", Branch = EvolutionBranch.Transmission, Tier = 1,
                Cost = 3, AlertDelta = +6, Name = "Spore Drift", BiomeBadge = "",
                Effect = "Global Bloom spread +25%. Unlocks Aquatic & Air Vector forks.",
                ReqText = "Requires: Umbral Origin",
                GraphPos = new Vector2(0.23f, 0.19f), VisualParents = new[] { "origin" }
            },
            new EvolutionTrait
            {
                Id = "tidal_currents", ShortCode = "TDL", Branch = EvolutionBranch.Transmission, Tier = 2,
                Cost = 5, AlertDelta = +8, Name = "Tidal Currents", BiomeBadge = "[BREAKS H4 AQUATIC]",
                Effect = "Breaks H4 AQUATIC penalty (-35% -> +25%). River hexes seed 2x faster & land at 6% Bloom.",
                ReqText = "Requires: Spore Drift",
                GraphPos = new Vector2(0.43f, 0.09f), VisualParents = new[] { "spore_drift" }
            },
            new EvolutionTrait
            {
                Id = "air_vectors", ShortCode = "AIR", Branch = EvolutionBranch.Transmission, Tier = 2,
                Cost = 5, AlertDelta = +12, Name = "Air Vectors", BiomeBadge = "[BREAKS H1 AIR HUB]",
                Effect = "Breaks H1 AIR HUB penalty (-40% -> +15%). Spores piggyback on Purge Shuttles (+4% Bloom on launch).",
                ReqText = "Requires: Spore Drift",
                GraphPos = new Vector2(0.43f, 0.28f), VisualParents = new[] { "spore_drift" }
            },
            new EvolutionTrait
            {
                Id = "canyon_leap", ShortCode = "LPE", Branch = EvolutionBranch.Transmission, Tier = 3,
                Cost = 9, AlertDelta = +14, Name = "Canyon Leap", BiomeBadge = "[LONG-RANGE JUMP]",
                Effect = "Global spread +20%. Every 15 s, 40% chance to leap across the map into a clean hex.",
                ReqText = "Requires: Tidal Currents OR Air Vectors",
                GraphPos = new Vector2(0.64f, 0.19f), VisualParents = new[] { "tidal_currents", "air_vectors" }
            },

            // ---- ADAPTATION WING (4 nodes: T1 -> Fork T2a/T2b -> Reconverge T3) -------------------
            new EvolutionTrait
            {
                Id = "photophobia", ShortCode = "ECL", Branch = EvolutionBranch.Adaptation, Tier = 1,
                Cost = 3, AlertDelta = +4, Name = "Photophobia", BiomeBadge = "[ECLIPSE BOOST]",
                Effect = "Eclipse Bloom multiplier boosted x1.5 -> x2.1. Unlocks Extremophile forks.",
                ReqText = "Requires: Umbral Origin",
                GraphPos = new Vector2(0.23f, 0.50f), VisualParents = new[] { "origin" }
            },
            new EvolutionTrait
            {
                Id = "cryo_membrane", ShortCode = "CRY", Branch = EvolutionBranch.Adaptation, Tier = 2,
                Cost = 5, AlertDelta = +4, Name = "Cryo-Membrane", BiomeBadge = "[BREAKS H5 COLD/WET]",
                Effect = "Breaks H5 COLD/WET penalty (-45% -> +10%). Orange bubbles +4 BP; Violet bubbles +12% Bloom.",
                ReqText = "Requires: Photophobia",
                GraphPos = new Vector2(0.43f, 0.42f), VisualParents = new[] { "photophobia" }
            },
            new EvolutionTrait
            {
                Id = "sulfur_shell", ShortCode = "SLF", Branch = EvolutionBranch.Adaptation, Tier = 2,
                Cost = 5, AlertDelta = +6, Name = "Sulfur Shell", BiomeBadge = "[BREAKS H6 THERMAL]",
                Effect = "Breaks H6 THERMAL penalty (-60% -> +5%). Hazard Vents -6 -> -2 Bloom; Drone suppression -35%.",
                ReqText = "Requires: Photophobia",
                GraphPos = new Vector2(0.43f, 0.58f), VisualParents = new[] { "photophobia" }
            },
            new EvolutionTrait
            {
                Id = "apex_biofilm", ShortCode = "BIO", Branch = EvolutionBranch.Adaptation, Tier = 3,
                Cost = 9, AlertDelta = +10, Name = "Apex Bio-Film", BiomeBadge = "[CUTS ALL PENALTIES]",
                Effect = "Halves ALL remaining biome penalties (including H0 Armored). Spore Surge [R] cooldown 20 s -> 14 s.",
                ReqText = "Requires: Cryo-Membrane OR Sulfur Shell",
                GraphPos = new Vector2(0.64f, 0.50f), VisualParents = new[] { "cryo_membrane", "sulfur_shell" }
            },

            // ---- DISRUPTION WING (4 nodes: T1 -> Fork T2a/T2b -> Reconverge T3) -------------------
            new EvolutionTrait
            {
                Id = "data_rot", ShortCode = "ROT", Branch = EvolutionBranch.Disruption, Tier = 1,
                Cost = 3, AlertDelta = -8, Name = "Data Rot", BiomeBadge = "[STEALTH]",
                Effect = "Slows Purge research -20% & lowers Alert (-8%). Unlocks Sabotage forks.",
                ReqText = "Requires: Umbral Origin",
                GraphPos = new Vector2(0.23f, 0.81f), VisualParents = new[] { "origin" }
            },
            new EvolutionTrait
            {
                Id = "signal_ghost", ShortCode = "GHT", Branch = EvolutionBranch.Disruption, Tier = 2,
                Cost = 5, AlertDelta = -16, Name = "Signal Ghost", BiomeBadge = "[NEUTRALIZES H2 SIGNAL]",
                Effect = "Neutralizes H2 SIGNAL Purge boost (+18% -> 0%) & cuts colony Alert (-16%) and passive detection.",
                ReqText = "Requires: Data Rot",
                GraphPos = new Vector2(0.43f, 0.72f), VisualParents = new[] { "data_rot" }
            },
            new EvolutionTrait
            {
                Id = "shuttle_hijack", ShortCode = "HJK", Branch = EvolutionBranch.Disruption, Tier = 2,
                Cost = 6, AlertDelta = -6, Name = "Shuttle Hijack", BiomeBadge = "[COUNTER-AIR]",
                Effect = "Clicked Purge Shuttles flip to +8% Bloom & 0 Purge; shuttle launch intervals 25% slower.",
                ReqText = "Requires: Data Rot",
                GraphPos = new Vector2(0.43f, 0.91f), VisualParents = new[] { "data_rot" }
            },
            new EvolutionTrait
            {
                Id = "lock_spike", ShortCode = "SPK", Branch = EvolutionBranch.Disruption, Tier = 3,
                Cost = 8, AlertDelta = -10, Name = "Lock Spike", BiomeBadge = "[FAST BREACH]",
                Effect = "Stage 2 Console 4 s -> 1.5 s, Quarantine Drop 10 s -> 2.5 s, Blue bubbles -5% Purge.",
                ReqText = "Requires: Signal Ghost OR Shuttle Hijack",
                GraphPos = new Vector2(0.64f, 0.81f), VisualParents = new[] { "signal_ghost", "shuttle_hijack" }
            },

            // ---- DOMINION APEX (2 cross-branch ultimate nodes) ------------------------------------
            new EvolutionTrait
            {
                Id = "total_convergence", ShortCode = "CNV", Branch = EvolutionBranch.Dominion, Tier = 4,
                Cost = 11, AlertDelta = +18, Name = "Total Convergence", BiomeBadge = "[BREAKS H0 ARMORED]",
                Effect = "Completely breaks H0 ARMORED Core resistance (-50% -> +15%) & unleashes +35% global Bloom surge.",
                ReqText = "Requires: (Canyon Leap OR Apex Bio-Film) + (Signal Ghost OR Shuttle Hijack)",
                GraphPos = new Vector2(0.87f, 0.34f), VisualParents = new[] { "canyon_leap", "apex_biofilm", "signal_ghost" }
            },
            new EvolutionTrait
            {
                Id = "neural_override", ShortCode = "OVR", Branch = EvolutionBranch.Dominion, Tier = 4,
                Cost = 11, AlertDelta = -20, Name = "Neural Override", BiomeBadge = "[CHAIN-POP BUBBLES]",
                Effect = "Cuts Purge research -35%, slashes Alert (-20%), and popping any bubble chain-pops nearby bubbles!",
                ReqText = "Requires: Signal Ghost + (Shuttle Hijack OR Lock Spike)",
                GraphPos = new Vector2(0.87f, 0.68f), VisualParents = new[] { "signal_ghost", "shuttle_hijack", "lock_spike" }
            },
        };

        public IReadOnlyList<EvolutionTrait> Traits => _traits;
        public int OwnedCount { get; private set; }

        // ---- Live modifiers (100% compatible with all existing systems + new biome/apex hooks) --
        public bool TidalCurrents => Has("tidal_currents");
        public bool AirVectors => Has("air_vectors");
        public bool CanyonLeap => Has("canyon_leap");
        public bool CryoMembrane => Has("cryo_membrane");
        public bool SulfurShell => Has("sulfur_shell");
        public bool ApexBioFilm => Has("apex_biofilm");
        public bool SignalGhost => Has("signal_ghost");
        public bool HijackEnabled => Has("shuttle_hijack");
        public bool LockSpike => Has("lock_spike");
        public bool TotalConvergence => Has("total_convergence");
        public bool NeuralOverride => Has("neural_override");

        public float TransmissionMult => (Has("spore_drift") ? 1.25f : 1f) * (CanyonLeap ? 1.20f : 1f) * (TotalConvergence ? 1.35f : 1f);
        public float SeedThreshold => TidalCurrents ? 20f : 28f;
        public float SeedAmount => TidalCurrents ? 6f : 3f;
        public float EclipseMult => Has("photophobia") ? 2.1f : 1.5f;
        public float VentDamage => SulfurShell ? 2f : 6f;
        public float SuppressMult => SulfurShell ? 0.65f : 1f;
        public int BioBubbleValue => CryoMembrane ? 4 : 2;
        public float SpreadBubbleValue => CryoMembrane ? 12f : 8f;
        public float PurgeResearchMult => (Has("data_rot") ? 0.80f : 1f) * (NeuralOverride ? 0.65f : 1f);
        public float ShuttleIntervalMult => HijackEnabled ? 1.25f : 1f;
        public float ConsoleSeconds => LockSpike ? 1.5f : 4f;
        public float GateSeconds => LockSpike ? 2.5f : 10f;
        public float DisruptBubbleValue => LockSpike ? 5f : 3f;
        public float SporeSurgeCooldown => ApexBioFilm ? 14f : 20f;

        /// <summary>Net Alert contribution from evolved traits (can be positive or negative).</summary>
        public float TraitAlertTotal
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < _traits.Count; i++)
                    if (_traits[i].Owned) sum += _traits[i].AlertDelta;
                return sum;
            }
        }

        /// <summary>0..100 Infectivity indicator for the Evolution Modal mini-meter.</summary>
        public float InfectivityRating
        {
            get
            {
                float v = 18f;
                if (Has("spore_drift")) v += 14f;
                if (TidalCurrents) v += 12f;
                if (AirVectors) v += 12f;
                if (CanyonLeap) v += 16f;
                if (Has("photophobia")) v += 8f;
                if (ApexBioFilm) v += 8f;
                if (TotalConvergence) v += 18f;
                return Mathf.Clamp(v, 0f, 100f);
            }
        }

        /// <summary>0..100 Cure Defense indicator for the Evolution Modal mini-meter.</summary>
        public float CureDefenseRating
        {
            get
            {
                float v = 10f;
                if (Has("data_rot")) v += 16f;
                if (SignalGhost) v += 18f;
                if (HijackEnabled) v += 16f;
                if (LockSpike) v += 14f;
                if (SulfurShell) v += 10f;
                if (NeuralOverride) v += 24f;
                return Mathf.Clamp(v, 0f, 100f);
            }
        }

        private void Awake()
        {
            Instance = this;
            OwnedCount = 0;
            for (int i = 0; i < _traits.Count; i++) _traits[i].Owned = false;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        public EvolutionTrait FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _traits.Count; i++)
                if (_traits[i].Id == id) return _traits[i];
            return null;
        }

        public bool Has(string id)
        {
            EvolutionTrait t = FindById(id);
            return t != null && t.Owned;
        }

        private bool HasAny(params string[] ids)
        {
            for (int i = 0; i < ids.Length; i++) if (Has(ids[i])) return true;
            return false;
        }

        public bool PrerequisiteMet(EvolutionTrait t)
        {
            if (t == null) return false;
            switch (t.Id)
            {
                case "spore_drift":
                case "photophobia":
                case "data_rot":
                    return true;
                case "tidal_currents":
                case "air_vectors":
                    return Has("spore_drift");
                case "canyon_leap":
                    return HasAny("tidal_currents", "air_vectors");
                case "cryo_membrane":
                case "sulfur_shell":
                    return Has("photophobia");
                case "apex_biofilm":
                    return HasAny("cryo_membrane", "sulfur_shell");
                case "signal_ghost":
                case "shuttle_hijack":
                    return Has("data_rot");
                case "lock_spike":
                    return HasAny("signal_ghost", "shuttle_hijack");
                case "total_convergence":
                    return HasAny("canyon_leap", "apex_biofilm") && HasAny("signal_ghost", "shuttle_hijack");
                case "neural_override":
                    return Has("signal_ghost") && HasAny("shuttle_hijack", "lock_spike");
                default:
                    return true;
            }
        }

        public bool CanBuy(EvolutionTrait t)
        {
            var om = OutbreakManager.Instance;
            return t != null && !t.Owned && PrerequisiteMet(t) && om != null && om.BioPoints >= t.Cost && om.IsRunning;
        }

        public int RefundAmount(EvolutionTrait t) => t == null ? 0 : Mathf.Max(1, Mathf.RoundToInt(t.Cost * 0.65f));

        /// <summary>True if owned and removing it does not orphan any other currently-owned dependent trait.</summary>
        public bool CanDevolve(EvolutionTrait t)
        {
            var om = OutbreakManager.Instance;
            if (t == null || !t.Owned || om == null || !om.IsRunning) return false;
            t.Owned = false;
            bool valid = true;
            for (int i = 0; i < _traits.Count; i++)
            {
                if (_traits[i].Owned && !PrerequisiteMet(_traits[i]))
                {
                    valid = false;
                    break;
                }
            }
            t.Owned = true;
            return valid;
        }

        public bool TryBuy(EvolutionTrait t)
        {
            if (!CanBuy(t)) return false;
            var om = OutbreakManager.Instance;
            if (!om.TrySpendBioPoints(t.Cost)) return false;
            t.Owned = true;
            OwnedCount++;
            PlagueSession.UpgradesBought = OwnedCount;
            om.RecalculateAlert();
            PlagueUtil.Sfx(a => a.PlayEvolutionUnlock());
            PlagueNews.Post($"EVOLUTION: {t.Name} unlocked — {t.Effect}", NewsTone.Bloom, true);
            OnTraitBought?.Invoke(t);
            return true;
        }

        public bool TryDevolve(EvolutionTrait t)
        {
            if (!CanDevolve(t)) return false;
            var om = OutbreakManager.Instance;
            int refund = RefundAmount(t);
            t.Owned = false;
            OwnedCount = Mathf.Max(0, OwnedCount - 1);
            PlagueSession.UpgradesBought = OwnedCount;
            om.AddBioPoints(refund);
            om.RecalculateAlert();
            PlagueUtil.Sfx(a => a.PlayUiClick());
            PlagueNews.Post($"DEVOLVED: {t.Name} purged (+{refund} BP refunded)", NewsTone.Info);
            OnTraitDevolved?.Invoke(t);
            return true;
        }
    }
}
