using System;
using System.Linq;
using FriendslopHexGame.Core;
using Newtonsoft.Json;
using NUnit.Framework;

namespace FriendslopHexGame.Tests
{
    public class EconomyTests
    {
        static GameState Game(int count = 3)
        {
            var s = Engine.NewGame(new RulesetConfig(), Enumerable.Range(0, count).Select(i => ("P" + i, i)).ToList(), 7);
            s.Phase = Phase.Main; s.Turn = 1;
            return s;
        }
        static void Grant(GameState s, int seat, int resource, int count)
        { s.Bank[resource] -= count; s.Players[seat].Cards[resource] += count; }
        static void Card(GameState s, int seat, DevelopmentKind kind, int bought = 0)
        { s.Players[seat].Development.Add(new DevelopmentCard { Kind = kind, BoughtWindow = bought }); }
        static void Conservation(GameState s)
        {
            int supply = s.Board.HexCount > 19 ? 24 : 19;
            for (int r = 0; r < 5; r++)
            {
                Assert.GreaterOrEqual(s.Bank[r], 0);
                Assert.AreEqual(supply, s.Bank[r] + s.Players.Sum(p => p.Cards[r]));
            }
        }

        [TestCase(3, 19, 25, 14)]
        [TestCase(6, 24, 34, 20)]
        public void DeckAndBankMatchBoard(int count, int supply, int deck, int knights)
        {
            var s = Game(count);
            Assert.IsTrue(s.Bank.All(n => n == supply));
            Assert.AreEqual(deck, s.DevelopmentDeck.Count);
            Assert.AreEqual(knights, s.DevelopmentDeck.Count(c => c == DevelopmentKind.Knight));
        }

        [Test]
        public void PurchasePaysBankAndCannotPlayImmediatelyOrTwice()
        {
            var s = Game(); var e = new Engine(s, 1);
            s.DevelopmentDeck[0] = DevelopmentKind.Monopoly;
            foreach (int r in new[] { 2, 3, 4 }) Grant(s, 0, r, 1);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.BuyDevelopment), null));
            Assert.AreEqual(0, s.Players[0].CardCount); Conservation(s);
            var play = new GameAction { Type = ActionType.PlayDevelopment, Target = 0, Get = 0 };
            Assert.IsNotNull(e.Apply(0, play, null));
            s.Turn++;
            Assert.IsNull(e.Apply(0, play, null));
            Card(s, 0, DevelopmentKind.Monopoly);
            Assert.IsNotNull(e.Apply(0, play, null));
        }

        [Test]
        public void KnightBeforeRollReturnsToRollAndClaimsArmyWithoutDiscards()
        {
            var s = Game(); s.Phase = Phase.Roll;
            s.Players[0].KnightsPlayed = 2; Card(s, 0, DevelopmentKind.Knight);
            Grant(s, 0, 0, 8);
            var e = new Engine(s, 3);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.PlayDevelopment, 0), null));
            Assert.AreEqual(Phase.MoveRobber, s.Phase);
            Assert.IsTrue(s.Players[0].LargestArmy); Assert.AreEqual(2, s.Players[0].VictoryPoints);
            Assert.AreEqual(8, s.Players[0].CardCount); Assert.AreEqual(0, s.RollCount);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.MoveRobber, (s.Robber + 1) % s.HexTerrain.Length), null));
            Assert.AreEqual(Phase.Roll, s.Phase); Conservation(s);
        }

        [Test]
        public void LargestArmyRequiresStrictlyMoreKnights()
        {
            var s = Game(); s.Players[1].LargestArmy = true; s.Players[1].KnightsPlayed = 3;
            s.Players[0].KnightsPlayed = 2; Card(s, 0, DevelopmentKind.Knight);
            var e = new Engine(s, 1);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.PlayDevelopment, 0), null));
            Assert.IsTrue(s.Players[1].LargestArmy);
            s.Phase = Phase.Main; s.DevelopmentPlayed = false; Card(s, 0, DevelopmentKind.Knight);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.PlayDevelopment, 0), null));
            Assert.IsTrue(s.Players[0].LargestArmy); Assert.IsFalse(s.Players[1].LargestArmy);
        }

        [Test]
        public void RoadBuildingPlacesOnlyRemainingRoadForFree()
        {
            var s = Game(); s.VertexOwner[0] = 0; s.VertexLevel[0] = 1;
            s.Players[0].Roads = 14; Card(s, 0, DevelopmentKind.RoadBuilding);
            var e = new Engine(s, 1);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.PlayDevelopment, 0), null));
            Assert.AreEqual(Phase.FreeRoads, s.Phase);
            Assert.IsNotNull(e.Apply(0, GameAction.Of(ActionType.EndTurn), null));
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.PlaceRoad, Rules.LegalRoads(s, 0).First()), null));
            Assert.AreEqual(Phase.Main, s.Phase); Assert.AreEqual(15, s.Players[0].Roads);
            Conservation(s);
        }

        [Test]
        public void PlentyValidatesBeforeConsumingCardAndMonopolyTransfers()
        {
            var s = Game(); var e = new Engine(s, 1);
            Card(s, 0, DevelopmentKind.YearOfPlenty); Grant(s, 1, 0, 19);
            var a = new GameAction { Type = ActionType.PlayDevelopment, Target = 0, Cards = new[] { 2, 0, 0, 0, 0 } };
            Assert.IsNotNull(e.Apply(0, a, null)); Assert.IsFalse(s.DevelopmentPlayed);
            a.Cards = new[] { 0, 1, 1, 0, 0 };
            Assert.IsNull(e.Apply(0, a, null)); Conservation(s);
            s.Turn++; s.DevelopmentPlayed = false; Card(s, 0, DevelopmentKind.Monopoly);
            Assert.IsNull(e.Apply(0, new GameAction { Type = ActionType.PlayDevelopment, Target = 0, Get = 0 }, null));
            Assert.AreEqual(19, s.Players[0].Cards[0]); Assert.AreEqual(0, s.Players[1].Cards[0]); Conservation(s);
        }

        [Test]
        public void VictoryPointCountsOnlyWhenPlayedAndNotDuringSpecialBuilding()
        {
            foreach (bool special in new[] { false, true })
            {
                var s = Game(special ? 5 : 3); s.Rules.ExtendedTurns = ExtendedTurnMode.SpecialBuilding;
                if (special) { s.ExtraWindow = 1; s.Current = 1; }
                int seat = s.Current; s.Players[seat].Settlements = 9;
                s.DevelopmentDeck[0] = DevelopmentKind.VictoryPoint;
                foreach (int r in new[] { 2, 3, 4 }) Grant(s, seat, r, 1);
                var e = new Engine(s, 1);
                Assert.IsNull(e.Apply(seat, GameAction.Of(ActionType.BuyDevelopment), null));
                Assert.AreEqual(Phase.Main, s.Phase); Assert.AreEqual(9, s.Players[seat].VictoryPoints);
                var play = e.Apply(seat, GameAction.Of(ActionType.PlayDevelopment, 0), null);
                if (special) { Assert.IsNotNull(play); continue; }
                Assert.IsNull(play); Assert.AreEqual(Phase.GameOver, s.Phase);
                Assert.AreEqual(10, s.Players[seat].PublicVictoryPoints); Assert.AreEqual(0, s.Players[seat].Development.Count);
            }
        }

        [Test]
        public void DomesticTradeRequiresTargetAcceptanceAndCannotReplay()
        {
            var s = Game(); var e = new Engine(s, 1); Grant(s, 0, 0, 2); Grant(s, 1, 1, 1);
            var a = new GameAction { Type = ActionType.OfferTrade, Target = 1, Cards = new[] { 2, 0, 0, 0, 0 }, Receive = new[] { 0, 1, 0, 0, 0 } };
            Assert.IsNull(e.Apply(0, a, null)); int id = s.Trade.Id;
            Assert.AreEqual(2, s.Players[0].Cards[0]);
            var accept = new GameAction { Type = ActionType.AcceptTrade, OfferId = id };
            Assert.IsNotNull(e.Apply(2, accept, null));
            Assert.IsNull(e.Apply(1, accept, null));
            Assert.AreEqual(2, s.Players[1].Cards[0]); Assert.AreEqual(1, s.Players[0].Cards[1]);
            Assert.IsNotNull(e.Apply(1, accept, null)); Conservation(s);
        }

        [Test]
        public void InvalidTradeAndUnavailableBankResourceDoNotMutateHands()
        {
            var s = Game(); var e = new Engine(s, 1); Grant(s, 0, 0, 4); Grant(s, 1, 1, 19);
            Assert.IsNotNull(e.Apply(0, new GameAction { Type = ActionType.BankTrade, Give = 0, Get = 1 }, null));
            Assert.AreEqual(4, s.Players[0].Cards[0]);
            var offer = new GameAction { Type = ActionType.OfferTrade, Target = 1, Cards = new[] { 1, 0, 0, 0, 0 }, Receive = new[] { 1, 0, 0, 0, 0 } };
            Assert.IsNotNull(e.Apply(0, offer, null)); Assert.IsNull(s.Trade); Conservation(s);
        }

        [TestCase(5)]
        [TestCase(6)]
        public void PairedWindowsUseThirdSeatAndThenNextRoller(int count)
        {
            var s = Game(count); var e = new Engine(s, 1);
            for (int primary = 0; primary < count; primary++)
            {
                s.Phase = Phase.Main;
                Assert.AreEqual(primary, s.Current);
                Assert.IsNull(e.Apply(primary, GameAction.Of(ActionType.EndTurn), null));
                Assert.AreEqual((primary + 3) % count, s.Current); Assert.AreEqual(Phase.Main, s.Phase);
                Assert.IsNotNull(e.Apply(s.Current, new GameAction { Type = ActionType.OfferTrade, Target = primary, Cards = new[] { 1, 0, 0, 0, 0 }, Receive = new[] { 0, 1, 0, 0, 0 } }, null));
                Assert.IsNull(e.Apply(s.Current, GameAction.Of(ActionType.EndTurn), null));
                Assert.AreEqual((primary + 1) % count, s.Current); Assert.AreEqual(Phase.Roll, s.Phase);
            }
        }

        [Test]
        public void SpecialBuildingVisitsEveryoneElseAndBlocksTradeAndCardPlay()
        {
            var s = Game(6); s.Rules.ExtendedTurns = ExtendedTurnMode.SpecialBuilding; var e = new Engine(s, 1);
            for (int seat = 0; seat < 6; seat++)
            {
                Assert.AreEqual(seat, s.Current);
                if (seat > 0)
                {
                    Assert.IsTrue(s.IsSpecialBuild); Card(s, seat, DevelopmentKind.Knight);
                    Assert.IsNotNull(e.Apply(seat, GameAction.Of(ActionType.PlayDevelopment, 0), null));
                    Assert.IsNotNull(e.Apply(seat, new GameAction { Type = ActionType.BankTrade, Give = 0, Get = 1 }, null));
                }
                Assert.IsNull(e.Apply(seat, GameAction.Of(ActionType.EndTurn), null));
            }
            Assert.AreEqual(1, s.Current); Assert.AreEqual(Phase.Roll, s.Phase);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ProductionShortageIsPerResourceAndPerRecipient(bool multiple)
        {
            var s = Game(); s.Phase = Phase.Roll; var random = new Random(123);
            int roll = random.Next(1, 7) + random.Next(1, 7); Assert.AreNotEqual(7, roll);
            for (int h = 0; h < s.HexToken.Length; h++) { s.HexToken[h] = roll; s.HexTerrain[h] = (int)Terrain.Forest; }
            Grant(s, 2, 0, 18);
            s.VertexOwner[0] = 0; s.VertexLevel[0] = 2;
            if (multiple) { s.VertexOwner[1] = 1; s.VertexLevel[1] = 1; }
            Assert.IsNull(new Engine(s, 123).Apply(0, GameAction.Of(ActionType.Roll), null));
            Assert.AreEqual(multiple ? 0 : 1, s.Players[0].Cards[0]);
            Assert.AreEqual(0, s.Players[1].Cards[0]); Conservation(s);
        }

        [Test]
        public void PairedCardPurchaseAgesByActionWindowAndCanPlayInPrimaryTurn()
        {
            var s = Game(6); var e = new Engine(s, 1);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.EndTurn), null));
            Assert.AreEqual(3, s.Current);
            s.DevelopmentDeck[0] = DevelopmentKind.Monopoly;
            foreach (int r in new[] { 2, 3, 4 }) Grant(s, 3, r, 1);
            Assert.IsNull(e.Apply(3, GameAction.Of(ActionType.BuyDevelopment), null));
            Assert.IsNotNull(e.Apply(3, new GameAction { Type = ActionType.PlayDevelopment, Target = 0, Get = 0 }, null));
            while (!(s.PrimaryPlayer == 3 && s.ExtraWindow == 0))
            {
                s.Phase = Phase.Main;
                Assert.IsNull(e.Apply(s.Current, GameAction.Of(ActionType.EndTurn), null));
            }
            Assert.AreEqual(Phase.Roll, s.Phase);
            Assert.IsNull(e.Apply(3, new GameAction { Type = ActionType.PlayDevelopment, Target = 0, Get = 0 }, null));
            Assert.AreEqual(Phase.Roll, s.Phase); Conservation(s);
        }

        [Test]
        public void StaleOfferRechecksResourcesAndExpiresAtEndOfWindow()
        {
            var s = Game(); var e = new Engine(s, 1); Grant(s, 0, 0, 4); Grant(s, 1, 1, 1);
            Assert.IsNull(e.Apply(0, new GameAction { Type = ActionType.OfferTrade, Target = 1, Cards = new[] { 4, 0, 0, 0, 0 }, Receive = new[] { 0, 1, 0, 0, 0 } }, null));
            int id = s.Trade.Id;
            Assert.IsNull(e.Apply(0, new GameAction { Type = ActionType.BankTrade, Give = 0, Get = 2 }, null));
            Assert.IsNotNull(e.Apply(1, new GameAction { Type = ActionType.AcceptTrade, OfferId = id }, null));
            Assert.AreEqual(1, s.Players[1].Cards[1]);
            Assert.IsNull(e.Apply(0, GameAction.Of(ActionType.EndTurn), null));
            Assert.IsNull(s.Trade); Conservation(s);
        }

        [Test]
        public void RecipientStateHidesOtherHandsAndDeckWithoutChangingHost()
        {
            var s = Game(); Grant(s, 0, 0, 2); Grant(s, 1, 1, 3);
            Card(s, 0, DevelopmentKind.Monopoly); Card(s, 1, DevelopmentKind.VictoryPoint);
            var view = JsonConvert.DeserializeObject<GameState>(JsonConvert.SerializeObject(s.ForSeat(0)));
            Assert.AreEqual(0, view.DevelopmentDeck.Count); Assert.AreEqual(25, view.DevelopmentCardsRemaining);
            Assert.AreEqual(2, view.Players[0].Cards[0]); Assert.AreEqual(1, view.Players[0].Development.Count);
            Assert.AreEqual(3, view.Players[1].CardCount); Assert.AreEqual(0, view.Players[1].Cards.Sum());
            Assert.AreEqual(0, view.Players[1].Development.Count); Assert.AreEqual(0, view.Players[1].VictoryPoints);
            Assert.AreEqual(3, s.Players[1].Cards[1]); Assert.AreEqual(0, s.Players[1].VictoryPoints);
            Assert.AreEqual(25, s.DevelopmentDeck.Count);
        }

        [Test]
        public void StateRoundTripPreservesPendingWindowsAndOffers()
        {
            var s = Game(5); s.ExtraWindow = 1; s.Current = 3; s.DevelopmentPlayed = true;
            Card(s, 3, DevelopmentKind.Knight);
            var copy = JsonConvert.DeserializeObject<GameState>(JsonConvert.SerializeObject(s));
            Assert.AreEqual(3, copy.Current); Assert.AreEqual(1, copy.ExtraWindow);
            Assert.IsTrue(copy.DevelopmentPlayed); Assert.AreEqual(34, copy.DevelopmentDeck.Count);
            Assert.AreEqual(DevelopmentKind.Knight, copy.Players[3].Development[0].Kind);
        }
    }
}
