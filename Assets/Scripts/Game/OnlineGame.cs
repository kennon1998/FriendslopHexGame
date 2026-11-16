using System;
using System.Collections.Generic;
using System.Linq;
using FriendslopHexGame.Core;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// One online game on this screen. The host owns the <see cref="Engine"/>: it applies its own and its clients'
    /// actions and broadcasts the full state after each change. Clients only draw the state they receive and send
    /// their clicks to the host as actions. The HUD shows players, the local hand, dice, the log and the build buttons.
    /// </summary>
    public sealed partial class OnlineGame : MonoBehaviour
    {
        enum Tool { None, Road, Settlement, City }

        const float BotActionDelay = 0.45f, BoardRaycastDistance = 100f;

        public Action Exit;

        NetSession net;
        Engine engine;
        GameState state;
        BoardView board;
        CameraRig rig;
        int mySeat;
        Tool tool;
        bool trading;
        int give = -1, get = -1;
        /// <summary>Opponent chosen in the steal picker (-1 until picked).</summary>
        int stealFrom = -1;
        string toast, problem;
        float toastUntil;
        bool localTest;
        float nextBotAction;
        /// <summary>Hosted games: seats played by the host's bot (from the lobby's "Add bot").</summary>
        bool[] botSeats = new bool[0];
        DiceRoller dice;
        int shownRoll;

        bool IsBotSeat(int seat) => localTest ? seat != mySeat : seat >= 0 && seat < botSeats.Length && botSeats[seat];

        public void BeginTest(string playerName, int playerCount, CameraRig cameraRig)
        {
            localTest = true;
            rig = cameraRig;
            mySeat = 0;
            rig.SetSeat(mySeat, playerCount, playerCount > 4);
            var players = Enumerable.Range(0, playerCount)
                .Select(i => (i == 0 ? playerName : "Bot " + i, i)).ToList();
            int seed = Environment.TickCount;
            engine = new Engine(Engine.NewGame(new RulesetConfig(), players, seed), seed ^ 0x5eed);
            Show(engine.State);
            nextBotAction = Time.unscaledTime + BotActionDelay;
        }

        bool Connected(int seat) => localTest || net.SeatConnected == null ||
            seat >= net.SeatConnected.Length || net.SeatConnected[seat];
        /// <summary>What the markers currently show, so they are rebuilt only when it changes.</summary>
        string shownTargets;

        public void Begin(NetSession session, NetSession.StartInfo info, CameraRig cameraRig)
        {
            net = session;
            rig = cameraRig;
            mySeat = net.LocalSeat;
            rig.SetSeat(Mathf.Max(0, mySeat), info.Names.Count, info.ExtendedBoard);
            botSeats = Enumerable.Range(0, info.Names.Count).Select(info.IsBot).ToArray();
            nextBotAction = Time.unscaledTime + BotActionDelay;
            net.ErrorReceived += Toast;
            net.ShowReceived += OnShow;
            net.Disconnected += message => problem = message;
            if (net.IsHost)
            {
                var players = info.Names.Select((n, i) => (n, info.PieceSets[i])).ToList();
                int seed = Environment.TickCount;
                var config = new RulesetConfig();
                // Carry the host's board choice into the game and its serialized rules.
                config.StandardMaxPlayers = info.ExtendedBoard ? 0 : NetSession.MaxPlayers;
                config.ExtendedTurns = info.ExtendedTurns;
                engine = new Engine(Engine.NewGame(config, players, seed), seed ^ 0x5eed);
                net.ActionReceived += OnRemoteAction;
                net.PlayerRejoined += client => net.SendStateTo(client, JsonForSeat(net.Info.Seats[client]));
                Show(engine.State);
                PublishState();
            }
            else net.UpdateReceived += json => Show(JsonConvert.DeserializeObject<GameState>(json));
        }

        static string Json(GameState s) => JsonConvert.SerializeObject(s);

        string JsonForSeat(int seat)
        {
            return Json(state.ForSeat(seat));
        }

        void PublishState()
        {
            foreach (var seat in net.Info.Seats)
                if (seat.Key != net.LocalClientId) net.SendStateTo(seat.Key, JsonForSeat(seat.Value));
        }

        void Show(GameState s)
        {
            // Clients replace their copy each update; the board shape never changes, so it is built once.
            if (board == null)
            {
                board = new GameObject("Game Board").AddComponent<BoardView>();
                board.Build(s, rig.SeatYaw);
                dice = DiceRoller.Create(board.transform, s.Board.Rows.Length > 5);
            }
            // The host's engine updates one state object in place, so remember the last roll separately.
            bool rolled = s.RollCount != shownRoll && s.Die1 > 0;
            if (rolled)
                // All viewers place the throw in front of the active roller, using the same seat-to-table mapping.
                dice.Roll(s.Die1, s.Die2, CameraRig.SeatSide(s.PrimaryPlayer, s.Players.Count));
            shownRoll = s.RollCount;
            state = s;
            board.Sync(s);
            NoteRobber(s);
            NoteDevCards(s);
            NoteGains(s, rolled);
            NoteMoments(s, rolled);
            if (!MyTurn) tool = Tool.None;
            shownTargets = null;
        }

        bool MyTurn => state != null && state.Current == mySeat && state.Phase != Phase.GameOver;

        // What the last shown state looked like, to announce the big moments once each.
        int seenCurrent = -1, seenTurn = -1, seenRoadHolder = -1, seenArmyHolder = -1;
        bool seenOver, seenAny;

        /// <summary>Queues centre banners for the moments worth stopping for: your turn, a 7, an award changing hands, the win.</summary>
        void NoteMoments(GameState s, bool rolled)
        {
            int roadHolder = s.Players.FindIndex(p => p.LongestRoad), armyHolder = s.Players.FindIndex(p => p.LargestArmy);
            bool over = s.Phase == Phase.GameOver;
            if (seenAny)
            {
                // Banners for a roll wait for the dice to come to rest.
                float wait = rolled && dice != null ? dice.Duration + 0.3f : 0f;
                if (over && !seenOver)
                {
                    ClearAnnouncements();
                    Announce(s.Players[s.Winner].Name.ToUpperInvariant() + " WINS!", UITheme.Gold, s.Players[s.Winner].VictoryPoints + " victory points");
                }
                else if (!over)
                {
                    if (rolled && s.DiceTotal == 7) Announce("ROBBER!", UITheme.Negative, "A 7 was rolled", wait);
                    if (roadHolder >= 0 && roadHolder != seenRoadHolder) Announce("LONGEST ROAD", UITheme.Gold, s.Players[roadHolder].Name + " takes it  (+2 VP)", wait);
                    if (armyHolder >= 0 && armyHolder != seenArmyHolder) Announce("LARGEST ARMY", UITheme.Gold, s.Players[armyHolder].Name + " takes it  (+2 VP)", wait);
                    if (s.Current == mySeat && (seenCurrent != mySeat || seenTurn != s.Turn) && (s.Phase == Phase.Roll || s.Phase == Phase.SetupSettlement))
                        Announce("YOUR TURN", UITheme.Accent, s.Phase == Phase.Roll ? "Roll the dice" : "Place a settlement");
                }
            }
            seenAny = true;
            seenCurrent = s.Current;
            seenTurn = s.Turn;
            seenRoadHolder = roadHolder;
            seenArmyHolder = armyHolder;
            seenOver = over;
        }

        // ---- actions ----

        void Act(GameAction action)
        {
            if (localTest || net.IsHost) Run(mySeat, action);
            else net.SendAction(JsonConvert.SerializeObject(action));
            if (action.Type != ActionType.BankTrade) tool = Tool.None;
        }

        void OnRemoteAction(int seat, string json)
        {
            GameAction action;
            try
            {
                action = JsonConvert.DeserializeObject<GameAction>(json);
            }
            catch (JsonException)
            {
                return;
            }
            Run(seat, action);
        }

        /// <summary>Host only: validates and applies an action, then sends everyone the new state.</summary>
        void Run(int seat, GameAction action)
        {
            var events = new List<GameEvent>();
            var moment = MomentFor(seat, action);   // read before the action changes the state
            string error = engine.Apply(seat, action, events);
            if (error != null)
            {
                if (seat == mySeat) Toast(error);
                else if (!localTest) net.SendError(seat, error);
                else Debug.LogWarning("Test bot action rejected: " + error);
                return;
            }
            if (moment != null) Broadcast(moment);   // reaches every screen just ahead of the state it belongs to
            Show(engine.State);
            if (!localTest) PublishState();
            nextBotAction = Time.unscaledTime + Mathf.Max(BotActionDelay, MomentPause(moment));
        }

        void Toast(string text)
        {
            toast = text;
            toastUntil = Time.time + 3f;
        }

        // ---- board input ----

        void UpdateBots()
        {
            // Bots: every non-human seat in a local test, and "Add bot" seats in a hosted game (the host plays them).
            bool runsBots = localTest || (net != null && net.IsHost && engine != null);
            if (runsBots && state.Trade != null && IsBotSeat(state.Trade.To) && Time.unscaledTime >= nextBotAction)
                Run(state.Trade.To, TestBot.RespondToTrade(state));
            // After a 7, every bot that owes cards discards (it may not be their turn).
            if (runsBots && state.Phase == Phase.Discard && Time.unscaledTime >= nextBotAction)
            {
                int owing = Enumerable.Range(0, state.Players.Count).Where(p => IsBotSeat(p) && p < state.DiscardOwed.Length && state.DiscardOwed[p] > 0).DefaultIfEmpty(-1).First();
                if (owing >= 0) { nextBotAction = Time.unscaledTime + BotActionDelay; Run(owing, TestBot.Discard(state, owing)); }
            }
            else if (runsBots && IsBotSeat(state.Current) && state.Phase == Phase.StealCard) BotSteal();
            else if (runsBots && IsBotSeat(state.Current) && state.Phase != Phase.GameOver && Time.unscaledTime >= nextBotAction)
            {
                var action = TestBot.Choose(state);
                nextBotAction = Time.unscaledTime + BotActionDelay;
                if (action != null) Run(state.Current, action);
            }
            if (state.Phase != Phase.StealCard) botStealStart = -1;
        }

        float botStealStart = -1;
        int botStealShown;

        /// <summary>
        /// A bot's steal, acted out so the table can follow it like a human's: it settles on a victim, runs along a few
        /// of their cards, then takes one. The victim is the bot's normal choice; only the timing is added.
        /// </summary>
        void BotSteal()
        {
            float now = Time.unscaledTime;
            if (now < nextBotAction) return;
            var action = TestBot.Choose(state);
            if (action == null || action.Type != ActionType.Steal || action.Target < 0 || action.Target >= state.Players.Count)
            {
                if (action != null) Run(state.Current, action);
                return;
            }
            if (botStealStart < 0) { botStealStart = now; botStealShown = int.MinValue; }
            const float Choose = 0.6f, Reach = 0.4f, PerCard = 0.28f;
            float t = now - botStealStart;
            int count = Mathf.Max(1, state.Players[action.Target].CardCount), steps = Mathf.Min(count, 4);
            int victim = t < Choose ? -1 : action.Target;
            int step = t < Choose + Reach ? -1 : Mathf.Min(steps - 1, Mathf.FloorToInt((t - Choose - Reach) / PerCard));
            int card = step < 0 ? -1 : (state.Turn + step) % count;
            if (victim * 64 + card != botStealShown)
            {
                botStealShown = victim * 64 + card;
                Broadcast(new ShowCue { Kind = CueStealPick, Seat = state.Current, A = victim, B = card });
            }
            if (t < Choose + Reach + steps * PerCard + 0.2f) return;
            botStealStart = -1;
            action.Give = Mathf.Max(0, card);
            Run(state.Current, action);
        }

        void Update()
        {
            if (state == null || board == null) return;
            UpdateBots();
            UpdateTargets();
            UpdateFeedback();
            UpdateRobberShow();
            UpdateMoments();
            // Esc opens/closes the pause menu (the game keeps running for everyone else); while open the board ignores clicks.
            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) { paused = !paused; pausePage = PausePage.Main; }
            rig.LockInput = paused;
            if (paused) return;
            var mouse = Mouse.current;
            if (mouse == null || UpdateRobberDrag(mouse)) return;
            if (!mouse.leftButton.wasPressedThisFrame || OverHud(mouse.position.ReadValue())) return;
            var ray = rig.Camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out var hit, BoardRaycastDistance)) return;
            var pick = hit.collider.GetComponent<Pick>();
            if (pick == null) return;
            switch (pick.Kind)
            {
                case PickKind.Vertex:
                    Act(GameAction.Of(state.VertexOwner[pick.Id] == mySeat ? ActionType.PlaceCity : ActionType.PlaceSettlement, pick.Id));
                    break;
                case PickKind.Edge:
                    Act(GameAction.Of(ActionType.PlaceRoad, pick.Id));
                    break;
                case PickKind.Hex:
                    Act(GameAction.Of(ActionType.MoveRobber, pick.Id));
                    break;
            }
        }

        // ---- robber drag and drop, carried by the grab hand ----

        const float PlateTop = 0.226f, RobberLift = 0.45f, RobberHead = 0.43f;
        /// <summary>Seconds for the card hands to drop / rise, and for the third hand to reach / pull back.</summary>
        const float CardsMoveTime = 0.25f, ReachTime = 0.3f;
        bool draggingRobber;
        Transform grabHand;
        /// <summary>0 = card hands up holding the fan, 1 = lowered below the screen.</summary>
        float cardsDown;
        /// <summary>0 = third hand pulled back out of view, 1 = gripping the robber.</summary>
        float reach;

        /// <summary>
        /// Everyone has three hands. On a robber turn, pressing on the robber: the two card hands drop below the screen,
        /// the third hand reaches in and grabs the robber, which then follows the cursor and is set down on the hex under it
        /// (an illegal drop snaps back). The third hand then pulls back and the card hands rise again.
        /// Returns true while the drag owns the mouse.
        /// </summary>
        bool UpdateRobberDrag(Mouse mouse)
        {
            var robber = board.Robber;
            if (robber == null) return false;
            Vector2 pointer = mouse.position.ReadValue();
            if (!draggingRobber && MyTurn && state.Phase == Phase.MoveRobber && mouse.leftButton.wasPressedThisFrame && !OverHud(pointer))
            {
                var body = rig.Camera.WorldToScreenPoint(robber.position + Vector3.up * RobberHead * 0.6f);
                if (body.z > 0 && Vector2.Distance(body, pointer) <= Screen.height * 0.06f) draggingRobber = true;
            }

            // Sequence: cards down, then reach in; on release reach out, then cards up.
            float dt = Mathf.Min(Time.deltaTime, 1f / 30);   // a hitch never skips the motion
            if (draggingRobber)
            {
                cardsDown = Mathf.MoveTowards(cardsDown, 1, dt / CardsMoveTime);
                if (cardsDown >= 1) reach = Mathf.MoveTowards(reach, 1, dt / ReachTime);
            }
            else
            {
                reach = Mathf.MoveTowards(reach, 0, dt / ReachTime);
                if (reach <= 0) cardsDown = Mathf.MoveTowards(cardsDown, 0, dt / CardsMoveTime);
            }

            if (draggingRobber)
            {
                bool holding = reach >= 1;   // the robber only moves once the hand has it
                var ray = rig.Camera.ScreenPointToRay(pointer);
                if (holding && new Plane(Vector3.up, Vector3.up * PlateTop).Raycast(ray, out float distance))
                    robber.position = ray.GetPoint(distance) + Vector3.up * RobberLift;
                if (!mouse.leftButton.isPressed)
                {
                    draggingRobber = false;
                    int target = -1;
                    if (holding)
                        foreach (var hit in Physics.RaycastAll(ray, BoardRaycastDistance).OrderBy(h => h.distance))
                        {
                            var pick = hit.collider.GetComponent<Pick>();
                            if (pick != null && pick.Kind == PickKind.Hex) { target = pick.Id; break; }
                        }
                    if (target >= 0 && target != state.Robber)
                    {
                        // It waits above the tile until the move comes back as a state, then drops onto it.
                        robberHoverUntil = Time.time + 1.2f;
                        Act(GameAction.Of(ActionType.MoveRobber, target));
                    }
                    else SendCursor(new ShowCue { Kind = CueRobberLetGo });   // back where it was, on every screen
                }
            }
            PlaceHand(robber);
            return draggingRobber;
        }

        /// <summary>
        /// Side pinch for the rigged Simple Hands model (bone → rotation added to its rest pose): thumb and index pinch the
        /// robber's head, the other fingers curl into a fist. Fingers curl toward the palm with negative X.
        /// </summary>
        static readonly (string bone, Vector3 euler)[] GrabPose =
        {
            ("IndexFinger", new Vector3(-30, 0, 0)), ("Index2", new Vector3(-40, 0, 0)), ("Index3", new Vector3(-25, 0, 0)),
            ("MiddleFinger", new Vector3(-75, 0, 0)), ("Middle2", new Vector3(-90, 0, 0)), ("Middle3", new Vector3(-70, 0, 0)),
            ("RingFinger", new Vector3(-80, 0, 0)), ("Ring2", new Vector3(-90, 0, 0)), ("Ring3", new Vector3(-70, 0, 0)),
            ("LittleFinger", new Vector3(-85, 0, 0)), ("Little2", new Vector3(-90, 0, 0)), ("Little3", new Vector3(-70, 0, 0)),
            ("Thumb", new Vector3(-50, 0, -30)), ("Thumb2", new Vector3(-15, 0, 0)),
        };
        /// <summary>Hand orientation relative to the player's view (yaw 0): comes in from the right, thumbnail toward the camera.</summary>
        static readonly Quaternion GrabTurn = Quaternion.Euler(30, 75, -100);
        const float GrabHandScale = 1.4f;
        /// <summary>Where the fingertips meet, in the hand's local space (the robber's head goes here).</summary>
        Vector3 gripLocal;

        /// <summary>Third hand: hidden when pulled back; otherwise slides in from below the viewer toward the robber's head.</summary>
        void PlaceHand(Transform robber)
        {
            if (reach <= 0 || !ShowHands)
            {
                if (grabHand != null) grabHand.gameObject.SetActive(false);
                return;
            }
            if (grabHand == null)
            {
                var kit = ModelKit.Instance;
                if (kit != null && kit.GrabHandPrefab != null)
                {
                    grabHand = Instantiate(kit.GrabHandPrefab, board.transform).transform;
                    var animator = grabHand.GetComponent<Animator>();
                    if (animator != null) animator.enabled = false;   // keep the pose set below
                    var bones = grabHand.GetComponentsInChildren<Transform>().ToDictionary(t => t.name);
                    foreach (var (bone, euler) in GrabPose)
                        if (bones.TryGetValue(bone, out var t)) t.localRotation *= Quaternion.Euler(euler);
                    grabHand.localScale = Vector3.one * GrabHandScale;
                    // Pinch point: between the index and thumb tips (each last joint extended along its bone).
                    Vector3 Tip(string last, string prev) => bones[last].position + (bones[last].position - bones[prev].position) * 0.8f;
                    gripLocal = grabHand.InverseTransformPoint((Tip("Index3", "Index2") + Tip("Thumb2", "Thumb")) / 2);
                }
                else
                {
                    var prefab = kit != null ? kit.Get("SM_HandGrab") : null;   // fallback: the simple built-in hand
                    if (prefab == null) return;
                    grabHand = Instantiate(prefab, board.transform).transform;
                    gripLocal = Vector3.zero;
                }
                grabHand.name = "Grab hand";
                // This player's skin tone (per-instance material, so other hands keep theirs).
                foreach (var r in grabHand.GetComponentsInChildren<Renderer>())
                    if (r.material.HasProperty("_BaseColor")) r.material.SetColor("_BaseColor", r.material.GetColor("_BaseColor") * MySkin);
            }
            grabHand.gameObject.SetActive(true);
            // Side pinch turned with the player's view, thumb and index on the robber's head (fallback hand: wrist toward the player).
            grabHand.rotation = Quaternion.Euler(0, rig.Yaw, 0) * (gripLocal == Vector3.zero ? Quaternion.Euler(0, 180, 0) : GrabTurn);
            var grip = robber.position + Vector3.up * RobberHead - grabHand.TransformVector(gripLocal);
            var away = Vector3.Lerp(grip, rig.Camera.transform.position, 0.75f) + Vector3.down * 4f;   // below and in front of the camera, out of view
            grabHand.position = Vector3.Lerp(away, grip, Mathf.SmoothStep(0, 1, reach));
        }

        /// <summary>Which spots to mark: forced by setup and the robber, otherwise the chosen build tool.</summary>
        void UpdateTargets()
        {
            PickKind kind = PickKind.Vertex;
            IEnumerable<int> targets = null;
            string key = "none";
            if (MyTurn)
            {
                if (state.Phase == Phase.SetupSettlement || (state.Phase == Phase.Main && tool == Tool.Settlement))
                {
                    targets = Rules.LegalSettlements(state, mySeat);
                    key = "settlement";
                }
                else if (state.Phase == Phase.SetupRoad || state.Phase == Phase.FreeRoads || (state.Phase == Phase.Main && tool == Tool.Road))
                {
                    kind = PickKind.Edge;
                    targets = Rules.LegalRoads(state, mySeat);
                    key = "road";
                }
                else if (state.Phase == Phase.Main && tool == Tool.City)
                {
                    targets = Rules.LegalCities(state, mySeat);
                    key = "city";
                }
                else if (state.Phase == Phase.MoveRobber)
                {
                    kind = PickKind.Hex;
                    targets = Enumerable.Range(0, state.HexTerrain.Length).Where(h => h != state.Robber);
                    key = "robber";
                }
            }
            if (key == shownTargets) return;
            shownTargets = key;
            board.ShowTargets(kind, targets?.ToList(), PieceSets.Colours[state.Players[Math.Max(0, mySeat)].PieceSet]);
        }

        // ---- HUD ----

        readonly List<Rect> hudRects = new List<Rect>();

        static Vector2 PointerToGui(float x, float y) => ToGui(new Vector2(x, Screen.height - y));

        bool OverHud(Vector2 mousePixels)
        {
            var p = PointerToGui(mousePixels.x, mousePixels.y);
            return hudRects.Any(r => r.Contains(p));
        }

        Rect Hud(Rect r)
        {
            hudRects.Add(r);
            PanelBox(r);
            return r;
        }

        void OnGUI()
        {
            if (state == null)
            {
                BeginScaled();
                Text(new Rect(40, 40, 800, 50), "Waiting for the board from the host...", UITheme.Label, UITheme.Text, TextAnchor.MiddleLeft, true);
                return;
            }
            float w = guiWidth = BeginScaled();
            GUI.enabled = !paused;
            if (Event.current.type == EventType.Layout) hudRects.Clear();

            DrawPlayers(w);
            if (GameSettings.ShowPhaseHelp) DrawPhasePanel(w);
            DrawCostsCard(w);
            DrawBar(w);
            if (localTest)
            {
                var testPanel = Hud(new Rect(16, RefHeight - 372, 300, 54));   // clear of the development card row above the hand
                if (Btn(new Rect(testPanel.x + 8, testPanel.y + 8, 284, 38), "Back to menu")) Leave();
            }
            var popPivot = new Vector2(w / 2, 330);
            if (trading) { BeginPop("bank", new Vector2(w / 2, RefHeight - 330)); DrawTrade(w); EndPop(); }
            DrawEconomy(w);
            // The thief picks; everyone else watches the same panel follow the thief's cursor.
            if (state.Phase == Phase.StealCard) { BeginPop(MyTurn ? "steal" : "watch steal", popPivot); DrawSteal(w, MyTurn); EndPop(); }
            if (state.Phase == Phase.Discard && mySeat >= 0 && mySeat < state.DiscardOwed.Length && state.DiscardOwed[mySeat] > 0) { BeginPop("discard", popPivot); DrawDiscard(w); EndPop(); }
            DrawHarborTip();
            DrawRobberEvent(w);
            DrawFeedback(w);
            DrawStealReveal(w);
            DrawDevMoment(w);

            if (toast != null && Time.time < toastUntil)
            {
                var r = new Rect(w / 2 - 320, 118, 640, 52);
                Round(r, Fade(UITheme.Danger, 0.95f), 16);
                Round(r, UITheme.PanelBorder, 16, 3);
                Text(r, toast, FitSize(toast, UITheme.Body, 600, false), UITheme.Text, TextAnchor.MiddleCenter);
            }
            DrawAnnouncer(w);
            if (problem != null || state.Phase == Phase.GameOver) { BeginPop("end", new Vector2(w / 2, RefHeight / 2)); DrawEnd(w); EndPop(); }
            GUI.enabled = true;
            if (paused) DrawPause(w);
        }

        // ---- Esc menu ----

        enum PausePage { Main, Settings, Controls }
        bool paused;
        PausePage pausePage;

        void DrawPause(float w)
        {
            hudRects.Add(new Rect(0, 0, w, RefHeight));   // swallow clicks behind the menu
            Box(new Rect(0, 0, w, RefHeight), UITheme.Dim);
            if (pausePage == PausePage.Settings)
            {
                if (GameSettings.Draw(new Rect(w / 2 - 340, 70, 680, 680))) pausePage = PausePage.Main;
                return;
            }
            if (pausePage == PausePage.Controls)
            {
                var c = new Rect(w / 2 - 320, 110, 640, 560);
                MenuBox(c);
                GUI.Label(new Rect(c.x, c.y + 16, c.width, 40), "Controls", new GUIStyle(Title) { fontSize = 30 });
                string[] lines =
                {
                    "Left click — build on a glowing spot, pick cards",
                    "Drag the robber — move it after a 7",
                    "Right-drag — orbit the camera",
                    "Q / E — turn the camera",
                    "Mouse wheel — zoom",
                    "Space — restore your selected camera view",
                    "Hover a harbor — see its trade",
                    "Esc — this menu",
                };
                for (int i = 0; i < lines.Length; i++)
                    GUI.Label(new Rect(c.x + 50, c.y + 80 + i * 46, c.width - 100, 40), lines[i], new GUIStyle(Label) { fontSize = UITheme.Caption });
                if (Btn(new Rect(c.center.x - 100, c.yMax - 70, 200, 48), "Back")) pausePage = PausePage.Main;
                return;
            }
            var m = new Rect(w / 2 - 210, 170, 420, 470);
            MenuBox(m);
            GUI.Label(new Rect(m.x, m.y + 18, m.width, 44), "Paused", new GUIStyle(Title) { fontSize = 34 });
            float y = m.y + 84;
            bool Item(string label) { var r = new Rect(m.x + 40, y, m.width - 80, 56); y += 68; return Btn(r, label); }
            if (Btn(new Rect(m.x + 40, y, m.width - 80, 56), "Resume", true, ButtonKind.Primary)) paused = false;
            y += 68;
            if (Item("Settings")) { pausePage = PausePage.Settings; GameSettings.CurrentTab = GameSettings.Tab.Graphics; }
            if (Item("Controls")) pausePage = PausePage.Controls;
            if (Item(localTest ? "Leave test" : "Leave game")) { paused = false; Leave(); }
            if (Item("Quit to desktop")) Application.Quit();
        }

        string Banner()
        {
            var cur = state.Players[state.Current];
            if (state.Phase == Phase.GameOver) return $"{state.Players[state.Winner].Name} wins!";
            if (state.Phase == Phase.Discard)
            {
                int mine = mySeat >= 0 && mySeat < state.DiscardOwed.Length ? state.DiscardOwed[mySeat] : 0;
                return mine > 0 ? $"A 7! Discard {mine} cards" : "Waiting for players to discard";
            }
            if (!MyTurn)
            {
                bool online = Connected(state.Current);
                return online ? $"{cur.Name}'s turn" : $"Waiting for {cur.Name} to reconnect";
            }
            switch (state.Phase)
            {
                case Phase.FreeRoads: return $"Place {state.FreeRoadsRemaining} free road(s) on glowing edges";
                case Phase.SetupSettlement: return "Place a settlement on a glowing corner";
                case Phase.SetupRoad: return "Place a road next to it";
                case Phase.Roll: return "Your turn: roll the dice";
                case Phase.MoveRobber: return "Drag the robber to a new hex";
                case Phase.StealCard: return "Steal a card: pick a player, then a card";
                default: return tool == Tool.None ? (state.IsSpecialBuild ? "Special building: build, buy cards, or finish" : state.ExtraWindow > 0 ? "Paired action: build, bank trade, or play a card" : "Build, trade, or end your turn") : $"Click a glowing spot to build a {tool.ToString().ToLower()}";
            }
        }

        float guiWidth = 1600;

        /// <summary>
        /// Player cards run along the top in turn order (UI guide: an edge strip handles 4 to 6 players and covers
        /// only the far table edge). The strip stops short of the phase panel on the right.
        /// </summary>
        Rect PlayerCard(int seat)
        {
            int n = Mathf.Max(1, state.Players.Count);
            float available = guiWidth - UITheme.Margin * 2 - 372;
            float width = Mathf.Min(250, (available - 10 * (n - 1)) / n);
            return new Rect(UITheme.Margin + seat * (width + 10), UITheme.Margin, width, 86);
        }

        void DrawPlayers(float w)
        {
            for (int i = 0; i < state.Players.Count; i++)
            {
                var p = state.Players[i];
                var card = PlayerCard(i);
                bool active = i == state.Current && state.Phase != Phase.GameOver;
                // The active player's card grows and drops, with a gold frame and a turn marker (not colour alone).
                if (active) card = new Rect(card.x - 3, card.y, card.width + 6, card.height + 12);
                hudRects.Add(card);
                PanelBox(card);
                var colour = PieceSets.Colours[p.PieceSet];
                Round(new Rect(card.x + 5, card.y + 5, 10, card.height - 10), colour, 5);
                if (active) Round(card, UITheme.Gold, UITheme.RadiusPanel, 4);
                bool online = Connected(i);
                string name = p.Name + (i == mySeat ? " (you)" : "") + (online ? "" : " (offline)");
                float nameWidth = card.width - 32;
                Text(new Rect(card.x + 24, card.y + 6, nameWidth, 30), name, FitSize(name, UITheme.Body, nameWidth, false, 16), online ? UITheme.Text : UITheme.TextMuted, TextAnchor.MiddleLeft);
                int points = i == mySeat || state.Phase == Phase.GameOver ? p.VictoryPoints : p.PublicVictoryPoints;
                Number(new Rect(card.x + 22, card.y + 38, 40, 44), "vp" + i, points, UITheme.HudNumber - 6, UITheme.Gold);
                Text(new Rect(card.x + 62, card.y + 50, 40, 28), "VP", UITheme.Caption, UITheme.TextMuted, TextAnchor.MiddleLeft);
                float x = card.x + 98;
                bool wide = card.width >= 215;
                if (p.LongestRoad) { Chip(new Rect(x, card.y + 50, wide ? 62 : 30, 28), wide ? "ROAD" : "R", UITheme.Gold, UITheme.Ink); x += wide ? 66 : 34; }
                if (p.LargestArmy) { Chip(new Rect(x, card.y + 50, wide ? 62 : 30, 28), wide ? "ARMY" : "A", UITheme.Gold, UITheme.Ink); x += wide ? 66 : 34; }
                if (!p.LongestRoad && !p.LargestArmy && wide) Text(new Rect(x, card.y + 50, 80, 28), "road " + p.RoadLength, 18, UITheme.TextMuted, TextAnchor.MiddleLeft);
                if (i != mySeat) DrawCardBacks(new Rect(card.xMax - 82, card.y + 34, 74, 46), p.CardCount);
                else
                {
                    Number(new Rect(card.xMax - 84, card.y + 40, 34, 40), "cards" + i, p.CardCount, UITheme.Label, UITheme.Text);
                    Text(new Rect(card.xMax - 50, card.y + 50, 46, 28), "cards", 18, UITheme.TextMuted, TextAnchor.MiddleLeft);
                }
                if (active) Chip(new Rect(card.center.x - 44, card.yMax - 12, 88, 26), "TURN", UITheme.Gold, UITheme.Ink);
            }
        }

        /// <summary>Another player's hand as a small fan of card backs (up to five shown) with their card count on top.</summary>
        void DrawCardBacks(Rect area, int count)
        {
            var back = ModelKit.Instance != null ? ModelKit.Instance.CardBack : null;
            int shown = Mathf.Min(count, 5);
            const float cw = 22, ch = 34;
            float fanX = area.x + 24;
            var matrix = GUI.matrix;
            for (int i = 0; i < shown; i++)
            {
                float fan = shown == 1 ? 0 : 2f * i / (shown - 1) - 1;
                var card = new Rect(fanX - cw / 2 + fan * 12, area.y + 8 + 4 * fan * fan, cw, ch);   // offset fan (no tilt at this size)
                if (back != null) GUI.DrawTexture(card, back, ScaleMode.StretchToFill);
                else Box(card, new Color(0.62f, 0.22f, 0.12f));
                GUI.matrix = matrix;
            }
            var badge = new Rect(area.x + 46, area.center.y - 12, 28, 24);   // count beside the fan
            Round(badge, new Color(0.04f, 0.03f, 0.02f, 0.92f), 8);
            Number(badge, "backs" + Mathf.RoundToInt(area.x) + "_" + Mathf.RoundToInt(area.y), count, UITheme.Caption, UITheme.Text);
        }

        /// <summary>
        /// Rotates following GUI drawing about a point given in scaled GUI units. RotateAroundPivot expects screen pixels,
        /// so without converting, rotations drift whenever the window isn't the 900-px reference height.
        /// </summary>
        static void RotateGui(float angle, Vector2 guiPoint) =>
            GUIUtility.RotateAroundPivot(angle, GUI.matrix.MultiplyPoint3x4(guiPoint));
        // ---- discard after a 7: pick exactly half your hand ----

        int[] discardPick = new int[RulesetConfig.ResourceCount];

        void DrawDiscard(float w)
        {
            var me = state.Players[mySeat];
            int owed = state.DiscardOwed[mySeat];
            for (int r = 0; r < discardPick.Length; r++) discardPick[r] = Mathf.Clamp(discardPick[r], 0, me.Cards[r]);
            int picked = discardPick.Sum();
            var panel = Hud(new Rect(w / 2 - 330, 110, 660, 270));
            GUI.Label(new Rect(panel.x, panel.y + 10, panel.width, 36), $"Discard {owed} cards  ({picked}/{owed})",
                new GUIStyle(Label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter });
            for (int r = 0; r < RulesetConfig.ResourceCount; r++)
            {
                var col = new Rect(panel.x + 24 + r * 124, panel.y + 56, 112, 150);
                Box(col, ResourceColour(r));
                GUI.Label(new Rect(col.x, col.y + 6, col.width, 24), Engine.ResourceNames[r], new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.12f, 0.1f, 0.08f) } });
                GUI.Label(new Rect(col.x, col.y + 34, col.width, 24), $"have {me.Cards[r]}", new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontSize = UITheme.Caption, normal = { textColor = new Color(0.12f, 0.1f, 0.08f) } });
                GUI.Label(new Rect(col.x, col.y + 60, col.width, 40), discardPick[r].ToString(), new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontSize = 32, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.55f, 0.08f, 0.06f) } });
                if (Btn(new Rect(col.x + 6, col.y + 106, 46, 36), "−", discardPick[r] > 0)) discardPick[r]--;
                if (Btn(new Rect(col.xMax - 52, col.y + 106, 46, 36), "+", discardPick[r] < me.Cards[r] && picked < owed)) discardPick[r]++;
            }
            if (Btn(new Rect(panel.center.x - 120, panel.yMax - 54, 240, 44), "Discard", picked == owed))
            {
                Act(new GameAction { Type = ActionType.Discard, Cards = (int[])discardPick.Clone() });
                discardPick = new int[RulesetConfig.ResourceCount];
            }
        }
        // ---- harbor hover: big readout of the trade at the port under the mouse ----

        /// <summary>Distance of the harbor sign from its coast edge (matches BoardView).</summary>
        const float HarborChipOut = BoardView.HarborSignOut, HarborHoverRadius = 52;

        void DrawHarborTip()
        {
            if (!GameSettings.ShowHarborTips || paused || state == null || rig == null || Event.current.type != EventType.Repaint && Event.current.type != EventType.Layout) return;
            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 pointer = PointerToGui(mouse.position.ReadValue().x, mouse.position.ReadValue().y);
            var topo = state.Topo();
            Harbor best = null;
            float bestDist = HarborHoverRadius;
            foreach (var h in state.Harbors)
            {
                var e = topo.Edges[h.Edge];
                var (ox, oz) = topo.Outward(h.Edge);
                var world = new Vector3((float)(e.MidX + ox * HarborChipOut), 0.45f, (float)(e.MidZ + oz * HarborChipOut));
                var sp = rig.Camera.WorldToScreenPoint(world);
                if (sp.z <= 0) continue;
                float d = Vector2.Distance(ToGui(new Vector2(sp.x, Screen.height - sp.y)), pointer);
                if (d < bestDist) { bestDist = d; best = h; }
            }
            if (best == null) return;

            bool generic = best.Resource < 0;
            int rate = generic ? state.Rules.GenericHarborRate : state.Rules.ResourceHarborRate;
            var edge = topo.Edges[best.Edge];
            bool mine = mySeat >= 0 && (state.VertexOwner[edge.A] == mySeat || state.VertexOwner[edge.B] == mySeat);
            string what = generic ? "any resource" : Engine.ResourceNames[best.Resource];

            var r = new Rect(pointer.x + 24, pointer.y - 150, 400, 232);
            float screenWidth = Screen.width / (Screen.height / RefHeight);
            r.x = Mathf.Clamp(r.x, 8, screenWidth - r.width - 8);
            r.y = Mathf.Clamp(r.y, 8, RefHeight - r.height - 14);
            PanelBox(r);
            Round(r, generic ? Cream : ResourceColour(best.Resource), UITheme.RadiusPanel, 4);
            string heading = $"{rate}:1  {(generic ? "Any-resource port" : what + " port")}";
            Text(new Rect(r.x + 18, r.y + 12, 364, 40), heading, FitSize(heading, 30, 364, true, 20), UITheme.Accent, TextAnchor.MiddleLeft, false, true);
            Text(new Rect(r.x + 18, r.y + 58, 364, 84), generic ? $"Give {rate} cards of ONE resource. Receive 1 resource of your choice." : $"Give {rate} {what}. Receive 1 resource of your choice.", UITheme.Caption, UITheme.Text, TextAnchor.UpperLeft, false, false, true);
            InsetBox(new Rect(r.x + 12, r.y + 150, 376, 68));
            Text(new Rect(r.x + 22, r.y + 152, 356, 64), mine ? "✓ Your port rate applies in bank trades." : "Build a settlement at this port to use its rate.", 20, mine ? UITheme.Positive : UITheme.TextMuted, TextAnchor.MiddleLeft, false, false, true);
        }
        // ---- building costs card with Buy buttons ----

        /// <summary>Buy button areas on the building-costs art (fractions of the 1136×1385 image): road, settlement, city, development card.</summary>
        static readonly Rect[] BuyButtons =
        {
            new Rect(0.744f, 0.220f, 0.202f, 0.080f), new Rect(0.744f, 0.357f, 0.202f, 0.083f),
            new Rect(0.744f, 0.509f, 0.202f, 0.083f), new Rect(0.744f, 0.661f, 0.202f, 0.083f),
        };

        /// <summary>
        /// The building-costs card on the right. Buy lights up when you can afford it and have a legal spot; pressing it
        /// picks that piece, so the glowing spots appear and you click one to place it (the cost is paid on placement).
        /// Development cards are bought immediately from the fourth row.
        /// </summary>
        void DrawCostsCard(float w)
        {
            var art = ModelKit.Instance != null ? ModelKit.Instance.BuildCosts : null;
            if (art == null || mySeat < 0) return;
            const float width = 290;
            float height = width * art.height / art.width;
            var card = new Rect(w - width - 16, RefHeight - 146 - height, width, height);
            hudRects.Add(card);
            GUI.DrawTexture(card, art, ScaleMode.StretchToFill);
            bool main = MyTurn && state.Phase == Phase.Main;
            var tools = new[] { Tool.Road, Tool.Settlement, Tool.City };
            var able = new[]
            {
                main && Rules.LegalRoads(state, mySeat).Any(), main && Rules.LegalSettlements(state, mySeat).Any(), main && Rules.LegalCities(state, mySeat).Any(),
            };
            for (int i = 0; i < BuyButtons.Length; i++)
            {
                var f = BuyButtons[i];
                var button = new Rect(card.x + f.x * card.width, card.y + f.y * card.height, f.width * card.width, f.height * card.height);
                bool enabled = i < tools.Length ? able[i] : main && state.DevelopmentCardsRemaining > 0 && Rules.Afford(state.Players[mySeat], state.Rules.DevelopmentCost) == null;
                if (!enabled)
                {
                    Box(button, new Color(0.15f, 0.13f, 0.12f, 0.72f));
                    continue;
                }
                if (i < tools.Length && tool == tools[i]) { Box(new Rect(button.x - 3, button.y - 3, button.width + 6, 3), Color.yellow); Box(new Rect(button.x - 3, button.yMax, button.width + 6, 3), Color.yellow); Box(new Rect(button.x - 3, button.y, 3, button.height), Color.yellow); Box(new Rect(button.xMax, button.y, 3, button.height), Color.yellow); }
                if (GUI.Button(button, GUIContent.none, GUIStyle.none))
                {
                    if (i == 3) Act(GameAction.Of(ActionType.BuyDevelopment));
                    else tool = tool == tools[i] ? Tool.None : tools[i];
                }
            }
        }

        void DrawPhasePanel(float w)
        {
            var r = Hud(new Rect(w - 376, 16, 360, 284));
            string title = state.Phase switch
            {
                Phase.SetupSettlement => "SETUP: SETTLEMENT",
                Phase.SetupRoad => "SETUP: ROAD",
                Phase.Roll => "ROLL THE DICE",
                Phase.Discard => "DISCARD CARDS",
                Phase.MoveRobber => "MOVE THE ROBBER",
                Phase.StealCard => "STEAL A CARD",
                Phase.FreeRoads => "FREE ROADS",
                Phase.GameOver => "GAME OVER",
                _ => state.IsSpecialBuild ? "SPECIAL BUILDING" : state.ExtraWindow > 0 ? "PAIRED ACTION" : "BUILD & TRADE",
            };
            string explanation = state.Phase switch
            {
                Phase.SetupSettlement => "Place a starting settlement on a glowing corner. Leave space between settlements.",
                Phase.SetupRoad => "Place a road on a glowing edge next to the settlement just placed.",
                Phase.Roll => "Roll to collect resources. The matching numbered tiles produce for adjacent settlements and cities.",
                Phase.Discard => "Players above the hand limit must discard half their cards before the robber moves.",
                Phase.MoveRobber => "Move the robber to another tile. That tile cannot produce resources while the robber stays there.",
                Phase.StealCard => "Choose an eligible neighboring player, then take one random resource card.",
                Phase.FreeRoads => "Place the remaining free roads on glowing edges connected to your network.",
                Phase.GameOver => "The game is finished. The winner and final scores are shown.",
                _ => state.IsSpecialBuild ? "Build roads, settlements or cities, or buy development cards. No trading in this window." : state.ExtraWindow > 0 ? "Build, trade with the bank or use an eligible development card. Finish when you are done." : "Build, trade or use an eligible development card. End your turn when you are finished.",
            };
            Text(new Rect(r.x + 16, r.y + 10, 328, 40), title, FitSize(title, 30, 328, true, 20), UITheme.Accent, TextAnchor.MiddleLeft, false, true);
            Badge(new Rect(r.x + 16, r.y + 54, 28, 28), PieceSets.Colours[state.Players[state.Current].PieceSet]);
            Text(new Rect(r.x + 52, r.y + 52, 292, 32), state.Players[state.Current].Name, UITheme.Body, UITheme.Text, TextAnchor.MiddleLeft);
            Text(new Rect(r.x + 16, r.y + 90, 328, 112), explanation, 20, UITheme.TextMuted, TextAnchor.UpperLeft, false, false, true);
            InsetBox(new Rect(r.x + 12, r.y + 206, 336, 66));
            Text(new Rect(r.x + 22, r.y + 208, 316, 62), Banner(), UITheme.Caption, UITheme.Text, TextAnchor.MiddleLeft, false, false, true);
        }
        void DrawBar(float w)
        {
            // Action panel bottom right; the hand is fanned out in the bottom middle.
            var r = Hud(new Rect(w - 488, RefHeight - 130, 472, 114));
            if (mySeat < 0) return;
            var me = state.Players[mySeat];

            // The card hands (and the cards) drop below the screen while the third hand moves the robber.
            float lowered = Mathf.SmoothStep(0, 1, cardsDown) * 420;
            if (lowered < 400) DrawHand(new Rect(16, RefHeight - 195 + lowered, 560, 220), me);   // left-anchored fan sits low to keep the board clear

            // Dice
            var dice = new Rect(r.x + 8, r.y + 12, 100, 90);
            InsetBox(dice);
            if (state.Die1 > 0)
            {
                Number(new Rect(dice.x, dice.y + 4, dice.width, 52), "dice", state.DiceTotal, UITheme.HudNumber + 4, state.DiceTotal == 7 ? UITheme.Negative : UITheme.Text);
                Text(new Rect(dice.x, dice.y + 56, dice.width, 28), $"{state.Die1} + {state.Die2}", UITheme.Caption, UITheme.TextMuted, TextAnchor.MiddleCenter);
            }
            else Text(dice, "DICE", UITheme.Caption, UITheme.TextMuted, TextAnchor.MiddleCenter, false, true);

            // Buttons
            bool main = MyTurn && state.Phase == Phase.Main;
            float bx = r.x + 116;
            if (MyTurn && state.Phase == Phase.Roll)
            {
                if (Btn(new Rect(bx, r.y + 12, 348, 90), "Roll dice", true, ButtonKind.Primary)) Act(GameAction.Of(ActionType.Roll));
                return;
            }
            // Building is bought from the costs card; this panel keeps trading and ending the turn.
            if (Btn(new Rect(bx, r.y + 12, 348, 42), trading ? "Close trade" : "Trade with the bank", main && !state.IsSpecialBuild)) trading = !trading;
            if (Btn(new Rect(bx, r.y + 60, 348, 42), "End turn", main, ButtonKind.Primary))
            {
                trading = false;
                Act(GameAction.Of(ActionType.EndTurn));
            }
            if (!main || state.IsSpecialBuild) trading = false;
        }

        // The hand: one card per resource, compressed into a fan as the hand grows. Development cards are a separate row above it.
        void DrawHand(Rect area, PlayerState player)
        {
            hudRects.Add(area);
            int devCount = HandDevCount(player);
            string caption = $"YOUR HAND  ·  {player.CardCount} cards" + (devCount > 0 ? $"  +  {devCount} dev" : "");
            Round(new Rect(area.center.x - 190, RefHeight - 42, 380, 34), Panel, 14);
            Text(new Rect(area.x, RefHeight - 42, area.width, 34), caption, UITheme.Caption, UITheme.Text, TextAnchor.MiddleCenter);
            // Cards still flying in from the board are not in the hand yet.
            int resourceCount = 0;
            for (int resource = 0; resource < RulesetConfig.ResourceCount; resource++) resourceCount += HandShown(player, resource);
            DrawDevRow(area, player, devCount);
            int count = resourceCount;
            if (count == 0) return;
            // Held like a hand of playing cards: every card turns about one point well below the hand, so they arc
            // and overlap with each card's left edge and corner showing. The spread tightens as the hand grows.
            const float width = 122, height = 176, Radius = 330, MaxSpread = 58;
            float per = count > 1 ? Mathf.Min(8.5f, MaxSpread / (count - 1)) : 0;
            var pivot = new Vector2(area.center.x, area.y + 40 + height / 2 + Radius);
            var rects = new Rect[count];
            var cards = new int[count];
            var angles = new float[count];
            int hovered = -1, index = 0;
            var mouse = Mouse.current;
            Vector2 pointer = mouse == null ? new Vector2(-10000, -10000) :
                PointerToGui(mouse.position.ReadValue().x, mouse.position.ReadValue().y);
            void Place(int card)
            {
                float angle = (index - (count - 1) / 2f) * per;
                var centre = pivot + new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), -Mathf.Cos(angle * Mathf.Deg2Rad)) * Radius;
                rects[index] = new Rect(centre.x - width / 2, centre.y - height / 2, width, height);
                cards[index] = card;
                angles[index] = angle;
                Vector2 local = (Vector2)(Quaternion.Euler(0, 0, -angle) * (Vector3)(pointer - rects[index].center)) + rects[index].center;
                if (rects[index].Contains(local)) hovered = index;
                index++;
            }
            for (int resource = 0; resource < RulesetConfig.ResourceCount; resource++)
                for (int copy = 0; copy < HandShown(player, resource); copy++) Place(resource);
            void Draw(Rect rect, int i, bool raised) => DrawResourceCard(rect, cards[i], angles[i], raised);
            // Two hands hold the fan from below, in this player's skin tone: palms and fingers behind the cards,
            // thumbs pressing on the front. The right hand is the left one mirrored.
            var kit = ModelKit.Instance;
            DrawHolders(kit != null ? kit.HandBack : null, rects, angles, hovered);
            for (int i = 0; i < count; i++)
                if (i != hovered) Draw(rects[i], i, false);
            DrawHolders(kit != null ? kit.HandThumb : null, rects, angles, hovered);
            if (hovered < 0) return;
            // The hovered card slides out along its own direction, keeping its tilt.
            var lifted = rects[hovered];
            float a = angles[hovered] * Mathf.Deg2Rad;
            lifted.position += new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * 36;
            Draw(lifted, hovered, true);
        }

        /// <summary>
        /// My development cards, as their own row of smaller cards just above the resource fan, so the two never mix.
        /// The card under the cursor lifts; clicking it opens the panel, where it can be read and played.
        /// </summary>
        void DrawDevRow(Rect area, PlayerState player, int devCount)
        {
            if (devCount == 0) return;
            const float width = 80, height = 115;
            float step = devCount > 1 ? Mathf.Min(width + 8, (area.width - 60 - width) / (devCount - 1)) : 0;
            var row = new Rect(area.x + 8, area.y - 96, width + step * (devCount - 1), height);
            hudRects.Add(row);
            var pointer = Event.current.mousePosition;
            int hovered = -1;
            for (int d = 0; d < devCount; d++)
                if (new Rect(row.x + d * step, row.y, d == devCount - 1 ? width : Mathf.Max(step, 1), height).Contains(pointer)) hovered = d;
            for (int d = 0; d < devCount; d++)
                if (d != hovered) DrawHandDevCard(new Rect(row.x + d * step, row.y, width, height), player.Development[d], 0, false);
            if (hovered < 0) return;
            DrawHandDevCard(new Rect(row.x + hovered * step, row.y - 14, width, height), player.Development[hovered], 0, true);
            if (GUI.enabled && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Event.current.Use();
                OpenDevelopment((int)player.Development[hovered].Kind);
            }
        }

        /// <summary>Skin tone per seat, as a tint over the hand texture (white = the texture's own light skin).</summary>
        public static readonly Color[] SkinTones =
        {
            new Color(1.00f, 1.00f, 1.00f), new Color(0.80f, 0.66f, 0.56f), new Color(0.93f, 0.84f, 0.76f),
            new Color(0.55f, 0.42f, 0.33f), new Color(0.68f, 0.54f, 0.43f), new Color(0.38f, 0.28f, 0.22f),
        };
        Color MySkin => SkinTones[Mathf.Max(0, mySeat) % SkinTones.Length];

        // Measured from the 600×600 hand render (fractions): the fingers span u 0.39–0.71 and start at v 0.27 (thumb points up, tip at v 0.47);
        // the palm and wrist run down to v 0.86. Each hand is sized so its fingers fit inside the card it holds.
        const float FingerCentreU = 0.55f, FingerWidthU = 0.32f, FingerTopV = 0.27f, FingerInset = 8, FingerTop = 26, HandScale = 1.75f;

        /// <summary>
        /// Left hand (mirrored) on the leftmost card, right hand on the rightmost, thumbs pointing in toward the fan, each turned with its card. Fingers
        /// stay behind and inside that card; only the palm and wrist show below it, and the thumbs (front layer) press on it.
        /// </summary>
        /// <summary>Hands are invisible for now (user choice); flip to bring back the card hands and the grab hand.</summary>
        const bool ShowHands = false;

        void DrawHolders(Texture2D layer, Rect[] rects, float[] angles, int hovered)
        {
            if (!ShowHands || layer == null || rects.Length == 0) return;
            var old = GUI.color;
            GUI.color = MySkin;
            var matrix = GUI.matrix;
            int last = rects.Length - 1;
            for (int side = 0; side < (last > 0 ? 2 : 1); side++)
            {
                bool right = side == 1;
                int index = right ? last : 0;
                var card = rects[index];
                float angle = angles[index];
                if (index == hovered) { card.y -= 32; angle = 0; }   // follows the raised card
                // 1.75x the card-width fit: the fingers line up with the card's outer edge and run inward behind the
                // neighbouring cards, so they never show past the fan. The render's thumb points left, so the left hand is mirrored.
                float size = card.width * 0.9f / FingerWidthU * HandScale;
                float outerU = right ? FingerCentreU + FingerWidthU / 2 : 1 - (FingerCentreU + FingerWidthU / 2);
                float x = right ? card.xMax - FingerInset - outerU * size : card.x + FingerInset - outerU * size;
                var rect = new Rect(x, card.y + FingerTop - FingerTopV * size, size, size);
                RotateGui(angle, card.center);
                GUI.DrawTextureWithTexCoords(rect, layer, right ? new Rect(0, 0, 1, 1) : new Rect(1, 0, -1, 1));
                GUI.matrix = matrix;
            }
            GUI.color = old;
        }
        // Resource order matches Engine.ResourceNames and the serialized player hand.
        static readonly string[] CardArtNames = { "lumber", "brick", "wool", "grain", "ore" };
        readonly Texture2D[] cardArt = new Texture2D[RulesetConfig.ResourceCount];
        bool cardArtLoaded;

        void EnsureCardArtLoaded()
        {
            if (!cardArtLoaded)
            {
                for (int i = 0; i < cardArt.Length; i++)
                    cardArt[i] = Resources.Load<Texture2D>("Cards/" + CardArtNames[i]);
                cardArtLoaded = true;
            }
        }

        void DrawResourceCard(Rect card, int resource, float angle, bool raised)
        {
            EnsureCardArtLoaded();
            var matrix = GUI.matrix;
            RotateGui(angle, card.center);
            Box(new Rect(card.x + 4, card.y + 5, card.width, card.height), new Color(0, 0, 0, 0.35f));
            Box(card, raised ? Color.white : new Color(0.93f, 0.87f, 0.72f));
            var inner = new Rect(card.x + 4, card.y + 4, card.width - 8, card.height - 8);
            Box(inner, ResourceColour(resource));
            var small = new GUIStyle(Label) { fontSize = UITheme.Caption, fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.12f, 0.13f, 0.10f) } };
            var art = cardArt[resource];
            if (art != null)
            {
                GUI.DrawTexture(inner, art, ScaleMode.ScaleAndCrop, true);
                var caption = new Rect(inner.x, inner.yMax - 22, inner.width, 22);
                Box(caption, new Color(0.08f, 0.06f, 0.04f, 0.85f));
                GUI.Label(caption, Engine.ResourceNames[resource], new GUIStyle(Label) { fontSize = UITheme.Caption, alignment = TextAnchor.MiddleCenter });
            }
            else
            {
                GUI.Label(new Rect(card.x + 5, card.y + 5, 22, 24), Engine.ResourceNames[resource].Substring(0, 1), small);
                Box(new Rect(card.x + 12, card.y + 32, card.width - 24, 54), new Color(1, 1, 1, 0.22f));
                GUI.Label(new Rect(card.x + 12, card.y + 32, card.width - 24, 54), Engine.ResourceNames[resource].ToUpperInvariant(), small);
                GUI.Label(new Rect(card.x + 4, card.y + 91, card.width - 8, 27), Engine.ResourceNames[resource], small);
            }
            GUI.matrix = matrix;
        }

        void DrawTrade(float w)
        {
            var me = state.Players[mySeat];
            var r = Hud(new Rect(w / 2 - 370, RefHeight - 480, 740, 306));
            GUI.Label(new Rect(r.x + 16, r.y + 8, 708, 32), "GIVE — your bank / port rate", Label);
            for (int res = 0; res < RulesetConfig.ResourceCount; res++)
            {
                int rate = Rules.TradeRate(state, mySeat, res);
                if (Btn(new Rect(r.x + 16 + 142 * res, r.y + 48, 134, 64), $"{Engine.ResourceNames[res]}\n{rate} for 1", me.Cards[res] >= rate, ButtonKind.Secondary, give == res)) give = res;
                if (Btn(new Rect(r.x + 16 + 142 * res, r.y + 160, 134, 64), $"{Engine.ResourceNames[res]}\nBank: {state.Bank[res]}", state.Bank[res] > 0, ButtonKind.Secondary, get == res)) get = res;
            }
            GUI.Label(new Rect(r.x + 16, r.y + 120, 708, 32), "RECEIVE — choose one resource", Label);
            bool ok = give >= 0 && get >= 0 && give != get && state.Bank[get] > 0 && me.Cards[give] >= Rules.TradeRate(state, mySeat, give);
            string exchange = give >= 0 && get >= 0 ? $"Give {Rules.TradeRate(state, mySeat, give)} {Engine.ResourceNames[give]} → Get 1 {Engine.ResourceNames[get]}" : "Choose what to give and receive";
            if (Btn(new Rect(r.x + 16, r.y + 248, 708, 46), exchange, ok, ButtonKind.Primary))
                Act(new GameAction { Type = ActionType.BankTrade, Give = give, Get = get });
        }
        void DrawEnd(float w)
        {
            var r = Hud(new Rect(w / 2 - 330, RefHeight / 2 - 130, 660, 270));
            bool won = problem == null;
            string headline = won ? state.Players[state.Winner].Name + " wins!" : "Game stopped";
            string detail = won ? $"{state.Players[state.Winner].VictoryPoints} victory points" : problem;
            Text(new Rect(r.x + 20, r.y + 24, r.width - 40, 70), headline, FitSize(headline, UITheme.H1, r.width - 60, true, 28), won ? UITheme.Gold : UITheme.Negative, TextAnchor.MiddleCenter, false, true);
            Text(new Rect(r.x + 30, r.y + 100, r.width - 60, 70), detail, UITheme.Label, UITheme.Text, TextAnchor.MiddleCenter, false, false, true);
            if (Btn(new Rect(r.center.x - 140, r.y + 186, 280, 60), "Back to menu", true, ButtonKind.Primary)) Leave();
        }

        void Leave()
        {
            if (!localTest && state != null && state.Phase == Phase.GameOver) NetSession.ForgetRejoin();
            if (board != null) Destroy(board.gameObject);
            if (net != null) net.Leave();
            Exit?.Invoke();
        }

        static Color ResourceColour(int res) => res switch
        {
            0 => new Color(0.42f, 0.62f, 0.43f), // lumber, forest green lightened for contrast
            1 => new Color(0.75f, 0.42f, 0.33f), // brick #c06a55
            2 => new Color(0.64f, 0.86f, 0.68f), // wool #a3dcad
            3 => new Color(0.98f, 0.90f, 0.43f), // grain #fae66d
            _ => new Color(0.66f, 0.68f, 0.72f), // ore
        };
    }
}
