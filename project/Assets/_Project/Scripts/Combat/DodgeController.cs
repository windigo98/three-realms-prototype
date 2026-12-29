
using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Short snappy dash (about 0.32s) that costs 5 Pulse, grants i-frames, and can cancel a hit.</summary>
    public class DodgeController : MonoBehaviour
    {
        public FrameInput Input;
        public FrameVitals Vitals;
        public CharacterController Controller;
        public Transform CameraPivot;
        [Tooltip("Whole dodge, seconds: dash plus a short punishable tail.")]
        public float Duration = 0.40f;
        [Tooltip("The dash itself covers Distance over this long, from the start of the dodge.")]
        public float MotionTime = 0.32f;
        public float PulseCost = 5f;
        public float Distance = 4.2f;
        public float Cooldown = 0.08f;
        [Tooltip("I-frames start almost at once (about 3 frames) and last about a third of a second.")]
        public float IFrameStart = 0.03f;
        public float IFrameDuration = 0.30f;
        public float PerfectPulseRefund = 5f;
        public float PerfectCharge = 8f;

        public bool IsDodging { get; private set; }
        public bool Invulnerable => IsDodging && Elapsed >= IFrameStart && Elapsed <= IFrameStart + IFrameDuration;
        /// <summary>After the i-frames end: the last moment of the dodge can still be punished, and attack/jump can cancel it.</summary>
        public bool InTail => IsDodging && Elapsed > IFrameStart + IFrameDuration;
        public float Elapsed => IsDodging ? Duration - (_endTime - Time.time) : 0f;
        public event System.Action Dodged;
        public int PerfectCount { get; private set; }

        /// <summary>An enemy hit that would have landed arrived during the i-frames: refund Pulse, build Charge.</summary>
        public void NotifyPerfect()
        {
            PerfectCount++;
            if (Vitals != null)
            {
                Vitals.AddPulse(PerfectPulseRefund);
                Vitals.AddCharge(PerfectCharge);
            }
            Debug.Log($"[Step1] perfect dodge count={PerfectCount} t={Elapsed:0.000}");
        }

        float _endTime;
        float _readyTime;
        Vector3 _dir;

        void Awake()
        {
            if (Input == null) Input = GetComponent<FrameInput>();
            if (Vitals == null) Vitals = GetComponent<FrameVitals>();
            if (Controller == null) Controller = GetComponent<CharacterController>();
        }

        public bool TryDodge()
        {
            if (IsDodging) return false;
            if (Time.time < _readyTime) return false;
            if (Vitals == null || !Vitals.TrySpendPulse(PulseCost)) return false;

            _dir = FlattenDir();
            if (_dir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(_dir, Vector3.up);
            IsDodging = true;
            _endTime = Time.time + Duration;
            _readyTime = _endTime + Cooldown;
            Dodged?.Invoke();
            Debug.Log($"[Step1] dodge start dur={Duration:0.00} dist={Distance:0.00} iframes={IFrameStart:0.00}-{IFrameStart + IFrameDuration:0.00}");
            return true;
        }

        public void Cancel()
        {
            IsDodging = false;
            _endTime = 0f;
        }

        public void Tick()
        {
            if (!IsDodging) return;
            float remaining = _endTime - Time.time;
            if (remaining <= 0f)
            {
                IsDodging = false;
                Debug.Log("[Step1] dodge end");
                return;
            }
            // Ease out so the dash feels snappy, not a long slide. The tail after MotionTime is still.
            float el = Duration - remaining;
            if (el >= MotionTime) return;
            float t = Mathf.Clamp01(el / Mathf.Max(0.05f, MotionTime));
            float speed = (Distance / Mathf.Max(0.05f, MotionTime)) * (1.35f - 0.7f * t);
            var delta = _dir * speed * Time.deltaTime;
            if (Controller != null) Controller.Move(delta);
            else transform.position += delta;
        }

        Vector3 FlattenDir()
        {
            Vector3 camFwd = CameraPivot != null ? CameraPivot.forward : transform.forward;
            Vector3 camRight = CameraPivot != null ? CameraPivot.right : transform.right;
            camFwd.y = 0f; camRight.y = 0f;
            camFwd.Normalize(); camRight.Normalize();
            Vector3 wish = Vector3.zero;
            if (Input != null && Input.Move.sqrMagnitude > 0.05f)
                wish = camRight * Input.Move.x + camFwd * Input.Move.y;
            if (wish.sqrMagnitude < 0.01f) wish = transform.forward;
            wish.y = 0f;
            return wish.normalized;
        }
    }
}
