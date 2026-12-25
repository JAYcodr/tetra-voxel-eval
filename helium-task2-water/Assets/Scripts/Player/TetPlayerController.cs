using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Rule-driven player controller moving across tetrahedral terrain and shallow shore while
    /// colliding with real Unity MeshColliders and stopping at deep water or rock obstacles.
    /// </summary>
    public class TetPlayerController : MonoBehaviour
    {
        public TetWorldController WorldController;
        public float MoveSpeed = 2.6f;
        public float CapsuleRadius = 0.22f;
        public float CapsuleHeight = 1.15f;
        public bool EnableKeyboardInput = true;

        public ColumnSampleResult CurrentSample { get; private set; }
        public ColumnSampleResult LastAttemptSample { get; private set; }
        public bool LastMoveBlocked { get; private set; }
        public string LastBlockReason { get; private set; } = string.Empty;
        public float PhysicsHitY { get; private set; }
        public bool HasPhysicsGroundHit { get; private set; }

        private CapsuleCollider _capsule;
        private Renderer _bodyRenderer;
        private Material _bodyMat;

        private void Awake()
        {
            EnsureVisualAndCollider();
        }

        public void EnsureVisualAndCollider()
        {
            if (_capsule == null)
            {
                _capsule = GetComponent<CapsuleCollider>();
                if (_capsule == null)
                    _capsule = gameObject.AddComponent<CapsuleCollider>();
                _capsule.radius = CapsuleRadius;
                _capsule.height = CapsuleHeight;
                _capsule.center = new Vector3(0f, CapsuleHeight * 0.5f, 0f);
            }

            if (_bodyRenderer == null)
            {
                Transform vis = transform.Find("BodyVisual");
                if (vis == null)
                {
                    var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    body.name = "BodyVisual";
                    DestroyImmediate(body.GetComponent<Collider>());
                    body.transform.SetParent(transform, false);
                    body.transform.localPosition = new Vector3(0f, CapsuleHeight * 0.5f, 0f);
                    body.transform.localScale = new Vector3(CapsuleRadius * 2f, CapsuleHeight * 0.5f, CapsuleRadius * 2f);
                    vis = body.transform;
                }
                _bodyRenderer = vis.GetComponent<Renderer>();
                if (_bodyRenderer != null)
                {
                    Shader sh = Shader.Find("TetraWater/SimpleLit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
                    _bodyMat = new Material(sh) { name = "Mat_PlayerBody" };
                    _bodyMat.color = new Color(0.96f, 0.42f, 0.18f);
                    _bodyRenderer.sharedMaterial = _bodyMat;
                }
            }
        }

        public void PlaceAt(float worldX, float worldZ, float initialFootHintY = 2.5f)
        {
            EnsureVisualAndCollider();
            if (WorldController == null || WorldController.WorldData == null) return;

            var sample = WorldController.WorldData.SampleColumn(worldX, worldZ, initialFootHintY, maxStepHeight: 4f);
            float groundY = sample.HasGround ? sample.GroundY : initialFootHintY;

            // Verify against real Unity MeshCollider physics raycast.
            if (TryRaycastTetraGround(worldX, worldZ, groundY + 1.5f, out float hitY))
            {
                groundY = hitY;
                PhysicsHitY = hitY;
                HasPhysicsGroundHit = true;
            }
            else
            {
                HasPhysicsGroundHit = false;
            }

            transform.position = new Vector3(worldX, groundY, worldZ);
            CurrentSample = sample;
            LastAttemptSample = sample;
            LastMoveBlocked = false;
            LastBlockReason = string.Empty;
            UpdateVisualColor(sample.Status, false);
        }

        /// <summary>Attempts to move the player to targetXZ obeying exact tetrahedral walkability rules.</summary>
        public bool TryMoveTo(Vector2 targetXZ, int substeps = 12)
        {
            if (WorldController == null || WorldController.WorldData == null) return false;

            Vector2 start = new Vector2(transform.position.x, transform.position.z);
            Vector2 delta = targetXZ - start;
            if (delta.sqrMagnitude < 1e-8f) return true;

            int steps = Mathf.Max(1, substeps);
            bool movedAll = true;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 next = Vector2.Lerp(start, targetXZ, i / (float)steps);
                if (!TryStepTo(next))
                {
                    movedAll = false;
                    break;
                }
            }
            return movedAll;
        }

        public bool TryStepTo(Vector2 nextXZ)
        {
            if (WorldController == null || WorldController.WorldData == null) return false;

            float currentFootY = transform.position.y;
            ColumnSampleResult sample = WorldController.WorldData.SampleColumn(nextXZ.x, nextXZ.y, currentFootY);
            LastAttemptSample = sample;

            if (!sample.IsWalkable)
            {
                LastMoveBlocked = true;
                LastBlockReason = sample.Reason;
                UpdateVisualColor(sample.Status, true);
                return false;
            }

            // Ground using real Unity MeshCollider raycast on the tetrahedral meshes.
            float targetY = sample.GroundY;
            if (TryRaycastTetraGround(nextXZ.x, nextXZ.y, Mathf.Max(currentFootY, sample.GroundY) + 1.2f, out float hitY))
            {
                PhysicsHitY = hitY;
                HasPhysicsGroundHit = true;
                targetY = hitY;
            }
            else
            {
                HasPhysicsGroundHit = false;
            }

            transform.position = new Vector3(nextXZ.x, targetY, nextXZ.y);
            CurrentSample = sample;
            LastMoveBlocked = false;
            LastBlockReason = string.Empty;
            UpdateVisualColor(sample.Status, false);
            return true;
        }

        public void RefreshSampleAtCurrentPosition()
        {
            if (WorldController == null || WorldController.WorldData == null) return;
            Vector3 p = transform.position;
            CurrentSample = WorldController.WorldData.SampleColumn(p.x, p.z, p.y);
            if (TryRaycastTetraGround(p.x, p.z, p.y + 1.5f, out float hitY))
            {
                PhysicsHitY = hitY;
                HasPhysicsGroundHit = true;
            }
            else
            {
                HasPhysicsGroundHit = false;
            }
            UpdateVisualColor(CurrentSample.Status, LastMoveBlocked);
        }

        public bool TryRaycastTetraGround(float worldX, float worldZ, float startY, out float hitY)
        {
            hitY = 0f;
            var origin = new Vector3(worldX, startY, worldZ);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col == _capsule || col.gameObject == gameObject)
                    continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    hitY = hits[i].point.y;
                    found = true;
                }
            }
            return found;
        }

        private void UpdateVisualColor(WalkabilityStatus status, bool blocked)
        {
            if (_bodyMat == null) return;
            if (blocked)
                _bodyMat.color = new Color(0.92f, 0.20f, 0.20f); // Red pulse when blocked by deep water/rock
            else if (status == WalkabilityStatus.ShallowShore)
                _bodyMat.color = new Color(0.18f, 0.88f, 0.68f); // Teal-mint while walking in legal shallow shore
            else
                _bodyMat.color = new Color(0.98f, 0.50f, 0.14f); // Bright orange on dry land/bank
        }

        private void Update()
        {
            if (!EnableKeyboardInput || WorldController == null || WorldController.WorldData == null) return;

            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(h) < 0.01f && Mathf.Abs(v) < 0.01f) return;

            Vector3 dir = new Vector3(h, 0f, v).normalized;
            float dist = MoveSpeed * Time.deltaTime;
            Vector2 target = new Vector2(transform.position.x + dir.x * dist, transform.position.z + dir.z * dist);
            TryStepTo(target);
        }

        private void OnDestroy()
        {
            if (_bodyMat != null) DestroyImmediate(_bodyMat);
        }
    }
}
