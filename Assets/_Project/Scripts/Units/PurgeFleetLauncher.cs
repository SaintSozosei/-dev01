using System.Collections.Generic;
using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Launches Purge Shuttles from the Purge Hub (S6 landing pad) once Purge research has started.
    /// Interval scales 25 s → 12 s with global spread (×1.4 in eclipse, ×1.25 with Signal Hijack); at most 3 in flight.
    /// The shuttle model is the Shuttle_Kestrel prop from scene1.glb's prop set.
    /// </summary>
    public class PurgeFleetLauncher : MonoBehaviour
    {
        [SerializeField] private GameObject shuttleModel;   // props/Shuttle_Kestrel.glb (nose = +Z)
        [SerializeField] private Material trailMaterial;
        [SerializeField] private Material purgeHullMaterial;
        [SerializeField] private float cruiseHeight = 22f;
        [SerializeField] private int maxInFlight = 3;
        [SerializeField] private float modelScale = 3.4f;

        private readonly List<PurgePlaneController> _inFlight = new List<PurgePlaneController>();
        private float _timer = 12f;   // first launch 12 s after Purge research starts

        public void Configure(GameObject model, Material trail, Material hull)
        {
            shuttleModel = model; trailMaterial = trail; purgeHullMaterial = hull;
        }

        public Vector3 HubAt(float y) => new Vector3(transform.position.x, y, transform.position.z);

        public void NotifyLanded(PurgePlaneController p) => _inFlight.Remove(p);

        private void Update()
        {
            var om = OutbreakManager.Instance;
            if (om == null || !om.IsRunning || !om.PurgeActive) return;
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = om.ShuttleInterval;

            _inFlight.RemoveAll(p => p == null);
            if (_inFlight.Count >= maxInFlight) return;
            SectorNode target = om.HottestUnconverted();
            if (target == null) return;
            LaunchAt(target);
        }

        public void LaunchArmoredConvoy()
        {
            var om = OutbreakManager.Instance;
            if (om == null) return;
            SectorNode target = om.HottestUnconverted() ?? om.PatientZero;
            if (target != null) LaunchAt(target, armoredConvoy: true);
        }

        private void LaunchAt(SectorNode target, bool armoredConvoy = false)
        {
            var root = new GameObject(armoredConvoy ? "ArmoredPurgeConvoy" : "PurgeShuttle");
            root.transform.SetParent(transform, false);
            root.layer = LayerMask.NameToLayer("Enemy") >= 0 ? LayerMask.NameToLayer("Enemy") : 0;

            if (shuttleModel != null)
            {
                GameObject model = Instantiate(shuttleModel, root.transform);
                model.SetActive(true);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * modelScale;
                foreach (Collider c in model.GetComponentsInChildren<Collider>()) Destroy(c);
            }
            else
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(body.GetComponent<Collider>());
                body.transform.SetParent(root.transform, false);
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                body.transform.localScale = new Vector3(1.6f, 2.4f, 1.6f);
                if (purgeHullMaterial != null) body.GetComponent<Renderer>().sharedMaterial = purgeHullMaterial;
            }

            // Cyan Purge beacon so shuttles read clearly against the white colony.
            var beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(beacon.GetComponent<Collider>());
            beacon.name = "PurgeBeacon";
            beacon.transform.SetParent(root.transform, false);
            beacon.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            beacon.transform.localScale = Vector3.one * (armoredConvoy ? 2.8f : 2.0f);
            if (purgeHullMaterial != null) beacon.GetComponent<Renderer>().sharedMaterial = purgeHullMaterial;

            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(root.transform, false);
            trailGo.transform.localPosition = new Vector3(0f, 0f, -2.4f);
            var trail = trailGo.AddComponent<TrailRenderer>();
            trail.time = armoredConvoy ? 2.8f : 2.2f;
            trail.startWidth = armoredConvoy ? 3.0f : 2.0f;
            trail.endWidth = 0f;
            Color trailCol = armoredConvoy ? new Color(1f, 0.78f, 0.22f, 0.95f) : new Color(0.27f, 0.88f, 1f, 0.9f);
            trail.startColor = trailCol;
            trail.endColor = new Color(trailCol.r, trailCol.g, trailCol.b, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (trailMaterial != null) trail.sharedMaterial = trailMaterial;

            var col = root.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = armoredConvoy ? 9.5f : 7.5f;            // generous click target for full 7-hex zoom
            root.AddComponent<Rigidbody>();

            var plane = root.AddComponent<PurgePlaneController>();
            plane.Launch(this, transform.position, target, cruiseHeight, armoredConvoy);
            _inFlight.Add(plane);
            PlagueUtil.Sfx(a => a.PlayShuttleLaunch());

            // Air Vectors piggyback: launching shuttles carry airborne spores to their target hex!
            var evo = EvolutionTreeManager.Instance;
            if (evo != null && evo.AirVectors && target != null && target.IsInfected && !target.IsConverted)
            {
                OutbreakManager.Instance?.BoostSector(target, 4f);
                PlagueFeedbackFX.SpawnFloatingText(target.Center(22f), "AIR VECTOR +4%", new Color(0.75f, 0.5f, 1f), 16);
            }

            PlagueNews.Post(armoredConvoy
                ? $"ARMORED PURGE CONVOY launched toward {target.sectorName} — intercept for +6 BP & -6% Purge!"
                : $"Purge Shuttle launched toward {target.sectorName}", armoredConvoy ? NewsTone.Critical : NewsTone.Warning, armoredConvoy);
        }
    }
}
