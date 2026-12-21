using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Interactables;
using UmbraReach.Resources;
using UmbraReach.Shop;

namespace UmbraReach.Colony
{
    /// <summary>
    /// Sector containment pylon (1 per sector, 6 total). Hold E 1s, costs 10 Energy.
    /// Reduces sector Bloom by 50 (70 with Bloom Inhibitor), freezes spread for 30s (45s),
    /// and projects an 8m LightZone safe dome while frozen (GDD §3.9).
    /// </summary>
    public class StabilizerPylon : Interactable
    {
        [Header("Pylon Settings")]
        [SerializeField] private Sector hostSector;
        [SerializeField] private float energyCost = 10f;
        [SerializeField] private float cooldownSeconds = 20f;
        [SerializeField] private LightZone domeLightZone;
        [SerializeField] private Light emitterLight;
        [SerializeField] private Renderer domeVisual;

        private float _cooldownRemaining;

        private void Awake()
        {
            holdDuration = 1.0f;
            interactionRadius = 5.0f;
            if (domeLightZone == null)
            {
                domeLightZone = GetComponent<LightZone>();
                if (domeLightZone == null) domeLightZone = gameObject.AddComponent<LightZone>();
            }
            domeLightZone.Configure(8f, false);
        }

        public void Configure(Sector sector, Light lightComp, Renderer domeRenderer)
        {
            hostSector = sector;
            emitterLight = lightComp;
            domeVisual = domeRenderer;
        }

        protected override void Update()
        {
            base.Update();

            if (_cooldownRemaining > 0f)
                _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - Time.deltaTime);

            bool activeDome = hostSector != null && !hostSector.IsLost && hostSector.IsFrozen;
            if (domeLightZone != null) domeLightZone.IsLit = activeDome;
            if (domeVisual != null) domeVisual.enabled = activeDome;

            if (emitterLight != null)
            {
                if (hostSector != null && hostSector.IsLost)
                {
                    emitterLight.enabled = false;
                }
                else
                {
                    emitterLight.enabled = true;
                    emitterLight.color = activeDome ? UmbraPalette.CrystalEclipse
                        : (_cooldownRemaining > 0f ? UmbraPalette.OfflineGrey : UmbraPalette.GlassAccentDay);
                    emitterLight.intensity = activeDome ? 10f : (_cooldownRemaining > 0f ? 1.5f : 4f);
                }
            }
        }

        public override string GetPromptText()
        {
            if (hostSector == null) return "[E] Stabilizer Pylon";
            if (hostSector.IsLost) return $"{hostSector.sectorName} Pylon — OFFLINE (Sector Lost)";
            if (_cooldownRemaining > 0f) return $"Pylon Recharging ({Mathf.CeilToInt(_cooldownRemaining)}s)";
            return $"Hold [E] Stabilize {hostSector.sectorName} (-{energyCost:0} Energy)";
        }

        public override bool CanInteract(out string blockedReason)
        {
            blockedReason = string.Empty;
            if (hostSector != null && hostSector.IsLost)
            {
                blockedReason = $"{hostSector.sectorName} is lost. Pylon cannot be reactivated.";
                return false;
            }
            if (_cooldownRemaining > 0f)
            {
                blockedReason = $"Pylon cooling down ({Mathf.CeilToInt(_cooldownRemaining)}s remaining).";
                return false;
            }
            if (ResourceManager.Instance != null && ResourceManager.Instance.Energy < energyCost)
            {
                blockedReason = $"Need {energyCost:0} Energy to activate Stabilizer Pylon.";
                return false;
            }
            return true;
        }

        protected override void OnInteractComplete()
        {
            if (ResourceManager.Instance == null || !ResourceManager.Instance.TrySpendEnergy(energyCost))
                return;

            var upgrades = FindAnyObjectByType<UpgradeManager>();
            float reduction = upgrades != null ? upgrades.PylonBloomReduction : 50f;
            float freeze = upgrades != null ? upgrades.PylonFreezeDuration : 30f;

            hostSector?.ApplyContainment(reduction, freeze);
            _cooldownRemaining = cooldownSeconds;
            ProceduralAudioManager.Instance?.PlayPylonPulse();

            if (hostSector != null)
            {
                GameManager.Instance?.PostLanternMessage(
                    $"{hostSector.sectorName} stabilized! Bloom reduced by {reduction:0}% and frozen for {freeze:0}s.");
            }
        }
    }
}
