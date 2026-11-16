using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// The one place for UI colours, type sizes, spacing, radii and motion timings (UI guide, Part 4). Screens build
    /// through <see cref="Ui"/> and read their values from here; no raw colours or font sizes in screen code.
    /// Sizes are in GUI units at the 900-high reference (the guide's 1920x1080 values x 0.833), so the 26 px floor
    /// of the guide is <see cref="Caption"/> = 22 here.
    /// </summary>
    public static class UITheme
    {
        // ---- type scale ----
        public const int Caption = 22, Body = 24, Label = 27, HudNumber = 40, H2 = 40, H1 = 54, Display = 100, Announcer = 134;

        // ---- spacing, radii, panel build ----
        public const float S4 = 4, S8 = 8, S16 = 16, S24 = 24, S32 = 32, S48 = 48, S64 = 64;
        public const float RadiusSmall = 10, RadiusPanel = 18, RadiusHero = 28;
        public const float Border = 4, Lip = 6;
        /// <summary>Safe margin from the screen edge (guide: 5%).</summary>
        public const float Margin = 16;

        // ---- colour ----
        public static readonly Color Panel = new Color(0.13f, 0.09f, 0.065f, 0.96f);
        public static readonly Color PanelBorder = new Color(0.05f, 0.035f, 0.025f, 1f);
        public static readonly Color PanelLip = new Color(0.03f, 0.02f, 0.015f, 0.9f);
        public static readonly Color Inset = new Color(1f, 1f, 1f, 0.07f);
        public static readonly Color Text = new Color(0.98f, 0.95f, 0.87f);
        public static readonly Color TextMuted = new Color(0.82f, 0.76f, 0.66f);
        public static readonly Color Ink = new Color(0.16f, 0.09f, 0.03f);
        public static readonly Color Accent = new Color(1.00f, 0.72f, 0.20f);
        public static readonly Color AccentLip = new Color(0.66f, 0.38f, 0.05f);
        public static readonly Color Secondary = new Color(0.42f, 0.29f, 0.20f);
        public static readonly Color SecondaryLip = new Color(0.23f, 0.15f, 0.10f);
        public static readonly Color Danger = new Color(0.80f, 0.24f, 0.18f);
        public static readonly Color DangerLip = new Color(0.45f, 0.10f, 0.08f);
        public static readonly Color Positive = new Color(0.50f, 0.88f, 0.48f);
        public static readonly Color Negative = new Color(1.00f, 0.42f, 0.36f);
        public static readonly Color Gold = new Color(1.00f, 0.84f, 0.25f);
        public static readonly Color Dim = new Color(0f, 0f, 0f, 0.6f);

        // ---- motion (seconds) ----
        public const float Hover = 0.10f, PressDown = 0.06f, PanelOpen = 0.24f, Punch = 0.22f;
        public const float BannerIn = 0.30f, BannerHold = 1.3f, BannerOut = 0.25f;
        public const float HoverScale = 1.04f, PressScale = 0.96f;

        /// <summary>One switch for all cosmetic UI motion (scales, punches, banner zooms). Fades stay.</summary>
        public static bool ReduceMotion => GameSettings.ReduceMotion;

        // ---- fonts: one rounded heavy display face, one clean sans ----
        static Font display, body;
        public static Font DisplayFont => display != null ? display : display = Resources.Load<Font>("Fonts/TitanOne-Regular");
        public static Font BodyFont => body != null ? body : body = Resources.Load<Font>("Fonts/Lato-Bold");

        public static float OutBack(float k)
        {
            const float c1 = 1.70158f, c3 = c1 + 1;
            k = Mathf.Clamp01(k) - 1;
            return 1 + c3 * k * k * k + c1 * k * k;
        }

        public static float OutCubic(float k)
        {
            k = 1 - Mathf.Clamp01(k);
            return 1 - k * k * k;
        }
    }
}
