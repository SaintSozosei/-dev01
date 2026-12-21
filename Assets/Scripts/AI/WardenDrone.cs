using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Player;

namespace UmbraReach.AI
{
    public enum DroneAIState
    {
        Patrol,
        Alert,
        Chase,
        Search,
        Return
    }

    /// <summary>
    /// 5-state Warden Drone FSM (GDD §3.6 & §4.2):
    /// Patrol -> Alert (0.5s yellow eye) -> Chase (red eye) -> Search (2s sweep) -> Return.
    /// Vision cone expands from 9m/70° in Day to 12m/50° in Eclipse, rendered with a live translucent wedge mesh.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class WardenDrone : MonoBehaviour
    {
        [Header("Waypoints")]
        [SerializeField] private List<Vector3> worldWaypoints = new List<Vector3>();
        [SerializeField] private float waypointWaitSeconds = 1.0f;

        [Header("Speeds (Colonist Base)")]
        [SerializeField] private float patrolSpeed = 5f;
        [SerializeField] private float chaseSpeed = 7.5f;
        [SerializeField] private float acceleration = 18f;
        [SerializeField] private float flightHeight = 16f;

        [Header("Vision")]
        [SerializeField] private float dayVisionRange = 9f;
        [SerializeField] private float dayVisionAngle = 70f;
        [SerializeField] private float eclipseVisionRange = 12f;
        [SerializeField] private float eclipseVisionAngle = 50f;
        [SerializeField] private float maxChaseDistance = 16f;
        [SerializeField] private float alertDuration = 0.5f;
        [SerializeField] private float loseSightDuration = 3.0f;
        [SerializeField] private float searchDuration = 2.0f;

        [Header("Visuals")]
        [SerializeField] private Light eyeLight;
        [SerializeField] private Renderer eyeRenderer;
        [SerializeField] private MeshFilter visionConeMeshFilter;
        [SerializeField] private MeshRenderer visionConeRenderer;

        public DroneAIState State { get; private set; } = DroneAIState.Patrol;

        private Rigidbody _rb;
        private CycleManager _cycle;
        private int _waypointIndex;
        private float _stateTimer;
        private float _lostSightTimer;
        private float _stageSpeedMultiplier = 1f;
        private Vector3 _lastKnownPlayerPos;
        private Material _eyeMat;
        private Material _coneMat;
        private Mesh _coneMesh;
        private float _lastBuiltRange = -1f;
        private float _lastBuiltAngle = -1f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GltfEmissiveId = Shader.PropertyToID("emissiveFactor");

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = 1.2f;
            _rb.useGravity = false;
            _rb.linearDamping = 1.2f;
            _rb.angularDamping = 6f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            if (eyeRenderer != null) _eyeMat = eyeRenderer.material;
            EnsureVisionCone();
        }

        private void Start()
        {
            _cycle = FindAnyObjectByType<CycleManager>();
            if (GameManager.Instance != null && GameManager.Instance.ActiveDifficulty != null)
            {
                patrolSpeed = GameManager.Instance.ActiveDifficulty.wardenPatrolSpeed;
                chaseSpeed = GameManager.Instance.ActiveDifficulty.wardenChaseSpeed;
            }

            if (worldWaypoints.Count == 0)
            {
                Vector3 p = new Vector3(transform.position.x, flightHeight, transform.position.z);
                worldWaypoints.Add(p + new Vector3(-8f, 0f, -6f));
                worldWaypoints.Add(p + new Vector3(8f, 0f, -6f));
                worldWaypoints.Add(p + new Vector3(8f, 0f, 6f));
                worldWaypoints.Add(p + new Vector3(-8f, 0f, 6f));
            }
        }

        public void Configure(List<Vector3> waypoints, Light lightComp, Renderer eyeRend, float altitude = 16f)
        {
            worldWaypoints = waypoints;
            eyeLight = lightComp;
            eyeRenderer = eyeRend;
            flightHeight = altitude;
        }

        public void ApplyStageSpeedEscalation(int completedStages)
        {
            _stageSpeedMultiplier = Mathf.Pow(1.10f, Mathf.Max(0, completedStages));
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            UpdateVisionGeometry();
            UpdateStateVisuals();
        }

        private void FixedUpdate()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                _rb.linearVelocity = Vector3.zero;
                return;
            }

            // Lock altitude
            if (Mathf.Abs(_rb.position.y - flightHeight) > 0.05f)
                _rb.MovePosition(new Vector3(_rb.position.x, flightHeight, _rb.position.z));

            bool canSee = CanSeeShuttle(out Vector3 playerPos);
            if (canSee) _lastKnownPlayerPos = playerPos;

            switch (State)
            {
                case DroneAIState.Patrol:
                    TickPatrol(canSee);
                    break;
                case DroneAIState.Alert:
                    TickAlert(canSee);
                    break;
                case DroneAIState.Chase:
                    TickChase(canSee, playerPos);
                    break;
                case DroneAIState.Search:
                    TickSearch(canSee);
                    break;
                case DroneAIState.Return:
                    TickReturn(canSee);
                    break;
            }
        }

        private void TickPatrol(bool canSee)
        {
            if (canSee)
            {
                State = DroneAIState.Alert;
                _stateTimer = alertDuration;
                return;
            }

            if (worldWaypoints.Count == 0) return;
            Vector3 target = worldWaypoints[_waypointIndex];
            target.y = flightHeight;

            if (Vector3.Distance(_rb.position, target) <= 1.2f)
            {
                SteerTowardVelocity(Vector3.zero);
                _stateTimer += Time.fixedDeltaTime;
                if (_stateTimer >= waypointWaitSeconds)
                {
                    _stateTimer = 0f;
                    _waypointIndex = (_waypointIndex + 1) % worldWaypoints.Count;
                }
            }
            else
            {
                MoveToward(target, patrolSpeed * _stageSpeedMultiplier);
            }
        }

        private void TickAlert(bool canSee)
        {
            SteerTowardVelocity(Vector3.zero);
            FaceTarget(_lastKnownPlayerPos);

            _stateTimer -= Time.fixedDeltaTime;
            if (_stateTimer <= 0f)
            {
                if (canSee)
                {
                    State = DroneAIState.Chase;
                    _lostSightTimer = 0f;
                }
                else
                {
                    State = DroneAIState.Patrol;
                }
            }
        }

        private void TickChase(bool canSee, Vector3 playerPos)
        {
            if (canSee)
            {
                _lostSightTimer = 0f;
                MoveToward(playerPos, chaseSpeed * _stageSpeedMultiplier);
            }
            else
            {
                _lostSightTimer += Time.fixedDeltaTime;
                MoveToward(_lastKnownPlayerPos, chaseSpeed * _stageSpeedMultiplier);
            }

            float distToPlayer = ShuttleController.Instance != null
                ? Vector3.Distance(_rb.position, ShuttleController.Instance.transform.position)
                : 999f;

            if (_lostSightTimer >= loseSightDuration || distToPlayer > maxChaseDistance)
            {
                State = DroneAIState.Search;
                _stateTimer = searchDuration;
            }
        }

        private void TickSearch(bool canSee)
        {
            if (canSee)
            {
                State = DroneAIState.Chase;
                _lostSightTimer = 0f;
                return;
            }

            if (Vector3.Distance(_rb.position, _lastKnownPlayerPos) > 1.5f)
            {
                MoveToward(_lastKnownPlayerPos, patrolSpeed * _stageSpeedMultiplier);
            }
            else
            {
                SteerTowardVelocity(Vector3.zero);
                transform.Rotate(Vector3.up, 110f * Time.fixedDeltaTime, Space.World);
                _stateTimer -= Time.fixedDeltaTime;
                if (_stateTimer <= 0f)
                {
                    SelectNearestWaypoint();
                    State = DroneAIState.Return;
                }
            }
        }

        private void TickReturn(bool canSee)
        {
            if (canSee)
            {
                State = DroneAIState.Alert;
                _stateTimer = alertDuration;
                return;
            }

            if (worldWaypoints.Count == 0)
            {
                State = DroneAIState.Patrol;
                return;
            }

            Vector3 target = worldWaypoints[_waypointIndex];
            target.y = flightHeight;
            if (Vector3.Distance(_rb.position, target) <= 1.3f)
            {
                State = DroneAIState.Patrol;
                _stateTimer = 0f;
            }
            else
            {
                MoveToward(target, patrolSpeed * _stageSpeedMultiplier);
            }
        }

        private void SelectNearestWaypoint()
        {
            float best = float.MaxValue;
            int bestIdx = 0;
            for (int i = 0; i < worldWaypoints.Count; i++)
            {
                float d = Vector3.SqrMagnitude(_rb.position - worldWaypoints[i]);
                if (d < best) { best = d; bestIdx = i; }
            }
            _waypointIndex = bestIdx;
        }

        private void MoveToward(Vector3 target, float speed)
        {
            Vector3 delta = target - _rb.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.01f)
            {
                SteerTowardVelocity(Vector3.zero);
                return;
            }
            Vector3 dir = delta.normalized;
            SteerTowardVelocity(dir * speed);
            FaceTarget(target);
        }

        private void SteerTowardVelocity(Vector3 targetVel)
        {
            Vector3 v = _rb.linearVelocity;
            v.y = 0f;
            Vector3 next = Vector3.MoveTowards(v, targetVel, acceleration * Time.fixedDeltaTime);
            next.y = 0f;
            _rb.linearVelocity = next;
        }

        private void FaceTarget(Vector3 target)
        {
            Vector3 dir = target - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            Quaternion look = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 260f * Time.fixedDeltaTime);
        }

        private bool CanSeeShuttle(out Vector3 playerPos)
        {
            playerPos = Vector3.zero;
            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle == null) return false;

            playerPos = shuttle.transform.position;
            playerPos.y = flightHeight;

            if (LightZone.IsPositionLitXZ(playerPos))
            {
                // Docking pad safe zones keep drones away
                float dPad = Vector3.Distance(_rb.position, playerPos);
                if (dPad < 6f) return false;
            }

            bool isEclipse = _cycle != null && _cycle.EclipseWeight > 0.5f;
            float range = isEclipse ? eclipseVisionRange : dayVisionRange;
            float halfAngle = (isEclipse ? eclipseVisionAngle : dayVisionAngle) * 0.5f;

            Vector3 toPlayer = playerPos - _rb.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;
            if (dist > range || dist < 0.01f) return false;

            float angle = Vector3.Angle(transform.forward, toPlayer.normalized);
            if (angle > halfAngle) return false;

            int envMask = LayerMask.GetMask("Environment", "Boundary");
            if (envMask != 0 && Physics.Raycast(_rb.position, toPlayer.normalized, dist, envMask, QueryTriggerInteraction.Ignore))
                return false;

            return true;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null || collision.gameObject == null) return;

            if (collision.gameObject.layer == LayerMask.NameToLayer("EnemyBlocker"))
            {
                SelectNearestWaypoint();
                State = DroneAIState.Return;
                return;
            }

            ShuttleController shuttle = collision.gameObject.GetComponentInParent<ShuttleController>();
            if (shuttle != null)
            {
                Vector3 away = shuttle.transform.position - transform.position;
                shuttle.ApplyDroneHit(away, _rb);
            }
        }

        private void EnsureVisionCone()
        {
            if (visionConeMeshFilter != null && visionConeRenderer != null) return;

            var coneGo = new GameObject("VisionCone");
            coneGo.transform.SetParent(transform, false);
            coneGo.transform.localPosition = new Vector3(0f, -0.35f, 0f);
            visionConeMeshFilter = coneGo.AddComponent<MeshFilter>();
            visionConeRenderer = coneGo.AddComponent<MeshRenderer>();

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            _coneMat = new Material(shader);
            _coneMat.SetFloat("_Surface", 1f);
            _coneMat.SetFloat("_Blend", 0f);
            _coneMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _coneMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _coneMat.SetInt("_ZWrite", 0);
            _coneMat.renderQueue = 3000;
            visionConeRenderer.sharedMaterial = _coneMat;
            visionConeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            visionConeRenderer.receiveShadows = false;
        }

        private void UpdateVisionGeometry()
        {
            bool isEclipse = _cycle != null && _cycle.EclipseWeight > 0.5f;
            float range = isEclipse ? eclipseVisionRange : dayVisionRange;
            float angle = isEclipse ? eclipseVisionAngle : dayVisionAngle;

            if (Mathf.Abs(range - _lastBuiltRange) > 0.05f || Mathf.Abs(angle - _lastBuiltAngle) > 0.5f)
            {
                _lastBuiltRange = range;
                _lastBuiltAngle = angle;
                RebuildConeMesh(range, angle);
            }
        }

        private void RebuildConeMesh(float range, float angleDeg)
        {
            const int segments = 16;
            if (_coneMesh == null) _coneMesh = new Mesh { name = "DroneVisionConeMesh" };
            var verts = new Vector3[segments + 2];
            var tris = new int[segments * 3];
            verts[0] = Vector3.zero;

            float halfRad = angleDeg * 0.5f * Mathf.Deg2Rad;
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float a = Mathf.Lerp(-halfRad, halfRad, u);
                verts[i + 1] = new Vector3(Mathf.Sin(a) * range, 0f, Mathf.Cos(a) * range);
                if (i < segments)
                {
                    tris[i * 3] = 0;
                    tris[i * 3 + 1] = i + 1;
                    tris[i * 3 + 2] = i + 2;
                }
            }

            _coneMesh.Clear();
            _coneMesh.vertices = verts;
            _coneMesh.triangles = tris;
            _coneMesh.RecalculateNormals();
            if (visionConeMeshFilter != null) visionConeMeshFilter.sharedMesh = _coneMesh;
        }

        private void UpdateStateVisuals()
        {
            Color stateColor = State switch
            {
                DroneAIState.Alert => UmbraPalette.AlertYellow,
                DroneAIState.Chase => UmbraPalette.HostileEclipse,
                DroneAIState.Search => UmbraPalette.AlertYellow,
                _ => UmbraPalette.ShuttleRingDay
            };

            if (eyeLight != null)
            {
                eyeLight.color = stateColor;
                eyeLight.intensity = State == DroneAIState.Chase ? 11f : 5f;
            }

            if (_eyeMat != null)
            {
                if (_eyeMat.HasProperty(GltfEmissiveId))
                    _eyeMat.SetColor(GltfEmissiveId, stateColor * 2.2f);
                if (_eyeMat.HasProperty(EmissionColorId))
                {
                    _eyeMat.EnableKeyword("_EMISSION");
                    _eyeMat.SetColor(EmissionColorId, stateColor * 2.2f);
                }
            }

            if (_coneMat != null)
            {
                Color c = State == DroneAIState.Chase ? UmbraPalette.HostileEclipse
                    : (State == DroneAIState.Alert ? UmbraPalette.AlertYellow : UmbraPalette.HostileDay);
                c.a = State == DroneAIState.Chase ? 0.28f : 0.15f;
                if (_coneMat.HasProperty(BaseColorId)) _coneMat.SetColor(BaseColorId, c);
                else _coneMat.color = c;
            }
        }
    }
}
