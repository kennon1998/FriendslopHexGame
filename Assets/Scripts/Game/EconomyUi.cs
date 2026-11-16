using System;
using System.Linq;
using FriendslopHexGame.Core;
using UnityEngine;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    public sealed partial class OnlineGame
    {
        const int EconomyPageClosed = 0, EconomyPageDevelopment = 1, EconomyPageDomesticTrade = 2;
        int economyPage = EconomyPageClosed, developmentPick = -1, domesticPartner = -1, monopolyResource;
        readonly int[] plentyPick = new int[RulesetConfig.ResourceCount], domesticGive = new int[RulesetConfig.ResourceCount], domesticGet = new int[RulesetConfig.ResourceCount];
        static readonly string[] DevelopmentNames = { "Knight", "Victory point", "Road Building", "Year of Plenty", "Monopoly" };
        static string Bundle(int[] cards) => string.Join(", ", Enumerable.Range(0, RulesetConfig.ResourceCount).Where(r => cards[r] > 0).Select(r => $"{cards[r]} {Engine.ResourceNames[r]}"));

        void DrawEconomy(float w)
        {
            if (mySeat < 0 || state.Phase == Phase.GameOver) return;
            var bar = Hud(new Rect(UITheme.Margin, 134, 300, 176));
            if (Btn(new Rect(bar.x + 10, bar.y + 10, 280, 44), "Development", true, ButtonKind.Secondary, economyPage == EconomyPageDevelopment)) { economyPage = economyPage == EconomyPageDevelopment ? EconomyPageClosed : EconomyPageDevelopment; developmentPick = -1; trading = false; }
            if (Btn(new Rect(bar.x + 10, bar.y + 60, 280, 44), "Player trade", MyTurn && state.Phase == Phase.Main && state.ExtraWindow == 0, ButtonKind.Secondary, economyPage == EconomyPageDomesticTrade)) { economyPage = economyPage == EconomyPageDomesticTrade ? EconomyPageClosed : EconomyPageDomesticTrade; trading = false; }
            Text(new Rect(bar.x + 12, bar.y + 108, 276, 26), $"Bank   ·   Dev deck {state.DevelopmentCardsRemaining}", 20, UITheme.TextMuted, TextAnchor.MiddleLeft);
            for (int k = 0; k < RulesetConfig.ResourceCount; k++)
            {
                // Resource colour plus its letter, so the bank never reads by colour alone.
                var chip = new Rect(bar.x + 10 + k * 56.5f, bar.y + 136, 53, 30);
                Round(chip, ResourceColour(k), 10);
                Round(chip, UITheme.PanelBorder, 10, 2);
                Text(chip, Engine.ResourceNames[k].Substring(0, 1) + " " + state.Bank[k], 20, UITheme.Ink, TextAnchor.MiddleCenter);
            }
            var offer = state.Trade;
            if (offer != null && offer.To == mySeat)
            {
                BeginPop("offer", new Vector2(w / 2, 270));
                var r = Hud(new Rect(w / 2 - 350, 150, 700, 240));
                GUI.Label(new Rect(r.x + 20, r.y + 16, 660, 32), $"Trade offer from {state.Players[offer.From].Name}", Label);
                GUI.Label(new Rect(r.x + 20, r.y + 60, 660, 34), "You receive: " + Bundle(offer.Give), Label);
                GUI.Label(new Rect(r.x + 20, r.y + 100, 660, 34), "You give: " + Bundle(offer.Receive), Label);
                bool can = Enumerable.Range(0, RulesetConfig.ResourceCount).All(k => state.Players[mySeat].Cards[k] >= offer.Receive[k]);
                if (Btn(new Rect(r.x + 20, r.y + 166, 320, 48), "Accept", can, ButtonKind.Primary)) Act(new GameAction { Type = ActionType.AcceptTrade, OfferId = offer.Id });
                if (Btn(new Rect(r.x + 360, r.y + 166, 320, 48), "Decline")) Act(new GameAction { Type = ActionType.RejectTrade, OfferId = offer.Id });
                EndPop();
                return;
            }
            if (economyPage == EconomyPageClosed) return;
            BeginPop("economy" + economyPage, new Vector2(w / 2, 350));
            var panel = Hud(new Rect(w / 2 - 370, 110, 740, 480));
            if (Btn(new Rect(panel.xMax - 110, panel.y + 10, 96, 38), "Close")) { economyPage = EconomyPageClosed; EndPop(); return; }
            if (economyPage == EconomyPageDevelopment) DrawDevelopment(panel); else DrawDomestic(panel);
            EndPop();
        }

        void DrawDevelopment(Rect panel)
        {
            Text(new Rect(panel.x + 18, panel.y + 10, 570, 40), "Your development cards", 30, UITheme.Accent, TextAnchor.MiddleLeft, false, true);
            var me = state.Players[mySeat];
            bool playable = MyTurn && !state.IsSpecialBuild && !state.DevelopmentPlayed && (state.Phase == Phase.Roll || state.Phase == Phase.Main);
            for (int k = 0; k < 5; k++)
            {
                var kind = (DevelopmentKind)k;
                int count = me.Development.Count(c => c.Kind == kind);
                int ready = me.Development.FindIndex(c => c.Kind == kind && c.BoughtWindow < state.Turn);
                var row = new Rect(panel.x + 16, panel.y + 58 + 42 * k, 708, 36);
                GUI.Label(new Rect(row.x, row.y, 340, 36), $"{DevelopmentNames[k]}: {count}", Label);
                if (kind == DevelopmentKind.VictoryPoint) GUI.Label(new Rect(row.x + 350, row.y, 350, 36), "Hidden; count automatically to win", new GUIStyle(Label) { fontSize = UITheme.Caption });
                else if (Btn(new Rect(row.x + 350, row.y, 350, 36), ready < 0 && count > 0 ? "Available next action window" : "Play", playable && ready >= 0))
                {
                    if (kind == DevelopmentKind.YearOfPlenty || kind == DevelopmentKind.Monopoly) { developmentPick = ready; Array.Clear(plentyPick, 0, RulesetConfig.ResourceCount); }
                    else { Act(GameAction.Of(ActionType.PlayDevelopment, ready)); developmentPick = -1; economyPage = EconomyPageClosed; }
                }
            }
            GUI.Label(new Rect(panel.x + 16, panel.y + 274, 380, 30), $"Knights: {me.KnightsPlayed} {(me.LargestArmy ? "(Largest Army +2)" : "(3+ to claim)")}", Label);
            if (Btn(new Rect(panel.x + 410, panel.y + 272, 314, 36), "Buy (wool + grain + ore)", MyTurn && state.Phase == Phase.Main && state.DevelopmentCardsRemaining > 0 && Rules.Afford(me, state.Rules.DevelopmentCost) == null))
            { Act(GameAction.Of(ActionType.BuyDevelopment)); developmentPick = -1; }
            if (developmentPick < 0 || developmentPick >= me.Development.Count) return;
            var selected = me.Development[developmentPick];
            if (selected.Kind != DevelopmentKind.YearOfPlenty && selected.Kind != DevelopmentKind.Monopoly) return;
            bool plenty = selected.Kind == DevelopmentKind.YearOfPlenty;
            GUI.Label(new Rect(panel.x + 16, panel.y + 310, 708, 30), plenty ? "Choose two available bank resources" : "Take all opponents' cards of one resource", Label);
            int target = Math.Min(2, state.Bank.Sum());
            for (int k = 0; k < RulesetConfig.ResourceCount; k++)
            {
                var r = new Rect(panel.x + 16 + 142 * k, panel.y + 346, 134, 42);
                if (Btn(r, plenty ? $"{Engine.ResourceNames[k]}: {plentyPick[k]}" : Engine.ResourceNames[k], !plenty || plentyPick.Sum() < target && plentyPick[k] < state.Bank[k], ButtonKind.Secondary, !plenty && monopolyResource == k))
                { if (plenty) plentyPick[k]++; else monopolyResource = k; }
            }
            if (Btn(new Rect(panel.x + 16, panel.y + 412, 210, 42), "Reset choices")) Array.Clear(plentyPick, 0, RulesetConfig.ResourceCount);
            if (Btn(new Rect(panel.x + 242, panel.y + 412, 482, 42), "Play selected card", playable && (!plenty || plentyPick.Sum() == target), ButtonKind.Primary))
            {
                Act(new GameAction { Type = ActionType.PlayDevelopment, Target = developmentPick, Get = monopolyResource, Cards = (int[])plentyPick.Clone() });
                developmentPick = -1;
                economyPage = EconomyPageClosed;
            }
        }

        void DrawDomestic(Rect panel)
        {
            Text(new Rect(panel.x + 18, panel.y + 10, 570, 40), "Trade with a player", 30, UITheme.Accent, TextAnchor.MiddleLeft, false, true);
            int[] partners = Enumerable.Range(0, state.Players.Count).Where(p => p != mySeat).ToArray();
            if (!partners.Contains(domesticPartner)) domesticPartner = partners[0];
            for (int i = 0; i < partners.Length; i++)
            {
                int seat = partners[i]; float width = 708f / partners.Length;
                if (Btn(new Rect(panel.x + 16 + i * width, panel.y + 58, width - 4, 38), state.Players[seat].Name, true, ButtonKind.Secondary, domesticPartner == seat)) domesticPartner = seat;
            }
            GUI.Label(new Rect(panel.x + 16, panel.y + 110, 708, 28), "Top: you give    Bottom: you receive", Label);
            for (int k = 0; k < RulesetConfig.ResourceCount; k++)
            {
                float x = panel.x + 16 + 142 * k;
                GUI.Label(new Rect(x, panel.y + 148, 134, 28), Engine.ResourceNames[k], Label);
                DrawQuantity(new Rect(x, panel.y + 186, 134, 38), domesticGive, k, state.Players[mySeat].Cards[k]);
                DrawQuantity(new Rect(x, panel.y + 242, 134, 38), domesticGet, k, 24);
            }
            bool ready = MyTurn && state.Phase == Phase.Main && state.ExtraWindow == 0 && domesticGive.Sum() > 0 && domesticGet.Sum() > 0
                && Enumerable.Range(0, RulesetConfig.ResourceCount).All(k => domesticGive[k] <= state.Players[mySeat].Cards[k] && (domesticGive[k] == 0 || domesticGet[k] == 0));
            GUI.Label(new Rect(panel.x + 16, panel.y + 300, 708, 50), "Both sides must give cards. A resource may appear on only one side.", new GUIStyle(Label) { fontSize = UITheme.Caption, wordWrap = true });
            if (Btn(new Rect(panel.x + 16, panel.y + 362, 708, 44), "Send offer", ready, ButtonKind.Primary))
                Act(new GameAction { Type = ActionType.OfferTrade, Target = domesticPartner, Cards = (int[])domesticGive.Clone(), Receive = (int[])domesticGet.Clone() });
            if (state.Trade != null && state.Trade.From == mySeat && Btn(new Rect(panel.x + 16, panel.y + 418, 708, 42), "Cancel pending offer")) Act(GameAction.Of(ActionType.CancelTrade));
        }

        void DrawQuantity(Rect r, int[] values, int k, int maximum)
        {
            if (Btn(new Rect(r.x, r.y, 36, r.height), "-", values[k] > 0)) values[k]--;
            GUI.Label(new Rect(r.x + 40, r.y, 48, r.height), values[k].ToString(), Label);
            if (Btn(new Rect(r.xMax - 36, r.y, 36, r.height), "+", values[k] < maximum)) values[k]++;
        }
    }
}
