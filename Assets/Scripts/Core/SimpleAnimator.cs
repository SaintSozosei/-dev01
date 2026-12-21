using UnityEngine;

namespace UmbraReach.Core
{
    /// <summary>
    /// Reusable procedural animation component providing smooth bobbing, continuous rotation,
    /// and optional scale pulsing on crystals, drones, power cells, and colony props.
    /// </summary>
    public class SimpleAnimator : MonoBehaviour
    {
        [Header("Rotation")]
        [SerializeField] private bool enableRotation = true;
        [SerializeField] private Vector3 rotationSpeedDegPerSec = new Vector3(0f, 45f, 0f);

        [Header("Vertical Bob")]
        [SerializeField] private bool enableBob = true;
        [SerializeField] private float bobAmplitude = 0.2f;
        [SerializeField] private float bobFrequency = 0.8f;

        [Header("Scale Pulse")]
        [SerializeField] private bool enablePulse = false;
        [SerializeField] private float pulseAmplitude = 0.08f;
        [SerializeField] private float pulseFrequency = 1.5f;

        private Vector3 _baseLocalPos;
        private Vector3 _baseLocalScale;
        private float _phaseOffset;

        private void Awake()
        {
            _baseLocalPos = transform.localPosition;
            _baseLocalScale = transform.localScale;
            _phaseOffset = (transform.position.x * 0.37f + transform.position.z * 0.23f);
        }

        public void Configure(bool rotate, Vector3 rotSpeed, bool bob, float bobAmp, float bobFreq, bool pulse = false)
        {
            enableRotation = rotate;
            rotationSpeedDegPerSec = rotSpeed;
            enableBob = bob;
            bobAmplitude = bobAmp;
            bobFrequency = bobFreq;
            enablePulse = pulse;
            _baseLocalPos = transform.localPosition;
            _baseLocalScale = transform.localScale;
        }

        private void Update()
        {
            float t = Time.time;

            if (enableRotation)
            {
                transform.Rotate(rotationSpeedDegPerSec * Time.deltaTime, Space.Self);
            }

            if (enableBob)
            {
                float yOffset = Mathf.Sin((t * bobFrequency * Mathf.PI * 2f) + _phaseOffset) * bobAmplitude;
                transform.localPosition = _baseLocalPos + new Vector3(0f, yOffset, 0f);
            }

            if (enablePulse)
            {
                float s = 1f + Mathf.Sin((t * pulseFrequency * Mathf.PI * 2f) + _phaseOffset) * pulseAmplitude;
                transform.localScale = _baseLocalScale * s;
            }
        }
    }
}
