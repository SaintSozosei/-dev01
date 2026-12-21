using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Player;

namespace UmbraReach.Interactables
{
    /// <summary>
    /// Reusable barrier/blast gate (Dock Gate, Coolant Bay Door, Stabilization Gate).
    /// Animates doors/barrier fields open over 0.8s with eased motion and disables its blocking collider.
    /// Supports automatic Cyan Keycard unlocking on proximity (GDD §4.3C).
    /// </summary>
    public class Gate : MonoBehaviour
    {
        [Header("Behavior")]
        [SerializeField] private string gateName = "Barrier Gate";
        [SerializeField] private bool opensWithCyanKeycard;
        [SerializeField] private float keycardUnlockRadius = 7f;
        [SerializeField] private float openDuration = 0.8f;

        [Header("Scene References")]
        [SerializeField] private Collider blockingCollider;
        [SerializeField] private GameObject barrierFieldVisual;
        [SerializeField] private Transform slidingDoorVisual;
        [SerializeField] private Vector3 openSlideOffset = new Vector3(0f, -6f, 0f);
        [SerializeField] private Light lockLight;

        public bool IsOpen { get; private set; }

        private Vector3 _closedLocalPos;
        private float _openT;
        private bool _warnedLockedRecently;
        private float _warnCooldown;

        private void Awake()
        {
            if (slidingDoorVisual != null)
                _closedLocalPos = slidingDoorVisual.localPosition;
        }

        public void Configure(
            string displayName,
            bool keycardRequired,
            Collider blocker,
            GameObject fieldVisual,
            Transform doorVisual = null,
            Light statusLight = null)
        {
            gateName = displayName;
            opensWithCyanKeycard = keycardRequired;
            blockingCollider = blocker;
            barrierFieldVisual = fieldVisual;
            slidingDoorVisual = doorVisual;
            if (slidingDoorVisual != null) _closedLocalPos = slidingDoorVisual.localPosition;
            lockLight = statusLight;
        }

        private void Update()
        {
            if (_warnCooldown > 0f) _warnCooldown -= Time.deltaTime;

            if (opensWithCyanKeycard && !IsOpen && ShuttleController.Instance != null)
            {
                Vector3 a = ShuttleController.Instance.transform.position;
                Vector3 b = transform.position;
                float distSq = (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
                if (distSq <= keycardUnlockRadius * keycardUnlockRadius)
                {
                    if (ShuttleController.Instance.HasCyanKeycard)
                    {
                        SetOpen(true);
                        GameManager.Instance?.PostLanternMessage($"{gateName} unlocked with Cyan Keycard.");
                    }
                    else if (!_warnedLockedRecently && _warnCooldown <= 0f)
                    {
                        _warnedLockedRecently = true;
                        _warnCooldown = 8f;
                        GameManager.Instance?.PostLanternMessage(
                            $"{gateName} is locked! Find the Cyan Keycard on East Landing Pads.");
                    }
                }
                else
                {
                    _warnedLockedRecently = false;
                }
            }

            float target = IsOpen ? 1f : 0f;
            if (!Mathf.Approximately(_openT, target))
            {
                _openT = Mathf.MoveTowards(_openT, target, Time.deltaTime / Mathf.Max(0.05f, openDuration));
                float eased = Mathf.SmoothStep(0f, 1f, _openT);
                if (slidingDoorVisual != null)
                    slidingDoorVisual.localPosition = Vector3.Lerp(_closedLocalPos, _closedLocalPos + openSlideOffset, eased);
            }

            if (barrierFieldVisual != null)
                barrierFieldVisual.SetActive(!IsOpen);

            if (blockingCollider != null)
                blockingCollider.enabled = !IsOpen;

            if (lockLight != null)
            {
                lockLight.color = IsOpen ? UmbraPalette.SafeGreen : UmbraPalette.HostileDay;
                lockLight.intensity = IsOpen ? 7f : 5f;
            }
        }

        public void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            if (IsOpen)
                ProceduralAudioManager.Instance?.PlayGateOpen();
        }
    }
}
