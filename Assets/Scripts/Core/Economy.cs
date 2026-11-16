using System;
using System.Collections.Generic;
using System.Linq;

namespace FriendslopHexGame.Core
{
    public sealed partial class Engine
    {
        static void InitializeEconomy(GameState s, Random random)
        {
            bool extended = s.Board.HexCount > 19;
            s.Bank = Enumerable.Repeat(extended ? s.Rules.ExtendedBankSupply : s.Rules.StandardBankSupply, RulesetConfig.ResourceCount).ToArray();
            void Add(DevelopmentKind kind, int count) { for (int i = 0; i < count; i++) s.DevelopmentDeck.Add(kind); }
            Add(DevelopmentKind.Knight, extended ? 20 : 14);
            Add(DevelopmentKind.VictoryPoint, 5);
            Add(DevelopmentKind.RoadBuilding, extended ? 3 : 2);
            Add(DevelopmentKind.YearOfPlenty, extended ? 3 : 2);
            Add(DevelopmentKind.Monopoly, extended ? 3 : 2);
            s.DevelopmentDeck.Shuffle(random);
            s.DevelopmentCardsRemaining = s.DevelopmentDeck.Count;
        }

        string BuyDevelopment(int player, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.Main) return "Buy development cards during the action phase.";
            if (s.DevelopmentDeck.Count == 0) return "The development deck is empty.";
            var p = s.Players[player];
            var error = Rules.Afford(p, s.Rules.DevelopmentCost);
            if (error != null) return error;
            Pay(p, s.Rules.DevelopmentCost);
            p.Development.Add(new DevelopmentCard { Kind = s.DevelopmentDeck[0], BoughtWindow = s.Turn });
            s.DevelopmentDeck.RemoveAt(0);
            s.DevelopmentCardsRemaining = s.DevelopmentDeck.Count;
            Emit(events, "development", player, $"{p.Name} bought a development card.");
            CheckWin(player, events);
            return null;
        }

        string PlayDevelopment(int player, GameAction a, List<GameEvent> events)
        {
            var s = State;
            var p = s.Players[player];
            if (s.IsSpecialBuild || (s.Phase != Phase.Roll && s.Phase != Phase.Main)) return "You cannot play a development card now.";
            if (a.Target < 0 || a.Target >= p.Development.Count) return "Choose a development card.";
            var card = p.Development[a.Target];
            if (card.Kind == DevelopmentKind.VictoryPoint)
            {
                // Revealing a point is not a card effect: no one-per-turn limit and no wait after buying.
                p.Development.RemoveAt(a.Target);
                p.VictoryCardsPlayed++;
                Emit(events, "development", player, $"{p.Name} played a victory point.");
                CheckWin(player, events);
                return null;
            }
            if (s.DevelopmentPlayed) return "Only one development card per action window.";
            if (card.BoughtWindow >= s.Turn) return "That card was bought in this action window.";
            if (card.Kind == DevelopmentKind.Monopoly && (a.Get < 0 || a.Get >= RulesetConfig.ResourceCount)) return "Choose a resource.";
            if (card.Kind == DevelopmentKind.YearOfPlenty)
            {
                if (a.Cards == null || a.Cards.Length != RulesetConfig.ResourceCount || a.Cards.Any(n => n < 0 || n > 2)) return "Choose resources from the bank.";
                int take = Math.Min(2, s.Bank.Sum());
                if (a.Cards.Sum() != take || Enumerable.Range(0, RulesetConfig.ResourceCount).Any(r => a.Cards[r] > s.Bank[r])) return $"Choose {take} available resources.";
            }
            if (card.Kind == DevelopmentKind.RoadBuilding)
            {
                var old = s.Phase;
                s.Phase = Phase.FreeRoads;
                bool legal = Rules.LegalRoads(s, player).Any();
                s.Phase = old;
                if (!legal) return "There are no legal roads to place.";
            }
            p.Development.RemoveAt(a.Target);
            s.DevelopmentPlayed = true;
            s.DevelopmentReturn = s.Phase;
            s.Trade = null;
            Emit(events, "development", player, $"{p.Name} played {card.Kind}.");
            switch (card.Kind)
            {
                case DevelopmentKind.Knight:
                    p.KnightsPlayed++;
                    int holder = s.Players.FindIndex(x => x.LargestArmy);
                    if (p.KnightsPlayed >= 3 && (holder < 0 || p.KnightsPlayed > s.Players[holder].KnightsPlayed))
                    {
                        if (holder >= 0) s.Players[holder].LargestArmy = false;
                        p.LargestArmy = true;
                    }
                    s.RobberReturn = s.Phase;
                    s.Phase = Phase.MoveRobber;
                    break;
                case DevelopmentKind.RoadBuilding:
                    s.FreeRoadsRemaining = 2;
                    s.Phase = Phase.FreeRoads;
                    break;
                case DevelopmentKind.YearOfPlenty:
                    for (int r = 0; r < RulesetConfig.ResourceCount; r++) { s.Bank[r] -= a.Cards[r]; p.Cards[r] += a.Cards[r]; }
                    break;
                case DevelopmentKind.Monopoly:
                    foreach (var other in s.Players.Where(x => x != p)) { p.Cards[a.Get] += other.Cards[a.Get]; other.Cards[a.Get] = 0; }
                    break;
            }
            CheckWin(player, events);
            return null;
        }

        string OfferTrade(int player, GameAction a, List<GameEvent> events)
        {
            var s = State;
            if (s.Phase != Phase.Main || s.ExtraWindow > 0) return "Only the primary player may offer domestic trades.";
            if (a.Target < 0 || a.Target >= s.Players.Count || a.Target == player) return "Choose another player.";
            if (!ValidBundle(a.Cards) || !ValidBundle(a.Receive)) return "Both players must give at least one card.";
            if (Enumerable.Range(0, RulesetConfig.ResourceCount).Any(r => a.Cards[r] > 0 && a.Receive[r] > 0)) return "A resource cannot be on both sides of a trade.";
            if (!Has(s.Players[player], a.Cards)) return "You do not hold the offered cards.";
            s.Trade = new TradeOffer { Id = ++s.NextTradeId, From = player, To = a.Target, Give = (int[])a.Cards.Clone(), Receive = (int[])a.Receive.Clone() };
            Emit(events, "offer", player, $"{s.Players[player].Name} offered a trade to {s.Players[a.Target].Name}.");
            return null;
        }

        static bool ValidBundle(int[] cards) => cards != null && cards.Length == RulesetConfig.ResourceCount && cards.All(n => n >= 0 && n <= 1000) && cards.Any(n => n > 0);
        static bool Has(PlayerState p, int[] cards) => Enumerable.Range(0, RulesetConfig.ResourceCount).All(r => p.Cards[r] >= cards[r]);

        string RespondTrade(int player, GameAction a, List<GameEvent> events)
        {
            var s = State;
            var t = s.Trade;
            if (t == null || t.Id != a.OfferId || t.To != player || t.From != s.Current || s.Phase != Phase.Main || s.ExtraWindow > 0) return "That offer is no longer available.";
            if (a.Type == ActionType.RejectTrade) { s.Trade = null; return null; }
            if (!Has(s.Players[t.From], t.Give) || !Has(s.Players[t.To], t.Receive)) return "A player no longer holds the offered resources.";
            for (int r = 0; r < RulesetConfig.ResourceCount; r++)
            {
                s.Players[t.From].Cards[r] += t.Receive[r] - t.Give[r];
                s.Players[t.To].Cards[r] += t.Give[r] - t.Receive[r];
            }
            s.Trade = null;
            Emit(events, "trade", player, $"{s.Players[t.From].Name} traded with {s.Players[t.To].Name}.");
            return null;
        }

        void AdvanceWindow(List<GameEvent> events)
        {
            var s = State;
            int n = s.Players.Count;
            s.Trade = null;
            s.DevelopmentPlayed = false;
            s.Turn++;
            if (n > 4 && s.Rules.ExtendedTurns == ExtendedTurnMode.PairedPlayers && s.ExtraWindow == 0)
            {
                s.ExtraWindow = 1;
                s.Current = (s.PrimaryPlayer + 3) % n;
                s.Phase = Phase.Main;
            }
            else if (n > 4 && s.Rules.ExtendedTurns == ExtendedTurnMode.SpecialBuilding && s.ExtraWindow < n - 1)
            {
                s.ExtraWindow++;
                s.Current = (s.PrimaryPlayer + s.ExtraWindow) % n;
                s.Phase = Phase.Main;
            }
            else
            {
                s.PrimaryPlayer = (s.PrimaryPlayer + 1) % n;
                s.Current = s.PrimaryPlayer;
                s.ExtraWindow = 0;
                s.Phase = Phase.Roll;
            }
            Emit(events, "turn", s.Current, $"{s.Players[s.Current].Name}: {(s.IsSpecialBuild ? "special building" : s.ExtraWindow > 0 ? "paired action phase" : "roll phase")}.");
            CheckWin(s.Current, events);
        }
    }
}
