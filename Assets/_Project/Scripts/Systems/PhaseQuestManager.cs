using System;
using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Strict 3-stage sequential gatekeeper (GDD §3.6):
    /// Patient Zero (setup) → Stage 1 Outbreak (reach 35% spread across the 6 outer hexes) → Stage 2 Breach Quarantine
    /// (activate the Relay Console on Hex_2_NE, Quarantine Barrier around Hex_0_Center drops) → Stage 3 Total Convergence (all 7 hexes at 100%).
    /// Transitions only happen through Advance(expected), which refuses anything out of order.
    /// </summary>
    public class PhaseQuestManager : MonoBehaviour
    {
        public static PhaseQuestManager Instance { get; private set; }

        [SerializeField] private float outbreakTarget = 35f;
        [SerializeField] private int stageBonusBioPoints = 5;
        [SerializeField] private RelayConsoleSwitch relayConsole;
        [SerializeField] private QuarantineGate quarantineGate;

        public Phase Current { get; private set; } = Phase.PatientZero;
        public float OutbreakTarget => outbreakTarget;
        public RelayConsoleSwitch Console => relayConsole;
        public QuarantineGate Gate => quarantineGate;

        public event Action<Phase> OnPhaseChanged;

        private void Awake() => Instance = this;
        private void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Moves to the next phase only if the current phase is exactly <paramref name="expected"/>.</summary>
        public bool Advance(Phase expected)
        {
            if (Current != expected) return false;
            switch (Current)
            {
                case Phase.PatientZero: SetPhase(Phase.Outbreak); break;
                case Phase.Outbreak: SetPhase(Phase.BreachQuarantine); break;
                case Phase.BreachQuarantine: SetPhase(Phase.TotalConvergence); break;
                default: return false;
            }
            return true;
        }

        public void EndRun(bool won)
        {
            if (Current == Phase.Won || Current == Phase.Lost) return;
            SetPhase(won ? Phase.Won : Phase.Lost);
        }

        private void SetPhase(Phase p)
        {
            Current = p;
            var om = OutbreakManager.Instance;

            switch (p)
            {
                case Phase.Outbreak:
                    PlagueNews.Post($"STAGE 1 — OUTBREAK: spread the Bloom to {PlagueCulture.Pct(outbreakTarget)} across the 6 outer hexes", NewsTone.Bloom);
                    break;
                case Phase.BreachQuarantine:
                    om?.AddBioPoints(stageBonusBioPoints);
                    PlagueUtil.Sfx(a => a.PlayQuestStageComplete());
                    PlagueNews.Post("STAGE 2 — BREACH QUARANTINE: Relay Console on Hex 2 (Relay Ridge) is exposed", NewsTone.Warning, true);
                    relayConsole?.Unlock();
                    break;
                case Phase.TotalConvergence:
                    om?.AddBioPoints(stageBonusBioPoints);
                    PlagueUtil.Sfx(a => a.PlayQuestStageComplete());
                    PlagueNews.Post("STAGE 3 — TOTAL CONVERGENCE: infect Hex 0 Core Citadel and convert all 7 hex sectors", NewsTone.Critical, true);
                    om?.SeedCore();
                    break;
            }
            OnPhaseChanged?.Invoke(p);
        }

        private void Update()
        {
            var om = OutbreakManager.Instance;
            if (om == null || !om.IsRunning) return;
            if (Current == Phase.Outbreak && om.OuterSpread >= outbreakTarget)
                Advance(Phase.Outbreak);
        }

        /// <summary>Called by the gate when it has fully dropped.</summary>
        public void NotifyGateOpened() => Advance(Phase.BreachQuarantine);

        public int StageNumber => Current == Phase.Outbreak ? 1 : Current == Phase.BreachQuarantine ? 2
                                 : Current == Phase.TotalConvergence ? 3 : 0;

        public string StageTitle
        {
            get
            {
                switch (Current)
                {
                    case Phase.PatientZero: return "CHOOSE PATIENT ZERO";
                    case Phase.Outbreak: return $"STAGE 1/3: Reach {PlagueCulture.Pct(outbreakTarget)} Outer Spread";
                    case Phase.BreachQuarantine: return "STAGE 2/3: Breach Quarantine";
                    case Phase.TotalConvergence: return "STAGE 3/3: Total Convergence";
                    case Phase.Won: return "CONVERGENCE";
                    default: return "PURGED";
                }
            }
        }

        public string StageGoal
        {
            get
            {
                var om = OutbreakManager.Instance;
                switch (Current)
                {
                    case Phase.PatientZero: return "Click any outer hex (Hex 1–6) to start the outbreak";
                    case Phase.Outbreak: return $"Reach {PlagueCulture.Pct(outbreakTarget)} spread across outer hexes ({PlagueCulture.Pct(om != null ? om.OuterSpread : 0f)} now)";
                    case Phase.BreachQuarantine:
                        if (quarantineGate != null && quarantineGate.IsDropping) return $"Quarantine Barrier failing… {PlagueCulture.Pct(quarantineGate.DropProgress * 100f)}";
                        if (relayConsole != null && relayConsole.IsCharging) return $"Relay overriding… {PlagueCulture.Pct(relayConsole.ChargeProgress * 100f)}";
                        return $"Click Relay Console on Hex 2 Relay Ridge ({RelayConsoleSwitch.CostBioPoints} BP) to unseal Hex 0";
                    case Phase.TotalConvergence: return "Infect Hex 0 Core Citadel and convert all 7 hex sectors before Purge hits 100%";
                    default: return "";
                }
            }
        }
    }
}
