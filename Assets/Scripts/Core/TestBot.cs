using System;
using System.Linq;

namespace FriendslopHexGame.Core
{
    /// <summary>Simple practice opponent. Chooses actions; the normal engine remains the sole authority.</summary>
    public static class TestBot
    {
        public static GameAction Choose(GameState s)
        {
            int player = s.Current;
            switch (s.Phase)
            {
                case Phase.SetupSettlement:
                    return Build(s, Rules.LegalSettlements(s, player), ActionType.PlaceSettlement);
                case Phase.SetupRoad:
                    return Build(s, Rules.LegalRoads(s, player), ActionType.PlaceRoad);
                case Phase.Roll: return GameAction.Of(ActionType.Roll);
                case Phase.MoveRobber:
                    int hex = Enumerable.Range(0, s.HexTerrain.Length).Where(h => Rules.CheckRobber(s, h) == null)
                        .OrderByDescending(h => s.Topo().Hexes[h].Vertices.Sum(v =>
                            s.VertexOwner[v] < 0 ? 0 : s.VertexOwner[v] == player ? -3 * s.VertexLevel[v] : s.VertexLevel[v]))
                        .First();
                    return GameAction.Of(ActionType.MoveRobber, hex);
                case Phase.Discard: return Discard(s, player);
                case Phase.StealCard:
                    var victims = Rules.StealVictims(s, player);
                    return victims.Count == 0 ? null : GameAction.Of(ActionType.Steal, victims.OrderByDescending(v => s.Players[v].VictoryPoints).First());
                case Phase.Main:
                    var action = Build(s, Rules.LegalCities(s, player), ActionType.PlaceCity)
                        ?? Build(s, Rules.LegalSettlements(s, player), ActionType.PlaceSettlement)
                        ?? TradeToward(s, s.Rules.CityCost, s.Players[player].Settlements > 0 && s.Players[player].Cities < s.Rules.MaxCities)
                        ?? TradeToward(s, s.Rules.SettlementCost, s.Players[player].Settlements < s.Rules.MaxSettlements)
                        ?? Build(s, Rules.LegalRoads(s, player), ActionType.PlaceRoad);
                    return action ?? GameAction.Of(ActionType.EndTurn);
                default: return null;
            }
        }

        /// <summary>Discards what this seat owes, always from its largest pile.</summary>
        public static GameAction Discard(GameState s, int seat)
        {
            if (s.Phase != Phase.Discard || seat >= s.DiscardOwed.Length || s.DiscardOwed[seat] == 0) return null;
            var have = (int[])s.Players[seat].Cards.Clone();
            var give = new int[have.Length];
            for (int n = 0; n < s.DiscardOwed[seat]; n++)
            {
                int r = Array.IndexOf(have, have.Max());
                have[r]--; give[r]++;
            }
            return new GameAction { Type = ActionType.Discard, Cards = give };
        }

        static GameAction Build(GameState s, System.Collections.Generic.IEnumerable<int> targets, ActionType type)
        {
            int target = targets.OrderByDescending(id => type == ActionType.PlaceRoad
                ? Math.Max(VertexScore(s, s.Topo().Edges[id].A), VertexScore(s, s.Topo().Edges[id].B))
                : VertexScore(s, id)).DefaultIfEmpty(-1).First();
            return target < 0 ? null : GameAction.Of(type, target);
        }

        static int VertexScore(GameState s, int vertex) => s.Topo().Vertices[vertex].Hexes.Sum(h =>
            s.HexToken[h] == 0 ? 0 : 6 - Math.Abs(7 - s.HexToken[h]));

        static GameAction TradeToward(GameState s, int[] cost, bool needed)
        {
            if (!needed) return null;
            var cards = s.Players[s.Current].Cards;
            for (int get = 0; get < cost.Length; get++)
            {
                if (cards[get] >= cost[get]) continue;
                for (int give = 0; give < cost.Length; give++)
                    if (give != get && cards[give] - cost[give] >= Rules.TradeRate(s, s.Current, give))
                        return new GameAction { Type = ActionType.BankTrade, Give = give, Get = get };
            }
            return null;
        }
    }
}
