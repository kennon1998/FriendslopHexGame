using System.Collections.Generic;
using System.Linq;

namespace FriendslopHexGame.Core
{
    /// <summary>
    /// Read-only legality checks shared by the engine (host validation) and the view (highlighting legal spots).
    /// Each check returns null when the move is legal, otherwise the reason it is not.
    /// </summary>
    public static class Rules
    {
        public static string CheckSettlement(GameState s, int player, int vertex)
        {
            var topo = s.Topo();
            if (vertex < 0 || vertex >= topo.Vertices.Count) return "That isn't a building spot.";
            if (s.VertexOwner[vertex] >= 0) return "That spot is taken.";
            foreach (int n in topo.Vertices[vertex].Neighbors)
                if (s.VertexOwner[n] >= 0) return "Too close to another building.";
            if (s.IsSetup) return null;
            var p = s.Players[player];
            if (p.Settlements >= s.Rules.MaxSettlements) return "You have no settlements left.";
            if (!topo.Vertices[vertex].Edges.Any(e => s.EdgeOwner[e] == player)) return "A settlement must touch one of your roads.";
            return Afford(p, s.Rules.SettlementCost);
        }

        public static string CheckRoad(GameState s, int player, int edge)
        {
            var topo = s.Topo();
            if (edge < 0 || edge >= topo.Edges.Count) return "That isn't a road spot.";
            if (s.EdgeOwner[edge] >= 0) return "That road is taken.";
            var e = topo.Edges[edge];
            if (s.Phase == Phase.SetupRoad)
                return e.A == s.SetupVertex || e.B == s.SetupVertex ? null : "Your road must touch the settlement you just placed.";
            var p = s.Players[player];
            if (p.Roads >= s.Rules.MaxRoads) return "You have no roads left.";
            if (!ConnectsAt(s, player, e.A, edge) && !ConnectsAt(s, player, e.B, edge)) return "A road must connect to your roads or buildings.";
            return s.Phase == Phase.FreeRoads ? null : Afford(p, s.Rules.RoadCost);
        }

        /// <summary>A road joins the network at a corner you own, or at an empty corner where one of your roads ends.</summary>
        static bool ConnectsAt(GameState s, int player, int vertex, int except)
        {
            if (s.VertexOwner[vertex] == player) return true;
            if (s.VertexOwner[vertex] >= 0) return false; // an opponent's building blocks the way
            return s.Topo().Vertices[vertex].Edges.Any(e => e != except && s.EdgeOwner[e] == player);
        }

        public static string CheckCity(GameState s, int player, int vertex)
        {
            if (vertex < 0 || vertex >= s.VertexOwner.Length) return "That isn't a building spot.";
            if (s.VertexOwner[vertex] != player || s.VertexLevel[vertex] != 1) return "Cities upgrade one of your settlements.";
            var p = s.Players[player];
            if (p.Cities >= s.Rules.MaxCities) return "You have no cities left.";
            return Afford(p, s.Rules.CityCost);
        }

        public static string CheckRobber(GameState s, int hex)
        {
            if (hex < 0 || hex >= s.HexTerrain.Length) return "Pick a land hex.";
            return hex == s.Robber ? "The robber must move to a different hex." : null;
        }

        /// <summary>Longest continuous chain of this player's roads; an opponent's building on a corner breaks it.</summary>
        public static int LongestRoadLength(GameState s, int player)
        {
            var topo = s.Topo();
            var mine = Enumerable.Range(0, topo.Edges.Count).Where(e => s.EdgeOwner[e] == player).ToList();
            if (mine.Count == 0) return 0;
            var used = new HashSet<int>();
            int Walk(int vertex)
            {
                int best = 0;
                foreach (int e in topo.Vertices[vertex].Edges)
                {
                    if (s.EdgeOwner[e] != player || used.Contains(e)) continue;
                    var edge = topo.Edges[e];
                    int other = edge.A == vertex ? edge.B : edge.A;
                    used.Add(e);
                    bool blocked = s.VertexOwner[other] >= 0 && s.VertexOwner[other] != player;
                    best = System.Math.Max(best, 1 + (blocked ? 0 : Walk(other)));
                    used.Remove(e);
                }
                return best;
            }
            int longest = 0;
            foreach (int e in mine)
            {
                longest = System.Math.Max(longest, Walk(topo.Edges[e].A));
                longest = System.Math.Max(longest, Walk(topo.Edges[e].B));
            }
            return longest;
        }

        /// <summary>Opponents with a settlement or city on the robber's hex who hold at least one card.</summary>
        public static System.Collections.Generic.List<int> StealVictims(GameState s, int player) =>
            s.Topo().Hexes[s.Robber].Vertices.Select(v => s.VertexOwner[v])
                .Where(o => o >= 0 && o != player && s.Players[o].CardCount > 0).Distinct().OrderBy(o => o).ToList();

        public static string Afford(PlayerState p, int[] cost)
        {
            for (int r = 0; r < cost.Length; r++)
                if (p.Cards[r] < cost[r]) return "You can't afford that.";
            return null;
        }

        /// <summary>How many of <paramref name="resource"/> this player gives the bank for one card.</summary>
        public static int TradeRate(GameState s, int player, int resource)
        {
            int rate = s.Rules.BankRate;
            var topo = s.Topo();
            foreach (var h in s.Harbors)
            {
                var e = topo.Edges[h.Edge];
                if (s.VertexOwner[e.A] != player && s.VertexOwner[e.B] != player) continue;
                int r = h.Resource < 0 ? s.Rules.GenericHarborRate : h.Resource == resource ? s.Rules.ResourceHarborRate : rate;
                if (r < rate) rate = r;
            }
            return rate;
        }

        public static IEnumerable<int> LegalSettlements(GameState s, int player) =>
            Enumerable.Range(0, s.VertexOwner.Length).Where(v => CheckSettlement(s, player, v) == null);

        public static IEnumerable<int> LegalRoads(GameState s, int player) =>
            Enumerable.Range(0, s.EdgeOwner.Length).Where(e => CheckRoad(s, player, e) == null);

        public static IEnumerable<int> LegalCities(GameState s, int player) =>
            Enumerable.Range(0, s.VertexOwner.Length).Where(v => CheckCity(s, player, v) == null);

        /// <summary>The seat that places during setup step <paramref name="step"/>: 0..N−1, then back N−1..0.</summary>
        public static int SetupSeat(int step, int players) => step < players ? step : 2 * players - 1 - step;
    }
}
