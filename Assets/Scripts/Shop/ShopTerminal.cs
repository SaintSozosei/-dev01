using UnityEngine;
using UmbraReach.Colony;
using UmbraReach.Core;
using UmbraReach.Interactables;

namespace UmbraReach.Shop
{
    /// <summary>
    /// Docking Pad terminal (Hangar Ring & East Landing Pads). Acts as a safe LightZone
    /// (swarms dissolve, drones blocked) and opens the Refine + Upgrade Shop on [E] (GDD §3.8).
    /// </summary>
    public class ShopTerminal : Interactable
    {
        [SerializeField] private string padName = "Docking Pad";
        [SerializeField] private Sector hostSector;
        [SerializeField] private LightZone safeLightZone;
        [SerializeField] private Light floodLight;

        private void Awake()
        {
            holdDuration = 0f;
            interactionRadius = 6.5f;
            if (safeLightZone == null)
            {
                safeLightZone = GetComponent<LightZone>();
                if (safeLightZone == null) safeLightZone = gameObject.AddComponent<LightZone>();
            }
            safeLightZone.Configure(10f, true);
        }

        public void Configure(string nameLabel, Sector sector, Light padLight)
        {
            padName = nameLabel;
            hostSector = sector;
            floodLight = padLight;
        }

        protected override void Update()
        {
            base.Update();
            bool online = hostSector == null || !hostSector.IsLost;
            if (safeLightZone != null) safeLightZone.IsLit = online;
            if (floodLight != null) floodLight.enabled = online;
        }

        public override string GetPromptText()
        {
            if (hostSector != null && hostSector.IsLost)
                return $"{padName} — OFFLINE (Sector Lost)";
            return $"Press [E] Dock at {padName} (Refine Shards & Upgrades)";
        }

        public override bool CanInteract(out string blockedReason)
        {
            blockedReason = string.Empty;
            if (hostSector != null && hostSector.IsLost)
            {
                blockedReason = $"{padName} is offline — sector lost to Umbral Bloom.";
                return false;
            }
            return true;
        }

        protected override void OnInteractComplete()
        {
            GameManager.Instance?.OpenShop();
        }
    }
}
