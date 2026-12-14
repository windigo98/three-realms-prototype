using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ThreeRealms
{
    public enum FightState { Ready, Active, Cleared, Failed }

    /// <summary>
    /// One real fight in the Bastion yard: a small wave of greybox enemies (EnemyBrain), no respawns
    /// during the wave, a clear timer, a win state, and Retry. Player death offers Retry instead of
    /// auto-respawning so the wave can never get stuck.
    /// </summary>
    [DefaultExecutionOrder(-250)]
    public class YardFight : MonoBehaviour
    {
        public static YardFight Instance;
        public static bool Modal => Instance != null && (Instance.State == FightState.Cleared || Instance.State == FightState.Failed);

        public Transform Root;
        public Transform PlayerBody;
        public GuardianMotor Motor;
        public ComboAttack Combo;
        public DodgeController Dodge;
        public FrameVitals Vitals;
        public FollowCamera CameraRig;
        public FrameInput Input;
        public Vector3 PlayerSpawn = new Vector3(0f, 0.6f, -6f);
        public float ReadyDuration = 1.8f;
        public int MaxAttackTokens = 2;

        public FightState State { get; private set; } = FightState.Ready;
        public readonly List<EnemyBrain> Enemies = new List<EnemyBrain>();
        public float Elapsed { get; private set; }
        public float ClearTime { get; private set; }
        public float ModalSince { get; private set; }
        public float ReadyLeft => Mathf.Max(0f, _readyUntil - Time.unscaledTime);
        public int Total { get; private set; }
        public int Alive { get; private set; }
        public int Attempt { get; private set; }
        public int HitsTaken { get; private set; }

        float _readyUntil;
        float _startT;
        bool _retry;
        float _lastHealth;

        struct Spawn
        {
            public string Label; public int Kind; public Vector3 Pos;
            public Spawn(string l, int k, Vector3 p) { Label = l; Kind = k; Pos = p; }
        }

        // Kind 0 walker (cone swipe), 1 lancer (line thrust), 2 pylon (circle slam).
        static readonly Spawn[] Wave =
        {
            new Spawn("walker-0", 0, new Vector3(-13f, 0f, 14f)),
            new Spawn("walker-1", 0, new Vector3(12f, 0f, 15f)),
            new Spawn("walker-2", 0, new Vector3(0f, 0f, 20f)),
            new Spawn("lancer-0", 1, new Vector3(7f, 0f, 28f)),
            new Spawn("pylon-0", 2, new Vector3(-9f, 0f, 26f)),
        };

        void Awake() { Instance = this; }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            EnemyBrain.Paused = false;
        }

        void Start()
        {
            if (Vitals != null)
            {
                Vitals.Died += OnPlayerDied;
                _lastHealth = Vitals.Health;
            }
            BeginWave();
        }

        public void BeginWave()
        {
            foreach (var e in Enemies)
                if (e != null) Destroy(e.gameObject);
            Enemies.Clear();
            AttackTokenBank.ResetAll();
            AttackTokenBank.MaxInFlight = MaxAttackTokens;
            Attempt++;
            HitsTaken = 0;
            Elapsed = 0f;
            ClearTime = 0f;

            Transform player = PlayerBody;
            foreach (var s in Wave)
            {
                GameObject go;
                if (s.Kind == 1) go = GreyboxEnemies.BuildLancer(s.Pos, Root, player, s.Label);
                else if (s.Kind == 2) go = GreyboxEnemies.BuildPylon(s.Pos, Root, player, s.Label);
                else go = GreyboxEnemies.BuildWalker(s.Pos, Root, player, s.Label);
                var brain = go.GetComponent<EnemyBrain>();
                brain.AllowRespawn = false;
                // Wave enemies always know where the player is, so the wave can never stall.
                brain.NoticeRange = 120f;
                brain.LoseRange = 160f;
                var to = player != null ? player.position - s.Pos : Vector3.back;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f) go.transform.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
                Enemies.Add(brain);
            }
            Total = Enemies.Count;
            Alive = Total;
            State = FightState.Ready;
            _readyUntil = Time.unscaledTime + ReadyDuration;
            EnemyBrain.Paused = true;
            Debug.Log($"[Step1] fight wave attempt={Attempt} enemies={Total} tokens={MaxAttackTokens}");
        }

        public void RequestRetry()
        {
            if (!Modal) return;
            _retry = true;
        }

        void LateUpdate()
        {
            if (!_retry) return;
            _retry = false;
            DoRetry();
        }

        void DoRetry()
        {
            Debug.Log($"[Step1] fight retry after={State} elapsed={Elapsed:0.00}");
            if (Combo != null) { Combo.Cancel(); Combo.ClearBuffered(); }
            if (Dodge != null) Dodge.Cancel();
            if (Motor != null) Motor.Teleport(PlayerSpawn);
            if (Vitals != null) Vitals.ResetForRetry();
            _lastHealth = Vitals != null ? Vitals.Health : 0f;
            if (CameraRig != null) CameraRig.SnapToSubject();
            BeginWave();
        }

        void OnPlayerDied()
        {
            if (State == FightState.Active || State == FightState.Ready) Fail();
        }

        void Fail()
        {
            State = FightState.Failed;
            ClearTime = Elapsed;
            EnterModal();
            Debug.Log($"[Step1] fight failed time={Elapsed:0.00} felled={Total - Alive}/{Total}");
        }

        void Win()
        {
            State = FightState.Cleared;
            ClearTime = Elapsed;
            EnterModal();
            Debug.Log($"[Step1] fight cleared time={ClearTime:0.00} enemies={Total} hitsTaken={HitsTaken}");
        }

        void EnterModal()
        {
            ModalSince = Time.unscaledTime;
            EnemyBrain.Paused = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Input != null) Input.PointerLocked = false;
        }

        void Update()
        {
            DebugKeys();

            if (Vitals != null)
            {
                if (Vitals.Health < _lastHealth - 0.01f) HitsTaken++;
                _lastHealth = Vitals.Health;
            }

            switch (State)
            {
                case FightState.Ready:
                    if (Time.unscaledTime >= _readyUntil)
                    {
                        State = FightState.Active;
                        _startT = Time.unscaledTime;
                        EnemyBrain.Paused = false;
                        Debug.Log($"[Step1] fight start enemies={Total}");
                    }
                    break;

                case FightState.Active:
                    Elapsed = Time.unscaledTime - _startT;
                    int alive = 0;
                    foreach (var e in Enemies)
                    {
                        if (e == null || e.Self == null) continue;
                        if (!e.Self.IsDead) alive++;
                        // Safety: nobody leaves the yard.
                        if (e.transform.position.y < -8f && !e.Self.IsDead)
                        {
                            if (e.Controller != null) e.Controller.enabled = false;
                            e.transform.position = e.HomePosition;
                            if (e.Controller != null) e.Controller.enabled = true;
                        }
                    }
                    Alive = alive;
                    if (Vitals != null && Vitals.IsDead) Fail();
                    else if (Alive == 0) Win();
                    break;
            }
        }

        // Debug / test keys (same idea as the F9 fall test).
        void DebugKeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f10Key.wasPressedThisFrame && State == FightState.Active)
            {
                Debug.Log("[Step1] debug kill all enemies");
                foreach (var e in Enemies)
                    if (e != null && e.Self != null && !e.Self.IsDead) e.Self.ApplyHit(9999f, Vector3.zero, 0);
            }
            if (kb.f11Key.wasPressedThisFrame && State == FightState.Active && Vitals != null)
            {
                Debug.Log("[Step1] debug kill player");
                Vitals.DebugKill();
            }
        }

        public static string FormatTime(float t)
        {
            int m = Mathf.FloorToInt(t / 60f);
            float s = t - m * 60f;
            return $"{m:00}:{s:00.0}";
        }
    }
}
