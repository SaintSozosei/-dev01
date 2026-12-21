using UnityEngine;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Relay Console switch on the spire deck (GDD §4.3). Locked until Stage 2; one click (or reticle + Space/E)
    /// spends 8 Bio-Points and starts a charge; when the charge completes the Quarantine Gate starts dropping.
    /// A point light shows the state: red locked, teal ready, amber charging, green done.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class RelayConsoleSwitch : MonoBehaviour, IClickable
    {
        public const int CostBioPoints = 8;

        [SerializeField] private QuarantineGate gate;
        [SerializeField] private Light statusLight;
        [SerializeField] private BeaconRing beacon;        // pulsing ground ring: dim red while locked, bright cyan when it is the Stage 2 target

        public bool IsUnlocked { get; private set; }
        public bool IsCharging { get; private set; }
        public bool IsDone { get; private set; }
        public float ChargeProgress { get; private set; }

        public bool IsClickable => !IsDone;
        public string HoverLabel => IsDone ? "Relay Console · Hex 2 (overridden)"
                                  : !IsUnlocked ? "Relay Console · Hex 2 — locked until 35% outer spread"
                                  : IsCharging ? "Relay Console · Hex 2 — charging"
                                  : $"Relay Console · Hex 2 — activate ({CostBioPoints} BP)";

        private void Start() => UpdateLight();

        public void Unlock()
        {
            IsUnlocked = true;
            UpdateLight();
        }

        public void OnPrimaryAction()
        {
            if (IsDone || IsCharging) return;
            var phase = PhaseQuestManager.Instance;
            if (!IsUnlocked || phase == null || phase.Current != Phase.BreachQuarantine)
            {
                PlagueHUDController.Toast("Relay locked — reach 35% spread across the 6 outer hexes first");
                PlagueUtil.Sfx(a => a.PlayWallThud());
                return;
            }
            var om = OutbreakManager.Instance;
            if (om == null || !om.TrySpendBioPoints(CostBioPoints))
            {
                PlagueHUDController.Toast($"Not enough Bio-Points — the relay override costs {CostBioPoints} BP");
                PlagueUtil.Sfx(a => a.PlayWallThud());
                return;
            }
            IsCharging = true;
            ChargeProgress = 0f;
            PlagueUtil.Sfx(a => a.PlayConsoleCharge());
            PlagueFeedbackFX.SpawnShockwave(transform.position + Vector3.up * 2f, 52f, new Color(1f, 0.78f, 0.25f, 1f), 0.9f);
            PlagueFeedbackFX.SpawnFloatingText(transform.position + Vector3.up * 12f, "RELAY OVERRIDE!", new Color(1f, 0.82f, 0.28f, 1f), 20);
            StrategicCameraController.Instance?.AddShake(1.4f, 0.30f);
            PlagueNews.Post("Relay Console hijacked — quarantine override in progress", NewsTone.Bloom, true);
            UpdateLight();
            InfectionRPGManager.Instance?.TriggerStage2Breach(this);
        }

        /// <summary>Called by the Stage 2 RPG breach encounter to complete override with custom drop speed/bonus.</summary>
        public void CompleteBreachWithDrop(float overrideGateSeconds)
        {
            if (IsDone) return;
            ChargeProgress = 1f;
            IsCharging = false;
            IsDone = true;
            UpdateLight();
            if (gate != null) gate.BeginDrop(overrideGateSeconds);
            else PhaseQuestManager.Instance?.NotifyGateOpened();
        }

        private void LateUpdate()
        {
            if (beacon == null) return;
            var pq = PhaseQuestManager.Instance;
            bool target = IsUnlocked && !IsDone && pq != null && pq.Current == Phase.BreachQuarantine;
            beacon.Visible = !IsDone;
            beacon.SetColor(IsCharging ? new Color(1f, 0.65f, 0.25f, 1f)
                          : target ? new Color(0.27f, 0.88f, 1f, 1f)
                          : new Color(1f, 0.3f, 0.3f, 0.35f));
        }

        private void Update()
        {
            if (!IsCharging) return;
            var evo = EvolutionTreeManager.Instance;
            float seconds = evo != null ? evo.ConsoleSeconds : 4f;
            ChargeProgress += Time.deltaTime / Mathf.Max(0.1f, seconds);
            if (statusLight != null) statusLight.intensity = 3f + 3f * Mathf.Abs(Mathf.Sin(Time.time * 8f));
            if (ChargeProgress < 1f) return;

            ChargeProgress = 1f;
            IsCharging = false;
            IsDone = true;
            UpdateLight();
            if (gate != null) gate.BeginDrop();
            else PhaseQuestManager.Instance?.NotifyGateOpened();
        }

        private void UpdateLight()
        {
            if (statusLight == null) return;
            statusLight.color = IsDone ? new Color(0.25f, 0.88f, 0.55f)
                              : IsCharging ? UmbraPalette.ShuttleRingEclipse
                              : IsUnlocked ? UmbraPalette.GlassAccentDay
                              : UmbraPalette.HostileDay;
            statusLight.intensity = IsUnlocked ? 4f : 2.5f;
        }
    }
}
