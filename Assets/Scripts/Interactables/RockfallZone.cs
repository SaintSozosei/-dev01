using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.Interactables
{
    /// <summary>
    /// Canyon Floor rockfall hazard: shows a growing warning shadow for 1.5s every 20s,
    /// then spawns 2 physics-reactive tumbling debris Rigidbodies on the flight plane (GDD §3.6 & §4.3E).
    /// </summary>
    public class RockfallZone : MonoBehaviour
    {
        [SerializeField] private float intervalSeconds = 20f;
        [SerializeField] private float warningSeconds = 1.5f;
        [SerializeField] private float flightHeight = 16f;
        [SerializeField] private Transform warningDisc;
        [SerializeField] private Material debrisMaterial;

        private float _timer;
        private bool _spawnedThisCycle;

        private void Start()
        {
            _timer = Random.Range(0f, intervalSeconds * 0.6f);
            if (warningDisc != null) warningDisc.localScale = Vector3.zero;
        }

        public void Configure(Transform disc, Material mat, float altitude = 16f)
        {
            warningDisc = disc;
            debrisMaterial = mat;
            flightHeight = altitude;
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            _timer += Time.deltaTime;
            float warnStart = Mathf.Max(0.5f, intervalSeconds - warningSeconds);

            if (_timer >= warnStart && _timer < intervalSeconds)
            {
                float u = (_timer - warnStart) / warningSeconds;
                if (warningDisc != null)
                {
                    float s = Mathf.Lerp(0.3f, 4.0f, u);
                    warningDisc.localScale = new Vector3(s, 0.05f, s);
                }
            }
            else if (_timer >= intervalSeconds)
            {
                _timer = 0f;
                if (warningDisc != null) warningDisc.localScale = Vector3.zero;
                SpawnDebrisPair();
            }
        }

        private void SpawnDebrisPair()
        {
            int propLayer = LayerMask.NameToLayer("Prop");
            for (int i = 0; i < 2; i++)
            {
                var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rock.name = "RockfallDebris";
                Vector2 jitter = Random.insideUnitCircle * 1.4f;
                rock.transform.position = new Vector3(transform.position.x + jitter.x, flightHeight, transform.position.z + jitter.y);
                rock.transform.localScale = new Vector3(Random.Range(0.9f, 1.4f), Random.Range(0.9f, 1.4f), Random.Range(0.9f, 1.4f));
                rock.transform.rotation = Random.rotation;

                if (propLayer >= 0) rock.layer = propLayer;

                var renderer = rock.GetComponent<Renderer>();
                if (renderer != null && debrisMaterial != null)
                    renderer.sharedMaterial = debrisMaterial;
                else if (renderer != null)
                    renderer.material.color = UmbraPalette.BasaltCliffDay;

                var rb = rock.AddComponent<Rigidbody>();
                rb.mass = 0.5f;
                rb.useGravity = false;
                rb.linearDamping = 0.8f;
                rb.angularDamping = 0.6f;
                rb.constraints = RigidbodyConstraints.FreezePositionY;
                rb.AddForce(new Vector3(Random.Range(-5f, 5f), 0f, Random.Range(-5f, 5f)), ForceMode.VelocityChange);

                Destroy(rock, 16f);
            }
        }
    }
}
