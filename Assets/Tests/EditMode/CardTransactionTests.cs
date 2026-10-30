using System.Linq;
using FriendslopHexGame.Core;
using Newtonsoft.Json;
using NUnit.Framework;

namespace FriendslopHexGame.Tests
{
    public class CardTransactionTests
    {
        static GameState Ready()
        {
            var state = Engine.NewGame(new RulesetConfig(), new[] { ("A", 0), ("B", 1), ("C", 2) }, 21);
            var setup = new Engine(state, 44);
            while (state.IsSetup)
            {
                int player = state.Current;
                Assert.IsNull(setup.Apply(player, GameAction.Of(ActionType.PlaceSettlement,
                    Rules.LegalSettlements(state, player).First()), null));
                Assert.IsNull(setup.Apply(player, GameAction.Of(ActionType.PlaceRoad,
                    Rules.LegalRoads(state, player).First()), null));
            }
            state.Phase = Phase.Main;
            for (int r = 0; r < RulesetConfig.ResourceCount; r++) state.Players[0].Cards[r] = 10;
            return state;
        }

        [TestCase(Phase.SetupSettlement)]
        [TestCase(Phase.SetupRoad)]
        [TestCase(Phase.Roll)]
        [TestCase(Phase.MoveRobber)]
        [TestCase(Phase.GameOver)]
        public void CardTransactionsCannotRunInRestrictedPhases(Phase phase)
        {
            var state = Ready();
            state.Phase = phase;
            var engine = new Engine(state, 4);
            var actions = new[]
            {
                new GameAction { Type = ActionType.BankTrade, Give = 0, Get = 1 },
                GameAction.Of(ActionType.PlaceCity, System.Array.IndexOf(state.VertexOwner, 0))
            };
            foreach (var action in actions)
            {
                string before = JsonConvert.SerializeObject(state);
                Assert.IsNotNull(engine.Apply(0, action, null));
                Assert.AreEqual(before, JsonConvert.SerializeObject(state));
            }
        }

        [Test]
        public void BankTradeUsesOwnedHarborRateAndRejectsInvalidPayments()
        {
            var state = Ready();
            var harbor = state.Harbors.First(h => h.Resource >= 0);
            int give = harbor.Resource, get = (give + 1) % RulesetConfig.ResourceCount;
            state.VertexOwner[state.Topo().Edges[harbor.Edge].A] = 0;
            int rate = Rules.TradeRate(state, 0, give);
            Assert.AreEqual(state.Rules.ResourceHarborRate, rate);
            var engine = new Engine(state, 4);
            var action = new GameAction { Type = ActionType.BankTrade, Give = give, Get = get };
            var before = (int[])state.Players[0].Cards.Clone();
            Assert.IsNull(engine.Apply(0, action, null));
            for (int r = 0; r < before.Length; r++)
                Assert.AreEqual(before[r] - (r == give ? rate : 0) + (r == get ? 1 : 0), state.Players[0].Cards[r]);

            state.Players[0].Cards[give] = rate - 1;
            string snapshot = JsonConvert.SerializeObject(state);
            Assert.IsNotNull(engine.Apply(0, action, null));
            Assert.IsNotNull(engine.Apply(1, action, null));
            action.Get = give;
            Assert.IsNotNull(engine.Apply(0, action, null));
            Assert.AreEqual(snapshot, JsonConvert.SerializeObject(state));
        }

        [TestCase(ActionType.PlaceRoad)]
        [TestCase(ActionType.PlaceCity)]
        public void SuccessfulBuildSpendsConfiguredCostExactlyOnce(ActionType actionType)
        {
            var state = Ready();
            state.Rules.RoadCost = new[] { 2, 1, 0, 0, 0 };
            state.Rules.CityCost = new[] { 0, 0, 0, 1, 4 };
            int target = actionType == ActionType.PlaceRoad ? Rules.LegalRoads(state, 0).First() : Rules.LegalCities(state, 0).First();
            int[] cost = actionType == ActionType.PlaceRoad ? state.Rules.RoadCost : state.Rules.CityCost;
            var before = (int[])state.Players[0].Cards.Clone();
            var engine = new Engine(state, 4);
            var action = GameAction.Of(actionType, target);
            Assert.IsNull(engine.Apply(0, action, null));
            for (int r = 0; r < before.Length; r++) Assert.AreEqual(before[r] - cost[r], state.Players[0].Cards[r]);
            string snapshot = JsonConvert.SerializeObject(state);
            Assert.IsNotNull(engine.Apply(0, action, null));
            Assert.AreEqual(snapshot, JsonConvert.SerializeObject(state), "Duplicate placement must not spend twice.");
        }
    }
}
