using UnityEngine;

namespace ThreeRealms
{
    /// <summary>Three-hit basic combo driven by a WeaponProfile (reach, arc, timing, lunge).</summary>
    public class ComboAttack : MonoBehaviour
    {
        public FrameInput Input;
        public FrameVitals Vitals;
        public StickyTargeting Targeting;
        public DodgeController Dodge;
        public FollowCamera CameraRig;
        public Transform Body;
        public WeaponProfile Profile;
        public float ChainWindow = 0.45f;
        public float ChargePerHit = 4f;

        public int PendingHit { get; private set; }
        public bool IsAttacking { get; private set; }
        public bool IsInRecovery { get; private set; }
        public bool IsInHitStop => Time.unscaledTime < _hitStopUntil;
        public WeaponStats Stats => _stats;

        WeaponStats _stats;
        float _windowUntil;
        float _busyUntil;
        float _hitStopUntil;
        float _hitAt;
        float _lastRecover = 0.2f;
        int _nextHit;
        bool _buffered;
        bool _hitApplied;
        Vector3 _lungeDir;
        float _lungeLeft;

        Transform _swing;
        Quaternion _swingRest;
        bool _swingResolved;

        void Awake()
        {
            if (Input == null) Input = GetComponent<FrameInput>();
            if (Vitals == null) Vitals = GetComponent<FrameVitals>();
            if (Targeting == null) Targeting = GetComponent<StickyTargeting>();
            if (Dodge == null) Dodge = GetComponent<DodgeController>();
            if (Body == null) Body = transform;
            if (Dodge != null) Dodge.Dodged += Cancel;
            ResolveProfile();
        }

        void OnDestroy()
        {
            if (Dodge != null) Dodge.Dodged -= Cancel;
        }

        public void ResolveProfile()
        {
            if (Profile == null) Profile = WeaponProfile.LoadPlaceholder();
            _stats = Profile != null && Profile.Stats != null ? Profile.Stats : WeaponStats.Placeholder();
        }

        public void Cancel()
        {
            IsAttacking = false;
            IsInRecovery = false;
            _buffered = false;
            _hitApplied = false;
            _lungeLeft = 0f;
            _nextHit = 0;
            _windowUntil = 0f;
            _busyUntil = 0f;
            _hitStopUntil = 0f;
        }

        public void Tick()
        {
            if (_stats == null) ResolveProfile();

            if (Dodge != null && Dodge.IsDodging)
            {
                Cancel();
                return;
            }

            // Recovery (and post-hit) can cancel into dodge or jump.
            if (IsAttacking && Input != null && (Input.DodgePressed || Input.JumpPressed) && _hitApplied)
            {
                Cancel();
                return;
            }

            if (Time.unscaledTime < _hitStopUntil) return;

            if (IsAttacking && !_hitApplied && Time.time >= _hitAt)
                ApplyHit(PendingHit);

            if (IsAttacking && Time.time >= _busyUntil)
            {
                IsAttacking = false;
                IsInRecovery = false;
                if (_buffered)
                {
                    _buffered = false;
                    int hit = _nextHit;
                    if (hit < 0 || hit > 2) hit = 0;
                    Begin(hit);
                    return;
                }
            }

            if (Time.time > _windowUntil && !IsAttacking)
                _nextHit = 0;

            TickLunge();

            if (Input == null) return;
            if (Input.AttackPressed)
            {
                if (IsAttacking) _buffered = true;
                else
                {
                    int hit = _nextHit;
                    if (hit < 0 || hit > 2) hit = 0;
                    Begin(hit);
                }
            }
        }

        void TickLunge()
        {
            if (_lungeLeft <= 0f) return;
            float step = Mathf.Min(_lungeLeft, _stats.LungeDistance * Time.deltaTime / Mathf.Max(0.04f, _stats.Startup));
            _lungeLeft -= step;
            var motor = GetComponent<GuardianMotor>();
            var delta = _lungeDir * step;
            if (motor != null) motor.AddPlanarBurst(delta);
            else transform.position += delta;
        }

        void LateUpdate()
        {
            EnsureSwing();
            if (_swing == null) return;
            if (IsAttacking)
            {
                float rec = Mathf.Max(0.05f, _lastRecover + _stats.Startup);
                float t = Mathf.Clamp01(1f - (_busyUntil - Time.time) / rec);
                float amp = PendingHit >= 2 ? 100f : 75f;
                float ang = Mathf.Sin(t * Mathf.PI) * amp;
                _swing.localRotation = _swingRest * Quaternion.Euler(ang, ang * 0.2f, 0f);
            }
            else
            {
                _swing.localRotation = Quaternion.Slerp(_swing.localRotation, _swingRest, 22f * Time.deltaTime);
            }
        }

        void EnsureSwing()
        {
            if (_swingResolved) return;
            _swingResolved = true;
            _swing = FindSwing("HP_WM") ?? FindSwing("HP_RA") ?? FindSwing("HP_LA");
            if (_swing != null) _swingRest = _swing.localRotation;
        }

        Transform FindSwing(string anchorName)
        {
            var t = transform.Find(anchorName);
            if (t == null) return null;
            return t.childCount > 0 ? t.GetChild(0) : t;
        }

        void Begin(int hit)
        {
            IsAttacking = true;
            IsInRecovery = false;
            PendingHit = hit;
            _hitApplied = false;
            _hitAt = Time.time + _stats.Startup;
            _lastRecover = _stats.RecoverAt(hit);
            _busyUntil = _hitAt + _lastRecover;
            _windowUntil = _busyUntil + ChainWindow;
            _nextHit = hit + 1;
            if (_nextHit > 2) _nextHit = 0;

            var victim = FindVictim();
            Vector3 face = victim != null ? victim.Aim.position - Body.position : Body.forward;
            face.y = 0f;
            if (face.sqrMagnitude > 0.01f)
            {
                Body.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);
                _lungeDir = face.normalized;
            }
            else _lungeDir = Flatten(Body.forward);
            _lungeLeft = _stats.LungeDistance;
            Debug.Log($"[Step1] combo start hit={hit} startup={_stats.Startup:0.00} reach={_stats.Reach:0.00}");
        }

        void ApplyHit(int hit)
        {
            _hitApplied = true;
            IsInRecovery = true;
            float dmg = _stats.DamageAt(hit);
            float stop = _stats.HitStopAt(hit);
            var victim = FindVictim();
            if (victim != null && _stats.InReach(Body, victim.Aim.position, victim.BodyRadius))
            {
                victim.ApplyHit(dmg, Body.position, hit);
                if (Vitals != null)
                {
                    Vitals.AddCharge(ChargePerHit);
                    Vitals.NotifyCombat();
                }
                if (stop > 0f) _hitStopUntil = Time.unscaledTime + stop;
                if (CameraRig != null) CameraRig.Nudge(-Body.forward * 0.18f + Vector3.up * 0.04f);
                Debug.Log($"[Step1] hit {victim.Label} dmg={dmg} health={victim.Health} charge={(Vitals != null ? Vitals.Charge : 0f)} combo={hit}");
            }
            else
            {
                Debug.Log($"[Step1] swing miss combo={hit}");
            }
        }

        CombatTarget FindVictim()
        {
            CombatTarget locked = null;
            if (Targeting != null && Targeting.Target != null)
            {
                locked = Targeting.Target.GetComponent<CombatTarget>()
                         ?? Targeting.Target.GetComponentInParent<CombatTarget>();
                if (locked != null && locked.IsTargetable && _stats.InReach(Body, locked.Aim.position, locked.BodyRadius))
                    return locked;
            }

            CombatTarget best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.IsTargetable) continue;
                if (t.GetComponentInParent<GuardianMotor>() != null) continue;
                if (!_stats.InReach(Body, t.Aim.position, t.BodyRadius)) continue;
                float score = t.Priority * 100f - Horizontal(t.Aim);
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        float Horizontal(Transform t)
        {
            var a = transform.position; a.y = 0f;
            var b = t.position; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        static Vector3 Flatten(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward; }
    }
}
