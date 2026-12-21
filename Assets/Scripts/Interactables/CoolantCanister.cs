using UnityEngine;
using UmbraReach.Core;

namespace UmbraReach.Interactables
{
    /// <summary>
    /// Physics-reactive Coolant Canister (GDD §3.2 & §4.3E): mass 2, drag 1.5, angular drag 2.
    /// Pushed by the KESTREL shuttle onto the Coolant Pressure Plate during Stage 2.
    /// Auto-respawns at its bay if pushed outside playable map bounds.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CoolantCanister : MonoBehaviour
    {
        [SerializeField] private float flightHeight = 16f;
        [SerializeField] private Vector2 minBounds = new Vector2(-58f, -78f);
        [SerializeField] private Vector2 maxBounds = new Vector2(58f, 78f);

        private Rigidbody _rb;
        private Vector3 _spawnPosition;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = 2f;
            _rb.useGravity = false;
            _rb.linearDamping = 1.5f;
            _rb.angularDamping = 2.0f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            _spawnPosition = new Vector3(transform.position.x, flightHeight, transform.position.z);
            transform.position = _spawnPosition;
        }

        private void FixedUpdate()
        {
            Vector3 p = _rb.position;
            if (p.x < minBounds.x || p.x > maxBounds.x || p.z < minBounds.y || p.z > maxBounds.y)
            {
                RespawnAtBay();
            }
        }

        public void RespawnAtBay()
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = _spawnPosition;
            GameManager.Instance?.PostLanternMessage("Coolant Canister drifted out of bounds — replacement deployed to Coolant Bay.");
        }
    }
}
