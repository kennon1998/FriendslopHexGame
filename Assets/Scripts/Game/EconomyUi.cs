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
        int economyPage = EconomyPageClosed, domesticPartner = -1, monopolyResource;
        readonly int[] plentyPick = new int[RulesetConfig.ResourceCount], domesticGive = new int[RulesetConfig.ResourceCount], domesticGet = new int[RulesetConfig.ResourceCount];
        static string Bundle(int[] cards) => string.Join(", ", Enumerable.Range(0, RulesetConfig.ResourceCount).Where(r => cards[r] > 0).Select(r => $"{cards[r]} {Engine.ResourceNames[r]}"));

        void DrawEconomy(float w)
        {
            if (mySeat < 0 || state.Phase == Phase.GameOver) return;
            var bar = Hud(new Rect(UITheme.Margin, 134, 300, 176));
            if (Btn(new Rect(bar.x + 10, bar.y + 10, 280, 44), "Development", true, ButtonKind.Secondary, economyPage == EconomyPageDevelopment)) { economyPage = economyPage == EconomyPageDevelopment ? EconomyPageClosed : EconomyPageDevelopment; trading = false; }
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

        void DrawDomestic(Rect panel)
        {
            Text(new Rect(panel.x + 18, panel.y + 10, 570, 40), "Trade with a player", 30, UITheme.Accent, TextAnchor.MiddleLeft, false, true);
            int[] partners = Enumerable.Range(0, state.Players.Count).Where(p => p != mySeat).ToArray();
            if (!partners.Contains(domesticPartner)) domesticPartner = partners[0];
            for (int i = 0; i < partners.Length; i++)
            {
                int seat = partners[i]; float width = 708f / partners.Length;
                if (Btn(new Rect(panel.x + 16 + i * width, panel.y + 56, width - 4, 40), state.Players[seat].Name, true, ButtonKind.Secondary, domesticPartner == seat)) domesticPartner = seat;
            }
            // Left: what you hand over. Right: what you want back. Click a card to add one, the minus under it to take one off.
            var me = state.Players[mySeat];
            DrawTradeSide(new Rect(panel.x + 16, panel.y + 106, 346, 226), "YOU GIVE", UITheme.Negative, domesticGive, domesticGet, k => me.Cards[k], true);
            DrawTradeSide(new Rect(panel.x + 378, panel.y + 106, 346, 226), "YOU GET", UITheme.Positive, domesticGet, domesticGive, k => 24, false);
            Text(new Rect(panel.x + 352, panel.y + 190, 36, 40), ">", UITheme.H2, UITheme.Accent, TextAnchor.MiddleCenter, true, true);

            bool ready = MyTurn && state.Phase == Phase.Main && state.ExtraWindow == 0 && domesticGive.Sum() > 0 && domesticGet.Sum() > 0
                && Enumerable.Range(0, RulesetConfig.ResourceCount).All(k => domesticGive[k] <= me.Cards[k] && (domesticGive[k] == 0 || domesticGet[k] == 0));
            string summary = domesticGive.Sum() > 0 && domesticGet.Sum() > 0 ? $"{Bundle(domesticGive)}   for   {Bundle(domesticGet)}"
                : "Click cards on both sides. A resource can be on one side only.";
            Text(new Rect(panel.x + 16, panel.y + 338, 708, 34), summary, FitSize(summary, UITheme.Caption, 700, false, 16), UITheme.Text, TextAnchor.MiddleCenter);
            bool pending = state.Trade != null && state.Trade.From == mySeat;
            if (Btn(new Rect(panel.x + 16, panel.y + 378, pending ? 470 : 708, 52), "Send offer to " + state.Players[domesticPartner].Name, ready, ButtonKind.Primary))
                Act(new GameAction { Type = ActionType.OfferTrade, Target = domesticPartner, Cards = (int[])domesticGive.Clone(), Receive = (int[])domesticGet.Clone() });
            if (pending && Btn(new Rect(panel.x + 496, panel.y + 378, 228, 52), "Cancel offer", true, ButtonKind.Danger)) Act(GameAction.Of(ActionType.CancelTrade));
            if (Btn(new Rect(panel.x + 16, panel.y + 436, 160, 34), "Clear")) { Array.Clear(domesticGive, 0, domesticGive.Length); Array.Clear(domesticGet, 0, domesticGet.Length); }
        }

        /// <summary>One side of a trade: the five resource cards with a count badge each.</summary>
        void DrawTradeSide(Rect box, string heading, Color colour, int[] values, int[] other, Func<int, int> max, bool showHave)
        {
            InsetBox(box);
            Text(new Rect(box.x + 12, box.y + 4, box.width - 24, 34), heading, UITheme.Label, colour, TextAnchor.MiddleLeft, false, true);
            EnsureCardArtLoaded();
            for (int k = 0; k < RulesetConfig.ResourceCount; k++)
            {
                float x = box.x + 11 + k * 66;
                var card = new Rect(x, box.y + 46, 60, 84);
                bool can = GUI.enabled && other[k] == 0 && values[k] < max(k);
                if (GUI.Button(card, GUIContent.none, GUIStyle.none) && can) { values[k]++; UiSound.Play(UiSound.Press); }
                bool over = can && card.Contains(Event.current.mousePosition);
                if (over && !UITheme.ReduceMotion) card = new Rect(card.x - 2, card.y - 5, card.width + 4, card.height + 5);
                Round(new Rect(card.x - 3, card.y - 3, card.width + 6, card.height + 6), values[k] > 0 ? UITheme.Gold : UITheme.PanelBorder, 8);
                var old = GUI.color;
                if (!can && values[k] == 0) GUI.color = new Color(1, 1, 1, 0.35f);   // nothing to add here
                if (cardArt[k] != null) GUI.DrawTexture(card, cardArt[k], ScaleMode.ScaleAndCrop, true);
                else Box(card, ResourceColour(k));
                GUI.color = old;
                if (values[k] > 0)
                {
                    var badge = new Rect(card.xMax - 20, card.y - 10, 32, 32);
                    Round(badge, UITheme.Gold, 16);
                    Round(badge, UITheme.PanelBorder, 16, 2.5f);
                    Number(badge, heading + k, values[k], UITheme.Caption, UITheme.Ink);
                }
                Text(new Rect(x - 3, box.y + 132, 66, 24), Engine.ResourceNames[k], 18, UITheme.Text, TextAnchor.MiddleCenter);
                if (showHave) Text(new Rect(x - 3, box.y + 153, 66, 20), "have " + max(k), 16, UITheme.TextMuted, TextAnchor.MiddleCenter);
                if (Btn(new Rect(x + 6, box.y + 180, 48, 36), "-", values[k] > 0)) values[k]--;
            }
        }

        void DrawQuantity(Rect r, int[] values, int k, int maximum)
        {
            if (Btn(new Rect(r.x, r.y, 36, r.height), "-", values[k] > 0)) values[k]--;
            GUI.Label(new Rect(r.x + 40, r.y, 48, r.height), values[k].ToString(), Label);
            if (Btn(new Rect(r.xMax - 36, r.y, 36, r.height), "+", values[k] < maximum)) values[k]++;
        }
    }
}
