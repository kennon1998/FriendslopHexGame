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
                case Phase.Roll: return Development(s) ?? GameAction.Of(ActionType.Roll);
                case Phase.FreeRoads: return Build(s, Rules.LegalRoads(s, player), ActionType.PlaceRoad);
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
                    return action ?? Development(s) ?? (s.DevelopmentDeck.Count > 0 && Rules.Afford(s.Players[player], s.Rules.DevelopmentCost) == null
                        ? GameAction.Of(ActionType.BuyDevelopment) : GameAction.Of(ActionType.EndTurn));
                default: return null;
            }
        }

        static GameAction Development(GameState s)
        {
            if (s.IsSpecialBuild) return null;
            var p = s.Players[s.Current];
            int point = p.Development.FindIndex(c => c.Kind == DevelopmentKind.VictoryPoint);
            if (point >= 0) return GameAction.Of(ActionType.PlayDevelopment, point);   // points only count once played
            if (s.DevelopmentPlayed) return null;
            for (int i = 0; i < p.Development.Count; i++)
            {
                var card = p.Development[i];
                if (card.BoughtWindow >= s.Turn || card.Kind == DevelopmentKind.VictoryPoint) continue;
                var a = GameAction.Of(ActionType.PlayDevelopment, i);
                if (card.Kind == DevelopmentKind.RoadBuilding)
                {
                    var old = s.Phase; s.Phase = Phase.FreeRoads;
                    bool legal = Rules.LegalRoads(s, s.Current).Any(); s.Phase = old;
                    if (!legal) continue;
                }
                if (card.Kind == DevelopmentKind.Monopoly)
                    a.Get = Enumerable.Range(0, RulesetConfig.ResourceCount).OrderByDescending(r => s.Players.Where(x => x != p).Sum(x => x.Cards[r])).First();
                if (card.Kind == DevelopmentKind.YearOfPlenty)
                {
                    a.Cards = new int[RulesetConfig.ResourceCount];
                    for (int n = 0; n < Math.Min(2, s.Bank.Sum()); n++)
                    {
                        int r = Enumerable.Range(0, RulesetConfig.ResourceCount).Where(k => s.Bank[k] > a.Cards[k]).OrderBy(k => p.Cards[k] + a.Cards[k]).First();
                        a.Cards[r]++;
                    }
                }
                return a;
            }
            return null;
        }

        public static GameAction RespondToTrade(GameState s)
        {
            var t = s.Trade;
            if (t == null) return null;
            bool affordable = Enumerable.Range(0, RulesetConfig.ResourceCount).All(r => s.Players[t.To].Cards[r] >= t.Receive[r] && s.Players[t.From].Cards[r] >= t.Give[r]);
            return new GameAction { Type = affordable && t.Give.Sum() >= t.Receive.Sum() ? ActionType.AcceptTrade : ActionType.RejectTrade, OfferId = t.Id };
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
            if (!needed || s.IsSpecialBuild) return null;
            var cards = s.Players[s.Current].Cards;
            for (int get = 0; get < cost.Length; get++)
            {
                if (cards[get] >= cost[get] || s.Bank[get] == 0) continue;
                for (int give = 0; give < cost.Length; give++)
                    if (give != get && cards[give] - cost[give] >= Rules.TradeRate(s, s.Current, give))
                        return new GameAction { Type = ActionType.BankTrade, Give = give, Get = get };
            }
            return null;
        }
    }
}
