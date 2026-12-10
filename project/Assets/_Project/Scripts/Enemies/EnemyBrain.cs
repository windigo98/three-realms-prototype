using UnityEngine;

namespace ThreeRealms
{
    public enum EnemyState
    {
        Idle, Patrol, Notice, Approach, Strafe, Telegraph, Attack, Recover, Stagger, Dead
    }

    public enum EnemyKind { Walker, Pylon }

    /// <summary>
    /// Framework-level enemy AI: Idle/Patrol → Notice → Approach → Strafe/Circle →
    /// Telegraph → Attack → Recover. Skill over speed: telegraphed hits, positioning,
    /// a cooldown, and a shared attack token so only one enemy swings at a time.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class EnemyBrain : MonoBehaviour
    {
        public EnemyKind Kind = EnemyKind.Walker;
        public string Label = "walker";
        public Transform Player;
        public CombatTarget Self;
        public CharacterController Controller;
        public float WalkSpeed = 3.2f;
        public float TurnSpeedDeg = 360f;
        public float NoticeRange = 16f;
        public float LoseRange = 22f;
        public float PreferredRange = 3.0f;
        public float PreferredRangeSlack = 0.6f;
        public float NoticeDuration = 0.45f;
        public float TelegraphDuration = 0.6f;
        public float AttackDuration = 0.18f;
        public float RecoverDuration = 0.85f;
        public float AttackCooldown = 1.9f;
        public float AttackDamage = 10f;
        public float AttackReach = 3.2f;
        public float AttackArc = 90f;
        public float StaggerHits = 3;
        public float StaggerDuration = 0.45f;
        public float RespawnDelay = 5.5f;
        public float PatrolRadius = 5f;
        public bool Mobile = true;

        public EnemyState State { get; private set; } = EnemyState.Idle;
        public bool HasToken { get; private set; }

        Vector3 _home;
        Vector3 _patrolA;
        Vector3 _patrolB;
        Vector3 _strafeSide;
        Vector3 _spawnPos;
        Quaternion _spawnRot;
        float _stateEnd;
        float _cooldownUntil;
        float _respawnAt;
        int _hitsSinceStagger;
        float _vert;
        Renderer[] _renderers;
        Color[] _baseColors;
        GameObject _marker;
        EnemyState _logged = (EnemyState)(-1);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Awake()
        {
            if (Self == null) Self = GetComponent<CombatTarget>();
            if (Controller == null) Controller = GetComponent<CharacterController>();
            _spawnPos = transform.position;
            _spawnRot = transform.rotation;
            _home = transform.position;
            _patrolA = _home + transform.right * PatrolRadius;
            _patrolB = _home - transform.right * PatrolRadius;
            CacheColors();
            if (Self != null)
            {
                Self.Hit += OnHit;
                Self.Died += OnDied;
            }
        }

        void OnDestroy()
        {
            if (Self != null)
            {
                Self.Hit -= OnHit;
                Self.Died -= OnDied;
            }
            ReleaseToken();
            DestroyMarker();
        }

        void Start()
        {
            if (Player == null)
            {
                var motor = FindAnyObjectByType<GuardianMotor>();
                if (motor != null) Player = motor.transform;
            }
            Enter(Mobile ? EnemyState.Patrol : EnemyState.Idle);
        }

        void Update()
        {
            if (State == EnemyState.Dead)
            {
                if (Time.time >= _respawnAt) Respawn();
                return;
            }

            TickState();
            TickMove();
        }

        void TickState()
        {
            bool playerClose = PlayerInRange(NoticeRange);
            bool playerLost = !PlayerInRange(LoseRange);

            switch (State)
            {
                case EnemyState.Idle:
                case EnemyState.Patrol:
                    if (playerClose) Enter(EnemyState.Notice);
                    else if (Mobile && Time.time >= _stateEnd) Enter(EnemyState.Patrol);
                    break;

                case EnemyState.Notice:
                    if (Time.time >= _stateEnd)
                        Enter(Mobile ? EnemyState.Approach : EnemyState.Telegraph);
                    break;

                case EnemyState.Approach:
                    if (playerLost) Enter(EnemyState.Patrol);
                    else if (DistanceToPlayer() <= PreferredRange + PreferredRangeSlack)
                        Enter(EnemyState.Strafe);
                    break;

                case EnemyState.Strafe:
                    if (playerLost) Enter(EnemyState.Patrol);
                    else if (DistanceToPlayer() > PreferredRange + PreferredRangeSlack * 2f)
                        Enter(EnemyState.Approach);
                    else if (Time.time >= _cooldownUntil && AttackTokenBank.TryAcquire())
                    {
                        HasToken = true;
                        Enter(EnemyState.Telegraph);
                    }
                    break;

                case EnemyState.Telegraph:
                    if (Time.time >= _stateEnd) Enter(EnemyState.Attack);
                    break;

                case EnemyState.Attack:
                    if (Time.time >= _stateEnd) Enter(EnemyState.Recover);
                    break;

                case EnemyState.Recover:
                case EnemyState.Stagger:
                    if (Time.time >= _stateEnd)
                        Enter(playerLost ? (Mobile ? EnemyState.Patrol : EnemyState.Idle)
                                         : (Mobile ? EnemyState.Strafe : EnemyState.Idle));
                    break;
            }
        }

        void TickMove()
        {
            Vector3 wish = Vector3.zero;
            float speed = WalkSpeed;
            switch (State)
            {
                case EnemyState.Patrol:
                    wish = Toward(CloserPatrol());
                    break;
                case EnemyState.Approach:
                    wish = Toward(PlayerPos());
                    break;
                case EnemyState.Strafe:
                    wish = StrafeWish();
                    speed = WalkSpeed * 0.85f;
                    break;
                case EnemyState.Telegraph:
                    FacePlayer(TurnSpeedDeg * 1.2f);
                    break;
                case EnemyState.Attack:
                    wish = Toward(PlayerPos());
                    speed = WalkSpeed * 1.6f; // short commit step, still slower than the player
                    break;
                case EnemyState.Recover:
                    wish = -Toward(PlayerPos());
                    speed = WalkSpeed * 0.7f;
                    break;
            }

            if (Kind == EnemyKind.Pylon) wish = Vector3.zero;

            if (wish.sqrMagnitude > 0.01f && (State == EnemyState.Patrol || State == EnemyState.Approach || State == EnemyState.Strafe || State == EnemyState.Recover))
                FaceDir(wish, TurnSpeedDeg);

            ApplyMove(wish, speed);
        }

        void Enter(EnemyState next)
        {
            if (State == EnemyState.Telegraph || State == EnemyState.Attack)
            {
                if (next != EnemyState.Telegraph && next != EnemyState.Attack)
                    ReleaseToken();
            }

            State = next;
            switch (next)
            {
                case EnemyState.Idle:
                    _stateEnd = Time.time + 0.8f;
                    Flash(Color.white);
                    DestroyMarker();
                    break;
                case EnemyState.Patrol:
                    _stateEnd = Time.time + Random.Range(2.2f, 3.8f);
                    Flash(Color.white);
                    DestroyMarker();
                    break;
                case EnemyState.Notice:
                    _stateEnd = Time.time + NoticeDuration;
                    Flash(new Color(1f, 0.85f, 0.2f));
                    Log("notice");
                    break;
                case EnemyState.Approach:
                    _stateEnd = Time.time + 4f;
                    Flash(Color.white);
                    break;
                case EnemyState.Strafe:
                    _strafeSide = (Random.value < 0.35f ? -1f : 1f) * Vector3.Cross(Vector3.up, Toward(PlayerPos()));
                    if (_strafeSide.sqrMagnitude < 0.01f) _strafeSide = transform.right;
                    _strafeSide.Normalize();
                    // Sometimes flank behind the player.
                    if (Random.value < 0.35f) _strafeSide = -Toward(PlayerPos());
                    _stateEnd = Time.time + 2.5f;
                    Flash(Color.white);
                    break;
                case EnemyState.Telegraph:
                    _stateEnd = Time.time + TelegraphDuration;
                    Flash(new Color(1f, 0.45f, 0.1f));
                    SpawnMarker();
                    Log("telegraph");
                    break;
                case EnemyState.Attack:
                    _stateEnd = Time.time + AttackDuration;
                    Flash(new Color(0.95f, 0.2f, 0.15f));
                    ResolveAttack();
                    DestroyMarker();
                    _cooldownUntil = Time.time + AttackCooldown;
                    break;
                case EnemyState.Recover:
                    _stateEnd = Time.time + RecoverDuration;
                    Flash(Color.white);
                    break;
                case EnemyState.Stagger:
                    _stateEnd = Time.time + StaggerDuration;
                    Flash(new Color(0.8f, 0.8f, 1f));
                    DestroyMarker();
                    ReleaseToken();
                    Log("stagger");
                    break;
                case EnemyState.Dead:
                    _respawnAt = Time.time + RespawnDelay;
                    Flash(new Color(0.3f, 0.3f, 0.32f));
                    DestroyMarker();
                    ReleaseToken();
                    if (Controller != null) Controller.enabled = false;
                    SetVisible(false);
                    Log("die");
                    break;
            }

            if (_logged != State && next != EnemyState.Patrol && next != EnemyState.Idle && next != EnemyState.Approach && next != EnemyState.Strafe && next != EnemyState.Recover)
                _logged = State;
        }

        void ResolveAttack()
        {
            if (Player == null) { Log("attack miss"); return; }
            var vitals = Player.GetComponent<FrameVitals>();
            var dodge = Player.GetComponent<DodgeController>();
            bool evaded = dodge != null && dodge.Invulnerable;
            bool inRange = InAttackArc(Player.position);
            bool hit = !evaded && inRange && vitals != null && !vitals.IsDead;
            if (hit)
            {
                vitals.ApplyDamage(AttackDamage, Label);
                Log($"attack hit dmg={AttackDamage} playerHealth={vitals.Health}");
            }
            else Log(evaded ? "attack evaded" : "attack miss");
        }

        bool InAttackArc(Vector3 pos)
        {
            var a = transform.position; a.y = 0f;
            var b = pos; b.y = 0f;
            var to = b - a;
            float d = to.magnitude;
            if (d > AttackReach + 0.45f) return false;
            if (Kind == EnemyKind.Pylon) return d <= AttackReach + 0.45f; // ground slam, full circle
            if (d < 0.01f) return true;
            return Vector3.Angle(Flatten(transform.forward), to) <= AttackArc * 0.5f;
        }

        void OnHit(CombatTarget t, float dmg, int combo)
        {
            if (State == EnemyState.Dead) return;
            _hitsSinceStagger++;
            Flash(new Color(1f, 0.9f, 0.5f));
            Log($"hurt dmg={dmg} health={t.Health} combo={combo}");
            if (_hitsSinceStagger >= StaggerHits && State != EnemyState.Stagger)
            {
                _hitsSinceStagger = 0;
                Enter(EnemyState.Stagger);
            }
        }

        void OnDied(CombatTarget t) => Enter(EnemyState.Dead);

        void Respawn()
        {
            transform.SetPositionAndRotation(_spawnPos, _spawnRot);
            if (Controller != null)
            {
                Controller.enabled = true;
                Physics.SyncTransforms();
            }
            if (Self != null) Self.Revive(Self.MaxHealth);
            SetVisible(true);
            _hitsSinceStagger = 0;
            _cooldownUntil = Time.time + 0.6f;
            Enter(Mobile ? EnemyState.Patrol : EnemyState.Idle);
            Log("respawn");
        }

        Vector3 StrafeWish()
        {
            var toPlayer = Toward(PlayerPos());
            float dist = DistanceToPlayer();
            Vector3 ring = Vector3.zero;
            if (dist > PreferredRange + PreferredRangeSlack) ring += toPlayer;
            else if (dist < PreferredRange - PreferredRangeSlack) ring -= toPlayer;
            return (ring + _strafeSide).normalized;
        }

        Vector3 CloserPatrol()
        {
            float da = Horizontal(_patrolA);
            float db = Horizontal(_patrolB);
            var dest = da < 0.6f ? _patrolB : (db < 0.6f ? _patrolA : (da < db ? _patrolA : _patrolB));
            // Switch when close so they walk the segment.
            if (da < 0.8f) return _patrolB;
            if (db < 0.8f) return _patrolA;
            return dest;
        }

        void ApplyMove(Vector3 wish, float speed)
        {
            if (!Mobile || Controller == null || !Controller.enabled) return;
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            // Cheap obstacle slide: if a short capsule-cast hits, bias sideways.
            if (wish.sqrMagnitude > 0.05f && Physics.SphereCast(transform.position + Vector3.up * 0.9f, 0.3f, wish, out var hit, 1.1f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.GetComponentInParent<GuardianMotor>())
                {
                    var slide = Vector3.ProjectOnPlane(wish, hit.normal);
                    slide.y = 0f;
                    if (slide.sqrMagnitude > 0.05f) wish = slide.normalized;
                }
            }

            bool grounded = Controller.isGrounded;
            if (grounded && _vert < 0f) _vert = -2f;
            _vert += -24f * Time.deltaTime;
            var motion = wish * speed * Time.deltaTime;
            motion.y = _vert * Time.deltaTime;
            Controller.Move(motion);
        }

        void SpawnMarker()
        {
            DestroyMarker();
            _marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _marker.name = "TelegraphMarker";
            Object.Destroy(_marker.GetComponent<Collider>());
            float radius = Kind == EnemyKind.Pylon ? AttackReach : Mathf.Max(1.1f, AttackReach * 0.45f);
            var pos = Kind == EnemyKind.Pylon
                ? transform.position
                : transform.position + Flatten(transform.forward) * (AttackReach * 0.55f);
            pos.y = 0.05f;
            _marker.transform.position = pos;
            _marker.transform.localScale = new Vector3(radius * 2f, 0.03f, radius * 2f);
            var mat = GreyboxMaterials.Make(new Color(1f, 0.55f, 0.12f, 0.7f));
            var r = _marker.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        void DestroyMarker()
        {
            if (_marker != null) { Object.Destroy(_marker); _marker = null; }
        }

        void CacheColors()
        {
            _renderers = GetComponentsInChildren<Renderer>();
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                var m = _renderers[i].material;
                _baseColors[i] = m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId)
                    : (m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.gray);
            }
        }

        void Flash(Color c)
        {
            if (_renderers == null) return;
            bool restore = c == Color.white;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
                var m = _renderers[i].material;
                var use = restore ? _baseColors[i] : Color.Lerp(_baseColors[i], c, 0.65f);
                if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, use);
                if (m.HasProperty(ColorId)) m.SetColor(ColorId, use);
            }
        }

        void SetVisible(bool on)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                r.enabled = on;
        }

        void ReleaseToken()
        {
            if (!HasToken) return;
            AttackTokenBank.Release();
            HasToken = false;
        }

        void FacePlayer(float deg) => FaceDir(Toward(PlayerPos()), deg);

        void FaceDir(Vector3 dir, float deg)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            var look = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, deg * Time.deltaTime);
        }

        bool PlayerInRange(float range) => Player != null && DistanceToPlayer() <= range;
        float DistanceToPlayer() => Player == null ? float.PositiveInfinity : Horizontal(Player.position);
        Vector3 PlayerPos() => Player != null ? Player.position : transform.position;
        Vector3 Toward(Vector3 p) { var d = p - transform.position; d.y = 0f; return d.sqrMagnitude > 0.001f ? d.normalized : Vector3.zero; }
        float Horizontal(Vector3 p) { var a = transform.position; a.y = 0f; p.y = 0f; return Vector3.Distance(a, p); }
        static Vector3 Flatten(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward; }

        void Log(string msg)
        {
            Debug.Log($"[Step1] {Label} {msg} state={State}");
        }
    }
}
