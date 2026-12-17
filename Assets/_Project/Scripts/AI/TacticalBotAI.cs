using System.Collections;
using CombatStrike.Core;
using CombatStrike.Modes;
using CombatStrike.Player;
using CombatStrike.Weapons;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace CombatStrike.AI
{
    public enum BotTacticalRole
    {
        FlagAttacker = 0,
        MidFlanker = 1,
        BaseDefender = 2
    }

    [RequireComponent(typeof(NavMeshAgent), typeof(PlayerHealth), typeof(CombatActor))]
    public class TacticalBotAI : MonoBehaviour
    {
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashFire = Animator.StringToHash("Fire");
        private static readonly int HashReload = Animator.StringToHash("Reload");
        private static readonly int HashDead = Animator.StringToHash("Dead");

        [Header("Role & References")]
        public BotTacticalRole role = BotTacticalRole.FlagAttacker;
        public Transform eyePoint;
        public Transform muzzlePoint;
        public Animator animator;
        public GameObject muzzleFlashPrefab;
        public Material tracerMaterial;
        public AudioClip[] fireClips;
        public string weaponDisplayName = "MCX TACTICAL";
        public GameObject equippedWeaponPrefab;

        [Header("Combat Tuning")]
        public float sightRange = 44f;
        public float sightFov = 120f;
        public float engageDistance = 22f;
        public float baseDamage = 13f;
        public float fireInterval = 0.16f;
        public int magCapacity = 28;

        private NavMeshAgent _agent;
        private PlayerHealth _health;
        private CombatActor _actor;

        private CombatActor _currentTarget;
        private float _targetFirstSeenAt;
        private float _nextTargetScanTime;
        private float _nextRepathTime;
        private float _nextFireTime;
        private float _strafeTimer;
        private int _ammoInMag;
        private bool _isReloading;
        private int _waypointIndex;
        private int _botSlotIndex;
        private float _patrolHoldUntil;
        private float _stuckTimer;
        private static int _nextBotSeed;

        // Difficulty-scaled stats
        private float _reactionDelay = 0.35f;
        private float _hitAccuracy = 0.52f;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<PlayerHealth>();
            _actor = GetComponent<CombatActor>();
            _ammoInMag = magCapacity;
            _botSlotIndex = _nextBotSeed++;

            if (_agent != null)
            {
                _agent.radius = 0.30f;
                _agent.avoidancePriority = 20 + ((_botSlotIndex * 9) % 65);
                _agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            }
        }

        private void Start()
        {
            ApplyDifficulty(PlayerProfile.Data.botDifficulty);
            _health.OnKilled += HandleBotKilled;
            _health.OnDamagedFrom += HandleDamagedFrom;

            if (CaptureTheFlagMatch.Instance != null && CaptureTheFlagMatch.Instance.midTacticalWaypoints != null && CaptureTheFlagMatch.Instance.midTacticalWaypoints.Length > 0)
            {
                _waypointIndex = _botSlotIndex % CaptureTheFlagMatch.Instance.midTacticalWaypoints.Length;
            }

            EnsureVisibleWeaponInHand();
        }

        private void EnsureVisibleWeaponInHand()
        {
            Transform sock = FindChildRecursive(transform, "WeaponSocket");
            if (sock == null) sock = FindChildRecursive(transform, "RightHandWeaponSocket");
            if (sock == null && animator != null)
            {
                Transform rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (rHand != null)
                {
                    var sockGo = new GameObject("WeaponSocket");
                    sockGo.transform.SetParent(animator.transform, false);
                    sockGo.transform.position = rHand.position;
                    sock = sockGo.transform;
                    var aligner = animator.GetComponent<HumanoidTwoHandWeaponAligner>();
                    if (aligner == null) aligner = animator.gameObject.AddComponent<HumanoidTwoHandWeaponAligner>();
                    aligner.animator = animator;
                    aligner.weaponSocket = sock;
                }
            }
            if (sock == null) return;

            // If a visible weapon mesh is already attached, just ensure layer & muzzlePoint
            var existingRenderer = sock.GetComponentInChildren<Renderer>(true);
            if (existingRenderer != null)
            {
                SetLayerRecursive(sock.gameObject, 0);
                if (muzzlePoint == null) muzzlePoint = FindChildRecursive(sock, "MuzzlePoint");
                return;
            }

            GameObject prefabToUse = equippedWeaponPrefab;
            if (prefabToUse == null)
            {
                var localWpn = FindAnyObjectByType<FPSWeaponController>();
                if (localWpn != null && localWpn.availableWeapons != null)
                {
                    string wantId = (_actor != null && _actor.team == Team.Red) ? "AKM" : "MCX";
                    for (int i = 0; i < localWpn.availableWeapons.Length; i++)
                    {
                        var w = localWpn.availableWeapons[i];
                        if (w != null && w.modelPrefab != null && string.Equals(w.weaponId, wantId, System.StringComparison.OrdinalIgnoreCase))
                        {
                            prefabToUse = w.modelPrefab;
                            break;
                        }
                    }
                    if (prefabToUse == null)
                    {
                        for (int i = 0; i < localWpn.availableWeapons.Length; i++)
                        {
                            var w = localWpn.availableWeapons[i];
                            if (w != null && w.isPrimary && w.modelPrefab != null)
                            {
                                prefabToUse = w.modelPrefab;
                                break;
                            }
                        }
                    }
                }
            }

            if (prefabToUse == null) return;

            var gun = Instantiate(prefabToUse, sock);
            gun.name = "EquippedRifle";
            gun.transform.localPosition = Vector3.zero;
            gun.transform.localRotation = Quaternion.identity;
            gun.transform.localScale = Vector3.one;

            Transform arms = gun.transform.Find("TacticalForearms");
            if (arms != null) Destroy(arms.gameObject);

            SetLayerRecursive(gun, 0);
            Transform mp = FindChildRecursive(gun.transform, "MuzzlePoint");
            if (mp != null) muzzlePoint = mp;
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent == null) return null;
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChildRecursive(parent.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        private void OnDestroy()
        {
            if (_health != null)
            {
                _health.OnKilled -= HandleBotKilled;
                _health.OnDamagedFrom -= HandleDamagedFrom;
            }
        }

        private void ApplyDifficulty(int diff)
        {
            switch (diff)
            {
                case 0: // Easy
                    _reactionDelay = 0.52f;
                    _hitAccuracy = 0.36f;
                    baseDamage = 10f;
                    break;
                case 2: // Hard
                    _reactionDelay = 0.20f;
                    _hitAccuracy = 0.68f;
                    baseDamage = 16f;
                    break;
                default: // Normal
                    _reactionDelay = 0.34f;
                    _hitAccuracy = 0.50f;
                    baseDamage = 13f;
                    break;
            }
        }

        private void HandleDamagedFrom(Vector3 attackerPos, float dmg)
        {
            if (_health.IsDead) return;
            // Alert turn toward gunfire if no current target
            if (_currentTarget == null)
            {
                Vector3 lookDir = attackerPos - transform.position;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.2f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), 0.45f);
            }
        }

        private void Update()
        {
            var match = CaptureTheFlagMatch.Instance;
            if (match != null && match.Phase != MatchPhase.InProgress)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = true;
                UpdateAnimatorSpeed(0f);
                return;
            }

            if (_health.IsDead)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = true;
                return;
            }

            // Periodic enemy scan
            if (Time.time >= _nextTargetScanTime)
            {
                _nextTargetScanTime = Time.time + 0.16f;
                RefreshEnemyTarget();
            }

            bool carryingEnemyFlag = IsCarryingEnemyFlag(match);

            // Combat engagement
            if (_currentTarget != null && !_isReloading)
            {
                float dist = Vector3.Distance(transform.position, _currentTarget.transform.position);

                // Smoothly aim toward target
                Vector3 flatDir = _currentTarget.transform.position - transform.position;
                flatDir.y = 0f;
                if (flatDir.sqrMagnitude > 0.05f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flatDir), 10f * Time.deltaTime);
                }

                // If carrying enemy flag, keep running home while shooting!
                if (carryingEnemyFlag)
                {
                    NavigateObjective(match, true);
                }
                else if (dist > engageDistance)
                {
                    if (_agent.isOnNavMesh)
                    {
                        _agent.isStopped = false;
                        if (Time.time >= _nextRepathTime)
                        {
                            _nextRepathTime = Time.time + 0.4f;
                            _agent.SetDestination(_currentTarget.transform.position);
                        }
                    }
                }
                else
                {
                    // Tactical combat strafe
                    _strafeTimer -= Time.deltaTime;
                    if (_strafeTimer <= 0f && _agent.isOnNavMesh)
                    {
                        _strafeTimer = Random.Range(0.75f, 1.45f);
                        Vector3 strafe = transform.position + transform.right * (Random.value > 0.5f ? 2.6f : -2.6f);
                        if (NavMesh.SamplePosition(strafe, out NavMeshHit nh, 3.0f, NavMesh.AllAreas))
                        {
                            _agent.isStopped = false;
                            _agent.SetDestination(nh.position);
                        }
                    }
                }

                if (Time.time - _targetFirstSeenAt >= _reactionDelay)
                {
                    TryShootTarget(_currentTarget);
                }
            }
            else
            {
                NavigateObjective(match, carryingEnemyFlag);
            }

            float normSpd = _agent.isOnNavMesh ? Mathf.Clamp01(_agent.velocity.magnitude / Mathf.Max(0.1f, _agent.speed)) : 0f;
            UpdateAnimatorSpeed(normSpd);
        }

        private bool IsCarryingEnemyFlag(CaptureTheFlagMatch match)
        {
            if (match == null) return false;
            CTFFlag enemyFlag = _actor.team == Team.Blue ? match.redFlag : match.blueFlag;
            return enemyFlag != null && enemyFlag.Carrier == _actor;
        }

        private void NavigateObjective(CaptureTheFlagMatch match, bool carryingFlag)
        {
            if (!_agent.isOnNavMesh) return;
            _agent.isStopped = false;

            float forwardSign = (_actor != null && _actor.team == Team.Red) ? -1f : 1f;

            // Anti-stuck lateral step: if blocked by a teammate/crate for >0.55s, sidestep forward instead of turning 180 deg back to spawn
            if (_agent.hasPath && _agent.remainingDistance > 1.4f && _agent.velocity.sqrMagnitude < 0.12f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer > 0.55f)
                {
                    _stuckTimer = 0f;
                    float side = ((_botSlotIndex & 1) == 0) ? 3.2f : -3.2f;
                    Vector3 bypass = transform.position + new Vector3(side, 0f, forwardSign * 4.0f);
                    if (NavMesh.SamplePosition(bypass, out NavMeshHit bHit, 4.5f, NavMesh.AllAreas))
                    {
                        _agent.SetDestination(bHit.position);
                        _nextRepathTime = Time.time + 0.9f;
                        return;
                    }
                }
            }
            else
            {
                _stuckTimer = 0f;
            }

            if (Time.time < _nextRepathTime && _agent.hasPath && _agent.remainingDistance > 1.2f)
                return;

            _nextRepathTime = Time.time + 0.85f;

            if (match == null) return;

            CTFFlag ownFlag = _actor.team == Team.Blue ? match.blueFlag : match.redFlag;
            CTFFlag enemyFlag = _actor.team == Team.Blue ? match.redFlag : match.blueFlag;
            CTFFlagBase ownBase = _actor.team == Team.Blue ? match.blueBase : match.redBase;

            Vector3 goal = transform.position;

            if (carryingFlag && ownBase != null)
            {
                // Sprint straight back to our glowing capture ring!
                goal = ownBase.transform.position;
            }
            else if (ownFlag != null && !ownFlag.IsAtHome && (role == BotTacticalRole.BaseDefender || role == BotTacticalRole.MidFlanker))
            {
                // Recover our stolen/dropped flag!
                goal = ownFlag.Carrier != null ? ownFlag.Carrier.transform.position : ownFlag.transform.position;
            }
            else if (role == BotTacticalRole.FlagAttacker && enemyFlag != null)
            {
                // Push enemy flag via spread lanes (or escort teammate carrying it)
                if (enemyFlag.Carrier != null && enemyFlag.Carrier.team == _actor.team && ownBase != null)
                {
                    goal = ownBase.transform.position + new Vector3(((_botSlotIndex & 1) == 0 ? 3f : -3f), 0f, forwardSign * 3f);
                }
                else
                {
                    // If still in own spawn courtyard, route through distinct mid lane first so teammates fan out cleanly
                    bool inOwnSpawn = (_actor.team == Team.Blue && transform.position.z < -14f)
                        || (_actor.team == Team.Red && transform.position.z > 14f);
                    if (inOwnSpawn && match.midTacticalWaypoints != null && match.midTacticalWaypoints.Length > 0)
                    {
                        Transform laneWp = match.midTacticalWaypoints[_botSlotIndex % match.midTacticalWaypoints.Length];
                        goal = laneWp != null ? laneWp.position : enemyFlag.transform.position;
                    }
                    else
                    {
                        goal = enemyFlag.transform.position;
                    }
                }
            }
            else if (role == BotTacticalRole.BaseDefender && ownBase != null)
            {
                // Guard forward perimeter IN FRONT of home flag base (never wander backward behind flag/spawn!)
                if (!_agent.hasPath || _agent.remainingDistance < 1.5f)
                {
                    if (Time.time < _patrolHoldUntil)
                        return;
                    _patrolHoldUntil = Time.time + Random.Range(2.8f, 4.5f);
                    float guardX = Mathf.Clamp(ownBase.transform.position.x + Random.Range(-4.5f, 9.5f), -22f, 22f);
                    float guardZ = ownBase.transform.position.z + forwardSign * Random.Range(4.0f, 9.0f);
                    goal = new Vector3(guardX, ownBase.transform.position.y, guardZ);
                }
                else return;
            }
            else if (match.midTacticalWaypoints != null && match.midTacticalWaypoints.Length > 0)
            {
                Transform wp = match.midTacticalWaypoints[_waypointIndex % match.midTacticalWaypoints.Length];
                if (wp != null)
                {
                    if (Vector3.Distance(transform.position, wp.position) < 2.8f)
                        _waypointIndex = (_waypointIndex + 1 + (_botSlotIndex % 2)) % match.midTacticalWaypoints.Length;
                    wp = match.midTacticalWaypoints[_waypointIndex];
                    if (wp != null) goal = wp.position;
                }
            }

            if (NavMesh.SamplePosition(goal, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                _agent.SetDestination(hit.position);
        }

        private void RefreshEnemyTarget()
        {
            if (_currentTarget != null)
            {
                if (_currentTarget.health == null || _currentTarget.health.IsDead || !HasLineOfSight(_currentTarget))
                    _currentTarget = null;
            }

            if (_currentTarget != null) return;

            CombatActor best = null;
            float bestDist = sightRange;

            for (int i = 0; i < CombatActor.ActiveActors.Count; i++)
            {
                var candidate = CombatActor.ActiveActors[i];
                if (candidate == null || candidate == _actor || candidate.team == _actor.team) continue;
                if (candidate.health == null || candidate.health.IsDead) continue;

                float d = Vector3.Distance(transform.position, candidate.transform.position);
                if (d > bestDist) continue;

                Vector3 eyePos = eyePoint != null ? eyePoint.position : transform.position + Vector3.up * 1.55f;
                Vector3 toEnemy = candidate.GetChestPosition() - eyePos;
                if (d > 6f && Vector3.Angle(transform.forward, toEnemy) > sightFov * 0.5f)
                    continue;

                if (HasLineOfSight(candidate))
                {
                    bestDist = d;
                    best = candidate;
                }
            }

            if (best != null)
            {
                _currentTarget = best;
                _targetFirstSeenAt = Time.time;
            }
        }

        private bool HasLineOfSight(CombatActor target)
        {
            Vector3 origin = eyePoint != null ? eyePoint.position : transform.position + Vector3.up * 1.55f;
            Vector3 dest = target.GetChestPosition();
            Vector3 dir = dest - origin;
            float dist = dir.magnitude;
            if (dist > sightRange) return false;

            int envMask = LayerMask.GetMask("Environment", "Default");
            return !Physics.Raycast(origin, dir.normalized, dist, envMask, QueryTriggerInteraction.Ignore);
        }

        private void TryShootTarget(CombatActor target)
        {
            if (Time.time < _nextFireTime || _isReloading) return;

            if (_ammoInMag <= 0)
            {
                StartCoroutine(ReloadRoutine());
                return;
            }

            _nextFireTime = Time.time + fireInterval + Random.Range(0f, 0.06f);
            _ammoInMag--;

            if (animator != null)
                animator.SetTrigger(HashFire);

            Vector3 muzPos = muzzlePoint != null ? muzzlePoint.position : transform.position + Vector3.up * 1.38f + transform.forward * 0.55f;
            SoundPlayer.Play3D(AudioBank.Pick(fireClips), muzPos, 0.62f, 45f);

            if (muzzleFlashPrefab != null)
                ObjectPool.Spawn(muzzleFlashPrefab, muzPos, transform.rotation, 0.08f);

            float dist = Vector3.Distance(muzPos, target.GetChestPosition());
            float distPenalty = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(dist / sightRange));
            bool hits = Random.value <= (_hitAccuracy * distPenalty);

            Vector3 tracerEnd;
            if (hits)
            {
                HitZone zone = Random.value < 0.11f ? HitZone.Head : HitZone.Body;
                tracerEnd = target.GetChestPosition() + (zone == HitZone.Head ? Vector3.up * 0.32f : Random.insideUnitSphere * 0.14f);
                target.health.TakeDamage(baseDamage, zone, _actor, weaponDisplayName, tracerEnd);
            }
            else
            {
                tracerEnd = target.GetChestPosition() + new Vector3(Random.Range(-0.85f, 0.85f), Random.Range(-0.5f, 0.7f), Random.Range(-0.85f, 0.85f));
            }

            if (tracerMaterial != null)
            {
                Color tc = _actor.team == Team.Blue ? new Color(0.55f, 0.85f, 1f, 0.75f) : new Color(1f, 0.65f, 0.35f, 0.8f);
                BulletTracer.Spawn(muzPos, tracerEnd, tracerMaterial, tc);
            }
        }

        private IEnumerator ReloadRoutine()
        {
            _isReloading = true;
            if (animator != null) animator.SetTrigger(HashReload);
            yield return new WaitForSeconds(2.1f);
            _ammoInMag = magCapacity;
            _isReloading = false;
        }

        private void HandleBotKilled(CombatActor victim, CombatActor killer, string weapon, bool hs)
        {
            StopAllCoroutines();
            _isReloading = false;
            _currentTarget = null;
            if (_agent.isOnNavMesh) _agent.isStopped = true;

            if (animator != null)
                animator.SetBool(HashDead, true);

            SetHitboxesEnabled(false);
            StartCoroutine(RespawnBotRoutine());
        }

        private IEnumerator RespawnBotRoutine()
        {
            float delay = CaptureTheFlagMatch.Instance != null ? CaptureTheFlagMatch.Instance.respawnDelay : 3.2f;
            yield return new WaitForSeconds(delay);

            if (CaptureTheFlagMatch.Instance != null && CaptureTheFlagMatch.Instance.Phase == MatchPhase.Ended)
                yield break;

            Transform sp = CaptureTheFlagMatch.Instance != null
                ? CaptureTheFlagMatch.Instance.ChooseSafestSpawnPoint(_actor.team)
                : transform;

            if (_agent != null) _agent.enabled = false;
            _health.RespawnAt(sp.position, sp.rotation, 1.5f);
            if (_agent != null)
            {
                _agent.enabled = true;
                if (_agent.isOnNavMesh) _agent.Warp(sp.position);
            }

            _ammoInMag = magCapacity;
            if (animator != null)
                animator.SetBool(HashDead, false);

            SetHitboxesEnabled(true);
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

        private void UpdateAnimatorSpeed(float speed01)
        {
            if (animator != null)
                animator.SetFloat(HashSpeed, speed01, 0.12f, Time.deltaTime);
        }
    }
}
