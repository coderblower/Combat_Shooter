using UnityEngine;

namespace CombatStrike.Player
{
    public class LadderZone : MonoBehaviour
    {
        private void OnTriggerEnter(Collider other)
        {
            var motor = other.GetComponentInParent<PlayerMotor>();
            if (motor != null) motor.EnterLadder(transform);
        }

        private void OnTriggerExit(Collider other)
        {
            var motor = other.GetComponentInParent<PlayerMotor>();
            if (motor != null) motor.ExitLadder(transform);
        }
    }
}

