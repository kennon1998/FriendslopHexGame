using System;
using System.Collections.Generic;
using System.Linq;

namespace FriendslopHexGame.Core
{
    /// <summary>
    /// The only code that changes a <see cref="GameState"/>. Runs on the host; clients just draw the state it sends.
    /// <see cref="Apply"/> validates the action for that seat and either returns an error (state untouched) or
    /// mutates the state and returns the events it produced.
    /// </summary>
    public sealed class Engine
    {
        const int LogLength = 12;
        public static readonly string[] ResourceNames = { "Lumber", "Brick", "Wool", "Grain", "Ore" };

        public GameState State { get; }
        readonly Random rng;

        public Engine(GameState state, int rngSeed)
        {
            State = state;
            rng = new Random(rngSeed);
        }

        public static GameState NewGame(RulesetConfig rules, IList<(string name, int pieceSet)> players, int seed)
        {
            var board = rules.BoardFor(players.Count);
            var s = new GameState { Rules = rules, Board = board, Seed = seed };
            var topo = s.Topo();
            s.VertexOwner = Enumerable.Repeat(-1, topo.Vertices.Count).ToArray();
            s.VertexLevel = new int[topo.Vertices.Count];
            s.EdgeOwner = Enumerable.Repeat(-1, topo.Edges.Count).ToArray();
            foreach (var (name, set) in players) s.Players.Add(new PlayerState { Name = name, PieceSet = set });
            BoardGenerator.Generate(s, new Random(seed));
            s.Phase = Phase.SetupSettlement;
            s.Current = 0;
            s.Log.Add($"{s.Players[0].Name}, place your first settlement.");
            return s;
        }

        public string Apply(int player, GameAction a, List<GameEvent> events)
        {
            var s = State;
            if (a == null) return "Empty action.";
            if (s.Phase == Phase.GameOver) return "The game is over.";
            if (player != s.Current) return "It isn't your turn.";
            switch (a.Type)
            {
                case ActionType.PlaceSettlement: return PlaceSettlement(player, a.Target, events);
                case ActionType.PlaceRoad: return PlaceRoad(player, a.Target, events);
                case ActionType.PlaceCity: return PlaceCity(player, a.Target, events);
                case ActionType.Roll: return Roll(player, events);
                case ActionType.MoveRobber: return MoveRobber(player, a.Target, events);
                case ActionType.BankTrade: return BankTrade(player, a.Give, a.Get, events);
                case ActionType.EndTurn: return EndTurn(player, events);
                case ActionType.Steal: return Steal(player, a.Target, events);
                default: return "Unknown action.";
            }
        }

        string PlaceSettlement(int player, int v, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.SetupSettlement && s.Phase != Phase.Main) return "You can't build a settlement now.";
            string error = Rules.CheckSettlement(s, player, v);
            if (error != null) return error;
            var p = s.Players[player];
            if (s.Phase == Phase.Main) Pay(p, s.Rules.SettlementCost);
            s.VertexOwner[v] = player;
            s.VertexLevel[v] = 1;
            p.Settlements++;
            Emit(events, "build", player, $"{p.Name} built a settlement.");

            if (s.Phase == Phase.SetupSettlement)
            {
                // The second setup settlement collects one card from each producing hex around it.
                if (s.SetupStep >= s.Players.Count)
                    foreach (int h in s.Topo().Vertices[v].Hexes)
                        if (RulesetConfig.Produces((Terrain)s.HexTerrain[h]) is Resource r) p.Cards[(int)r]++;
                s.SetupVertex = v;
                s.Phase = Phase.SetupRoad;
            }
            else CheckWin(player, events);
            return null;
        }

        string PlaceRoad(int player, int e, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.SetupRoad && s.Phase != Phase.Main) return "You can't build a road now.";
            string error = Rules.CheckRoad(s, player, e);
            if (error != null) return error;
            var p = s.Players[player];
            if (s.Phase == Phase.Main) Pay(p, s.Rules.RoadCost);
            s.EdgeOwner[e] = player;
            p.Roads++;
            Emit(events, "build", player, $"{p.Name} built a road.");
            if (s.Phase == Phase.SetupRoad) AdvanceSetup(events);
            return null;
        }

        void AdvanceSetup(List<GameEvent> events)
        {
            var s = State;
            s.SetupStep++;
            s.SetupVertex = -1;
            int n = s.Players.Count;
            if (s.SetupStep >= 2 * n)
            {
                s.Current = 0;
                s.Turn = 1;
                s.Phase = Phase.Roll;
                Emit(events, "turn", 0, $"Setup done. {s.Players[0].Name} rolls first.");
                return;
            }
            s.Current = Rules.SetupSeat(s.SetupStep, n);
            s.Phase = Phase.SetupSettlement;
            Emit(events, "turn", s.Current, $"{s.Players[s.Current].Name}, place a settlement.");
        }

        string PlaceCity(int player, int v, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.Main) return "You can't build a city now.";
            string error = Rules.CheckCity(s, player, v);
            if (error != null) return error;
            var p = s.Players[player];
            Pay(p, s.Rules.CityCost);
            s.VertexLevel[v] = 2;
            p.Settlements--;
            p.Cities++;
            Emit(events, "build", player, $"{p.Name} upgraded to a city.");
            CheckWin(player, events);
            return null;
        }

        string Roll(int player, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.Roll) return "You can't roll now.";
            s.Die1 = rng.Next(1, 7);
            s.Die2 = rng.Next(1, 7);
            int total = s.DiceTotal;
            Emit(events, "roll", player, $"{s.Players[player].Name} rolled {total}.");
            if (total == 7)
            {
                s.Phase = Phase.MoveRobber;
                Emit(events, "robber", player, $"{s.Players[player].Name} must move the robber.");
                return null;
            }
            Produce(total, events);
            s.Phase = Phase.Main;
            return null;
        }

        void Produce(int total, List<GameEvent> events)
        {
            var s = State;
            var topo = s.Topo();
            var gained = new int[s.Players.Count, RulesetConfig.ResourceCount];
            for (int h = 0; h < topo.Hexes.Count; h++)
            {
                if (s.HexToken[h] != total || h == s.Robber) continue;
                if (!(RulesetConfig.Produces((Terrain)s.HexTerrain[h]) is Resource r)) continue;
                foreach (int v in topo.Hexes[h].Vertices)
                    if (s.VertexOwner[v] >= 0) gained[s.VertexOwner[v], (int)r] += s.VertexLevel[v];
            }
            for (int p = 0; p < s.Players.Count; p++)
            {
                var parts = new List<string>();
                for (int r = 0; r < RulesetConfig.ResourceCount; r++)
                {
                    if (gained[p, r] == 0) continue;
                    s.Players[p].Cards[r] += gained[p, r];
                    parts.Add($"{gained[p, r]} {ResourceNames[r]}");
                }
                if (parts.Count > 0) Emit(events, "produce", p, $"{s.Players[p].Name} got {string.Join(", ", parts)}.");
            }
        }

        string MoveRobber(int player, int hex, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.MoveRobber) return "You can't move the robber now.";
            string error = Rules.CheckRobber(s, hex);
            if (error != null) return error;
            s.Robber = hex;
            Emit(events, "robber", player, $"{s.Players[player].Name} moved the robber.");

            // Opponents with a building on the hex and cards in hand: the mover picks one and steals a card.
            if (Rules.StealVictims(s, player).Any())
            {
                s.Phase = Phase.StealCard;
                Emit(events, "robber", player, $"{s.Players[player].Name} chooses someone to steal from.");
                return null;
            }
            s.Phase = Phase.Main;
            return null;
        }

        string Steal(int player, int victimSeat, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.StealCard) return "There's nothing to steal now.";
            if (!Rules.StealVictims(s, player).Contains(victimSeat)) return "Pick a player with a building on the robber's hex.";
            var victim = s.Players[victimSeat];
            int pick = rng.Next(victim.CardCount);   // face down: the card taken is random
            for (int r = 0; r < RulesetConfig.ResourceCount; r++)
            {
                if (pick < victim.Cards[r])
                {
                    victim.Cards[r]--;
                    s.Players[player].Cards[r]++;
                    break;
                }
                pick -= victim.Cards[r];
            }
            Emit(events, "steal", player, $"{s.Players[player].Name} took a card from {victim.Name}.");
            s.Phase = Phase.Main;
            return null;
        }

        string BankTrade(int player, int give, int get, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.Main) return "You can trade after rolling.";
            if (give < 0 || give >= RulesetConfig.ResourceCount || get < 0 || get >= RulesetConfig.ResourceCount || give == get) return "Pick two different resources.";
            var p = s.Players[player];
            int rate = Rules.TradeRate(s, player, give);
            if (p.Cards[give] < rate) return $"You need {rate} {ResourceNames[give]}.";
            p.Cards[give] -= rate;
            p.Cards[get]++;
            Emit(events, "trade", player, $"{p.Name} traded {rate} {ResourceNames[give]} for 1 {ResourceNames[get]}.");
            return null;
        }

        string EndTurn(int player, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.Main) return s.Phase == Phase.Roll ? "Roll first." : "Finish your move first.";
            s.Current = (s.Current + 1) % s.Players.Count;
            s.Turn++;
            s.Phase = Phase.Roll;
            Emit(events, "turn", s.Current, $"{s.Players[s.Current].Name}'s turn.");
            return null;
        }

        void CheckWin(int player, List<GameEvent> events)
        {
            var s = State;
            if (s.Players[player].VictoryPoints < s.Rules.VictoryPoints) return;
            s.Winner = player;
            s.Phase = Phase.GameOver;
            Emit(events, "win", player, $"{s.Players[player].Name} wins with {s.Players[player].VictoryPoints} points!");
        }

        static void Pay(PlayerState p, int[] cost)
        {
            for (int r = 0; r < cost.Length; r++) p.Cards[r] -= cost[r];
        }

        void Emit(List<GameEvent> events, string kind, int player, string text)
        {
            events?.Add(new GameEvent { Kind = kind, Player = player, Text = text });
            State.Log.Add(text);
            if (State.Log.Count > LogLength) State.Log.RemoveAt(0);
        }
    }
}
