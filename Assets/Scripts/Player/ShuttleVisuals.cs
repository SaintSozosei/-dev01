using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.Player
{
    /// <summary>
    /// Procedural shuttle animation: yaw toward flight direction, ±25° banking roll, ±8° pitch,
    /// subtle hover bob, Day/Eclipse thruster trails, Eclipse 18° amber spotlight, and damage flicker.
    /// </summary>
    public class ShuttleVisuals : MonoBehaviour
    {
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Light eclipseSpotlight;
        [SerializeField] private TrailRenderer leftTrail;
        [SerializeField] private TrailRenderer rightTrail;
        [SerializeField] private ShuttleStats stats;

        private Vector3 _baseLocalPos;
        private Vector3 _prevVelocity;
        private Quaternion _facingRotation = Quaternion.identity;
        private Renderer[] _renderers;
        private float _flickerTimer;
        private CycleManager _cycle;

        private void Awake()
        {
            if (visualRoot == null) visualRoot = transform;
            _baseLocalPos = visualRoot.localPosition;
            _renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        }

        private void Start()
        {
            _cycle = FindAnyObjectByType<CycleManager>();
            if (eclipseSpotlight == null)
                CreateDefaultSpotlight();
        }

        public void Configure(Transform root, Light spot, TrailRenderer left, TrailRenderer right, ShuttleStats shuttleStats)
        {
            visualRoot = root != null ? root : transform;
            _baseLocalPos = visualRoot.localPosition;
            eclipseSpotlight = spot;
            leftTrail = left;
            rightTrail = right;
            stats = shuttleStats;
            _renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        }

        public void TriggerHitFlicker(float duration)
        {
            _flickerTimer = Mathf.Max(_flickerTimer, duration);
        }

        public void UpdateVisuals(Vector3 velocity, bool isBoosting, float dt)
        {
            if (visualRoot == null) return;

            float maxYaw = stats != null ? stats.maxYawRateDegPerSec : 540f;
            float maxRoll = stats != null ? stats.maxRollAngle : 25f;
            float maxPitch = stats != null ? stats.maxPitchAngle : 8f;
            float hoverAmp = stats != null ? stats.hoverAmplitude : 0.15f;
            float hoverFreq = stats != null ? stats.hoverFrequency : 0.8f;

            Vector3 planarVel = new Vector3(velocity.x, 0f, velocity.z);
            float speed = planarVel.magnitude;

            if (speed > 0.25f)
            {
                Quaternion targetFacing = Quaternion.LookRotation(planarVel.normalized, Vector3.up);
                _facingRotation = Quaternion.RotateTowards(_facingRotation, targetFacing, maxYaw * dt);
            }

            Vector3 localVel = Quaternion.Inverse(_facingRotation) * planarVel;
            Vector3 accel = (planarVel - _prevVelocity) / Mathf.Max(0.001f, dt);
            Vector3 localAccel = Quaternion.Inverse(_facingRotation) * accel;
            _prevVelocity = planarVel;

            float targetRoll = Mathf.Clamp(-localVel.x * 3.5f - localAccel.x * 0.6f, -maxRoll, maxRoll);
            float targetPitch = Mathf.Clamp(localVel.z * 0.7f + localAccel.z * 0.15f, -maxPitch, maxPitch);

            Quaternion bankRot = Quaternion.Euler(targetPitch, 0f, targetRoll);
            visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, _facingRotation * bankRot, 1f - Mathf.Exp(-12f * dt));

            float bob = Mathf.Sin(Time.time * hoverFreq * Mathf.PI * 2f) * hoverAmp;
            visualRoot.localPosition = _baseLocalPos + new Vector3(0f, bob, 0f);

            UpdateEclipseEffects(isBoosting);
            UpdateFlicker(dt);
        }

        private void UpdateEclipseEffects(bool isBoosting)
        {
            float eclipseT = _cycle != null ? _cycle.EclipseWeight : 0f;

            if (eclipseSpotlight != null)
            {
                eclipseSpotlight.enabled = eclipseT > 0.08f;
                eclipseSpotlight.intensity = Mathf.Lerp(0f, 18f, eclipseT);
                eclipseSpotlight.color = UmbraPalette.ShuttleRingEclipse;
            }

            float width = isBoosting ? 0.42f : 0.20f;
            Color trailColor = Color.Lerp(UmbraPalette.ShuttleRingDay, UmbraPalette.ShuttleRingEclipse, eclipseT);
            ApplyTrailStyle(leftTrail, width, trailColor);
            ApplyTrailStyle(rightTrail, width, trailColor);
        }

        private static void ApplyTrailStyle(TrailRenderer trail, float width, Color color)
        {
            if (trail == null) return;
            trail.widthMultiplier = Mathf.Lerp(trail.widthMultiplier, width, Time.deltaTime * 10f);
            trail.startColor = color;
            trail.endColor = new Color(color.r, color.g, color.b, 0f);
        }

        private void UpdateFlicker(float dt)
        {
            if (_flickerTimer <= 0f) return;
            _flickerTimer -= dt;
            bool visible = _flickerTimer <= 0f || Mathf.FloorToInt(_flickerTimer * 18f) % 2 == 0;
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                    _renderers[i].enabled = visible;
            }
        }

        private void CreateDefaultSpotlight()
        {
            var go = new GameObject("EclipseSpotlight");
            go.transform.SetParent(visualRoot, false);
            go.transform.localPosition = new Vector3(0f, 0.2f, 1.1f);
            go.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);

            eclipseSpotlight = go.AddComponent<Light>();
            eclipseSpotlight.type = LightType.Spot;
            eclipseSpotlight.spotAngle = 42f;
            eclipseSpotlight.range = 34f;
            eclipseSpotlight.color = UmbraPalette.ShuttleRingEclipse;
            eclipseSpotlight.intensity = 0f;
            eclipseSpotlight.enabled = false;
        }
    }
}
