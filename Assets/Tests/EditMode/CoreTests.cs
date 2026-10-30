using System.Collections.Generic;
using System.Linq;
using FriendslopHexGame.Core;
using Newtonsoft.Json;
using NUnit.Framework;

namespace FriendslopHexGame.Tests
{
    public class CoreTests
    {
        static GameState NewGame(int players, int seed = 1) =>
            Engine.NewGame(new RulesetConfig(), Enumerable.Range(0, players).Select(i => ("P" + i, i)).ToList(), seed);

        [Test]
        public void StandardBoardCounts()
        {
            var t = Topology.For(BoardConfig.StandardDefault().Rows);
            Assert.AreEqual(19, t.Hexes.Count);
            Assert.AreEqual(54, t.Vertices.Count);
            Assert.AreEqual(72, t.Edges.Count);
            Assert.AreEqual(30, t.Edges.Count(e => e.Coastal));
        }

        [Test]
        public void ExtendedBoardCounts()
        {
            var t = Topology.For(BoardConfig.ExtendedDefault().Rows);
            Assert.AreEqual(30, t.Hexes.Count);
            Assert.AreEqual(80, t.Vertices.Count);
            Assert.AreEqual(109, t.Edges.Count);
            Assert.AreEqual(38, t.Edges.Count(e => e.Coastal));
        }

        [Test]
        public void GeneratorIsSeededAndFair()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                var a = NewGame(4, seed);
                var b = NewGame(4, seed);
                CollectionAssert.AreEqual(a.HexTerrain, b.HexTerrain);
                CollectionAssert.AreEqual(a.HexToken, b.HexToken);
                var topo = a.Topo();
                for (int h = 0; h < topo.Hexes.Count; h++)
                    if (a.HexToken[h] == 6 || a.HexToken[h] == 8)
                        Assert.IsFalse(topo.Hexes[h].Neighbors.Any(n => a.HexToken[n] == 6 || a.HexToken[n] == 8), $"seed {seed}");
                Assert.AreEqual(9, a.Harbors.Count);
                var corners = a.Harbors.SelectMany(hb => new[] { topo.Edges[hb.Edge].A, topo.Edges[hb.Edge].B }).ToList();
                Assert.AreEqual(corners.Count, corners.Distinct().Count(), "harbors share a corner");
            }
            Assert.AreEqual(11, NewGame(6).Harbors.Count);
        }

        [Test]
        public void SetupIsSnakeOrderAndPaysSecondSettlement()
        {
            var s = NewGame(3);
            var engine = new Engine(s, 7);
            var order = new List<int>();
            while (s.IsSetup)
            {
                int p = s.Current;
                order.Add(p);
                int v = Rules.LegalSettlements(s, p).First();
                Assert.IsNull(engine.Apply(p, GameAction.Of(ActionType.PlaceSettlement, v), null));
                Assert.IsNull(engine.Apply(p, GameAction.Of(ActionType.PlaceRoad, Rules.LegalRoads(s, p).First()), null));
            }
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 2, 1, 0 }, order);
            Assert.AreEqual(Phase.Roll, s.Phase);
            Assert.IsTrue(s.Players.All(p => p.Settlements == 2 && p.Roads == 2));
            Assert.IsTrue(s.Players.Any(p => p.CardCount > 0));
        }

        [Test]
        public void RejectsOutOfTurnAndSpacing()
        {
            var s = NewGame(2);
            var engine = new Engine(s, 1);
            Assert.IsNotNull(engine.Apply(1, GameAction.Of(ActionType.PlaceSettlement, 0), null));
            Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.PlaceSettlement, 0), null));
            Assert.IsNotNull(engine.Apply(0, GameAction.Of(ActionType.PlaceSettlement, s.Topo().Vertices[0].Neighbors[0]), null));
        }

        [Test]
        public void StateSurvivesJson()
        {
            var s = NewGame(4);
            var copy = JsonConvert.DeserializeObject<GameState>(JsonConvert.SerializeObject(s));
            CollectionAssert.AreEqual(s.HexToken, copy.HexToken);
            CollectionAssert.AreEqual(s.Board.Rows, copy.Board.Rows);
            Assert.AreEqual(s.Harbors.Count, copy.Harbors.Count);
            Assert.AreEqual(s.Players[2].Name, copy.Players[2].Name);
            Assert.AreEqual(s.Rules.CityCost, copy.Rules.CityCost);
        }

        [Test]
        public void RollProducesAndTurnPasses()
        {
            var s = NewGame(2);
            var engine = new Engine(s, 3);
            while (s.IsSetup)
            {
                int p = s.Current;
                engine.Apply(p, GameAction.Of(ActionType.PlaceSettlement, Rules.LegalSettlements(s, p).First()), null);
                engine.Apply(p, GameAction.Of(ActionType.PlaceRoad, Rules.LegalRoads(s, p).First()), null);
            }
            Assert.IsNotNull(engine.Apply(0, GameAction.Of(ActionType.EndTurn), null), "must roll first");
            Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.Roll), null));
            if (s.Phase == Phase.MoveRobber)
                Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.MoveRobber, (s.Robber + 1) % s.HexTerrain.Length), null));
            if (s.Phase == Phase.StealCard)
                Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.Steal, Rules.StealVictims(s, 0)[0]), null));
            Assert.AreEqual(Phase.Main, s.Phase);
            Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.EndTurn), null));
            Assert.AreEqual(1, s.Current);
        }

        [Test]
        public void RobberOnOpponentLetsMoverStealOneCard()
        {
            var s = NewGame(2);
            var engine = new Engine(s, 5);
            while (s.IsSetup)
            {
                int p = s.Current;
                engine.Apply(p, GameAction.Of(ActionType.PlaceSettlement, Rules.LegalSettlements(s, p).First()), null);
                engine.Apply(p, GameAction.Of(ActionType.PlaceRoad, Rules.LegalRoads(s, p).First()), null);
            }
            var topo = s.Topo();
            int hex = Enumerable.Range(0, s.HexTerrain.Length)
                .First(h => h != s.Robber && topo.Hexes[h].Vertices.Any(v => s.VertexOwner[v] == 1));
            s.Players[1].Cards = new[] { 2, 0, 1, 0, 0 };
            int before0 = s.Players[0].CardCount;
            s.Current = 0;
            s.Phase = Phase.MoveRobber;
            Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.MoveRobber, hex), null));
            Assert.AreEqual(Phase.StealCard, s.Phase, "a robbed opponent must be picked");
            CollectionAssert.AreEqual(new[] { 1 }, Rules.StealVictims(s, 0));
            Assert.IsNotNull(engine.Apply(0, GameAction.Of(ActionType.EndTurn), null), "can't end the turn before stealing");
            Assert.IsNotNull(engine.Apply(0, GameAction.Of(ActionType.Steal, 0), null), "can't steal from yourself");
            Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.Steal, 1), null));
            Assert.AreEqual(2, s.Players[1].CardCount);
            Assert.AreEqual(before0 + 1, s.Players[0].CardCount);
            Assert.AreEqual(Phase.Main, s.Phase);
        }

        [Test]
        public void SevenMakesBigHandsDiscardHalfBeforeTheRobber()
        {
            var s = NewGame(3);
            var engine = new Engine(s, 11);
            s.Phase = Phase.Main; s.Current = 0;
            s.Players[0].Cards = new[] { 2, 2, 2, 2, 1 };   // 9 -> discards 4
            s.Players[1].Cards = new[] { 1, 1, 1, 1, 1 };   // 5 -> keeps all
            s.Players[2].Cards = new[] { 8, 0, 0, 0, 0 };   // 8 -> discards 4
            // Force a 7 through the public flow: roll until one comes up.
            for (int i = 0; i < 200; i++)
            {
                s.Phase = Phase.Roll; s.Current = 0;
                Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.Roll), null));
                if (s.DiceTotal == 7) break;
                s.Players[0].Cards = new[] { 2, 2, 2, 2, 1 }; s.Players[1].Cards = new[] { 1, 1, 1, 1, 1 }; s.Players[2].Cards = new[] { 8, 0, 0, 0, 0 };
            }
            Assert.AreEqual(7, s.DiceTotal);
            Assert.AreEqual(Phase.Discard, s.Phase);
            CollectionAssert.AreEqual(new[] { 4, 0, 4 }, s.DiscardOwed);
            Assert.IsNotNull(engine.Apply(0, GameAction.Of(ActionType.MoveRobber, (s.Robber + 1) % s.HexTerrain.Length), null), "robber waits for discards");
            Assert.IsNotNull(engine.Apply(1, new GameAction { Type = ActionType.Discard, Cards = new[] { 1, 0, 0, 0, 0 } }, null), "seat 1 owes nothing");
            Assert.IsNotNull(engine.Apply(0, new GameAction { Type = ActionType.Discard, Cards = new[] { 1, 0, 0, 0, 0 } }, null), "must be exactly 4");
            Assert.IsNull(engine.Apply(2, new GameAction { Type = ActionType.Discard, Cards = new[] { 4, 0, 0, 0, 0 } }, null), "off-turn seats discard too");
            Assert.AreEqual(Phase.Discard, s.Phase);
            Assert.IsNull(engine.Apply(0, new GameAction { Type = ActionType.Discard, Cards = new[] { 2, 2, 0, 0, 0 } }, null));
            Assert.AreEqual(5, s.Players[0].CardCount);
            Assert.AreEqual(4, s.Players[2].CardCount);
            Assert.AreEqual(Phase.MoveRobber, s.Phase);
        }

        [Test]
        public void LongestRoadNeedsFiveAndIsWorthTwoPoints()
        {
            var s = NewGame(2);
            var engine = new Engine(s, 4);
            while (s.IsSetup)
            {
                int p = s.Current;
                engine.Apply(p, GameAction.Of(ActionType.PlaceSettlement, Rules.LegalSettlements(s, p).First()), null);
                engine.Apply(p, GameAction.Of(ActionType.PlaceRoad, Rules.LegalRoads(s, p).First()), null);
            }
            s.Phase = Phase.Main; s.Current = 0;
            int before = s.Players[0].VictoryPoints;
            for (int built = 0; built < 6 && !s.Players[0].LongestRoad; built++)
            {
                s.Players[0].Cards = new[] { 5, 5, 0, 0, 0 };
                // extend from the end of the current longest chain
                int edge = Rules.LegalRoads(s, 0).OrderByDescending(e =>
                {
                    s.EdgeOwner[e] = 0; int len = Rules.LongestRoadLength(s, 0); s.EdgeOwner[e] = -1; return len;
                }).First();
                Assert.IsNull(engine.Apply(0, GameAction.Of(ActionType.PlaceRoad, edge), null));
            }
            Assert.GreaterOrEqual(s.Players[0].RoadLength, 5);
            Assert.IsTrue(s.Players[0].LongestRoad);
            Assert.AreEqual(before + 2, s.Players[0].VictoryPoints);
        }    }
}
