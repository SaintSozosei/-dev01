using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UmbraReach.Audio;
using UmbraReach.Data;

namespace UmbraReach.Interactables
{
    /// <summary>
    /// Physics pressure plate activated by a Coolant Canister (or Shuttle when allowed).
    /// Sinks visually and illuminates when pressed (GDD §4.3D).
    /// </summary>
    public class PressurePlate : MonoBehaviour
    {
        [SerializeField] private bool requireCoolantCanister = true;
        [SerializeField] private Transform plateMesh;
        [SerializeField] private Light statusLight;
        [SerializeField] private Renderer glowRenderer;

        public UnityEvent onPressed;
        public UnityEvent onReleased;

        public bool IsPressed => _pressingBodies.Count > 0;

        private readonly HashSet<Collider> _pressingBodies = new HashSet<Collider>();
        private Vector3 _restLocalPos;
        private Material _glowMat;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (plateMesh == null) plateMesh = transform;
            _restLocalPos = plateMesh.localPosition;
            if (glowRenderer != null) _glowMat = glowRenderer.material;
        }

        public void Configure(bool canisterOnly, Transform mesh, Light lightComp, Renderer glow)
        {
            requireCoolantCanister = canisterOnly;
            if (mesh != null)
            {
                plateMesh = mesh;
                _restLocalPos = plateMesh.localPosition;
            }
            statusLight = lightComp;
            glowRenderer = glow;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsValidPresser(other)) return;
            bool wasPressed = IsPressed;
            _pressingBodies.Add(other);
            if (!wasPressed && IsPressed)
            {
                ProceduralAudioManager.Instance?.PlayPickupChime();
                onPressed?.Invoke();
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!_pressingBodies.Remove(other)) return;
            if (!IsPressed)
                onReleased?.Invoke();
        }

        private bool IsValidPresser(Collider col)
        {
            if (col == null) return false;
            if (col.GetComponentInParent<CoolantCanister>() != null || col.CompareTag("Coolant"))
                return true;
            if (!requireCoolantCanister && col.CompareTag("Player"))
                return true;
            return false;
        }

        private void Update()
        {
            if (plateMesh != null)
            {
                Vector3 target = _restLocalPos + (IsPressed ? new Vector3(0f, -0.15f, 0f) : Vector3.zero);
                plateMesh.localPosition = Vector3.Lerp(plateMesh.localPosition, target, Time.deltaTime * 10f);
            }

            if (statusLight != null)
            {
                statusLight.color = IsPressed ? UmbraPalette.SafeGreen : UmbraPalette.CrystalDay;
                statusLight.intensity = IsPressed ? 8f : 3f;
            }

            if (_glowMat != null && _glowMat.HasProperty(EmissionColorId))
            {
                _glowMat.EnableKeyword("_EMISSION");
                _glowMat.SetColor(EmissionColorId, (IsPressed ? UmbraPalette.SafeGreen : UmbraPalette.CrystalDay) * (IsPressed ? 2.2f : 0.6f));
            }
        }
    }
}
