using UnityEngine;

namespace CombatStrike.AI
{
    /// <summary>
    /// Keeps a character's third-person rifle grip locked cleanly in RightHand while aiming through LeftHand during live animations.
    /// </summary>
    public class HumanoidTwoHandWeaponAligner : MonoBehaviour
    {
        public Animator animator;
        public Transform weaponSocket;
        private Transform _rHand;
        private Transform _lHand;

        private void Start()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                _rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                _lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            }
        }

        private void LateUpdate()
        {
            if (_rHand == null || weaponSocket == null) return;
            weaponSocket.position = _rHand.position + transform.up * 0.025f;
            if (_lHand != null)
            {
                Vector3 dir = _lHand.position - _rHand.position;
                if (dir.sqrMagnitude > 0.002f)
                {
                    weaponSocket.rotation = Quaternion.LookRotation(dir.normalized, transform.up);
                    return;
                }
            }
            weaponSocket.rotation = Quaternion.LookRotation(transform.forward, transform.up);
        }
    }
}

