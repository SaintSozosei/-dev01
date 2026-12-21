using UnityEngine;
using UnityEngine.InputSystem;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Resources;
using UmbraReach.Shop;

namespace UmbraReach.Player
{
    /// <summary>
    /// Player KESTREL shuttle controller using Unity's New Input System (activeInputHandler == 1).
    /// Flies on the Y=16m plane via velocity-driven Rigidbody with WASD/Arrows, Left Shift boost,
    /// knockback/wall collision response, and physics pushing of Coolant Canisters and Debris.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(BoundaryClamp))]
    public class ShuttleController : MonoBehaviour
    {
        public static ShuttleController Instance { get; private set; }

        [Header("Configuration")]
        [SerializeField] private ShuttleStats stats;
        [SerializeField] private ShuttleVisuals visuals;

        public bool HasCyanKeycard { get; private set; }
        public bool IsBoosting { get; private set; }
        public bool IsInvulnerable => _invulnTimer > 0f;
        public float CurrentSpeed { get; private set; }
        public Vector3 MoveInputWorld { get; private set; }

        private Rigidbody _rb;
        private BoundaryClamp _boundary;
        private ResourceManager _resources;
        private UpgradeManager _upgrades;
        private float _invulnTimer;
        private int _lastDominantAxis; // 0 = X, 1 = Z for Strict 4-Way mode

        private void Awake()
        {
            Instance = this;
            _rb = GetComponent<Rigidbody>();
            _boundary = GetComponent<BoundaryClamp>();
            if (visuals == null) visuals = GetComponentInChildren<ShuttleVisuals>();

            ConfigurePhysics();
        }

        private void Start()
        {
            _resources = ResourceManager.Instance != null ? ResourceManager.Instance : FindAnyObjectByType<ResourceManager>();
            _upgrades = FindAnyObjectByType<UpgradeManager>();
            EnsureStats();

            _boundary.Configure(stats);
            Vector3 p = transform.position;
            transform.position = new Vector3(p.x, stats.flightHeight, p.z);

            if (OrthographicCameraRig.Instance != null)
                OrthographicCameraRig.Instance.SetTarget(transform);
        }

        public void Configure(ShuttleStats shuttleStats, ShuttleVisuals shuttleVisuals)
        {
            stats = shuttleStats;
            visuals = shuttleVisuals;
            ConfigurePhysics();
            if (_boundary != null) _boundary.Configure(stats);
        }

        private void ConfigurePhysics()
        {
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            _rb.mass = 1f;
            _rb.useGravity = false;
            _rb.linearDamping = 0f;
            _rb.angularDamping = 4f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
        }

        private void EnsureStats()
        {
            if (stats == null)
                stats = ScriptableObject.CreateInstance<ShuttleStats>();
        }

        private void Update()
        {
            if (_invulnTimer > 0f)
                _invulnTimer -= Time.deltaTime;

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                MoveInputWorld = Vector3.zero;
                IsBoosting = false;
                return;
            }

            ReadInput();

            if (visuals != null)
                visuals.UpdateVisuals(_rb.linearVelocity, IsBoosting, Time.deltaTime);
        }

        private void ReadInput()
        {
            var kb = Keyboard.current;
            if (kb == null)
            {
                MoveInputWorld = Vector3.zero;
                IsBoosting = false;
                return;
            }

            float h = 0f;
            float v = 0f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;

            if (GameSession.StrictFourWayMovement && Mathf.Abs(h) > 0.1f && Mathf.Abs(v) > 0.1f)
            {
                if (kb.aKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame ||
                    kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame)
                    _lastDominantAxis = 0;
                else if (kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame ||
                         kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame)
                    _lastDominantAxis = 1;

                if (_lastDominantAxis == 0) v = 0f;
                else h = 0f;
            }

            Vector3 camForward = Vector3.forward;
            Vector3 camRight = Vector3.right;
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                Vector3 fwd = mainCam.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f) camForward = fwd.normalized;
                Vector3 rgt = mainCam.transform.right;
                rgt.y = 0f;
                if (rgt.sqrMagnitude > 0.001f) camRight = rgt.normalized;
            }

            Vector3 dir = camRight * h + camForward * v;
            if (dir.sqrMagnitude > 1f) dir.Normalize();
            MoveInputWorld = dir;

            bool wantsBoost = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            bool hasEnergy = _resources == null || _resources.Energy > 0.5f;
            IsBoosting = wantsBoost && hasEnergy && dir.sqrMagnitude > 0.01f;

            if (IsBoosting && _resources != null)
            {
                _resources.TrySpendEnergy(stats.boostEnergyPerSecond * Time.deltaTime);
            }
        }

        private void FixedUpdate()
        {
            if (stats == null) EnsureStats();

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                _rb.linearVelocity = Vector3.zero;
                return;
            }

            float upgradeMult = _upgrades != null ? _upgrades.SpeedMultiplier : 1f;
            float boostMult = IsBoosting ? stats.boostMultiplier : 1f;
            CurrentSpeed = stats.baseSpeed * GameSession.PlayerSpeedScale * upgradeMult * boostMult;

            Vector3 targetVel = MoveInputWorld * CurrentSpeed;
            Vector3 currentVel = _rb.linearVelocity;
            currentVel.y = 0f;

            Vector3 nextVel = Vector3.MoveTowards(currentVel, targetVel, stats.acceleration * Time.fixedDeltaTime);
            nextVel.y = 0f;
            _rb.linearVelocity = nextVel;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null || collision.gameObject == null) return;

            if (collision.gameObject.CompareTag("Enemy"))
                return; // Handled directly by WardenDrone / UmbralSwarm for exact damage & recoil

            if (collision.gameObject.CompareTag("Coolant"))
                return; // Smooth pushing of coolant canisters

            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed >= stats.wallThudSpeedThreshold)
            {
                ProceduralAudioManager.Instance?.PlayWallThud();
                OrthographicCameraRig.Instance?.TriggerShake(0.10f, 0.25f);
            }
        }

        public void ApplyDroneHit(Vector3 awayDir, Rigidbody droneRb)
        {
            if (_invulnTimer > 0f) return;

            _invulnTimer = stats.invulnerabilityDuration;
            GameSession.DroneHitsTaken++;

            _resources?.DamageEnergy(stats.droneHitEnergyDamage, true);

            Vector3 push = new Vector3(awayDir.x, 0f, awayDir.z).normalized;
            if (push.sqrMagnitude < 0.01f) push = Vector3.forward;

            _rb.AddForce(push * stats.droneKnockbackImpulse, ForceMode.VelocityChange);
            if (droneRb != null)
                droneRb.AddForce(-push * stats.droneKnockbackImpulse, ForceMode.VelocityChange);

            visuals?.TriggerHitFlicker(stats.invulnerabilityDuration);
            OrthographicCameraRig.Instance?.TriggerShake(0.16f, 0.45f);
            ProceduralAudioManager.Instance?.PlayEmpHit();
        }

        public void ApplySwarmHit(Vector3 awayDir)
        {
            if (_invulnTimer > 0f) return;

            _invulnTimer = stats.invulnerabilityDuration;
            _resources?.DamageOxygen(stats.swarmHitO2Damage, true);

            Vector3 push = new Vector3(awayDir.x, 0f, awayDir.z).normalized;
            _rb.AddForce(push * 4f, ForceMode.VelocityChange);

            visuals?.TriggerHitFlicker(stats.invulnerabilityDuration);
            OrthographicCameraRig.Instance?.TriggerShake(0.16f, 0.40f);
            ProceduralAudioManager.Instance?.PlayEmpHit();
        }

        public void GrantCyanKeycard()
        {
            HasCyanKeycard = true;
            ProceduralAudioManager.Instance?.PlayPickupChime();
            GameManager.Instance?.PostLanternMessage("Cyan Keycard acquired! Dock Gate in Hydro Docks can now be unlocked.");
        }
    }
}
