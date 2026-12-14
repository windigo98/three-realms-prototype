
using UnityEngine;
using UnityEngine.InputSystem;

namespace ThreeRealms
{
    [DefaultExecutionOrder(100)]
    public class Step1Director : MonoBehaviour
    {
        public GuardianMotor Motor;
        public DodgeController Dodge;
        public ComboAttack Combo;
        public StickyTargeting Targeting;
        public FrameInput Input;
        public GameHud Hud;
        public FallRecovery Recovery;
        public FrameVitals Vitals;
        public FollowCamera CameraRig;
        public Vector3 SpawnPosition = new Vector3(0f, 0.6f, -6f);
        bool _bound;

        void Start() => Bind();

        void Bind()
        {
            if (_bound) return;
            if (Vitals == null && Motor != null) Vitals = Motor.GetComponent<FrameVitals>();
            if (Vitals == null) return;
            Vitals.Died += OnPlayerDied;
            Vitals.Damaged += OnPlayerDamaged;
            _bound = true;
        }

        void OnDestroy()
        {
            if (_bound && Vitals != null) { Vitals.Died -= OnPlayerDied; Vitals.Damaged -= OnPlayerDamaged; }
        }

        // Input buffer for dodge / jump (attack has its own in ComboAttack). Short, newest press wins,
        // and it is cleared when the player is hit so a stale press never replays.
        enum Buf { None, Jump, Dodge }
        Buf _buf;
        float _bufT;
        const float BufferWindow = 0.25f;

        void OnPlayerDamaged()
        {
            _buf = Buf.None;
            if (Combo != null) Combo.ClearBuffered();
            Debug.Log("[Step1] input buffer cleared (player hit)");
        }

        void UpdateBuffer()
        {
            Buf pressed = Buf.None;
            if (Input.JumpPressed) pressed = Buf.Jump;
            if (Input.DodgePressed) pressed = Buf.Dodge;
            if (pressed != Buf.None)
            {
                _buf = pressed;
                _bufT = Time.unscaledTime;
                if (Combo != null) Combo.ClearBuffered(); // newer press replaces the older attack press
            }
            else if (Input.AttackPressed)
            {
                _buf = Buf.None; // newer attack press replaces a buffered dodge/jump
            }
            if (_buf != Buf.None && Time.unscaledTime - _bufT > BufferWindow) _buf = Buf.None;

            // The raw jump press is replaced by the buffered one so a jump never fires twice or late.
            Input.JumpPressed = false;
            Input.DodgePressed = false;
            bool dodging = Dodge != null && Dodge.IsDodging;
            if (_buf == Buf.Dodge && Dodge != null)
            {
                if (Dodge.TryDodge()) _buf = Buf.None;
            }
            else if (_buf == Buf.Jump && !dodging && Motor != null && Motor.CanJump && !(Combo != null && Combo.IsInHitStop))
            {
                Input.JumpPressed = true;
                _buf = Buf.None;
            }
        }

        // Placeholder for Chief: full death/Scuff/kit rules are not designed yet.
        void OnPlayerDied()
        {
            // In the yard fight the player does not auto-respawn: the Down screen offers Retry.
            if (YardFight.Instance != null) return;
            Debug.Log("[Step1] player death respawn at spawn (placeholder for Chief)");
            if (Combo != null) Combo.Cancel();
            if (Dodge != null) Dodge.Cancel();
            if (Motor != null) Motor.Teleport(SpawnPosition);
            if (CameraRig != null) CameraRig.SnapToSubject();
            if (Vitals != null) Vitals.RespawnFull();
        }

        void Update()
        {
            if (Input == null) return;
            if (YardFight.Modal)
            {
                // Win / Down screen: stand still, keep gravity, leave the cursor free for Retry.
                if (Motor != null) Motor.Settle();
                return;
            }
            if (Vitals != null && Vitals.IsDead)
            {
                if (Motor != null) Motor.Settle();
                TryPointerLock();
                return;
            }

            if (Input.ToggleDebugPressed && Hud != null)
                Hud.ShowDebug = !Hud.ShowDebug;

            if (Recovery != null && Recovery.IsLocked)
            {
                TryPointerLock();
                return;
            }

            // Attack or jump can cancel the punishable tail of a dodge (after its i-frames end).
            if (Dodge != null && Dodge.InTail && (Input.AttackPressed || Input.JumpPressed)) Dodge.Cancel();

            // Remember the press for the dodge/jump buffer first (needs the raw press), then run it.
            bool jumpRaw = Input.JumpPressed;
            UpdateBuffer();
            if (Input.JumpPressed && Combo != null && Combo.IsAttacking && Combo.IsInRecovery)
                Combo.Cancel();
            _ = jumpRaw;

            if (Dodge != null) Dodge.Tick();

            if (Targeting != null) Targeting.Tick(Input.CycleTargetPressed);

            bool attacking = Combo != null && Combo.IsAttacking;
            bool frozen = Combo != null && Combo.IsInHitStop; // local contact freeze: the attacker holds still
            if (frozen && (Dodge == null || !Dodge.IsDodging))
            {
                if (Motor != null) Motor.Settle();
            }
            else if (Dodge == null || !Dodge.IsDodging)
            {
                if (Motor != null && !attacking)
                    Motor.Move(1f);
                else if (Motor != null && attacking)
                    Motor.Move(0.55f);
            }

            if (attacking && Targeting != null && Motor != null)
                Targeting.FaceTarget(Motor.transform, 14f);

            if (Combo != null) Combo.Tick();

            TryPointerLock();
        }

        void TryPointerLock()
        {
            var mouse = Mouse.current;
            if (mouse == null || Input == null) return;
            if (mouse.rightButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                Input.PointerLocked = true;
            }
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                Input.PointerLocked = false;
            }
        }
    }
}
