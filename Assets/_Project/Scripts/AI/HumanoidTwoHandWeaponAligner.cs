using UnityEngine;

namespace CombatStrike.AI
{
    /// <summary>
    /// Keeps a character's third-person rifle grip locked cleanly in RightHand while aiming through LeftHand during live animations,
    /// and enforces strict in-place horizontal root/hips locking so Mixamo locomotion clips can never drift or snap back on loop.
    /// </summary>
    public class HumanoidTwoHandWeaponAligner : MonoBehaviour
    {
        private static readonly int HashDead = Animator.StringToHash("Dead");

        public Animator animator;
        public Transform weaponSocket;
        private Transform _hips;
        private Transform _rHand;
        private Transform _lHand;
        private bool _hasDeadParam;

        private void Awake()
        {
            CacheBones();
        }

        private void Start()
        {
            CacheBones();
        }

        private void CacheBones()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                if (_hips == null) _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (_rHand == null) _rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (_lHand == null) _lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);

                _hasDeadParam = false;
                if (animator.runtimeAnimatorController != null)
                {
                    foreach (var p in animator.parameters)
                    {
                        if (p.nameHash == HashDead) { _hasDeadParam = true; break; }
                    }
                }
            }
        }

        // Intentionally discard any Animator root-motion delta so NavMeshAgent / RemoteNetworkPlayer owns world movement.
        private void OnAnimatorMove() { }

        public void LockHipsInPlace()
        {
            // Keep SwatModel root horizontally centered under its parent actor (preserve Y for remote crouch offset).
            Vector3 lp = transform.localPosition;
            if (lp.x * lp.x + lp.z * lp.z > 0.000001f)
            {
                lp.x = 0f;
                lp.z = 0f;
                transform.localPosition = lp;
            }

            if (_hips == null && animator != null) CacheBones();
            if (_hips == null || animator == null) return;

            bool isDead = _hasDeadParam && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null && animator.GetBool(HashDead);

            if (!isDead)
            {
                Vector3 hipsInModel = transform.InverseTransformPoint(_hips.position);
                if (hipsInModel.x * hipsInModel.x + hipsInModel.z * hipsInModel.z > 0.0001f)
                {
                    hipsInModel.x = 0f;
                    hipsInModel.z = 0f;
                    _hips.position = transform.TransformPoint(hipsInModel);
                }
            }
        }

        private void LateUpdate()
        {
            LockHipsInPlace();

            if (_rHand == null || weaponSocket == null) return;
            weaponSocket.position = _rHand.position + transform.up * 0.025f;
            if (_lHand != null)
            {
                Vector3 dir = _lHand.position - _rHand.position;
                // Only aim through left hand when it is gripping forward along the handguard (not dropped during reload/death)
                if (dir.sqrMagnitude > 0.015f && Vector3.Dot(dir.normalized, transform.forward) > 0.25f)
                {
                    weaponSocket.rotation = Quaternion.LookRotation(dir.normalized, transform.up);
                    return;
                }
            }
            weaponSocket.rotation = Quaternion.LookRotation(transform.forward, transform.up);
        }
    }
}

