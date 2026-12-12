using System;
using System.Collections.Generic;
using UnityEngine;

namespace CombatStrike.Player
{
    /// <summary>
    /// Cached registry of all active players and bots in the match (zero FindObjectsOfType in Update).
    /// </summary>
    public class CombatActor : MonoBehaviour
    {
        public static readonly List<CombatActor> ActiveActors = new List<CombatActor>();

        public string displayName = "PLAYER 1818";
        public Team team = Team.Blue;
        public bool isLocalPlayer;
        public PlayerHealth health;
        public Transform aimTarget;

        [NonSerialized] public int kills;
        [NonSerialized] public int deaths;
        [NonSerialized] public int captures;

        private void Awake()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
        }

        private void OnEnable()
        {
            if (!ActiveActors.Contains(this))
                ActiveActors.Add(this);
        }

        private void OnDisable()
        {
            ActiveActors.Remove(this);
        }

        public Vector3 GetChestPosition()
        {
            return aimTarget != null ? aimTarget.position : transform.position + Vector3.up * 1.32f;
        }
    }
}
