using System.Linq;
using FriendslopHexGame.Core;
using NUnit.Framework;

namespace FriendslopHexGame.Tests
{
    public class TestBotTests
    {
        [TestCase(3, false)]
        [TestCase(4, false)]
        [TestCase(5, false)]
        [TestCase(6, false)]
        [TestCase(5, true)]
        [TestCase(6, true)]
        public void BotsCompleteSetupAndOnlySubmitLegalActions(int players, bool special)
        {
            for (int seed = 0; seed < 10; seed++)
            {
                var state = Engine.NewGame(new RulesetConfig { ExtendedTurns = special ? ExtendedTurnMode.SpecialBuilding : ExtendedTurnMode.PairedPlayers },
                    Enumerable.Range(0, players).Select(i => ("Bot " + i, i)).ToList(), seed);
                var engine = new Engine(state, seed);
                for (int step = 0; step < 2000 && state.Phase != Phase.GameOver; step++)
                {
                    // After a 7, whoever owes cards discards (not necessarily the current player).
                    int seat = state.Phase == Phase.Discard
                        ? Enumerable.Range(0, players).First(p => state.DiscardOwed[p] > 0)
                        : state.Current;
                    var action = state.Phase == Phase.Discard ? TestBot.Discard(state, seat) : TestBot.Choose(state);
                    Assert.IsNotNull(action, $"players={players}, seed={seed}, step={step}");
                    Assert.IsNull(engine.Apply(seat, action, null),
                        $"players={players}, seed={seed}, step={step}, action={action.Type}");
                    Assert.IsTrue(state.Players.All(p => p.Cards.All(c => c >= 0)));
                    for (int r = 0; r < 5; r++)
                    {
                        Assert.GreaterOrEqual(state.Bank[r], 0);
                        Assert.AreEqual(players > 4 ? 24 : 19, state.Bank[r] + state.Players.Sum(p => p.Cards[r]), $"Resource conservation, seed={seed}, step={step}");
                    }
                }
                Assert.IsFalse(state.IsSetup);
                Assert.Greater(state.Turn, 1);
            }
        }

        [Test]
        public void BotStopsAtGameOver()
        {
            var state = new GameState { Phase = Phase.GameOver };
            Assert.IsNull(TestBot.Choose(state));
        }
    }
}
