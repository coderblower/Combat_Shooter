using UnityEngine;

namespace CombatStrike.Core
{
    public class PooledAutoRelease : MonoBehaviour
    {
        private bool _armed;
        private float _releaseAt;

        public void Arm(float delay)
        {
            _releaseAt = Time.time + Mathf.Max(0.01f, delay);
            _armed = true;
        }

        private void Update()
        {
            if (!_armed) return;
            if (Time.time >= _releaseAt)
            {
                _armed = false;
                ObjectPool.Release(gameObject);
            }
        }

        private void OnDisable()
        {
            // Never allow a deactivated pooled object to stay armed or stuck on a parent
            _armed = false;
        }
    }
}
