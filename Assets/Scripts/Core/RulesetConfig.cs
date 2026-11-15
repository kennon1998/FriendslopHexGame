using System.Collections.Generic;

namespace FriendslopHexGame.Core
{
    public enum Resource { Lumber, Brick, Wool, Grain, Ore }

    public enum Terrain { Forest, Hills, Pasture, Fields, Mountains, Desert }

    /// <summary>
    /// Every number the rules use. Serialized as JSON with the game state, so a design change is a data edit.
    /// The defaults are a plain genre baseline until the Design Proposal (Part B) is approved.
    /// </summary>
    public sealed class RulesetConfig
    {
        public const int ResourceCount = 5;

        public int VictoryPoints = 10;
        /// <summary>On a 7, anyone holding more than this many cards discards half (rounded down).</summary>
        public int DiscardLimit = 7;
        /// <summary>Longest Road: minimum length and its victory points.</summary>
        public int LongestRoadMin = 5, LongestRoadPoints = 2;
        public ExtendedTurnMode ExtendedTurns = ExtendedTurnMode.PairedPlayers;
        public int StandardBankSupply = 19, ExtendedBankSupply = 24;
        public int[] DevelopmentCost = { 0, 0, 1, 1, 1 };
        public int BankRate = 4;
        public int GenericHarborRate = 3;
        public int ResourceHarborRate = 2;
        public int MaxRoads = 15, MaxSettlements = 5, MaxCities = 4;
        /// <summary>Costs indexed by <see cref="Resource"/>.</summary>
        public int[] RoadCost = { 1, 1, 0, 0, 0 };
        public int[] SettlementCost = { 1, 1, 1, 1, 0 };
        public int[] CityCost = { 0, 0, 0, 2, 3 };
        public BoardConfig Standard = BoardConfig.StandardDefault();
        public BoardConfig Extended = BoardConfig.ExtendedDefault();
        /// <summary>Lobbies with more players than this use <see cref="Extended"/>.</summary>
        public int StandardMaxPlayers = 4;

        public BoardConfig BoardFor(int players) => players > StandardMaxPlayers ? Extended : Standard;

        public static Resource? Produces(Terrain t) => t switch
        {
            Terrain.Forest => Resource.Lumber,
            Terrain.Hills => Resource.Brick,
            Terrain.Pasture => Resource.Wool,
            Terrain.Fields => Resource.Grain,
            Terrain.Mountains => Resource.Ore,
            _ => null,
        };
    }

    public sealed class BoardConfig
    {
        /// <summary>Hexes per row, top to bottom; rows are centred on the origin.</summary>
        public int[] Rows;
        /// <summary>How many of each <see cref="Terrain"/>, indexed by terrain.</summary>
        public int[] Tiles;
        /// <summary>One number token per non-desert hex.</summary>
        public int[] Tokens;
        public int GenericHarbors;
        /// <summary>One 2:1 harbor per entry.</summary>
        public Resource[] ResourceHarbors;

        public static BoardConfig StandardDefault() => new BoardConfig
        {
            Rows = new[] { 3, 4, 5, 4, 3 },
            Tiles = new[] { 4, 3, 4, 4, 3, 1 },
            Tokens = new[] { 2, 3, 3, 4, 4, 5, 5, 6, 6, 8, 8, 9, 9, 10, 10, 11, 11, 12 },
            GenericHarbors = 4,
            ResourceHarbors = new[] { Resource.Lumber, Resource.Brick, Resource.Wool, Resource.Grain, Resource.Ore },
        };

        public static BoardConfig ExtendedDefault() => new BoardConfig
        {
            Rows = new[] { 3, 4, 5, 6, 5, 4, 3 },
            Tiles = new[] { 6, 5, 6, 6, 5, 2 },
            Tokens = new[] { 2, 2, 3, 3, 3, 4, 4, 4, 5, 5, 5, 6, 6, 6, 8, 8, 8, 9, 9, 9, 10, 10, 10, 11, 11, 11, 12, 12 },
            GenericHarbors = 5,
            ResourceHarbors = new[] { Resource.Lumber, Resource.Brick, Resource.Wool, Resource.Wool, Resource.Grain, Resource.Ore },
        };

        public int HexCount
        {
            get
            {
                int n = 0;
                foreach (int w in Rows) n += w;
                return n;
            }
        }
    }

    internal static class Lists
    {
        public static void Shuffle<T>(this IList<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
