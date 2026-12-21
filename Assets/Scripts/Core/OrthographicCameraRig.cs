using UnityEngine;
using UnityEngine.Rendering.Universal;
using UmbraReach.Core;

namespace UmbraReach.Core
{
    /// <summary>
    /// 60-degree tilted orthographic camera rig following KESTREL with smooth damping,
    /// map-edge clamping, and toggleable impact screen shake (GDD §2.3).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class OrthographicCameraRig : MonoBehaviour
    {
        public static OrthographicCameraRig Instance { get; private set; }

        [Header("Target & Framing")]
        [SerializeField] private Transform target;
        [SerializeField] private float pitchDegrees = 60f;
        [SerializeField] private float yawDegrees = 0f;
        [SerializeField] private float orthographicSize = 16f;
        [SerializeField] private float distanceAlongBackwardAxis = 48f;
        [SerializeField] private float followSmoothTime = 0.16f;

        [Header("Map Clamp (120 x 160)")]
        [SerializeField] private Vector2 minFocusBounds = new Vector2(-50f, -70f);
        [SerializeField] private Vector2 maxFocusBounds = new Vector2(50f, 70f);

        [Header("Tactical Map Zoom (Tab)")]
        [Tooltip("Ortho size that fits the whole 120 x 160 m board at 60 degrees pitch (half-depth 80 * sin 60 = 69, plus margin).")]
        [SerializeField] private float tacticalOrthographicSize = 74f;
        [SerializeField] private Vector2 tacticalFocusXZ = Vector2.zero;
        [SerializeField] private float tacticalBlendSeconds = 0.45f;

        private Camera _cam;
        private Vector3 _focusPos;
        private Vector3 _focusVel;
        private float _shakeTimer;
        private float _shakeMagnitude;
        private bool _tactical;
        private float _tacticalBlend; // 0 = follow shuttle, 1 = full board

        public Camera CameraComponent => _cam;
        public bool IsTacticalView => _tactical;

        private void Awake()
        {
            Instance = this;
            _cam = GetComponent<Camera>();
            ConfigureCamera();
        }

        public void ConfigureCamera()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.orthographicSize = orthographicSize;
            _cam.nearClipPlane = -40f;
            _cam.farClipPlane = 260f;

            var urpData = _cam.GetUniversalAdditionalCameraData();
            if (urpData != null)
                urpData.renderPostProcessing = true;

            transform.rotation = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
        }

        private void Start()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.OnColonyMapToggled += SetTacticalView;
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.OnColonyMapToggled -= SetTacticalView;
        }

        /// <summary>Smoothly pulls the camera out to show all 6 sectors (driven by the Tab colony map toggle).</summary>
        public void SetTacticalView(bool on) => _tactical = on;

        public void SetYaw(float yaw)
        {
            yawDegrees = yaw;
            ConfigureCamera();
        }

        public void SetTarget(Transform followTarget)
        {
            target = followTarget;
            if (target != null)
            {
                _focusPos = ClampFocus(target.position);
                ApplyTransformImmediate();
            }
        }

        public void TriggerShake(float duration = 0.12f, float magnitude = 0.35f)
        {
            if (!GameSession.ScreenShakeEnabled) return;
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
            _shakeMagnitude = Mathf.Max(_shakeMagnitude, magnitude);
        }

        private void LateUpdate()
        {
            if (target == null) return;

            Vector3 desiredFocus = ClampFocus(target.position);
            _focusPos = Vector3.SmoothDamp(_focusPos, desiredFocus, ref _focusVel, followSmoothTime);

            Vector3 shakeOffset = Vector3.zero;
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.unscaledDeltaTime;
                float decay = Mathf.Clamp01(_shakeTimer / 0.15f);
                shakeOffset = Random.insideUnitSphere * (_shakeMagnitude * decay);
                shakeOffset.y = 0f;
            }

            // Tactical zoom blends on unscaled time so it still works when the game runs slowed or paused.
            float step = tacticalBlendSeconds > 0f ? Time.unscaledDeltaTime / tacticalBlendSeconds : 1f;
            _tacticalBlend = Mathf.MoveTowards(_tacticalBlend, _tactical ? 1f : 0f, step);
            float s = Mathf.SmoothStep(0f, 1f, _tacticalBlend);
            _cam.orthographicSize = Mathf.Lerp(orthographicSize, tacticalOrthographicSize, s);
            Vector3 boardCenter = new Vector3(tacticalFocusXZ.x, _focusPos.y, tacticalFocusXZ.y);
            Vector3 focus = Vector3.Lerp(_focusPos, boardCenter, s);

            Quaternion rot = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
            transform.rotation = rot;
            Vector3 backDir = rot * Vector3.back;
            transform.position = focus + backDir * distanceAlongBackwardAxis + shakeOffset;
        }

        private void ApplyTransformImmediate()
        {
            Quaternion rot = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
            transform.rotation = rot;
            transform.position = _focusPos + (rot * Vector3.back) * distanceAlongBackwardAxis;
        }

        private Vector3 ClampFocus(Vector3 p)
        {
            p.x = Mathf.Clamp(p.x, minFocusBounds.x, maxFocusBounds.x);
            p.z = Mathf.Clamp(p.z, minFocusBounds.y, maxFocusBounds.y);
            return p;
        }
    }
}
