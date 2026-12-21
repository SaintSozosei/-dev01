using System;
using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Player;
using UmbraReach.Resources;
using Random = UnityEngine.Random;

namespace UmbraReach.Colony
{
    /// <summary>
    /// Plague Inc.-style poppable sector bubbles (GDD §3.11). Every few seconds a glowing bubble appears at flight
    /// height over a random active sector (Bloom above 0 % and not lost). Flying KESTREL through it pops it:
    ///   Orange = Energy bubble: +energyBonus Energy, and that sector's Bloom is held for a short freeze.
    ///   Cyan = Containment bubble: smaller Energy bonus, -containmentReduction Bloom and a longer freeze.
    /// Unpopped bubbles fade after their lifetime. Uses the existing ResourceManager.AddEnergy and
    /// Sector.ApplyContainment, so no other script changes. Added at runtime by PlagueOverlayBootstrap.
    /// </summary>
    public class SectorBubbleSpawner : MonoBehaviour
    {
        public enum BubbleKind { Energy, Containment }

        /// <summary>Raised when the shuttle pops a bubble (sector may be null if it was lost meanwhile).</summary>
        public static event Action<Sector, BubbleKind> OnBubblePopped;

        [Header("Spawning")]
        [SerializeField] private float spawnInterval = 9f;
        [SerializeField] private float eclipseSpawnInterval = 6.5f;
        [SerializeField] private int maxAlive = 3;
        [SerializeField] private float lifetime = 14f;
        [SerializeField, Range(0f, 1f)] private float containmentChance = 0.4f;
        [SerializeField] private Vector2 mapHalfExtents = new Vector2(57f, 77f);

        [Header("Pop Rewards")]
        [SerializeField] private float popRadius = 2.6f;
        [SerializeField] private float energyBonus = 10f;
        [SerializeField] private float energyFreezeSeconds = 3f;
        [SerializeField] private float containmentEnergyBonus = 4f;
        [SerializeField] private float containmentReduction = 4f;
        [SerializeField] private float containmentFreezeSeconds = 8f;

        [Header("Look")]
        [SerializeField] private float bubbleDiameter = 2.2f;

        private class Bubble
        {
            public GameObject Go;
            public Sector Sector;
            public BubbleKind Kind;
            public float Age;
            public float PopTimer = -1f;
            public float Phase;
        }

        private readonly List<Bubble> _alive = new List<Bubble>();
        private readonly List<Sector> _candidates = new List<Sector>();
        private AnomalyManager _anomaly;
        private CycleManager _cycle;
        private Material _energyMat;
        private Material _containmentMat;
        private float _timer;

        public int AliveCount => _alive.Count;

        private void Start()
        {
            _anomaly = AnomalyManager.Instance != null ? AnomalyManager.Instance : FindAnyObjectByType<AnomalyManager>();
            _cycle = FindAnyObjectByType<CycleManager>();
            _energyMat = MakeGlowMaterial(UmbraPalette.ShuttleRingEclipse, 3f);
            _containmentMat = MakeGlowMaterial(UmbraPalette.GlassAccentDay, 3f);
            _timer = spawnInterval * 0.5f;
        }

        private void OnDestroy()
        {
            if (_energyMat != null) Destroy(_energyMat);
            if (_containmentMat != null) Destroy(_containmentMat);
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing) return;
            float dt = Time.deltaTime;

            _timer -= dt;
            if (_timer <= 0f)
            {
                _timer = _cycle != null && _cycle.IsEclipse ? eclipseSpawnInterval : spawnInterval;
                if (_alive.Count < maxAlive) TrySpawn();
            }

            ShuttleController shuttle = ShuttleController.Instance;
            Vector3 sp = shuttle != null ? shuttle.transform.position : new Vector3(9999f, 0f, 9999f);

            for (int i = _alive.Count - 1; i >= 0; i--)
            {
                Bubble b = _alive[i];
                if (b.Go == null) { _alive.RemoveAt(i); continue; }
                Transform t = b.Go.transform;

                if (b.PopTimer >= 0f)
                {
                    // Short pop: swell and vanish.
                    b.PopTimer += dt;
                    float k = b.PopTimer / 0.22f;
                    t.localScale = Vector3.one * bubbleDiameter * (1f + k * 0.8f);
                    if (k >= 1f) { Destroy(b.Go); _alive.RemoveAt(i); }
                    continue;
                }

                b.Age += dt;
                float grow = Mathf.Clamp01(b.Age / 0.4f);
                float fade = Mathf.Clamp01((lifetime - b.Age) / 1.0f);
                float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 5f + b.Phase);
                t.localScale = Vector3.one * bubbleDiameter * grow * fade * pulse;
                t.Rotate(Vector3.up, 60f * dt, Space.World);

                if (b.Age >= lifetime) { Destroy(b.Go); _alive.RemoveAt(i); continue; }

                float dx = sp.x - t.position.x;
                float dz = sp.z - t.position.z;
                if (dx * dx + dz * dz <= popRadius * popRadius)
                    Pop(b);
            }
        }

        private void TrySpawn()
        {
            if (_anomaly == null || _anomaly.Sectors == null) return;
            _candidates.Clear();
            foreach (Sector s in _anomaly.Sectors)
                if (s != null && !s.IsLost && s.BloomPercent > 0.01f) _candidates.Add(s);
            if (_candidates.Count == 0) return;

            Sector sector = _candidates[Random.Range(0, _candidates.Count)];
            float height = ShuttleController.Instance != null ? ShuttleController.Instance.transform.position.y : 16f;

            Vector2 half = sector.worldSizeXZ * 0.4f;
            Vector3 pos = new Vector3(
                sector.worldCenterXZ.x + Random.Range(-half.x, half.x),
                height,
                sector.worldCenterXZ.y + Random.Range(-half.y, half.y));
            pos.x = Mathf.Clamp(pos.x, -mapHalfExtents.x, mapHalfExtents.x);
            pos.z = Mathf.Clamp(pos.z, -mapHalfExtents.y, mapHalfExtents.y);

            BubbleKind kind = Random.value < containmentChance ? BubbleKind.Containment : BubbleKind.Energy;

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = kind == BubbleKind.Energy ? "Bubble_Energy" : "Bubble_Containment";
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.zero;
            Destroy(go.GetComponent<Collider>()); // popped by distance check, never blocks the shuttle
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = kind == BubbleKind.Energy ? _energyMat : _containmentMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _alive.Add(new Bubble { Go = go, Sector = sector, Kind = kind, Phase = Random.value * 6.28f });
        }

        private void Pop(Bubble b)
        {
            b.PopTimer = 0f;
            Sector s = b.Sector != null && !b.Sector.IsLost ? b.Sector : null;

            if (b.Kind == BubbleKind.Energy)
            {
                ResourceManager.Instance?.AddEnergy(energyBonus);
                s?.ApplyContainment(0f, energyFreezeSeconds);
            }
            else
            {
                ResourceManager.Instance?.AddEnergy(containmentEnergyBonus);
                s?.ApplyContainment(containmentReduction, containmentFreezeSeconds);
            }

            ProceduralAudioManager.Instance?.PlayPickupChime();
            OnBubblePopped?.Invoke(s, b.Kind);
        }

        private static Material MakeGlowMaterial(Color color, float intensity)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(lit) { name = "Mat_BubbleRuntime" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * intensity);
            }
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.9f);
            return mat;
        }
    }
}
