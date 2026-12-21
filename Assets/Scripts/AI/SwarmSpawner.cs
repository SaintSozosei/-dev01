using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Colony;
using UmbraReach.Core;

namespace UmbraReach.AI
{
    /// <summary>
    /// Spawns Umbral Swarms during Eclipse from colony sectors with Bloom >= 50% (max 4 alive) (GDD §3.6).
    /// </summary>
    public class SwarmSpawner : MonoBehaviour
    {
        [SerializeField] private int maxActiveSwarms = 4;
        [SerializeField] private float spawnCheckInterval = 8f;
        [SerializeField] private float flightHeight = 16f;

        private readonly List<UmbralSwarm> _activeSwarms = new List<UmbralSwarm>();
        private CycleManager _cycle;
        private AnomalyManager _anomaly;
        private float _checkTimer;

        private void Start()
        {
            _cycle = FindAnyObjectByType<CycleManager>();
            _anomaly = FindAnyObjectByType<AnomalyManager>();
            if (_cycle != null) _cycle.OnPhaseChanged += HandlePhaseChanged;
        }

        private void OnDestroy()
        {
            if (_cycle != null) _cycle.OnPhaseChanged -= HandlePhaseChanged;
        }

        private void HandlePhaseChanged(CyclePhase phase)
        {
            if (phase == CyclePhase.Eclipse)
            {
                _checkTimer = 1.0f;
            }
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            if (_cycle == null || !_cycle.IsEclipse || _anomaly == null)
                return;

            _checkTimer -= Time.deltaTime;
            if (_checkTimer > 0f) return;
            _checkTimer = spawnCheckInterval;

            PruneDeadSwarms();
            if (_activeSwarms.Count >= maxActiveSwarms) return;

            List<Sector> sources = _anomaly.GetSwarmSpawningSectors();
            for (int i = 0; i < sources.Count && _activeSwarms.Count < maxActiveSwarms; i++)
            {
                Sector s = sources[i];
                Vector3 pos = new Vector3(s.worldCenterXZ.x, flightHeight, s.worldCenterXZ.y);
                UmbralSwarm spawned = UmbralSwarm.SpawnRuntimeSwarm(pos, flightHeight);
                _activeSwarms.Add(spawned);
            }
        }

        private void PruneDeadSwarms()
        {
            for (int i = _activeSwarms.Count - 1; i >= 0; i--)
            {
                if (_activeSwarms[i] == null)
                    _activeSwarms.RemoveAt(i);
            }
        }
    }
}
