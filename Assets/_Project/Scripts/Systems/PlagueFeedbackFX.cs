using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Unified game-feel & feedback ("juice") controller for Umbra Reach:
    ///  • Floating world-space feedback labels ("+3 BP", "+8% BLOOM", "INTERCEPTED!", "SEAL BROKEN!")
    ///    projected crisply into UI Toolkit so SDF typography stays razor-sharp at any zoom.
    ///  • Expanding glowing hexagonal shockwave rings on infection, conversion, console & barrier shatter.
    ///  • Bubble-pop combo tracker (2.5 s gameplay window: x1 -> x2 -> x3, bonus BP, rising chime pitch, HUD badge).
    /// Cleanly resets all transient visuals and combo state on scene load / restart.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PlagueFeedbackFX : MonoBehaviour
    {
        public static PlagueFeedbackFX Instance { get; private set; }

        [SerializeField] private StyleSheet theme;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private Material shockwaveMaterial;
        [SerializeField] private float comboWindowSeconds = 2.5f;

        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _comboBadge;
        private Label _comboLabel;
        private VisualElement _comboBarFill;

        private int _comboCount;
        private float _comboTimer;

        private class FloatingItem
        {
            public Label Label;
            public Vector3 WorldPos;
            public float Age;
            public float Duration;
            public float RiseSpeed;
            public Color BaseColor;
        }

        private class ShockwaveItem
        {
            public GameObject Go;
            public LineRenderer Lr;
            public Vector3 Center;
            public float MaxRadius;
            public Color Color;
            public float Age;
            public float Duration;
        }

        private readonly List<FloatingItem> _floats = new List<FloatingItem>();
        private readonly List<ShockwaveItem> _waves = new List<ShockwaveItem>();

        public int CurrentCombo => _comboCount;

        public void Configure(StyleSheet styleSheet, Camera cam, Material ringMat)
        {
            theme = styleSheet;
            worldCamera = cam;
            shockwaveMaterial = ringMat;
        }

        private void Awake()
        {
            Instance = this;
            _comboCount = 0;
            _comboTimer = 0f;
        }

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            BuildUI();
        }

        private void Start()
        {
            if (_root == null) BuildUI();
            if (worldCamera == null) worldCamera = Camera.main;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearAll();
        }

        public void ClearAll()
        {
            _comboCount = 0;
            _comboTimer = 0f;
            for (int i = 0; i < _floats.Count; i++) _floats[i].Label?.RemoveFromHierarchy();
            _floats.Clear();
            for (int i = 0; i < _waves.Count; i++) if (_waves[i].Go != null) Destroy(_waves[i].Go);
            _waves.Clear();
            if (_comboBadge != null) _comboBadge.style.display = DisplayStyle.None;
        }

        private void BuildUI()
        {
            _root = PlagueUIKit.Root(_doc, theme);
            if (_root == null) return;

            _comboBadge = PlagueUIKit.Box(_root);
            _comboBadge.style.position = Position.Absolute;
            _comboBadge.style.bottom = PlagueHUDController.BottomBarHeight + 52f;
            _comboBadge.style.left = Length.Percent(50);
            _comboBadge.style.translate = new Translate(Length.Percent(-50), 0);
            _comboBadge.style.width = 186;
            _comboBadge.style.alignItems = Align.Center;
            _comboBadge.style.backgroundColor = new Color(0.14f, 0.06f, 0.02f, 0.92f);
            PlagueUIKit.Border(_comboBadge, new Color(1f, 0.72f, 0.25f, 0.85f), 1.5f, 10f);
            PlagueUIKit.Pad(_comboBadge, 5, 12);
            _comboLabel = PlagueUIKit.Text(_comboBadge, "COMBO x2", 15, true, UmbraPalette.AlertYellow);
            var bar = PlagueUIKit.Bar(_comboBadge, new Color(1f, 0.72f, 0.25f, 1f), 4f);
            bar.track.style.width = Length.Percent(100);
            _comboBarFill = bar.fill;
            _comboBadge.style.display = DisplayStyle.None;
        }

        // ---- Public Static Entrypoints -----------------------------------------------------------

        /// <summary>Registers a bubble pop, updates combo multiplier (x1..x3), plays combo-scaled chime, returns bonus BP.</summary>
        public static int RegisterBubblePop(Vector3 worldPos)
        {
            if (Instance == null)
            {
                PlagueUtil.Sfx(a => a.PlayBubblePop(1));
                return 0;
            }
            return Instance.HandleBubblePop(worldPos);
        }

        public static void SpawnFloatingText(Vector3 worldPos, string text, Color color, int fontSize = 18)
        {
            if (Instance == null) return;
            Instance.AddFloatingText(worldPos, text, color, fontSize);
        }

        public static void SpawnShockwave(Vector3 center, float maxRadius, Color color, float duration = 0.85f)
        {
            if (Instance == null) return;
            Instance.AddShockwave(center, maxRadius, color, duration);
        }

        private int HandleBubblePop(Vector3 worldPos)
        {
            if (_comboTimer > 0f) _comboCount = Mathf.Min(3, _comboCount + 1);
            else _comboCount = 1;
            _comboTimer = comboWindowSeconds;

            PlagueUtil.Sfx(a => a.PlayBubblePop(_comboCount));

            int bonusBp = _comboCount >= 3 ? 2 : (_comboCount == 2 ? 1 : 0);
            if (_comboCount >= 2)
            {
                Color c = _comboCount >= 3 ? new Color(1f, 0.85f, 0.25f) : new Color(1f, 0.65f, 0.28f);
                AddFloatingText(worldPos + Vector3.up * 6f, $"x{_comboCount} COMBO! +{bonusBp} BP", c, _comboCount >= 3 ? 20 : 17);
            }
            return bonusBp;
        }

        private void AddFloatingText(Vector3 worldPos, string text, Color color, int fontSize)
        {
            if (_root == null) return;
            var lbl = PlagueUIKit.Text(_root, text, fontSize, true, color);
            lbl.style.position = Position.Absolute;
            lbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            lbl.style.unityTextOutlineWidth = 1.4f;
            lbl.style.unityTextOutlineColor = new Color(0.02f, 0.04f, 0.07f, 0.92f);
            lbl.style.overflow = Overflow.Visible;
            lbl.style.width = 240;

            _floats.Add(new FloatingItem
            {
                Label = lbl,
                WorldPos = worldPos,
                Age = 0f,
                Duration = 1.25f,
                RiseSpeed = 12f,
                BaseColor = color,
            });
            UpdateFloatPosition(_floats[_floats.Count - 1]);
        }

        private void AddShockwave(Vector3 center, float maxRadius, Color color, float duration)
        {
            var go = new GameObject("HexShockwave");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.loop = true;
            lr.useWorldSpace = true;
            lr.positionCount = 6;
            lr.numCornerVertices = 2;
            lr.alignment = LineAlignment.View;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            if (shockwaveMaterial != null) lr.sharedMaterial = shockwaveMaterial;

            var item = new ShockwaveItem
            {
                Go = go,
                Lr = lr,
                Center = center,
                MaxRadius = maxRadius,
                Color = color,
                Age = 0f,
                Duration = Mathf.Max(0.25f, duration),
            };
            UpdateShockwave(item, 0f);
            _waves.Add(item);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float udt = Time.unscaledDeltaTime;

            // Combo timer uses gameplay dt so Pause / Tutorial freezes decay cleanly
            if (_comboTimer > 0f)
            {
                _comboTimer -= dt;
                if (_comboTimer <= 0f)
                {
                    _comboTimer = 0f;
                    _comboCount = 0;
                }
            }

            if (_comboBadge != null)
            {
                bool showCombo = _comboCount >= 2 && !TutorialController.IsOpen;
                _comboBadge.style.display = showCombo ? DisplayStyle.Flex : DisplayStyle.None;
                if (showCombo)
                {
                    _comboLabel.text = _comboCount >= 3 ? "COMBO x3  (+2 BP)" : "COMBO x2  (+1 BP)";
                    _comboLabel.style.color = _comboCount >= 3 ? new Color(1f, 0.88f, 0.28f) : UmbraPalette.ShuttleRingEclipse;
                    _comboBarFill.style.width = Length.Percent(Mathf.Clamp01(_comboTimer / comboWindowSeconds) * 100f);
                }
            }

            // Floating world-space feedback text
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                FloatingItem f = _floats[i];
                f.Age += udt;
                if (f.Age >= f.Duration)
                {
                    f.Label?.RemoveFromHierarchy();
                    _floats.RemoveAt(i);
                    continue;
                }
                UpdateFloatPosition(f);
            }

            // Expanding hex shockwaves
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                ShockwaveItem w = _waves[i];
                w.Age += udt;
                float t = Mathf.Clamp01(w.Age / w.Duration);
                if (t >= 1f)
                {
                    if (w.Go != null) Destroy(w.Go);
                    _waves.RemoveAt(i);
                    continue;
                }
                UpdateShockwave(w, t);
            }
        }

        private void UpdateFloatPosition(FloatingItem f)
        {
            if (worldCamera == null) worldCamera = Camera.main;
            if (worldCamera == null || _root == null || _root.panel == null) return;

            float t = Mathf.Clamp01(f.Age / f.Duration);
            Vector3 wp = f.WorldPos + Vector3.up * (f.RiseSpeed * f.Age);
            Vector3 sp = worldCamera.WorldToScreenPoint(wp);
            Vector2 p = PlagueUIKit.ScreenToPanel(_root, sp);

            f.Label.style.left = p.x - 120f;
            f.Label.style.top = p.y - 16f - t * 34f;
            float alpha = t < 0.15f ? t / 0.15f : 1f - Mathf.SmoothStep(0.45f, 1f, t);
            f.Label.style.opacity = Mathf.Clamp01(alpha);
            float scale = t < 0.14f ? Mathf.Lerp(0.75f, 1.12f, t / 0.14f) : Mathf.Lerp(1.12f, 0.96f, (t - 0.14f) / 0.86f);
            f.Label.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        private static void UpdateShockwave(ShockwaveItem w, float t)
        {
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            float r = Mathf.Lerp(w.MaxRadius * 0.22f, w.MaxRadius * 1.12f, ease);
            float alpha = (1f - t) * (1f - t) * 0.95f;
            Color c = new Color(w.Color.r, w.Color.g, w.Color.b, alpha);
            w.Lr.startColor = c;
            w.Lr.endColor = c;
            w.Lr.widthMultiplier = Mathf.Lerp(4.2f, 0.8f, ease);
            for (int i = 0; i < 6; i++)
            {
                float rad = (30f + i * 60f) * Mathf.Deg2Rad;
                w.Lr.SetPosition(i, new Vector3(w.Center.x + r * Mathf.Cos(rad), w.Center.y, w.Center.z + r * Mathf.Sin(rad)));
            }
        }
    }
}
