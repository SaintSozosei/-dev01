using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// One autonomous Purge Shuttle, the colony's "cure plane" (GDD §4.4). Flies a curved Bézier route from the
    /// Purge Hub to the hottest infected sector; on arrival adds +1.5 % Purge and removes 8 Bloom there, then returns.
    /// Clicking it (or reticle + Space/E) mid-flight jams it: it turns back and delivers nothing.
    /// With Signal Hijack it is hijacked instead: +5 Bloom to its target and no Purge.
    /// Kinematic Rigidbody moved with MovePosition; trigger collider for clicks.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PurgePlaneController : MonoBehaviour, IClickable
    {
        private enum Leg { Outbound, Returning }

        [SerializeField] private float speed = 26f;
        [SerializeField] private float apexHeight = 20f;
        [SerializeField] private float purgeOnArrival = 1.5f;
        [SerializeField] private float bloomRemoved = 8f;
        [SerializeField] private float hijackBloom = 8f;

        private Rigidbody _rb;
        private Vector3 _from, _to, _control;
        private float _t;
        private float _length;
        private Leg _leg;
        private bool _jammed;
        private bool _hijacked;
        private bool _armoredConvoy;
        private SectorNode _target;
        private PurgeFleetLauncher _fleet;
        private TrailRenderer _trail;

        public SectorNode Target => _target;
        public bool IsClickable => _leg == Leg.Outbound && !_jammed && !_hijacked;
        public string HoverLabel => IsClickable
            ? (_armoredConvoy ? $"ARMORED CONVOY -> {(_target != null ? _target.sectorName : "?")} — intercept (+6 BP)" : $"Purge Shuttle -> {(_target != null ? _target.sectorName : "?")} — click to jam")
            : "Purge Shuttle (returning)";

        public void Launch(PurgeFleetLauncher fleet, Vector3 hub, SectorNode target, float cruiseY, bool armoredConvoy = false)
        {
            _fleet = fleet;
            _armoredConvoy = armoredConvoy;
            if (_armoredConvoy) speed *= 1.25f;
            _rb = GetComponent<Rigidbody>();
            _rb.isKinematic = true;
            _rb.useGravity = false;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _trail = GetComponentInChildren<TrailRenderer>();
            _target = target;
            _leg = Leg.Outbound;
            SetRoute(new Vector3(hub.x, cruiseY, hub.z), target.Center(cruiseY));
            transform.position = _from;
        }

        private void SetRoute(Vector3 from, Vector3 to)
        {
            _from = from;
            _to = to;
            Vector3 mid = (from + to) * 0.5f;
            // Bend the curve sideways so routes read as arcs from the top-down camera, not straight lines.
            Vector3 side = Vector3.Cross(Vector3.up, (to - from).normalized) * ((to - from).magnitude * 0.25f);
            _control = mid + side + Vector3.up * apexHeight;
            _length = Mathf.Max(1f, ApproxLength());
            _t = 0f;
        }

        private float ApproxLength()
        {
            float len = 0f;
            Vector3 prev = _from;
            for (int i = 1; i <= 12; i++)
            {
                Vector3 p = PlagueUtil.Bezier(_from, _control, _to, i / 12f);
                len += Vector3.Distance(prev, p);
                prev = p;
            }
            return len;
        }

        public void OnPrimaryAction()
        {
            if (!IsClickable) return;
            var evo = EvolutionTreeManager.Instance;
            var om = OutbreakManager.Instance;

            if (_armoredConvoy)
            {
                _jammed = true;
                om?.AddBioPoints(6);
                om?.AddPurge(-6f);
                PlagueFeedbackFX.SpawnFloatingText(transform.position, "CONVOY INTERCEPTED! +6 BP, -6% PURGE", new Color(1f, 0.85f, 0.25f), 20);
                PlagueFeedbackFX.SpawnShockwave(transform.position, 28f, new Color(1f, 0.78f, 0.24f), 0.7f);
                PlagueNews.Post("Armored Purge Convoy intercepted mid-flight (+6 BP, -6% Purge)!", NewsTone.Good, true);
                TurnBack();
            }
            else if (evo != null && evo.HijackEnabled)
            {
                _hijacked = true;
                PlagueFeedbackFX.SpawnFloatingText(transform.position, "SHUTTLE HIJACKED!", new Color(0.75f, 0.45f, 1f), 19);
                PlagueNews.Post("Purge Shuttle HIJACKED — it is now carrying spores to its own colony", NewsTone.Bloom, true);
            }
            else
            {
                _jammed = true;
                PlagueFeedbackFX.SpawnFloatingText(transform.position, "INTERCEPTED!", new Color(0.27f, 0.92f, 1f), 18);
                PlagueNews.Post("Purge Shuttle jammed mid-flight — payload lost, shuttle turning back", NewsTone.Good);
                TurnBack();
            }
            PlagueSession.ShuttlesJammed++;
            StrategicCameraController.Instance?.AddShake(_armoredConvoy ? 2.0f : 1.0f, 0.22f);
            PlagueUtil.Sfx(a => a.PlayShuttleIntercept());
            if (_trail != null) _trail.startColor = _hijacked ? new Color(0.6f, 0.42f, 1f, 1f) : new Color(1f, 0.65f, 0.25f, 1f);
        }

        private void TurnBack()
        {
            Vector3 here = transform.position;
            _leg = Leg.Returning;
            SetRoute(here, _fleet != null ? _fleet.HubAt(here.y) : _from);
        }

        private void FixedUpdate()
        {
            if (_rb == null) return;
            _t += speed * Time.fixedDeltaTime / _length;
            float t = Mathf.Clamp01(_t);
            Vector3 p = PlagueUtil.Bezier(_from, _control, _to, t);
            Vector3 ahead = PlagueUtil.Bezier(_from, _control, _to, Mathf.Min(1f, t + 0.02f));
            Vector3 dir = ahead - p;
            _rb.MovePosition(p);
            if (dir.sqrMagnitude > 0.0001f)
            {
                // Face along the curve and bank into the turn.
                float bank = Vector3.SignedAngle(Vector3.ProjectOnPlane(dir, Vector3.up), Vector3.ProjectOnPlane(_to - p, Vector3.up), Vector3.up);
                _rb.MoveRotation(Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Clamp(-bank, -30f, 30f)));
            }

            if (t < 1f) return;
            if (_leg == Leg.Outbound) Arrive();
            else Finish();
        }

        private void Arrive()
        {
            var om = OutbreakManager.Instance;
            if (om != null && _target != null)
            {
                if (_hijacked) om.BoostSector(_target, hijackBloom);
                else if (!_jammed)
                {
                    om.AddPurge(purgeOnArrival);
                    om.DamageSector(_target, bloomRemoved);
                }
            }
            TurnBack();
        }

        private void Finish()
        {
            _fleet?.NotifyLanded(this);
            Destroy(gameObject);
        }
    }
}
