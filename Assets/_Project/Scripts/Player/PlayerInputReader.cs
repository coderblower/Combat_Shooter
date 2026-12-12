using UnityEngine;
using UnityEngine.InputSystem;

namespace CombatStrike.Player
{
    public class PlayerInputReader : MonoBehaviour
    {
        public Vector2 Move { get; private set; }
        public Vector2 LookDelta { get; private set; }
        public bool SprintHeld { get; private set; }
        public bool CrouchHeld { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool FirePressed { get; private set; }
        public bool FireHeld { get; private set; }
        public bool AimHeld { get; private set; }
        public bool ReloadPressed { get; private set; }
        public bool GrenadePressed { get; private set; }
        public bool Slot1Pressed { get; private set; }
        public bool Slot2Pressed { get; private set; }
        public float ScrollY { get; private set; }
        public bool ScoreboardHeld { get; private set; }
        public bool PausePressed { get; private set; }

        public bool InputBlocked { get; set; }

        private void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            PausePressed = kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame);
            ScoreboardHeld = kb != null && kb.tabKey.isPressed;

            if (InputBlocked)
            {
                Move = Vector2.zero;
                LookDelta = Vector2.zero;
                SprintHeld = false;
                CrouchHeld = false;
                JumpPressed = false;
                FirePressed = false;
                FireHeld = false;
                AimHeld = false;
                ReloadPressed = false;
                GrenadePressed = false;
                Slot1Pressed = false;
                Slot2Pressed = false;
                ScrollY = 0f;
                return;
            }

            if (kb != null)
            {
                float x = 0f, y = 0f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
                Vector2 raw = new Vector2(x, y);
                Move = raw.sqrMagnitude > 1f ? raw.normalized : raw;

                SprintHeld = kb.leftShiftKey.isPressed && y > 0.1f;
                CrouchHeld = kb.leftCtrlKey.isPressed || kb.cKey.isPressed;
                JumpPressed = kb.spaceKey.wasPressedThisFrame;
                ReloadPressed = kb.rKey.wasPressedThisFrame;
                GrenadePressed = kb.gKey.wasPressedThisFrame;
                Slot1Pressed = kb.digit1Key.wasPressedThisFrame;
                Slot2Pressed = kb.digit2Key.wasPressedThisFrame;
            }
            else
            {
                Move = Vector2.zero;
            }

            if (mouse != null)
            {
                LookDelta = mouse.delta.ReadValue();
                FirePressed = mouse.leftButton.wasPressedThisFrame;
                FireHeld = mouse.leftButton.isPressed;
                AimHeld = mouse.rightButton.isPressed;
                ScrollY = mouse.scroll.ReadValue().y;
            }
            else
            {
                LookDelta = Vector2.zero;
                FirePressed = false;
                FireHeld = false;
                AimHeld = false;
                ScrollY = 0f;
            }
        }
    }
}

