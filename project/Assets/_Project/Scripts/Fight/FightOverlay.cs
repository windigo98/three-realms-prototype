using UnityEngine;
using UnityEngine.InputSystem;

namespace ThreeRealms
{
    /// <summary>
    /// Fight HUD: timer, enemy count, enemy health bars above their heads, the Yard Cleared / Down
    /// screen, and Retry. Retry reads the Touchscreen directly (like the HIT/DODGE buttons), plus
    /// mouse, keyboard and gamepad. IMGUI only draws.
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public class FightOverlay : MonoBehaviour
    {
        public YardFight Fight;
        public FrameVitals Vitals;

        float _hurtFlash;
        float _lastHealth = -1f;
        bool _loggedRect;
        const float InputDelay = 0.6f;

        float Scale => Mathf.Clamp(Mathf.Min(Screen.height / 700f, Screen.width / 460f), 0.85f, 2.2f);

        Rect RetryRect(float s)
        {
            float w = 300f * s, h = 84f * s;
            return new Rect((Screen.width - w) * 0.5f, Screen.height * 0.5f + 70f * s, w, h);
        }

        static Vector2 ToGui(Vector2 screen) => new Vector2(screen.x, Screen.height - screen.y);

        void Update()
        {
            if (Vitals != null)
            {
                if (_lastHealth >= 0f && Vitals.Health < _lastHealth - 0.01f) _hurtFlash = 1f;
                _lastHealth = Vitals.Health;
            }
            _hurtFlash = Mathf.MoveTowards(_hurtFlash, 0f, Time.unscaledDeltaTime * 3.5f);

            if (Fight == null || !YardFight.Modal)
            {
                _loggedRect = false;
                return;
            }
            float s = Scale;
            if (!_loggedRect)
            {
                _loggedRect = true;
                var rr = RetryRect(s);
                Debug.Log($"[Step1] retry button center=({rr.center.x:0},{rr.center.y:0}) size=({rr.width:0},{rr.height:0}) screen=({Screen.width}x{Screen.height})");
            }
            if (Time.unscaledTime - Fight.ModalSince < InputDelay) return;

            bool go = false;
            var rect = RetryRect(s);

            var ts = Touchscreen.current;
            if (ts != null)
            {
                foreach (var t in ts.touches)
                {
                    if (!t.press.wasPressedThisFrame) continue;
                    if (rect.Contains(ToGui(t.position.ReadValue()))) go = true;
                }
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && rect.Contains(ToGui(mouse.position.ReadValue()))) go = true;
            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame)) go = true;
            var pad = Gamepad.current;
            if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)) go = true;

            if (go) Fight.RequestRetry();
        }

        void OnGUI()
        {
            if (Fight == null) return;
            if (Event.current.type != EventType.Repaint) return;
            float s = Scale;

            DrawHurtFlash();
            DrawEnemyBars(s);
            DrawTopBanner(s);
            if (Fight.State == FightState.Ready) DrawCenterText(s, Fight.ReadyLeft > 0.6f ? "GET READY" : "FIGHT", 0.32f, 54);

            if (YardFight.Modal) DrawResult(s);
        }

        void DrawHurtFlash()
        {
            if (_hurtFlash <= 0f) return;
            var prev = GUI.color;
            GUI.color = new Color(0.8f, 0.05f, 0.05f, _hurtFlash * 0.28f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Tex());
            GUI.color = prev;
        }

        void DrawTopBanner(float s)
        {
            float t = Fight.State == FightState.Ready ? 0f : (YardFight.Modal ? Fight.ClearTime : Fight.Elapsed);
            string line = $"BASTION YARD   {Fight.Alive}/{Fight.Total} left   {YardFight.FormatTime(t)}";
            bool narrow = Screen.width < 620f * s;
            float topY = narrow ? 140f * s : 8f * s;
            int fontSize = Mathf.RoundToInt((narrow ? 16 : 20) * s);
            var st = Style(fontSize, FontStyle.Bold, TextAnchor.UpperCenter, Color.white);
            Shadowed(new Rect(0f, topY, Screen.width, 32f * s), line, st);
        }

        void DrawCenterText(float s, string text, float yFrac, int size)
        {
            var st = Style(Mathf.RoundToInt(size * s), FontStyle.Bold, TextAnchor.MiddleCenter, new Color(1f, 0.95f, 0.8f));
            Shadowed(new Rect(0f, Screen.height * yFrac - 40f * s, Screen.width, 80f * s), text, st);
        }

        void DrawEnemyBars(float s)
        {
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;
            foreach (var e in Fight.Enemies)
            {
                if (e == null || e.Self == null || e.Self.IsDead) continue;
                var wp = e.transform.position + Vector3.up * (e.HeadHeight + 0.35f);
                var sp = cam.WorldToScreenPoint(wp);
                if (sp.z < 0.5f || sp.z > 70f) continue;
                float w = 84f * s, h = 9f * s;
                float x = sp.x - w * 0.5f;
                float y = Screen.height - sp.y - h;
                float frac = e.Self.MaxHealth <= 0f ? 0f : Mathf.Clamp01(e.Self.Health / e.Self.MaxHealth);

                Color fill = new Color(0.86f, 0.22f, 0.20f);
                if (e.State == EnemyState.Telegraph) fill = new Color(1f, 0.58f, 0.12f);
                else if (e.State == EnemyState.Stagger) fill = new Color(0.6f, 0.7f, 1f);

                var prev = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.65f);
                GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), Tex());
                GUI.color = new Color(0.18f, 0.05f, 0.05f, 0.95f);
                GUI.DrawTexture(new Rect(x, y, w, h), Tex());
                GUI.color = fill;
                GUI.DrawTexture(new Rect(x, y, w * frac, h), Tex());
                GUI.color = prev;

                if (e.State == EnemyState.Telegraph)
                {
                    var st = Style(Mathf.RoundToInt(20 * s), FontStyle.Bold, TextAnchor.LowerCenter, new Color(1f, 0.7f, 0.2f));
                    Shadowed(new Rect(sp.x - 20f * s, y - 26f * s, 40f * s, 24f * s), "!", st);
                }
            }
        }

        void DrawResult(float s)
        {
            bool win = Fight.State == FightState.Cleared;
            var prev = GUI.color;
            GUI.color = new Color(0.03f, 0.04f, 0.06f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Tex());
            GUI.color = prev;

            float cy = Screen.height * 0.5f;
            var title = Style(Mathf.RoundToInt(48 * s), FontStyle.Bold, TextAnchor.MiddleCenter,
                win ? new Color(0.75f, 1f, 0.8f) : new Color(1f, 0.6f, 0.55f));
            Shadowed(new Rect(0f, cy - 210f * s, Screen.width, 64f * s), win ? "YARD CLEARED" : "DOWN", title);

            var label = Style(Mathf.RoundToInt(18 * s), FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.85f, 0.88f, 0.92f));
            Shadowed(new Rect(0f, cy - 146f * s, Screen.width, 28f * s), win ? "Clear time" : "Time survived", label);

            var big = Style(Mathf.RoundToInt(64 * s), FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            Shadowed(new Rect(0f, cy - 120f * s, Screen.width, 84f * s), YardFight.FormatTime(Fight.ClearTime), big);

            int felled = Fight.Total - Fight.Alive;
            var info = Style(Mathf.RoundToInt(18 * s), FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.85f, 0.88f, 0.92f));
            Shadowed(new Rect(0f, cy - 30f * s, Screen.width, 28f * s),
                $"Felled {felled} of {Fight.Total}   Hits taken {Fight.HitsTaken}   Attempt {Fight.Attempt}", info);

            var r = RetryRect(s);
            GUI.color = new Color(0.16f, 0.2f, 0.26f, 0.95f);
            GUI.DrawTexture(new Rect(r.x - 3f, r.y - 3f, r.width + 6f, r.height + 6f), Tex());
            GUI.color = win ? new Color(0.22f, 0.5f, 0.34f, 1f) : new Color(0.55f, 0.28f, 0.25f, 1f);
            GUI.DrawTexture(r, Tex());
            GUI.color = prev;
            var bt = Style(Mathf.RoundToInt(30 * s), FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            GUI.Label(r, "RETRY", bt);

            var hint = Style(Mathf.RoundToInt(14 * s), FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.7f, 0.74f, 0.8f));
            GUI.Label(new Rect(0f, r.yMax + 10f * s, Screen.width, 24f * s), "Tap, click, Enter, R, or A / Cross", hint);
        }

        static GUIStyle Style(int size, FontStyle fs, TextAnchor a, Color c)
        {
            var st = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = fs, alignment = a };
            st.normal.textColor = c;
            return st;
        }

        static void Shadowed(Rect r, string text, GUIStyle st)
        {
            var old = st.normal.textColor;
            st.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, st);
            st.normal.textColor = old;
            GUI.Label(r, text, st);
        }

        static Texture2D _tex;
        static Texture2D Tex()
        {
            if (_tex == null)
            {
                _tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _tex.SetPixel(0, 0, Color.white);
                _tex.Apply();
                _tex.hideFlags = HideFlags.HideAndDontSave;
            }
            return _tex;
        }
    }
}
