using CombatStrike.Core;
using UnityEngine;

namespace CombatStrike.Player
{
    [DefaultExecutionOrder(-20)]
    public class PlayerLook : MonoBehaviour
    {
        public Transform cameraPivot;
        public Camera worldCamera;
        public float baseFov = 75f;
        public float sprintFovBonus = 4.5f;
        public float maxPitch = 85f;

        private PlayerInputReader _input;
        private PlayerMotor _motor;
        private PlayerHealth _health;

        private float _pitch;
        private Vector2 _recoilOffset;
        private Vector3 _shakeOffset;
        private float _targetAdsFov = 75f;
        private bool _isAds;

        private void Awake()
        {
            _input = GetComponent<PlayerInputReader>();
            _motor = GetComponent<PlayerMotor>();
            _health = GetComponent<PlayerHealth>();
            _targetAdsFov = baseFov;
        }

        public void SetAdsState(bool ads, float adsFov)
        {
            _isAds = ads;
            _targetAdsFov = ads ? adsFov : baseFov;
        }

        public void AddRecoil(float pitchUp, float yawSide)
        {
            _recoilOffset += new Vector2(yawSide, pitchUp);
        }

        public void AddCameraPunch(float pitchKick, float rollKick)
        {
            _shakeOffset += new Vector3(pitchKick, 0f, rollKick);
        }

        private void LateUpdate()
        {
            if (_health != null && _health.IsDead) return;
            if (cameraPivot == null) return;

            float dt = Time.deltaTime;
            float sens = PlayerProfile.Data.mouseSensitivity;
            if (_isAds) sens *= 0.62f;

            Vector2 look = _input != null ? _input.LookDelta * sens : Vector2.zero;
            _pitch = Mathf.Clamp(_pitch - look.y, -maxPitch, maxPitch);
            transform.Rotate(Vector3.up * look.x);

            float recoilT = 1f - Mathf.Exp(-9.5f * dt);
            float shakeT = 1f - Mathf.Exp(-14f * dt);
            _recoilOffset = Vector2.Lerp(_recoilOffset, Vector2.zero, recoilT);
            _shakeOffset = Vector3.Lerp(_shakeOffset, Vector3.zero, shakeT);

            float finalPitch = Mathf.Clamp(_pitch - _recoilOffset.y + _shakeOffset.x, -89f, 89f);
            cameraPivot.localRotation = Quaternion.Euler(finalPitch, _recoilOffset.x, _shakeOffset.z);

            if (worldCamera != null)
            {
                float sprintFactor = (_motor != null && _motor.IsSprinting)
                    ? Mathf.Clamp01(_motor.PlanarSpeed / Mathf.Max(0.1f, _motor.sprintSpeed))
                    : 0f;
                float desiredFov = _isAds
                    ? _targetAdsFov
                    : baseFov + sprintFovBonus * sprintFactor;
                float fovT = 1f - Mathf.Exp(-12f * dt);
                worldCamera.fieldOfView = Mathf.Lerp(worldCamera.fieldOfView, desiredFov, fovT);
            }
        }

        public void SetYawPitch(float yaw, float pitch = 0f)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _pitch = pitch;
            _recoilOffset = Vector2.zero;
            _shakeOffset = Vector3.zero;
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }
    }
}
