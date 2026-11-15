using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>Small IMGUI kit: reference-height scaling, flat panels and cached styles.</summary>
    public static class Ui
    {
        public const float RefHeight = 900f;
        public static readonly Color Panel = new Color(0.055f, 0.045f, 0.04f, 0.98f);
        public static readonly Color Lane = new Color(0.447f, 0.361f, 0.325f); // #725c53, the board lane brown
        public static readonly Color Sea = new Color(0.525f, 0.918f, 0.992f);  // #86eafd

        static GUIStyle label, title, button, field;

        /// <summary>Scales the GUI to the reference height and returns the screen width in GUI units.</summary>
        public static float BeginScaled()
        {
            float scale = Screen.height / RefHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            return Screen.width / scale;
        }

        /// <summary>Screen pixels (origin top left, as Input gives after flipping y) to GUI units.</summary>
        public static Vector2 ToGui(Vector2 pixelsTopLeft) => pixelsTopLeft / (Screen.height / RefHeight);

        public static void Box(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static GUIStyle Label => label ??= new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = Color.white } };
        public static GUIStyle Title => title ??= new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        public static GUIStyle Button => button ??= new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };
        public static GUIStyle Field => field ??= new GUIStyle(GUI.skin.textField) { fontSize = 24, alignment = TextAnchor.MiddleLeft };

        // ---- menu and lobby skin (textures from the model kit; flat fallbacks if they are missing) ----

        public static readonly Color Cream = new Color(0.97f, 0.92f, 0.80f);
        static GUIStyle menuPanel, menuButton;

        public static GUIStyle MenuPanel
        {
            get
            {
                if (menuPanel == null)
                {
                    var kit = ModelKit.Instance;
                    menuPanel = new GUIStyle { border = new RectOffset(40, 40, 40, 40) };
                    menuPanel.normal.background = kit != null ? kit.Panel : null;
                }
                return menuPanel;
            }
        }

        public static GUIStyle MenuButton
        {
            get
            {
                if (menuButton == null)
                {
                    var kit = ModelKit.Instance;
                    menuButton = new GUIStyle(Button) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                    if (kit != null && kit.ButtonNormal != null)
                    {
                        menuButton.border = new RectOffset(26, 26, 26, 26);
                        menuButton.normal.background = kit.ButtonNormal;
                        menuButton.hover.background = kit.ButtonHover;
                        menuButton.active.background = kit.ButtonPressed;
                        menuButton.focused.background = kit.ButtonNormal;
                        menuButton.onNormal.background = kit.ButtonPressed;   // selected toggles
                        menuButton.onHover.background = kit.ButtonPressed;
                        menuButton.onActive.background = kit.ButtonPressed;
                        foreach (var state in new[] { menuButton.normal, menuButton.hover, menuButton.active, menuButton.focused,
                                                      menuButton.onNormal, menuButton.onHover, menuButton.onActive })
                            state.textColor = Cream;
                    }
                }
                return menuButton;
            }
        }

        /// <summary>Walnut menu panel, or the flat panel colour if the texture is missing.</summary>
        public static void MenuBox(Rect r)
        {
            if (MenuPanel.normal.background != null) GUI.Box(r, GUIContent.none, MenuPanel);
            else Box(r, Panel);
        }

        /// <summary>Player-colour hex badge (falls back to a square swatch).</summary>
        public static void Badge(Rect r, Color colour)
        {
            var kit = ModelKit.Instance;
            if (kit == null || kit.HexBadge == null) { Box(r, colour); return; }
            var old = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(r, kit.HexBadge, ScaleMode.ScaleToFit, true);
            GUI.color = old;
        }

        public static bool Btn(Rect r, string text, bool enabled = true)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && enabled;
            bool clicked = GUI.Button(r, text, Button);
            GUI.enabled = was;
            return clicked;
        }
    }
}
