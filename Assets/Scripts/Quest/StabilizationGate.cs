using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Interactables;
using UmbraReach.Resources;

namespace UmbraReach.Quest
{
    /// <summary>
    /// Stage 3 Stabilization Gate & Emitter at Spire Core (binds to scene1.glb Prop_BarrierGate).
    /// Opens its barrier gate while both Array Switches are active; holding E for 2s with >= 50 Energy wins the run.
    /// </summary>
    public class StabilizationGate : Interactable
    {
        [Header("Gate & Emitter")]
        [SerializeField] private Gate barrierGate;
        [SerializeField] private Transform emitterPoint;
        [SerializeField] private float fireEnergyCost = 50f;
        [SerializeField] private Light gateStatusLight;

        public Vector3 EmitterWorldPosition => emitterPoint != null ? emitterPoint.position : transform.position;
        public bool IsFired { get; private set; }

        private void Awake()
        {
            holdDuration = 2.0f;
            interactionRadius = 6.5f;
        }

        public void Configure(Gate gate, Transform emitter, Light statusLight)
        {
            barrierGate = gate;
            emitterPoint = emitter;
            gateStatusLight = statusLight;
        }

        protected override void Update()
        {
            base.Update();

            QuestManager q = QuestManager.Instance;
            bool shouldBeOpen = IsFired || (q != null && q.CurrentStage == QuestStage.Stage3_FireGate && q.AreBothArraySwitchesActive);

            if (barrierGate != null)
                barrierGate.SetOpen(shouldBeOpen);

            if (gateStatusLight != null)
            {
                if (IsFired)
                {
                    gateStatusLight.color = UmbraPalette.ShuttleRingDay;
                    gateStatusLight.intensity = 24f;
                }
                else if (shouldBeOpen)
                {
                    gateStatusLight.color = UmbraPalette.SafeGreen;
                    gateStatusLight.intensity = 11f;
                }
                else if (q != null && q.CurrentStage == QuestStage.Stage3_FireGate)
                {
                    gateStatusLight.color = UmbraPalette.AlertYellow;
                    gateStatusLight.intensity = 6f;
                }
                else
                {
                    gateStatusLight.color = UmbraPalette.OfflineGrey;
                    gateStatusLight.intensity = 2f;
                }
            }
        }

        public override string GetPromptText()
        {
            if (IsFired) return "STABILIZATION GATE FIRED";
            QuestManager q = QuestManager.Instance;
            if (q == null || q.CurrentStage < QuestStage.Stage3_FireGate)
                return "Stabilization Gate — OFFLINE (Complete Relay First)";
            if (!q.AreBothArraySwitchesActive)
                return "Stabilization Gate LOCKED — Activate Both West & East Array Switches";

            if (ResourceManager.Instance != null && ResourceManager.Instance.Energy < fireEnergyCost)
                return $"INSUFFICIENT CHARGE — {fireEnergyCost:0} ENERGY REQUIRED";

            return $"Hold [E] FIRE STABILIZATION GATE (2s · -{fireEnergyCost:0} Energy)";
        }

        public override bool CanInteract(out string blockedReason)
        {
            blockedReason = string.Empty;
            if (IsFired) return false;

            QuestManager q = QuestManager.Instance;
            if (q == null || q.CurrentStage < QuestStage.Stage3_FireGate)
            {
                blockedReason = "Stabilization Gate offline — wake the Relay Console first.";
                return false;
            }
            if (!q.AreBothArraySwitchesActive)
            {
                blockedReason = "Blast doors locked — flip both West and East Array Switches within 25s!";
                return false;
            }
            if (ResourceManager.Instance != null && ResourceManager.Instance.Energy < fireEnergyCost)
            {
                blockedReason = $"INSUFFICIENT CHARGE — {fireEnergyCost:0} Energy required to fire the gate!";
                return false;
            }
            return true;
        }

        protected override void OnInteractComplete()
        {
            if (ResourceManager.Instance == null || !ResourceManager.Instance.TrySpendEnergy(fireEnergyCost))
                return;

            IsFired = true;
            ProceduralAudioManager.Instance?.PlayGateOpen();
            QuestManager.Instance?.RegisterGateFired();
        }
    }
}
