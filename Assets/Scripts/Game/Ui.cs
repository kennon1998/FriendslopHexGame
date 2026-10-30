using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>Small IMGUI kit: reference-height scaling, flat panels and cached styles.</summary>
    public static class Ui
    {
        public const float RefHeight = 900f;
        public static readonly Color Panel = new Color(0.18f, 0.14f, 0.12f, 0.92f);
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

        public static GUIStyle Label => label ??= new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true, normal = { textColor = Color.white } };
        public static GUIStyle Title => title ??= new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        public static GUIStyle Button => button ??= new GUIStyle(GUI.skin.button) { fontSize = 20 };
        public static GUIStyle Field => field ??= new GUIStyle(GUI.skin.textField) { fontSize = 22, alignment = TextAnchor.MiddleLeft };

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
