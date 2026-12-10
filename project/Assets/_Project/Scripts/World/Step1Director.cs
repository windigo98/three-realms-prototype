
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

        void OnEnable()
        {
            if (Vitals == null && Motor != null) Vitals = Motor.GetComponent<FrameVitals>();
            if (Vitals != null) Vitals.Died += OnPlayerDied;
        }

        void OnDisable()
        {
            if (Vitals != null) Vitals.Died -= OnPlayerDied;
        }

        // Placeholder for Chief: full death/Scuff/kit rules are not designed yet.
        void OnPlayerDied()
        {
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
            if (Vitals != null && Vitals.IsDead)
            {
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

            if (Input.JumpPressed && Combo != null && Combo.IsAttacking && Combo.IsInRecovery)
                Combo.Cancel();

            if (Input.DodgePressed && Dodge != null)
                Dodge.TryDodge();

            if (Dodge != null) Dodge.Tick();

            if (Targeting != null) Targeting.Tick(Input.CycleTargetPressed);

            bool attacking = Combo != null && Combo.IsAttacking;
            if (Dodge == null || !Dodge.IsDodging)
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
