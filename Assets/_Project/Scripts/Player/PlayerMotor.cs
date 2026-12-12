using CombatStrike.Core;
using UnityEngine;

namespace CombatStrike.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 5.4f;
        public float sprintSpeed = 7.6f;
        public float crouchSpeed = 3.0f;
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
        private Vector3 _velocity;
        private float _stepTimer;
        private int _ladderContacts;

        public bool IsCrouching { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public bool OnLadder => _ladderContacts > 0;

        public float NormalizedPlanarSpeed
        {
            get
            {
                if (_cc == null) return 0f;
                Vector3 planar = new Vector3(_cc.velocity.x, 0f, _cc.velocity.z);
                return Mathf.Clamp01(planar.magnitude / walkSpeed);
            }
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _input = GetComponent<PlayerInputReader>();
            _health = GetComponent<PlayerHealth>();
        }

        public void EnterLadder() => _ladderContacts++;
        public void ExitLadder() => _ladderContacts = Mathf.Max(0, _ladderContacts - 1);

        private void Update()
        {
            if (_health != null && _health.IsDead) return;
            if (!_cc.enabled) return;

            // Posture update
            IsCrouching = _input.CrouchHeld && !OnLadder;
            float targetH = IsCrouching ? crouchHeight : standHeight;
            _cc.height = Mathf.Lerp(_cc.height, targetH, 14f * Time.deltaTime);
            _cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);

            if (cameraPivot != null)
            {
                float targetEye = IsCrouching ? crouchEyeY : standEyeY;
                Vector3 lp = cameraPivot.localPosition;
                lp.y = Mathf.Lerp(lp.y, targetEye, 14f * Time.deltaTime);
                cameraPivot.localPosition = lp;
            }

            IsSprinting = _input.SprintHeld && !IsCrouching && !_input.AimHeld;
            float moveSpeed = IsCrouching ? crouchSpeed : (IsSprinting ? sprintSpeed : walkSpeed);
            if (_input.AimHeld) moveSpeed *= 0.78f;

            if (OnLadder)
            {
                Vector3 climb = transform.right * (_input.Move.x * 0.6f) + Vector3.up * (_input.Move.y * ladderClimbSpeed);
                if (_input.JumpPressed)
                {
                    _ladderContacts = 0;
                    _velocity = -transform.forward * 3.5f + Vector3.up * 4.5f;
                }
                else
                {
                    _velocity = Vector3.zero;
                    _cc.Move(climb * Time.deltaTime);
                    return;
                }
            }

            bool grounded = _cc.isGrounded;
            if (grounded && _velocity.y < 0f)
                _velocity.y = -2.5f;

            Vector3 dir = transform.right * _input.Move.x + transform.forward * _input.Move.y;
            _cc.Move(dir * (moveSpeed * Time.deltaTime));

            if (_input.JumpPressed && grounded)
            {
                _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }

            _velocity.y += gravity * Time.deltaTime;
            _cc.Move(_velocity * Time.deltaTime);

            // Footstep audio
            if (grounded && _input.Move.sqrMagnitude > 0.12f)
            {
                float interval = IsSprinting ? 0.34f : (IsCrouching ? 0.62f : 0.46f);
                _stepTimer -= Time.deltaTime;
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
            _velocity = Vector3.zero;
            _ladderContacts = 0;
        }
    }
}
