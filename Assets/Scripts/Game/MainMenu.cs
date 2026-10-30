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
            if (lobby && kit != null && kit.Title != null)
                GUI.DrawTexture(new Rect(w / 2 - 240, 8, 480, 144), kit.Title, ScaleMode.ScaleToFit);
            else if (backdrop == null)
            {
                Box(new Rect(w / 2 - 260, 60, 520, 80), new Color(0, 0, 0, 0.35f));
                GUI.Label(new Rect(w / 2 - 260, 60, 520, 80), "Friendslop Hex Game", Title);
            }

            // Main menu panel sits below the painted logo; sub-pages grow downward; the lobby panel sits over the water.
            Rect panel = lobby ? new Rect(w / 2 - 330, 160, 660, 720)
                : page == Page.Main ? new Rect(w / 2 - 200, 330, 400, 300)
                : new Rect(w / 2 - 270, 300, 540, 570);
            MenuBox(panel);
            GUILayout.BeginArea(new Rect(panel.x + 28, panel.y + 26, panel.width - 56, panel.height - 52));
            if (page == Page.Main) MainPage();
            else if (page == Page.Play) PlayPage();
            else if (page == Page.Join) JoinPage();
            else if (page == Page.Test) TestPage();
            else LobbyPage();
            GUILayout.FlexibleSpace();
            if (status != null) GUILayout.Label(status, Label);
            if (error != null) GUILayout.Label(error, new GUIStyle(Label) { normal = { textColor = new Color(1f, 0.54f, 0.5f) } });
            GUILayout.EndArea();
        }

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

        void LobbyPage()
        {
            if (net == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Join code: <b>{net.JoinCode}</b>", new GUIStyle(Label) { richText = true, fontSize = 26 });
            if (GUILayout.Button("Copy", MenuButton, GUILayout.Width(90), GUILayout.Height(36))) GUIUtility.systemCopyBuffer = net.JoinCode;
            GUILayout.EndHorizontal();
            GUILayout.Space(10);

            GUILayout.Label(net.IsHost ? "Choose game size" : "Game size chosen by host", Label);
            GUILayout.BeginHorizontal();
            GUI.enabled = net.IsHost;
            if (GUILayout.Toggle(!net.ExtendedBoard, "3–4 PLAYERS", MenuButton, GUILayout.Height(44)) && net.ExtendedBoard && net.IsHost)
            {
                if (net.Players.Count > 4) error = "More than four players are here. Use the 5–6 player game or have players leave first.";
                else { net.SetBoardMode(false); error = null; }
            }
            if (GUILayout.Toggle(net.ExtendedBoard, "5–6 PLAYERS", MenuButton, GUILayout.Height(44)) && !net.ExtendedBoard && net.IsHost)
            { net.SetBoardMode(true); error = null; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label(net.ExtendedBoard ? "Extended board · 30 hexes" : "Standard board · 19 hexes", Label);
            GUILayout.Space(10);

            int count = net.Players.Count;
            int minimumPlayers = net.MinimumPlayers;
            GUILayout.Label($"Players ({count}/{net.LobbyCapacity})", Label);
            foreach (var p in net.Players)
            {
                GUILayout.BeginHorizontal();
                var swatch = GUILayoutUtility.GetRect(34, 34, GUILayout.Width(34), GUILayout.Height(34));
                Badge(swatch, PieceSets.Colours[p.PieceSet]);
                bool me = p.ClientId == net.LocalClientId;
                GUILayout.Label($" {p.Name}{(me ? " (you)" : "")}  -  {PieceSets.Names[p.PieceSet]}", Label);
                GUILayout.EndHorizontal();
            }

            for (int i = count; i < net.LobbyCapacity; i++)
                GUILayout.Label($"  Seat {i + 1} · Open — join with the code above", Label);

            GUILayout.Space(14);
            GUILayout.Label("Your pieces", Label);
            GUILayout.BeginHorizontal();
            for (int set = 0; set < PieceSets.Count; set++)
            {
                if (set == 3) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                int s = set;
                bool taken = net.Players.Exists(p => p.PieceSet == s && p.ClientId != net.LocalClientId);
                var old = GUI.backgroundColor;
                GUI.backgroundColor = Color.Lerp(Color.white, PieceSets.Colours[s], 0.65f);
                GUI.enabled = !taken;
                if (GUILayout.Button(PieceSets.Names[s], MenuButton, GUILayout.Height(40))) net.SetProfile(null, s);
                GUI.enabled = true;
                GUI.backgroundColor = old;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(16);
            GUILayout.BeginHorizontal();
            if (net.IsHost)
            {
                GUI.enabled = net.CanStart;
                if (GUILayout.Button("Start game", MenuButton, GUILayout.Height(52))) net.StartGame();
                GUI.enabled = true;
            }
            else GUILayout.Label("Waiting for the host to start...", Label);
            if (GUILayout.Button("Leave", MenuButton, GUILayout.Width(120), GUILayout.Height(52))) BackToMain(null);
            GUILayout.EndHorizontal();
            if (count < minimumPlayers)
                GUILayout.Label($"Waiting for {minimumPlayers - count} more player(s). Share the join code with friends.", Label);
        }
    }
}
