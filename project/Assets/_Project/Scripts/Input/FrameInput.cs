
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ThreeRealms
{
    /// <summary>
    /// Reads Touch, KeyboardMouse, and Gamepad into the same actions.
    /// On-screen left stick and right look drag are applied by GameHud.
    /// </summary>
    public class FrameInput : MonoBehaviour
    {
        public Vector2 Move;
        public Vector2 Look;
        public bool DodgePressed;
        public bool AttackPressed;
        public bool JumpPressed;
        public bool CycleTargetPressed;
        public bool ToggleDebugPressed;
        public bool PointerLocked;
        public bool Sprint;

        [HideInInspector] public Vector2 UiMove;
        [HideInInspector] public Vector2 UiLook;
        [HideInInspector] public bool UiDodge;
        [HideInInspector] public bool UiAttack;
        [HideInInspector] public bool UiJump;
        [HideInInspector] public bool UiCycleTarget;
        [HideInInspector] public bool UiSprint;
        [HideInInspector] public bool UiSprintLatch;
        /// <summary>Set by GameHud when a pointer is on the stick, look area, or action buttons.</summary>
        [HideInInspector] public bool UiPointerConsumed;

        public float LookSensitivity = 1.4f;
        public float GamepadLookSensitivity = 90f;
        public float TouchLookSensitivity = 3.2f;
        public float TouchLookVerticalScale = 0.48f;

        bool _sprintLatch;
        float _lastForwardTap = -10f;

        bool _dodgeHeld;
        bool _attackHeld;
        bool _cycleHeld;
        bool _debugHeld;
        bool _rmbLook;

        public void ConsumeButtons()
        {
            DodgePressed = false;
            AttackPressed = false;
            JumpPressed = false;
            CycleTargetPressed = false;
            ToggleDebugPressed = false;
        }

        void Update()
        {
            Vector2 move = UiMove;
            Vector2 look = UiLook;
            bool dodge = UiDodge;
            bool attack = UiAttack;
            bool jump = UiJump;
            bool cycle = UiCycleTarget;
            bool debug = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1f;
                if (k.sqrMagnitude > 1f) k.Normalize();
                if (k.sqrMagnitude > 0.01f) move = k;

                dodge |= Edge(kb.leftCtrlKey);
                jump |= Edge(kb.spaceKey);
                if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame)
                {
                    if (Time.unscaledTime - _lastForwardTap < 0.32f) _sprintLatch = true;
                    _lastForwardTap = Time.unscaledTime;
                }
                attack |= Edge(kb.jKey);
                cycle |= Edge(kb.tabKey);
                debug |= Edge(kb.backquoteKey, kb.f1Key);
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                _rmbLook = mouse.rightButton.isPressed;
                if (PointerLocked || _rmbLook)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    look += delta * LookSensitivity;
                }
                // Left click attacks only when the HUD did not consume the pointer
                // (stick / look / HIT / DODGE). iOS often synthesizes a mouse from touch 0.
                if (!UiPointerConsumed && !PointerLocked)
                    attack |= WasPressed(mouse.leftButton);
                else if (PointerLocked)
                    attack |= WasPressed(mouse.leftButton);
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                var ls = pad.leftStick.ReadValue();
                if (ls.sqrMagnitude > 0.04f) move = Vector2.ClampMagnitude(ls, 1f);
                var rs = pad.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.04f)
                    look += rs * GamepadLookSensitivity * Time.unscaledDeltaTime * 60f;
                dodge |= Edge(pad.buttonEast, pad.leftShoulder, pad.rightShoulder);
                jump |= Edge(pad.buttonSouth);
                attack |= Edge(pad.buttonWest, pad.rightTrigger);
                cycle |= Edge(pad.leftTrigger, pad.dpad.up);
                debug |= Edge(pad.selectButton, pad.startButton);
            }

            if (UiSprintLatch) _sprintLatch = true;
            if (move.sqrMagnitude < 0.18f) _sprintLatch = false;

            bool sprint = UiSprint || _sprintLatch;
            var kbNow = Keyboard.current;
            if (kbNow != null && kbNow.leftShiftKey.isPressed) sprint = true;
            var padNow = Gamepad.current;
            if (padNow != null && padNow.leftStickButton.isPressed) sprint = true;

            Move = Vector2.ClampMagnitude(move, 1f);
            Look = look;
            DodgePressed = dodge;
            AttackPressed = attack;
            JumpPressed = jump;
            CycleTargetPressed = cycle;
            ToggleDebugPressed = debug;
            Sprint = sprint && Move.sqrMagnitude > 0.16f;

            UiDodge = false;
            UiAttack = false;
            UiJump = false;
            UiCycleTarget = false;
            UiSprint = false;
            UiSprintLatch = false;
            UiLook = Vector2.zero;
            UiPointerConsumed = false;
        }

        bool Edge(params ButtonControl[] buttons)
        {
            foreach (var b in buttons)
            {
                if (b != null && b.wasPressedThisFrame) return true;
            }
            return false;
        }

        static bool WasPressed(ButtonControl b) => b != null && b.wasPressedThisFrame;
    }
}
