using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Timed yellow Purge Vent (GDD §4.3): 8 s idle → 2 s telegraph (yellow light pulses) → 3 s eruption.
    /// The whole vent ring removes VentDamage Bloom from its sector per eruption (6, or 2 with Vent Hardening),
    /// split across the vents. While erupting, its trigger plume pushes pods and the reticle outward.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class HazardVent : MonoBehaviour
    {
        private enum VentState { Idle, Telegraph, Erupting }

        [SerializeField] private SectorNode sector;
        [SerializeField] private Transform plume;            // optional subtle visual column
        [SerializeField] private ParticleSystem steamParticles; // rising yellow/amber steam plume
        [SerializeField] private Light warnLight;
        [SerializeField] private int ventsInRing = 7;
        [SerializeField] private float idleSeconds = 12f;
        [SerializeField] private float telegraphSeconds = 2f;
        [SerializeField] private float eruptSeconds = 3f;
        [SerializeField] private float pushForce = 95f;

        private VentState _state = VentState.Idle;
        private float _timer;
        private Collider _trigger;
        private Vector3 _plumeScale = Vector3.one;
        private static float _lastRingNews = -10f;

        public void Configure(SectorNode s, Transform plumeVisual, Light light, int ringCount, ParticleSystem steam = null)
        {
            sector = s; plume = plumeVisual; warnLight = light; ventsInRing = Mathf.Max(1, ringCount); steamParticles = steam;
        }

        private void Awake()
        {
            _trigger = GetComponent<Collider>();
            _trigger.isTrigger = true;
            _trigger.enabled = false;
            if (plume != null) { _plumeScale = plume.localScale; plume.gameObject.SetActive(false); }
            if (steamParticles != null) steamParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _timer = idleSeconds;
            if (warnLight != null) warnLight.intensity = 0f;
        }

        private void Update()
        {
            var om = OutbreakManager.Instance;
            if (om == null || !om.IsRunning || !om.PurgeActive) return;   // the colony arms the vents once Purge research starts
            _timer -= Time.deltaTime;

            if (_state == VentState.Idle)
            {
                if (_timer <= 0f) { _state = VentState.Telegraph; _timer = telegraphSeconds; }
            }
            else if (_state == VentState.Telegraph)
            {
                if (warnLight != null) warnLight.intensity = 4f + 4f * Mathf.Abs(Mathf.Sin(Time.time * 10f));
                if (_timer <= 0f) Erupt(om);
            }
            else if (_state == VentState.Erupting)
            {
                if (plume != null)
                {
                    float k = Mathf.Clamp01(_timer / eruptSeconds);
                    float rise = Mathf.Clamp01((eruptSeconds - _timer) / 0.3f);
                    plume.localScale = new Vector3(_plumeScale.x * (0.8f + 0.2f * k), _plumeScale.y * rise, _plumeScale.z * (0.8f + 0.2f * k));
                }
                if (_timer <= 0f)
                {
                    _state = VentState.Idle;
                    _timer = idleSeconds;
                    _trigger.enabled = false;
                    if (plume != null) plume.gameObject.SetActive(false);
                    if (steamParticles != null) steamParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    if (warnLight != null) warnLight.intensity = 0f;
                }
            }
        }

        private void Erupt(OutbreakManager om)
        {
            _state = VentState.Erupting;
            _timer = eruptSeconds;
            _trigger.enabled = true;
            if (plume != null) plume.gameObject.SetActive(true);
            if (steamParticles != null) steamParticles.Play(true);
            if (warnLight != null) warnLight.intensity = 6f;

            var evo = EvolutionTreeManager.Instance;
            float damage = (evo != null ? evo.VentDamage : 6f) / ventsInRing;
            om.DamageSector(sector, damage);
            if (Time.time - _lastRingNews > 1f) // one headline + sound per ring eruption, not per vent
            {
                _lastRingNews = Time.time;
                PlagueUtil.Sfx(a => a.PlayVentHiss(transform.position));
                StrategicCameraController.Instance?.AddShake(0.65f, 0.22f);
                if (sector != null && sector.IsInfected && !sector.IsConverted)
                    PlagueNews.Post($"Purge Vents erupt in {sector.sectorName} — local Bloom scrubbed", NewsTone.Warning);
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (_state != VentState.Erupting || other.attachedRigidbody == null || other.attachedRigidbody.isKinematic) return;
            Vector3 away = other.attachedRigidbody.position - transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
            other.attachedRigidbody.AddForce(away.normalized * pushForce, ForceMode.Acceleration);
        }
    }
}
