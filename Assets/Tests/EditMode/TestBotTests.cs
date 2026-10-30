using System.Linq;
using FriendslopHexGame.Core;
using NUnit.Framework;

namespace FriendslopHexGame.Tests
{
    public class TestBotTests
    {
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        public void BotsCompleteSetupAndOnlySubmitLegalActions(int players)
        {
            for (int seed = 0; seed < 10; seed++)
            {
                var state = Engine.NewGame(new RulesetConfig(),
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
