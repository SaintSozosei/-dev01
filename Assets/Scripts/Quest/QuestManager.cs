using System;
using System.Collections.Generic;
using UnityEngine;
using UmbraReach.AI;
using UmbraReach.Audio;
using UmbraReach.Colony;
using UmbraReach.Core;

namespace UmbraReach.Quest
{
    public enum QuestStage
    {
        Stage1_RecoverCells = 0,
        Stage2_WakeRelay = 1,
        Stage3_FireGate = 2,
        Completed = 3
    }

    /// <summary>
    /// Enforces the strict 3-stage sequential quest chain (GDD §3.5):
    /// Stage 1: Recover 3 Power Cells -> Stage 2: Wake the Relay Console (with Coolant Canister on plate + 20 E)
    /// -> Stage 3: Activate West & East Array Switches (25s window) & Fire Stabilization Gate (50 E).
    /// Also triggers escalation on each completed stage and supplies objective coordinates for the HUD arrow.
    /// </summary>
    public class QuestManager : MonoBehaviour
    {
        public static QuestManager Instance { get; private set; }

        [Header("Quest References")]
        [SerializeField] private List<PowerCell> powerCells = new List<PowerCell>();
        [SerializeField] private RelayConsole relayConsole;
        [SerializeField] private ArraySwitch westSwitch;
        [SerializeField] private ArraySwitch eastSwitch;
        [SerializeField] private StabilizationGate stabilizationGate;

        public QuestStage CurrentStage { get; private set; } = QuestStage.Stage1_RecoverCells;
        public int CellsCollected { get; private set; }
        public int TotalCellsRequired => Mathf.Max(3, powerCells.Count);
        public bool AreBothArraySwitchesActive =>
            westSwitch != null && eastSwitch != null && westSwitch.IsActive && eastSwitch.IsActive;

        public ArraySwitch WestSwitch => westSwitch;
        public ArraySwitch EastSwitch => eastSwitch;

        public event Action<QuestStage> OnStageChanged;
        public event Action OnQuestProgressChanged;

        private int _completedStages;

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
            if (powerCells.Count == 0)
                powerCells.AddRange(FindObjectsByType<PowerCell>(FindObjectsSortMode.None));
            if (relayConsole == null)
                relayConsole = FindAnyObjectByType<RelayConsole>();
            if (stabilizationGate == null)
                stabilizationGate = FindAnyObjectByType<StabilizationGate>();

            if (westSwitch == null || eastSwitch == null)
            {
                var switches = FindObjectsByType<ArraySwitch>(FindObjectsSortMode.None);
                foreach (var sw in switches)
                {
                    if (sw.SwitchId.Contains("West")) westSwitch = sw;
                    else if (sw.SwitchId.Contains("East")) eastSwitch = sw;
                }
            }

            OnStageChanged?.Invoke(CurrentStage);
            OnQuestProgressChanged?.Invoke();
        }

        public void Configure(
            List<PowerCell> cells,
            RelayConsole relay,
            ArraySwitch west,
            ArraySwitch east,
            StabilizationGate gate)
        {
            powerCells = cells;
            relayConsole = relay;
            westSwitch = west;
            eastSwitch = east;
            stabilizationGate = gate;
        }

        public void RegisterPowerCellCollected(PowerCell cell)
        {
            if (CurrentStage != QuestStage.Stage1_RecoverCells) return;

            CellsCollected++;
            ProceduralAudioManager.Instance?.PlayPickupChime();
            OnQuestProgressChanged?.Invoke();

            if (CellsCollected >= TotalCellsRequired)
            {
                AdvanceToStage(QuestStage.Stage2_WakeRelay);
                GameManager.Instance?.PostLanternMessage(
                    "All 3 Power Cells recovered! Deliver them to the Relay Console at Spire Core and push the Coolant Canister onto its pressure plate.");
            }
            else
            {
                GameManager.Instance?.PostLanternMessage(
                    $"Power Cell secured ({CellsCollected}/{TotalCellsRequired}). Locate the remaining cells.");
            }
        }

        public void RegisterRelayOnline()
        {
            if (CurrentStage != QuestStage.Stage2_WakeRelay) return;

            AdvanceToStage(QuestStage.Stage3_FireGate);
            GameManager.Instance?.PostLanternMessage(
                "Relay Console ONLINE! Power routed to Spire Gate. Flip BOTH West and East Array Switches within 25s, then fire the Stabilization Gate (50 Energy).");
        }

        public void RegisterGateFired()
        {
            if (CurrentStage != QuestStage.Stage3_FireGate) return;
            CurrentStage = QuestStage.Completed;
            OnStageChanged?.Invoke(CurrentStage);
            OnQuestProgressChanged?.Invoke();
            GameManager.Instance?.TriggerWin();
        }

        private void AdvanceToStage(QuestStage next)
        {
            CurrentStage = next;
            _completedStages++;
            GameSession.HighestStageReached = Mathf.Max(GameSession.HighestStageReached, (int)CurrentStage + 1);

            ApplyStageEscalation();

            ProceduralAudioManager.Instance?.PlayQuestStageComplete();
            OnStageChanged?.Invoke(CurrentStage);
            OnQuestProgressChanged?.Invoke();
        }

        private void ApplyStageEscalation()
        {
            AnomalyManager.Instance?.ApplyStageEscalation(_completedStages);

            // Speed up active drones +10% and activate one reserve drone (GDD §3.4 & §3.6)
            WardenDrone[] drones = FindObjectsByType<WardenDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            bool activatedReserve = false;
            for (int i = 0; i < drones.Length; i++)
            {
                drones[i].ApplyStageSpeedEscalation(_completedStages);
                if (!activatedReserve && !drones[i].gameObject.activeSelf)
                {
                    drones[i].gameObject.SetActive(true);
                    activatedReserve = true;
                }
            }
        }

        public void DebugAdvanceStage()
        {
            switch (CurrentStage)
            {
                case QuestStage.Stage1_RecoverCells:
                    CellsCollected = TotalCellsRequired;
                    foreach (var c in powerCells)
                        if (c != null) c.gameObject.SetActive(false);
                    AdvanceToStage(QuestStage.Stage2_WakeRelay);
                    break;
                case QuestStage.Stage2_WakeRelay:
                    relayConsole?.ForceOnlineDebug();
                    AdvanceToStage(QuestStage.Stage3_FireGate);
                    break;
                case QuestStage.Stage3_FireGate:
                    RegisterGateFired();
                    break;
            }
        }

        public string GetStageHeader()
        {
            return CurrentStage switch
            {
                QuestStage.Stage1_RecoverCells => "STAGE 1/3 — RECOVER THE CELLS",
                QuestStage.Stage2_WakeRelay => "STAGE 2/3 — WAKE THE RELAY",
                QuestStage.Stage3_FireGate => "STAGE 3/3 — FIRE THE GATE",
                _ => "STAGE 3/3 — CANYON STABILIZED"
            };
        }

        public string GetObjectiveSubtext()
        {
            return CurrentStage switch
            {
                QuestStage.Stage1_RecoverCells => $"Power Cells collected: {CellsCollected}/{TotalCellsRequired}",
                QuestStage.Stage2_WakeRelay => relayConsole != null && relayConsole.IsCoolingReady
                    ? "Coolant ready — Hold [E] at Relay Console (20 Energy)"
                    : "Push Coolant Canister onto Relay Plate, then hold [E]",
                QuestStage.Stage3_FireGate => AreBothArraySwitchesActive
                    ? "GATE OPEN — Enter chamber & hold [E] (50 Energy)"
                    : "Flip West & East Array Switches (25s timer)",
                _ => "Stabilization pulse fired!"
            };
        }

        /// <summary>
        /// Returns the closest relevant objective world position for the off-screen HUD directional arrow.
        /// </summary>
        public bool TryGetPrimaryObjectivePosition(Vector3 fromPos, out Vector3 targetPos, out string label)
        {
            targetPos = Vector3.zero;
            label = string.Empty;

            if (CurrentStage == QuestStage.Stage1_RecoverCells)
            {
                float bestDist = float.MaxValue;
                PowerCell best = null;
                for (int i = 0; i < powerCells.Count; i++)
                {
                    PowerCell c = powerCells[i];
                    if (c == null || c.IsCollected || !c.gameObject.activeInHierarchy) continue;
                    float d = Vector3.SqrMagnitude(c.transform.position - fromPos);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = c;
                    }
                }
                if (best != null)
                {
                    targetPos = best.transform.position;
                    label = best.CellLabel;
                    return true;
                }
            }
            else if (CurrentStage == QuestStage.Stage2_WakeRelay && relayConsole != null)
            {
                targetPos = relayConsole.transform.position;
                label = "Relay Console";
                return true;
            }
            else if (CurrentStage == QuestStage.Stage3_FireGate)
            {
                if (AreBothArraySwitchesActive && stabilizationGate != null)
                {
                    targetPos = stabilizationGate.EmitterWorldPosition;
                    label = "Stabilization Gate";
                    return true;
                }
                if (westSwitch != null && !westSwitch.IsActive && (eastSwitch == null || eastSwitch.IsActive ||
                    Vector3.SqrMagnitude(westSwitch.transform.position - fromPos) <= Vector3.SqrMagnitude(eastSwitch.transform.position - fromPos)))
                {
                    targetPos = westSwitch.transform.position;
                    label = "West Array Switch";
                    return true;
                }
                if (eastSwitch != null && !eastSwitch.IsActive)
                {
                    targetPos = eastSwitch.transform.position;
                    label = "East Array Switch";
                    return true;
                }
            }

            return false;
        }
    }
}
