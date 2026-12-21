using System;
using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Player;

namespace UmbraReach.Colony
{
    /// <summary>
    /// Represents one of the 6 colony sectors in the Plague Inc.-style Umbral Bloom layer (GDD §3.9).
    /// Tracks Bloom 0-100%, freeze timer, lost status, neighbor graph, and scales attached Bloom meshes.
    /// </summary>
    public class Sector : MonoBehaviour
    {
        [Header("Identity")]
        public int sectorIndex = 1; // 1..6
        public string sectorName = "Hangar Ring";
        public Vector2 mapNormalizedPos = new Vector2(0.5f, 0.5f);
        public Vector2 worldCenterXZ;
        public Vector2 worldSizeXZ = new Vector2(40f, 50f);

        [Header("State")]
        [Range(0f, 100f)] public float startingBloom = 0f;
        public List<Sector> neighbors = new List<Sector>();
        public List<Transform> bloomVisuals = new List<Transform>();
        public List<Light> sectorLights = new List<Light>();

        public float BloomPercent { get; private set; }
        public bool IsLost { get; private set; }
        public float FreezeRemaining { get; private set; }
        public bool IsFrozen => FreezeRemaining > 0f;
        public bool HasReachedSeedingThreshold => BloomPercent >= 50f;
        public bool PlayerInside { get; private set; }

        public event Action<Sector> OnSectorLost;
        public event Action<Sector> OnSectorCrossed50;

        private bool _crossed50Notified;
        private readonly List<Vector3> _initialBloomScales = new List<Vector3>();

        private void Awake()
        {
            BloomPercent = Mathf.Clamp(startingBloom, 0f, 100f);
            _initialBloomScales.Clear();
            foreach (Transform t in bloomVisuals)
                _initialBloomScales.Add(t != null ? t.localScale : Vector3.one);
        }

        private void Start()
        {
            UpdateBloomVisuals();
        }

        private void Update()
        {
            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle != null)
            {
                Vector3 p = shuttle.transform.position;
                PlayerInside =
                    Mathf.Abs(p.x - worldCenterXZ.x) <= worldSizeXZ.x * 0.5f &&
                    Mathf.Abs(p.z - worldCenterXZ.y) <= worldSizeXZ.y * 0.5f;
            }
        }

        public void TickBloom(float effectiveRatePerSec, float dt)
        {
            if (IsLost) return;

            if (FreezeRemaining > 0f)
            {
                FreezeRemaining = Mathf.Max(0f, FreezeRemaining - dt);
                return;
            }

            if (BloomPercent <= 0.001f) return;

            float prev = BloomPercent;
            BloomPercent = Mathf.Clamp(BloomPercent + effectiveRatePerSec * dt, 0f, 100f);

            if (prev < 50f && BloomPercent >= 50f && !_crossed50Notified)
            {
                _crossed50Notified = true;
                OnSectorCrossed50?.Invoke(this);
                GameManager.Instance?.PostLanternMessage(
                    $"Alert: {sectorName} reached 50% Bloom and is seeding adjacent sectors!");
            }

            if (BloomPercent >= 50f)
            {
                for (int i = 0; i < neighbors.Count; i++)
                {
                    Sector n = neighbors[i];
                    if (n != null && !n.IsLost && n.BloomPercent <= 0.01f)
                    {
                        n.SeedBloom(5f);
                    }
                }
            }

            if (BloomPercent >= 100f)
            {
                MarkLost();
            }

            UpdateBloomVisuals();
        }

        public void SeedBloom(float amount)
        {
            if (IsLost || BloomPercent > 0.01f) return;
            BloomPercent = Mathf.Clamp(amount, 0f, 100f);
            GameManager.Instance?.PostLanternMessage($"Umbral Bloom has spread into {sectorName}!");
            UpdateBloomVisuals();
        }

        public void ApplyContainment(float reductionPoints, float freezeSeconds)
        {
            if (IsLost) return;
            BloomPercent = Mathf.Max(0f, BloomPercent - reductionPoints);
            FreezeRemaining = Mathf.Max(FreezeRemaining, freezeSeconds);
            if (BloomPercent < 50f) _crossed50Notified = false;
            UpdateBloomVisuals();
        }

        private void MarkLost()
        {
            if (IsLost) return;
            IsLost = true;
            BloomPercent = 100f;

            for (int i = 0; i < sectorLights.Count; i++)
            {
                if (sectorLights[i] != null)
                    sectorLights[i].enabled = false;
            }

            GameManager.Instance?.PostLanternMessage(
                $"SECTOR LOST: {sectorName} has been consumed by Umbral Bloom! Life support strain increased.");
            OnSectorLost?.Invoke(this);
            UpdateBloomVisuals();
        }

        public void UpdateBloomVisuals()
        {
            float scaleFactor = BloomPercent <= 0.5f ? 0.001f : Mathf.Lerp(0.35f, 1.55f, BloomPercent / 100f);
            for (int i = 0; i < bloomVisuals.Count; i++)
            {
                Transform t = bloomVisuals[i];
                if (t == null) continue;
                Vector3 baseScale = i < _initialBloomScales.Count ? _initialBloomScales[i] : Vector3.one;
                t.gameObject.SetActive(BloomPercent > 0.5f);
                t.localScale = baseScale * scaleFactor;
            }
        }

        public Color GetStatusColor()
        {
            if (IsLost) return UmbraPalette.HostileEclipse;
            if (IsFrozen) return UmbraPalette.CrystalDay;
            if (BloomPercent >= 50f) return UmbraPalette.BloomEclipse;
            if (BloomPercent > 0.5f) return UmbraPalette.AlertYellow;
            return UmbraPalette.SafeGreen;
        }
    }
}
