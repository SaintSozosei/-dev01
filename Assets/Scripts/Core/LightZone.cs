using System.Collections.Generic;
using UnityEngine;

namespace UmbraReach.Core
{
    /// <summary>
    /// Registers lit safe areas (Docking Pad floodlights and active Stabilizer Pylon domes).
    /// Umbral Swarms query this list in FixedUpdate and dissolve when inside an active LightZone.
    /// </summary>
    public class LightZone : MonoBehaviour
    {
        private static readonly List<LightZone> ActiveZones = new List<LightZone>();

        [SerializeField] private float radius = 8f;
        [SerializeField] private bool isLit = true;

        public float Radius => radius;
        public bool IsLit
        {
            get => isLit;
            set => isLit = value;
        }

        private void OnEnable()
        {
            if (!ActiveZones.Contains(this))
                ActiveZones.Add(this);
        }

        private void OnDisable()
        {
            ActiveZones.Remove(this);
        }

        public void Configure(float zoneRadius, bool startLit)
        {
            radius = zoneRadius;
            isLit = startLit;
        }

        public static bool IsPositionLitXZ(Vector3 worldPos)
        {
            for (int i = ActiveZones.Count - 1; i >= 0; i--)
            {
                LightZone z = ActiveZones[i];
                if (z == null || !z.isActiveAndEnabled || !z.isLit) continue;
                Vector3 p = z.transform.position;
                float dx = worldPos.x - p.x;
                float dz = worldPos.z - p.z;
                if (dx * dx + dz * dz <= z.radius * z.radius)
                    return true;
            }
            return false;
        }
    }
}
