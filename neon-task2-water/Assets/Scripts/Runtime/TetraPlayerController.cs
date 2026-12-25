using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Player controller using real Unity CharacterController physics + exact tetrahedron walkability rules.
    /// Allows free traversal across dry land (Bank) and sloped Shallow shore (including mixed cells),
    /// while blocking entry into Deep water.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class TetraPlayerController : MonoBehaviour
    {
        public float MoveSpeed = 3.2f;
        public float Gravity = 18.0f;

        public TetraWorld World { get; private set; }
        public CharacterController Controller { get; private set; }
        public WalkabilityQueryResult CurrentStandingInfo { get; private set; }
        public bool LastMoveBlockedByDeepWater { get; private set; }

        private float _verticalVelocity;

        private void Awake()
        {
            Controller = GetComponent<CharacterController>();
            ConfigureControllerDefaults();
        }

        public void ConfigureControllerDefaults()
        {
            if (Controller == null) Controller = GetComponent<CharacterController>();
            Controller.radius = 0.22f;
            Controller.height = 1.2f;
            Controller.center = new Vector3(0f, 0.6f, 0f);
            Controller.slopeLimit = 55f; // Allow walking smoothly along 45-degree tetrahedral bank slopes
            Controller.stepOffset = 0.25f;
            Controller.skinWidth = 0.03f;
        }

        public void Initialize(TetraWorld world, Vector3 startFeetPos)
        {
            World = world;
            ConfigureControllerDefaults();
            TeleportToFeetPosition(startFeetPos);
        }

        public void TeleportToFeetPosition(Vector3 feetPos)
        {
            if (Controller == null) Controller = GetComponent<CharacterController>();
            bool wasEnabled = Controller.enabled;
            Controller.enabled = false;
            transform.position = feetPos;
            _verticalVelocity = 0f;
            Controller.enabled = wasEnabled;
            RefreshStandingInfo();
        }

        private void Update()
        {
            if (World == null) return;

            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            Vector3 input = new Vector3(h, 0f, v);
            if (input.sqrMagnitude > 0.001f)
            {
                input.Normalize();
                StepMove(input * (MoveSpeed * Time.deltaTime), Time.deltaTime);
            }
            else
            {
                StepMove(Vector3.zero, Time.deltaTime);
            }
        }

        /// <summary>
        /// Deterministic physics movement step used both interactively and in automated PlayMode tests.
        /// Returns true if the horizontal move succeeded, false if blocked by deep water or no ground.
        /// </summary>
        public bool StepMove(Vector3 horizontalDelta, float dt)
        {
            if (World == null) return false;
            if (Controller == null) Controller = GetComponent<CharacterController>();

            Vector3 allowedHorizontal = horizontalDelta;

            if (horizontalDelta.sqrMagnitude > 1e-8f)
            {
                LastMoveBlockedByDeepWater = false;
                Vector3 dir = horizontalDelta.normalized;
                float probeDist = Controller.radius + Controller.skinWidth + 0.05f;
                // Check leading edge of the player's capsule footprint at the exact tetrahedron level
                Vector3 probePos = transform.position + horizontalDelta + dir * probeDist;
                WalkabilityQueryResult probe = World.EvaluateWalkability(probePos);

                if (probe.Status == WalkabilityStatus.BlockedDeepWater)
                {
                    LastMoveBlockedByDeepWater = true;
                    allowedHorizontal = Vector3.zero;
                }
                else if (probe.Status == WalkabilityStatus.BlockedNoGround)
                {
                    allowedHorizontal = Vector3.zero;
                }
            }

            if (Controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            else
            {
                _verticalVelocity -= Gravity * Mathf.Max(dt, 0.005f);
            }

            Vector3 beforePos = transform.position;
            Vector3 motion = new Vector3(allowedHorizontal.x, _verticalVelocity * Mathf.Max(dt, 0.005f), allowedHorizontal.z);
            Controller.Move(motion);

            // Detect physical MeshCollider blocking by DeepWaterBarrier right in front of the player
            if (!LastMoveBlockedByDeepWater && allowedHorizontal.sqrMagnitude > 1e-8f)
            {
                Vector3 actualHoriz = new Vector3(transform.position.x - beforePos.x, 0f, transform.position.z - beforePos.z);
                if (actualHoriz.magnitude < allowedHorizontal.magnitude * 0.35f)
                {
                    Vector3 ahead = transform.position + allowedHorizontal.normalized * (Controller.radius + 0.25f);
                    if (World.EvaluateWalkability(ahead).Status == WalkabilityStatus.BlockedDeepWater)
                    {
                        LastMoveBlockedByDeepWater = true;
                    }
                }
            }

            // Safety check: if physics slid into deep water, revert horizontal position
            WalkabilityQueryResult post = World.EvaluateWalkability(transform.position);
            if (post.Status == WalkabilityStatus.BlockedDeepWater)
            {
                LastMoveBlockedByDeepWater = true;
                bool wasEnabled = Controller.enabled;
                Controller.enabled = false;
                transform.position = new Vector3(beforePos.x, transform.position.y, beforePos.z);
                Controller.enabled = wasEnabled;
            }

            RefreshStandingInfo();
            return !LastMoveBlockedByDeepWater;
        }

        public void RefreshStandingInfo()
        {
            if (World != null)
            {
                CurrentStandingInfo = World.EvaluateWalkability(transform.position);
            }
        }
    }
}
