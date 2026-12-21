using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Player;

namespace UmbraReach.AI
{
    /// <summary>
    /// Eclipse-only seeking anomaly (GDD §3.6 & §4.2).
    /// Seeks the shuttle with AddForce steering, deals -6 O2 on contact with 1.5s recoil,
    /// and dissolves cleanly when entering any LightZone or when Dawn breaks.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class UmbralSwarm : MonoBehaviour
    {
        [SerializeField] private float chaseSpeed = 6.5f;
        [SerializeField] private float steerForce = 22f;
        [SerializeField] private float flightHeight = 16f;
        [SerializeField] private float recoilDuration = 1.5f;

        private Rigidbody _rb;
        private CycleManager _cycle;
        private float _recoilTimer;
        private bool _dissolving;
        private float _dissolveTimer = 1.5f;
        private Vector3 _initialScale;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = 0.6f;
            _rb.useGravity = false;
            _rb.linearDamping = 2.0f;
            _rb.angularDamping = 3f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
            _initialScale = transform.localScale;
        }

        private void Start()
        {
            _cycle = FindAnyObjectByType<CycleManager>();
            if (GameManager.Instance != null && GameManager.Instance.ActiveDifficulty != null)
                chaseSpeed = GameManager.Instance.ActiveDifficulty.swarmChaseSpeed;
        }

        private void FixedUpdate()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                _rb.linearVelocity = Vector3.zero;
                return;
            }

            if (Mathf.Abs(_rb.position.y - flightHeight) > 0.05f)
                _rb.MovePosition(new Vector3(_rb.position.x, flightHeight, _rb.position.z));

            if (!_dissolving)
            {
                bool dawnBreak = _cycle != null && !_cycle.IsEclipse && _cycle.EclipseWeight < 0.35f;
                if (dawnBreak || LightZone.IsPositionLitXZ(_rb.position))
                {
                    _dissolving = true;
                    _dissolveTimer = 1.2f;
                }
            }

            if (_dissolving)
            {
                _rb.linearVelocity *= 0.88f;
                _dissolveTimer -= Time.fixedDeltaTime;
                transform.localScale = _initialScale * Mathf.Clamp01(_dissolveTimer / 1.2f);
                if (_dissolveTimer <= 0f) Destroy(gameObject);
                return;
            }

            if (_recoilTimer > 0f)
            {
                _recoilTimer -= Time.fixedDeltaTime;
                return;
            }

            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle == null) return;

            Vector3 toShuttle = shuttle.transform.position - _rb.position;
            toShuttle.y = 0f;
            if (toShuttle.sqrMagnitude > 0.01f)
            {
                _rb.AddForce(toShuttle.normalized * steerForce, ForceMode.Acceleration);
                if (_rb.linearVelocity.magnitude > chaseSpeed)
                    _rb.linearVelocity = _rb.linearVelocity.normalized * chaseSpeed;
            }

            transform.Rotate(Vector3.up, 180f * Time.fixedDeltaTime, Space.Self);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_dissolving || collision == null || collision.gameObject == null) return;

            ShuttleController shuttle = collision.gameObject.GetComponentInParent<ShuttleController>();
            if (shuttle != null)
            {
                Vector3 away = shuttle.transform.position - transform.position;
                shuttle.ApplySwarmHit(away);
                _rb.AddForce(-away.normalized * 7f, ForceMode.VelocityChange);
                _recoilTimer = recoilDuration;
            }
        }

        public static UmbralSwarm SpawnRuntimeSwarm(Vector3 position, float altitude = 16f)
        {
            var root = new GameObject("UmbralSwarm");
            root.tag = "Enemy";
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer >= 0) root.layer = enemyLayer;
            root.transform.position = new Vector3(position.x, altitude, position.z);

            var col = root.AddComponent<SphereCollider>();
            col.radius = 0.75f;

            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "SwarmCore";
            core.transform.SetParent(root.transform, false);
            core.transform.localScale = Vector3.one * 1.15f;
            Destroy(core.GetComponent<Collider>());

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(lit);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", UmbraPalette.BloomEclipse);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", UmbraPalette.BloomEclipse * 2.5f);
            }
            core.GetComponent<Renderer>().sharedMaterial = mat;

            // Orbiting mote satellites for instant silhouette readability
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f;
                var mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mote.name = $"Mote_{i}";
                mote.transform.SetParent(root.transform, false);
                mote.transform.localPosition = new Vector3(Mathf.Cos(a) * 1.25f, (i % 2 == 0 ? 0.2f : -0.2f), Mathf.Sin(a) * 1.25f);
                mote.transform.localScale = Vector3.one * 0.34f;
                Destroy(mote.GetComponent<Collider>());
                mote.GetComponent<Renderer>().sharedMaterial = mat;
            }

            var lightObj = new GameObject("SwarmGlow");
            lightObj.transform.SetParent(root.transform, false);
            var pt = lightObj.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = UmbraPalette.BloomEclipse;
            pt.range = 8f;
            pt.intensity = 6f;

            var swarm = root.AddComponent<UmbralSwarm>();
            swarm.flightHeight = altitude;
            return swarm;
        }
    }
}
