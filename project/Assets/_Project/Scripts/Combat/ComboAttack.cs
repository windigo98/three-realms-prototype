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

        // ---- Blade-path hits ----
        /// <summary>Blade capsule radius (meters) around the hand-to-tip segment.</summary>
        public const float BladeRadiusDefault = 0.35f;
        /// <summary>Forgiveness: locked target must be within this angle of facing (old arc was +/-50 deg).</summary>
        public const float ForgiveHalfAngle = 22f;
        /// <summary>Forgiveness: locked target centre must be within Reach + its radius - this (meters).</summary>
        public const float ForgiveReachShrink = 0.25f;
        public float BladeRadius => BladeRadiusDefault;
        public bool BladeWindowActive => _bladeActive;
        public float BladeWindowEnd => _bladeEnd;
        public int SwingSerial => _swingSerial;
        public int BladeHitsThisSwing => _swingHits.Count;

        readonly Dictionary<CombatTarget, string> _minGapPose = new Dictionary<CombatTarget, string>();
        readonly Dictionary<CombatTarget, float> _minGap = new Dictionary<CombatTarget, float>();
        readonly HashSet<CombatTarget> _swingHits = new HashSet<CombatTarget>();
        bool _bladeActive;
        bool _bladeWindowDone;
        Vector3 _prevBase, _prevTip;
        float _bladeStart, _bladeEnd;
        float _prevT;
        bool _havePrev;
        bool _swingLive;
        bool _swingCancelled;
        int _swingSerial;
        bool _contactFeedbackDone;
        Transform _bladeAnchor;
        GuardianAnimator _guardianAnim;
        HitAreaDebug _hitDebug;
        float _bladeLogNext;

        // Active window per swing, in swing seconds (SwingElapsed). Tuned to visible blade contact per set.
        // Standard (Quaternius): Swing1/2/3. Mixamo: Swing1/2/3.
        // Measured from an offline replay of each swing with the runtime retiming (blade-path-probe).
        static readonly float[] StdActiveStart = { 0.105f, 0.095f, 0.165f };
        static readonly float[] StdActiveEnd   = { 0.175f, 0.155f, 0.290f };
        static readonly float[] MixActiveStart = { 0.225f, 0.270f, 0.140f };
        static readonly float[] MixActiveEnd   = { 0.300f, 0.320f, 0.215f };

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
            if (GetComponent<HitAreaDebug>() == null) gameObject.AddComponent<HitAreaDebug>();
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
            _swingCancelled = true;
            _swingLive = false;
            IsAttacking = false;
            IsInRecovery = false;
            _hitApplied = false;
            _bladeActive = false;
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

            // Blade-path hits are resolved in LateUpdate, after the Animator has posed the rig.
            // The old fixed hit moment still marks the start of recovery (dodge/jump cancel rules unchanged).
            if (IsAttacking && !_hitApplied && _clock >= _hitAt)
            {
                _hitApplied = true;
                IsInRecovery = true;
            }

            if (IsAttacking && _clock >= _busyUntil)
            {
                IsAttacking = false;
                IsInRecovery = false;
                if (!_bladeWindowDone && !_swingCancelled && _swingLive)
                {
                    EndBladeWindow();
                }
                _swingLive = false;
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


        // ---------- Blade-path hits ----------

        void ResolveWindows(int hit)
        {
            int h = Mathf.Clamp(hit, 0, 2);
            if (_guardianAnim == null) _guardianAnim = GetComponent<GuardianAnimator>();
            bool mix = _guardianAnim != null && _guardianAnim.UseMixamo;
            _bladeStart = mix ? MixActiveStart[h] : StdActiveStart[h];
            _bladeEnd = mix ? MixActiveEnd[h] : StdActiveEnd[h];
        }

        /// <summary>Current blade segment: hand (WM hardpoint) to the tip at weapon reach, along the anchor's +Z.</summary>
        public void GetBlade(out Vector3 b, out Vector3 tip)
        {
            if (_bladeAnchor == null)
            {
                var hp = GetComponent<FrameHardpoints>();
                _bladeAnchor = hp != null ? hp.GetAnchor(HardpointId.WM) : null;
                if (_bladeAnchor == null) _bladeAnchor = _weapon;
            }
            float reach = _stats != null ? _stats.Reach : 3.25f;
            if (_bladeAnchor != null)
            {
                b = _bladeAnchor.position;
                tip = b + _bladeAnchor.forward * reach;
            }
            else
            {
                b = Body.position + Vector3.up * 1.2f;
                tip = b + Body.forward * reach;
            }
        }

        void TickBlade()
        {
            if (!IsAttacking)
            {
                if (_bladeActive && !_bladeWindowDone) EndBladeWindow();
                _bladeActive = false;
                return;
            }
            if (_bladeWindowDone) { _bladeActive = false; return; }

            float t = _animT;
            GetBlade(out var b, out var tip);
            if (t < _bladeStart)
            {
                // Remember the pose before the window so a low frame rate cannot skip the window start.
                _prevBase = b;
                _prevTip = tip;
                _prevT = t;
                _havePrev = true;
                return;
            }

            if (!_bladeActive)
            {
                _bladeActive = true;
                if (_havePrev && _prevT < _bladeStart && t > _prevT)
                {
                    // Start the sweep at the window start, interpolated between the last pose before it and this one.
                    float k = Mathf.Clamp01((_bladeStart - _prevT) / (t - _prevT));
                    InterpBlade(_prevBase, _prevTip, b, tip, k, out var sb0, out var st0);
                    SweepAndHit(sb0, st0, b, tip);
                }
                else SweepAndHit(b, tip, b, tip);
                _prevBase = b;
                _prevTip = tip;
                _prevT = t;
            }
            else
            {
                Vector3 eb = b, et = tip;
                if (t > _bladeEnd && t > _prevT)
                {
                    float k = Mathf.Clamp01((_bladeEnd - _prevT) / (t - _prevT));
                    InterpBlade(_prevBase, _prevTip, b, tip, k, out eb, out et);
                }
                SweepAndHit(_prevBase, _prevTip, eb, et);
                _prevBase = b;
                _prevTip = tip;
                _prevT = t;
            }

            if (HitAreaDebug.Show)
            {
                var ga = _guardianAnim != null ? _guardianAnim.RigAnimator : null;
                string nt = "?";
                if (ga != null)
                {
                    var ci = ga.GetCurrentAnimatorClipInfo(0);
                    nt = ga.GetCurrentAnimatorStateInfo(0).normalizedTime.ToString("0.000") + (ga.IsInTransition(0) ? "+tr" + ga.GetNextAnimatorStateInfo(0).normalizedTime.ToString("0.00") : "") + " spd=" + ga.speed.ToString("0.00") + " clip=" + (ci.Length > 0 ? ci[0].clip.name : "?");
                }
                var lb = Body.InverseTransformPoint(b);
                var lt = Body.InverseTransformPoint(tip);
                Debug.Log($"[Step1] blade swing={PendingHit} t={t:0.000} dt={Time.deltaTime:0.000} anim={nt} base=({lb.x:0.00},{lb.y:0.00},{lb.z:0.00}) tip=({lt.x:0.00},{lt.y:0.00},{lt.z:0.00})");
            }

            if (t >= _bladeEnd)
                EndBladeWindow();
        }

        void LogBladeSample(float t, Vector3 b, Vector3 tip)
        {
            var d = tip - Body.position; d.y = 0f;
            var f = Body.forward; f.y = 0f;
            float yaw = Vector3.SignedAngle(f, d, Vector3.up);
            string partInfo = "none";
            var part = _bladeAnchor != null ? _bladeAnchor.Find("Part_WM") : null;
            if (part != null)
            {
                var lp = Body.InverseTransformPoint(part.position);
                var ld = Body.InverseTransformDirection(part.forward);
                partInfo = $"pos=({lp.x:0.00},{lp.y:0.00},{lp.z:0.00}) dir=({ld.x:0.00},{ld.y:0.00},{ld.z:0.00}) scale=({part.lossyScale.x:0.00},{part.lossyScale.y:0.00},{part.lossyScale.z:0.00}) anchorScale={_bladeAnchor.lossyScale.x:0.00}";
            }
            var lb = Body.InverseTransformPoint(b);
            var lt = Body.InverseTransformPoint(tip);
            string set = _guardianAnim != null ? _guardianAnim.ActiveSetName : "?";
            Debug.Log($"[Step1] blade set={set} swing={PendingHit} t={t:0.000} tipYaw={yaw:0} tipDist={d.magnitude:0.00} tipY={tip.y:0.00} base=({lb.x:0.00},{lb.y:0.00},{lb.z:0.00}) tip=({lt.x:0.00},{lt.y:0.00},{lt.z:0.00}) part {partInfo}");
        }


        /// <summary>Blade pose interpolated between two sampled poses (base lerp, direction slerp).</summary>
        static void InterpBlade(Vector3 b0, Vector3 t0, Vector3 b1, Vector3 t1, float k, out Vector3 b, out Vector3 tip)
        {
            b = Vector3.Lerp(b0, b1, k);
            Vector3 d0 = t0 - b0, d1 = t1 - b1;
            float l0 = d0.magnitude, l1 = d1.magnitude;
            if (l0 <= 1e-4f || l1 <= 1e-4f) { tip = Vector3.Lerp(t0, t1, k); return; }
            Vector3 dir = Vector3.Slerp(d0 / l0, d1 / l1, k);
            tip = b + dir * Mathf.Lerp(l0, l1, k);
        }

        /// <summary>Sweep the blade capsule from the previous pose to the current one with interpolated sub-steps.</summary>
        void SweepAndHit(Vector3 b0, Vector3 t0, Vector3 b1, Vector3 t1)
        {
            // Rotate the blade between poses (slerp) instead of sliding it straight, so a fast arc
            // is followed even when the frame rate is low.
            Vector3 d0 = t0 - b0, d1 = t1 - b1;
            float len0 = d0.magnitude, len1 = d1.magnitude;
            float travel = Mathf.Max((b1 - b0).magnitude, (t1 - t0).magnitude);
            float turn = (len0 > 1e-4f && len1 > 1e-4f) ? Vector3.Angle(d0, d1) * Mathf.Deg2Rad * Mathf.Max(len0, len1) : 0f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(travel, turn) / (BladeRadiusDefault * 0.6f)), 1, 32);
            Quaternion q0 = len0 > 1e-4f ? Quaternion.LookRotation(d0 / len0, Mathf.Abs(d0.y / len0) < 0.95f ? Vector3.up : Vector3.right) : Quaternion.identity;
            Quaternion q1 = len1 > 1e-4f ? Quaternion.LookRotation(d1 / len1, Mathf.Abs(d1.y / len1) < 0.95f ? Vector3.up : Vector3.right) : q0;
            for (int i = 0; i <= steps; i++)
            {
                float k = i / (float)steps;
                Vector3 b = Vector3.Lerp(b0, b1, k);
                Vector3 dir = (Quaternion.Slerp(q0, q1, k) * Vector3.forward);
                Vector3 tip = b + dir * Mathf.Lerp(len0, len1, k);
                if (len0 <= 1e-4f || len1 <= 1e-4f) tip = Vector3.Lerp(t0, t1, k);
                foreach (var target in CombatTarget.All)
                {
                    if (target == null || !target.IsTargetable) continue;
                    if (target.GetComponentInParent<GuardianMotor>() != null) continue;
                    if (_swingHits.Contains(target)) continue;
                    BladeSweep.HurtCapsule(target, out var p0, out var p1, out var hr);
                    float dist = BladeSweep.SegmentSegmentDistance(b, tip, p0, p1);
                    if (!_minGap.TryGetValue(target, out var g) || dist - hr < g)
                    {
                        _minGap[target] = dist - hr;
                        _minGapPose[target] = $"t={_animT:0.000} b={Body.InverseTransformPoint(b).ToString("0.00")} tip={Body.InverseTransformPoint(tip).ToString("0.00")} tgt={Body.InverseTransformPoint(target.transform.position).ToString("0.00")}";
                    }
                    if (dist <= BladeRadiusDefault + hr)
                    {
                        _swingHits.Add(target);
                        ApplyBladeHit(target, "blade");
                    }
                }
            }
        }

        void EndBladeWindow()
        {
            _bladeWindowDone = true;
            _bladeActive = false;
            int hit = PendingHit;

            // Forgiveness assist: if the blade touched nobody, a locked target straight ahead and inside
            // the old reach still counts, so touch players do not whiff on animation quirks.
            if (_swingHits.Count == 0)
            {
                var locked = LockedTarget();
                if (locked != null && InForgiveCone(locked))
                {
                    _swingHits.Add(locked);
                    ApplyBladeHit(locked, "forgive");
                }
            }

            if (HitAreaDebug.Show)
            {
                var sb = new System.Text.StringBuilder();
                foreach (var kv in _minGap)
                {
                    if (kv.Key == null) continue;
                    var to = kv.Key.Aim.position - Body.position; to.y = 0f;
                    sb.Append($" {kv.Key.Label}:gap={kv.Value:0.00},d={to.magnitude:0.0},ang={Vector3.SignedAngle(Flatten(Body.forward), to, Vector3.up):0}");
                    if (_minGapPose.TryGetValue(kv.Key, out var pose) && kv.Value < 3f) sb.Append($" [{pose}]");
                }
                Debug.Log($"[Step1] bladegap swing={hit} hits={_swingHits.Count} radius={BladeRadiusDefault:0.00} windows={_bladeStart:0.000}-{_bladeEnd:0.000}" + sb);
            }
            if (_swingHits.Count == 0)
            {
                if (CameraRig != null) CameraRig.Shake(_stats.ShakeAt(hit) * 0.25f, 0.08f);
                string near = "none";
                float nd = float.PositiveInfinity;
                foreach (var t in CombatTarget.All)
                {
                    if (t == null || !t.IsTargetable || t.GetComponentInParent<GuardianMotor>() != null) continue;
                    var to = t.Aim.position - Body.position; to.y = 0f;
                    if (to.magnitude < nd) { nd = to.magnitude; near = $"{t.Label} d={to.magnitude:0.0} ang={Vector3.Angle(Flatten(Body.forward), to):0}"; }
                }
                string set = _guardianAnim != null ? _guardianAnim.ActiveSetName : "?";
                Debug.Log($"[Step1] swing miss combo={hit} set={set} nearest={near}");
            }
        }

        CombatTarget LockedTarget()
        {
            if (Targeting == null || Targeting.Target == null) return null;
            var locked = Targeting.Target.GetComponent<CombatTarget>() ?? Targeting.Target.GetComponentInParent<CombatTarget>();
            return locked != null && locked.IsTargetable ? locked : null;
        }

        bool InForgiveCone(CombatTarget t)
        {
            var a = Body.position; a.y = 0f;
            var p = t.Aim.position; p.y = 0f;
            var to = p - a;
            float d = to.magnitude;
            if (d > _stats.Reach + t.BodyRadius - ForgiveReachShrink) return false;
            if (d <= 0.01f) return true;
            return Vector3.Angle(Flatten(Body.forward), to) <= ForgiveHalfAngle;
        }

        void ApplyBladeHit(CombatTarget victim, string how)
        {
            int hit = PendingHit;
            float dmg = _stats.DamageAt(hit);
            float stop = _stats.HitStopAt(hit);
            float kb = _stats.KnockbackAt(hit);
            float fl = _stats.FlinchAt(hit);
            bool first = !_contactFeedbackDone;
            // Only the first contact of a swing carries the contact freeze; extra targets still take damage.
            victim.ApplyHit(dmg, Body.position, hit, kb, fl, first ? stop : 0f);
            if (first)
            {
                _contactFeedbackDone = true;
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
            }
            if (_hitDebug == null) _hitDebug = GetComponent<HitAreaDebug>();
            if (_hitDebug != null) _hitDebug.NotifyHit();
            string set = _guardianAnim != null ? _guardianAnim.ActiveSetName : "?";
            Debug.Log($"[Step1] hit {victim.Label} dmg={dmg} health={victim.Health} charge={(Vitals != null ? Vitals.Charge : 0f)} combo={hit} stop={stop:0.000} shake={_stats.ShakeAt(hit):0.00} kb={kb:0.0} flinch={fl:0.00} via={how} set={set} t={_animT:0.000} swingHits={_swingHits.Count}");
        }

        // ---------- Pose ----------

        void LateUpdate()
        {
            EnsureRig();
            TickBlade();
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
            // A chained swing must not drop the previous swing's unresolved blade window.
            if (IsAttacking && !_bladeWindowDone && _bladeActive) EndBladeWindow();
            else if (_swingLive && !_bladeWindowDone && !_swingCancelled)
            {
                // Swing ended (or chained) before its blade window closed: finish it now.
                EndBladeWindow();
            }
            IsAttacking = true;
            IsInRecovery = false;
            PendingHit = hit;
            _hitApplied = false;
            _animT = 0f;
            _swingSerial++;
            _swingHits.Clear();
            _minGap.Clear();
            _minGapPose.Clear();
            _bladeActive = false;
            _bladeWindowDone = false;
            _havePrev = false;
            _swingLive = true;
            _swingCancelled = false;
            _contactFeedbackDone = false;
            _bladeLogNext = 0f;
            ResolveWindows(hit);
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
