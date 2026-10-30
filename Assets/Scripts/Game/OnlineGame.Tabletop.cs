using System;
using System.Linq;
using FriendslopHexGame.Core;
using UnityEngine;

namespace FriendslopHexGame.Game
{
    public sealed partial class OnlineGame
    {
        static readonly string[] CardArtNames = { "lumber", "brick", "wool", "grain", "ore" };
        readonly Texture2D[] cardArt = new Texture2D[RulesetConfig.ResourceCount];
        readonly int[] selectedCards = new int[RulesetConfig.ResourceCount];
        bool cardArtLoaded, showCosts, actionPending;
        float diceStarted = -10f;
        int lastRollTurn = -1, finalDie1, finalDie2;
        Vector2 handScroll;
        Texture2D pipTexture;

        bool DiceAnimating => Time.unscaledTime - diceStarted < 1.15f;
        bool CanUseCards => MyTurn && S.Phase == Phase.Main && !DiceAnimating && !actionPending;

        void ObserveTabletopState(GameState state)
        {
            actionPending = false;
            Array.Clear(selectedCards, 0, selectedCards.Length);
            if (state.Die1 > 0 && state.Phase != Phase.Roll && state.Turn != lastRollTurn)
            {
                lastRollTurn = state.Turn;
                finalDie1 = state.Die1;
                finalDie2 = state.Die2;
                diceStarted = Time.unscaledTime;
            }
        }

        void LoadCardArt()
        {
            if (cardArtLoaded) return;
            for (int i = 0; i < cardArt.Length; i++)
                cardArt[i] = Resources.Load<Texture2D>("Cards/" + CardArtNames[i]);
            cardArtLoaded = true;
        }

        string CostText(int[] cost) => string.Join(" + ", Enumerable.Range(0, cost.Length)
            .Where(i => cost[i] > 0).Select(i => cost[i] + " " + Engine.ResourceNames[i]));

        int[] BuildCost(Tool build) => build == Tool.Road ? S.Rules.RoadCost :
            build == Tool.Settlement ? S.Rules.SettlementCost : S.Rules.CityCost;

        bool CanBuild(Tool build)
        {
            if (!CanUseCards) return false;
            return build == Tool.Road ? Rules.LegalRoads(S, mySeat).Any() :
                build == Tool.Settlement ? Rules.LegalSettlements(S, mySeat).Any() :
                Rules.LegalCities(S, mySeat).Any();
        }

        void PrepareBuild(Tool build)
        {
            if (!CanBuild(build)) return;
            trading = false;
            showCosts = false;
            tool = tool == build ? Tool.None : build;
            Array.Clear(selectedCards, 0, selectedCards.Length);
            if (tool != Tool.None) Array.Copy(BuildCost(build), selectedCards, selectedCards.Length);
        }

        void OpenTrade()
        {
            trading = !trading;
            showCosts = false;
            tool = Tool.None;
            Array.Clear(selectedCards, 0, selectedCards.Length);
            give = -1;
            get = -1;
        }

        void SelectTradeResource(int resource)
        {
            give = resource;
            Array.Clear(selectedCards, 0, selectedCards.Length);
            if (S.Players[mySeat].Cards[resource] >= Rules.TradeRate(S, mySeat, resource))
                selectedCards[resource] = Rules.TradeRate(S, mySeat, resource);
        }

        void DrawBar(float w)
        {
            if (mySeat < 0 || mySeat >= S.Players.Count) return;
            if (!CanUseCards) { trading = false; tool = Tool.None; }
            var me = S.Players[mySeat];
            float width = Mathf.Min(1040, w - 24);
            var r = Hud(new Rect((w - width) / 2, RefHeight - 270, width, 254));
            GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 280, 28),
                $"Your hand · {me.CardCount} cards", Label);
            if (localTest && Btn(new Rect(r.xMax - 250, r.y + 6, 88, 30), "Menu")) Leave();
            if (Btn(new Rect(r.xMax - 156, r.y + 6, 142, 30), showCosts ? "Close costs" : "Cost sheet"))
            { showCosts = !showCosts; trading = false; }

            var hand = new Rect(r.x + 12, r.y + 36, Mathf.Max(160, r.width - 196), 146);
            DrawHand(hand);
            DrawDice(new Rect(r.xMax - 172, r.y + 42, 158, 136));

            string hint = actionPending ? "Waiting for host..." : DiceAnimating ? "Rolling..." :
                tool != Tool.None ? $"Spend {CostText(BuildCost(tool))} · click a glowing spot (click build again to cancel)" :
                CanUseCards ? "Choose cards, spend on a build, or trade in with the bank." :
                S.IsSetup ? "Setup roads and settlements are free." :
                MyTurn && S.Phase == Phase.Roll ? "Roll before spending or trading." : "Cards can be spent and traded on your main turn.";
            GUI.Label(new Rect(r.x + 14, r.y + 178, r.width - 28, 28), hint,
                new GUIStyle(Label) { fontSize = 15 });

            float x = r.x + 12, y = r.y + 212, gap = 6;
            if (MyTurn && S.Phase == Phase.Roll)
            {
                if (Btn(new Rect(x, y, r.width - 24, 32), "Roll dice", !actionPending && !DiceAnimating))
                    Act(GameAction.Of(ActionType.Roll));
                return;
            }
            float bw = (r.width - 24 - 4 * gap) / 5;
            BuildSpendButton(new Rect(x, y, bw, 32), "Road", Tool.Road);
            BuildSpendButton(new Rect(x + (bw + gap), y, bw, 32), "Settlement", Tool.Settlement);
            BuildSpendButton(new Rect(x + 2 * (bw + gap), y, bw, 32), "City", Tool.City);
            if (Btn(new Rect(x + 3 * (bw + gap), y, bw, 32), trading ? "Close trade" : "Trade in", CanUseCards))
                OpenTrade();
            if (Btn(new Rect(x + 4 * (bw + gap), y, bw, 32), "End turn", CanUseCards))
            {
                trading = false;
                Act(GameAction.Of(ActionType.EndTurn));
            }
        }

        void BuildSpendButton(Rect rect, string title, Tool build)
        {
            var old = GUI.backgroundColor;
            if (tool == build) GUI.backgroundColor = new Color(1f, 0.82f, 0.25f);
            if (Btn(rect, "Spend: " + title, CanBuild(build))) PrepareBuild(build);
            GUI.backgroundColor = old;
        }

        void DrawHand(Rect area)
        {
            LoadCardArt();
            var cards = S.Players[mySeat].Cards;
            int count = cards.Sum();
            if (count == 0)
            {
                GUI.Label(area, "Your hand is empty. Build during setup, then collect resources from dice rolls.",
                    new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontSize = 16 });
                return;
            }
            const float cw = 76, ch = 112;
            float step = Mathf.Clamp((area.width - cw - 28) / Mathf.Max(1, count - 1), 28, 58);
            float contentWidth = Mathf.Max(area.width - 18, (count - 1) * step + cw + 28);
            handScroll = GUI.BeginScrollView(area, handScroll, new Rect(0, 0, contentWidth, 126));
            int index = 0, hoveredResource = -1;
            Rect hoveredCard = default;
            for (int resource = 0; resource < cards.Length; resource++)
            {
                for (int ordinal = 0; ordinal < cards[resource]; ordinal++, index++)
                {
                    float fan = count == 1 ? 0 : (float)index / (count - 1) * 2 - 1;
                    bool selected = ordinal < selectedCards[resource];
                    var rect = new Rect(12 + step * index, 10 + Mathf.Abs(fan) * 6 - (selected ? 8 : 0), cw, ch);
                    // The exposed strip is the hit target, so overlapping cards cannot intercept a neighbour.
                    float hitWidth = index == count - 1 ? cw : step;
                    var hit = new Rect(rect.x, rect.y, hitWidth, ch);
                    bool hover = hit.Contains(Event.current.mousePosition);
                    if (hover) { rect.y -= 5; hoveredResource = resource; hoveredCard = rect; }
                    Matrix4x4 matrix = GUI.matrix;
                    GUIUtility.RotateAroundPivot(fan * 5, rect.center);
                    Box(new Rect(rect.x + 4, rect.y + 5, rect.width, rect.height), new Color(0, 0, 0, 0.45f));
                    Box(new Rect(rect.x - 2, rect.y - 2, rect.width + 4, rect.height + 4),
                        selected ? new Color(1f, 0.82f, 0.25f) : new Color(0.85f, 0.79f, 0.65f));
                    DrawCardFace(rect, resource);
                    GUI.matrix = matrix;
                    // Selecting cards is presentation only; all payments are validated on the host.
                    if (CanUseCards && GUI.Button(hit, GUIContent.none, GUIStyle.none))
                    {
                        tool = Tool.None;
                        selectedCards[resource] = selected ? ordinal : ordinal + 1;
                        if (trading) give = resource;
                    }
                }
            }
            if (hoveredResource >= 0)
            {
                Box(new Rect(hoveredCard.x - 2, hoveredCard.y - 2, cw + 4, ch + 4), Color.white);
                DrawCardFace(hoveredCard, hoveredResource);
            }
            GUI.EndScrollView();
        }

        void DrawCardFace(Rect rect, int resource)
        {
            LoadCardArt();
            Box(rect, ResourceColour(resource));
            if (cardArt[resource] != null) GUI.DrawTexture(rect, cardArt[resource], ScaleMode.ScaleToFit, true);
            var caption = new Rect(rect.x, rect.yMax - 21, rect.width, 21);
            Box(caption, new Color(0.08f, 0.06f, 0.04f, 0.92f));
            GUI.Label(caption, Engine.ResourceNames[resource], new GUIStyle(Label)
            { fontSize = 13, alignment = TextAnchor.MiddleCenter });
        }

        void DrawDice(Rect rect)
        {
            bool rolling = DiceAnimating;
            float elapsed = Time.unscaledTime - diceStarted;
            int tick = Mathf.FloorToInt(elapsed * 18);
            int a = rolling ? 1 + Mathf.Abs(tick * 5 + lastRollTurn) % 6 : finalDie1;
            int b = rolling ? 1 + Mathf.Abs(tick * 7 + lastRollTurn + 3) % 6 : finalDie2;
            DrawDie(new Rect(rect.x + 5, rect.y + 12, 60, 60), a, rolling, elapsed, 0);
            DrawDie(new Rect(rect.x + 88, rect.y + 12, 60, 60), b, rolling, elapsed, 1.7f);
            GUI.Label(new Rect(rect.x, rect.y + 88, rect.width, 34),
                rolling ? "Rolling..." : a > 0 ? $"Total: {a + b}" : "Ready to roll",
                new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontSize = 22 });
        }

        void DrawDie(Rect rect, int face, bool rolling, float elapsed, float offset)
        {
            float decay = rolling ? Mathf.Clamp01(1 - elapsed / 1.15f) : 0;
            rect.y -= Mathf.Abs(Mathf.Sin(elapsed * 19 + offset)) * 15 * decay;
            Matrix4x4 matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Sin(elapsed * 23 + offset) * 35 * decay, rect.center);
            Box(new Rect(rect.x + 5, rect.y + 6, rect.width, rect.height), new Color(0, 0, 0, 0.4f));
            Box(new Rect(rect.x, rect.y + 4, rect.width, rect.height), new Color(0.62f, 0.56f, 0.43f));
            Box(rect, new Color(1f, 0.97f, 0.85f));
            if (face > 0)
            {
                if (face % 2 == 1) Pip(rect, 0.5f, 0.5f);
                if (face >= 2) { Pip(rect, 0.25f, 0.25f); Pip(rect, 0.75f, 0.75f); }
                if (face >= 4) { Pip(rect, 0.75f, 0.25f); Pip(rect, 0.25f, 0.75f); }
                if (face == 6) { Pip(rect, 0.25f, 0.5f); Pip(rect, 0.75f, 0.5f); }
            }
            GUI.matrix = matrix;
        }

        void Pip(Rect die, float x, float y)
        {
            if (pipTexture == null)
            {
                pipTexture = new Texture2D(20, 20, TextureFormat.RGBA32, false);
                pipTexture.hideFlags = HideFlags.HideAndDontSave;
                for (int py = 0; py < 20; py++)
                    for (int px = 0; px < 20; px++)
                        pipTexture.SetPixel(px, py, new Color(0.13f, 0.09f, 0.05f,
                            Mathf.Clamp01(9.5f - Vector2.Distance(new Vector2(px, py), new Vector2(9.5f, 9.5f)))));
                pipTexture.Apply();
            }
            GUI.DrawTexture(new Rect(die.x + x * die.width - 5, die.y + y * die.height - 5, 10, 10), pipTexture);
        }

        void OnDestroy()
        {
            if (pipTexture != null) Destroy(pipTexture);
        }

        void DrawTrade(float w)
        {
            if (!CanUseCards) { trading = false; return; }
            float width = Mathf.Min(680, w - 24);
            var r = Hud(new Rect((w - width) / 2, RefHeight - 610, width, 328));
            GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 28), "Trade in · bank / harbor", Label);
            GUI.Label(new Rect(r.x + 14, r.y + 40, r.width - 28, 25), "Give the highlighted cards from your hand:", new GUIStyle(Label) { fontSize = 16 });
            float cell = (r.width - 28) / 5;
            for (int resource = 0; resource < RulesetConfig.ResourceCount; resource++)
            {
                int rate = Rules.TradeRate(S, mySeat, resource);
                var old = GUI.backgroundColor;
                GUI.backgroundColor = give == resource ? Color.yellow : ResourceColour(resource);
                if (Btn(new Rect(r.x + 14 + cell * resource, r.y + 70, cell - 6, 48),
                    $"{Engine.ResourceNames[resource]}\n{rate} for 1",
                    S.Players[mySeat].Cards[resource] >= rate)) SelectTradeResource(resource);
                GUI.backgroundColor = old;
            }
            GUI.Label(new Rect(r.x + 14, r.y + 126, r.width - 28, 25), "Receive one card:", new GUIStyle(Label) { fontSize = 16 });
            for (int resource = 0; resource < RulesetConfig.ResourceCount; resource++)
            {
                var old = GUI.backgroundColor;
                GUI.backgroundColor = get == resource ? Color.yellow : ResourceColour(resource);
                if (Btn(new Rect(r.x + 14 + cell * resource, r.y + 160, cell - 6, 40),
                    Engine.ResourceNames[resource], resource != give)) get = resource;
                GUI.backgroundColor = old;
            }
            int needed = give >= 0 ? Rules.TradeRate(S, mySeat, give) : 0;
            bool ready = give >= 0 && get >= 0 && give != get &&
                selectedCards[give] == needed && selectedCards.Sum() == needed &&
                S.Players[mySeat].Cards[give] >= needed;
            string summary = ready ? $"Trade {needed} {Engine.ResourceNames[give]} for 1 {Engine.ResourceNames[get]}" :
                "Choose what to give and receive. Select exactly the required cards.";
            GUI.Label(new Rect(r.x + 14, r.y + 210, r.width - 28, 48), summary,
                new GUIStyle(Label) { fontSize = 16 });
            if (Btn(new Rect(r.x + 14, r.y + 270, r.width - 130, 40), "Confirm trade in", ready))
                Act(new GameAction { Type = ActionType.BankTrade, Give = give, Get = get });
            if (Btn(new Rect(r.xMax - 106, r.y + 270, 92, 40), "Cancel"))
            { trading = false; Array.Clear(selectedCards, 0, selectedCards.Length); }
        }

        void DrawCosts(float w)
        {
            float width = Mathf.Min(760, w - 24);
            var r = Hud(new Rect((w - width) / 2, RefHeight - 610, width, 328));
            GUI.Label(new Rect(r.x + 16, r.y + 8, r.width - 32, 30), "Building costs", Label);
            Tool[] builds = { Tool.Road, Tool.Settlement, Tool.City };
            string[] names = { "Road", "Settlement · 1 point", "City upgrade · 2 points" };
            for (int row = 0; row < builds.Length; row++)
            {
                var build = builds[row];
                float y = r.y + 50 + row * 70;
                GUI.Label(new Rect(r.x + 16, y, r.width - 150, 26), names[row], Label);
                GUI.Label(new Rect(r.x + 16, y + 27, r.width - 150, 32), CostText(BuildCost(build)),
                    new GUIStyle(Label) { fontSize = 16 });
                if (Btn(new Rect(r.xMax - 126, y + 8, 110, 42), "Spend", CanBuild(build))) PrepareBuild(build);
            }
            GUI.Label(new Rect(r.x + 16, r.y + 265, r.width - 32, 50),
                "Setup is free. During your main turn, choose a build and then a legal spot. Cards are spent only after a successful placement.",
                new GUIStyle(Label) { fontSize = 16 });
        }
    }
}
