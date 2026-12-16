using CombatStrike.Core;
using CombatStrike.Networking;
using CombatStrike.Player;
using UnityEngine;

namespace CombatStrike.Weapons
{
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public class FragGrenade : MonoBehaviour
    {
        public float fuseSeconds = 2.3f;
        public float blastRadius = 7.5f;
        public float maxDamage = 115f;
        public GameObject explosionVfxPrefab;
        public bool remoteVisualOnly;

        private CombatActor _thrower;
        private float _explodeAt;
        private bool _exploded;

        public void Arm(CombatActor thrower, Vector3 velocity)
        {
            _thrower = thrower;
            _explodeAt = Time.time + fuseSeconds;
            var rb = GetComponent<Rigidbody>();
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere * 8f;
        }

        private void Update()
        {
            if (!_exploded && Time.time >= _explodeAt)
            {
                Explode();
            }
        }

        private void Explode()
        {
            _exploded = true;
            Vector3 center = transform.position + Vector3.up * 0.15f;

            if (explosionVfxPrefab != null)
            {
                ObjectPool.Spawn(explosionVfxPrefab, center, Quaternion.identity, 3.0f);
            }

            if (SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
            {
                var clip = AudioBank.Pick(SoundPlayer.Instance.bank.explosionClips);
                SoundPlayer.Play3D(clip, center, 1.0f, 65f);
            }

            int envMask = LayerMask.GetMask("Environment", "Default");
            var snapshot = CombatActor.ActiveActors.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                var actor = snapshot[i];
                if (actor == null || actor.health == null || actor.health.IsDead) continue;
                if (LanSessionManager.IsMultiplayerActive && !actor.isLocalPlayer) continue;

                Vector3 targetPos = actor.GetChestPosition();
                float dist = Vector3.Distance(center, targetPos);
                if (dist > blastRadius) continue;

                // Check wall cover
                if (dist > 0.6f && Physics.Linecast(center, targetPos, envMask, QueryTriggerInteraction.Ignore))
                    continue;

                float falloff = 1f - Mathf.Clamp01(dist / blastRadius);
                float dmg = maxDamage * falloff * falloff;
                if (dmg > 3f)
                {
                    actor.health.TakeDamage(dmg, HitZone.Body, _thrower, "FRAG", center);
                }
            }

            Destroy(gameObject);
        }
    }
}

