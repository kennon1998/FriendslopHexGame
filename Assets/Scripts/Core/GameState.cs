using System.Collections.Generic;

namespace FriendslopHexGame.Core
{
    /// <summary>StealCard comes after the robber moves onto a hex next to opponents (appended so saved values keep their numbers).</summary>
    public enum Phase { SetupSettlement, SetupRoad, Roll, MoveRobber, Main, GameOver, StealCard, Discard, FreeRoads }

    public sealed class Harbor
    {
        public int Edge;
        /// <summary>-1 for a generic harbor, otherwise the <see cref="Resource"/> it trades.</summary>
        public int Resource = -1;
    }

    public sealed class PlayerState
    {
        public string Name;
        /// <summary>Piece style set (0..5), which also fixes the player's colour.</summary>
        public int PieceSet;
        public int[] Cards = new int[RulesetConfig.ResourceCount];
        public int Roads, Settlements, Cities;
        // Recipient snapshots carry public hand size without revealing resource types.
        public int HiddenCardCount = -1;
        /// <summary>Longest continuous road this player has, and whether they hold the Longest Road bonus.</summary>
        public int RoadLength;
        public bool LongestRoad;

        public List<DevelopmentCard> Development = new List<DevelopmentCard>();
        public int KnightsPlayed;
        /// <summary>Victory point cards this player has played face up. Cards still in hand are worth nothing.</summary>
        public int VictoryCardsPlayed;
        public bool LargestArmy;
        public int PublicVictoryPoints => Settlements + 2 * Cities + (LongestRoad ? 2 : 0) + (LargestArmy ? 2 : 0) + VictoryCardsPlayed;
        public int VictoryPoints => PublicVictoryPoints;

        public int CardCount
        {
            get
            {
                if (HiddenCardCount >= 0) return HiddenCardCount;
                int n = 0;
                foreach (int c in Cards) n += c;
                return n;
            }
        }

        internal PlayerState ForViewer(bool reveal)
        {
            var copy = (PlayerState)MemberwiseClone();
            copy.Cards = reveal ? (int[])Cards.Clone() : new int[RulesetConfig.ResourceCount];
            copy.HiddenCardCount = reveal ? -1 : CardCount;
            copy.Development = reveal ? Development.ConvertAll(c => new DevelopmentCard { Kind = c.Kind, BoughtWindow = c.BoughtWindow }) : new List<DevelopmentCard>();
            return copy;
        }
    }

    /// <summary>
    /// Everything a client needs to draw the game, sent as JSON by the host after each change. Plain public fields only.
    /// Board geometry is not included: <see cref="Topology.For"/> rebuilds it from <see cref="BoardConfig.Rows"/>.
    /// </summary>
    public sealed class GameState
    {
        public RulesetConfig Rules;
        public BoardConfig Board;
        public int Seed;
        /// <summary>Per hex: its <see cref="Terrain"/> and number token (0 on deserts).</summary>
        public int[] HexTerrain, HexToken;
        public List<Harbor> Harbors = new List<Harbor>();
        /// <summary>Per vertex: owner seat or -1, and 1 settlement / 2 city.</summary>
        public int[] VertexOwner, VertexLevel;
        /// <summary>Per edge: owner seat or -1.</summary>
        public int[] EdgeOwner;
        public int Robber;
        public List<PlayerState> Players = new List<PlayerState>();

        public int[] Bank = new int[RulesetConfig.ResourceCount];
        public List<DevelopmentKind> DevelopmentDeck = new List<DevelopmentKind>();
        public int DevelopmentCardsRemaining;
        public int PrimaryPlayer, ExtraWindow;
        public bool DevelopmentPlayed;
        public Phase RobberReturn = Phase.Main, DevelopmentReturn = Phase.Main;
        public int FreeRoadsRemaining;
        public TradeOffer Trade;
        public int NextTradeId;
        public bool IsSpecialBuild => Players.Count > 4 && Rules.ExtendedTurns == ExtendedTurnMode.SpecialBuilding && ExtraWindow > 0;
        public Phase Phase;
        public int Current;
        /// <summary>Setup placement counter, 0 .. 2N−1 (snake order).</summary>
        public int SetupStep;
        /// <summary>The settlement just placed in setup; its road must touch it.</summary>
        public int SetupVertex = -1;
        public int Die1, Die2;
        public int RollCount;
        public int Turn;
        public int Winner = -1;
        /// <summary>After a 7: cards each seat still has to discard (0 when done).</summary>
        public int[] DiscardOwed = new int[0];
        /// <summary>The last few lines of game text, newest last.</summary>
        public List<string> Log = new List<string>();

        /// <summary>A method, not a property, so JSON serializers leave it out.</summary>
        public Topology Topo() => Topology.For(Board.Rows);
        public int DiceTotal => Die1 + Die2;
        public bool IsSetup => Phase == Phase.SetupSettlement || Phase == Phase.SetupRoad;

        /// <summary>Serialization view: deck order and other seats' hidden cards never leave the host.</summary>
        public GameState ForSeat(int seat)
        {
            var copy = (GameState)MemberwiseClone();
            copy.DevelopmentDeck = new List<DevelopmentKind>();
            copy.Players = new List<PlayerState>();
            for (int i = 0; i < Players.Count; i++) copy.Players.Add(Players[i].ForViewer(i == seat || Phase == Phase.GameOver));
            return copy;
        }
    }

    /// <summary>Steal: Target is the opponent's seat; Give is the face-down card the thief picked (cosmetic, the card taken is random).</summary>
    public enum ActionType { PlaceSettlement, PlaceRoad, PlaceCity, Roll, MoveRobber, BankTrade, EndTurn, Steal, Discard, BuyDevelopment, PlayDevelopment, OfferTrade, AcceptTrade, RejectTrade, CancelTrade }

    public sealed class GameAction
    {
        public ActionType Type;
        /// <summary>Vertex, edge or hex id, depending on <see cref="Type"/>.</summary>
        public int Target = -1;
        public int Give = -1, Get = -1;
        /// <summary>Discard: how many of each resource to give up.</summary>
        public int[] Cards;
        public int[] Receive;
        public int OfferId;

        public static GameAction Of(ActionType type, int target = -1) => new GameAction { Type = type, Target = target };
    }

    public enum DevelopmentKind { Knight, VictoryPoint, RoadBuilding, YearOfPlenty, Monopoly }
    public enum ExtendedTurnMode { PairedPlayers, SpecialBuilding }
    public sealed class DevelopmentCard
    {
        public DevelopmentKind Kind;
        public int BoughtWindow;
    }
    public sealed class TradeOffer
    {
        public int Id, From, To;
        public int[] Give, Receive;
    }

    public sealed class GameEvent
    {
        public string Kind;
        public int Player = -1;
        public string Text;
    }
}
