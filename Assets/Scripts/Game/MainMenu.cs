using System;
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
        enum Page { Main, Play, Join, Test, Lobby }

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
            playerName = PlayerPrefs.GetString("player.name", "Player");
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
        }

        void SaveName()
        {
            PlayerPrefs.SetString("player.name", playerName);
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

            // Main menu panel sits below the painted logo; sub-pages grow downward.
            Rect panel = page == Page.Main ? new Rect(w / 2 - 200, 330, 400, 300) : new Rect(w / 2 - 270, 300, 540, 570);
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
        static readonly Color ReadyGreen = new Color(0.20f, 0.52f, 0.24f, 0.92f), OpenGrey = new Color(0.12f, 0.10f, 0.09f, 0.75f);

        void MainPage()
        {
            if (GUILayout.Button("Play", MenuButton, GUILayout.Height(64))) { page = Page.Play; error = null; }
            GUILayout.Space(18);
            if (GUILayout.Button("Test", MenuButton, GUILayout.Height(64))) { page = Page.Test; error = null; }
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

        // ---- lobby: seat cards across the top, board + settings on the right, actions along the bottom ----

        void DrawLobby(float w, ModelKit kit)
        {
            if (net == null) return;
            int count = net.Players.Count;
            int capacity = net.LobbyCapacity;

            // Top bar
            var top = new Rect(24, 20, w - 48, 72);
            MenuBox(top);
            GUI.Label(new Rect(top.x + 30, top.y, 300, top.height), "GAME LOBBY", new GUIStyle(Title) { fontSize = 30, alignment = TextAnchor.MiddleLeft });
            GUI.Label(new Rect(top.x + 330, top.y, top.width - 560, top.height), $"Join code  <b>{net.JoinCode}</b>",
                new GUIStyle(Label) { richText = true, fontSize = 26, alignment = TextAnchor.MiddleCenter });
            if (GUI.Button(new Rect(top.xMax - 210, top.y + 12, 180, 48), "Copy code", MenuButton)) GUIUtility.systemCopyBuffer = net.JoinCode;

            // Seat cards
            const float gap = 14, cardTop = 112, cardHeight = 470;
            float rightWidth = Mathf.Clamp(w * 0.26f, 320, 400);   // narrower windows give the seat cards more room
            float areaWidth = w - 48 - rightWidth - 16;
            float cardWidth = Mathf.Min(230, (areaWidth - gap * (capacity - 1)) / capacity);
            float rowStart = 24 + (areaWidth - (cardWidth * capacity + gap * (capacity - 1))) / 2;
            for (int seat = 0; seat < capacity; seat++)
                DrawSeatCard(new Rect(rowStart + seat * (cardWidth + gap), cardTop, cardWidth, cardHeight), seat < count ? net.Players[seat] : null, kit);

            // Board and settings
            var side = new Rect(w - 24 - rightWidth, cardTop, rightWidth, cardHeight);
            MenuBox(side);
            var preview = kit == null ? null : net.ExtendedBoard ? kit.BoardPreviewExtended : kit.BoardPreviewStandard;
            if (preview != null) GUI.DrawTexture(new Rect(side.x + 24, side.y + 24, side.width - 48, 200), preview, ScaleMode.ScaleToFit);
            var centred = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(side.x, side.y + 226, side.width, 30), net.ExtendedBoard ? "Extended board · 30 hexes" : "Standard board · 19 hexes", centred);

            GUI.Label(new Rect(side.x + 28, side.y + 262, side.width - 56, 28), net.IsHost ? "GAME SIZE" : "GAME SIZE (host chooses)", Label);
            GUI.enabled = net.IsHost;
            float half = (side.width - 56 - 8) / 2;
            var sizeButton = new GUIStyle(MenuButton) { fontSize = half < 170 ? 17 : 22 };
            if (GUI.Toggle(new Rect(side.x + 28, side.y + 292, half, 46), !net.ExtendedBoard, "3–4 PLAYERS", sizeButton) && net.ExtendedBoard && net.IsHost)
            {
                if (count > 4) error = "More than four players are here. Use the 5–6 player game or remove players first.";
                else { net.SetBoardMode(false); error = null; }
            }
            if (GUI.Toggle(new Rect(side.x + 36 + half, side.y + 292, half, 46), net.ExtendedBoard, "5–6 PLAYERS", sizeButton) && !net.ExtendedBoard && net.IsHost)
            { net.SetBoardMode(true); error = null; }
            GUI.enabled = true;

            GUI.Label(new Rect(side.x + 28, side.y + 352, side.width - 56, 28), "YOUR PIECES", Label);
            float badge = (side.width - 56 - 5 * 10) / 6;
            for (int set = 0; set < PieceSets.Count; set++)
            {
                int s = set;
                bool taken = net.Players.Exists(p => p.PieceSet == s && p.ClientId != net.LocalClientId);
                bool mine = net.Players.Exists(p => p.PieceSet == s && p.ClientId == net.LocalClientId);
                var r = new Rect(side.x + 28 + set * (badge + 10), side.y + 386, badge, badge);
                if (mine) Box(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), Cream);
                Badge(r, taken ? Color.Lerp(PieceSets.Colours[s], Color.black, 0.6f) : PieceSets.Colours[s]);
                GUI.enabled = !taken;
                if (GUI.Button(r, new GUIContent("", PieceSets.Names[s]), GUIStyle.none)) net.SetProfile(null, s);
                GUI.enabled = true;
            }

            // Bottom bar
            var bar = new Rect(24, 600, w - 48, 84);
            MenuBox(bar);
            if (GUI.Button(new Rect(bar.x + 24, bar.y + 16, 160, 52), "Leave", MenuButton)) { BackToMain(null); return; }
            int minimumPlayers = net.MinimumPlayers;
            string info = count < minimumPlayers ? $"Waiting for {minimumPlayers - count} more player(s). Share the code or add bots."
                : net.IsHost ? "Everyone's here. Start when ready." : "Waiting for the host to start...";
            GUI.Label(new Rect(bar.x + 200, bar.y, bar.width - 640, bar.height), info, centred);
            if (net.IsHost)
            {
                GUI.enabled = net.CanAddBot;
                if (GUI.Button(new Rect(bar.xMax - 430, bar.y + 16, 180, 52), "Add bot", MenuButton)) net.AddBot();
                GUI.enabled = net.CanStart;
                if (GUI.Button(new Rect(bar.xMax - 236, bar.y + 16, 212, 52), "Start game", MenuButton)) net.StartGame();
                GUI.enabled = true;
            }

            GUILayout.BeginArea(new Rect(bar.x, bar.yMax + 8, bar.width, 120));
            DrawStatus();
            GUILayout.EndArea();
        }

        void DrawSeatCard(Rect card, NetSession.LobbyPlayer player, ModelKit kit)
        {
            MenuBox(card);
            var inner = new Rect(card.x + 16, card.y + 16, card.width - 32, card.height - 32);
            bool narrow = card.width < 200;
            var name = new GUIStyle(Label) { fontSize = narrow ? 18 : 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            var small = new GUIStyle(Label) { fontSize = narrow ? 13 : 16, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            var cardButton = new GUIStyle(MenuButton) { fontSize = narrow ? 16 : 22 };
            if (player == null)
            {
                Box(new Rect(inner.x, inner.y, inner.width, 8), OpenGrey);
                GUI.Label(new Rect(inner.x, inner.y + 16, inner.width, 34), "Open seat", name);
                var hole = new Rect(inner.x, inner.y + 60, inner.width, inner.width);
                Box(hole, OpenGrey);
                GUI.Label(hole, "Waiting for\na player", small);
                if (net.IsHost)
                {
                    GUI.enabled = net.CanAddBot;
                    if (GUI.Button(new Rect(inner.x, inner.yMax - 56, inner.width, 52), narrow ? "+ Bot" : "Add bot", cardButton)) net.AddBot();
                    GUI.enabled = true;
                }
                return;
            }
            int set = Mathf.Clamp(player.PieceSet, 0, PieceSets.Count - 1);
            var colour = PieceSets.Colours[set];
            Box(new Rect(inner.x, inner.y, inner.width, 8), colour);
            bool me = player.ClientId == net.LocalClientId;
            GUI.Label(new Rect(inner.x, inner.y + 16, inner.width, 34), player.Name, name);
            GUI.Label(new Rect(inner.x, inner.y + 48, inner.width, 22), narrow ? PieceSets.ColourNames[set] : $"{PieceSets.Names[set]} · {PieceSets.ColourNames[set]}", small);
            var art = new Rect(inner.x, inner.y + 76, inner.width, inner.width);
            var pieces = kit != null ? kit.PiecePreview(set) : null;
            if (pieces != null) GUI.DrawTexture(art, pieces, ScaleMode.ScaleToFit);
            else Badge(new Rect(art.center.x - 40, art.center.y - 40, 80, 80), colour);

            string role = player.IsBot ? "BOT" : net.Players.IndexOf(player) == 0 ? "HOST" : "JOINED";
            if (me) role += narrow ? "\nYOU" : " · YOU";
            bool removable = player.IsBot && net.IsHost;
            var status = new Rect(inner.x, inner.yMax - (removable ? 104 : 52), inner.width, 48);
            Box(status, ReadyGreen);
            GUI.Label(status, "✓ " + role, new GUIStyle(Label) { fontSize = narrow ? 15 : 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter });
            if (removable && GUI.Button(new Rect(inner.x, inner.yMax - 48, inner.width, 44), narrow ? "✕" : "Remove", cardButton))
                net.RemoveBot(player.ClientId);
        }
    }
}
