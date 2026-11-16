using System.Linq;
using UnityEngine;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Player options, saved in PlayerPrefs and applied at startup: graphics (quality preset, display mode, resolution,
    /// v-sync, frame cap), audio (master / music / effects volume) and controls (orbit sensitivity, zoom speed, invert).
    /// </summary>
    public static class GameSettings
    {
        const string QualityKey = "set.quality";
        const string DisplayModeKey = "set.display";
        const string ResolutionKey = "set.res";
        const string VSyncKey = "set.vsync";
        const string FrameCapKey = "set.fps";
        const string MasterVolumeKey = "set.vol.master";
        const string MusicVolumeKey = "set.vol.music";
        const string EffectsVolumeKey = "set.vol.fx";
        const string OrbitSensitivityKey = "set.orbit";
        const string ZoomSpeedKey = "set.zoom";
        const string InvertYKey = "set.invert";
        const string ShowHarborTipsKey = "set.harbortips";
        const string TopDownViewKey = "set.topdown";
        const string ReduceMotionKey = "set.reducemotion";
        const string ShowPhaseHelpKey = "set.phasehelp";

        public static int Quality, DisplayMode, ResolutionIndex, FrameCap;
        public static bool VSync;
        public static float MasterVolume, MusicVolume, EffectsVolume;
        public static float OrbitSensitivity, ZoomSpeed;
        public static bool InvertY, ShowHarborTips, TopDownView, ReduceMotion, ShowPhaseHelp;

        static readonly int[] FrameCaps = { 30, 60, 120, 144, 0 };
        static readonly string[] DisplayModes = { "Fullscreen", "Borderless", "Windowed" };
        static Resolution[] resolutions;

        static Resolution[] Resolutions => resolutions ??= Screen.resolutions
            .GroupBy(r => (r.width, r.height)).Select(g => g.Last()).OrderBy(r => r.width * r.height).ToArray();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Load();
            Apply();
        }

        public static void Load()
        {
            Quality = PlayerPrefs.GetInt(QualityKey, QualitySettings.GetQualityLevel());
            DisplayMode = PlayerPrefs.GetInt(DisplayModeKey, Screen.fullScreenMode == FullScreenMode.Windowed ? 2 : Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen ? 0 : 1);
            ResolutionIndex = PlayerPrefs.GetInt(ResolutionKey, -1);
            VSync = PlayerPrefs.GetInt(VSyncKey, 1) == 1;
            FrameCap = PlayerPrefs.GetInt(FrameCapKey, 1);
            MasterVolume = PlayerPrefs.GetFloat(MasterVolumeKey, 0.8f);
            MusicVolume = PlayerPrefs.GetFloat(MusicVolumeKey, 0.7f);
            EffectsVolume = PlayerPrefs.GetFloat(EffectsVolumeKey, 0.8f);
            OrbitSensitivity = PlayerPrefs.GetFloat(OrbitSensitivityKey, 1f);
            ZoomSpeed = PlayerPrefs.GetFloat(ZoomSpeedKey, 1f);
            InvertY = PlayerPrefs.GetInt(InvertYKey, 0) == 1;
            ShowHarborTips = PlayerPrefs.GetInt(ShowHarborTipsKey, 1) == 1;
            ReduceMotion = PlayerPrefs.GetInt(ReduceMotionKey, 0) == 1;
            ShowPhaseHelp = PlayerPrefs.GetInt(ShowPhaseHelpKey, 1) == 1;
            TopDownView = true; // Gameplay is always overhead; ignore legacy saved camera choices.
        }

        public static void Save()
        {
            PlayerPrefs.SetInt(QualityKey, Quality);
            PlayerPrefs.SetInt(DisplayModeKey, DisplayMode);
            PlayerPrefs.SetInt(ResolutionKey, ResolutionIndex);
            PlayerPrefs.SetInt(VSyncKey, VSync ? 1 : 0);
            PlayerPrefs.SetInt(FrameCapKey, FrameCap);
            PlayerPrefs.SetFloat(MasterVolumeKey, MasterVolume);
            PlayerPrefs.SetFloat(MusicVolumeKey, MusicVolume);
            PlayerPrefs.SetFloat(EffectsVolumeKey, EffectsVolume);
            PlayerPrefs.SetFloat(OrbitSensitivityKey, OrbitSensitivity);
            PlayerPrefs.SetFloat(ZoomSpeedKey, ZoomSpeed);
            PlayerPrefs.SetInt(InvertYKey, InvertY ? 1 : 0);
            PlayerPrefs.SetInt(ShowHarborTipsKey, ShowHarborTips ? 1 : 0);
            PlayerPrefs.SetInt(ReduceMotionKey, ReduceMotion ? 1 : 0);
            PlayerPrefs.SetInt(ShowPhaseHelpKey, ShowPhaseHelp ? 1 : 0);
            PlayerPrefs.SetInt(TopDownViewKey, TopDownView ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Pushes the settings into Unity. Display changes are skipped in the editor (they'd resize the editor window).</summary>
        public static void Apply()
        {
            if (Quality >= 0 && Quality < QualitySettings.names.Length) QualitySettings.SetQualityLevel(Quality, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            int cap = FrameCaps[Mathf.Clamp(FrameCap, 0, FrameCaps.Length - 1)];
            Application.targetFrameRate = VSync || cap == 0 ? -1 : cap;
            AudioListener.volume = MasterVolume;
#if !UNITY_EDITOR
            var mode = DisplayMode == 0 ? FullScreenMode.ExclusiveFullScreen : DisplayMode == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (ResolutionIndex >= 0 && ResolutionIndex < Resolutions.Length)
                Screen.SetResolution(Resolutions[ResolutionIndex].width, Resolutions[ResolutionIndex].height, mode);
            else Screen.fullScreenMode = mode;
#endif
        }

        public static void ResetDefaults()
        {
            foreach (var key in new[] { QualityKey, DisplayModeKey, ResolutionKey, VSyncKey, FrameCapKey, MasterVolumeKey, MusicVolumeKey, EffectsVolumeKey, OrbitSensitivityKey, ZoomSpeedKey, InvertYKey, ShowHarborTipsKey, TopDownViewKey, ReduceMotionKey, ShowPhaseHelpKey })
                PlayerPrefs.DeleteKey(key);
            Load();
            Apply();
        }

        // ---- the settings screen (used by the in-game Esc menu and the main menu) ----

        public enum Tab { Graphics, Audio, Controls, Interface }
        public static Tab CurrentTab;

        /// <summary>Draws the settings panel inside <paramref name="area"/>; returns true when Back is pressed.</summary>
        public static bool Draw(Rect area)
        {
            MenuBox(area);
            var title = new GUIStyle(Title) { fontSize = 30 };
            GUI.Label(new Rect(area.x, area.y + 14, area.width, 40), "Settings", title);
            float tw = (area.width - 70) / 4;
            for (int i = 0; i < 4; i++)
            {
                var t = (Tab)i;
                if (Btn(new Rect(area.x + 20 + i * (tw + 10), area.y + 62, tw, 42), t.ToString(), true, ButtonKind.Secondary, CurrentTab == t)) CurrentTab = t;
            }
            float y = area.y + 122;
            bool changed = false;
            var row = new Rect(area.x + 30, y, area.width - 60, 40);
            switch (CurrentTab)
            {
                case Tab.Graphics:
                    changed |= Choice(ref row, "Quality", ref Quality, QualitySettings.names);
                    changed |= Choice(ref row, "Display", ref DisplayMode, DisplayModes);
                    var res = Resolutions;
                    var names = res.Select(r => $"{r.width} × {r.height}").ToArray();
                    int ri = ResolutionIndex < 0 ? res.Length - 1 : ResolutionIndex;
                    if (names.Length > 0 && Choice(ref row, "Resolution", ref ri, names)) { ResolutionIndex = ri; changed = true; }
                    changed |= Toggle(ref row, "V-Sync", ref VSync);
                    GUI.enabled = !VSync;
                    changed |= Choice(ref row, "Frame limit", ref FrameCap, FrameCaps.Select(f => f == 0 ? "Unlimited" : f + " fps").ToArray());
                    GUI.enabled = true;
                    if (Application.isEditor) Note(ref row, "Display and resolution apply in builds (not in the editor).");
                    break;
                case Tab.Audio:
                    changed |= Slider(ref row, "Master volume", ref MasterVolume);
                    changed |= Slider(ref row, "Music", ref MusicVolume);
                    changed |= Slider(ref row, "Effects", ref EffectsVolume);
                    Note(ref row, "Effects covers the dice, cards and interface sounds.");
                    break;
                case Tab.Controls:
                    Note(ref row, "Camera view: top-down");
                    changed |= Slider(ref row, "Orbit sensitivity", ref OrbitSensitivity, 0.25f, 2.5f);
                    changed |= Slider(ref row, "Zoom speed", ref ZoomSpeed, 0.25f, 2.5f);

                    changed |= Toggle(ref row, "Harbor hover info", ref ShowHarborTips);
                    Note(ref row, "Right-drag / Q/E rotate · Scroll zoom · Space restore view · Esc menu. Top-down keeps the camera overhead.");
                    break;
                case Tab.Interface:
                    changed |= Toggle(ref row, "Turn help panel", ref ShowPhaseHelp);
                    Note(ref row, "The top-right panel that explains the current phase.");
                    changed |= Toggle(ref row, "Reduce motion", ref ReduceMotion);
                    Note(ref row, "Turns off button, panel and banner scaling. Fades and sounds stay.");
                    Note(ref row, "Text and panels follow one theme (UITheme). Interface sounds use the Effects volume.");
                    break;
            }
            if (changed) { Apply(); Save(); }
            float by = area.yMax - 64;
            if (Btn(new Rect(area.x + 30, by, 200, 46), "Reset defaults")) ResetDefaults();
            return Btn(new Rect(area.xMax - 230, by, 200, 46), "Back");
        }

        static GUIStyle RowLabel => new GUIStyle(Label) { fontSize = UITheme.Caption, alignment = TextAnchor.MiddleLeft };

        static bool Choice(ref Rect row, string label, ref int index, string[] options)
        {
            GUI.Label(new Rect(row.x, row.y, row.width * 0.42f, row.height), label, RowLabel);
            var box = new Rect(row.x + row.width * 0.42f, row.y, row.width * 0.58f, row.height);
            Box(box, new Color(0.10f, 0.08f, 0.07f, 0.85f));
            index = Mathf.Clamp(index, 0, options.Length - 1);
            GUI.Label(new Rect(box.x + 40, box.y, box.width - 80, box.height), options[index], new GUIStyle(Label) { fontSize = UITheme.Caption, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip });
            int before = index;
            var arrow = new GUIStyle(Label) { fontSize = UITheme.Caption, alignment = TextAnchor.MiddleCenter };
            if (Btn(new Rect(box.x, box.y, 40, box.height), "<")) index = (index + options.Length - 1) % options.Length;
            if (Btn(new Rect(box.xMax - 40, box.y, 40, box.height), ">")) index = (index + 1) % options.Length;
            row.y += row.height + 10;
            return index != before;
        }

        static bool Toggle(ref Rect row, string label, ref bool value)
        {
            GUI.Label(new Rect(row.x, row.y, row.width * 0.42f, row.height), label, RowLabel);
            bool next = Btn(new Rect(row.x + row.width * 0.42f, row.y, 150, row.height), value ? "On" : "Off", true, ButtonKind.Secondary, value) ? !value : value;
            row.y += row.height + 10;
            if (next == value) return false;
            value = next;
            return true;
        }

        static bool Slider(ref Rect row, string label, ref float value, float min = 0, float max = 1)
        {
            GUI.Label(new Rect(row.x, row.y, row.width * 0.42f, row.height), label, RowLabel);
            float before = value;
            value = Ui.Slider(new Rect(row.x + row.width * 0.42f, row.y + row.height / 2 - 6, row.width * 0.44f, 20), value, min, max);
            string shown = max <= 1 ? $"{Mathf.RoundToInt(value * 100)}%" : $"{value:0.00}×";
            GUI.Label(new Rect(row.xMax - row.width * 0.12f, row.y, row.width * 0.12f, row.height), shown, new GUIStyle(Label) { fontSize = UITheme.Caption, alignment = TextAnchor.MiddleRight });
            row.y += row.height + 10;
            return !Mathf.Approximately(before, value);
        }

        static void Note(ref Rect row, string text)
        {
            GUI.Label(new Rect(row.x, row.y, row.width, 50), text, new GUIStyle(Label) { fontSize = UITheme.Caption, wordWrap = true, normal = { textColor = new Color(0.82f, 0.78f, 0.7f) } });
            row.y += 54;
        }
    }
}
