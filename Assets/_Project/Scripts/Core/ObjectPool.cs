using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CombatStrike.Core
{
    public static class ObjectPool
    {
        private static readonly Dictionary<GameObject, Queue<GameObject>> _pools = new Dictionary<GameObject, Queue<GameObject>>();
        private static readonly Dictionary<GameObject, GameObject> _instanceToPrefab = new Dictionary<GameObject, GameObject>();
        private static bool _hooked;

        private static void EnsureSceneHook()
        {
            if (_hooked) return;
            _hooked = true;
            SceneManager.sceneUnloaded += _ => ClearAll();
        }

        public static void ClearAll()
        {
            _pools.Clear();
            _instanceToPrefab.Clear();
        }

        public static GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot, float lifetime = 0f, Transform parent = null)
        {
            if (prefab == null) return null;
            EnsureSceneHook();

            if (!_pools.TryGetValue(prefab, out var q))
            {
                q = new Queue<GameObject>();
                _pools[prefab] = q;
            }

            GameObject go = null;
            while (q.Count > 0 && go == null)
            {
                go = q.Dequeue();
            }

            if (go == null)
            {
                go = Object.Instantiate(prefab, pos, rot, parent);
            }
            else
            {
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, rot);
                go.SetActive(true);
            }

            _instanceToPrefab[go] = prefab;
            SetLayerRecursive(go, prefab.layer);

            // Restart particle systems cleanly
            var particles = go.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
            {
                particles[i].Clear(true);
                particles[i].Play(true);
            }

            if (lifetime > 0f)
            {
                var rel = go.GetComponent<PooledAutoRelease>();
                if (rel == null) rel = go.AddComponent<PooledAutoRelease>();
                rel.Arm(lifetime);
            }

            return go;
        }

        public static void Release(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            go.transform.SetParent(null, false);
            if (_instanceToPrefab.TryGetValue(go, out var prefab) && prefab != null)
            {
                if (!_pools.TryGetValue(prefab, out var q))
                {
                    q = new Queue<GameObject>();
                    _pools[prefab] = q;
                }
                q.Enqueue(go);
            }
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }
    }
}
