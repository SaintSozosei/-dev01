using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Hexagonal Quarantine Barrier sealing Hex_0_Center (Core Citadel) through Stages 0-2,
    /// with a translucent scanline hexagonal force-field wall, synced with Prop_BarrierGate.01 on Hex_5_SW,
    /// and a Stage 2 directional guide arc toward Hex_2_NE's Relay Console.
    /// </summary>
    public class QuarantineGate : MonoBehaviour
    {
        [Header("Primary Core Barrier (Hex_0_Center)")]
        [SerializeField] private Transform field;
        [SerializeField] private Renderer hexDomeRenderer;
        [SerializeField] private Collider blocker;
        [SerializeField] private Light fieldLight;
        [SerializeField] private GameObject perimeter;
        [SerializeField] private BeaconRing beacon;

        [Header("Synchronized Dock Barrier (Prop_BarrierGate.01 on Hex_5_SW)")]
        [SerializeField] private Transform secondaryField;
        [SerializeField] private Light secondaryLight;
        [SerializeField] private BeaconRing secondaryBeacon;

        [Header("Stage 2 Directional Cue (Hex_0 -> Hex_2 Relay Console)")]
        [SerializeField] private LineRenderer stage2CueArc;

        public bool IsOpen { get; private set; }
        public bool IsDropping { get; private set; }
        public float DropProgress { get; private set; }

        private Vector3 _fieldScale = Vector3.one;
        private Vector3 _secondaryScale = Vector3.one;
        private Vector3 _domeScale = Vector3.one;
        private Material _domeMat;
        private Material _cueMat;
        private float _scanOffset;

        private void Awake()
        {
            if (field != null) _fieldScale = field.localScale;
            if (secondaryField != null) _secondaryScale = secondaryField.localScale;
            if (hexDomeRenderer != null)
            {
                _domeScale = hexDomeRenderer.transform.localScale;
                _domeMat = hexDomeRenderer.material;
            }
            if (stage2CueArc != null)
            {
                _cueMat = stage2CueArc.material;
                stage2CueArc.enabled = false;
            }
        }

        private float _overrideDropSeconds = -1f;

        public void BeginDrop(float overrideSeconds = -1f)
        {
            if (IsOpen || IsDropping) return;
            _overrideDropSeconds = overrideSeconds;
            IsDropping = true;
            DropProgress = 0f;
            PlagueUtil.Sfx(a => a.PlayGateOpen());
            PlagueUtil.Sfx(a => a.PlayLowResourceAlarm());
            StrategicCameraController.Instance?.AddShake(1.6f, 0.45f);
            PlagueNews.Post("Quarantine Barrier Failing — Core Citadel & Hydro Dock Gates Unlocking!", NewsTone.Critical, true);
        }

        private void Update()
        {
            float shimmer = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 5.5f);
            float k = IsDropping ? 1f - DropProgress : 1f;

            if (field != null && !IsOpen)
                field.localScale = new Vector3(_fieldScale.x * shimmer, _fieldScale.y * Mathf.Max(0.02f, k), _fieldScale.z * shimmer);
            if (secondaryField != null && !IsOpen)
                secondaryField.localScale = new Vector3(_secondaryScale.x * shimmer, _secondaryScale.y * Mathf.Max(0.02f, k), _secondaryScale.z * shimmer);

            if (hexDomeRenderer != null && !IsOpen)
            {
                hexDomeRenderer.transform.localScale = new Vector3(_domeScale.x, _domeScale.y * Mathf.Max(0.02f, k), _domeScale.z);
                if (_domeMat != null)
                {
                    _scanOffset = Mathf.Repeat(_scanOffset + Time.unscaledDeltaTime * (IsDropping ? 1.4f : 0.25f), 1f);
                    if (_domeMat.HasProperty("_BaseMap")) _domeMat.SetTextureOffset("_BaseMap", new Vector2(0f, _scanOffset));
                    else _domeMat.mainTextureOffset = new Vector2(0f, _scanOffset);

                    Color domeCol = IsDropping
                        ? Color.Lerp(new Color(1f, 0.58f, 0.22f, 0.32f), new Color(1f, 0.3f, 0.3f, 0.04f), DropProgress)
                        : new Color(0.24f, 0.86f, 1f, 0.20f + 0.06f * Mathf.Sin(Time.unscaledTime * 3.2f));
                    if (_domeMat.HasProperty("_BaseColor")) _domeMat.SetColor("_BaseColor", domeCol);
                }
            }

            // Stage 2 subtle directional cue line from sealed Core toward Hex_2_NE Relay Console
            if (stage2CueArc != null)
            {
                var pq = PhaseQuestManager.Instance;
                bool showCue = !IsOpen && !IsDropping && pq != null && pq.Current == Phase.BreachQuarantine;
                stage2CueArc.enabled = showCue;
                if (showCue)
                {
                    float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4.5f);
                    Color cueCol = Color.Lerp(new Color(1f, 0.78f, 0.25f, 0.85f), new Color(0.27f, 0.92f, 1f, 0.92f), pulse);
                    stage2CueArc.startColor = new Color(cueCol.r, cueCol.g, cueCol.b, 0.35f);
                    stage2CueArc.endColor = cueCol;
                    stage2CueArc.widthMultiplier = 1.6f + 0.5f * pulse;
                    if (_cueMat != null)
                        _cueMat.mainTextureOffset = new Vector2(-Time.unscaledTime * 1.4f, 0f);
                }
            }

            Color ringCol = IsDropping ? new Color(1f, 0.65f, 0.25f, 1f) : new Color(0.27f, 0.88f, 1f, 0.85f);
            if (beacon != null) { beacon.Visible = !IsOpen; beacon.SetColor(ringCol); }
            if (secondaryBeacon != null) { secondaryBeacon.Visible = !IsOpen; secondaryBeacon.SetColor(ringCol); }

            float lightVal = IsOpen ? 0f : (IsDropping ? 7f * (1f - DropProgress) : 3.5f + Mathf.Sin(Time.unscaledTime * 3f));
            if (fieldLight != null) fieldLight.intensity = lightVal;
            if (secondaryLight != null) secondaryLight.intensity = lightVal;

            if (!IsDropping) return;
            var evo = EvolutionTreeManager.Instance;
            float seconds = _overrideDropSeconds > 0f ? _overrideDropSeconds : (evo != null ? evo.GateSeconds : 10f);
            DropProgress += Time.deltaTime / Mathf.Max(0.1f, seconds);
            if (DropProgress < 1f) return;

            DropProgress = 1f;
            IsDropping = false;
            IsOpen = true;
            if (field != null) field.gameObject.SetActive(false);
            if (secondaryField != null) secondaryField.gameObject.SetActive(false);
            if (hexDomeRenderer != null) hexDomeRenderer.gameObject.SetActive(false);
            if (blocker != null) blocker.enabled = false;
            if (perimeter != null) perimeter.SetActive(false);
            if (stage2CueArc != null) stage2CueArc.enabled = false;

            // Major shatter feedback!
            StrategicCameraController.Instance?.AddShake(3.2f, 0.55f);
            PlagueFeedbackFX.SpawnShockwave(Vector3.zero + Vector3.up * 4f, 64f, new Color(0.35f, 0.92f, 1f, 1f), 1.1f);
            PlagueFeedbackFX.SpawnFloatingText(Vector3.zero + Vector3.up * 24f, "SEAL BROKEN!", new Color(0.35f, 0.95f, 1f, 1f), 22);
            PhaseQuestManager.Instance?.NotifyGateOpened();
        }

        private void OnDestroy()
        {
            if (_domeMat != null) Destroy(_domeMat);
            if (_cueMat != null) Destroy(_cueMat);
        }
    }
}
