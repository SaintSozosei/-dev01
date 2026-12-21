using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Flat glowing ring marker: one steady ring plus expanding "sonar" pulses that fade out.
    /// Used under bubbles, on the Relay Console (Stage 2 target) and on the Quarantine Gate.
    /// Runs on unscaled time so markers keep pulsing while the game is paused (tutorial, pause menu).
    /// </summary>
    public class BeaconRing : MonoBehaviour
    {
        [SerializeField] private Material material;            // Mat_PlainGlow (URP Particles/Unlit, vertex colour)
        [SerializeField] private Color color = new Color(0.27f, 0.88f, 1f, 1f);
        [SerializeField] private float radius = 3f;
        [SerializeField] private float pulseScale = 2.2f;      // pulses grow from radius to radius × pulseScale
        [SerializeField] private float width = 0.35f;
        [SerializeField] private float period = 1.6f;
        [SerializeField] private int pulses = 2;
        [SerializeField] private bool visible = true;

        private const int Segments = 56;
        private LineRenderer _steady;
        private LineRenderer[] _pulse;
        private bool _built;

        public bool Visible { get => visible; set { visible = value; Show(value); } }

        public void Configure(Material mat, Color c, float r, float w = 0.35f, float growTo = 2.2f, float speed = 1.6f, int count = 2)
        {
            material = mat; color = c; radius = r; width = w; pulseScale = growTo; period = speed; pulses = count;
            Rebuild();
        }

        public void SetColor(Color c) => color = c;

        private void Awake()
        {
            // Scene-built beacons have their material serialized; runtime ones are built by Configure().
            if (!_built && material != null) Rebuild();
        }

        private void Start()
        {
            if (!_built) Rebuild();
        }

        private void Rebuild()
        {
            foreach (Transform child in transform)
                if (child.name.StartsWith("Ring_")) Destroy(child.gameObject);
            if (material == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (s != null) material = new Material(s);
            }
            _steady = MakeRing("Ring_Steady");
            _pulse = new LineRenderer[Mathf.Max(0, pulses)];
            for (int i = 0; i < _pulse.Length; i++) _pulse[i] = MakeRing("Ring_Pulse" + i);
            _built = true;
            Show(visible);
        }

        private LineRenderer MakeRing(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = Segments;
            lr.alignment = LineAlignment.TransformZ;              // lies flat on the ground
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCornerVertices = 2;
            if (material != null) lr.sharedMaterial = material;
            return lr;
        }

        private void Show(bool on)
        {
            if (_steady != null) _steady.enabled = on;
            if (_pulse != null) foreach (LineRenderer lr in _pulse) if (lr != null) lr.enabled = on;
        }

        private void LateUpdate()
        {
            if (!visible || _steady == null) return;
            float t = Time.unscaledTime;
            float breathe = 0.75f + 0.25f * Mathf.Sin(t * 4f);
            Apply(_steady, radius, width * 1.2f, color.a * breathe);
            for (int i = 0; i < _pulse.Length; i++)
            {
                float k = Mathf.Repeat(t / period + i / (float)_pulse.Length, 1f);
                Apply(_pulse[i], Mathf.Lerp(radius, radius * pulseScale, k), width, color.a * (1f - k) * 0.9f);
            }
        }

        private static readonly Vector3[] Buffer = new Vector3[Segments];

        private void Apply(LineRenderer lr, float r, float w, float alpha)
        {
            // Radius goes into the points (not the transform scale) so the line width stays in metres.
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                Buffer[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            }
            lr.SetPositions(Buffer);
            lr.widthMultiplier = w;
            Color c = new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
            lr.startColor = c; lr.endColor = c;
        }
    }
}
