using UnityEngine;
using UnityEngine.InputSystem;

namespace CombatStrike.Player
{
    [DefaultExecutionOrder(-100)]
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

        private CursorLockMode _prevLockState;
        private int _lockWarmupFrames;

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                Move = Vector2.zero;
                LookDelta = Vector2.zero;
                SprintHeld = false;
                FireHeld = false;
                AimHeld = false;
            }
            _lockWarmupFrames = 2;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (Cursor.lockState != _prevLockState)
            {
                _prevLockState = Cursor.lockState;
                if (Cursor.lockState == CursorLockMode.Locked)
                    _lockWarmupFrames = 2;
            }

            PausePressed = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame))
                || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
            ScoreboardHeld = (kb != null && kb.tabKey.isPressed) || Input.GetKey(KeyCode.Tab);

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

            // Read BOTH InputSystem and Legacy Input (activeInputHandler=2) so Linux/WebGL key-repeat or Shift+W chords never drop held keys
            bool left = (kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed)) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
            bool right = (kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed)) || Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
            bool back = (kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed)) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
            bool fwd = (kb != null && (kb.wKey.isPressed || kb.upArrowKey.isPressed)) || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);

            float x = (right ? 1f : 0f) - (left ? 1f : 0f);
            float y = (fwd ? 1f : 0f) - (back ? 1f : 0f);
            Vector2 raw = new Vector2(x, y);
            Move = raw.sqrMagnitude > 1f ? raw.normalized : raw;

            bool shift = (kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed))
                || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            SprintHeld = shift && y > 0.1f;
            CrouchHeld = (kb != null && (kb.leftCtrlKey.isPressed || kb.cKey.isPressed))
                || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
            JumpPressed = (kb != null && kb.spaceKey.wasPressedThisFrame) || Input.GetKeyDown(KeyCode.Space);
            ReloadPressed = (kb != null && kb.rKey.wasPressedThisFrame) || Input.GetKeyDown(KeyCode.R);
            GrenadePressed = (kb != null && kb.gKey.wasPressedThisFrame) || Input.GetKeyDown(KeyCode.G);
            Slot1Pressed = (kb != null && kb.digit1Key.wasPressedThisFrame) || Input.GetKeyDown(KeyCode.Alpha1);
            Slot2Pressed = (kb != null && kb.digit2Key.wasPressedThisFrame) || Input.GetKeyDown(KeyCode.Alpha2);

            if (mouse != null)
            {
                Vector2 rawDelta = mouse.delta.ReadValue();
                // Guard against Chrome WebGL PointerLock acquisition single-frame delta spikes (e.g. +-500px snap to sky)
                if (_lockWarmupFrames > 0)
                {
                    _lockWarmupFrames--;
                    LookDelta = Vector2.zero;
                }
                else if (rawDelta.sqrMagnitude > 180f * 180f)
                {
                    LookDelta = Vector2.ClampMagnitude(rawDelta, 60f);
                }
                else
                {
                    LookDelta = rawDelta;
                }

                FirePressed = mouse.leftButton.wasPressedThisFrame || Input.GetMouseButtonDown(0);
                FireHeld = mouse.leftButton.isPressed || Input.GetMouseButton(0);
                AimHeld = mouse.rightButton.isPressed || Input.GetMouseButton(1);
                ScrollY = mouse.scroll.ReadValue().y;
            }
            else
            {
                LookDelta = Vector2.zero;
                FirePressed = Input.GetMouseButtonDown(0);
                FireHeld = Input.GetMouseButton(0);
                AimHeld = Input.GetMouseButton(1);
                ScrollY = Input.mouseScrollDelta.y;
            }
        }
    }
}

