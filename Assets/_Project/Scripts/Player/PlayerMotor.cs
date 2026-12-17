using CombatStrike.Core;
using UnityEngine;

namespace CombatStrike.Player
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 5.4f;
        public float sprintSpeed = 7.6f;
        public float crouchSpeed = 3.0f;
        public float groundAcceleration = 34f;
        public float groundDeceleration = 28f;
        public float airAcceleration = 12f;
        public float jumpHeight = 1.25f;
        public float gravity = -23f;
        public float ladderClimbSpeed = 4.2f;

        [Header("Posture")]
        public Transform cameraPivot;
        public float standHeight = 1.80f;
        public float crouchHeight = 1.12f;
        public float standEyeY = 1.62f;
        public float crouchEyeY = 1.00f;

        private CharacterController _cc;
        private PlayerInputReader _input;
        private PlayerHealth _health;
        private Vector3 _planarVelocity;
        private float _velocityY;
        private float _groundedGraceTimer;
        private float _smoothedEyeY;
        private float _stepTimer;
        private Transform _activeLadder;
        private bool _isClimbingLadder;

        public bool IsCrouching { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsGrounded => _groundedGraceTimer > 0f || (_cc != null && _cc.isGrounded);
        public bool OnLadder => _activeLadder != null && _isClimbingLadder;
        public float PlanarSpeed => _planarVelocity.magnitude;

        public float NormalizedPlanarSpeed => Mathf.Clamp01(_planarVelocity.magnitude / Mathf.Max(0.1f, walkSpeed));

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _input = GetComponent<PlayerInputReader>();
            _health = GetComponent<PlayerHealth>();
            _smoothedEyeY = standEyeY;

            if (_cc != null)
            {
                _cc.minMoveDistance = 0f;
                _cc.skinWidth = 0.04f;
                _cc.height = standHeight;
                _cc.center = new Vector3(0f, standHeight * 0.5f, 0f);
            }

            ConfigureMovementCollisionMasks();
            DisableSelfChildColliders();
        }

        private void OnEnable()
        {
            ConfigureMovementCollisionMasks();
            DisableSelfChildColliders();
        }

        private static void ConfigureMovementCollisionMasks()
        {
            Physics.autoSyncTransforms = true;

            int playerLayer = LayerMask.NameToLayer("Player");
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            int hitboxLayer = LayerMask.NameToLayer("Hitbox");

            // Hitbox layer is strictly for bullet raycasts, NEVER for physical CharacterController collisions!
            if (hitboxLayer >= 0)
            {
                for (int i = 0; i < 32; i++)
                    Physics.IgnoreLayerCollision(hitboxLayer, i, true);
            }
            if (playerLayer >= 0)
                Physics.IgnoreLayerCollision(playerLayer, playerLayer, true);
            if (playerLayer >= 0 && enemyLayer >= 0)
                Physics.IgnoreLayerCollision(playerLayer, enemyLayer, true);
        }

        private void DisableSelfChildColliders()
        {
            if (_cc == null) return;
            var cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null || cols[i] == _cc) continue;
                Physics.IgnoreCollision(_cc, cols[i], true);
                // Local PlayerBodyHitbox is redundant for AI/grenades (they damage PlayerHealth directly)
                // and must never physically overlap the CharacterController.
                if (cols[i].GetComponent<Hitbox>() != null)
                    cols[i].enabled = false;
            }
        }

        public void EnterLadder(Transform ladder)
        {
            _activeLadder = ladder;
        }

        public void ExitLadder(Transform ladder)
        {
            if (_activeLadder == ladder)
            {
                _activeLadder = null;
                _isClimbingLadder = false;
            }
        }

        private void Update()
        {
            if (_health != null && _health.IsDead) return;
            if (!_cc.enabled) return;

            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            // Posture update: only resize CharacterController capsule while actively crouching/standing
            // so PhysX never rebuilds PxCapsuleController every frame during normal running!
            IsCrouching = _input.CrouchHeld && !OnLadder;
            float postureT = 1f - Mathf.Exp(-14f * dt);
            float targetH = IsCrouching ? crouchHeight : standHeight;
            if (Mathf.Abs(_cc.height - targetH) > 0.0015f)
            {
                float nextH = Mathf.Lerp(_cc.height, targetH, postureT);
                if (Mathf.Abs(nextH - targetH) <= 0.0015f) nextH = targetH;
                _cc.height = nextH;
                _cc.center = new Vector3(0f, nextH * 0.5f, 0f);
            }

            if (cameraPivot != null)
            {
                float targetEye = IsCrouching ? crouchEyeY : standEyeY;
                _smoothedEyeY = Mathf.Lerp(_smoothedEyeY, targetEye, postureT);
                Vector3 lp = cameraPivot.localPosition;
                lp.y = _smoothedEyeY;
                cameraPivot.localPosition = lp;
            }

            bool hasForwardInput = _input.Move.y > 0.1f;
            IsSprinting = _input.SprintHeld && hasForwardInput && !IsCrouching && !_input.AimHeld;
            float moveSpeed = IsCrouching ? crouchSpeed : (IsSprinting ? sprintSpeed : walkSpeed);
            if (_input.AimHeld) moveSpeed *= 0.78f;

            if (_activeLadder != null)
            {
                Transform ladderRoot = _activeLadder.parent != null ? _activeLadder.parent : _activeLadder;
                Vector3 toLadder = ladderRoot.position - transform.position;
                toLadder.y = 0f;
                Vector3 flatFwd = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
                bool facingLadder = toLadder.sqrMagnitude > 0.001f && Vector3.Dot(flatFwd, toLadder.normalized) > 0.45f;

                if (!_isClimbingLadder)
                {
                    // Only engage ladder when intentionally facing into it and pushing forward (never snag while sprinting past!)
                    if (facingLadder && _input.Move.y > 0.1f)
                        _isClimbingLadder = true;
                }
                else
                {
                    // Dismount smoothly if jumping off, backing onto the ground, or turning away while moving forward
                    if (_input.JumpPressed)
                    {
                        _isClimbingLadder = false;
                        _activeLadder = null;
                        _planarVelocity = -flatFwd * 3.5f;
                        _velocityY = 4.5f;
                    }
                    else if (_cc.isGrounded && _input.Move.y < -0.1f)
                    {
                        _isClimbingLadder = false;
                    }
                    else if (!facingLadder && _input.Move.y > 0.1f)
                    {
                        _isClimbingLadder = false;
                    }
                    else
                    {
                        Vector3 climb = transform.right * (_input.Move.x * 0.6f) + Vector3.up * (_input.Move.y * ladderClimbSpeed);
                        _planarVelocity = Vector3.zero;
                        _velocityY = 0f;
                        _cc.Move(climb * dt);
                        return;
                    }
                }
            }
            else
            {
                _isClimbingLadder = false;
            }

            if (_cc.isGrounded)
                _groundedGraceTimer = 0.09f;
            else
                _groundedGraceTimer = Mathf.Max(0f, _groundedGraceTimer - dt);

            bool grounded = _groundedGraceTimer > 0f;
            if (grounded && _velocityY < 0f)
                _velocityY = -2.5f;

            Vector3 wishDir = transform.right * _input.Move.x + transform.forward * _input.Move.y;
            if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();
            Vector3 targetPlanar = wishDir * moveSpeed;

            float accel = grounded
                ? (wishDir.sqrMagnitude > 0.01f ? groundAcceleration : groundDeceleration)
                : airAcceleration;
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, targetPlanar, accel * dt);

            if (_input.JumpPressed && grounded)
            {
                _velocityY = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _groundedGraceTimer = 0f;
            }

            _velocityY += gravity * dt;

            // Single unified CharacterController.Move call per frame prevents isGrounded & velocity flicker
            Vector3 motion = new Vector3(_planarVelocity.x, _velocityY, _planarVelocity.z);
            CollisionFlags flags = _cc.Move(motion * dt);
            if ((flags & CollisionFlags.Below) != 0)
            {
                _groundedGraceTimer = 0.09f;
                if (_velocityY < -2.5f) _velocityY = -2.5f;
            }
            if ((flags & CollisionFlags.Above) != 0 && _velocityY > 0f)
            {
                _velocityY = 0f;
            }

            // Footstep audio
            if (IsGrounded && _planarVelocity.magnitude > 0.9f)
            {
                float interval = IsSprinting ? 0.34f : (IsCrouching ? 0.62f : 0.46f);
                _stepTimer -= dt;
                if (_stepTimer <= 0f)
                {
                    _stepTimer = interval;
                    if (SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
                    {
                        var clip = AudioBank.Pick(SoundPlayer.Instance.bank.footstepClips);
                        SoundPlayer.Play2D(clip, IsCrouching ? 0.22f : 0.42f, 0.08f);
                    }
                }
            }
            else
            {
                _stepTimer = 0.08f;
            }
        }

        public void ResetVelocity()
        {
            _planarVelocity = Vector3.zero;
            _velocityY = 0f;
            _groundedGraceTimer = 0f;
            _activeLadder = null;
            _isClimbingLadder = false;
        }
    }
}
