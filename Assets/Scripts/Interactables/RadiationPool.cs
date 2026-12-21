using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Player;
using UmbraReach.Resources;

namespace UmbraReach.Interactables
{
    /// <summary>
    /// Constant radiation pool draining Energy (-3 E/s) and expanding +30% radius during Eclipse (GDD §3.6 & §4.3B).
    /// </summary>
    public class RadiationPool : MonoBehaviour
    {
        [SerializeField] private float baseRadius = 3.2f;
        [SerializeField] private float eclipseRadiusMultiplier = 1.3f;
        [SerializeField] private float energyDrainPerSecond = 3f;
        [SerializeField] private Transform poolVisual;

        private CycleManager _cycle;
        private Vector3 _baseVisualScale;

        private void Awake()
        {
            if (poolVisual == null) poolVisual = transform;
            _baseVisualScale = poolVisual.localScale;
        }

        private void Start()
        {
            _cycle = FindAnyObjectByType<CycleManager>();
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            float eclipseT = _cycle != null ? _cycle.EclipseWeight : 0f;
            float scaleMult = Mathf.Lerp(1f, eclipseRadiusMultiplier, eclipseT);
            float currentRadius = baseRadius * scaleMult;

            if (poolVisual != null)
                poolVisual.localScale = new Vector3(_baseVisualScale.x * scaleMult, _baseVisualScale.y, _baseVisualScale.z * scaleMult);

            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle == null) return;

            Vector3 a = shuttle.transform.position;
            Vector3 b = transform.position;
            float distSq = (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
            if (distSq <= currentRadius * currentRadius)
            {
                ResourceManager.Instance?.DamageEnergy(energyDrainPerSecond * Time.deltaTime, true);
            }
        }
    }
}
