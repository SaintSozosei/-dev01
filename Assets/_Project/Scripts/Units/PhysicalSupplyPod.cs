using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Physics-reactive Supply/Containment Pod (GDD §4.5). Drifts and bounces on the command plane (Rigidbody,
    /// bouncy PhysicsMaterial, board-edge walls). OnCollisionEnter:
    ///   • rammed by the Command Reticle at ≥ 8 m/s → cracks open: +3 Bio-Points, burst, respawns after 30 s;
    ///   • hit by a Hunter Drone → vents containment gas: the sector it is over loses 2 Bloom.
    /// Vent eruptions shove it away (HazardVent applies the force).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PhysicalSupplyPod : MonoBehaviour
    {
        [SerializeField] private float minDriftSpeed = 5f;
        [SerializeField] private float maxDriftSpeed = 10f;
        [SerializeField] private float crackSpeed = 56f;          // needs a Shift-boosted ram (~78 m/s); slower hits shove the pod
        [SerializeField] private int crackBioPoints = 3;
        [SerializeField] private float droneGasBloom = 2f;
        [SerializeField] private float respawnSeconds = 45f;

        private Rigidbody _rb;
        private Renderer[] _renderers;
        private Collider _col;
        private bool _cracked;
        private float _respawn;
        private float _gasCooldown;
        private Vector3 _spawn;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = false;
            _rb.mass = 1f;
            _rb.linearDamping = 0.4f;
            _rb.angularDamping = 0.5f;
            _rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _renderers = GetComponentsInChildren<Renderer>();
            _col = GetComponent<Collider>();
            _spawn = transform.position;
        }

        private void Start() => Kick();

        private void Kick()
        {
            Vector2 d = Random.insideUnitCircle.normalized;
            _rb.linearVelocity = new Vector3(d.x, 0f, d.y) * Random.Range(minDriftSpeed, maxDriftSpeed);
            _rb.angularVelocity = new Vector3(0f, Random.Range(-1.5f, 1.5f), 0f);
        }

        private void FixedUpdate()
        {
            if (_gasCooldown > 0f) _gasCooldown -= Time.fixedDeltaTime;
            if (_cracked)
            {
                _respawn -= Time.fixedDeltaTime;
                if (_respawn <= 0f) Respawn();
                return;
            }
            // Keep drifting: damping slows pods down, so give a gentle nudge when they nearly stop.
            if (_rb.linearVelocity.magnitude < minDriftSpeed * 0.5f)
                _rb.AddForce(_rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized * 2f : Random.onUnitSphere * 2f, ForceMode.Acceleration);
        }

        private void OnCollisionEnter(Collision c)
        {
            if (_cracked || c.rigidbody == null) return;
            float impact = c.relativeVelocity.magnitude;

            if (c.rigidbody.GetComponent<CommandReticleController>() != null)
            {
                if (impact >= crackSpeed) Crack();
                return;
            }

            if (c.rigidbody.GetComponent<HunterDroneAI>() != null && _gasCooldown <= 0f)
            {
                _gasCooldown = 3f;
                var om = OutbreakManager.Instance;
                SectorNode s = om != null ? om.SectorAt(transform.position) : null;
                if (om != null && s != null && s.IsInfected && !s.IsConverted)
                {
                    om.DamageSector(s, droneGasBloom);
                    PlagueNews.Post($"Drone ruptures a containment pod over {s.sectorName} (−{droneGasBloom:0}% Bloom)", NewsTone.Warning);
                }
            }
        }

        private void Crack()
        {
            _cracked = true;
            _respawn = respawnSeconds;
            OutbreakManager.Instance?.AddBioPoints(crackBioPoints);
            PlagueUtil.Sfx(a => a.PlayPickupChime());
            PlagueNews.Post($"Supply pod cracked open — the Bloom feeds on its cargo (+{crackBioPoints} BP)", NewsTone.Bloom);
            foreach (Renderer r in _renderers) r.enabled = false;
            _col.enabled = false;
            _rb.linearVelocity = Vector3.zero;
        }

        private void Respawn()
        {
            _cracked = false;
            _rb.position = _spawn;
            transform.position = _spawn;
            foreach (Renderer r in _renderers) r.enabled = true;
            _col.enabled = true;
            Kick();
        }
    }
}
