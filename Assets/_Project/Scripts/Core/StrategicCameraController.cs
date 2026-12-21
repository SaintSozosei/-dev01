using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Fixed strategic diorama camera (GDD §2.3): orthographic, 60° pitch, framing all 6 sectors of scene1.glb.
    /// Mouse wheel zooms, right/middle-drag pans (clamped), Q/R orbit slightly and ease back. No follow target.
    /// Runs on unscaled time so it works while the game is paused.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class StrategicCameraController : MonoBehaviour
    {
        public static StrategicCameraController Instance { get; private set; }

        [Header("Framing")]
        [SerializeField] private Vector3 focus = new Vector3(0f, 6f, 0f);
        [SerializeField] private float pitch = 60f;
        [SerializeField] private float baseYaw = 180f;
        [SerializeField] private float distance = 260f;
        [SerializeField] private float defaultSize = 152f;

        [Header("Auto-fit (keeps all 7 hexes between the HUD bars at any aspect ratio)")]
        [SerializeField] private bool autoFit = true;
        [SerializeField] private Vector2 boardHalfExtents = new Vector2(162f, 156f);  // 312x304m 7-hex cluster + seam pad
        [SerializeField] private float boardHeightPad = 14f;
        [SerializeField] private float hudTopPx = 56f, hudBottomPx = 70f, hudMarginPx = 22f;
        [SerializeField] private float referenceHeightPx = 1080f;

        [Header("Sky & fog (follows the Day/Eclipse cycle)")]
        [SerializeField] private Color skyDay = new Color(0.22f, 0.42f, 0.47f);       // crisp coastal teal-slate
        [SerializeField] private Color skyEclipse = new Color(0.055f, 0.088f, 0.165f); // legible slate-navy (never pure black)
        [SerializeField] private bool controlFog = true;
        [SerializeField] private float fogStartBeyondFocus = 75f;
        [SerializeField] private float fogEndBeyondFocus = 560f;

        [Header("Limits")]
        [SerializeField] private Vector2 sizeRange = new Vector2(75f, 195f);
        [SerializeField] private float panLimit = 68f;
        [SerializeField] private float orbitLimit = 25f;
        [SerializeField] private float orbitSpeed = 42f;

        private Camera _cam;
        private float _size;
        private float _targetSize;
        private Vector3 _pan;
        private float _orbit;
        private float _orbitIdle;
        private Vector2 _lastMouse;
        private bool _dragging;

        private float _fitSize;
        private float _lastAspect;
        private float _eHoldTime;
        private float _shakeMag;
        private float _shakeTime;
        private float _shakeDur;

        public Camera Cam => _cam;
        public float FitSize => _fitSize;
        /// <summary>0 when zoomed in close, 1 when zoomed fully out.</summary>
        public float ZoomNormalized => Mathf.InverseLerp(sizeRange.x, sizeRange.y, _size);

        public void AddShake(float magnitude, float duration = 0.25f)
        {
            if (!UmbraReach.Core.GameSession.ScreenShakeEnabled) return;
            _shakeMag = Mathf.Max(_shakeMag, magnitude);
            _shakeDur = Mathf.Max(_shakeDur, duration);
            _shakeTime = Mathf.Max(_shakeTime, duration);
        }

        public void Configure(Vector3 boardFocus, float yaw, float size)
        {
            focus = boardFocus;
            baseYaw = yaw;
            defaultSize = size;
        }

        private void Awake()
        {
            Instance = this;
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.nearClipPlane = 1f;
            _cam.farClipPlane = 1200f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = skyDay;
            var urp = _cam.GetUniversalAdditionalCameraData();
            if (urp != null) urp.renderPostProcessing = true;
            RecomputeFit(true);
            _size = _targetSize;
            Apply();
        }

        /// <summary>Ortho size that shows the whole board inside the area between the top and bottom HUD bars.</summary>
        private void RecomputeFit(bool resetZoom)
        {
            float aspect = _cam != null ? _cam.aspect : 16f / 9f;
            _lastAspect = aspect;
            if (!autoFit) { _fitSize = defaultSize; if (resetZoom) _targetSize = defaultSize; return; }
            float safeFrac = Mathf.Clamp01((referenceHeightPx - hudTopPx - hudBottomPx - 2f * hudMarginPx) / referenceHeightPx);
            float vertical = boardHalfExtents.y * Mathf.Sin(pitch * Mathf.Deg2Rad) + boardHeightPad * Mathf.Cos(pitch * Mathf.Deg2Rad);
            float needV = vertical / Mathf.Max(0.3f, safeFrac);
            float needH = (boardHalfExtents.x + 8f) / Mathf.Max(0.2f, aspect);
            _fitSize = Mathf.Max(needV, needH);
            sizeRange = new Vector2(_fitSize * 0.55f, _fitSize * 1.12f);
            if (resetZoom) _targetSize = _fitSize;
            else _targetSize = Mathf.Clamp(_targetSize, sizeRange.x, sizeRange.y);
        }

        private void UpdateSky()
        {
            float t = 0f;
            var om = OutbreakManager.Instance;
            if (om != null && om.Cycle != null) t = om.Cycle.EclipseWeight;
            Color sky = Color.Lerp(skyDay, skyEclipse, t);
            _cam.backgroundColor = sky;
            if (!controlFog) return;
            // Runs after CycleManager.Update: keep the board clear and fade only the far ocean into the sky colour.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = distance + fogStartBeyondFocus;
            RenderSettings.fogEndDistance = distance + fogEndBeyondFocus;
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            var mouse = Mouse.current;
            var kb = Keyboard.current;

            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                bool overUI = PlagueUIBlocker.IsPointerOverUI(mp);

                float scroll = mouse.scroll.ReadValue().y;
                if (!overUI && Mathf.Abs(scroll) > 0.01f)
                    _targetSize = Mathf.Clamp(_targetSize - Mathf.Sign(scroll) * 9f, sizeRange.x, sizeRange.y);

                bool dragHeld = mouse.rightButton.isPressed || mouse.middleButton.isPressed;
                if (dragHeld && !_dragging && !overUI) { _dragging = true; _lastMouse = mp; }
                if (!dragHeld) _dragging = false;

                if (_dragging)
                {
                    Vector2 delta = mp - _lastMouse;
                    _lastMouse = mp;
                    bool orbitDrag = kb != null && kb.altKey.isPressed;
                    if (orbitDrag)
                    {
                        _orbit = Mathf.Clamp(_orbit + delta.x * 0.15f, -orbitLimit, orbitLimit);
                        _orbitIdle = 0f;
                    }
                    else
                    {
                        // World units per pixel at the current ortho size.
                        float unitsPerPixel = (_size * 2f) / Mathf.Max(1f, Screen.height);
                        Quaternion yawRot = Quaternion.Euler(0f, baseYaw + _orbit, 0f);
                        Vector3 right = yawRot * Vector3.right;
                        Vector3 fwd = yawRot * Vector3.forward;
                        _pan -= (right * delta.x + fwd * delta.y / Mathf.Sin(pitch * Mathf.Deg2Rad)) * unitsPerPixel;
                        _pan = Vector3.ClampMagnitude(new Vector3(_pan.x, 0f, _pan.z), panLimit);
                    }
                }
            }

            if (kb != null)
            {
                if (kb.eKey.isPressed) _eHoldTime += dt; else _eHoldTime = 0f;
                float o = 0f;
                if (kb.qKey.isPressed) o -= 1f;
                if (_eHoldTime > 0.18f) o += 1f;
                if (Mathf.Abs(o) > 0f)
                {
                    _orbit = Mathf.Clamp(_orbit + o * orbitSpeed * dt, -orbitLimit, orbitLimit);
                    _orbitIdle = 0f;
                }
                if (kb.homeKey.wasPressedThisFrame) { _pan = Vector3.zero; _targetSize = _fitSize; _orbit = 0f; }
            }

            // Ease orbit back to the default angle after 2 s without input.
            _orbitIdle += dt;
            if (_orbitIdle > 2f) _orbit = Mathf.MoveTowards(_orbit, 0f, orbitSpeed * 0.5f * dt);

            if (Mathf.Abs(_cam.aspect - _lastAspect) > 0.001f) RecomputeFit(false);
            _size = Mathf.Lerp(_size, _targetSize, 1f - Mathf.Exp(-10f * dt));
            Apply();
            UpdateSky();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Apply()
        {
            if (_cam == null) return;
            _cam.orthographicSize = _size;
            Quaternion rot = Quaternion.Euler(pitch, baseYaw + _orbit, 0f);
            transform.rotation = rot;
            // The bottom bar is taller than the top bar: lift the view so the board sits in the middle of the safe area.
            float pxShift = (hudBottomPx - hudTopPx) * 0.5f;
            float worldShift = pxShift / referenceHeightPx * 2f * _size;
            Vector3 shakeOffset = Vector3.zero;
            if (_shakeTime > 0f)
            {
                _shakeTime = Mathf.Max(0f, _shakeTime - Time.unscaledDeltaTime);
                float k = _shakeDur > 0.001f ? (_shakeTime / _shakeDur) : 0f;
                float s = _shakeMag * k * k;
                shakeOffset = (rot * Vector3.right) * Random.Range(-s, s) + (rot * Vector3.up) * Random.Range(-s, s);
                if (_shakeTime <= 0f) _shakeMag = 0f;
            }
            transform.position = focus + _pan + shakeOffset + rot * Vector3.back * distance - (rot * Vector3.up) * worldShift;
        }
    }
}
