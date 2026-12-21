using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.Player
{
    /// <summary>
    /// Secondary safety clamp keeping the shuttle inside the playable canyon rectangle
    /// and emitting edge-proximity warnings (GDD §3.1).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BoundaryClamp : MonoBehaviour
    {
        [SerializeField] private ShuttleStats stats;
        [SerializeField] private Vector2 minBounds = new Vector2(-60f, -80f);
        [SerializeField] private Vector2 maxBounds = new Vector2(60f, 80f);
        [SerializeField] private float warningMargin = 6f;

        private Rigidbody _rb;
        private float _lastWarningTime = -999f;

        public bool IsNearBoundary { get; private set; }
        public float EdgeProximity01 { get; private set; }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            SyncFromStats();
        }

        public void Configure(ShuttleStats shuttleStats)
        {
            stats = shuttleStats;
            SyncFromStats();
        }

        private void SyncFromStats()
        {
            if (stats == null) return;
            minBounds = stats.minBounds;
            maxBounds = stats.maxBounds;
            warningMargin = stats.boundaryWarningMargin;
        }

        private void FixedUpdate()
        {
            if (_rb == null) return;

            Vector3 pos = _rb.position;
            float clampedX = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            float clampedZ = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);
            float targetY = stats != null ? stats.flightHeight : pos.y;

            if (!Mathf.Approximately(clampedX, pos.x) || !Mathf.Approximately(clampedZ, pos.z) || Mathf.Abs(pos.y - targetY) > 0.01f)
            {
                _rb.MovePosition(new Vector3(clampedX, targetY, clampedZ));
                Vector3 v = _rb.linearVelocity;
                if (!Mathf.Approximately(clampedX, pos.x)) v.x = 0f;
                if (!Mathf.Approximately(clampedZ, pos.z)) v.z = 0f;
                v.y = 0f;
                _rb.linearVelocity = v;
            }

            float distToEdge = Mathf.Min(
                Mathf.Min(clampedX - minBounds.x, maxBounds.x - clampedX),
                Mathf.Min(clampedZ - minBounds.y, maxBounds.y - clampedZ));

            IsNearBoundary = distToEdge <= warningMargin;
            EdgeProximity01 = IsNearBoundary ? 1f - Mathf.Clamp01(distToEdge / Mathf.Max(0.01f, warningMargin)) : 0f;

            if (IsNearBoundary && Time.time - _lastWarningTime >= 60f)
            {
                _lastWarningTime = Time.time;
                GameManager.Instance?.PostLanternMessage("SIGNAL LOST — Canyon storm wall ahead. Return to Meridian airspace.");
            }
        }
    }
}
