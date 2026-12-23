using System.Collections.Generic;
using UnityEngine;

namespace ThreeRealms
{
    /// <summary>
    /// Three-hit basic combo driven by a WeaponProfile (reach, arc, timing, lunge, hit weight).
    /// Each swing has weight: a quick pull-back, a fast strike with the whole upper body twisting
    /// into it and a step forward, a contact freeze, camera shake, a trail, knockback and flinch on
    /// the target, then a short follow-through and recover. The finisher gets more of each.
    /// Greybox poses only (transform rotation); no animation assets.
    /// </summary>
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
        public float SwingElapsed => _animT;
        public float CurrentStartup => _startup;
        public float CurrentRecover => _lastRecover;
        public event System.Action<int, float, float> SwingStarted;

        WeaponStats _stats;
        float _windowUntil;
        float _busyUntil;
        float _hitStopUntil;
        float _hitAt;
        float _lastRecover = 0.2f;
        float _startup = 0.09f;
        int _nextHit;
        float _attackBufT = -10f;
        float _clock;
        /// <summary>Short buffer: a press is remembered this long (real time) and a newer press replaces it.</summary>
        public const float BufferWindow = 0.25f;
        public bool Buffered => Time.unscaledTime - _attackBufT <= BufferWindow;
        public void ClearBuffered() => _attackBufT = -10f;
        bool _hitApplied;
        Vector3 _lungeDir;
        float _lungeLeft;
        float _lungeRate;
        float _lungeStartAt;
        float _animT;
        float _poseWeight;

        // Pose rig: the weapon anchor swings about the hilt; the upper body twists and leans.
        Transform _weapon;
        Quaternion _weaponRest;
        readonly List<Transform> _upper = new List<Transform>();
        readonly List<Vector3> _upperPos = new List<Vector3>();
        readonly List<Quaternion> _upperRot = new List<Quaternion>();
        TrailRenderer _trail;
        bool _rigResolved;
        bool _useAnimator;
        GuardianMotor _motor;

        static readonly Vector3 Hip = new Vector3(0f, 0.9f, 0f);

        // Degrees: weapon pitch / weapon yaw / body yaw / body pitch, at windup, strike end, follow-through.
        // Hit 0: diagonal cut. Hit 1: reverse sweep. Hit 2: overhead finisher with a big lean.
        struct Pose { public float WP, WY, BY, BP; public Pose(float a, float b, float c, float d) { WP = a; WY = b; BY = c; BP = d; } }
        static readonly Pose[] Wind = { new Pose(-42f, 28f, 30f, -4f), new Pose(-32f, -48f, -32f, -4f), new Pose(-100f, 8f, 10f, -18f) };
        static readonly Pose[] Strike = { new Pose(72f, -34f, -28f, 8f), new Pose(58f, 64f, 32f, 8f), new Pose(104f, -8f, -10f, 28f) };
        static readonly Pose[] Follow = { new Pose(84f, -44f, -34f, 10f), new Pose(70f, 80f, 38f, 10f), new Pose(118f, -10f, -12f, 32f) };

        void Awake()
        {
            if (Input == null) Input = GetComponent<FrameInput>();
            if (Vitals == null) Vitals = GetComponent<FrameVitals>();
            if (Targeting == null) Targeting = GetComponent<StickyTargeting>();
            if (Dodge == null) Dodge = GetComponent<DodgeController>();
            if (Body == null) Body = transform;
            _motor = GetComponent<GuardianMotor>();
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
            _hitApplied = false;
            _lungeLeft = 0f;
            _nextHit = 0;
            _windowUntil = 0f;
            _busyUntil = 0f;
            _hitStopUntil = 0f;
            if (_trail != null) _trail.emitting = false;
        }

        public void Tick()
        {
            if (_stats == null) ResolveProfile();

            // Local contact freeze: the attacker's own clock stops (the target holds still too);
            // nothing else slows down. No Time.timeScale.
            if (!IsInHitStop) _clock += Time.deltaTime;

            // Buffer first (real time), so a press during a dodge or the contact freeze is never lost.
            if (Input != null && Input.AttackPressed) _attackBufT = Time.unscaledTime;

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

            if (!IsAttacking && Buffered)
            {
                ClearBuffered();
                int hit = _nextHit;
                if (hit < 0 || hit > 2) hit = 0;
                Begin(hit);
            }

            if (IsAttacking && !_hitApplied && _clock >= _hitAt)
                ApplyHit(PendingHit);

            if (IsAttacking && _clock >= _busyUntil)
            {
                IsAttacking = false;
                IsInRecovery = false;
                if (Buffered)
                {
                    ClearBuffered();
                    int hit = _nextHit;
                    if (hit < 0 || hit > 2) hit = 0;
                    Begin(hit);
                    return;
                }
            }

            if (_clock > _windowUntil && !IsAttacking)
                _nextHit = 0;

            TickLunge();
        }

        void TickLunge()
        {
            if (_lungeLeft <= 0f || _clock < _lungeStartAt || IsInHitStop) return;
            float step = Mathf.Min(_lungeLeft, _lungeRate * Time.deltaTime);
            _lungeLeft -= step;
            var delta = _lungeDir * step;
            if (_motor != null) _motor.AddPlanarBurst(delta);
            else transform.position += delta;
        }

        // ---------- Pose ----------

        void LateUpdate()
        {
            EnsureRig();
            if (_weapon == null) return;

            if (IsAttacking && !IsInHitStop) _animT += Time.deltaTime;

            if (IsAttacking)
            {
                if (_trail != null) _trail.emitting = _animT >= _startup * 0.55f && _animT <= _startup + _lastRecover * 0.55f;
            }
            else if (_trail != null) _trail.emitting = false;

            // When a Humanoid Animator drives the Guardian rig, do not overwrite bone transforms with greybox poses.
            if (_useAnimator) return;

            float target = IsAttacking ? 1f : 0f;
            _poseWeight = Mathf.MoveTowards(_poseWeight, target, (IsAttacking ? 20f : 7f) * Time.unscaledDeltaTime);

            Pose p = default;
            if (IsAttacking)
            {
                int h = Mathf.Clamp(PendingHit, 0, 2);
                p = Sample(h, _animT, _startup, _lastRecover);
            }

            if (!IsAttacking && _poseWeight <= 0.001f)
            {
                _lastPose = default;
            }
            else if (IsAttacking) _lastPose = p;

            float w = _poseWeight;
            var use = new Pose(_lastPose.WP * w, _lastPose.WY * w, _lastPose.BY * w, _lastPose.BP * w);
            ApplyPose(use);
        }

        Pose _lastPose;

        static float EaseOut(float k) { k = Mathf.Clamp01(k); return 1f - (1f - k) * (1f - k); }
        static float EaseIn(float k) { k = Mathf.Clamp01(k); return k * k * k; }
        static float Smooth(float k) { k = Mathf.Clamp01(k); return k * k * (3f - 2f * k); }

        static Pose Lerp(Pose a, Pose b, float k)
        {
            return new Pose(Mathf.Lerp(a.WP, b.WP, k), Mathf.Lerp(a.WY, b.WY, k), Mathf.Lerp(a.BY, b.BY, k), Mathf.Lerp(a.BP, b.BP, k));
        }

        /// <summary>Pull-back (slow-ish ease out), fast strike (ease in), short follow-through, then back to rest.</summary>
        static Pose Sample(int hit, float a, float startup, float recover)
        {
            float windEnd = startup * 0.6f;
            Pose z = default;
            if (a < windEnd) return Lerp(z, Wind[hit], EaseOut(a / Mathf.Max(0.001f, windEnd)));
            if (a < startup) return Lerp(Wind[hit], Strike[hit], EaseIn((a - windEnd) / Mathf.Max(0.001f, startup - windEnd)));
            float f = a - startup;
            float follow = Mathf.Max(0.06f, recover * 0.35f);
            if (f < follow) return Lerp(Strike[hit], Follow[hit], EaseOut(f / follow));
            float rest = Mathf.Max(0.05f, recover - follow);
            return Lerp(Follow[hit], z, Smooth((f - follow) / rest));
        }

        void ApplyPose(Pose p)
        {
            var q = Quaternion.Euler(p.BP, p.BY, 0f);
            for (int i = 0; i < _upper.Count; i++)
            {
                var t = _upper[i];
                if (t == null) continue;
                t.localPosition = Hip + q * (_upperPos[i] - Hip);
                t.localRotation = q * _upperRot[i];
            }
            if (_weapon != null)
                _weapon.localRotation = q * _weaponRest * Quaternion.Euler(p.WP, p.WY, 0f);
        }

        void EnsureRig()
        {
            if (_rigResolved) return;
            _rigResolved = true;
            var anim = GetComponentInChildren<Animator>();
            _useAnimator = anim != null && anim.runtimeAnimatorController != null;

            var hp = GetComponent<FrameHardpoints>();
            _weapon = hp != null ? hp.GetAnchor(HardpointId.WM) : null;
            if (_weapon == null) _weapon = transform.Find("HP_WM");

            if (!_useAnimator)
            {
                foreach (var n in new[] { "Torso", "Head", "HP_CO", "HP_CH", "HP_LA", "HP_RA", "HP_SM" })
                {
                    var t = transform.Find(n);
                    if (t == null) continue;
                    _upper.Add(t); _upperPos.Add(t.localPosition); _upperRot.Add(t.localRotation);
                }
                if (_weapon != null)
                {
                    _weaponRest = _weapon.localRotation;
                    _upper.Add(_weapon); _upperPos.Add(_weapon.localPosition); _upperRot.Add(Quaternion.identity);
                }
            }
            if (_weapon != null) BuildTrail();
        }

        void BuildTrail()
        {
            float len = _stats != null ? _stats.VisualLength : 3.25f;
            var go = new GameObject("BladeTrail");
            go.transform.SetParent(_weapon, false);
            go.transform.localPosition = new Vector3(0f, 0f, len);
            _trail = go.AddComponent<TrailRenderer>();
            _trail.time = 0.16f;
            _trail.minVertexDistance = 0.06f;
            _trail.alignment = LineAlignment.View;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(1f, 0f));
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            var mat = Resources.Load<Material>("TrailUnlit");
            if (mat != null) _trail.sharedMaterial = mat;
            _trail.emitting = false;
        }

        // ---------- Swing ----------

        void Begin(int hit)
        {
            IsAttacking = true;
            IsInRecovery = false;
            PendingHit = hit;
            _hitApplied = false;
            _animT = 0f;
            _startup = _stats.StartupAt(hit);
            _hitAt = _clock + _startup;
            _lastRecover = _stats.RecoverAt(hit);
            _busyUntil = _hitAt + _lastRecover;
            _windowUntil = _busyUntil + ChainWindow;
            _nextHit = hit + 1;
            if (_nextHit > 2) _nextHit = 0;
            if (_trail != null) _trail.Clear();

            var victim = FindVictim();
            if (victim == null) victim = FindAssist();   // swing turns toward a near enemy even if not facing it (Genshin-style assist)
            _assist = victim;
            Vector3 face = victim != null ? victim.Aim.position - Body.position : Body.forward;
            face.y = 0f;
            float gap = float.PositiveInfinity;
            if (face.sqrMagnitude > 0.01f)
            {
                if (victim != null) gap = face.magnitude - victim.BodyRadius - 0.9f;
                Body.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);
                _lungeDir = face.normalized;
            }
            else _lungeDir = Flatten(Body.forward);

            // Step the whole body into the strike (after the pull-back), without walking through the target.
            float lunge = Mathf.Max(0f, Mathf.Min(_stats.LungeAt(hit), gap));
            _lungeLeft = lunge;
            float strikeTime = Mathf.Max(0.03f, _startup * 0.4f);
            _lungeStartAt = _clock + _startup * 0.6f;
            _lungeRate = lunge / strikeTime;
            SwingStarted?.Invoke(hit, _startup, _lastRecover);
            Debug.Log($"[Step1] combo start hit={hit} startup={_startup:0.00} reach={_stats.Reach:0.00} lunge={lunge:0.00}");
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
                float kb = _stats.KnockbackAt(hit);
                float fl = _stats.FlinchAt(hit);
                victim.ApplyHit(dmg, Body.position, hit, kb, fl, stop);
                if (Vitals != null)
                {
                    Vitals.AddCharge(ChargePerHit);
                    Vitals.NotifyCombat();
                }
                if (stop > 0f) _hitStopUntil = Time.unscaledTime + stop; // local freeze (attacker + target)
                if (CameraRig != null)
                {
                    CameraRig.Nudge(-Body.forward * (0.12f + 0.08f * hit) + Vector3.up * 0.04f);
                    CameraRig.Shake(_stats.ShakeAt(hit), _stats.ShakeTimeAt(hit));
                }
                Debug.Log($"[Step1] hit {victim.Label} dmg={dmg} health={victim.Health} charge={(Vitals != null ? Vitals.Charge : 0f)} combo={hit} stop={stop:0.000} shake={_stats.ShakeAt(hit):0.00} kb={kb:0.0} flinch={fl:0.00}");
            }
            else
            {
                // A whiff still feels like a swing: a little shake, no freeze.
                if (CameraRig != null) CameraRig.Shake(_stats.ShakeAt(hit) * 0.25f, 0.08f);
                string near = "none";
                float nd = float.PositiveInfinity;
                foreach (var t in CombatTarget.All)
                {
                    if (t == null || !t.IsTargetable || t.GetComponentInParent<GuardianMotor>() != null) continue;
                    var to = t.Aim.position - Body.position; to.y = 0f;
                    if (to.magnitude < nd) { nd = to.magnitude; near = $"{t.Label} d={to.magnitude:0.0} ang={Vector3.Angle(Flatten(Body.forward), to):0}"; }
                }
                Debug.Log($"[Step1] swing miss combo={hit} nearest={near}");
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
            if (best == null && _assist != null && _assist.IsTargetable
                && _stats.InReach(Body, _assist.Aim.position, _assist.BodyRadius))
                best = _assist;
            return best;
        }

        CombatTarget _assist;
        const float AssistRange = 4.6f; // centre distance within which a swing will turn toward and step at an enemy

        CombatTarget FindAssist()
        {
            CombatTarget best = null;
            float bestD = AssistRange;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.IsTargetable || t.GetComponentInParent<GuardianMotor>() != null) continue;
                var to = t.Aim.position - Body.position; to.y = 0f;
                float d = to.magnitude;
                if (d < bestD) { bestD = d; best = t; }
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
