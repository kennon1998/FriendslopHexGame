using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FriendslopHexGame.Game
{
    public enum ButtonKind { Secondary, Primary, Danger, Cancel }

    /// <summary>
    /// The UI kit (IMGUI): every screen builds its panels, buttons, text and banners through here, with values from
    /// <see cref="UITheme"/>. One chunky rounded panel style, buttons that scale on hover and press with a sound,
    /// numbers that punch when they change, pop-in panels and big centre announcements.
    /// </summary>
    public static class Ui
    {
        public const float RefHeight = 900f;
        public static readonly Color Panel = UITheme.Panel;
        public static readonly Color Lane = new Color(0.447f, 0.361f, 0.325f); // #725c53, the board lane brown
        public static readonly Color Sea = new Color(0.525f, 0.918f, 0.992f);  // #86eafd
        public static readonly Color Cream = UITheme.Text;

        static GUIStyle label, title, button, field, menuPanel, menuButton, measure;

        /// <summary>Scales the GUI to the reference height and returns the screen width in GUI units.</summary>
        public static float BeginScaled()
        {
            float scale = Screen.height / RefHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            return Screen.width / scale;
        }

        /// <summary>Screen pixels (origin top left, as Input gives after flipping y) to GUI units.</summary>
        public static Vector2 ToGui(Vector2 pixelsTopLeft) => pixelsTopLeft / (Screen.height / RefHeight);

        static bool Painting => Event.current.type == EventType.Repaint;
        public static Color Fade(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);

        // ---------------------------------------------------------------- shapes

        /// <summary>Flat fill (small strips and swatches). Panels use <see cref="PanelBox"/>.</summary>
        public static void Box(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>Rounded rectangle; <paramref name="border"/> > 0 draws only an outline of that width.</summary>
        public static void Round(Rect r, Color c, float radius, float border = 0)
        {
            if (!Painting || c.a <= 0.003f) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, c, border, radius);
        }

        /// <summary>The one panel style: rounded, dark border, bottom lip, soft top highlight.</summary>
        public static void PanelBox(Rect r, float alpha = 1f, float radius = UITheme.RadiusPanel)
        {
            if (!Painting) return;
            Round(new Rect(r.x, r.y + UITheme.Lip, r.width, r.height), Fade(UITheme.PanelLip, alpha), radius);
            Round(r, Fade(UITheme.Panel, alpha), radius);
            Round(r, Fade(UITheme.PanelBorder, alpha), radius, UITheme.Border);
            Round(new Rect(r.x + radius * 0.6f, r.y + UITheme.Border + 1, r.width - radius * 1.2f, 2), Fade(Color.white, 0.10f * alpha), 1);
        }

        /// <summary>Lighter inset area inside a panel (rows, value boxes).</summary>
        public static void InsetBox(Rect r) => Round(r, UITheme.Inset, UITheme.RadiusSmall);

        /// <summary>Small rounded tag with a short label, e.g. an award or a resource count.</summary>
        public static void Chip(Rect r, string text, Color fill, Color textColour)
        {
            Round(r, fill, r.height / 2);
            Round(r, Fade(UITheme.PanelBorder, 0.9f), r.height / 2, 2);
            Text(r, text, UITheme.Caption, textColour, TextAnchor.MiddleCenter, false, true);
        }

        // ---------------------------------------------------------------- text

        public static GUIStyle Label => label ??= new GUIStyle(GUI.skin.label)
        {
            font = UITheme.BodyFont, fontSize = UITheme.Body, wordWrap = true, richText = false,
            normal = { textColor = UITheme.Text }, padding = new RectOffset(0, 0, 0, 0),
        };

        public static GUIStyle Title => title ??= new GUIStyle(GUI.skin.label)
        {
            font = UITheme.DisplayFont, fontSize = UITheme.H2, alignment = TextAnchor.MiddleCenter,
            normal = { textColor = UITheme.Text }, clipping = TextClipping.Overflow,
        };

        public static GUIStyle Button => button ??= new GUIStyle(MenuButton);

        public static GUIStyle Field
        {
            get
            {
                if (field == null)
                {
                    field = new GUIStyle(GUI.skin.textField)
                    {
                        font = UITheme.BodyFont, fontSize = UITheme.Body, alignment = TextAnchor.MiddleLeft,
                        padding = new RectOffset(14, 14, 4, 4), border = new RectOffset(12, 12, 12, 12),
                    };
                    var idle = RoundTexture(32, 10, new Color(0.06f, 0.04f, 0.03f, 1f), UITheme.SecondaryLip, 3);
                    var focus = RoundTexture(32, 10, new Color(0.06f, 0.04f, 0.03f, 1f), UITheme.Accent, 3);
                    field.normal.background = field.hover.background = idle;
                    field.focused.background = field.active.background = focus;
                    foreach (var s in new[] { field.normal, field.hover, field.focused, field.active }) s.textColor = UITheme.Text;
                }
                return field;
            }
        }

        /// <summary>
        /// A line or block of text in the theme fonts. <paramref name="display"/> picks the heavy display face;
        /// <paramref name="shadow"/> adds the dark underlay needed over the 3D board.
        /// </summary>
        public static void Text(Rect r, string text, int size, Color colour, TextAnchor anchor = TextAnchor.UpperLeft, bool shadow = false, bool display = false, bool wrap = false)
        {
            if (!Painting || string.IsNullOrEmpty(text)) return;
            measure ??= new GUIStyle();
            measure.font = display ? UITheme.DisplayFont : UITheme.BodyFont;
            measure.fontSize = size;
            measure.alignment = anchor;
            measure.wordWrap = wrap;
            measure.clipping = TextClipping.Overflow;
            if (shadow)
            {
                measure.normal.textColor = new Color(0, 0, 0, 0.6f * colour.a);
                GUI.Label(new Rect(r.x, r.y + 2, r.width, r.height), text, measure);
            }
            measure.normal.textColor = colour;
            GUI.Label(r, text, measure);
        }

        /// <summary>Largest size at or below <paramref name="size"/> that fits the text on one line of this width.</summary>
        public static int FitSize(string text, int size, float width, bool display, int min = 14)
        {
            measure ??= new GUIStyle();
            measure.font = display ? UITheme.DisplayFont : UITheme.BodyFont;
            measure.wordWrap = false;
            measure.fontSize = size;
            float needed = measure.CalcSize(new GUIContent(text)).x;
            return needed <= width ? size : Mathf.Max(min, Mathf.FloorToInt(size * width / needed));
        }

        /// <summary>Text with a dark outline all round, for banners over anything.</summary>
        public static void Outlined(Rect r, string text, int size, Color colour, float thickness, float alpha = 1f)
        {
            if (!Painting) return;
            var dark = new Color(0.08f, 0.04f, 0.02f, alpha);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4;
                Text(new Rect(r.x + Mathf.Cos(a) * thickness, r.y + Mathf.Sin(a) * thickness, r.width, r.height), text, size, dark, TextAnchor.MiddleCenter, false, true);
            }
            Text(new Rect(r.x, r.y + thickness * 1.6f, r.width, r.height), text, size, dark, TextAnchor.MiddleCenter, false, true);
            Text(r, text, size, Fade(colour, alpha), TextAnchor.MiddleCenter, false, true);
        }

        // ---------------------------------------------------------------- buttons

        sealed class Feel { public float Hover, Press; public bool Over; public int Frame; }
        static readonly Dictionary<int, Feel> feels = new Dictionary<int, Feel>();

        static Feel FeelFor(Rect r, string text)
        {
            int key = unchecked(Mathf.RoundToInt(r.x) * 73856093 ^ Mathf.RoundToInt(r.y) * 19349663 ^ (text != null ? text.GetHashCode() : 0));
            if (!feels.TryGetValue(key, out var f))
            {
                if (feels.Count > 600) feels.Clear();
                feels[key] = f = new Feel();
            }
            return f;
        }

        static bool IsCancelWord(string text) => text == "Back" || text == "Close" || text == "Leave" || text == "Decline" || text == "Cancel" || text == "✕";

        /// <summary>
        /// The one button. Hover grows it, pressing sinks it onto its lip, and each state has a sound. A selected
        /// button (tabs, toggles, chosen options) keeps an accent frame and a check mark so it never relies on colour alone.
        /// </summary>
        public static bool Btn(Rect r, string text, bool enabled = true, ButtonKind kind = ButtonKind.Secondary, bool selected = false)
        {
            enabled &= GUI.enabled;
            if (kind == ButtonKind.Secondary && IsCancelWord(text)) kind = ButtonKind.Cancel;
            bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none) && enabled;
            if (clicked) UiSound.Play(kind == ButtonKind.Cancel ? UiSound.Cancel : kind == ButtonKind.Primary ? UiSound.Confirm : UiSound.Press);
            if (!Painting) return clicked;

            var feel = FeelFor(r, text);
            bool over = enabled && r.Contains(Event.current.mousePosition);
            bool down = over && Mouse.current != null && Mouse.current.leftButton.isPressed;
            if (feel.Frame != Time.frameCount)
            {
                // A button that was not drawn last frame starts from rest.
                if (Time.frameCount - feel.Frame > 2) { feel.Hover = 0; feel.Press = 0; feel.Over = false; }
                feel.Frame = Time.frameCount;
                float dt = Time.unscaledDeltaTime;
                feel.Hover = Mathf.MoveTowards(feel.Hover, over ? 1 : 0, dt / UITheme.Hover);
                feel.Press = Mathf.MoveTowards(feel.Press, down ? 1 : 0, dt / UITheme.PressDown);
                if (over && !feel.Over) UiSound.Play(UiSound.Hover);
                feel.Over = over;
            }

            Color face, lip, ink;
            switch (kind)
            {
                case ButtonKind.Primary: face = UITheme.Accent; lip = UITheme.AccentLip; ink = UITheme.Ink; break;
                case ButtonKind.Danger: face = UITheme.Danger; lip = UITheme.DangerLip; ink = UITheme.Text; break;
                default: face = UITheme.Secondary; lip = UITheme.SecondaryLip; ink = UITheme.Text; break;
            }
            if (selected) { face = Color.Lerp(face, UITheme.Accent, 0.35f); }
            face = Color.Lerp(face, Color.white, 0.12f * feel.Hover);
            float alpha = enabled ? 1f : 0.5f;
            float radius = Mathf.Min(UITheme.RadiusSmall + 4, r.height * 0.3f);
            float lipHeight = Mathf.Min(5f, r.height * 0.12f);
            float sink = lipHeight * 0.75f * feel.Press;

            var matrix = GUI.matrix;
            if (!UITheme.ReduceMotion)
            {
                float s = 1 + (UITheme.HoverScale - 1) * UITheme.OutBack(feel.Hover) - (UITheme.HoverScale - UITheme.PressScale) * feel.Press;
                GUIUtility.ScaleAroundPivot(new Vector2(s, s), r.center);
            }
            var body = new Rect(r.x, r.y + sink, r.width, r.height - lipHeight);
            Round(new Rect(r.x, r.y + lipHeight, r.width, r.height - lipHeight), Fade(lip, alpha), radius);
            Round(body, Fade(face, alpha), radius);
            Round(body, Fade(UITheme.PanelBorder, alpha), radius, 2.5f);
            Round(new Rect(body.x + radius * 0.7f, body.y + 4, body.width - radius * 1.4f, 2), Fade(Color.white, 0.22f * alpha), 1);
            if (selected) Round(new Rect(body.x - 2, body.y - 2, body.width + 4, body.height + 4), UITheme.Gold, radius + 2, 3.5f);

            bool lines = text != null && text.IndexOf('\n') >= 0;
            string shown = selected && !lines && r.width > 110 ? "✓ " + text : text;
            int size;
            if (lines) size = Mathf.Min(UITheme.Caption, Mathf.FloorToInt((body.height - 8) / 2.5f));
            else size = FitSize(shown, Mathf.Clamp(Mathf.FloorToInt(body.height * 0.6f), 18, UITheme.Label), body.width - 16, true);
            Text(body, shown, size, Fade(ink, enabled ? 1f : 0.7f), TextAnchor.MiddleCenter, false, !lines);
            GUI.matrix = matrix;
            return clicked;
        }

        /// <summary>A button in a GUILayout column.</summary>
        public static bool LayoutBtn(string text, float height, ButtonKind kind = ButtonKind.Secondary, bool selected = false)
        {
            var r = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.Height(height), GUILayout.ExpandWidth(true));
            GUILayout.Space(6);
            return Btn(r, text, true, kind, selected);
        }

        /// <summary>Themed slider: rounded track, accent fill, chunky knob.</summary>
        public static float Slider(Rect r, float value, float min, float max)
        {
            float next = GUI.HorizontalSlider(r, value, min, max, GUIStyle.none, GUIStyle.none);
            float k = Mathf.InverseLerp(min, max, next);
            var track = new Rect(r.x, r.center.y - 5, r.width, 10);
            Round(track, new Color(0.05f, 0.035f, 0.025f, 1f), 5);
            Round(new Rect(track.x, track.y, Mathf.Max(10, track.width * k), track.height), UITheme.Accent, 5);
            var knob = new Rect(track.x + track.width * k - 11, r.center.y - 11, 22, 22);
            Round(knob, UITheme.Text, 11);
            Round(knob, UITheme.PanelBorder, 11, 2.5f);
            return next;
        }

        // ---------------------------------------------------------------- motion helpers

        sealed class Seen { public int Frame; public float Start; }
        static readonly Dictionary<string, Seen> pops = new Dictionary<string, Seen>();
        static Matrix4x4 popMatrix;

        /// <summary>
        /// Wraps a popup so it scales in (0.9 to 1, OutBack) when it opens. Call <see cref="EndPop"/> after drawing it.
        /// </summary>
        public static void BeginPop(string key, Vector2 pivot)
        {
            popMatrix = GUI.matrix;
            if (!pops.TryGetValue(key, out var seen)) pops[key] = seen = new Seen { Frame = -100 };
            if (Time.frameCount - seen.Frame > 2) seen.Start = Time.unscaledTime;
            seen.Frame = Time.frameCount;
            float k = (Time.unscaledTime - seen.Start) / UITheme.PanelOpen;
            if (k < 1 && !UITheme.ReduceMotion)
            {
                float s = Mathf.LerpUnclamped(0.9f, 1f, UITheme.OutBack(k));
                GUIUtility.ScaleAroundPivot(new Vector2(s, s), pivot);
            }
            if (k < 0.05f && Painting && Time.unscaledTime - seen.Start < Time.unscaledDeltaTime * 1.5f) UiSound.Play(UiSound.Open);
        }

        public static void EndPop() => GUI.matrix = popMatrix;

        sealed class Tracked { public int Value; public float Changed = -10f; public int Direction; }
        static readonly Dictionary<string, Tracked> numbers = new Dictionary<string, Tracked>();

        /// <summary>
        /// A number that punches (1 to 1.25 to 1) and flashes green or red when it changes.
        /// </summary>
        public static void Number(Rect r, string key, int value, int size, Color colour, TextAnchor anchor = TextAnchor.MiddleCenter, string suffix = null)
        {
            if (!numbers.TryGetValue(key, out var t)) numbers[key] = t = new Tracked { Value = value };
            if (t.Value != value)
            {
                t.Direction = value > t.Value ? 1 : -1;
                t.Value = value;
                t.Changed = Time.unscaledTime;
            }
            if (!Painting) return;
            float k = (Time.unscaledTime - t.Changed) / UITheme.Punch;
            var matrix = GUI.matrix;
            if (k < 1)
            {
                if (!UITheme.ReduceMotion)
                {
                    float s = 1 + 0.25f * Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI);
                    GUIUtility.ScaleAroundPivot(new Vector2(s, s), r.center);
                }
                colour = Color.Lerp(t.Direction > 0 ? UITheme.Positive : UITheme.Negative, colour, k * k);
            }
            Text(r, suffix == null ? value.ToString() : value + suffix, size, colour, anchor, false, true);
            GUI.matrix = matrix;
        }

        // ---------------------------------------------------------------- announcer

        sealed class Banner { public string Text, Sub; public Color Colour; public float At; }
        static readonly List<Banner> banners = new List<Banner>();
        static float bannerStart = -1f;

        /// <summary>Queues a big centre banner (your turn, robber, awards, the winner).</summary>
        public static void Announce(string text, Color colour, string sub = null, float delay = 0f)
        {
            if (banners.Count > 3) return;
            banners.Add(new Banner { Text = text, Sub = sub, Colour = colour, At = Time.unscaledTime + delay });
        }

        public static void ClearAnnouncements() { banners.Clear(); bannerStart = -1f; }

        /// <summary>Draws the current banner: scales in with OutBack, holds, then drops away faster than it came.</summary>
        public static void DrawAnnouncer(float w)
        {
            if (banners.Count == 0 || !Painting) return;
            var b = banners[0];
            float now = Time.unscaledTime;
            if (now < b.At) return;
            if (bannerStart < 0) { bannerStart = now; UiSound.Play(UiSound.Stinger); }
            float t = now - bannerStart;
            float total = UITheme.BannerIn + UITheme.BannerHold + UITheme.BannerOut;
            if (t >= total) { banners.RemoveAt(0); bannerStart = -1f; return; }

            float scale = 1f, alpha = 1f;
            if (t < UITheme.BannerIn)
            {
                float k = t / UITheme.BannerIn;
                scale = Mathf.LerpUnclamped(1.5f, 1f, UITheme.OutBack(k));
                alpha = Mathf.Clamp01(k * 3f);
            }
            else if (t > UITheme.BannerIn + UITheme.BannerHold)
            {
                float k = (t - UITheme.BannerIn - UITheme.BannerHold) / UITheme.BannerOut;
                scale = 1f - 0.25f * k * k;
                alpha = 1f - k;
            }
            if (UITheme.ReduceMotion) scale = 1f;

            float cy = RefHeight * 0.36f;
            float bandHeight = b.Sub != null ? 190 : 150;
            // A dark band keeps the banner readable over the brightest tiles.
            Box(new Rect(0, cy - bandHeight / 2, w, bandHeight), new Color(0, 0, 0, 0.5f * alpha));
            Box(new Rect(0, cy - bandHeight / 2, w, 4), Fade(b.Colour, 0.9f * alpha));
            Box(new Rect(0, cy + bandHeight / 2 - 4, w, 4), Fade(b.Colour, 0.9f * alpha));

            var matrix = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), new Vector2(w / 2, cy));
            int size = FitSize(b.Text, UITheme.Display, w - 160, true, 40);
            var line = new Rect(0, cy - (b.Sub != null ? 82 : 60), w, 120);
            Outlined(line, b.Text, size, b.Colour, 4f, alpha);
            if (b.Sub != null) Text(new Rect(0, cy + 34, w, 44), b.Sub, UITheme.Label, Fade(UITheme.Text, alpha), TextAnchor.MiddleCenter, true);
            GUI.matrix = matrix;
        }

        // ---------------------------------------------------------------- menu skin (kept for GUI.Toggle / derived styles)

        public static GUIStyle MenuPanel => menuPanel ??= new GUIStyle
        {
            border = new RectOffset(24, 24, 24, 24),
            normal = { background = RoundTexture(64, UITheme.RadiusPanel, UITheme.Panel, UITheme.PanelBorder, UITheme.Border) },
        };

        public static GUIStyle MenuButton
        {
            get
            {
                if (menuButton == null)
                {
                    menuButton = new GUIStyle
                    {
                        font = UITheme.DisplayFont, fontSize = UITheme.Caption, alignment = TextAnchor.MiddleCenter,
                        border = new RectOffset(14, 14, 14, 14), padding = new RectOffset(8, 8, 2, 6), clipping = TextClipping.Clip,
                    };
                    var idle = RoundTexture(40, 12, UITheme.Secondary, UITheme.PanelBorder, 2.5f);
                    var hot = RoundTexture(40, 12, Color.Lerp(UITheme.Secondary, Color.white, 0.14f), UITheme.PanelBorder, 2.5f);
                    var on = RoundTexture(40, 12, Color.Lerp(UITheme.Secondary, UITheme.Accent, 0.4f), UITheme.Gold, 3.5f);
                    menuButton.normal.background = menuButton.focused.background = idle;
                    menuButton.hover.background = menuButton.active.background = hot;
                    menuButton.onNormal.background = menuButton.onHover.background = menuButton.onActive.background = on;
                    foreach (var state in new[] { menuButton.normal, menuButton.hover, menuButton.active, menuButton.focused,
                                                  menuButton.onNormal, menuButton.onHover, menuButton.onActive })
                        state.textColor = UITheme.Text;
                }
                return menuButton;
            }
        }

        /// <summary>A themed panel (menus, settings, pause).</summary>
        public static void MenuBox(Rect r) => PanelBox(r);

        /// <summary>Player-colour hex badge (falls back to a rounded swatch).</summary>
        public static void Badge(Rect r, Color colour)
        {
            var kit = ModelKit.Instance;
            if (kit == null || kit.HexBadge == null) { Round(r, colour, 6); Round(r, UITheme.PanelBorder, 6, 2); return; }
            var old = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(r, kit.HexBadge, ScaleMode.ScaleToFit, true);
            GUI.color = old;
        }

        /// <summary>A small rounded 9-slice texture for the few styles that need a background image.</summary>
        static Texture2D RoundTexture(int size, float radius, Color fill, Color border, float borderWidth)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Signed distance to a rounded square.
                    float dx = Mathf.Abs(x + 0.5f - half) - (half - radius), dy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float d = Mathf.Min(Mathf.Max(dx, dy), 0) + new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude - radius;
                    var c = Color.Lerp(fill, border, Mathf.Clamp01(d + borderWidth + 0.5f));
                    c.a *= Mathf.Clamp01(0.5f - d);
                    px[y * size + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }

    /// <summary>
    /// Interface sounds, generated in code: hover tick, press pop, confirm, cancel, panel open and the banner stinger.
    /// Volume follows the Effects slider; repeats vary in pitch by 5 percent.
    /// </summary>
    public static class UiSound
    {
        public const int Hover = 0, Press = 1, Confirm = 2, Cancel = 3, Open = 4, Stinger = 5, Error = 6;
        const int Rate = 44100;
        static AudioSource source;
        static AudioClip[] clips;
        static readonly float[] lastPlayed = new float[7];

        static void Ensure()
        {
            if (source != null) return;
            var go = new GameObject("UI Sound") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            clips = new[]
            {
                Make("UI Hover", 0.035f, 60f, (1500f, 1f)),
                Make("UI Press", 0.09f, 34f, (520f, 1f), (780f, 0.4f)),
                Make("UI Confirm", 0.22f, 13f, (660f, 1f), (990f, 0.7f), (1320f, 0.3f)),
                Make("UI Cancel", 0.14f, 20f, (330f, 1f), (247f, 0.6f)),
                Make("UI Open", 0.12f, 24f, (440f, 0.8f), (660f, 0.5f)),
                Arpeggio("UI Stinger", 0.7f, 523.25f, 659.25f, 783.99f, 1046.5f),
                Make("UI Error", 0.2f, 16f, (140f, 1f), (95f, 0.7f)),
            };
        }

        static AudioClip Make(string name, float seconds, float decay, params (float freq, float gain)[] partials)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate, v = 0;
                foreach (var p in partials) v += Mathf.Sin(2 * Mathf.PI * p.freq * t) * p.gain;
                data[i] = v * Mathf.Exp(-decay * t) * Mathf.Min(1f, t * 400f) * 0.5f;
            }
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip Arpeggio(string name, float seconds, params float[] notes)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = Mathf.RoundToInt(n * 0.07f * Rate);
                for (int i = start; i < count; i++)
                {
                    float t = (i - start) / (float)Rate;
                    data[i] += (Mathf.Sin(2 * Mathf.PI * notes[n] * t) + 0.3f * Mathf.Sin(4 * Mathf.PI * notes[n] * t)) * Mathf.Exp(-6f * t) * Mathf.Min(1f, t * 300f) * 0.22f;
                }
            }
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static void Play(int sound)
        {
            if (!Application.isPlaying) return;
            Ensure();
            float now = Time.unscaledTime;
            if (now - lastPlayed[sound] < 0.03f) return;
            lastPlayed[sound] = now;
            if (Object.FindAnyObjectByType<AudioListener>() == null) source.gameObject.AddComponent<AudioListener>();
            source.pitch = Random.Range(0.95f, 1.05f);
            float gain = sound == Hover ? 0.18f : sound == Stinger ? 0.5f : 0.4f;
            source.PlayOneShot(clips[sound], GameSettings.EffectsVolume * gain);
        }
    }
}
