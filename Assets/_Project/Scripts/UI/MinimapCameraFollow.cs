using UnityEngine;

namespace CombatStrike.UI
{
    public class MinimapCameraFollow : MonoBehaviour
    {
        public Transform target;
        public float height = 38f;
        public bool rotateWithTarget = true;

        private void LateUpdate()
        {
            if (target == null) return;
            transform.position = new Vector3(target.position.x, height, target.position.z);
            float yaw = rotateWithTarget ? target.eulerAngles.y : 0f;
            transform.rotation = Quaternion.Euler(90f, yaw, 0f);
        }
    }
}
