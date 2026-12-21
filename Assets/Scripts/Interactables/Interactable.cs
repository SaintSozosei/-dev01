using UnityEngine;
using UnityEngine.InputSystem;
using UmbraReach.Core;
using UmbraReach.Player;

namespace UmbraReach.Interactables
{
    /// <summary>
    /// Base trigger interactable supporting press or hold [E] interactions and
    /// surfacing prompt text + hold progress (0..1) to HUDController.
    /// </summary>
    public abstract class Interactable : MonoBehaviour
    {
        public static Interactable ActivePromptTarget { get; private set; }

        [Header("Interaction")]
        [SerializeField] protected float holdDuration = 0f;
        [SerializeField] protected float interactionRadius = 4.5f;

        protected bool PlayerInRange { get; private set; }
        public float HoldProgress { get; private set; }
        public float HoldDuration => holdDuration;

        public abstract string GetPromptText();
        public virtual bool CanInteract(out string blockedReason)
        {
            blockedReason = string.Empty;
            return true;
        }

        protected abstract void OnInteractComplete();

        protected virtual void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                if (ActivePromptTarget == this) ActivePromptTarget = null;
                HoldProgress = 0f;
                return;
            }

            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle == null) return;

            Vector3 a = shuttle.transform.position;
            Vector3 b = transform.position;
            float distSq = (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
            bool inRangeNow = distSq <= interactionRadius * interactionRadius;

            if (inRangeNow && !PlayerInRange)
            {
                PlayerInRange = true;
                OnPlayerEnteredRange();
            }
            else if (!inRangeNow && PlayerInRange)
            {
                PlayerInRange = false;
                HoldProgress = 0f;
                if (ActivePromptTarget == this) ActivePromptTarget = null;
                OnPlayerExitedRange();
            }

            if (!PlayerInRange) return;

            if (ActivePromptTarget == null || ActivePromptTarget == this || !ActivePromptTarget.PlayerInRange)
                ActivePromptTarget = this;

            if (ActivePromptTarget != this) return;

            var kb = Keyboard.current;
            if (kb == null) return;

            if (!CanInteract(out string blocked))
            {
                HoldProgress = 0f;
                if (kb.eKey.wasPressedThisFrame && !string.IsNullOrEmpty(blocked))
                    GameManager.Instance?.PostLanternMessage(blocked);
                return;
            }

            if (shuttle.IsInvulnerable && holdDuration > 0f && HoldProgress > 0f)
            {
                // Hit interrupts hold interaction without spending resources (GDD §3.5).
                HoldProgress = 0f;
                return;
            }

            if (holdDuration <= 0.01f)
            {
                if (kb.eKey.wasPressedThisFrame)
                {
                    OnInteractComplete();
                }
            }
            else
            {
                if (kb.eKey.isPressed)
                {
                    HoldProgress = Mathf.Clamp01(HoldProgress + Time.deltaTime / holdDuration);
                    if (HoldProgress >= 1f)
                    {
                        HoldProgress = 0f;
                        OnInteractComplete();
                    }
                }
                else
                {
                    HoldProgress = 0f;
                }
            }
        }

        protected virtual void OnPlayerEnteredRange() { }
        protected virtual void OnPlayerExitedRange() { }

        protected virtual void OnDisable()
        {
            if (ActivePromptTarget == this) ActivePromptTarget = null;
            PlayerInRange = false;
            HoldProgress = 0f;
        }
    }
}
