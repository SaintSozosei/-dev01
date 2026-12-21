using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Interactables;
using UmbraReach.Resources;

namespace UmbraReach.Quest
{
    /// <summary>
    /// Stage 2 quest objective at Spire Core (matches scene1.glb Prop_RelayConsole).
    /// Auto-installs cells in Stage 2, requires Coolant Canister on the nearby PressurePlate,
    /// and spends 20 Energy after holding E for 3 seconds to bring the Relay online.
    /// </summary>
    public class RelayConsole : Interactable
    {
        [Header("Relay Settings")]
        [SerializeField] private float activationEnergyCost = 20f;
        [SerializeField] private PressurePlate coolantPlate;
        [SerializeField] private Light statusLight;
        [SerializeField] private LineRenderer powerLineToGate;

        public bool CellsInstalled { get; private set; }
        public bool IsOnline { get; private set; }
        public bool IsCoolingReady => coolantPlate == null || coolantPlate.IsPressed;

        private void Awake()
        {
            holdDuration = 3.0f;
            interactionRadius = 5.5f;
        }

        public void Configure(PressurePlate plate, Light lightComp, LineRenderer powerLine)
        {
            coolantPlate = plate;
            statusLight = lightComp;
            powerLineToGate = powerLine;
            if (powerLineToGate != null) powerLineToGate.enabled = false;
        }

        protected override void OnPlayerEnteredRange()
        {
            QuestManager q = QuestManager.Instance;
            if (q == null) return;

            if (q.CurrentStage == QuestStage.Stage1_RecoverCells)
            {
                GameManager.Instance?.PostLanternMessage("Relay offline — recover all 3 Power Cells first.");
                return;
            }

            if (q.CurrentStage == QuestStage.Stage2_WakeRelay && !CellsInstalled)
            {
                CellsInstalled = true;
                ProceduralAudioManager.Instance?.PlayPickupChime();
                GameManager.Instance?.PostLanternMessage(
                    IsCoolingReady
                        ? "Power Cells installed — Relay CHARGED! Hold [E] for 3s (20 Energy) to bring it online."
                        : "Power Cells installed, but Relay temperature is critical! Push the Coolant Canister onto the cooling plate.");
            }
        }

        protected override void Update()
        {
            base.Update();
            UpdateStatusLight();
        }

        private void UpdateStatusLight()
        {
            if (statusLight == null) return;
            QuestManager q = QuestManager.Instance;
            if (IsOnline)
            {
                statusLight.color = UmbraPalette.SafeGreen;
                statusLight.intensity = 9f;
            }
            else if (q != null && q.CurrentStage == QuestStage.Stage2_WakeRelay)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
                statusLight.color = IsCoolingReady ? UmbraPalette.CrystalDay : UmbraPalette.AlertYellow;
                statusLight.intensity = Mathf.Lerp(3f, 8f, pulse);
            }
            else
            {
                statusLight.color = UmbraPalette.OfflineGrey;
                statusLight.intensity = 1.5f;
            }
        }

        public override string GetPromptText()
        {
            if (IsOnline) return "Relay Console — ONLINE";
            QuestManager q = QuestManager.Instance;
            if (q == null || q.CurrentStage == QuestStage.Stage1_RecoverCells)
                return "Relay Console — OFFLINE (Requires 3 Power Cells)";
            if (!IsCoolingReady)
                return "Relay Temperature Critical — Push Coolant Canister onto Plate";
            return $"Hold [E] Wake Relay Console (3s · -{activationEnergyCost:0} Energy)";
        }

        public override bool CanInteract(out string blockedReason)
        {
            blockedReason = string.Empty;
            if (IsOnline) return false;

            QuestManager q = QuestManager.Instance;
            if (q == null || q.CurrentStage != QuestStage.Stage2_WakeRelay)
            {
                blockedReason = "Relay offline — recover all 3 Power Cells first.";
                return false;
            }
            if (!IsCoolingReady)
            {
                blockedReason = "Relay temperature critical! Push the Coolant Canister onto the pressure plate first.";
                return false;
            }
            if (ResourceManager.Instance != null && ResourceManager.Instance.Energy < activationEnergyCost)
            {
                blockedReason = $"Insufficient Energy ({activationEnergyCost:0} required to wake the Relay).";
                return false;
            }
            return true;
        }

        protected override void OnInteractComplete()
        {
            if (ResourceManager.Instance == null || !ResourceManager.Instance.TrySpendEnergy(activationEnergyCost))
                return;

            IsOnline = true;
            if (powerLineToGate != null) powerLineToGate.enabled = true;
            ProceduralAudioManager.Instance?.PlayConsoleCharge();
            QuestManager.Instance?.RegisterRelayOnline();
        }

        public void ForceOnlineDebug()
        {
            CellsInstalled = true;
            IsOnline = true;
            if (powerLineToGate != null) powerLineToGate.enabled = true;
        }
    }
}
