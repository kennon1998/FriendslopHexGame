using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Launch, host/join navigation, and lobby screens. Gameplay is created only after starting.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        enum Page { Main, Play, Join, Test, Lobby, Settings }

        const string PlayerNameKey = "player.name";

        Page page;
        NetSession net;
        OnlineGame game;
        CameraRig rig;
        string playerName, joinCode = "", status, error;
        bool busy;
        int testPlayers = 4;
        static readonly Color MenuBackground = new Color(0.09f, 0.10f, 0.13f);
        int gameplayCullingMask;
        Color gameplayBackground;

        void Awake()
        {
            playerName = PlayerPrefs.GetString(PlayerNameKey, "Player");
            rig = CameraRig.Ensure();
            gameplayCullingMask = rig.Camera.cullingMask;
            gameplayBackground = rig.Camera.backgroundColor;
            ShowMenuBackground();
        }

        void ShowMenuBackground()
        {
            rig.AutoSpin = false;
            rig.LockInput = true;
            rig.Camera.clearFlags = CameraClearFlags.SolidColor;
            rig.Camera.backgroundColor = MenuBackground;
            rig.Camera.cullingMask = 0;
        }

        void ShowGameplay()
        {
            rig.AutoSpin = false;
            rig.LockInput = false;
            rig.Camera.cullingMask = gameplayCullingMask;
            rig.Camera.backgroundColor = gameplayBackground;
            // The room around the table: an indoor HDRI skybox when the kit has one, otherwise the dark room colour.
            var room = ModelKit.Instance != null ? ModelKit.Instance.RoomSkybox : null;
            if (room != null)
            {
                RenderSettings.skybox = room;
                rig.Camera.clearFlags = CameraClearFlags.Skybox;
            }
            ApplyBoardLighting();
        }

        /// <summary>
        /// Lights the board like the Blender art previews: a bright, neutral fill (the dim room HDRI is only the
        /// backdrop, it would leave shaded sides murky and blue) and a white sun.
        /// </summary>
        static void ApplyBoardLighting()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.495f, 0.54f, 0.612f).gamma; // linear 0.50 / 0.54 / 0.61
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) light.color = Color.white;
        }

        void SaveName()
        {
            PlayerPrefs.SetString(PlayerNameKey, playerName);
            PlayerPrefs.Save();
        }

        void Host()
        {
            SaveName();
            Connect("Creating a lobby...", session => session.HostAsync(playerName));
        }

        void Join()
        {
            SaveName();
            if (joinCode.Trim().Length == 0)
            {
                error = "Type the join code from your host.";
                return;
            }
            Connect("Joining...", session => session.JoinAsync(joinCode, playerName));
        }

        async void Connect(string message, Func<NetSession, Task> connect)
        {
            busy = true;
            error = null;
            status = message;
            net = NetSession.Create();
            net.GameStarted += OnGameStarted;
            net.ErrorReceived += text => error = text;
            net.Disconnected += text => { if (game == null) BackToMain(text); };
            try
            {
                await connect(net);
                page = Page.Lobby;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Connecting failed: " + e);
                BackToMain("Couldn't connect: " + ConnectionError(e));
            }
            busy = false;
            status = null;
        }

        static string ConnectionError(Exception exception)
        {
            if (exception is AggregateException aggregate)
            {
                var messages = new System.Collections.Generic.List<string>();
                foreach (var inner in aggregate.Flatten().InnerExceptions)
                {
                    string message = ConnectionError(inner);
                    if (!messages.Contains(message)) messages.Add(message);
                }
                return string.Join("\n", messages);
            }
            return exception.InnerException != null ? ConnectionError(exception.InnerException) : exception.Message;
        }

        void BackToMain(string reason)
        {
            var leaving = net;
            net = null;
            if (leaving != null) leaving.Leave();
            page = Page.Main;
            error = reason;
            ShowMenuBackground();
        }

        void OnGameStarted(NetSession.StartInfo info)
        {
            if (game != null || net == null) return;
            ShowGameplay();
            game = gameObject.AddComponent<OnlineGame>();
            game.Begin(net, info, rig);
            BindGameExit();
        }

        void StartTest()
        {
            SaveName();
            ShowGameplay();
            game = gameObject.AddComponent<OnlineGame>();
            game.BeginTest(playerName, testPlayers, rig);
            BindGameExit();
        }

        void BindGameExit()
        {
            game.Exit = () =>
            {
                Destroy(game);
                game = null;
                net = null;
                page = Page.Main;
                ShowMenuBackground();
            };
        }

        void OnGUI()
        {
            if (game != null) return;
            float w = BeginScaled();
            var kit = ModelKit.Instance;
            bool lobby = page == Page.Lobby;
            var screen = new Rect(0, 0, w, RefHeight);

            // Painted backdrops: the main menu art carries its own logo; the lobby is an island board around open water.
            var backdrop = kit == null ? null : lobby ? kit.LobbyBackground : kit.MenuBackground;
            if (backdrop != null) GUI.DrawTexture(screen, backdrop, ScaleMode.ScaleAndCrop);
            else Box(screen, MenuBackground);
            if (lobby && kit != null && kit.Vignette != null)
            {
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, 0.6f);
                GUI.DrawTexture(screen, kit.Vignette, ScaleMode.StretchToFill);
                GUI.color = old;
            }
            if (lobby)
            {
                DrawLobby(w, kit);
                return;
            }
            if (backdrop == null)
            {
                Box(new Rect(w / 2 - 260, 60, 520, 80), new Color(0, 0, 0, 0.35f));
                GUI.Label(new Rect(w / 2 - 260, 60, 520, 80), "Friendslop Hex Game", Title);
            }

            if (page == Page.Settings)
            {
                if (GameSettings.Draw(new Rect(w / 2 - 340, 150, 680, 680))) page = Page.Main;
                return;
            }

            // Main menu panel sits below the painted logo; sub-pages grow downward.
            Rect panel = page == Page.Main ? new Rect(w / 2 - 200, 330, 400, 384) : new Rect(w / 2 - 270, 300, 540, 570);
            MenuBox(panel);
            GUILayout.BeginArea(new Rect(panel.x + 28, panel.y + 26, panel.width - 56, panel.height - 52));
            if (page == Page.Main) MainPage();
            else if (page == Page.Play) PlayPage();
            else if (page == Page.Join) JoinPage();
            else TestPage();
            GUILayout.FlexibleSpace();
            DrawStatus();
            GUILayout.EndArea();
        }

        void DrawStatus()
        {
            if (status != null) GUILayout.Label(status, Label);
            if (error != null) GUILayout.Label(error, ErrorLabel);
        }

        static GUIStyle ErrorLabel => new GUIStyle(Label) { normal = { textColor = new Color(1f, 0.54f, 0.5f) } };
        static readonly Color OpenGrey = new Color(0.12f, 0.10f, 0.09f, 0.75f);

        void MainPage()
        {
            if (GUILayout.Button("Play", MenuButton, GUILayout.Height(64))) { page = Page.Play; error = null; }
            GUILayout.Space(18);
            if (GUILayout.Button("Test", MenuButton, GUILayout.Height(64))) { page = Page.Test; error = null; }
            GUILayout.Space(18);
            if (GUILayout.Button("Settings", MenuButton, GUILayout.Height(64))) { page = Page.Settings; error = null; }
            GUILayout.Space(18);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Quit", MenuButton, GUILayout.Height(48))) Application.Quit();
        }

        void TestPage()
        {
            GUILayout.Label("Local test game", Label);
            GUILayout.Label("Your name", Label);
            playerName = GUILayout.TextField(playerName, 16, Field, GUILayout.Height(40));
            GUILayout.Space(16);
            GUILayout.Label("Players (you + bots)", Label);
            testPlayers = 3 + GUILayout.SelectionGrid(testPlayers - 3, new[] { "3", "4", "5", "6" }, 4, MenuButton, GUILayout.Height(44));
            GUILayout.Space(12);
            GUILayout.Label(testPlayers > 4 ? "Extended board" : "Standard board", Label);
            GUILayout.Label("Offline practice. Bots act every 0.45 seconds. Normal game rules and resources.", Label);
            GUILayout.Space(16);
            if (GUILayout.Button("Start test", MenuButton, GUILayout.Height(52))) StartTest();
            if (GUILayout.Button("Back", MenuButton, GUILayout.Height(40))) page = Page.Main;
        }

        void PlayPage()
        {
            GUI.enabled = !busy;
            GUILayout.Label("Play with friends", Title);
            GUILayout.Space(12);
            GUILayout.Label("Your name", Label);
            playerName = GUILayout.TextField(playerName, 16, Field, GUILayout.Height(40));
            GUILayout.Space(16);
            if (GUILayout.Button("Host a game", MenuButton, GUILayout.Height(52))) Host();
            GUILayout.Space(12);
            if (GUILayout.Button("Join game", MenuButton, GUILayout.Height(52))) { page = Page.Join; error = null; }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back", MenuButton, GUILayout.Height(40))) { page = Page.Main; error = null; }
            GUI.enabled = true;
        }

        void JoinPage()
        {
            GUI.enabled = !busy;
            GUILayout.Label("Join a game", Title);
            GUILayout.Space(16);
            GUILayout.Label("Enter the code shared by your host to join their lobby.", Label);
            GUILayout.Space(16);
            GUILayout.Label("Join code", Label);
            joinCode = GUILayout.TextField(joinCode, 12, Field, GUILayout.Height(48)).ToUpperInvariant();
            GUILayout.Space(12);
            if (GUILayout.Button("Join host lobby", MenuButton, GUILayout.Height(52))) Join();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back", MenuButton, GUILayout.Height(40))) { page = Page.Play; error = null; }
            GUI.enabled = true;
        }

        // ---- lobby: name chips, square seat cards (portrait + ready box), board + settings list, action bar ----

        void DrawLobby(float w, ModelKit kit)
        {
            if (net == null) return;
            int count = net.Players.Count;
            int capacity = net.LobbyCapacity;

            // Top bar
            var top = new Rect(24, 16, w - 48, 64);
            MenuBox(top);
            GUI.Label(new Rect(top.x + 28, top.y, 300, top.height), "GAME LOBBY", new GUIStyle(Title) { fontSize = 28, alignment = TextAnchor.MiddleLeft });
            GUI.Label(new Rect(top.x + 300, top.y, top.width - 520, top.height), $"Join code  <b>{net.JoinCode}</b>",
                new GUIStyle(Label) { richText = true, fontSize = 24, alignment = TextAnchor.MiddleCenter });
            if (GUI.Button(new Rect(top.xMax - 196, top.y + 10, 172, 44), "Copy code", MenuButton)) GUIUtility.systemCopyBuffer = net.JoinCode;

            float rightWidth = Mathf.Clamp(w * 0.25f, 300, 380);
            float left = 24, areaWidth = w - 48 - rightWidth - 16;

            const float chipTop = 90, gridBottom = 588;
            DrawLobbyNames(left, areaWidth, chipTop, count, capacity);
            DrawLobbySeats(left, areaWidth, gridBottom, count, capacity, kit);
            DrawLobbySettings(w, rightWidth, chipTop, gridBottom, count, capacity, kit);
            DrawLobbyActions(w, count);
        }

        void DrawLobbyNames(float left, float areaWidth, float chipTop, int count, int capacity)
        {
            // Name chips, one per seat
            const float chipHeight = 40, chipGap = 8;
            float chipWidth = (areaWidth - chipGap * (capacity - 1)) / capacity;
            var chip = new GUIStyle(Label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip, wordWrap = false };
            for (int seat = 0; seat < capacity; seat++)
            {
                var r = new Rect(left + seat * (chipWidth + chipGap), chipTop, chipWidth, chipHeight);
                Box(r, new Color(0.10f, 0.08f, 0.07f, 0.85f));
                var p = seat < count ? net.Players[seat] : null;
                Box(new Rect(r.x, r.y, 6, r.height), p != null ? PieceSets.Colours[Mathf.Clamp(p.PieceSet, 0, PieceSets.Count - 1)] : OpenGrey);
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 12, r.height), p != null ? p.Name : "Open", chip);
            }
        }

        void DrawLobbySeats(float left, float areaWidth, float gridBottom, int count, int capacity, ModelKit kit)
        {
            // Square seat cards: up to four per row (six seats wrap to 4 + 2, like the example)
            const float gridTop = 142, gap = 14;
            int columns = Mathf.Min(capacity, 4), rows = (capacity + columns - 1) / columns;
            float byWidth = (areaWidth - gap * (columns - 1)) / columns;
            float byHeight = ((gridBottom - gridTop) - gap * (rows - 1)) / rows / 1.38f;   // portrait (0.78) + ready box (0.52) + gap
            float cell = Mathf.Min(byWidth, byHeight, 230);
            float gridWidth = cell * columns + gap * (columns - 1);
            for (int seat = 0; seat < capacity; seat++)
            {
                int row = seat / columns, col = seat % columns;
                int inRow = Mathf.Min(columns, capacity - row * columns);
                float rowStart = left + (areaWidth - (cell * inRow + gap * (inRow - 1))) / 2;
                if (rows > 1 && row > 0) rowStart = left + (areaWidth - gridWidth) / 2;   // later rows start left like the example
                var card = new Rect(rowStart + col * (cell + gap), gridTop + row * (cell * 1.38f + gap), cell, cell * 1.38f);
                DrawSeatCard(card, seat < count ? net.Players[seat] : null, kit);
            }
        }

        void DrawLobbySettings(float w, float rightWidth, float chipTop, float gridBottom, int count, int capacity, ModelKit kit)
        {
            // Board preview and settings list
            var side = new Rect(w - 24 - rightWidth, chipTop, rightWidth, gridBottom - chipTop);
            MenuBox(side);
            var preview = kit == null ? null : net.ExtendedBoard ? kit.BoardPreviewExtended : kit.BoardPreviewStandard;
            var previewRect = new Rect(side.x + 20, side.y + 20, side.width - 40, (side.width - 40) * 0.62f);
            Box(previewRect, new Color(0, 0, 0, 0.35f));
            if (preview != null) GUI.DrawTexture(previewRect, preview, ScaleMode.ScaleToFit);
            float y = previewRect.yMax + 12;
            int mySet = net.Players.FirstOrDefault(p => p.ClientId == net.LocalClientId)?.PieceSet ?? 0;
            if (SettingRow(side, ref y, "Game size", net.ExtendedBoard ? "5–6 players" : "3–4 players", net.IsHost, out int step) && step != 0)
            {
                bool extended = !net.ExtendedBoard;
                if (!extended && count > 4) error = "More than four players are here. Remove players first.";
                else { net.SetBoardMode(extended); error = null; }
            }
            SettingRow(side, ref y, "Board", net.ExtendedBoard ? "Extended · 30 hexes" : "Standard · 19 hexes", false, out _);
            SettingRow(side, ref y, "Seats", $"{count} / {capacity}", false, out _);
            if (net.ExtendedBoard && SettingRow(side, ref y, "Turns", net.ExtendedTurns == FriendslopHexGame.Core.ExtendedTurnMode.PairedPlayers ? "Paired players" : "Special building", net.IsHost, out int turnStep) && turnStep != 0)
                net.SetExtendedTurns(net.ExtendedTurns == FriendslopHexGame.Core.ExtendedTurnMode.PairedPlayers ? FriendslopHexGame.Core.ExtendedTurnMode.SpecialBuilding : FriendslopHexGame.Core.ExtendedTurnMode.PairedPlayers);
            if (SettingRow(side, ref y, "Your colour", PieceSets.ColourNames[mySet], true, out int colourStep) && colourStep != 0)
            {
                for (int i = 1; i <= PieceSets.Count; i++)
                {
                    int s = ((mySet + colourStep * i) % PieceSets.Count + PieceSets.Count) % PieceSets.Count;
                    if (!net.Players.Exists(p => p.PieceSet == s && p.ClientId != net.LocalClientId)) { net.SetProfile(null, s); break; }
                }
            }
        }

        void DrawLobbyActions(float w, int count)
        {
            // Bottom bar
            var bar = new Rect(24, 604, w - 48, 80);
            MenuBox(bar);
            if (GUI.Button(new Rect(bar.x + 22, bar.y + 14, 160, 52), "Leave", MenuButton)) { BackToMain(null); return; }
            int minimumPlayers = net.MinimumPlayers;
            string info = count < minimumPlayers ? $"Waiting for {minimumPlayers - count} more player(s). Share the code or add bots."
                : net.IsHost ? "Everyone's here. Start when ready." : "Waiting for the host to start...";
            GUI.Label(new Rect(bar.x + 196, bar.y, bar.width - 640, bar.height), info, new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter });
            if (net.IsHost)
            {
                GUI.enabled = net.CanAddBot;
                if (GUI.Button(new Rect(bar.xMax - 430, bar.y + 14, 180, 52), "Add bot", MenuButton)) net.AddBot();
                GUI.enabled = net.CanStart;
                if (GUI.Button(new Rect(bar.xMax - 236, bar.y + 14, 212, 52), "Start game", MenuButton)) net.StartGame();
                GUI.enabled = true;
            }

            GUILayout.BeginArea(new Rect(bar.x, bar.yMax + 8, bar.width, 120));
            DrawStatus();
            GUILayout.EndArea();
        }

        /// <summary>One settings line: label on the left, value in a box with ◀ ▶ arrows when it can change. Returns true when an arrow was pressed.</summary>
        bool SettingRow(Rect panel, ref float y, string label, string value, bool editable, out int step)
        {
            step = 0;
            var row = new Rect(panel.x + 20, y, panel.width - 40, 38);
            y += 44;
            GUI.Label(new Rect(row.x, row.y, row.width * 0.38f, row.height), label, new GUIStyle(Label) { fontSize = 17, alignment = TextAnchor.MiddleLeft });
            var valueBox = new Rect(row.x + row.width * 0.38f, row.y, row.width * 0.62f, row.height);
            Box(valueBox, new Color(0.10f, 0.08f, 0.07f, 0.85f));
            var arrow = new GUIStyle(Label) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(valueBox.x + 28, valueBox.y, valueBox.width - 56, valueBox.height), value,
                new GUIStyle(Label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip, wordWrap = false });
            if (!editable) return false;
            if (GUI.Button(new Rect(valueBox.x, valueBox.y, 28, valueBox.height), "◀", arrow)) step = -1;
            if (GUI.Button(new Rect(valueBox.xMax - 28, valueBox.y, 28, valueBox.height), "▶", arrow)) step = 1;
            return step != 0;
        }

        void DrawSeatCard(Rect card, NetSession.LobbyPlayer player, ModelKit kit)
        {
            float cell = card.width;
            var portrait = new Rect(card.x, card.y, cell, cell * 0.78f);
            var ready = new Rect(card.x, portrait.yMax + cell * 0.06f, cell, cell * 0.52f);
            bool narrow = cell < 170;
            var name = new GUIStyle(Label) { fontSize = narrow ? 16 : 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            var cardButton = new GUIStyle(MenuButton) { fontSize = narrow ? 15 : 18 };

            if (player == null)
            {
                Frame(portrait, OpenGrey, 3);
                GUI.Label(new Rect(portrait.x, portrait.y + 6, portrait.width, 28), "Open seat", name);
                GUI.Label(new Rect(portrait.x, portrait.y, portrait.width, portrait.height), "Waiting for\na player", new GUIStyle(Label) { fontSize = 14, alignment = TextAnchor.MiddleCenter });
                Frame(ready, OpenGrey, 2);
                if (net.IsHost)
                {
                    GUI.enabled = net.CanAddBot;
                    if (GUI.Button(new Rect(ready.x + 10, ready.center.y - 22, ready.width - 20, 44), narrow ? "+ Bot" : "Add bot", cardButton)) net.AddBot();
                    GUI.enabled = true;
                }
                else GUI.Label(ready, "—", new GUIStyle(Label) { fontSize = 22, alignment = TextAnchor.MiddleCenter });
                return;
            }

            int set = Mathf.Clamp(player.PieceSet, 0, PieceSets.Count - 1);
            var colour = PieceSets.Colours[set];
            // Portrait: the player's pieces in a frame of their colour, name across the top
            Box(portrait, new Color(0.10f, 0.08f, 0.07f, 0.9f));
            var pieces = kit != null ? kit.PiecePreview(set) : null;
            var art = new Rect(portrait.x + 8, portrait.y + 28, portrait.width - 16, portrait.height - 32);
            if (pieces != null) GUI.DrawTexture(art, pieces, ScaleMode.ScaleToFit);
            else Badge(new Rect(art.center.x - 30, art.center.y - 30, 60, 60), colour);
            Frame(portrait, colour, 4);
            GUI.Label(new Rect(portrait.x + 6, portrait.y + 4, portrait.width - 12, 26), player.Name, name);

            // Ready box: big check and the seat's role
            var green = new Color(0.32f, 0.78f, 0.36f);
            Box(ready, new Color(0.08f, 0.16f, 0.08f, 0.85f));
            Frame(ready, green, 3);
            bool me = player.ClientId == net.LocalClientId;
            string role = player.IsBot ? "Bot" : net.Players.IndexOf(player) == 0 ? "Host" : "Ready";
            if (me) role += " (you)";
            bool removable = player.IsBot && net.IsHost;
            var check = new GUIStyle(Label) { fontSize = Mathf.RoundToInt(cell * 0.22f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = green } };
            GUI.Label(new Rect(ready.x, ready.y + 2, ready.width, ready.height * 0.55f), "✓", check);
            GUI.Label(new Rect(ready.x, ready.y + ready.height * 0.52f, removable ? ready.width - 36 : ready.width, ready.height * 0.42f), role,
                new GUIStyle(Label) { fontSize = narrow ? 15 : 18, alignment = TextAnchor.MiddleCenter, normal = { textColor = green } });
            if (removable && GUI.Button(new Rect(ready.xMax - 34, ready.yMax - 34, 30, 30), "✕", new GUIStyle(cardButton) { fontSize = 14 }))
                net.RemoveBot(player.ClientId);
        }

        static void Frame(Rect r, Color colour, float thickness)
        {
            Box(new Rect(r.x, r.y, r.width, thickness), colour);
            Box(new Rect(r.x, r.yMax - thickness, r.width, thickness), colour);
            Box(new Rect(r.x, r.y, thickness, r.height), colour);
            Box(new Rect(r.xMax - thickness, r.y, thickness, r.height), colour);
        }
    }
}
