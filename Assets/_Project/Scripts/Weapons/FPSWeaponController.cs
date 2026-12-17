using System;
using System.Collections;
using CombatStrike.Core;
using CombatStrike.Networking;
using CombatStrike.Player;
using UnityEngine;

namespace CombatStrike.Weapons
{
    public class WeaponRuntimeSlot
    {
        public WeaponConfig config;
        public GameObject viewObject;
        public Transform muzzlePoint;
        public GameObject muzzleFlashGo;
        public Light muzzleLight;
        public Vector3 computedAdsLocalPos;
        public int mag;
        public int reserve;
    }

    [DefaultExecutionOrder(10)]
    public class FPSWeaponController : MonoBehaviour
    {
        [Header("References")]
        public Camera worldCamera;
        public Transform weaponPivot;
        public FragGrenade grenadePrefab;
        public GameObject bulletDecalPrefab;
        public Material tracerMaterial;

        [Header("Loadout")]
        public WeaponConfig[] availableWeapons;
        public int maxGrenadesPerLife = 2;

        private PlayerInputReader _input;
        private PlayerMotor _motor;
        private PlayerLook _look;
        private PlayerHealth _health;
        private CombatActor _actor;

        private readonly WeaponRuntimeSlot[] _slots = new WeaponRuntimeSlot[2];
        private int _activeIndex;
        private bool _isReloading;
        private float _reloadProgress;
        private float _equipAlpha = 1f;
        private float _nextFireTime;
        private float _currentSpread;
        private int _shotStreak;
        private float _lastShotTime;
        private float _muzzleFlashTimer;
        private float _nextGrenadeTime;
        private float _bobPhase;
        private float _adsBlend;

        private Vector3 _recoilPosKick;
        private Vector3 _recoilRotKick;
        private Vector3 _swayPos;

        public int ActiveSlotIndex => _activeIndex;
        public WeaponRuntimeSlot ActiveSlot => _slots[_activeIndex];
        public WeaponRuntimeSlot PrimarySlot => _slots[0];
        public WeaponRuntimeSlot SecondarySlot => _slots[1];
        public bool IsReloading => _isReloading;
        public bool IsAiming { get; private set; }
        public float CurrentSpread => _currentSpread;
        public int GrenadesLeft { get; private set; }

        public event Action<int, int, bool> OnAmmoChanged; // mag, reserve, reloading
        public event Action<int, WeaponConfig, WeaponConfig> OnSlotChanged; // activeIdx, slot0, slot1
        public event Action<int> OnGrenadesChanged;
        public event Action<Vector3, Vector3, Vector3, bool, string> OnLocalWeaponFired;
        public event Action OnLocalReloadStarted;
        public event Action<Vector3, Vector3> OnLocalGrenadeThrown;
        public static event Action<bool> OnLocalHitConfirmed; // true = headshot

        private void Awake()
        {
            _input = GetComponent<PlayerInputReader>();
            _motor = GetComponent<PlayerMotor>();
            _look = GetComponent<PlayerLook>();
            _health = GetComponent<PlayerHealth>();
            _actor = GetComponent<CombatActor>();
        }

        private void Start()
        {
            BuildLoadoutFromProfile();
            if (_health != null)
            {
                _health.OnStatsChanged += HandleHealthChanged;
            }
        }

        private void OnDestroy()
        {
            if (_health != null)
                _health.OnStatsChanged -= HandleHealthChanged;
        }

        private void HandleHealthChanged(int hp, int armor)
        {
            if (hp <= 0)
            {
                HideAllMuzzleFlashes();
            }
            if (weaponPivot != null)
                weaponPivot.gameObject.SetActive(hp > 0);
        }

        private void HideAllMuzzleFlashes()
        {
            _muzzleFlashTimer = 0f;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] == null) continue;
                if (_slots[i].muzzleFlashGo != null)
                    _slots[i].muzzleFlashGo.SetActive(false);
                if (_slots[i].muzzleLight != null)
                    _slots[i].muzzleLight.enabled = false;
            }
        }

        public void BuildLoadoutFromProfile()
        {
            if (weaponPivot == null) return;

            for (int i = weaponPivot.childCount - 1; i >= 0; i--)
            {
                Destroy(weaponPivot.GetChild(i).gameObject);
            }

            string primId = PlayerProfile.Data.equippedPrimary;
            WeaponConfig primCfg = FindWeaponConfig(primId, true);
            WeaponConfig secCfg = FindWeaponConfig("HANDGUN", false);

            _slots[0] = CreateSlotInstance(primCfg, "Slot0_Primary");
            _slots[1] = CreateSlotInstance(secCfg, "Slot1_Secondary");

            GrenadesLeft = maxGrenadesPerLife;
            OnGrenadesChanged?.Invoke(GrenadesLeft);

            EquipSlot(0, true);
        }

        public void RefillAllAmmoOnRespawn()
        {
            StopAllCoroutines();
            _isReloading = false;
            HideAllMuzzleFlashes();
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] != null && _slots[i].config != null)
                {
                    _slots[i].mag = _slots[i].config.magazineSize;
                    _slots[i].reserve = _slots[i].config.reserveAmmo;
                }
            }
            GrenadesLeft = maxGrenadesPerLife;
            OnGrenadesChanged?.Invoke(GrenadesLeft);
            EquipSlot(0, true);
        }

        private WeaponConfig FindWeaponConfig(string id, bool wantPrimary)
        {
            if (availableWeapons == null || availableWeapons.Length == 0) return null;
            foreach (var w in availableWeapons)
            {
                if (w != null && string.Equals(w.weaponId, id, StringComparison.OrdinalIgnoreCase))
                    return w;
            }
            foreach (var w in availableWeapons)
            {
                if (w != null && w.isPrimary == wantPrimary)
                    return w;
            }
            return availableWeapons[0];
        }

        private WeaponRuntimeSlot CreateSlotInstance(WeaponConfig cfg, string slotName)
        {
            if (cfg == null) return null;
            var slot = new WeaponRuntimeSlot
            {
                config = cfg,
                mag = cfg.magazineSize,
                reserve = cfg.reserveAmmo
            };

            GameObject root = new GameObject(slotName);
            root.transform.SetParent(weaponPivot, false);

            Transform adsSightPoint = null;
            if (cfg.modelPrefab != null)
            {
                GameObject model = Instantiate(cfg.modelPrefab, root.transform);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.Euler(cfg.modelLocalEuler);
                Transform mp = FindChildRecursive(model.transform, "MuzzlePoint");
                slot.muzzlePoint = mp;
                adsSightPoint = FindChildRecursive(model.transform, "AdsSightPoint");
            }

            if (slot.muzzlePoint == null)
            {
                GameObject mpObj = new GameObject("MuzzlePoint");
                mpObj.transform.SetParent(root.transform, false);
                mpObj.transform.localPosition = new Vector3(0f, 0.04f, cfg.isPrimary ? 0.56f : 0.22f);
                slot.muzzlePoint = mpObj.transform;
            }

            // Dedicated per-slot muzzle flash (starts OFF, never pooled/shared with bots, never gets stuck!)
            if (cfg.muzzleFlashPrefab != null)
            {
                GameObject flashGo = Instantiate(cfg.muzzleFlashPrefab, slot.muzzlePoint);
                flashGo.name = "LocalMuzzleFlash";
                flashGo.transform.localPosition = Vector3.zero;
                flashGo.transform.localRotation = Quaternion.identity;
                flashGo.transform.localScale = Vector3.one * 0.85f;
                flashGo.SetActive(false);
                slot.muzzleFlashGo = flashGo;
            }

            // Short flash light
            GameObject lightGo = new GameObject("MuzzleFlashLight");
            lightGo.transform.SetParent(slot.muzzlePoint, false);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.78f, 0.35f);
            l.range = 4.5f;
            l.intensity = 3.2f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            slot.muzzleLight = l;

            // Compute exact ADS local position from AdsSightPoint so the camera looks cleanly through the optic window
            if (adsSightPoint != null)
            {
                Vector3 sightInRoot = root.transform.InverseTransformPoint(adsSightPoint.position);
                float eyeReliefZ = cfg.isPrimary ? 0.33f : 0.36f;
                slot.computedAdsLocalPos = new Vector3(-sightInRoot.x, -sightInRoot.y, eyeReliefZ - sightInRoot.z);
            }
            else
            {
                slot.computedAdsLocalPos = cfg.adsLocalPos;
            }

            SetLayerRecursive(root, LayerMask.NameToLayer("ViewModel"));
            root.transform.localPosition = cfg.hipLocalPos;
            root.transform.localRotation = Quaternion.identity;
            slot.viewObject = root;
            return slot;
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

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (layer < 0) return;
            go.layer = layer;
            foreach (Transform t in go.transform)
                SetLayerRecursive(t.gameObject, layer);
        }

        public void EquipSlot(int index, bool force = false)
        {
            index = Mathf.Clamp(index, 0, _slots.Length - 1);
            if (!force && index == _activeIndex) return;
            if (_slots[index] == null || _slots[index].config == null) return;

            StopAllCoroutines();
            _isReloading = false;
            _reloadProgress = 0f;
            HideAllMuzzleFlashes();
            _activeIndex = index;
            _equipAlpha = 0f;
            _shotStreak = 0;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i]?.viewObject != null)
                    _slots[i].viewObject.SetActive(i == _activeIndex);
            }

            if (SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
                SoundPlayer.Play2D(SoundPlayer.Instance.bank.weaponDrawClip, 0.45f, 0.04f);

            OnSlotChanged?.Invoke(_activeIndex, _slots[0]?.config, _slots[1]?.config);
            NotifyAmmo();
        }

        private void Update()
        {
            if (_health != null && _health.IsDead) return;
            var slot = ActiveSlot;
            if (slot == null || slot.config == null) return;

            // Muzzle flash VFX & light decay (guaranteed off when not firing)
            if (_muzzleFlashTimer > 0f)
            {
                _muzzleFlashTimer -= Time.deltaTime;
                if (_muzzleFlashTimer <= 0f)
                {
                    if (slot.muzzleFlashGo != null) slot.muzzleFlashGo.SetActive(false);
                    if (slot.muzzleLight != null) slot.muzzleLight.enabled = false;
                }
            }
            else
            {
                if (slot.muzzleFlashGo != null && slot.muzzleFlashGo.activeSelf)
                    slot.muzzleFlashGo.SetActive(false);
                if (slot.muzzleLight != null && slot.muzzleLight.enabled)
                    slot.muzzleLight.enabled = false;
            }

            // Weapon switching
            if (_input.Slot1Pressed) EquipSlot(0);
            else if (_input.Slot2Pressed) EquipSlot(1);
            else if (Mathf.Abs(_input.ScrollY) > 0.15f) EquipSlot(1 - _activeIndex);

            // Grenade throw [G]
            if (_input.GrenadePressed && GrenadesLeft > 0 && Time.time >= _nextGrenadeTime)
            {
                ThrowGrenade();
            }

            // ADS
            bool wantAds = _input.AimHeld && !_isReloading && _equipAlpha > 0.85f;
            if (wantAds && !IsAiming && SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
                SoundPlayer.Play2D(SoundPlayer.Instance.bank.aimInClip, 0.35f, 0.03f);
            IsAiming = wantAds;
            if (_look != null)
                _look.SetAdsState(IsAiming, slot.config.adsFov);

            // Dynamic accuracy & spread recovery
            float baseSpread = IsAiming ? slot.config.adsSpread : slot.config.hipSpread;
            if (_motor != null)
            {
                if (!_motor.IsGrounded) baseSpread += slot.config.airSpreadBonus;
                else baseSpread += slot.config.moveSpreadBonus * _motor.NormalizedPlanarSpeed;
                if (_motor.IsCrouching) baseSpread *= 0.65f;
            }
            _currentSpread = Mathf.MoveTowards(_currentSpread, baseSpread, slot.config.spreadRecovery * Time.deltaTime);

            if (Time.time - _lastShotTime > 0.36f)
                _shotStreak = 0;

            // Equip raise transition
            if (Time.deltaTime <= 0.0001f) _equipAlpha = 1f;
            else _equipAlpha = Mathf.MoveTowards(_equipAlpha, 1f, 4.5f * Time.deltaTime);

            // Manual Reload [R]
            if (_input.ReloadPressed && !_isReloading && slot.mag < slot.config.magazineSize && slot.reserve > 0)
            {
                StartCoroutine(ReloadRoutine(slot));
            }

            // Firing
            if (!_isReloading && _equipAlpha > 0.88f)
            {
                bool trigger = slot.config.fireMode == WeaponFireMode.Auto ? _input.FireHeld : _input.FirePressed;
                if (trigger && Time.time >= _nextFireTime)
                {
                    if (slot.mag <= 0)
                    {
                        SoundPlayer.Play2D(slot.config.emptyClip, 0.6f, 0.03f);
                        _nextFireTime = Time.time + 0.25f;
                        if (slot.reserve > 0)
                            StartCoroutine(ReloadRoutine(slot));
                    }
                    else
                    {
                        FireShot(slot);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (_health != null && _health.IsDead) return;
            var slot = ActiveSlot;
            if (slot == null || slot.config == null) return;
            UpdateViewModelPose(slot);
        }

        private void FireShot(WeaponRuntimeSlot slot)
        {
            var cfg = slot.config;
            _nextFireTime = Time.time + (60f / Mathf.Max(60f, cfg.roundsPerMinute));
            _lastShotTime = Time.time;

            slot.mag--;
            NotifyAmmo();

            // Compute ray direction with spread
            float spread = _currentSpread;
            _currentSpread = Mathf.Min(cfg.maxSpread, _currentSpread + cfg.spreadPerShot);

            Transform camT = worldCamera.transform;
            Vector3 dir = camT.forward;
            if (spread > 0.001f)
            {
                float rx = UnityEngine.Random.Range(-spread, spread);
                float ry = UnityEngine.Random.Range(-spread, spread);
                dir = Quaternion.AngleAxis(rx, camT.up) * Quaternion.AngleAxis(ry, camT.right) * dir;
            }

            int mask = ~LayerMask.GetMask("Player", "ViewModel", "Minimap", "Ignore Raycast", "Pickup");
            Vector3 endPoint = camT.position + dir * cfg.range;
            Vector3 hitNormal = Vector3.up;
            bool hitEnvironment = false;

            if (Physics.Raycast(camT.position, dir, out RaycastHit hit, cfg.range, mask, QueryTriggerInteraction.Ignore))
            {
                endPoint = hit.point;
                hitNormal = hit.normal;
                var hb = hit.collider.GetComponent<Hitbox>();
                if (hb == null) hb = hit.collider.GetComponentInParent<Hitbox>();

                if (hb != null && hb.ownerHealth != null && hb.ownerHealth != _health)
                {
                    float dist01 = Mathf.Clamp01(hit.distance / cfg.range);
                    float falloff = Mathf.Lerp(1f, 0.65f, dist01);
                    bool willHitEnemy = hb.ownerHealth.ActorTeam != (_actor != null ? _actor.team : Team.Blue);

                    if (LanSessionManager.IsMultiplayerActive && hb.ownerHealth.Actor != null && !hb.ownerHealth.Actor.isLocalPlayer)
                    {
                        if (willHitEnemy && !hb.ownerHealth.IsDead)
                        {
                            LanSessionManager.Instance.ReportDamageDealtToRemote(cfg.damage * falloff, hb.zone, cfg.displayName, hit.point);
                        }
                    }
                    else
                    {
                        hb.ownerHealth.TakeDamage(cfg.damage * falloff, hb.zone, _actor, cfg.displayName, hit.point);
                    }

                    if (willHitEnemy)
                    {
                        bool hs = hb.zone == HitZone.Head;
                        OnLocalHitConfirmed?.Invoke(hs);
                        if (SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
                        {
                            SoundPlayer.Play2D(hs ? SoundPlayer.Instance.bank.headshotClip : SoundPlayer.Instance.bank.hitmarkerClip, hs ? 0.85f : 0.65f, 0.02f);
                        }
                        if (cfg.bloodImpactPrefab != null)
                            ObjectPool.Spawn(cfg.bloodImpactPrefab, hit.point, Quaternion.LookRotation(hit.normal), 1.2f);
                    }
                }
                else
                {
                    hitEnvironment = true;
                    if (cfg.wallImpactPrefab != null)
                        ObjectPool.Spawn(cfg.wallImpactPrefab, hit.point, Quaternion.LookRotation(hit.normal), 1.6f);

                    if (bulletDecalPrefab != null)
                        ObjectPool.Spawn(bulletDecalPrefab, hit.point + hit.normal * 0.012f, Quaternion.LookRotation(-hit.normal), 10f);

                    if (SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
                        SoundPlayer.Play3D(AudioBank.Pick(SoundPlayer.Instance.bank.bulletImpactClips), hit.point, 0.55f, 25f);
                }
            }

            Vector3 muzPos = slot.muzzlePoint != null ? slot.muzzlePoint.position : camT.position + camT.forward * 0.5f;
            OnLocalWeaponFired?.Invoke(muzPos, endPoint, hitNormal, hitEnvironment, cfg.weaponId);

            // Tracer streak from muzzle to hit point
            if (slot.muzzlePoint != null && tracerMaterial != null)
            {
                BulletTracer.Spawn(slot.muzzlePoint.position, endPoint, tracerMaterial, new Color(1f, 0.86f, 0.42f, 0.9f));
            }

            // Dedicated muzzle flash VFX & light (ONLY visible during active shot)
            if (slot.muzzleFlashGo != null)
            {
                slot.muzzleFlashGo.transform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                slot.muzzleFlashGo.SetActive(true);
            }
            if (slot.muzzleLight != null)
            {
                slot.muzzleLight.enabled = true;
            }
            _muzzleFlashTimer = 0.045f;

            // Gunshot audio
            SoundPlayer.Play2D(AudioBank.Pick(cfg.fireClips), 0.88f, 0.04f);

            // Camera & viewmodel recoil
            Vector2 pat;
            if (cfg.recoilPattern != null && cfg.recoilPattern.Length > 0)
                pat = cfg.recoilPattern[_shotStreak % cfg.recoilPattern.Length];
            else
                pat = new Vector2(UnityEngine.Random.Range(-cfg.recoilSide, cfg.recoilSide), cfg.recoilUp);

            if (IsAiming) pat *= 0.72f;
            _look?.AddRecoil(pat.y, pat.x);
            _shotStreak++;

            _recoilPosKick += new Vector3(UnityEngine.Random.Range(-0.004f, 0.004f), 0.006f, -0.042f);
            _recoilRotKick += new Vector3(-3.4f, UnityEngine.Random.Range(-0.9f, 0.9f), UnityEngine.Random.Range(-1.2f, 1.2f));

            // Automatic tilt-up reload when magazine reaches 0 (matches 00:31 in video!)
            if (slot.mag == 0 && slot.reserve > 0)
            {
                StartCoroutine(ReloadRoutine(slot));
            }
        }

        private IEnumerator ReloadRoutine(WeaponRuntimeSlot slot)
        {
            _isReloading = true;
            _reloadProgress = 0f;
            NotifyAmmo();
            OnLocalReloadStarted?.Invoke();

            SoundPlayer.Play2D(slot.config.reloadClip, 0.8f, 0.02f);

            float dur = Mathf.Max(0.5f, slot.config.reloadDuration);
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                _reloadProgress = Mathf.Clamp01(elapsed / dur);
                yield return null;
            }

            int needed = slot.config.magazineSize - slot.mag;
            int taken = Mathf.Min(needed, slot.reserve);
            slot.mag += taken;
            slot.reserve -= taken;

            _isReloading = false;
            _reloadProgress = 0f;
            NotifyAmmo();
        }

        private void ThrowGrenade()
        {
            if (grenadePrefab == null || worldCamera == null) return;
            _nextGrenadeTime = Time.time + 1.1f;
            GrenadesLeft--;
            OnGrenadesChanged?.Invoke(GrenadesLeft);

            Vector3 spawnPos = worldCamera.transform.position + worldCamera.transform.forward * 0.65f + worldCamera.transform.right * 0.18f - Vector3.up * 0.1f;
            Vector3 throwVel = worldCamera.transform.forward * 16.5f + Vector3.up * 3.4f;

            FragGrenade g = Instantiate(grenadePrefab, spawnPos, Quaternion.identity);
            g.Arm(_actor, throwVel);
            OnLocalGrenadeThrown?.Invoke(spawnPos, throwVel);

            _recoilRotKick += new Vector3(8f, -6f, 0f);
        }

        private void UpdateViewModelPose(WeaponRuntimeSlot slot)
        {
            if (slot.viewObject == null) return;
            var cfg = slot.config;
            float dt = Time.deltaTime;

            float adsT = dt <= 0.0001f ? 1f : (1f - Mathf.Exp(-14f * dt));
            _adsBlend = Mathf.Lerp(_adsBlend, IsAiming ? 1f : 0f, adsT);
            Vector3 basePos = Vector3.Lerp(cfg.hipLocalPos, slot.computedAdsLocalPos, _adsBlend);

            // Look sway (frame-rate independent)
            Vector2 look = _input != null ? _input.LookDelta : Vector2.zero;
            float swayScale = Mathf.Lerp(1f, 0.25f, _adsBlend);
            Vector3 targetSway = new Vector3(
                Mathf.Clamp(-look.x * 0.0011f * swayScale, -0.032f, 0.032f),
                Mathf.Clamp(-look.y * 0.0011f * swayScale, -0.032f, 0.032f),
                0f);
            float swayT = dt <= 0.0001f ? 1f : (1f - Mathf.Exp(-10f * dt));
            _swayPos = Vector3.Lerp(_swayPos, targetSway, swayT);

            // Smooth continuous-phase movement bob (never phase-jumps when toggling sprint!)
            Vector3 bob = Vector3.zero;
            if (_motor != null && _motor.IsGrounded && _motor.NormalizedPlanarSpeed > 0.05f)
            {
                float spd = _motor.IsSprinting ? 11.5f : 8.4f;
                _bobPhase += dt * spd;
                float moveFactor = _motor.NormalizedPlanarSpeed;
                float amp = Mathf.Lerp(_motor.IsSprinting ? 0.013f : 0.008f, 0.0015f, _adsBlend) * moveFactor;
                bob = new Vector3(Mathf.Cos(_bobPhase * 0.5f) * amp, Mathf.Sin(_bobPhase) * amp * 0.85f, 0f);
            }

            // Recoil recovery (frame-rate independent)
            float recPosT = dt <= 0.0001f ? 1f : (1f - Mathf.Exp(-16f * dt));
            float recRotT = dt <= 0.0001f ? 1f : (1f - Mathf.Exp(-14f * dt));
            _recoilPosKick = Vector3.Lerp(_recoilPosKick, Vector3.zero, recPosT);
            _recoilRotKick = Vector3.Lerp(_recoilRotKick, Vector3.zero, recRotT);

            // Equip drop offset
            float equipDrop = (1f - Mathf.SmoothStep(0f, 1f, _equipAlpha));
            Vector3 equipPos = new Vector3(0f, -0.26f * equipDrop, -0.08f * equipDrop);
            Vector3 equipRot = new Vector3(28f * equipDrop, 0f, 0f);

            // Reload tilt-up animation
            Vector3 reloadPos = Vector3.zero;
            Vector3 reloadRot = Vector3.zero;
            if (_isReloading)
            {
                float env;
                if (_reloadProgress < 0.20f) env = Mathf.SmoothStep(0f, 1f, _reloadProgress / 0.20f);
                else if (_reloadProgress > 0.78f) env = Mathf.SmoothStep(1f, 0f, (_reloadProgress - 0.78f) / 0.22f);
                else env = 1f;

                float magBump = Mathf.Sin(Mathf.Clamp01((_reloadProgress - 0.35f) / 0.25f) * Mathf.PI) * 0.03f;
                reloadPos = new Vector3(-0.06f * env, (-0.05f - magBump) * env, -0.04f * env);
                reloadRot = new Vector3(-46f * env, -12f * env, 16f * env);
            }

            Transform vt = slot.viewObject.transform;
            Vector3 targetPos = basePos + _swayPos + bob + _recoilPosKick + equipPos + reloadPos;
            Quaternion targetRot = Quaternion.Euler(_recoilRotKick + equipRot + reloadRot);
            if (dt <= 0.0001f)
            {
                vt.localPosition = targetPos;
                vt.localRotation = targetRot;
            }
            else
            {
                float posT = 1f - Mathf.Exp(-22f * dt);
                float rotT = 1f - Mathf.Exp(-20f * dt);
                vt.localPosition = Vector3.Lerp(vt.localPosition, targetPos, posT);
                vt.localRotation = Quaternion.Slerp(vt.localRotation, targetRot, rotT);
            }
        }

        private void NotifyAmmo()
        {
            var s = ActiveSlot;
            if (s != null)
                OnAmmoChanged?.Invoke(s.mag, s.reserve, _isReloading);
        }
    }
}
