using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using FriendslopHexGame.Core;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Online play over Unity Multiplayer Services. The host creates a private session with Relay networking; its
    /// join code is what friends type in. On top of the Netcode connection runs a small named-message protocol: the
    /// lobby (names and piece sets), the start signal, player actions sent to the host, and full-state updates the
    /// host broadcasts after every change. Only the host runs the rules engine.
    /// <para>Rejoining: at the start every player gets a private seat key, saved in PlayerPrefs with the join code.
    /// A dropped seat stays in the game marked offline; joining the same code with that key puts them back.</para>
    /// </summary>
    public sealed class NetSession : MonoBehaviour
    {
        public const int MaxPlayers = 6;
        /// <summary>Session capacity, above <see cref="MaxPlayers"/> so a rejoining player always has room.</summary>
        const int SessionCapacity = 10;
        const string RejoinCodeKey = "rejoin.code", RejoinSeatKey = "rejoin.key";
        const string MsgHello = "ef.hello", MsgProfile = "ef.profile", MsgLobby = "ef.lobby", MsgStart = "ef.start", MsgKey = "ef.key";
        const string MsgAction = "ef.action", MsgUpdate = "ef.update", MsgError = "ef.error", MsgPresence = "ef.presence", MsgShow = "ef.show";

        public sealed class LobbyPlayer
        {
            public ulong ClientId;
            public string Name;
            public int PieceSet;
            /// <summary>A host-run bot seat (testing): it has no connection and the host plays its turns.</summary>
            public bool IsBot;
        }

        /// <summary>Seats are lobby order: Names[i] and PieceSets[i] belong to seat i; Seats maps each connection to its seat.</summary>
        public sealed class StartInfo
        {
            public ExtendedTurnMode ExtendedTurns;
            public bool ExtendedBoard;
            public List<string> Names = new List<string>();
            public List<int> PieceSets = new List<int>();
            /// <summary>Per seat: true when the host's bot plays it.</summary>
            public List<bool> Bots = new List<bool>();
            public Dictionary<ulong, int> Seats = new Dictionary<ulong, int>();

            public bool IsBot(int seat) => Bots != null && seat >= 0 && seat < Bots.Count && Bots[seat];
        }

        /// <summary>Bot client ids count down from the top of the range so they never collide with Netcode's ids.</summary>
        const ulong FirstBotId = ulong.MaxValue - 16;

        sealed class Hello
        {
            public string Name;
            public string Key;
        }

        sealed class LobbyInfo
        {
            public ExtendedTurnMode ExtendedTurns;
            public bool ExtendedBoard;
            public List<LobbyPlayer> Players;
        }

        sealed class Profile
        {
            public string Name;
            public int PieceSet = -1;
        }

        sealed class SeatKey
        {
            public string Code;
            public string Key;
        }

        public readonly List<LobbyPlayer> Players = new List<LobbyPlayer>();
        public string JoinCode { get; private set; }
        public bool IsHost { get; private set; }
        public bool Started { get; private set; }
        public bool ExtendedBoard { get; private set; }
        public ExtendedTurnMode ExtendedTurns { get; private set; }
        public int LobbyCapacity => ExtendedBoard ? 6 : 4;
        public int MinimumPlayers => ExtendedBoard ? 5 : 3;
        public bool CanStart => IsHost && !Started && Players.Count >= MinimumPlayers && Players.Count <= LobbyCapacity;
        public StartInfo Info { get; private set; }
        /// <summary>Per seat, once the game has started: false while that player is disconnected.</summary>
        public bool[] SeatConnected { get; private set; }
        public ulong LocalClientId => nm != null ? nm.LocalClientId : 0;
        public int LocalSeat => Info != null && Info.Seats.TryGetValue(LocalClientId, out int seat) ? seat : -1;

        public event Action<StartInfo> GameStarted;
        /// <summary>Client side: the host's full state as JSON.</summary>
        public event Action<string> UpdateReceived;
        /// <summary>Host side: a seat and the action JSON it sent.</summary>
        public event Action<int, string> ActionReceived;
        /// <summary>Host side: a player got back into their seat and needs the current state.</summary>
        public event Action<ulong> PlayerRejoined;
        public event Action<string> ErrorReceived;
        /// <summary>
        /// A cosmetic cue (what a player is doing: holding the robber, hovering a card to steal, playing a card).
        /// Host side: the seat that sent it and its JSON. Client side: -1 and the JSON the host relayed.
        /// Cues never change the game; only actions do.
        /// </summary>
        public event Action<int, string> ShowReceived;
        public event Action<string> Disconnected;

        ISession session;
        NetworkManager nm;
        string pendingName;
        string[] seatKeys;
        Dictionary<string, CustomMessagingManager.HandleNamedMessageDelegate> handlers;

        public static NetSession Create() => new GameObject("Net Session").AddComponent<NetSession>();

        // ---- connecting ----

        public async Task HostAsync(string name)
        {
            await PrepareAsync();
            var options = new SessionOptions { MaxPlayers = SessionCapacity, IsPrivate = true }.WithRelayNetwork();
            session = await MultiplayerService.Instance.CreateSessionAsync(options);
            IsHost = true;
            JoinCode = session.Code;
            Hook();
            Players.Clear();
            Players.Add(new LobbyPlayer { ClientId = nm.LocalClientId, Name = CleanName(name, 1), PieceSet = 0 });
        }

        public async Task JoinAsync(string code, string name)
        {
            await PrepareAsync();
            pendingName = name;
            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
            IsHost = false;
            JoinCode = session.Code;
            Hook();
            if (nm.IsConnectedClient) SendHello();
        }

        async Task PrepareAsync()
        {
            if (string.IsNullOrWhiteSpace(Application.cloudProjectId))
                throw new InvalidOperationException("Online play needs a linked Unity Cloud project. Stop Play mode, open Edit > Project Settings > Services, select your organization and link a project ID. Then restart Play mode and try again.");

            // A rejoin can start while the previous connection is still shutting down.
            for (int wait = 0; wait < 50 && NetworkManager.Singleton != null && (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.ShutdownInProgress); wait++)
                await Task.Delay(100);

            if (NetworkManager.Singleton == null)
            {
                var go = new GameObject("NetworkManager");
                DontDestroyOnLoad(go);
                var transport = go.AddComponent<UnityTransport>();
                var manager = go.AddComponent<NetworkManager>();
                manager.NetworkConfig = new NetworkConfig { NetworkTransport = transport, ConnectionApproval = false, EnableSceneManagement = false };
            }
            nm = NetworkManager.Singleton;

            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                // A random profile lets two copies of the game on one PC sign in as different players.
                var options = new InitializationOptions().SetProfile("p" + UnityEngine.Random.Range(0, 100000000));
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        void Hook()
        {
            handlers = new Dictionary<string, CustomMessagingManager.HandleNamedMessageDelegate>
            {
                [MsgHello] = (sender, reader) => OnHello(sender, Read(reader)),
                [MsgProfile] = (sender, reader) => OnProfile(sender, Read(reader)),
                [MsgLobby] = (sender, reader) => OnLobby(Read(reader)),
                [MsgStart] = (sender, reader) => OnStart(Read(reader)),
                [MsgKey] = (sender, reader) => OnKey(Read(reader)),
                [MsgAction] = (sender, reader) => OnAction(sender, Read(reader)),
                [MsgUpdate] = (sender, reader) => { if (!IsHost) UpdateReceived?.Invoke(Read(reader)); },
                [MsgError] = (sender, reader) => ErrorReceived?.Invoke(Read(reader)),
                [MsgPresence] = (sender, reader) => { if (!IsHost) SeatConnected = JsonConvert.DeserializeObject<bool[]>(Read(reader)); },
                [MsgShow] = (sender, reader) => OnShow(sender, Read(reader)),
            };
            foreach (var pair in handlers) nm.CustomMessagingManager.RegisterNamedMessageHandler(pair.Key, pair.Value);
            nm.OnClientConnectedCallback += OnClientConnected;
            nm.OnClientDisconnectCallback += OnClientDisconnected;
        }

        public async void Leave()
        {
            if (nm != null)
            {
                nm.OnClientConnectedCallback -= OnClientConnected;
                nm.OnClientDisconnectCallback -= OnClientDisconnected;
                if (nm.CustomMessagingManager != null && handlers != null)
                    foreach (var name in handlers.Keys) nm.CustomMessagingManager.UnregisterNamedMessageHandler(name);
            }
            var leaving = session;
            session = null;
            Destroy(gameObject);
            try
            {
                if (leaving != null) await leaving.LeaveAsync();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Leaving the session failed: " + e.Message);
            }
            if (nm != null && nm.IsListening) nm.Shutdown();
        }

        void OnClientConnected(ulong id)
        {
            if (!IsHost)
            {
                if (id == nm.LocalClientId) SendHello();
                return;
            }
            if (id == nm.LocalClientId || Started) return; // after the start, the hello decides whether it's a rejoin
            if (Players.Count >= LobbyCapacity)
            {
                nm.DisconnectClient(id);
                return;
            }
            Players.Add(new LobbyPlayer { ClientId = id, Name = "Player " + (Players.Count + 1), PieceSet = FreeSet() });
            BroadcastLobby();
        }

        void OnClientDisconnected(ulong id)
        {
            if (!IsHost)
            {
                if (id == nm.LocalClientId || id == NetworkManager.ServerClientId) Disconnected?.Invoke("Lost connection to the host.");
                return;
            }
            if (!Started)
            {
                if (Players.RemoveAll(p => p.ClientId == id) > 0) BroadcastLobby();
            }
            else if (Info.Seats.TryGetValue(id, out int seat))
            {
                Info.Seats.Remove(id);
                SeatConnected[seat] = Info.Seats.ContainsValue(seat);
                BroadcastPresence();
            }
        }

        // ---- lobby and rejoin ----

        void SendHello()
        {
            string key = PlayerPrefs.GetString(RejoinCodeKey, "") == JoinCode ? PlayerPrefs.GetString(RejoinSeatKey, "") : "";
            SendToServer(MsgHello, JsonConvert.SerializeObject(new Hello { Name = pendingName, Key = key }));
        }

        void OnHello(ulong sender, string json)
        {
            if (!IsHost) return;
            var hello = JsonConvert.DeserializeObject<Hello>(json);
            if (!Started)
            {
                ApplyProfile(sender, new Profile { Name = hello.Name });
                return;
            }
            int seat = string.IsNullOrEmpty(hello.Key) ? -1 : Array.IndexOf(seatKeys, hello.Key);
            if (seat < 0 || seat == LocalSeat || Info.IsBot(seat))
            {
                Send(MsgError, "That game has already started.", new[] { sender });
                nm.DisconnectClient(sender);
                return;
            }
            foreach (ulong stale in Info.Seats.Where(s => s.Value == seat).Select(s => s.Key).ToList())
            {
                Info.Seats.Remove(stale);
                if (nm.ConnectedClientsIds.Contains(stale)) nm.DisconnectClient(stale);
            }
            Info.Seats[sender] = seat;
            SeatConnected[seat] = true;
            Send(MsgStart, JsonConvert.SerializeObject(Info), new[] { sender });
            SendKey(sender, seat);
            BroadcastPresence();
            PlayerRejoined?.Invoke(sender);
        }

        /// <summary>Changes this player's name, and piece set if nobody else has it (-1 keeps the current one).</summary>
        public void SetProfile(string name, int pieceSet)
        {
            var profile = new Profile { Name = name, PieceSet = pieceSet };
            if (IsHost) ApplyProfile(nm.LocalClientId, profile);
            else SendToServer(MsgProfile, JsonConvert.SerializeObject(profile));
        }

        void OnProfile(ulong sender, string json)
        {
            if (IsHost) ApplyProfile(sender, JsonConvert.DeserializeObject<Profile>(json));
        }

        void ApplyProfile(ulong client, Profile profile)
        {
            var player = Players.FirstOrDefault(p => p.ClientId == client);
            if (player == null || Started) return;
            if (!string.IsNullOrWhiteSpace(profile.Name)) player.Name = CleanName(profile.Name, Players.IndexOf(player) + 1);
            if (profile.PieceSet >= 0 && profile.PieceSet < PieceSets.Count && Players.All(p => p == player || p.PieceSet != profile.PieceSet))
                player.PieceSet = profile.PieceSet;
            BroadcastLobby();
        }

        void OnLobby(string json)
        {
            if (IsHost) return;
            Players.Clear();
            var lobby = JsonConvert.DeserializeObject<LobbyInfo>(json);
            ExtendedBoard = lobby.ExtendedBoard;
            ExtendedTurns = lobby.ExtendedTurns;
            Players.AddRange(lobby.Players);
        }

        public bool CanAddBot => IsHost && !Started && Players.Count < LobbyCapacity;

        /// <summary>Host only: fills the next open seat with a bot (for testing hosted games).</summary>
        public bool AddBot()
        {
            if (!CanAddBot) return false;
            ulong id = FirstBotId;
            while (Players.Any(p => p.ClientId == id)) id--;
            int number = Players.Count(p => p.IsBot) + 1;
            Players.Add(new LobbyPlayer { ClientId = id, Name = "Bot " + number, PieceSet = FreeSet(), IsBot = true });
            BroadcastLobby();
            return true;
        }

        /// <summary>Host only: removes a bot seat from the lobby.</summary>
        public void RemoveBot(ulong id)
        {
            if (!IsHost || Started) return;
            if (Players.RemoveAll(p => p.IsBot && p.ClientId == id) > 0) BroadcastLobby();
        }

        public void SetBoardMode(bool extended)
        {
            if (!IsHost || Started || (!extended && Players.Count > 4)) return;
            ExtendedBoard = extended;
            BroadcastLobby();
        }

        public void SetExtendedTurns(ExtendedTurnMode mode)
        {
            if (!IsHost || Started || !Enum.IsDefined(typeof(ExtendedTurnMode), mode)) return;
            ExtendedTurns = mode;
            BroadcastLobby();
        }

        void BroadcastLobby() => SendToRemotes(MsgLobby, JsonConvert.SerializeObject(new LobbyInfo { ExtendedBoard = ExtendedBoard, ExtendedTurns = ExtendedTurns, Players = Players }));

        void OnKey(string json)
        {
            var key = JsonConvert.DeserializeObject<SeatKey>(json);
            PlayerPrefs.SetString(RejoinCodeKey, key.Code);
            PlayerPrefs.SetString(RejoinSeatKey, key.Key);
            PlayerPrefs.Save();
        }

        public static void ForgetRejoin()
        {
            PlayerPrefs.DeleteKey(RejoinCodeKey);
            PlayerPrefs.DeleteKey(RejoinSeatKey);
            PlayerPrefs.Save();
        }

        void SendKey(ulong client, int seat) =>
            Send(MsgKey, JsonConvert.SerializeObject(new SeatKey { Code = JoinCode, Key = seatKeys[seat] }), new[] { client });

        int FreeSet()
        {
            for (int s = 0; s < PieceSets.Count; s++)
                if (Players.All(p => p.PieceSet != s)) return s;
            return 0;
        }

        static string CleanName(string name, int seat)
        {
            name = (name ?? "").Trim();
            if (name.Length > 16) name = name.Substring(0, 16);
            return name.Length == 0 ? "Player " + seat : name;
        }

        // ---- game ----

        /// <summary>Host only: seats everyone in lobby order, hands out seat keys and tells all players the game is starting.</summary>
        public bool StartGame()
        {
            if (!CanStart) return false;
            Started = true;
            Info = new StartInfo { ExtendedBoard = ExtendedBoard, ExtendedTurns = ExtendedTurns };
            seatKeys = new string[Players.Count];
            SeatConnected = new bool[Players.Count];
            for (int i = 0; i < Players.Count; i++)
            {
                Info.Names.Add(Players[i].Name);
                Info.PieceSets.Add(Players[i].PieceSet);
                Info.Bots.Add(Players[i].IsBot);
                if (!Players[i].IsBot) Info.Seats[Players[i].ClientId] = i;   // bots have no connection
                seatKeys[i] = Guid.NewGuid().ToString("N");
                SeatConnected[i] = true;
            }
            SendToRemotes(MsgStart, JsonConvert.SerializeObject(Info));
            for (int i = 0; i < Players.Count; i++)
                if (!Players[i].IsBot && Players[i].ClientId != nm.LocalClientId) SendKey(Players[i].ClientId, i);
            BroadcastPresence();
            GameStarted?.Invoke(Info);
            return true;
        }

        void OnStart(string json)
        {
            if (IsHost || Started) return;
            Started = true;
            Info = JsonConvert.DeserializeObject<StartInfo>(json);
            SeatConnected ??= Enumerable.Repeat(true, Info.Names.Count).ToArray();
            GameStarted?.Invoke(Info);
        }

        void BroadcastPresence() => SendToRemotes(MsgPresence, JsonConvert.SerializeObject(SeatConnected));

        public void SendAction(string actionJson) => SendToServer(MsgAction, actionJson);

        void OnAction(ulong sender, string json)
        {
            if (IsHost && Info != null && Info.Seats.TryGetValue(sender, out int seat)) ActionReceived?.Invoke(seat, json);
        }

        /// <summary>Sends a cosmetic cue: the host to every other player, a client to the host (which relays it).</summary>
        public void SendShow(string cueJson)
        {
            if (IsHost) SendToRemotes(MsgShow, cueJson);
            else SendToServer(MsgShow, cueJson);
        }

        void OnShow(ulong sender, string json)
        {
            if (!IsHost) ShowReceived?.Invoke(-1, json);
            else if (Info != null && Info.Seats.TryGetValue(sender, out int seat)) ShowReceived?.Invoke(seat, json);
        }

        /// <summary>Host only: sends the full state to every other player.</summary>
        public void BroadcastState(string stateJson) => SendToRemotes(MsgUpdate, stateJson);

        /// <summary>Host only: sends the full state to one player (a rejoin).</summary>
        public void SendStateTo(ulong client, string stateJson) => Send(MsgUpdate, stateJson, new[] { client });

        /// <summary>Host only: tells one seat why their action was rejected.</summary>
        public void SendError(int seat, string text)
        {
            foreach (var pair in Info.Seats.Where(s => s.Value == seat && s.Key != nm.LocalClientId))
                Send(MsgError, text, new[] { pair.Key });
        }

        // ---- transport ----

        static string Read(FastBufferReader reader)
        {
            reader.ReadValueSafe(out string text);
            return text;
        }

        void SendToServer(string message, string payload)
        {
            if (nm == null || !nm.IsConnectedClient) return;
            using var writer = new FastBufferWriter(1024, Allocator.Temp, 8 * 1024 * 1024);
            writer.WriteValueSafe(payload);
            nm.CustomMessagingManager.SendNamedMessage(message, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        void SendToRemotes(string message, string payload)
        {
            if (nm == null || !nm.IsServer) return;
            Send(message, payload, nm.ConnectedClientsIds.Where(id => id != nm.LocalClientId).ToList());
        }

        void Send(string message, string payload, IReadOnlyList<ulong> targets)
        {
            if (targets.Count == 0 || nm == null || !nm.IsListening) return;
            using var writer = new FastBufferWriter(1024, Allocator.Temp, 8 * 1024 * 1024);
            writer.WriteValueSafe(payload);
            nm.CustomMessagingManager.SendNamedMessage(message, targets, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }
    }
}
