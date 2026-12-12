using CombatStrike.Core;
using UnityEngine;

namespace CombatStrike.Player
{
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

            float sens = PlayerProfile.Data.mouseSensitivity;
            if (_isAds) sens *= 0.62f;

            Vector2 look = _input != null ? _input.LookDelta * sens : Vector2.zero;
            _pitch = Mathf.Clamp(_pitch - look.y, -maxPitch, maxPitch);
            transform.Rotate(Vector3.up * look.x);

            _recoilOffset = Vector2.Lerp(_recoilOffset, Vector2.zero, 9.5f * Time.deltaTime);
            _shakeOffset = Vector3.Lerp(_shakeOffset, Vector3.zero, 14f * Time.deltaTime);

            float finalPitch = Mathf.Clamp(_pitch - _recoilOffset.y + _shakeOffset.x, -89f, 89f);
            cameraPivot.localRotation = Quaternion.Euler(finalPitch, _recoilOffset.x, _shakeOffset.z);

            if (worldCamera != null)
            {
                float desiredFov = _isAds
                    ? _targetAdsFov
                    : baseFov + (_motor != null && _motor.IsSprinting ? sprintFovBonus : 0f);
                worldCamera.fieldOfView = Mathf.Lerp(worldCamera.fieldOfView, desiredFov, 12f * Time.deltaTime);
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
