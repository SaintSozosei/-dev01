using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Interactables;

namespace UmbraReach.Quest
{
    /// <summary>
    /// Stage 3 timed Array Switch (East & West). Press E to activate for 25 seconds.
    /// Both switches must be active simultaneously to open the Stabilization Gate (GDD §3.5).
    /// </summary>
    public class ArraySwitch : Interactable
    {
        [SerializeField] private string switchId = "West Array";
        [SerializeField] private float activeDuration = 25f;
        [SerializeField] private Light indicatorLight;

        public string SwitchId => switchId;
        public bool IsActive => _remainingTimer > 0f;
        public float RemainingSeconds => _remainingTimer;
        public float NormalizedRemaining => Mathf.Clamp01(_remainingTimer / Mathf.Max(0.01f, activeDuration));

        private float _remainingTimer;

        private void Awake()
        {
            holdDuration = 0f;
            interactionRadius = 5.0f;
        }

        public void Configure(string id, Light lightComp, float duration = 25f)
        {
            switchId = id;
            indicatorLight = lightComp;
            activeDuration = duration;
        }

        protected override void Update()
        {
            base.Update();

            if (_remainingTimer > 0f && (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing))
            {
                _remainingTimer = Mathf.Max(0f, _remainingTimer - Time.deltaTime);
                if (_remainingTimer <= 0f)
                {
                    GameManager.Instance?.PostLanternMessage($"{switchId} switch timed out and reset.");
                }
            }

            if (indicatorLight != null)
            {
                bool stage3 = QuestManager.Instance != null && QuestManager.Instance.CurrentStage == QuestStage.Stage3_FireGate;
                if (IsActive)
                {
                    indicatorLight.color = UmbraPalette.SafeGreen;
                    indicatorLight.intensity = 9f;
                }
                else if (stage3)
                {
                    indicatorLight.color = UmbraPalette.AlertYellow;
                    indicatorLight.intensity = 5f;
                }
                else
                {
                    indicatorLight.color = UmbraPalette.OfflineGrey;
                    indicatorLight.intensity = 1.5f;
                }
            }
        }

        public override string GetPromptText()
        {
            if (QuestManager.Instance == null || QuestManager.Instance.CurrentStage < QuestStage.Stage3_FireGate)
                return $"{switchId} Switch — OFFLINE (Wake Relay First)";
            if (IsActive)
                return $"{switchId} ACTIVE ({Mathf.CeilToInt(_remainingTimer)}s) — Press [E] to Reset Timer";
            return $"Press [E] Activate {switchId} Switch ({activeDuration:0}s)";
        }

        public override bool CanInteract(out string blockedReason)
        {
            blockedReason = string.Empty;
            if (QuestManager.Instance == null || QuestManager.Instance.CurrentStage < QuestStage.Stage3_FireGate)
            {
                blockedReason = "Array switches are unpowered until the Relay Console is online.";
                return false;
            }
            return true;
        }

        protected override void OnInteractComplete()
        {
            _remainingTimer = activeDuration;
            ProceduralAudioManager.Instance?.PlayPylonPulse();

            if (QuestManager.Instance != null && QuestManager.Instance.AreBothArraySwitchesActive)
            {
                GameManager.Instance?.PostLanternMessage(
                    "Both Array Switches ACTIVE! Stabilization Gate open — fly in and fire the emitter (50 Energy)!");
            }
            else
            {
                GameManager.Instance?.PostLanternMessage(
                    $"{switchId} online for {activeDuration:0}s! Cross the canyon and flip the opposite array switch!");
            }
        }
    }
}
