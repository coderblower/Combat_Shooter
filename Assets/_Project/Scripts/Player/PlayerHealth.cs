using System;
using UnityEngine;

namespace CombatStrike.Player
{
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        public int maxHealth = 100;
        public int maxArmor = 100;
        public int startArmor = 50; // Matches video "+100 | 50"

        public int Health { get; private set; }
        public int Armor { get; private set; }
        public bool IsDead => Health <= 0;
        public float SpawnProtectionUntil { get; private set; }

        public CombatActor Actor { get; private set; }

        public string DisplayName => Actor != null ? Actor.displayName : gameObject.name;
        public Team ActorTeam => Actor != null ? Actor.team : Team.Blue;
        public Transform RootTransform => transform;

        public event Action<int, int> OnStatsChanged;
        public event Action<Vector3, float> OnDamagedFrom; // world attacker pos, final dmg
        public event Action<CombatActor, CombatActor, string, bool> OnKilled; // victim, killer, weapon, headshot

        /// <summary>Global match kill broadcast used by KillFeed, MatchManager, and Scoreboard.</summary>
        public static event Action<CombatActor, CombatActor, string, bool> OnAnyActorKilled;

        private void Awake()
        {
            Actor = GetComponent<CombatActor>();
            Health = maxHealth;
            Armor = startArmor;
        }

        private void Start()
        {
            OnStatsChanged?.Invoke(Health, Armor);
        }

        public void TakeDamage(float amount, HitZone zone, CombatActor attacker, string weaponName, Vector3 hitPoint)
        {
            if (IsDead) return;
            if (Time.time < SpawnProtectionUntil) return;

            // Prevent friendly fire (except self grenade blast)
            if (attacker != null && Actor != null && attacker != Actor && attacker.team == Actor.team)
                return;

            float mult = zone switch
            {
                HitZone.Head => 2.5f,
                HitZone.Limb => 0.78f,
                _ => 1f
            };

            float dmg = amount * mult;

            if (Armor > 0 && zone != HitZone.Head)
            {
                float absorbed = Mathf.Min(Armor, dmg * 0.5f);
                Armor = Mathf.Max(0, Armor - Mathf.CeilToInt(absorbed));
                dmg -= absorbed;
            }

            int intDmg = Mathf.Max(1, Mathf.CeilToInt(dmg));
            Health = Mathf.Max(0, Health - intDmg);
            OnStatsChanged?.Invoke(Health, Armor);

            Vector3 srcPos = attacker != null ? attacker.transform.position : hitPoint;
            OnDamagedFrom?.Invoke(srcPos, intDmg);

            var look = GetComponent<PlayerLook>();
            if (look != null)
            {
                look.AddCameraPunch(UnityEngine.Random.Range(-1.4f, -0.6f), UnityEngine.Random.Range(-1.2f, 1.2f));
            }

            if (IsDead)
            {
                if (Actor != null) Actor.deaths++;
                if (attacker != null && attacker != Actor) attacker.kills++;

                bool headshot = zone == HitZone.Head;
                OnKilled?.Invoke(Actor, attacker, weaponName, headshot);
                OnAnyActorKilled?.Invoke(Actor, attacker, weaponName, headshot);
            }
        }

        public void RespawnAt(Vector3 position, Quaternion rotation, float protectionSeconds = 1.8f)
        {
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            transform.SetPositionAndRotation(position, rotation);

            if (cc != null) cc.enabled = true;

            var motor = GetComponent<PlayerMotor>();
            if (motor != null) motor.ResetVelocity();

            var look = GetComponent<PlayerLook>();
            if (look != null) look.SetYawPitch(rotation.eulerAngles.y, 0f);

            Health = maxHealth;
            Armor = startArmor;
            SpawnProtectionUntil = Time.time + protectionSeconds;
            OnStatsChanged?.Invoke(Health, Armor);
        }

        public void SetNetworkHealth(int hp, int armor)
        {
            int clampedHp = Mathf.Clamp(hp, 0, maxHealth);
            int clampedArm = Mathf.Clamp(armor, 0, maxArmor);
            if (Health == clampedHp && Armor == clampedArm) return;
            Health = clampedHp;
            Armor = clampedArm;
            OnStatsChanged?.Invoke(Health, Armor);
        }

        public void ForceNetworkKill(CombatActor killer, string weaponName, bool headshot)
        {
            Health = 0;
            Armor = 0;
            OnStatsChanged?.Invoke(Health, Armor);

            if (Actor != null) Actor.deaths++;
            if (killer != null && killer != Actor) killer.kills++;

            OnKilled?.Invoke(Actor, killer, weaponName, headshot);
            OnAnyActorKilled?.Invoke(Actor, killer, weaponName, headshot);
        }
    }
}

