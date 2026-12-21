using UnityEngine;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Sleek curved Bezier energy conduit between two adjacent hex sectors:
    ///  • Dormant clean link: ultra-faint slate-cyan architectural guide line.
    ///  • Active / spreading link: lively flowing violet arc with a traveling energy pulse orb.
    ///  • Suppressed clash: pulsing cyan/magenta interference when Purge Drones suppress either end.
    ///  • Sealed Core link: faint crimson-cyan quarantine warning until Stage 2 completes.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class TransmissionLine : MonoBehaviour
    {
        public SectorNode a;
        public SectorNode b;
        [SerializeField] private int segments = 24;
        [SerializeField] private float arch = 14f;
        [SerializeField] private float flowSpeed = 1.25f;

        private LineRenderer _line;
        private Material _mat;
        private Transform _pulseOrb;
        private Renderer _pulseRenderer;
        private MaterialPropertyBlock _pulseMpb;
        private Vector3 _p0, _mid, _p1;
        private float _offset;
        private float _pulseT;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _line = GetComponent<LineRenderer>();
            _line.positionCount = segments + 1;
            _line.useWorldSpace = true;
            _mat = _line.material;
            _pulseMpb = new MaterialPropertyBlock();
            BuildCurve();
            BuildPulseOrb();
        }

        private void BuildCurve()
        {
            if (a == null || b == null) return;
            _p0 = a.BadgeAnchor + Vector3.down * 4.5f;
            _p1 = b.BadgeAnchor + Vector3.down * 4.5f;
            _mid = (_p0 + _p1) * 0.5f + Vector3.up * arch;
            for (int i = 0; i <= segments; i++)
                _line.SetPosition(i, PlagueUtil.Bezier(_p0, _mid, _p1, i / (float)segments));
        }

        private void BuildPulseOrb()
        {
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "ConduitPulse";
            Destroy(orb.GetComponent<Collider>());
            orb.transform.SetParent(transform, false);
            orb.transform.localScale = Vector3.one * 2.6f;
            _pulseRenderer = orb.GetComponent<Renderer>();
            _pulseRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _pulseRenderer.receiveShadows = false;
            if (_line != null && _line.sharedMaterial != null)
                _pulseRenderer.sharedMaterial = _line.sharedMaterial;
            _pulseOrb = orb.transform;
            orb.SetActive(false);
        }

        private void Update()
        {
            if (a == null || b == null) return;
            var om = OutbreakManager.Instance;
            bool aInf = a.IsInfected, bInf = b.IsInfected;
            bool suppressed = a.SuppressedTimer > 0f || b.SuppressedTimer > 0f;
            bool coreSealed = (a.isCore || b.isCore) && PhaseQuestManager.Instance != null &&
                              PhaseQuestManager.Instance.Current != Phase.TotalConvergence &&
                              PhaseQuestManager.Instance.Current != Phase.Won;

            float progress = 0f;
            bool inFlight = om != null && om.IsSeedInFlight(a, b, out progress);

            _line.enabled = true;

            Color c;
            float width;
            bool showOrb = false;
            Color orbCol = Color.white;

            if (!aInf && !bInf && !inFlight)
            {
                // Dormant subtle slate-cyan board geometry link
                c = new Color(0.32f, 0.72f, 0.78f, coreSealed ? 0.10f : 0.15f);
                width = 0.65f;
            }
            else if (coreSealed)
            {
                float k = Mathf.PerlinNoise(Time.unscaledTime * 7f, transform.GetSiblingIndex()) > 0.5f ? 1f : 0.4f;
                c = new Color(0.95f, 0.34f, 0.38f, 0.55f * k);
                width = 1.0f;
            }
            else if (suppressed)
            {
                // Pulsing cyan/violet clash when Purge Drones suppress either end
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 11f);
                c = Color.Lerp(UmbraPalette.BloomEclipse, new Color(0.27f, 0.90f, 1f, 1f), k);
                c.a = 0.92f;
                width = 1.9f;
                showOrb = true;
                orbCol = c;
            }
            else if (aInf && bInf)
            {
                c = UmbraPalette.BloomEclipse; c.a = 0.88f;
                width = 1.65f;
                showOrb = true;
                orbCol = Color.Lerp(UmbraPalette.BloomEclipse, Color.white, 0.35f);
            }
            else
            {
                c = UmbraPalette.BloomDay; c.a = 0.52f;
                width = 1.15f;
                showOrb = true;
                orbCol = UmbraPalette.BloomEclipse;
            }

            if (inFlight)
            {
                c = Color.Lerp(UmbraPalette.BloomEclipse, Color.white, 0.45f); c.a = 1f;
                width = 2.4f;
                showOrb = true;
                orbCol = Color.white;
            }

            _line.startColor = c;
            _line.endColor = c;
            _line.widthMultiplier = width;

            float dir = aInf && !bInf ? 1f : (bInf && !aInf ? -1f : 1f);
            _offset -= dir * flowSpeed * (inFlight ? 3f : 1f) * Time.unscaledDeltaTime;
            if (_mat != null) _mat.mainTextureOffset = new Vector2(_offset, 0f);

            if (_pulseOrb != null)
            {
                _pulseOrb.gameObject.SetActive(showOrb);
                if (showOrb)
                {
                    if (inFlight) _pulseT = aInf && !bInf ? progress : (1f - progress);
                    else _pulseT = Mathf.Repeat(_pulseT + dir * (0.42f * Time.unscaledDeltaTime), 1f);

                    _pulseOrb.position = PlagueUtil.Bezier(_p0, _mid, _p1, _pulseT);
                    float sz = inFlight ? 3.8f : 2.2f;
                    _pulseOrb.localScale = Vector3.one * sz;
                    _pulseRenderer.GetPropertyBlock(_pulseMpb);
                    _pulseMpb.SetColor(BaseColorId, orbCol);
                    _pulseRenderer.SetPropertyBlock(_pulseMpb);
                }
            }
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
