using System.Collections;
using UnityEngine;

namespace CombatStrike.Core
{
    public class PooledAutoRelease : MonoBehaviour
    {
        private Coroutine _routine;

        public void Arm(float delay)
        {
            if (_routine != null) StopCoroutine(_routine);
            if (gameObject.activeInHierarchy)
                _routine = StartCoroutine(ReleaseAfter(delay));
        }

        private IEnumerator ReleaseAfter(float delay)
        {
            yield return new WaitForSeconds(delay);
            _routine = null;
            ObjectPool.Release(gameObject);
        }
    }
}
