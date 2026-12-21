using System.Collections.Generic;
using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Random bubble spawning (GDD §3.5): one bubble every 7 s (5 s during the eclipse), at most 4 alive,
    /// over a random infected sector at the command plane. Weights: Bio 55 %, Spread 30 %, Disrupt 15 %
    /// (Disrupt only once Purge research has started; Spread only over unconverted sectors).
    /// </summary>
    public class BubbleSpawner : MonoBehaviour
    {
        [SerializeField] private Material bioMaterial;
        [SerializeField] private Material spreadMaterial;
        [SerializeField] private Material disruptMaterial;
        [SerializeField] private float interval = 5.5f;
        [SerializeField] private float eclipseInterval = 4.0f;
        [SerializeField] private int maxAlive = 6;
        [SerializeField] private float lifetime = 11f;
        [SerializeField] private float diameter = 8.5f;
        [SerializeField] private float height = 20f;

        private readonly List<PoppableBubble> _alive = new List<PoppableBubble>();
        private float _timer = 3f;

        [SerializeField] private Material ringMaterial;
        public Material RingMaterial => ringMaterial;

        public void SetMaterials(Material bio, Material spread, Material disrupt, Material ring = null)
        {
            bioMaterial = bio; spreadMaterial = spread; disruptMaterial = disrupt;
            if (ring != null) ringMaterial = ring;
        }

        public void NotifyGone(PoppableBubble b) => _alive.Remove(b);

        private void Update()
        {
            var om = OutbreakManager.Instance;
            if (om == null || !om.IsRunning) return;

            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = om.Cycle != null && om.Cycle.IsEclipse ? eclipseInterval : interval;
            _alive.RemoveAll(b => b == null);
            if (_alive.Count < maxAlive) TrySpawn(om);
        }

        private void TrySpawn(OutbreakManager om)
        {
            var infected = new List<SectorNode>();
            foreach (SectorNode s in om.Sectors) if (s != null && s.IsInfected) infected.Add(s);
            if (infected.Count == 0) return;

            bool eclipse = om.Cycle != null && om.Cycle.IsEclipse;
            bool isVolatile = eclipse && Random.value < 0.45f;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                SectorNode sector = infected[Random.Range(0, infected.Count)];
                float roll = Random.value;
                BubbleType type = roll < 0.55f ? BubbleType.Bio : roll < 0.85f ? BubbleType.Spread : BubbleType.Disrupt;
                if (type == BubbleType.Spread && sector.IsConverted) continue;
                if (type == BubbleType.Disrupt && !om.PurgeActive) continue;
                Spawn(type, sector, isVolatile);
                return;
            }
            // Fallback that is always valid
            Spawn(BubbleType.Bio, infected[Random.Range(0, infected.Count)], isVolatile);
        }

        /// <summary>Spawns a cluster of volatile high-value bubbles over a target hex (used by Colony Events).</summary>
        public void SpawnVolatileBurst(SectorNode target, int count)
        {
            if (target == null) return;
            for (int i = 0; i < count; i++)
            {
                BubbleType type = i == 0 || target.IsConverted ? BubbleType.Bio : BubbleType.Spread;
                Spawn(type, target, true);
            }
        }

        private void Spawn(BubbleType type, SectorNode sector, bool isVolatile = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = isVolatile ? $"VolatileBubble_{type}" : $"Bubble_{type}";
            go.transform.SetParent(transform, false);
            go.transform.position = sector.RandomPoint(height, 0.68f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = type == BubbleType.Bio ? bioMaterial : type == BubbleType.Spread ? spreadMaterial : disruptMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var b = go.AddComponent<PoppableBubble>();
            b.Init(this, type, sector, lifetime, diameter, isVolatile);
            _alive.Add(b);
        }
    }
}
