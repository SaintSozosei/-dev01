using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Player;
using UmbraReach.Resources;
using UmbraReach.Shop;

namespace UmbraReach.Interactables
{
    public enum CollectibleType
    {
        EnergyCrystal,
        OxygenCanister,
        CyanKeycard
    }

    /// <summary>
    /// Collectible pickups (GDD §4.3A): Energy Crystals (+1 Shard, 45s respawn),
    /// O2 Canisters (+15 O2, one-time), and Cyan Keycard (opens Dock Gate).
    /// Respects Cargo Magnet upgrade radius (1.5 -> 3.5).
    /// </summary>
    public class Collectible : MonoBehaviour
    {
        [SerializeField] private CollectibleType collectibleType = CollectibleType.EnergyCrystal;
        [SerializeField] private float respawnDuration = 45f;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private float basePickupRadius = 2.4f;

        private bool _isAvailable = true;
        private float _respawnTimer;
        private Vector3 _fullScale;
        private Vector3 _baseLocalPos;
        private UpgradeManager _upgrades;

        private void Awake()
        {
            if (visualRoot == null) visualRoot = transform;
            _fullScale = visualRoot.localScale;
            _baseLocalPos = visualRoot.localPosition;
        }

        private void Start()
        {
            _upgrades = FindAnyObjectByType<UpgradeManager>();
        }

        public void Configure(CollectibleType type, Transform visual = null, float respawnSec = 45f)
        {
            collectibleType = type;
            if (visual != null)
            {
                visualRoot = visual;
                _fullScale = visualRoot.localScale;
                _baseLocalPos = visualRoot.localPosition;
            }
            respawnDuration = respawnSec;
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            if (!_isAvailable)
            {
                if (collectibleType == CollectibleType.EnergyCrystal)
                {
                    _respawnTimer -= Time.deltaTime;
                    if (_respawnTimer <= 0f)
                    {
                        _isAvailable = true;
                        if (visualRoot != null) visualRoot.localScale = _fullScale;
                    }
                }
                return;
            }

            if (visualRoot != null)
            {
                visualRoot.Rotate(Vector3.up, 45f * Time.deltaTime, Space.Self);
                visualRoot.localPosition = _baseLocalPos + new Vector3(0f, Mathf.Sin(Time.time * 2.5f + transform.position.x) * 0.18f, 0f);
            }

            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle == null) return;

            float radius = collectibleType == CollectibleType.EnergyCrystal && _upgrades != null
                ? Mathf.Max(basePickupRadius, _upgrades.PickupRadius)
                : basePickupRadius;

            Vector3 a = shuttle.transform.position;
            Vector3 b = transform.position;
            float distSq = (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
            if (distSq <= radius * radius)
            {
                TryCollect(shuttle);
            }
        }

        private void TryCollect(ShuttleController shuttle)
        {
            switch (collectibleType)
            {
                case CollectibleType.EnergyCrystal:
                    if (ResourceManager.Instance == null || !ResourceManager.Instance.TryAddShard(1))
                        return;
                    ProceduralAudioManager.Instance?.PlayPickupChime();
                    _isAvailable = false;
                    _respawnTimer = respawnDuration;
                    if (visualRoot != null) visualRoot.localScale = _fullScale * 0.25f;
                    break;

                case CollectibleType.OxygenCanister:
                    ResourceManager.Instance?.AddOxygen(15f);
                    ProceduralAudioManager.Instance?.PlayPickupChime();
                    GameManager.Instance?.PostLanternMessage("O2 Canister recovered (+15 Colony Oxygen).");
                    _isAvailable = false;
                    gameObject.SetActive(false);
                    break;

                case CollectibleType.CyanKeycard:
                    shuttle.GrantCyanKeycard();
                    _isAvailable = false;
                    gameObject.SetActive(false);
                    break;
            }
        }
    }
}
