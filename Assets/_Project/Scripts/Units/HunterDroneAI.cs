using UnityEngine;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Purge Hunter Drone with an explicit if/else state machine (GDD §4.4):
    ///   Dormant  → parked until the active-drone count includes it (2 → 3 at Purge 30 % → 4 at 60 %)
    ///   Patrol   → wander inside the cleanest sector; if Purge > 30 % and a target exists → Hunt
    ///   Hunt     → fly to the hottest unconverted sector; on arrival → Suppress
    ///   Suppress → hover with a beam, −1.2 Bloom/s for 6 s → Cooldown
    ///   Cooldown → 4 s, then Hunt (Purge > 30 %) or Patrol
    ///   Stunned  → 3 s after the Command Reticle rams it
    /// Speed scales 6 → 10 m/s with global spread. Non-kinematic Rigidbody on the command plane.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class HunterDroneAI : MonoBehaviour
    {
        public enum DroneState { Dormant, Patrol, Hunt, Suppress, Cooldown, Stunned }

        [SerializeField] private int activationOrder = 0;      // 0,1 active at start; 2 at Purge 30 %; 3 at 60 %
        [SerializeField] private float huntThreshold = 30f;
        [SerializeField] private float suppressRate = 1.2f;
        [SerializeField] private float suppressSeconds = 6f;
        [SerializeField] private float cooldownSeconds = 4f;
        [SerializeField] private float stunSeconds = 3f;
        [SerializeField] private float stunImpactSpeed = 12f;
        [SerializeField] private float planeY = 18f;
        [SerializeField] private LineRenderer beam;

        public DroneState State { get; private set; } = DroneState.Dormant;
        public SectorNode Target { get; private set; }

        private Rigidbody _rb;
        private Vector3 _waypoint;
        private float _timer;
        private Vector3 _home;
        private float _bob;

        public void Configure(int order, float y, LineRenderer beamLine)
        {
            activationOrder = order; planeY = y; beam = beamLine;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = false;
            _rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _home = transform.position;
            _bob = Random.value * 6.28f;
            if (beam != null) beam.enabled = false;
        }

        private void FixedUpdate()
        {
            var om = OutbreakManager.Instance;
            if (om == null || !om.IsRunning) { _rb.linearVelocity = Vector3.zero; return; }

            float dt = Time.fixedDeltaTime;
            float speed = om.DroneSpeed;
            bool shouldBeActive = activationOrder < om.ActiveDroneCount;

            // ---- if/else state machine -----------------------------------------------------------
            if (State == DroneState.Dormant)
            {
                Stop();
                if (shouldBeActive) { State = DroneState.Patrol; PickPatrolPoint(om); }
            }
            else if (State == DroneState.Stunned)
            {
                Stop();
                _timer -= dt;
                if (_timer <= 0f) State = DroneState.Patrol;
            }
            else if (State == DroneState.Patrol)
            {
                if (om.Purge > huntThreshold && om.HottestUnconverted() != null)
                {
                    Target = om.HottestUnconverted();
                    State = DroneState.Hunt;
                }
                else if (MoveTo(_waypoint, speed * 0.6f)) PickPatrolPoint(om);
            }
            else if (State == DroneState.Hunt)
            {
                if (Target == null || Target.IsConverted || !Target.IsInfected)
                {
                    Target = om.HottestUnconverted();
                    if (Target == null) { State = DroneState.Patrol; PickPatrolPoint(om); }
                }
                else if (MoveTo(Target.Center(planeY), speed))
                {
                    State = DroneState.Suppress;
                    _timer = suppressSeconds;
                    PlagueNews.Post($"Hunter Drone suppressing {Target.sectorName}", NewsTone.Warning);
                }
            }
            else if (State == DroneState.Suppress)
            {
                Stop();
                var evo = EvolutionTreeManager.Instance;
                float rate = suppressRate * (evo != null ? evo.SuppressMult : 1f);
                if (Target != null)
                {
                    om.DamageSector(Target, rate * dt);
                    Target.SuppressedTimer = 0.25f;
                }
                _timer -= dt;
                if (_timer <= 0f || Target == null || Target.IsConverted || !Target.IsInfected)
                {
                    State = DroneState.Cooldown;
                    _timer = cooldownSeconds;
                }
            }
            else if (State == DroneState.Cooldown)
            {
                Stop();
                _timer -= dt;
                if (_timer <= 0f)
                {
                    if (om.Purge > huntThreshold) { Target = om.HottestUnconverted(); State = Target != null ? DroneState.Hunt : DroneState.Patrol; }
                    else State = DroneState.Patrol;
                    if (State == DroneState.Patrol) PickPatrolPoint(om);
                }
            }
        }

        private void Update()
        {
            if (beam == null) return;
            bool on = State == DroneState.Suppress;
            beam.enabled = on;
            if (!on) return;
            Vector3 p = transform.position;
            beam.SetPosition(0, p);
            beam.SetPosition(1, new Vector3(p.x, 1f, p.z));
            float k = 0.5f + 0.5f * Mathf.Sin(Time.time * 14f);
            Color c = Color.Lerp(new Color(0.27f, 0.88f, 1f, 0.6f), UmbraPalette.HostileEclipse, k * 0.5f);
            beam.startColor = c;
            beam.endColor = new Color(c.r, c.g, c.b, 0.1f);
        }

        private bool MoveTo(Vector3 target, float speed)
        {
            Vector3 to = target - transform.position;
            to.y = 0f;
            if (to.magnitude < 3.5f) { Stop(); return true; }
            Vector3 v = to.normalized * speed;
            _rb.linearVelocity = Vector3.MoveTowards(_rb.linearVelocity, v, 45f * Time.fixedDeltaTime);
            return false;
        }

        private void Stop()
        {
            _rb.linearVelocity = Vector3.MoveTowards(_rb.linearVelocity, Vector3.zero, 50f * Time.fixedDeltaTime);
        }

        private void PickPatrolPoint(OutbreakManager om)
        {
            SectorNode s = om.CleanestSector();
            _waypoint = s != null ? s.RandomPoint(planeY, 0.7f) : _home;
        }

        private void OnCollisionEnter(Collision c)
        {
            if (c.rigidbody == null) return;
            if (c.rigidbody.GetComponent<CommandReticleController>() != null && c.relativeVelocity.magnitude >= stunImpactSpeed)
            {
                State = DroneState.Stunned;
                _timer = stunSeconds;
                PlagueUtil.Sfx(a => a.PlayEmpHit());
                PlagueNews.Post("Command Reticle rams a Hunter Drone — drone systems rebooting", NewsTone.Good);
            }
        }
    }
}
