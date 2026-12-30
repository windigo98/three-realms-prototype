
using UnityEngine;
using UnityEngine.InputSystem;

namespace ThreeRealms
{
    /// <summary>
    /// Health / Pulse / Charge bars, optional FPS + render-scale readout, touch-safe Settings panel
    /// (Animation set toggle, Look sensitivity slider, Invert Y look, Show FPS, Auto quality),
    /// virtual stick, look drag, and a debug menu.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class GameHud : MonoBehaviour
    {
        public const string PrefShowFps = "TR_ShowFps";
        public bool ShowHitAreas => HitAreaDebug.Show;

        public FrameVitals Vitals;
        public FrameInput Input;
        public FrameHardpoints Hardpoints;
        public QualityTierController Quality;
        public FollowCamera CameraRig;
        public FallRecovery Recovery;
        public GuardianAnimator Anim;

        public bool ShowDebug;
        public bool ShowSettings;
        public bool ShowFps;

        float _fps;
        float _fpsAccum;
        int _fpsFrames;
        int _stickFinger = -1;
        int _lookFinger = -1;
        int _sliderFinger = -1;
        bool _touchSprinting;
        float _touchSprintHoldUntil;
        Vector2 _stickCenter;
        Vector2 _stickValue;
        Vector2 _lookLast;
        bool _snapTestOk;
        string _snapReport = "";
        string _pulseWarn;

        const float StickRadius = 90f;
        const float TouchSprintEnter = 0.87f;
        const float TouchSprintExit = 0.75f;
        const float TouchSprintHold = 0.15f;

        float Scale => Mathf.Clamp(Mathf.Min(Screen.height / 700f, Screen.width / 460f), 0.85f, 2.2f);

        void Awake()
        {
            ShowFps = PlayerPrefs.GetInt(PrefShowFps, 0) == 1;
        }

        public void SetShowFps(bool show)
        {
            ShowFps = show;
            PlayerPrefs.SetInt(PrefShowFps, ShowFps ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log($"[Step1] showFps={ShowFps}");
        }

        GuardianAnimator ResolveAnim()
        {
            if (Anim == null) Anim = FindAnyObjectByType<GuardianAnimator>();
            return Anim;
        }

        void Update()
        {
            _fpsFrames++;
            _fpsAccum += Time.unscaledDeltaTime;
            if (_fpsAccum >= 0.25f)
            {
                _fps = _fpsFrames / _fpsAccum;
                _fpsFrames = 0;
                _fpsAccum = 0f;
            }

            // Poll touches here (before FrameInput) so HIT/DODGE/JUMP and Settings fire the same frame.
            // IMGUI GUI.Button is unreliable on iOS/WebGL with the Input System only.
            if (YardFight.Modal)
            {
                // Result screen owns the pointer; FightOverlay reads the Touchscreen for Retry.
                _stickFinger = -1; _lookFinger = -1; _sliderFinger = -1; _stickValue = Vector2.zero;
                _touchSprinting = false;
                if (Input != null) { Input.UiMove = Vector2.zero; Input.UiSprint = false; Input.UiPointerConsumed = true; }
            }
            else
            {
                HandleTouch(Scale);
                UpdateTouchSprint();
            }

            DamagePopup.Cull();
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f6Key.wasPressedThisFrame) HitAreaDebug.Toggle();
                if (kb.f7Key.wasPressedThisFrame) ResolveAnim()?.ToggleAnimSet();
                if (kb.f8Key.wasPressedThisFrame) LogProbe();
                if (kb.f9Key.wasPressedThisFrame) Quality?.ToggleDebugLowFps();
            }
        }

        void LogProbe()
        {
            float yaw = CameraRig != null ? CameraRig.Yaw : 0f;
            float pitch = CameraRig != null ? CameraRig.Pitch : 0f;
            float sens = CameraRig != null ? CameraRig.SensitivityMultiplier : 1f;
            bool invY = CameraRig != null && CameraRig.InvertVertical;
            var anim = ResolveAnim();
            string state = anim != null ? anim.CurrentStateName : "none";
            string animSet = anim != null ? anim.ActiveSetName : "none";
            string clip = anim != null ? anim.ActiveClipName : "none";
            bool hasMix = anim != null && anim.HasMixamo;
            float speed = anim != null && anim.RigAnimator != null ? anim.RigAnimator.speed : -1f;
            bool hasAnim = anim != null && anim.RigAnimator != null && anim.RigAnimator.runtimeAnimatorController != null;
            bool fitted = Hardpoints != null && Hardpoints.AllFitted();
            var wm = Hardpoints != null ? Hardpoints.GetAnchor(HardpointId.WM) : null;
            string wmPos = wm != null ? $"{wm.position.x:0.00},{wm.position.y:0.00},{wm.position.z:0.00}" : "none";
            var co = Hardpoints != null ? Hardpoints.GetAnchor(HardpointId.CO) : null;
            string coPos = co != null ? $"{co.position.x:0.00},{co.position.y:0.00},{co.position.z:0.00}" : "none";
            string tier = Quality != null ? Quality.Current.ToString() : "none";
            float rScale = Quality != null ? Quality.CurrentRenderScale : 1f;
            bool autoQ = Quality != null && Quality.AutoQuality;
            float smFps = Quality != null ? Quality.SmoothedFps : _fps;
            var motor = anim != null ? anim.Motor : FindAnyObjectByType<GuardianMotor>();
            float velSpd = motor != null ? motor.PlanarSpeed : 0f;
            bool isSprint = motor != null && motor.IsSprinting;
            var sm = Hardpoints != null ? Hardpoints.GetAnchor(HardpointId.SM) : null;
            Vector3 rootFwd = motor != null ? motor.transform.forward : Vector3.forward;
            rootFwd.y = 0f;
            if (rootFwd.sqrMagnitude > 0.0001f) rootFwd.Normalize();
            Vector3 velDir = motor != null ? motor.PlanarVelocity : Vector3.zero;
            velDir.y = 0f;
            float velDeg = velDir.sqrMagnitude > 0.04f ? Mathf.Atan2(velDir.x, velDir.z) * Mathf.Rad2Deg : float.NaN;
            float rootDeg = Mathf.Atan2(rootFwd.x, rootFwd.z) * Mathf.Rad2Deg;
            Vector3 visFwd = (co != null && sm != null) ? (co.position - sm.position) : rootFwd;
            visFwd.y = 0f;
            if (visFwd.sqrMagnitude > 0.0001f) visFwd.Normalize();
            float visDeg = Mathf.Atan2(visFwd.x, visFwd.z) * Mathf.Rad2Deg;
            float faceErr = velDir.sqrMagnitude > 0.04f
                ? Vector3.Angle(velDir.normalized, visFwd)
                : Vector3.Angle(rootFwd, visFwd);
            Debug.Log(
                $"[Step1] probe yaw={yaw:0.0} pitch={pitch:0.0} sens={sens:0.00} invertY={invY} " +
                $"anim={hasAnim} animSet={animSet} hasMixamo={hasMix} state={state} clip={clip} animSpd={speed:0.00} " +
                $"velSpd={velSpd:0.00} sprint={isSprint} stickMag={_stickValue.magnitude:0.00} " +
                $"velDeg={(float.IsNaN(velDeg) ? "nan" : velDeg.ToString("0.0"))} rootDeg={rootDeg:0.0} visDeg={visDeg:0.0} faceErr={faceErr:0.0} " +
                $"showFps={ShowFps} hitAreas={HitAreaDebug.Show} fps={smFps:0.0} autoQ={autoQ} tier={tier} scale={rScale:0.00} " +
                $"hpFitted={fitted} wm={wmPos} co={coPos}");
        }

        void OnGUI()
        {
            float s = Scale;
            var barW = Mathf.Min(220f * s, Screen.width * 0.40f);
            var barH = 16f * s;
            float x = 16f * s;
            float y = 14f * s;

            DrawBar(new Rect(x, y, barW, barH), Vitals != null ? $"Health {Mathf.CeilToInt(Vitals.Health)}/{Mathf.RoundToInt(Vitals.MaxHealth)}" : "Health", Vitals != null ? Vitals.Health01 : 0f,
                new Color(0.75f, 0.25f, 0.25f), new Color(0.35f, 0.1f, 0.1f), s);
            y += barH + 8f * s;
            DrawBar(new Rect(x, y, barW, barH), "Pulse", Vitals != null ? Vitals.Pulse01 : 0f,
                new Color(0.25f, 0.65f, 0.95f), new Color(0.08f, 0.2f, 0.35f), s);
            y += barH + 8f * s;
            DrawBar(new Rect(x, y, barW, barH), "Charge", Vitals != null ? Vitals.Charge01 : 0f,
                new Color(0.95f, 0.75f, 0.2f), new Color(0.28f, 0.2f, 0.05f), s);

            if (ShowFps)
            {
                float dispFps = Quality != null ? Quality.SmoothedFps : _fps;
                string tierShort = Quality != null ? Quality.Current.ToString() : "Med";
                float rScale = Quality != null ? Quality.CurrentRenderScale : 1f;
                var fpsStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(14 * s), alignment = TextAnchor.UpperRight, fontStyle = FontStyle.Bold };
                fpsStyle.normal.textColor = dispFps >= 28f ? Color.white : new Color(1f, 0.5f, 0.4f);
                GUI.Label(new Rect(Screen.width - 250f * s, 8f * s, 236f * s, 26f * s),
                    $"FPS {dispFps:0.0} | {rScale:0.00}x {tierShort}", fpsStyle);
            }

            DrawStick(s);
            DrawButtons(s);
            DrawPopups(s);

            // Visual-only top-right buttons; clicks & touches are handled in HandleTouch so iOS works reliably.
            var btnStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(14 * s), fontStyle = FontStyle.Bold };
            GUI.Box(SettingsBtnRect(s), ShowSettings ? "Settings ^" : "Settings", btnStyle);
            GUI.Box(DebugRect(s), ShowDebug ? "Debug ^" : "Debug", btnStyle);

            // Big phone-tappable animation set toggle right under Settings (visible without opening Settings).
            var anim = ResolveAnim();
            if (anim != null)
            {
                var ar = AnimBtnRect(s);
                var prevCol = GUI.color;
                GUI.color = anim.UseMixamo ? new Color(0.16f, 0.55f, 0.68f, 0.94f) : new Color(0.20f, 0.24f, 0.30f, 0.92f);
                GUI.DrawTexture(ar, WhiteTex());
                GUI.color = prevCol;
                var animBtnStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = Mathf.RoundToInt(14 * s),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                animBtnStyle.normal.textColor = anim.UseMixamo ? new Color(0.85f, 0.99f, 1f) : Color.white;
                GUI.Box(ar, anim.UseMixamo ? "ANIM: MIXAMO" : "ANIM: STANDARD", animBtnStyle);
            }

            if (ShowSettings) DrawSettingsPanel(s);
            if (ShowDebug) DrawDebug(s);

            if (!string.IsNullOrEmpty(_pulseWarn) && Time.unscaledTime < 0.01f) _pulseWarn = null;

            DrawFallFlash();
        }

        void DrawFallFlash()
        {
            if (Recovery == null || Recovery.Flash01 <= 0f) return;
            var prev = GUI.color;
            GUI.color = new Color(0.06f, 0.07f, 0.09f, Recovery.Flash01 * 0.82f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), WhiteTex());
            GUI.color = prev;
        }

        // --- Layout helpers (all in IMGUI top-left coordinates) ---

        Rect SettingsBtnRect(float s)
        {
            float top = ShowFps ? 34f * s : 12f * s;
            float w = 104f * s;
            float h = 36f * s;
            return new Rect(Screen.width - 14f * s - w, top, w, h);
        }

        Rect DebugRect(float s)
        {
            var sr = SettingsBtnRect(s);
            float w = 82f * s;
            return new Rect(sr.x - 8f * s - w, sr.y, w, sr.height);
        }

        Rect AnimBtnRect(float s)
        {
            var sr = SettingsBtnRect(s);
            float w = Mathf.Min(194f * s, Screen.width * 0.46f);
            float h = 56f * s;
            return new Rect(Screen.width - 14f * s - w, sr.yMax + 8f * s, w, h);
        }

        Rect DebugPanelRect(float s)
        {
            float w = Mathf.Min(320f * s, Screen.width - 32f * s);
            return new Rect(16f * s, 110f * s, w, 260f * s);
        }

        struct SettingsLayout
        {
            public Rect Panel;
            public Rect CloseBtn;
            public Rect AnimBtn;
            public Rect SensLabel;
            public Rect SensMinus;
            public Rect SensTrack;
            public Rect SensPlus;
            public Rect InvertBtn;
            public Rect FpsBtn;
            public Rect AutoQualityBtn;
            public Rect HitAreaBtn;
            public Rect StatusLabel;
        }

        SettingsLayout GetSettingsLayout(float s)
        {
            float pad = 12f * s;
            float w = Mathf.Min(312f * s, Screen.width - 24f * s);
            float rowH = 38f * s;
            float gap = 8f * s;
            float h = pad + 32f * s + gap      // header
                    + rowH + gap               // anim set
                    + 22f * s + rowH + gap     // sens label + slider row
                    + rowH + gap               // invert Y
                    + rowH + gap               // show FPS
                    + rowH + gap               // auto quality
                    + rowH + gap               // show hit areas
                    + 22f * s + pad;           // status line

            float top = AnimBtnRect(s).yMax + 8f * s;
            if (top + h > Screen.height - 12f * s)
                top = Mathf.Max(12f * s, Screen.height - h - 12f * s);
            float left = Mathf.Clamp(Screen.width - 12f * s - w, 12f * s, Mathf.Max(12f * s, Screen.width - w - 12f * s));

            var L = new SettingsLayout();
            L.Panel = new Rect(left, top, w, h);
            float ix = left + pad;
            float iw = w - pad * 2f;
            float cy = top + pad;

            float closeW = 36f * s;
            L.CloseBtn = new Rect(left + w - pad - closeW, cy, closeW, 32f * s);
            cy += 32f * s + gap;

            L.AnimBtn = new Rect(ix, cy, iw, rowH);
            cy += rowH + gap;

            L.SensLabel = new Rect(ix, cy, iw, 22f * s);
            cy += 22f * s;

            float stepW = 38f * s;
            L.SensMinus = new Rect(ix, cy, stepW, rowH);
            L.SensPlus = new Rect(ix + iw - stepW, cy, stepW, rowH);
            L.SensTrack = new Rect(ix + stepW + 6f * s, cy, iw - (stepW + 6f * s) * 2f, rowH);
            cy += rowH + gap;

            L.InvertBtn = new Rect(ix, cy, iw, rowH);
            cy += rowH + gap;

            L.FpsBtn = new Rect(ix, cy, iw, rowH);
            cy += rowH + gap;

            L.AutoQualityBtn = new Rect(ix, cy, iw, rowH);
            cy += rowH + gap;

            L.HitAreaBtn = new Rect(ix, cy, iw, rowH);
            cy += rowH + gap;

            L.StatusLabel = new Rect(ix, cy, iw, 22f * s);
            return L;
        }

        void DrawSettingsPanel(float s)
        {
            var L = GetSettingsLayout(s);
            var prev = GUI.color;
            GUI.color = new Color(0.08f, 0.10f, 0.14f, 0.92f);
            GUI.DrawTexture(L.Panel, WhiteTex());
            GUI.color = prev;
            GUI.Box(L.Panel, "");

            var titleStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            titleStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(L.Panel.x + 12f * s, L.CloseBtn.y, L.Panel.width - 60f * s, L.CloseBtn.height), "Settings", titleStyle);

            var btnStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(14 * s), fontStyle = FontStyle.Bold };
            GUI.Box(L.CloseBtn, "X", btnStyle);

            var anim = ResolveAnim();
            string animLabel = anim == null ? "Anim: Standard"
                : (anim.HasMixamo ? $"Anim: {anim.ActiveSetName}  (tap to switch)" : "Anim: Standard (only)");
            GUI.Box(L.AnimBtn, animLabel, btnStyle);

            float sens = CameraRig != null ? CameraRig.SensitivityMultiplier : 1f;
            var labelStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13 * s), alignment = TextAnchor.MiddleLeft };
            labelStyle.normal.textColor = Color.white;
            GUI.Label(L.SensLabel, $"Look sensitivity: {sens:0.00}x", labelStyle);

            GUI.Box(L.SensMinus, "-", btnStyle);
            GUI.Box(L.SensPlus, "+", btnStyle);

            // Slider track + fill + knob
            float t = Mathf.InverseLerp(FollowCamera.MinSensitivity, FollowCamera.MaxSensitivity, sens);
            float trackH = 10f * s;
            float trackY = L.SensTrack.y + (L.SensTrack.height - trackH) * 0.5f;
            var trackRect = new Rect(L.SensTrack.x, trackY, L.SensTrack.width, trackH);
            GUI.color = new Color(0.25f, 0.28f, 0.34f, 1f);
            GUI.DrawTexture(trackRect, WhiteTex());
            GUI.color = new Color(0.32f, 0.72f, 0.98f, 1f);
            GUI.DrawTexture(new Rect(trackRect.x, trackRect.y, trackRect.width * t, trackRect.height), WhiteTex());
            float knobW = 16f * s;
            float knobH = 26f * s;
            float knobX = trackRect.x + trackRect.width * t - knobW * 0.5f;
            float knobY = L.SensTrack.y + (L.SensTrack.height - knobH) * 0.5f;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(knobX, knobY, knobW, knobH), WhiteTex());
            GUI.color = prev;

            bool invY = CameraRig != null && CameraRig.InvertVertical;
            GUI.Box(L.InvertBtn, invY ? "Invert Y look: ON" : "Invert Y look: OFF", btnStyle);
            GUI.Box(L.FpsBtn, ShowFps ? "Show FPS: ON" : "Show FPS: OFF", btnStyle);

            bool autoQ = Quality != null && Quality.AutoQuality;
            GUI.Box(L.AutoQualityBtn, autoQ ? "Auto quality: ON" : "Auto quality: OFF", btnStyle);
            GUI.Box(L.HitAreaBtn, HitAreaDebug.Show ? "Show hit areas: ON" : "Show hit areas: OFF", btnStyle);

            string tier = Quality != null ? Quality.Current.ToString() : "Medium";
            float rScale = Quality != null ? Quality.CurrentRenderScale : 1f;
            var subStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(12 * s), alignment = TextAnchor.MiddleLeft };
            subStyle.normal.textColor = new Color(0.80f, 0.84f, 0.90f);
            GUI.Label(L.StatusLabel, $"Tier: {tier}  |  Render scale: {rScale:0.00}x", subStyle);
        }

        bool HandleSettingsPointer(int id, Vector2 screen, bool began, bool held, bool ended, float s)
        {
            var gui = ToGui(screen);

            // Continue dragging slider even if finger drifts slightly off the track
            if (_sliderFinger == id)
            {
                if (held && CameraRig != null)
                {
                    var L = GetSettingsLayout(s);
                    float t = Mathf.Clamp01((gui.x - L.SensTrack.x) / Mathf.Max(1f, L.SensTrack.width));
                    float v = Mathf.Lerp(FollowCamera.MinSensitivity, FollowCamera.MaxSensitivity, t);
                    v = Mathf.Round(v * 20f) / 20f; // 0.05x increments
                    CameraRig.SetSensitivity(v);
                }
                if (ended) _sliderFinger = -1;
                return true;
            }

            if (Pad(SettingsBtnRect(s), 6f * s).Contains(gui))
            {
                if (began)
                {
                    ShowSettings = !ShowSettings;
                    if (ShowSettings) ShowDebug = false;
                }
                return true;
            }

            if (Pad(DebugRect(s), 6f * s).Contains(gui))
            {
                if (began)
                {
                    ShowDebug = !ShowDebug;
                    if (ShowDebug) ShowSettings = false;
                }
                return true;
            }

            if (!ShowSettings)
            {
                if (Pad(AnimBtnRect(s), 6f * s).Contains(gui))
                {
                    if (began) ResolveAnim()?.ToggleAnimSet();
                    return true;
                }
                return false;
            }

            var layout = GetSettingsLayout(s);
            if (!Pad(layout.Panel, 6f * s).Contains(gui))
            {
                if (Pad(AnimBtnRect(s), 6f * s).Contains(gui))
                {
                    if (began) ResolveAnim()?.ToggleAnimSet();
                    return true;
                }
                return false;
            }

            if (began)
            {
                if (layout.CloseBtn.Contains(gui))
                {
                    ShowSettings = false;
                }
                else if (layout.AnimBtn.Contains(gui))
                {
                    ResolveAnim()?.ToggleAnimSet();
                }
                else if (layout.SensMinus.Contains(gui) && CameraRig != null)
                {
                    CameraRig.SetSensitivity(Mathf.Round((CameraRig.SensitivityMultiplier - 0.25f) * 20f) / 20f);
                }
                else if (layout.SensPlus.Contains(gui) && CameraRig != null)
                {
                    CameraRig.SetSensitivity(Mathf.Round((CameraRig.SensitivityMultiplier + 0.25f) * 20f) / 20f);
                }
                else if (layout.SensTrack.Contains(gui) && CameraRig != null)
                {
                    _sliderFinger = id;
                    float t = Mathf.Clamp01((gui.x - layout.SensTrack.x) / Mathf.Max(1f, layout.SensTrack.width));
                    float v = Mathf.Lerp(FollowCamera.MinSensitivity, FollowCamera.MaxSensitivity, t);
                    v = Mathf.Round(v * 20f) / 20f;
                    CameraRig.SetSensitivity(v);
                }
                else if (layout.InvertBtn.Contains(gui) && CameraRig != null)
                {
                    CameraRig.SetInvertVertical(!CameraRig.InvertVertical);
                }
                else if (layout.FpsBtn.Contains(gui))
                {
                    SetShowFps(!ShowFps);
                }
                else if (layout.AutoQualityBtn.Contains(gui) && Quality != null)
                {
                    Quality.SetAutoQuality(!Quality.AutoQuality);
                }
                else if (layout.HitAreaBtn.Contains(gui))
                {
                    HitAreaDebug.Toggle();
                }
            }
            return true;
        }

        void ActionRects(float s, out Rect hit, out Rect dodge, out Rect jump)
        {
            // IMGUI space: origin top-left, same as GUI.Box.
            // Thumb cluster, bottom-right:
            //   [DODGE] [JUMP]
            //           [HIT ]
            float bw = 88f * s, bh = 88f * s;
            float gap = 12f * s;
            float ax = Screen.width - 16f * s - bw;
            float ay = Screen.height - 16f * s - bh;
            hit = new Rect(ax, ay, bw, bh);
            jump = new Rect(ax, ay - gap - bh, bw, bh);
            dodge = new Rect(ax - 16f * s - bw, ay - 10f * s, bw, bh);
        }

        static Vector2 ToGui(Vector2 screen) => new Vector2(screen.x, Screen.height - screen.y);

        bool InActionButtons(Vector2 screen, float s, out bool hitBtn, out bool dodgeBtn, out bool jumpBtn)
        {
            ActionRects(s, out var hit, out var dodge, out var jump);
            var gui = ToGui(screen);
            hitBtn = hit.Contains(gui);
            dodgeBtn = dodge.Contains(gui);
            jumpBtn = jump.Contains(gui);
            return hitBtn || dodgeBtn || jumpBtn;
        }

        static Rect Pad(Rect r, float p) => new Rect(r.x - p, r.y - p, r.width + p * 2f, r.height + p * 2f);

        bool InDebugPanel(Vector2 screen, float s)
        {
            var gui = ToGui(screen);
            return ShowDebug && DebugPanelRect(s).Contains(gui);
        }

        bool InActionZone(Vector2 screen, float s)
        {
            // Guard only the actual HIT / DODGE / JUMP button cluster with a small padding
            // so the rest of the right side stays free for camera look drag.
            ActionRects(s, out var hit, out var dodge, out var jump);
            var gui = ToGui(screen);
            float p = 8f * s;
            return Pad(hit, p).Contains(gui) || Pad(dodge, p).Contains(gui) || Pad(jump, p).Contains(gui);
        }

        void PressAction(bool hitBtn, bool dodgeBtn, bool jumpBtn)
        {
            if (Input == null) return;
            if (hitBtn) Input.UiAttack = true;
            if (jumpBtn) Input.UiJump = true;
            if (dodgeBtn)
            {
                Input.UiDodge = true;
                if (Vitals != null && Vitals.Pulse < 5f) _pulseWarn = "Need 5 Pulse";
            }
        }

        void UpdateTouchSprint()
        {
            if (Input == null) return;
            if (_stickFinger < 0)
            {
                _touchSprinting = false;
                Input.UiSprint = false;
                return;
            }
            float mag = _stickValue.magnitude;
            float now = Time.unscaledTime;
            if (mag < 0.18f)
            {
                _touchSprinting = false;
            }
            else if (!_touchSprinting)
            {
                if (mag >= TouchSprintEnter)
                {
                    _touchSprinting = true;
                    _touchSprintHoldUntil = now + TouchSprintHold;
                }
            }
            else
            {
                if (mag >= TouchSprintExit)
                    _touchSprintHoldUntil = now + TouchSprintHold;
                else if (now >= _touchSprintHoldUntil)
                    _touchSprinting = false;
            }
            Input.UiSprint = _touchSprinting;
        }

        void HandleTouch(float s)
        {
            if (Input == null) return;
            bool usedPointer = false;

            if (Touchscreen.current != null)
            {
                foreach (var t in Touchscreen.current.touches)
                {
                    if (!t.press.isPressed && !t.press.wasPressedThisFrame && !t.press.wasReleasedThisFrame) continue;
                    var pos = t.position.ReadValue();
                    int id = t.touchId.ReadValue();
                    var phasePressed = t.press.isPressed;
                    var began = t.press.wasPressedThisFrame;
                    var ended = t.press.wasReleasedThisFrame;
                    usedPointer = true;

                    if (HandleSettingsPointer(id, pos, began, phasePressed, ended, s))
                    {
                        Input.UiPointerConsumed = true;
                        continue;
                    }
                    if (InDebugPanel(pos, s))
                    {
                        Input.UiPointerConsumed = true;
                        continue;
                    }
                    if (InActionZone(pos, s) || id == _stickFinger || id == _lookFinger)
                        Input.UiPointerConsumed = true;
                    RoutePointer(id, pos, began, phasePressed, ended, s);
                }
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                var pos = mouse.position.ReadValue();
                bool down = mouse.leftButton.isPressed;
                bool began = mouse.leftButton.wasPressedThisFrame;
                bool ended = mouse.leftButton.wasReleasedThisFrame;
                if (down || began || ended)
                {
                    if (HandleSettingsPointer(1002, pos, began, down, ended, s))
                    {
                        Input.UiPointerConsumed = true;
                        usedPointer = true;
                    }
                    else if (InDebugPanel(pos, s))
                    {
                        Input.UiPointerConsumed = true;
                        usedPointer = true;
                    }
                    else if (InActionButtons(pos, s, out var hitBtn, out var dodgeBtn, out var jumpBtn))
                    {
                        Input.UiPointerConsumed = true;
                        if (began) PressAction(hitBtn, dodgeBtn, jumpBtn);
                        usedPointer = true;
                    }
                    else if (down && pos.x < Screen.width * 0.4f && pos.y < Screen.height * 0.55f)
                    {
                        // Click-drag on the left half as a stick when no dedicated stick finger (editor / desktop).
                        if (Touchscreen.current == null || Touchscreen.current.touches.Count == 0)
                        {
                            Input.UiPointerConsumed = true;
                            RoutePointer(1001, pos, began, true, ended, s);
                            usedPointer = true;
                        }
                    }
                    else if (InActionZone(pos, s))
                    {
                        Input.UiPointerConsumed = true;
                    }
                }
                if (!down && _stickFinger == 1001)
                {
                    _stickFinger = -1;
                    _stickValue = Vector2.zero;
                    Input.UiMove = Vector2.zero;
                }
                if (!down && _sliderFinger == 1002)
                {
                    _sliderFinger = -1;
                }
            }

            if (!usedPointer && _stickFinger < 0)
            {
                _stickValue = Vector2.zero;
            }
        }

        void RoutePointer(int id, Vector2 pos, bool began, bool held, bool ended, float s)
        {
            // Action buttons first so look-drag / stick never steal HIT/DODGE/JUMP,
            // including a second finger while the stick is held.
            if (InActionButtons(pos, s, out var hitBtn, out var dodgeBtn, out var jumpBtn))
            {
                if (began) PressAction(hitBtn, dodgeBtn, jumpBtn);
                return;
            }
            if (id != _stickFinger && id != _lookFinger && InActionZone(pos, s))
                return;

            if (began)
            {
                bool inStickArea = pos.x < Screen.width * 0.45f && pos.y < Screen.height * 0.55f;
                if (inStickArea && _stickFinger < 0)
                {
                    _stickFinger = id;
                    _stickCenter = pos;
                    _stickValue = Vector2.zero;
                    if (Input != null) Input.UiPointerConsumed = true;
                }
                else if (!inStickArea && _lookFinger < 0)
                {
                    // Upper-left, upper-right, and lower-right outside action buttons all orbit the camera.
                    _lookFinger = id;
                    _lookLast = pos;
                    if (Input != null) Input.UiPointerConsumed = true;
                }
            }

            if (held && id == _stickFinger)
            {
                var delta = pos - _stickCenter;
                var r = StickRadius * s;
                if (delta.magnitude > r) delta = delta.normalized * r;
                _stickValue = delta / r;
                if (Input != null) Input.UiMove = _stickValue;
            }
            if (held && id == _lookFinger)
            {
                var delta = pos - _lookLast;
                _lookLast = pos;
                if (Input != null)
                {
                    float invScale = 1f / Mathf.Max(0.85f, s);
                    var scaled = delta * invScale;
                    Input.UiLook += new Vector2(
                        scaled.x * Input.TouchLookSensitivity,
                        scaled.y * Input.TouchLookSensitivity * Input.TouchLookVerticalScale
                    );
                }
            }

            if (ended)
            {
                if (id == _stickFinger)
                {
                    _stickFinger = -1;
                    _stickValue = Vector2.zero;
                    if (Input != null) Input.UiMove = Vector2.zero;
                }
                if (id == _lookFinger) _lookFinger = -1;
            }
        }

        void DrawStick(float s)
        {
            float r = StickRadius * s;
            if (_stickFinger < 0 && (Input == null || Input.Move.sqrMagnitude < 0.01f))
            {
                // Resting ghost stick, bottom-left.
                var rest = new Vector2(110f * s, 130f * s);
                DrawRing(rest, r, new Color(1f, 1f, 1f, 0.20f));
                DrawDisc(rest, 26f * s, new Color(1f, 1f, 1f, 0.24f));
                return;
            }
            var center = _stickFinger >= 0 ? _stickCenter : new Vector2(110f * s, 130f * s);
            bool sprinting = _touchSprinting || (Input != null && Input.Sprint);
            if (sprinting)
            {
                DrawRing(center, r + 6f * s, new Color(0.32f, 0.88f, 1f, 0.38f));
                DrawDisc(center, r, new Color(0.28f, 0.82f, 1f, 0.16f));
                DrawRing(center, r, new Color(0.45f, 0.94f, 1f, 0.85f));
            }
            else
            {
                DrawDisc(center, r, new Color(1f, 1f, 1f, 0.10f));
                DrawRing(center, r, new Color(1f, 1f, 1f, 0.32f));
            }
            var knob = center + _stickValue * r;
            DrawDisc(knob, 28f * s, sprinting ? new Color(0.72f, 0.97f, 1f, 0.78f) : new Color(1f, 1f, 1f, 0.50f));
        }

        void DrawButtons(float s)
        {
            var style = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(18 * s), fontStyle = FontStyle.Bold };
            ActionRects(s, out var hit, out var dodge, out var jump);
            // Visual only. Input is handled in HandleTouch so multi-touch + iOS work.
            GUI.Box(hit, "HIT", style);
            GUI.Box(dodge, "DODGE", style);
            GUI.Box(jump, "JUMP", style);
        }

        void DrawPopups(float s)
        {
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(22 * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            foreach (var p in DamagePopup.Active)
            {
                if (p == null) continue;
                var sp = cam.WorldToScreenPoint(p.CurrentWorld);
                if (sp.z < 0f) continue;
                var a = 1f - Mathf.Clamp01(p.Age / p.Life);
                style.normal.textColor = new Color(p.Color.r, p.Color.g, p.Color.b, a);
                var r = new Rect(sp.x - 40f * s, Screen.height - sp.y - 24f * s, 80f * s, 40f * s);
                GUI.Label(r, p.Text, style);
            }
        }

        void DrawDebug(float s)
        {
            var box = DebugPanelRect(s);
            GUI.Box(box, "");
            GUILayout.BeginArea(new Rect(box.x + 10f * s, box.y + 8f * s, box.width - 20f * s, box.height - 16f * s));
            var ls = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(14 * s) };
            var bs = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(14 * s) };
            GUILayout.Label("Quality", ls);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Low", bs)) Quality?.SetTier(QualityTier.Low);
            if (GUILayout.Button("Medium", bs)) Quality?.SetTier(QualityTier.Medium);
            if (GUILayout.Button("High", bs)) Quality?.SetTier(QualityTier.High);
            GUILayout.EndHorizontal();
            var cur = Quality != null ? Quality.Current.ToString() : "?";
            var sc = Quality != null ? Quality.CurrentRenderScale : 1f;
            var tgt = Quality != null ? Quality.TargetFps : 30;
            GUILayout.Label($"Current: {cur} ({sc:0.00}x) target {tgt} fps", ls);

            if (CameraRig != null)
                CameraRig.ReduceMotion = GUILayout.Toggle(CameraRig.ReduceMotion, "Reduce camera shake", ls);

            GUILayout.Space(8);
            GUILayout.Label("Hardpoint snap test", ls);
            if (GUILayout.Button("Unsnap all, then re-snap", bs))
                RunSnapTest();
            GUILayout.Label(_snapReport, ls);
            if (_snapTestOk) GUILayout.Label("All 8 hardpoints SNAP OK", ls);
            GUILayout.EndArea();
        }

        void RunSnapTest()
        {
            if (Hardpoints == null) { _snapReport = "No Frame."; _snapTestOk = false; return; }
            var parts = new System.Collections.Generic.List<FramePart>();
            foreach (var id in HardpointNames.All)
            {
                var p = Hardpoints.GetMounted(id) ?? Hardpoints.Unsnap(id);
                if (p == null)
                {
                    foreach (var fp in Object.FindObjectsByType<FramePart>(FindObjectsSortMode.None))
                        if (fp.Slot == id) { p = fp; break; }
                }
                else
                {
                    p = Hardpoints.GetMounted(id);
                }
            }
            Hardpoints.UnsnapAll();
            foreach (var fp in Object.FindObjectsByType<FramePart>(FindObjectsSortMode.None))
                Hardpoints.Snap(fp);
            _snapTestOk = Hardpoints.AllFitted();
            _snapReport = Hardpoints.SnapReport();
        }

        static void DrawBar(Rect r, string label, float fill, Color on, Color off, float s)
        {
            var prev = GUI.color;
            GUI.color = off;
            GUI.DrawTexture(r, WhiteTex());
            GUI.color = on;
            var inner = new Rect(r.x, r.y, r.width * Mathf.Clamp01(fill), r.height);
            GUI.DrawTexture(inner, WhiteTex());
            GUI.color = prev;
            var st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(11 * s), alignment = TextAnchor.MiddleLeft };
            st.normal.textColor = Color.white;
            GUI.Label(new Rect(r.x + 4f, r.y - 1f, r.width, r.height), label, st);
        }

        static Texture2D _white;
        static Texture2D WhiteTex()
        {
            if (_white == null)
            {
                _white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
                _white.hideFlags = HideFlags.HideAndDontSave;
            }
            return _white;
        }

        static Texture2D _discTex;
        static Texture2D _ringTex;

        static Texture2D DiscTex()
        {
            if (_discTex == null) _discTex = BuildCircleTex(64, false);
            return _discTex;
        }

        static Texture2D RingTex()
        {
            if (_ringTex == null) _ringTex = BuildCircleTex(64, true);
            return _ringTex;
        }

        static Texture2D BuildCircleTex(int size, bool ringOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a;
                    if (ringOnly)
                    {
                        float outer = Mathf.Clamp01((1.0f - d) / 0.08f);
                        float inner = Mathf.Clamp01((d - 0.84f) / 0.08f);
                        a = Mathf.Min(outer, inner);
                    }
                    else
                    {
                        a = Mathf.Clamp01((1.0f - d) / 0.08f);
                    }
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            return tex;
        }

        static void DrawDisc(Vector2 center, float radius, Color c)
        {
            var prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, Screen.height - center.y - radius, radius * 2f, radius * 2f), DiscTex());
            GUI.color = prev;
        }

        static void DrawRing(Vector2 center, float radius, Color c)
        {
            var prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, Screen.height - center.y - radius, radius * 2f, radius * 2f), RingTex());
            GUI.color = prev;
        }
    }
}
