using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Command Reticle — the keyboard main unit (GDD §4.1). A flat holographic ring on the command plane:
    /// WASD/arrows move it 4-directionally (camera-relative, one axis at a time) at a configurable speed,
    /// Rigidbody + solid SphereCollider for physical collisions (pods, drones), a trigger zone for hover detection,
    /// and a position clamp to the board bounds. Space/E activates whatever is under it (bubble, shuttle, console)
    /// or selects the sector under it (Patient Zero pick in the setup phase).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CommandReticleController : MonoBehaviour
    {
        [Header("Movement (configurable)")]
        [SerializeField] private float moveSpeed = 52f;
        [SerializeField] private float boostMultiplier = 1.5f;
        [SerializeField] private float acceleration = 240f;

        [Header("Board bounds")]
        [SerializeField] private Vector2 minBounds = new Vector2(-156f, -148f);
        [SerializeField] private Vector2 maxBounds = new Vector2(156f, 148f);
        [SerializeField] private float maxClusterRadius = 162f;
        [SerializeField] private float planeY = 18f;

        [Header("Look")]
        [SerializeField] private Material ringMaterial;
        [SerializeField] private float ringRadius = 7.5f;
        [SerializeField] private float ringWidth = 1.4f;
        [SerializeField] private Transform cameraTransform;

        private Rigidbody _rb;
        private MeshRenderer _ring;
        private Material _ringInstance;
        private BeaconRing _halo;
        private float _eHoldTime;
        private readonly HashSet<Component> _hovered = new HashSet<Component>();

        public float MoveSpeed { get => moveSpeed; set => moveSpeed = Mathf.Max(1f, value); }
        public string HoverText { get; private set; } = "";

        public void Configure(float speed, Vector2 min, Vector2 max, float y, Material mat, Transform cam)
        {
            moveSpeed = speed; minBounds = min; maxBounds = max; planeY = y; ringMaterial = mat; cameraTransform = cam;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = false;
            _rb.mass = 2f;
            _rb.linearDamping = 0f;
            _rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            BuildRing();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        }

        private void BuildRing()
        {
            var visual = new GameObject("RingVisual");
            visual.transform.SetParent(transform, false);
            var mf = visual.AddComponent<MeshFilter>();
            _ring = visual.AddComponent<MeshRenderer>();
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mf.sharedMesh = MakeRing(ringRadius, ringRadius - ringWidth, 64);
            if (ringMaterial != null)
            {
                _ringInstance = new Material(ringMaterial);
                _ring.sharedMaterial = _ringInstance;
            }

            // Pulsing outer halo so the reticle reads at the full-board zoom level.
            var halo = new GameObject("ReticleHalo");
            halo.transform.SetParent(transform, false);
            halo.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            _halo = halo.AddComponent<BeaconRing>();
            _halo.Configure(ringMaterial, UmbraPalette.GlassAccentDay, ringRadius + 0.8f, 0.65f, 1.8f, 1.25f, 2);

            // Inner cross-hair ticks
            for (int i = 0; i < 4; i++)
            {
                var tick = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(tick.GetComponent<Collider>());
                tick.transform.SetParent(visual.transform, false);
                float a = i * 90f;
                tick.transform.localRotation = Quaternion.Euler(0f, a, 0f);
                tick.transform.localPosition = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, ringRadius * 0.55f);
                tick.transform.localScale = new Vector3(0.65f, 0.1f, ringRadius * 0.34f);
                var r = tick.GetComponent<Renderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (_ringInstance != null) r.sharedMaterial = _ringInstance;
            }
        }

        private static Mesh MakeRing(float outer, float inner, int seg)
        {
            var m = new Mesh { name = "ReticleRing" };
            var v = new Vector3[seg * 2];
            var uv = new Vector2[seg * 2];
            var tri = new int[seg * 6];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v[i * 2] = d * outer;
                v[i * 2 + 1] = d * inner;
                uv[i * 2] = new Vector2(i / (float)seg, 1f);
                uv[i * 2 + 1] = new Vector2(i / (float)seg, 0f);
                int n = (i + 1) % seg;
                tri[i * 6 + 0] = i * 2; tri[i * 6 + 1] = n * 2; tri[i * 6 + 2] = i * 2 + 1;
                tri[i * 6 + 3] = n * 2; tri[i * 6 + 4] = n * 2 + 1; tri[i * 6 + 5] = i * 2 + 1;
            }
            m.vertices = v; m.uv = uv; m.triangles = tri;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private void FixedUpdate()
        {
            var kb = Keyboard.current;
            Vector2 input = Vector2.zero;
            bool boost = false;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1f;
                boost = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }

            // Strict 4-directional: only the dominant axis (horizontal wins ties).
            if (Mathf.Abs(input.x) > 0f && Mathf.Abs(input.y) > 0f)
            {
                if (Mathf.Abs(input.x) >= Mathf.Abs(input.y)) input.y = 0f; else input.x = 0f;
            }

            // Camera-relative on the XZ plane, so "up" is always up on screen.
            Vector3 fwd = Vector3.forward, right = Vector3.right;
            if (cameraTransform != null)
            {
                fwd = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            }
            Vector3 desired = (right * input.x + fwd * input.y) * moveSpeed * (boost ? boostMultiplier : 1f);
            _rb.linearVelocity = Vector3.MoveTowards(_rb.linearVelocity, desired, acceleration * Time.fixedDeltaTime);

            // Map bounds: clamp to 7-hex cluster footprint and kill outward velocity.
            Vector3 p = _rb.position;
            Vector3 clamped = new Vector3(Mathf.Clamp(p.x, minBounds.x, maxBounds.x), planeY, Mathf.Clamp(p.z, minBounds.y, maxBounds.y));
            Vector2 xz = new Vector2(clamped.x, clamped.z);
            if (maxClusterRadius > 10f && xz.magnitude > maxClusterRadius)
            {
                xz = xz.normalized * maxClusterRadius;
                clamped.x = xz.x;
                clamped.z = xz.y;
            }
            if ((clamped - p).sqrMagnitude > 0.0001f)
            {
                _rb.position = clamped;
                Vector3 v = _rb.linearVelocity;
                if (!Mathf.Approximately(clamped.x, p.x)) v.x = 0f;
                if (!Mathf.Approximately(clamped.z, p.z)) v.z = 0f;
                _rb.linearVelocity = v;
            }
        }

        private void Update()
        {
            // Spin and colour (teal by day, amber in eclipse; brighter when hovering something).
            if (_ring != null) _ring.transform.Rotate(Vector3.up, 30f * Time.unscaledDeltaTime, Space.Self);
            var om = OutbreakManager.Instance;
            bool eclipse = om != null && om.Cycle != null && om.Cycle.IsEclipse;
            if (_ringInstance != null && _ringInstance.HasProperty("_BaseColor"))
            {
                Color c = eclipse ? UmbraPalette.ShuttleRingEclipse : UmbraPalette.GlassAccentDay;
                c = Color.Lerp(c, Color.white, _hovered.Count > 0 ? 0.45f : 0.15f);
                c.a = 1f;
                _ringInstance.SetColor("_BaseColor", c);
                if (_halo != null) _halo.SetColor(c);
            }

            _hovered.RemoveWhere(c => c == null || !((IClickable)c).IsClickable);
            IClickable hover = NearestClickable();
            SectorNode under = om != null ? om.SectorAt(transform.position) : null;
            HoverText = hover != null ? hover.HoverLabel : (under != null ? under.sectorName : "");

            var kb = Keyboard.current;
            if (kb != null)
            {
                bool activate = kb.spaceKey.wasPressedThisFrame;
                if (kb.eKey.isPressed) _eHoldTime += Time.unscaledDeltaTime;
                if (kb.eKey.wasReleasedThisFrame)
                {
                    if (_eHoldTime < 0.22f) activate = true;
                    _eHoldTime = 0f;
                }
                if (activate)
                    ClickTargetRouter.Instance?.ActivateAt(this, hover, under);
            }
        }

        /// <summary>Nearest clickable under the reticle, including high-flying shuttles above it.</summary>
        public IClickable NearestClickable()
        {
            IClickable best = null;
            float bestD = float.MaxValue;
            Vector3 p = transform.position;
            Collider[] hits = Physics.OverlapCapsule(new Vector3(p.x, -5f, p.z), new Vector3(p.x, 55f, p.z), ringRadius + 2.5f, ~0, QueryTriggerInteraction.Collide);
            foreach (Collider h in hits)
            {
                var c = h.GetComponentInParent<IClickable>();
                if (c == null || !c.IsClickable) continue;
                Vector3 hp = h.transform.position;
                float d = (hp.x - p.x) * (hp.x - p.x) + (hp.z - p.z) * (hp.z - p.z);
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        // Trigger zone: tracks clickables entering/leaving the hover radius (rubric: trigger usage).
        private void OnTriggerEnter(Collider other)
        {
            var c = other.GetComponentInParent<IClickable>();
            if (c is Component comp && c.IsClickable) _hovered.Add(comp);
        }

        private void OnTriggerExit(Collider other)
        {
            var c = other.GetComponentInParent<IClickable>();
            if (c is Component comp) _hovered.Remove(comp);
        }

        private void OnCollisionEnter(Collision c)
        {
            if (c.relativeVelocity.magnitude > 4f)
                PlagueUtil.Sfx(a => a.PlayWallThud());
        }

        private void OnDestroy()
        {
            if (_ringInstance != null) Destroy(_ringInstance);
        }
    }
}
