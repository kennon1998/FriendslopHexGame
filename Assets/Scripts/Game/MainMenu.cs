using System;
using System.Threading.Tasks;
using FriendslopHexGame.Core;
using UnityEngine;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Launch, host/join navigation, and the shared lobby over the existing board preview.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        enum Page { Main, Play, Join, Test, Lobby }

        Page page;
        NetSession net;
        OnlineGame game;
        BoardView preview;
        CameraRig rig;
        string playerName, joinCode = "", status, error;
        bool busy;
        int testPlayers = 4;
        bool previewExtended;
        Material tableMaterial;

        void Awake()
        {
            playerName = PlayerPrefs.GetString("player.name", "Player");
            ShowPreview();
        }

        void ShowPreview(bool extended = false)
        {
            if (preview != null) Destroy(preview.gameObject);
            previewExtended = extended;
            rig = CameraRig.Ensure();
            rig.AutoSpin = false;
            rig.LockInput = true;
            rig.Yaw = 25f;
            rig.Pitch = 52f;
            rig.Distance = extended ? 20f : 16f;
            var config = new RulesetConfig();
            if (extended) config.Standard = config.Extended;
            var s = Engine.NewGame(config, new[] { ("A", 0), ("B", 1), ("C", 2), ("D", 3) }, 12345);
            preview = new GameObject("Menu Board").AddComponent<BoardView>();
            preview.Build(s);
            preview.Sync(s);
            AddPreviewTable();
            preview.transform.localScale = Vector3.one * 1.35f;
        }

        void AddPreviewTable()
        {
            var renderers = preview.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);

            if (tableMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                tableMaterial = new Material(shader) { name = "Menu table walnut", color = new Color(0.22f, 0.105f, 0.055f) };
                if (tableMaterial.HasProperty("_Smoothness")) tableMaterial.SetFloat("_Smoothness", 0.23f);
            }
            float width = bounds.size.x + 3f;
            float depth = bounds.size.z + 3f;
            float top = bounds.min.y;
            TablePart("Tabletop", new Vector3(bounds.center.x, top - 0.22f, bounds.center.z), new Vector3(width, 0.44f, depth));
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    TablePart("Table leg", new Vector3(bounds.center.x + x * (width / 2 - 0.6f), top - 2.44f,
                        bounds.center.z + z * (depth / 2 - 0.6f)), new Vector3(0.55f, 4f, 0.55f));
        }

        void TablePart(string name, Vector3 position, Vector3 scale)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(preview.transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = tableMaterial;
            Destroy(part.GetComponent<Collider>());
        }

        void OnDestroy()
        {
            if (tableMaterial != null) Destroy(tableMaterial);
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
            if (previewExtended) ShowPreview();
        }

        void Update()
        {
            if (game == null && page == Page.Lobby && net != null && previewExtended != net.ExtendedBoard)
                ShowPreview(net.ExtendedBoard);
        }

        void OnGameStarted(NetSession.StartInfo info)
        {
            if (preview != null) Destroy(preview.gameObject);
            rig.AutoSpin = false;
            rig.LockInput = false;
            game = gameObject.AddComponent<OnlineGame>();
            game.Begin(net, info, rig);
            BindGameExit();
        }

        void StartTest()
        {
            SaveName();
            if (preview != null) Destroy(preview.gameObject);
            rig.AutoSpin = false;
            rig.LockInput = false;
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
                ShowPreview();
            };
        }

        void OnGUI()
        {
            if (game != null) return;
            float w = BeginScaled();
            Box(new Rect(w / 2 - 260, 60, 520, 80), new Color(0, 0, 0, 0.35f));
            GUI.Label(new Rect(w / 2 - 260, 60, 520, 80), "Friendslop Hex Game", Title);

            float panelWidth = Mathf.Min(620, w - 32);
            var panel = new Rect((w - panelWidth) / 2, 160, panelWidth, page == Page.Lobby ? 710 : 480);
            Box(panel, Panel);
            GUILayout.BeginArea(new Rect(panel.x + 24, panel.y + 20, panel.width - 48, panel.height - 40));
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
            if (GUILayout.Button("Play", Button, GUILayout.Height(60))) { page = Page.Play; error = null; }
            GUILayout.Space(12);
            if (GUILayout.Button("Test", Button, GUILayout.Height(60))) { page = Page.Test; error = null; }
            GUILayout.Space(12);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Quit", Button, GUILayout.Height(40))) Application.Quit();
        }

        void TestPage()
        {
            GUILayout.Label("Local test game", Label);
            GUILayout.Label("Your name", Label);
            playerName = GUILayout.TextField(playerName, 16, Field, GUILayout.Height(40));
            GUILayout.Space(16);
            GUILayout.Label("Players (you + bots)", Label);
            testPlayers = 3 + GUILayout.SelectionGrid(testPlayers - 3, new[] { "3", "4", "5", "6" }, 4, Button, GUILayout.Height(44));
            GUILayout.Space(12);
            GUILayout.Label(testPlayers > 4 ? "Extended board" : "Standard board", Label);
            GUILayout.Label("Offline practice. Bots act every 0.45 seconds. Normal game rules and resources.", Label);
            GUILayout.Space(16);
            if (GUILayout.Button("Start test", Button, GUILayout.Height(52))) StartTest();
            if (GUILayout.Button("Back", Button, GUILayout.Height(40))) page = Page.Main;
        }

        void PlayPage()
        {
            GUI.enabled = !busy;
            GUILayout.Label("Play with friends", Title);
            GUILayout.Space(12);
            GUILayout.Label("Your name", Label);
            playerName = GUILayout.TextField(playerName, 16, Field, GUILayout.Height(40));
            GUILayout.Space(16);
            if (GUILayout.Button("Host a game", Button, GUILayout.Height(52))) Host();
            GUILayout.Space(12);
            if (GUILayout.Button("Join game", Button, GUILayout.Height(52))) { page = Page.Join; error = null; }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back", Button, GUILayout.Height(40))) { page = Page.Main; error = null; }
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
            if (GUILayout.Button("Join host lobby", Button, GUILayout.Height(52))) Join();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back", Button, GUILayout.Height(40))) { page = Page.Play; error = null; }
            GUI.enabled = true;
        }

        void LobbyPage()
        {
            if (net == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Join code: <b>{net.JoinCode}</b>", new GUIStyle(Label) { richText = true, fontSize = 26 });
            if (GUILayout.Button("Copy", Button, GUILayout.Width(90), GUILayout.Height(36))) GUIUtility.systemCopyBuffer = net.JoinCode;
            GUILayout.EndHorizontal();
            GUILayout.Space(10);

            GUILayout.Label(net.IsHost ? "Choose game size" : "Game size chosen by host", Label);
            GUILayout.BeginHorizontal();
            GUI.enabled = net.IsHost;
            if (GUILayout.Toggle(!net.ExtendedBoard, "3–4 PLAYERS", Button, GUILayout.Height(44)) && net.ExtendedBoard && net.IsHost)
            {
                if (net.Players.Count > 4) error = "More than four players are here. Use the 5–6 player game or have players leave first.";
                else { net.SetBoardMode(false); error = null; }
            }
            if (GUILayout.Toggle(net.ExtendedBoard, "5–6 PLAYERS", Button, GUILayout.Height(44)) && !net.ExtendedBoard && net.IsHost)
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
                var swatch = GUILayoutUtility.GetRect(28, 28, GUILayout.Width(28), GUILayout.Height(28));
                Box(swatch, PieceSets.Colours[p.PieceSet]);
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
                GUI.backgroundColor = PieceSets.Colours[s];
                GUI.enabled = !taken;
                if (GUILayout.Button(PieceSets.Names[s], Button, GUILayout.Height(40))) net.SetProfile(null, s);
                GUI.enabled = true;
                GUI.backgroundColor = old;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(16);
            GUILayout.BeginHorizontal();
            if (net.IsHost)
            {
                GUI.enabled = net.CanStart;
                if (GUILayout.Button("Start game", Button, GUILayout.Height(52))) net.StartGame();
                GUI.enabled = true;
            }
            else GUILayout.Label("Waiting for the host to start...", Label);
            if (GUILayout.Button("Leave", Button, GUILayout.Width(120), GUILayout.Height(52))) BackToMain(null);
            GUILayout.EndHorizontal();
            if (count < minimumPlayers)
                GUILayout.Label($"Waiting for {minimumPlayers - count} more player(s). Share the join code with friends.", Label);
        }
    }
}
