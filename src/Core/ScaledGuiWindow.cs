using System;
using UnityEngine;

namespace FAPI_QoLMod.Core
{
    /// <summary>
    /// 解像度自動スケーリング(4K〜HD対応)・不透明ダークテーマ・日本語フォント・スクロール対応の
    /// 汎用 IMGUI ウィンドウ基盤。他の Unity Mod にもそのまま流用可能。
    /// </summary>
    public sealed class ScaledGuiWindow
    {
        private readonly int _windowId;
        private readonly float _baseWidth;
        private readonly float _baseMaxHeight;

        private Rect _windowRect;
        private Vector2 _scrollPos = Vector2.zero;

        private Font _font;
        private Texture2D _bgTex;
        private Texture2D _boxTex;
        private Texture2D _btnTex;
        private Texture2D _btnHoverTex;
        private Texture2D _btnActiveTex;
        private bool _initialized;

        public GUIStyle WindowStyle { get; private set; }
        public GUIStyle SectionStyle { get; private set; }
        public GUIStyle HeaderStyle { get; private set; }
        public GUIStyle LabelStyle { get; private set; }
        public GUIStyle StatusStyle { get; private set; }
        public GUIStyle ButtonStyle { get; private set; }
        public GUIStyle ToggleStyle { get; private set; }

        public ScaledGuiWindow(int windowId, float x = 20f, float y = 60f, float baseWidth = 440f, float baseMaxHeight = 780f)
        {
            _windowId = windowId;
            _baseWidth = baseWidth;
            _baseMaxHeight = baseMaxHeight;
            _windowRect = new Rect(x, y, baseWidth, baseMaxHeight);
        }

        public void Draw(string title, float userScaleMultiplier, Action<ScaledGuiWindow> drawTopBar, Action<ScaledGuiWindow> drawBody, string footerNote)
        {
            GUI.depth = -1000;
            EnsureStyles();

            float scale = GetEffectiveScale(userScaleMultiplier);
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            float virtualW = Screen.width / scale;
            float virtualH = Screen.height / scale;

            float winW = Mathf.Min(_baseWidth, virtualW - 20f);
            float winH = Mathf.Min(_baseMaxHeight, virtualH - 40f);
            _windowRect.width = winW;
            _windowRect.height = winH;
            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, virtualW - winW));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, virtualH - winH));

            _windowRect = GUI.Window(
                _windowId,
                _windowRect,
                _ =>
                {
                    drawTopBar?.Invoke(this);
                    GUILayout.Space(4f);
                    _scrollPos = GUILayout.BeginScrollView(_scrollPos);
                    drawBody?.Invoke(this);
                    GUILayout.EndScrollView();

                    if (!string.IsNullOrEmpty(footerNote))
                    {
                        GUILayout.Space(2f);
                        GUILayout.Label(footerNote, LabelStyle);
                    }

                    GUI.DragWindow(new Rect(0f, 0f, 10000f, 28f));
                },
                title,
                WindowStyle);

            GUI.matrix = prevMatrix;
        }

        public void BeginSection(string headerText)
        {
            GUILayout.BeginVertical(SectionStyle);
            GUILayout.Label(headerText, HeaderStyle);
        }

        public void EndSection()
        {
            GUILayout.EndVertical();
        }

        private static float GetEffectiveScale(float userMultiplier)
        {
            float baseScale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2.5f);
            float userMult = Mathf.Clamp(userMultiplier, 0.7f, 2.0f);
            return baseScale * userMult;
        }

        private static Texture2D MakeSolidTex(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            return tex;
        }

        private void EnsureStyles()
        {
            if (_initialized) return;
            _initialized = true;

            _bgTex = MakeSolidTex(new Color(0.09f, 0.11f, 0.16f, 0.95f));
            _boxTex = MakeSolidTex(new Color(0.14f, 0.17f, 0.24f, 0.92f));
            _btnTex = MakeSolidTex(new Color(0.22f, 0.30f, 0.44f, 0.98f));
            _btnHoverTex = MakeSolidTex(new Color(0.30f, 0.42f, 0.60f, 0.98f));
            _btnActiveTex = MakeSolidTex(new Color(0.16f, 0.24f, 0.36f, 0.98f));

            try
            {
                _font = Font.CreateDynamicFontFromOSFont(
                    new[] { "Meiryo UI", "Yu Gothic UI", "Meiryo", "MS Gothic", "Segoe UI", "Arial" }, 16);
            }
            catch
            {
                _font = GUI.skin.font;
            }

            WindowStyle = new GUIStyle(GUI.skin.window)
            {
                font = _font,
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                padding = new RectOffset(12, 12, 28, 12)
            };
            WindowStyle.normal.background = _bgTex;
            WindowStyle.onNormal.background = _bgTex;
            WindowStyle.normal.textColor = Color.white;
            WindowStyle.onNormal.textColor = Color.white;

            SectionStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(10, 10, 8, 8),
                margin = new RectOffset(0, 0, 4, 6)
            };
            SectionStyle.normal.background = _boxTex;

            HeaderStyle = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(1f, 0.88f, 0.42f) }
            };

            LabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 14,
                normal = { textColor = new Color(0.93f, 0.95f, 0.98f) },
                wordWrap = true
            };

            StatusStyle = new GUIStyle(GUI.skin.label)
            {
                font = _font,
                fontSize = 13,
                normal = { textColor = new Color(0.68f, 0.96f, 0.72f) },
                wordWrap = true
            };

            ButtonStyle = new GUIStyle(GUI.skin.button)
            {
                font = _font,
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                padding = new RectOffset(8, 8, 5, 5)
            };
            ButtonStyle.normal.background = _btnTex;
            ButtonStyle.normal.textColor = Color.white;
            ButtonStyle.hover.background = _btnHoverTex;
            ButtonStyle.hover.textColor = Color.white;
            ButtonStyle.active.background = _btnActiveTex;
            ButtonStyle.active.textColor = new Color(0.9f, 0.95f, 1f);

            ToggleStyle = new GUIStyle(GUI.skin.toggle)
            {
                font = _font,
                fontSize = 14,
                padding = new RectOffset(22, 4, 2, 2)
            };
            ToggleStyle.normal.textColor = Color.white;
            ToggleStyle.onNormal.textColor = new Color(0.75f, 1f, 0.78f);
            ToggleStyle.hover.textColor = new Color(1f, 0.95f, 0.75f);
            ToggleStyle.onHover.textColor = new Color(0.85f, 1f, 0.85f);
        }
    }
}
