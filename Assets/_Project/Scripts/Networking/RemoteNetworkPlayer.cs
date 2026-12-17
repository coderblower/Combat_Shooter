using System.Collections.Generic;
using CombatStrike.Core;
using CombatStrike.Player;
using CombatStrike.Weapons;
using UnityEngine;

namespace CombatStrike.Networking
{
    /// <summary>
    /// Controls the cloned SWAT humanoid avatar representing the remote real player in 1v1 LAN.
    /// </summary>
    public class RemoteNetworkPlayer : MonoBehaviour
    {
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashFire = Animator.StringToHash("Fire");
        private static readonly int HashReload = Animator.StringToHash("Reload");
        private static readonly int HashDead = Animator.StringToHash("Dead");

        public CombatActor Actor { get; private set; }
        public PlayerHealth Health { get; private set; }

        private Animator _animator;
        private Transform _swatModel;
        private Transform _weaponSocket;
        private Transform _muzzlePoint;
        private Material _tracerMaterial;
        private GameObject _muzzleFlashPrefab;
        private GameObject _wallImpactPrefab;
        private GameObject _bulletDecalPrefab;
        private AudioClip[] _defaultFireClips;

        private readonly Dictionary<string, WeaponConfig> _weaponsById = new Dictionary<string, WeaponConfig>();
        private string _currentWeaponId = "";
        private GameObject _currentWeaponGo;

        private Vector3 _targetPos;
        private float _targetYaw;
        private float _targetSpeed;
        private bool _targetCrouch;
        private bool _isDead;
        private bool _hasInitialState;
        private float _swatBaseLocalY;

        public void InitializeFromClonedBot(
            string peerName,
            Team peerTeam,
            WeaponConfig[] availableWeapons,
            Material tracerMaterial,
            GameObject bulletDecalPrefab)
        {
            Actor = GetComponent<CombatActor>();
            Health = GetComponent<PlayerHealth>();
            _animator = GetComponentInChildren<Animator>(true);
            _swatModel = transform.Find("SwatModel");
            if (_swatModel != null)
                _swatBaseLocalY = _swatModel.localPosition.y;

            _tracerMaterial = tracerMaterial;
            _bulletDecalPrefab = bulletDecalPrefab;

            // Disable and remove AI & NavMesh components immediately so Start() never runs on the clone
            var ai = GetComponent<CombatStrike.AI.TacticalBotAI>();
            if (ai != null)
            {
                ai.enabled = false;
                _muzzleFlashPrefab = ai.muzzleFlashPrefab;
                _defaultFireClips = ai.fireClips;
                Destroy(ai);
            }
            var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null)
            {
                agent.enabled = false;
                Destroy(agent);
            }

            // Kinematic rigidbody ensures trigger events (CTF flags / bases) fire reliably
            var rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            if (Actor != null)
            {
                Actor.displayName = string.IsNullOrEmpty(peerName) ? "OPPONENT" : peerName;
                Actor.team = peerTeam;
                Actor.isLocalPlayer = false;
                Actor.health = Health;
                Actor.kills = 0;
                Actor.deaths = 0;
                Actor.captures = 0;
            }

            if (Health != null)
            {
                foreach (var hb in GetComponentsInChildren<Hitbox>(true))
                {
                    hb.ownerHealth = Health;
                }
            }

            if (availableWeapons != null)
            {
                foreach (var w in availableWeapons)
                {
                    if (w == null) continue;
                    _weaponsById[w.weaponId.ToUpperInvariant()] = w;
                    if (_wallImpactPrefab == null && w.wallImpactPrefab != null)
                        _wallImpactPrefab = w.wallImpactPrefab;
                    if (_muzzleFlashPrefab == null && w.muzzleFlashPrefab != null)
                        _muzzleFlashPrefab = w.muzzleFlashPrefab;
                }
            }

            // Locate existing hand weapon socket from the cloned SWAT rig
            var existingRifle = FindChildRecursive(transform, "EquippedRifle");
            if (existingRifle != null)
            {
                _weaponSocket = existingRifle.parent;
                _currentWeaponGo = existingRifle.gameObject;
                SetLayerRecursive(_currentWeaponGo, 0);
                _muzzlePoint = FindChildRecursive(existingRifle, "MuzzlePoint");
            }
            else
            {
                _weaponSocket = FindChildRecursive(transform, "WeaponSocket");
                if (_weaponSocket == null)
                    _weaponSocket = FindChildRecursive(transform, "RightHandWeaponSocket");
                if (_weaponSocket != null)
                {
                    string defaultId = peerTeam == Team.Red ? "AKM" : "MCX";
                    if (_weaponsById.ContainsKey(defaultId))
                        SwitchWeaponVisual(defaultId);
                    else if (_weaponsById.Count > 0)
                    {
                        foreach (var kv in _weaponsById)
                        {
                            SwitchWeaponVisual(kv.Key);
                            break;
                        }
                    }
                }
            }

            _targetPos = transform.position;
            _targetYaw = transform.eulerAngles.y;
        }

        public void ApplyState(NetPlayerStateMsg s)
        {
            Vector3 newPos = new Vector3(s.x, s.y, s.z);
            if (!_hasInitialState || Vector3.Distance(transform.position, newPos) > 4.5f)
            {
                transform.position = newPos;
                transform.rotation = Quaternion.Euler(0f, s.yaw, 0f);
                _hasInitialState = true;
            }

            _targetPos = newPos;
            _targetYaw = s.yaw;
            _targetSpeed = Mathf.Clamp01(s.spd);
            _targetCrouch = s.crouch;

            if (_isDead != s.dead)
            {
                _isDead = s.dead;
                if (_animator != null)
                    _animator.SetBool(HashDead, _isDead);
                SetHitboxesEnabled(!_isDead);
            }

            if (!string.IsNullOrEmpty(s.wpn) && !string.Equals(_currentWeaponId, s.wpn, System.StringComparison.OrdinalIgnoreCase))
            {
                SwitchWeaponVisual(s.wpn);
            }

            if (Health != null)
            {
                Health.SetNetworkHealth(s.hp, s.arm);
            }
        }

        public void PlayRemoteFire(NetFireMsg msg)
        {
            if (_animator != null && !_isDead)
                _animator.SetTrigger(HashFire);

            Vector3 muzPos = _muzzlePoint != null ? _muzzlePoint.position : new Vector3(msg.mx, msg.my, msg.mz);
            Vector3 endPos = new Vector3(msg.ex, msg.ey, msg.ez);

            WeaponConfig cfg = null;
            if (!string.IsNullOrEmpty(msg.wpn))
                _weaponsById.TryGetValue(msg.wpn.ToUpperInvariant(), out cfg);

            AudioClip[] clips = (cfg != null && cfg.fireClips != null && cfg.fireClips.Length > 0)
                ? cfg.fireClips
                : _defaultFireClips;

            if (clips != null && clips.Length > 0)
                SoundPlayer.Play3D(AudioBank.Pick(clips), muzPos, 0.72f, 52f);

            GameObject flashPrefab = (cfg != null && cfg.muzzleFlashPrefab != null) ? cfg.muzzleFlashPrefab : _muzzleFlashPrefab;
            if (flashPrefab != null)
                ObjectPool.Spawn(flashPrefab, muzPos, transform.rotation, 0.08f);

            if (_tracerMaterial != null)
            {
                Color tc = (Actor != null && Actor.team == Team.Blue)
                    ? new Color(0.55f, 0.85f, 1f, 0.85f)
                    : new Color(1f, 0.65f, 0.35f, 0.85f);
                BulletTracer.Spawn(muzPos, endPos, _tracerMaterial, tc);
            }

            if (msg.env)
            {
                Vector3 normal = new Vector3(msg.nx, msg.ny, msg.nz);
                if (normal.sqrMagnitude < 0.01f) normal = Vector3.up;
                GameObject impactPrefab = (cfg != null && cfg.wallImpactPrefab != null) ? cfg.wallImpactPrefab : _wallImpactPrefab;
                if (impactPrefab != null)
                    ObjectPool.Spawn(impactPrefab, endPos, Quaternion.LookRotation(normal), 1.5f);
                if (_bulletDecalPrefab != null)
                    ObjectPool.Spawn(_bulletDecalPrefab, endPos + normal * 0.012f, Quaternion.LookRotation(-normal), 10f);
            }
        }

        public void PlayRemoteReload()
        {
            if (_animator != null && !_isDead)
                _animator.SetTrigger(HashReload);
        }

        private void SwitchWeaponVisual(string weaponId)
        {
            _currentWeaponId = weaponId;
            if (_weaponSocket == null) return;
            if (!_weaponsById.TryGetValue(weaponId.ToUpperInvariant(), out WeaponConfig cfg) || cfg == null || cfg.modelPrefab == null)
                return;

            if (_currentWeaponGo != null)
                Destroy(_currentWeaponGo);

            _currentWeaponGo = Instantiate(cfg.modelPrefab, _weaponSocket);
            _currentWeaponGo.name = "EquippedRifle_" + cfg.weaponId;
            _currentWeaponGo.transform.localPosition = Vector3.zero;
            _currentWeaponGo.transform.localRotation = Quaternion.identity;

            Transform arms = _currentWeaponGo.transform.Find("TacticalForearms");
            if (arms != null) Destroy(arms.gameObject);

            SetLayerRecursive(_currentWeaponGo, 0);
            _muzzlePoint = FindChildRecursive(_currentWeaponGo.transform, "MuzzlePoint");
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        private void Update()
        {
            if (!_hasInitialState) return;

            transform.position = Vector3.Lerp(transform.position, _targetPos, 18f * Time.deltaTime);
            Quaternion targetRot = Quaternion.Euler(0f, _targetYaw, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 20f * Time.deltaTime);

            if (_swatModel != null)
            {
                float wantY = _swatBaseLocalY + (_targetCrouch && !_isDead ? -0.30f : 0f);
                Vector3 lp = _swatModel.localPosition;
                lp.y = Mathf.Lerp(lp.y, wantY, 14f * Time.deltaTime);
                _swatModel.localPosition = lp;
            }

            if (_animator != null)
                _animator.SetFloat(HashSpeed, _isDead ? 0f : _targetSpeed, 0.10f, Time.deltaTime);
        }

        private void SetHitboxesEnabled(bool active)
        {
            var cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i].GetComponent<Hitbox>() != null)
                    cols[i].enabled = active;
            }
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChildRecursive(parent.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
