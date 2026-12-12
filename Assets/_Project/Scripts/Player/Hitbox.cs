using UnityEngine;

namespace CombatStrike.Player
{
    public class Hitbox : MonoBehaviour
    {
        public HitZone zone = HitZone.Body;
        public PlayerHealth ownerHealth;

        private void Awake()
        {
            if (ownerHealth == null)
                ownerHealth = GetComponentInParent<PlayerHealth>();
        }
    }
}

