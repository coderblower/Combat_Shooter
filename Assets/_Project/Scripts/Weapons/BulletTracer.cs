using UnityEngine;

namespace CombatStrike.Weapons
{
    public class BulletTracer : MonoBehaviour
    {
        private LineRenderer _lr;
        private float _life;
        private Color _baseCol;

        public static void Spawn(Vector3 start, Vector3 end, Material mat, Color col)
        {
            var go = new GameObject("BulletTracer");
            var tr = go.AddComponent<BulletTracer>();
            tr.Init(start, end, mat, col);
        }

        private void Init(Vector3 start, Vector3 end, Material mat, Color col)
        {
            _baseCol = col;
            _life = 0.055f;
            _lr = gameObject.AddComponent<LineRenderer>();
            _lr.positionCount = 2;
            _lr.SetPosition(0, start);
            _lr.SetPosition(1, end);
            _lr.startWidth = 0.018f;
            _lr.endWidth = 0.008f;
            _lr.sharedMaterial = mat;
            _lr.startColor = col;
            _lr.endColor = new Color(col.r, col.g, col.b, 0.1f);
            _lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _lr.receiveShadows = false;
        }

        private void Update()
        {
            _life -= Time.deltaTime;
            if (_life <= 0f)
            {
                Destroy(gameObject);
                return;
            }
            float a = Mathf.Clamp01(_life / 0.055f);
            _lr.startColor = new Color(_baseCol.r, _baseCol.g, _baseCol.b, _baseCol.a * a);
        }
    }
}

