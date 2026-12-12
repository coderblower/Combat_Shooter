using System;
using System.Collections.Generic;
using UnityEngine;

namespace CombatStrike.Player
{
    public enum Team
    {
        Blue = 0,
        Red = 1
    }

    public enum HitZone
    {
        Body = 0,
        Head = 1,
        Limb = 2
    }

    public interface IDamageable
    {
        string DisplayName { get; }
        Team ActorTeam { get; }
        bool IsDead { get; }
        Transform RootTransform { get; }
        void TakeDamage(float amount, HitZone zone, CombatActor attacker, string weaponName, Vector3 hitPoint);
    }
}
