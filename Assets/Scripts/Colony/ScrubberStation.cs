using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Interactables;
using UmbraReach.Resources;

namespace UmbraReach.Colony
{
    /// <summary>
    /// O2 Scrubber station (3 across the colony). Hold E 1.5s: converts 10 Energy into +25 O2.
    /// Goes offline if its host sector is lost to the Umbral Bloom (GDD §3.3 & §4.3).
    /// </summary>
    public class ScrubberStation : Interactable
    {
        [SerializeField] private Sector hostSector;
        [SerializeField] private float energyCost = 10f;
        [SerializeField] private float oxygenGain = 25f;
        [SerializeField] private Transform turbineSpinner;

        private void Awake()
        {
            holdDuration = 1.5f;
            interactionRadius = 5.0f;
        }

        public void Configure(Sector sector, Transform spinner = null)
        {
            hostSector = sector;
            turbineSpinner = spinner;
        }

        protected override void Update()
        {
            base.Update();
            bool online = hostSector == null || !hostSector.IsLost;
            if (turbineSpinner != null && online)
                turbineSpinner.Rotate(Vector3.up, 140f * Time.deltaTime, Space.Self);
        }

        public override string GetPromptText()
        {
            if (hostSector != null && hostSector.IsLost)
                return "O2 Scrubber — OFFLINE (Sector Lost)";
            return $"Hold [E] Cycle O2 Scrubber (-{energyCost:0} Energy -> +{oxygenGain:0} O2)";
        }

        public override bool CanInteract(out string blockedReason)
        {
            blockedReason = string.Empty;
            if (hostSector != null && hostSector.IsLost)
            {
                blockedReason = "Scrubber offline — this sector was consumed by the Bloom.";
                return false;
            }
            if (ResourceManager.Instance != null && ResourceManager.Instance.Energy < energyCost)
            {
                blockedReason = $"Insufficient Energy ({energyCost:0} required to run O2 Scrubber).";
                return false;
            }
            return true;
        }

        protected override void OnInteractComplete()
        {
            if (ResourceManager.Instance == null || !ResourceManager.Instance.TrySpendEnergy(energyCost))
                return;

            ResourceManager.Instance.AddOxygen(oxygenGain);
            ProceduralAudioManager.Instance?.PlayConsoleCharge();
            GameManager.Instance?.PostLanternMessage($"O2 Scrubber cycled: +{oxygenGain:0} Colony Oxygen restored.");
        }
    }
}
