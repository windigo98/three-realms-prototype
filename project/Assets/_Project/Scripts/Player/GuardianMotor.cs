using UnityEngine;

namespace ThreeRealms
{
    [RequireComponent(typeof(CharacterController))]
    public class GuardianMotor : MonoBehaviour
    {
        public FrameInput Input;
        public Transform CameraPivot;
        public float RunSpeed = 7.0f;
        public float SprintSpeed = 9.5f;
        /// <summary>Seconds to reach top speed or a full stop. Keep this near 0.1s so starts and stops feel instant.</summary>
        public float AccelTime = 0.1f;
        public float TurnSpeedDeg = 840f;
        public float AirControl = 0.45f;
        public float Gravity = -28f;
        public float FallGravityScale = 1.85f;
        public float JumpHeight = 1.75f;
        public float GroundGrace = 0.1f;

        // Back-compat alias used by older comments / probes.
        public float MoveSpeed { get => RunSpeed; set => RunSpeed = value; }

        CharacterController _cc;
        float _vert;
        float _groundedUntil;
        bool _inJump;
        float _apexY;
        float _moveStartTime = -1f;
        bool _loggedAccel;

        public Vector3 PlanarVelocity { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool IsJumping => _inJump;
        public bool IsSprinting { get; private set; }
        public float PlanarSpeed => new Vector3(PlanarVelocity.x, 0f, PlanarVelocity.z).magnitude;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (Input == null) Input = GetComponent<FrameInput>();
        }

        /// <summary>True while a jump press would be accepted (grounded or inside the short grace).</summary>
        public bool CanJump => !_inJump && Time.time <= _groundedUntil;

        public void Move(float speedMultiplier)
        {
            if (Input == null) return;
            Vector3 camFwd = Vector3.forward;
            Vector3 camRight = Vector3.right;
            if (CameraPivot != null)
            {
                camFwd = CameraPivot.forward;
                camRight = CameraPivot.right;
                camFwd.y = 0f;
                camRight.y = 0f;
                camFwd.Normalize();
                camRight.Normalize();
            }

            Vector3 wish = camRight * Input.Move.x + camFwd * Input.Move.y;
            if (wish.sqrMagnitude > 1f) wish.Normalize();

            IsSprinting = Input.Sprint && wish.sqrMagnitude > 0.16f;
            float top = (IsSprinting ? SprintSpeed : RunSpeed) * speedMultiplier;
            float accelTime = Mathf.Max(0.04f, AccelTime);
            float accel = top / accelTime;
            IsGrounded = _cc != null && _cc.isGrounded;
            if (!IsGrounded) accel *= AirControl;

            var desired = wish * top;
            PlanarVelocity = Vector3.MoveTowards(PlanarVelocity, desired, accel * Time.deltaTime);

            if (wish.sqrMagnitude > 0.01f)
            {
                var look = Quaternion.LookRotation(wish, Vector3.up);
                float turn = TurnSpeedDeg * (IsGrounded ? 1f : 0.55f);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turn * Time.deltaTime);
            }

            if (IsGrounded) _groundedUntil = Time.time + GroundGrace;

            if (IsGrounded && _vert <= 0f)
            {
                if (_inJump)
                {
                    Debug.Log($"[Step1] jump land y={transform.position.y:0.00} apex={_apexY:0.00}");
                    _inJump = false;
                }
                _vert = -2f;
            }

            if (Input.JumpPressed && !_inJump && Time.time <= _groundedUntil)
            {
                float g = Mathf.Abs(Gravity) < 0.01f ? 28f : Mathf.Abs(Gravity);
                _vert = Mathf.Sqrt(2f * g * Mathf.Max(0.1f, JumpHeight));
                _inJump = true;
                _apexY = transform.position.y;
                _groundedUntil = 0f;
                Debug.Log($"[Step1] jump start y={transform.position.y:0.00} speed={_vert:0.00}");
            }

            float gScale = _vert < 0f ? FallGravityScale : 1f;
            _vert += Gravity * gScale * Time.deltaTime;

            var motion = PlanarVelocity * Time.deltaTime;
            motion.y = _vert * Time.deltaTime;
            if (_cc != null) _cc.Move(motion);
            else transform.position += motion;

            if (_inJump && transform.position.y > _apexY)
                _apexY = transform.position.y;

            LogSpeed(wish.sqrMagnitude > 0.04f, top);
        }

        /// <summary>Stand still but keep gravity (result screens).</summary>
        public void Settle()
        {
            float dt = Time.deltaTime;
            PlanarVelocity = Vector3.MoveTowards(PlanarVelocity, Vector3.zero, (RunSpeed / Mathf.Max(0.04f, AccelTime)) * dt);
            IsGrounded = _cc != null && _cc.isGrounded;
            if (IsGrounded && _vert <= 0f) { _vert = -2f; _inJump = false; }
            _vert += Gravity * (_vert < 0f ? FallGravityScale : 1f) * dt;
            var motion = PlanarVelocity * dt;
            motion.y = _vert * dt;
            if (_cc != null) _cc.Move(motion);
            else transform.position += motion;
        }

        /// <summary>Short committed step used by combo lunges.</summary>
        public void AddPlanarBurst(Vector3 delta)
        {
            delta.y = 0f;
            if (_cc != null) _cc.Move(delta);
            else transform.position += delta;
        }

        void LogSpeed(bool moving, float top)
        {
            if (moving && _moveStartTime < 0f)
            {
                _moveStartTime = Time.time;
                _loggedAccel = false;
            }
            if (!moving)
            {
                _moveStartTime = -1f;
                _loggedAccel = false;
                return;
            }
            float spd = PlanarSpeed;
            if (!_loggedAccel && _moveStartTime >= 0f && spd >= top * 0.9f)
            {
                Debug.Log($"[Step1] accel reach90 t={Time.time - _moveStartTime:0.000} speed={spd:0.00} sprint={(IsSprinting ? 1 : 0)}");
                _loggedAccel = true;
            }
        }

        public void ResetMotion()
        {
            _vert = 0f;
            _inJump = false;
            _apexY = transform.position.y;
            PlanarVelocity = Vector3.zero;
            _moveStartTime = -1f;
        }

        public void Teleport(Vector3 position)
        {
            if (_cc != null) _cc.enabled = false;
            transform.position = position;
            if (_cc != null)
            {
                _cc.enabled = true;
                Physics.SyncTransforms();
            }
            ResetMotion();
            IsGrounded = true;
            _groundedUntil = Time.time + GroundGrace;
            _vert = -2f;
        }
    }
}
