using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Player;
using UmbraReach.Resources;

namespace UmbraReach.Interactables
{
    public enum VentState
    {
        Off,
        Telegraph,
        Active
    }

    /// <summary>
    /// Timed yellow/black toxic hazard vent (GDD §3.6 & §4.3B).
    /// Cycles Off -> 1s Telegraph -> Active plume (-4 O2/s), scaling durations with difficulty.
    /// </summary>
    public class HazardVent : MonoBehaviour
    {
        [Header("Timing")]
        [SerializeField] private float offDuration = 4f;
        [SerializeField] private float telegraphDuration = 1f;
        [SerializeField] private float activeDuration = 3f;
        [SerializeField] private float phaseOffset = 0f;

        [Header("Damage & Visuals")]
        [SerializeField] private float o2DrainPerSecond = 4f;
        [SerializeField] private float hazardRadius = 2.6f;
        [SerializeField] private GameObject plumeVisual;
        [SerializeField] private Renderer warningRingRenderer;
        [SerializeField] private Light ventLight;

        public VentState State { get; private set; } = VentState.Off;

        private float _timer;
        private bool _difficultyApplied;
        private Material _ringMat;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GltfEmissiveId = Shader.PropertyToID("emissiveFactor");

        private void Start()
        {
            _timer = phaseOffset;
            if (warningRingRenderer != null)
                _ringMat = warningRingRenderer.material;

            if (GameManager.Instance != null && GameManager.Instance.ActiveDifficulty != null)
                ApplyDifficulty(GameManager.Instance.ActiveDifficulty);
        }

        public void Configure(float initialPhaseOffset, GameObject plume, Renderer ring, Light lightComp)
        {
            phaseOffset = initialPhaseOffset;
            plumeVisual = plume;
            warningRingRenderer = ring;
            ventLight = lightComp;
        }

        public void ApplyDifficulty(DifficultyProfile profile)
        {
            if (profile == null || _difficultyApplied) return;
            _difficultyApplied = true;
            activeDuration = profile.ventActiveDuration;
            offDuration = profile.ventOffDuration;
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            float cycle = Mathf.Max(0.5f, offDuration + telegraphDuration + activeDuration);
            _timer = (_timer + Time.deltaTime) % cycle;

            VentState next;
            if (_timer < offDuration) next = VentState.Off;
            else if (_timer < offDuration + telegraphDuration) next = VentState.Telegraph;
            else next = VentState.Active;

            if (next != State)
            {
                State = next;
                if (State == VentState.Active)
                    ProceduralAudioManager.Instance?.PlayVentHiss(transform.position);
            }

            UpdateVisuals();
            if (State == VentState.Active)
                ApplyDamageIfPlayerInside();
        }

        private void UpdateVisuals()
        {
            if (plumeVisual != null)
                plumeVisual.SetActive(State == VentState.Active);

            if (ventLight != null)
            {
                if (State == VentState.Active)
                {
                    ventLight.enabled = true;
                    ventLight.color = UmbraPalette.HazardEclipse;
                    ventLight.intensity = 9f + Mathf.Sin(Time.time * 24f) * 2f;
                }
                else if (State == VentState.Telegraph)
                {
                    ventLight.enabled = true;
                    ventLight.color = UmbraPalette.AlertYellow;
                    ventLight.intensity = 4f * (0.5f + 0.5f * Mathf.Sin(Time.time * 18f));
                }
                else
                {
                    ventLight.enabled = false;
                }
            }

            if (_ringMat != null)
            {
                float mult = State == VentState.Active ? 2.4f
                    : (State == VentState.Telegraph ? (0.8f + 1.2f * Mathf.Abs(Mathf.Sin(Time.time * 12f))) : 0.15f);
                if (_ringMat.HasProperty(GltfEmissiveId))
                    _ringMat.SetColor(GltfEmissiveId, UmbraPalette.HazardDay * mult);
                if (_ringMat.HasProperty(EmissionColorId))
                {
                    _ringMat.EnableKeyword("_EMISSION");
                    _ringMat.SetColor(EmissionColorId, UmbraPalette.HazardDay * mult);
                }
            }
        }

        private void ApplyDamageIfPlayerInside()
        {
            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle == null) return;

            Vector3 a = shuttle.transform.position;
            Vector3 b = transform.position;
            float distSq = (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
            if (distSq <= hazardRadius * hazardRadius)
            {
                ResourceManager.Instance?.DamageOxygen(o2DrainPerSecond * Time.deltaTime, true);
            }
        }
    }
}
