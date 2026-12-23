using UnityEngine;

namespace ThreeRealms
{
    /// <summary>
    /// Drives the Guardian Frame's Humanoid Animator from GuardianMotor, ComboAttack,
    /// DodgeController, and FrameVitals. Retimes clips heavier for robots (slower windups,
    /// snappier strikes, deliberate recovery) and pauses Animator.speed during local hit-stop
    /// without touching Time.timeScale.
    /// </summary>
    public class GuardianAnimator : MonoBehaviour
    {
        public Animator RigAnimator;
        public GuardianMotor Motor;
        public ComboAttack Combo;
        public DodgeController Dodge;
        public FrameVitals Vitals;

        public string CurrentStateName { get; private set; } = "Idle";

        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int GroundedHash = Animator.StringToHash("IsGrounded");
        static readonly int DodgingHash = Animator.StringToHash("IsDodging");
        static readonly int DeadHash = Animator.StringToHash("IsDead");

        bool _wasJumping;
        float _overrideUntil;
        string _overrideState;
        float _dodgeClipLen = 0.9f;
        float[] _swingClipLen = { 0.85f, 0.85f, 1.05f };

        void Awake()
        {
            if (RigAnimator == null) RigAnimator = GetComponentInChildren<Animator>();
            if (Motor == null) Motor = GetComponent<GuardianMotor>();
            if (Combo == null) Combo = GetComponent<ComboAttack>();
            if (Dodge == null) Dodge = GetComponent<DodgeController>();
            if (Vitals == null) Vitals = GetComponent<FrameVitals>();
            CacheClipLengths();
        }

        void OnEnable()
        {
            if (Combo != null) Combo.SwingStarted += OnSwingStarted;
            if (Dodge != null) Dodge.Dodged += OnDodged;
            if (Vitals != null)
            {
                Vitals.Damaged += OnDamaged;
                Vitals.Died += OnDied;
                Vitals.Revived += OnRevived;
            }
        }

        void OnDisable()
        {
            if (Combo != null) Combo.SwingStarted -= OnSwingStarted;
            if (Dodge != null) Dodge.Dodged -= OnDodged;
            if (Vitals != null)
            {
                Vitals.Damaged -= OnDamaged;
                Vitals.Died -= OnDied;
                Vitals.Revived -= OnRevived;
            }
        }

        void CacheClipLengths()
        {
            if (RigAnimator == null || RigAnimator.runtimeAnimatorController == null) return;
            foreach (var clip in RigAnimator.runtimeAnimatorController.animationClips)
            {
                if (clip == null) continue;
                switch (clip.name)
                {
                    case "Roll": _dodgeClipLen = Mathf.Max(0.25f, clip.length); break;
                    case "Sword_Regular_A": _swingClipLen[0] = Mathf.Max(0.25f, clip.length); break;
                    case "Sword_Regular_B": _swingClipLen[1] = Mathf.Max(0.25f, clip.length); break;
                    case "Sword_Regular_C": _swingClipLen[2] = Mathf.Max(0.25f, clip.length); break;
                }
            }
        }

        void OnSwingStarted(int hit, float startup, float recover)
        {
            if (RigAnimator == null || (Vitals != null && Vitals.IsDead)) return;
            int idx = Mathf.Clamp(hit, 0, 2);
            string state = idx == 0 ? "Swing1" : (idx == 1 ? "Swing2" : "Swing3");
            _overrideState = state;
            _overrideUntil = Time.time + startup + recover;
            CurrentStateName = state;
            RigAnimator.CrossFadeInFixedTime(state, 0.045f, 0, 0f);
            Debug.Log($"[Step1] anim state={state}");
        }

        void OnDodged()
        {
            if (RigAnimator == null || (Vitals != null && Vitals.IsDead)) return;
            _overrideState = "Dodge";
            _overrideUntil = Time.time + (Dodge != null ? Dodge.Duration : 0.40f);
            CurrentStateName = "Dodge";
            RigAnimator.CrossFadeInFixedTime("Dodge", 0.04f, 0, 0f);
            Debug.Log("[Step1] anim state=Dodge");
        }

        void OnDamaged()
        {
            if (RigAnimator == null || (Vitals != null && Vitals.IsDead)) return;
            if (Dodge != null && Dodge.IsDodging) return;
            // Play HitReact if not mid-swing finisher
            if (Combo != null && Combo.IsAttacking && Combo.PendingHit == 2) return;
            _overrideState = "HitReact";
            _overrideUntil = Time.time + 0.34f;
            CurrentStateName = "HitReact";
            RigAnimator.CrossFadeInFixedTime("HitReact", 0.04f, 0, 0f);
            Debug.Log("[Step1] anim state=HitReact");
        }

        void OnDied()
        {
            if (RigAnimator == null) return;
            _overrideState = "Downed";
            _overrideUntil = float.PositiveInfinity;
            CurrentStateName = "Downed";
            RigAnimator.speed = 0.9f;
            RigAnimator.CrossFadeInFixedTime("Downed", 0.08f, 0, 0f);
            Debug.Log("[Step1] anim state=Downed");
        }

        void OnRevived()
        {
            if (RigAnimator == null) return;
            _overrideState = null;
            _overrideUntil = 0f;
            _wasJumping = false;
            CurrentStateName = "Idle";
            RigAnimator.speed = 1f;
            RigAnimator.CrossFadeInFixedTime("Idle", 0.05f, 0, 0f);
        }

        void Update()
        {
            if (RigAnimator == null || RigAnimator.runtimeAnimatorController == null) return;

            bool dead = Vitals != null && Vitals.IsDead;
            bool dodging = Dodge != null && Dodge.IsDodging;
            bool attacking = Combo != null && Combo.IsAttacking;
            bool grounded = Motor == null || Motor.IsGrounded;
            bool jumping = Motor != null && Motor.IsJumping;
            float planarSpeed = Motor != null ? Motor.PlanarSpeed : 0f;
            float normSpeed = Motor != null && Motor.SprintSpeed > 0.1f
                ? Mathf.Clamp01(planarSpeed / Motor.SprintSpeed)
                : 0f;

            RigAnimator.SetFloat(SpeedHash, normSpeed);
            RigAnimator.SetBool(GroundedHash, grounded);
            RigAnimator.SetBool(DodgingHash, dodging);
            RigAnimator.SetBool(DeadHash, dead);

            if (dead)
            {
                RigAnimator.speed = 0.9f;
                return;
            }

            // Local hit-stop: freeze only the Guardian's Animator without touching Time.timeScale.
            if (Combo != null && Combo.IsInHitStop)
            {
                RigAnimator.speed = 0f;
                return;
            }

            // Jump trigger on rising edge
            if (jumping && !_wasJumping && !dodging)
            {
                _overrideState = "JumpStart";
                _overrideUntil = Time.time + 0.25f;
                CurrentStateName = "JumpStart";
                RigAnimator.CrossFadeInFixedTime("JumpStart", 0.05f, 0, 0f);
                Debug.Log("[Step1] anim state=JumpStart");
            }
            _wasJumping = jumping;

            // Dynamic robot-heavy speed retiming
            if (dodging)
            {
                float dur = Dodge != null ? Mathf.Max(0.2f, Dodge.Duration) : 0.40f;
                RigAnimator.speed = Mathf.Clamp(_dodgeClipLen / dur, 1.1f, 2.8f);
                CurrentStateName = "Dodge";
                return;
            }

            if (attacking)
            {
                int hit = Mathf.Clamp(Combo.PendingHit, 0, 2);
                float startup = Mathf.Max(0.05f, Combo.CurrentStartup);
                float recover = Mathf.Max(0.08f, Combo.CurrentRecover);
                float total = startup + recover;
                float baseSpd = Mathf.Clamp(_swingClipLen[hit] / total, 0.9f, 2.8f);
                float el = Combo.SwingElapsed;
                // Heavy robot timing: slower windup, snappy strike, deliberate recovery.
                float phaseMult;
                if (el < startup * 0.65f)
                    phaseMult = hit == 2 ? 0.65f : 0.78f;
                else if (el < startup + 0.07f)
                    phaseMult = hit == 2 ? 1.75f : 1.55f;
                else
                    phaseMult = hit == 2 ? 0.72f : 0.82f;

                RigAnimator.speed = baseSpd * phaseMult;
                CurrentStateName = hit == 0 ? "Swing1" : (hit == 1 ? "Swing2" : "Swing3");
                return;
            }

            if (_overrideState == "HitReact" && Time.time < _overrideUntil)
            {
                RigAnimator.speed = 0.85f;
                CurrentStateName = "HitReact";
                return;
            }

            // Return to locomotion / jump / idle cleanly when overrides finish
            if (!string.IsNullOrEmpty(_overrideState) && Time.time >= _overrideUntil)
            {
                _overrideState = null;
                string next = !grounded ? "JumpAir" : (normSpeed > 0.08f ? "Locomotion" : "Idle");
                CurrentStateName = next;
                RigAnimator.CrossFadeInFixedTime(next, 0.08f, 0);
            }
            else if (string.IsNullOrEmpty(_overrideState))
            {
                string desired = !grounded ? "JumpAir" : (normSpeed > 0.08f ? "Locomotion" : "Idle");
                if (CurrentStateName != desired)
                {
                    CurrentStateName = desired;
                    RigAnimator.CrossFadeInFixedTime(desired, 0.08f, 0);
                }
            }

            if (CurrentStateName == "Locomotion")
            {
                // Scale run animation speed with planar speed, slightly heavier for a robot Frame.
                RigAnimator.speed = Mathf.Lerp(0.85f, 1.25f, normSpeed);
            }
            else
            {
                RigAnimator.speed = 0.92f;
            }
        }
    }
}
