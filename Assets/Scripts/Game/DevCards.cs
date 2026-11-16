using System;
using System.Collections.Generic;
using System.Linq;
using FriendslopHexGame.Core;
using UnityEngine;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Development cards as cards: illustrated faces (Resources/Cards/dev_*.png), held in the hand fan next to the
    /// resources, and a panel that shows the five kinds, what each does and the controls to play one.
    /// Presentation only; playing a card is still the engine's PlayDevelopment action.
    /// </summary>
    public sealed partial class OnlineGame
    {
        // Order matches DevelopmentKind.
        static readonly string[] DevelopmentNames = { "Knight", "Victory Point", "Road Building", "Year of Plenty", "Monopoly" };
        static readonly string[] DevelopmentRules =
        {
            "Move the robber, then steal 1 card from a player next to it. Play 3 knights to claim Largest Army (+2 VP).",
            "Worth 1 victory point once you play it. Until then it is secret and scores nothing.",
            "Place 2 roads for free.",
            "Take any 2 resource cards from the bank.",
            "Name a resource. Every other player gives you all of their cards of that kind.",
        };
        static readonly string[] DevArtNames = { "dev_knight", "dev_victory", "dev_roads", "dev_plenty", "dev_monopoly" };
        static readonly Color[] DevColours =
        {
            new Color(0.61f, 0.18f, 0.16f), new Color(0.18f, 0.37f, 0.66f), new Color(0.79f, 0.47f, 0.17f),
            new Color(0.18f, 0.54f, 0.34f), new Color(0.42f, 0.25f, 0.63f),
        };

        readonly Texture2D[] devArt = new Texture2D[DevArtNames.Length];
        Texture2D devBack;
        bool devArtLoaded;
        /// <summary>The kind shown in the panel's detail area (-1 picks the first kind held).</summary>
        int devSelected = -1;

        void EnsureDevArt()
        {
            if (devArtLoaded) return;
            for (int i = 0; i < devArt.Length; i++) devArt[i] = Resources.Load<Texture2D>("Cards/" + DevArtNames[i]);
            devBack = Resources.Load<Texture2D>("Cards/dev_back");
            devArtLoaded = true;
        }

        /// <summary>One development card (<paramref name="kind"/> -1 draws its back), with its name on the face.</summary>
        void DrawDevCard(Rect card, int kind, float angle = 0, float alpha = 1)
        {
            if (Event.current.type != EventType.Repaint || alpha <= 0) return;
            EnsureDevArt();
            var matrix = GUI.matrix;
            if (angle != 0) RotateGui(angle, card.center);
            float u = card.height / CardHeight;
            Round(new Rect(card.x + 4 * u, card.y + 6 * u, card.width, card.height), new Color(0, 0, 0, 0.35f * alpha), 9 * u);
            var art = kind < 0 ? devBack : devArt[kind];
            if (art != null)
            {
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, alpha);
                GUI.DrawTexture(card, art, ScaleMode.StretchToFill, true);
                GUI.color = old;
            }
            else
            {
                Round(card, Fade(Cream, alpha), 9 * u);
                Round(new Rect(card.x + 5 * u, card.y + 5 * u, card.width - 10 * u, card.height - 10 * u), Fade(kind < 0 ? new Color(0.13f, 0.19f, 0.31f) : DevColours[kind], alpha), 6 * u);
            }
            // The name sits on the coloured band under the picture (skipped while the card is edge-on in a flip).
            if (kind >= 0 && card.width > card.height * 0.4f)
            {
                var band = new Rect(card.x + card.width * 0.09f, card.y + card.height * 0.80f, card.width * 0.82f, card.height * 0.13f);
                string name = DevelopmentNames[kind];
                Text(band, name, FitSize(name, Mathf.Max(8, Mathf.FloorToInt(band.height * 0.7f)), band.width, true, 7), Fade(UITheme.Text, alpha), TextAnchor.MiddleCenter, true, true);
            }
            GUI.matrix = matrix;
        }

        /// <summary>Indexes into my development cards that are in the hand (the newest may still be flying in from the deck).</summary>
        int HandDevCount(PlayerState player) => Mathf.Max(0, player.Development.Count - devHidden);

        /// <summary>A development card in the row above the hand: bought this turn shows a NEW tag, since it cannot be played yet.</summary>
        void DrawHandDevCard(Rect card, DevelopmentCard held, float angle, bool raised)
        {
            if (Event.current.type != EventType.Repaint) return;
            var matrix = GUI.matrix;
            RotateGui(angle, card.center);
            if (raised) Round(new Rect(card.x - 4, card.y - 4, card.width + 8, card.height + 8), UITheme.Gold, 12);
            GUI.matrix = matrix;
            DrawDevCard(card, (int)held.Kind, angle);
            if (held.Kind != DevelopmentKind.VictoryPoint && held.BoughtWindow >= state.Turn)
            {
                RotateGui(angle, card.center);
                Chip(new Rect(card.xMax - 58, card.y - 10, 62, 24), "NEW", UITheme.Accent, UITheme.Ink);
                GUI.matrix = matrix;
            }
        }

        void OpenDevelopment(int kind)
        {
            economyPage = EconomyPageDevelopment;
            devSelected = kind;
            trading = false;
            Array.Clear(plentyPick, 0, plentyPick.Length);
            UiSound.Play(UiSound.Press);
        }

        /// <summary>Why the selected kind can or cannot be played right now (null = it can).</summary>
        string DevBlocked(PlayerState me, DevelopmentKind kind, int count, int ready)
        {
            if (count == 0) return "You have none. Buy one from the deck.";
            if (!MyTurn) return "Play it on your turn.";
            if (state.IsSpecialBuild) return "Cards cannot be played during special building.";
            if (kind == DevelopmentKind.VictoryPoint) return state.Phase != Phase.Roll && state.Phase != Phase.Main ? "Finish the current step first." : null;
            if (state.DevelopmentPlayed) return "You already played a card this turn.";
            if (state.Phase != Phase.Roll && state.Phase != Phase.Main) return "Finish the current step first.";
            if (ready < 0) return "Bought this turn. You can play it next turn.";
            return null;
        }

        void DrawDevelopment(Rect panel)
        {
            Text(new Rect(panel.x + 18, panel.y + 10, 570, 40), "Development cards", 30, UITheme.Accent, TextAnchor.MiddleLeft, false, true);
            var me = state.Players[mySeat];
            var counts = new int[DevelopmentNames.Length];
            foreach (var held in me.Development) counts[(int)held.Kind]++;
            if (devSelected < 0 || devSelected >= counts.Length) devSelected = Mathf.Max(0, Array.FindIndex(counts, c => c > 0));

            // The five kinds; the ones you hold are lit and show how many.
            for (int k = 0; k < counts.Length; k++)
            {
                var card = new Rect(panel.x + 18 + k * 101, panel.y + 62, 92, 133);
                if (GUI.Button(card, GUIContent.none, GUIStyle.none) && GUI.enabled && devSelected != k)
                {
                    devSelected = k;
                    Array.Clear(plentyPick, 0, plentyPick.Length);
                    UiSound.Play(UiSound.Press);
                }
                bool chosen = k == devSelected;
                if (chosen && !UITheme.ReduceMotion) card.y -= 6;
                if (chosen) Round(new Rect(card.x - 4, card.y - 4, card.width + 8, card.height + 8), UITheme.Gold, 11);
                DrawDevCard(card, k, 0, counts[k] > 0 ? 1f : 0.38f);
                if (counts[k] > 0)
                {
                    var badge = new Rect(card.xMax - 22, card.y - 10, 34, 34);
                    Round(badge, UITheme.Gold, 17);
                    Round(badge, UITheme.PanelBorder, 17, 2.5f);
                    Number(badge, "dev" + k, counts[k], UITheme.Caption, UITheme.Ink);
                }
            }

            // The deck, and buying from it.
            var deck = new Rect(panel.x + 536, panel.y + 58, 188, 84);
            InsetBox(deck);
            DrawDevCard(new Rect(deck.x + 10, deck.y + 6, 50, 72), -1);
            Text(new Rect(deck.x + 72, deck.y + 6, 110, 26), "DECK", UITheme.Caption, UITheme.TextMuted, TextAnchor.MiddleLeft, false, true);
            Number(new Rect(deck.x + 72, deck.y + 32, 60, 46), "devdeck", state.DevelopmentCardsRemaining, UITheme.HudNumber, UITheme.Text, TextAnchor.MiddleLeft);
            bool canBuy = MyTurn && state.Phase == Phase.Main && state.DevelopmentCardsRemaining > 0 && Rules.Afford(me, state.Rules.DevelopmentCost) == null;
            if (Btn(new Rect(panel.x + 536, panel.y + 150, 188, 46), "Buy a card", canBuy, ButtonKind.Primary)) Act(GameAction.Of(ActionType.BuyDevelopment));
            Text(new Rect(panel.x + 536, panel.y + 198, 188, 22), "Costs 1 wool, 1 grain, 1 ore", 16, UITheme.TextMuted, TextAnchor.MiddleCenter);

            // The selected kind: what it does, and playing it.
            var kind = (DevelopmentKind)devSelected;
            int count = counts[devSelected];
            int ready = me.Development.FindIndex(c => c.Kind == kind && (kind == DevelopmentKind.VictoryPoint || c.BoughtWindow < state.Turn));
            string blocked = DevBlocked(me, kind, count, ready);
            var box = new Rect(panel.x + 16, panel.y + 226, 708, 240);
            InsetBox(box);
            Round(new Rect(box.x, box.y, 8, box.height), DevColours[devSelected], 4);
            Text(new Rect(box.x + 22, box.y + 6, 440, 40), DevelopmentNames[devSelected], 30, UITheme.Gold, TextAnchor.MiddleLeft, false, true);
            if (kind == DevelopmentKind.Knight)
            {
                string army = $"Knights played: {me.KnightsPlayed}" + (me.LargestArmy ? "  (Largest Army)" : "");
                Text(new Rect(box.xMax - 300, box.y + 10, 286, 32), army, 20, UITheme.TextMuted, TextAnchor.MiddleRight);
            }
            Text(new Rect(box.x + 22, box.y + 48, box.width - 44, 58), DevelopmentRules[devSelected], UITheme.Caption, UITheme.Text, TextAnchor.UpperLeft, false, false, true);

            bool plenty = kind == DevelopmentKind.YearOfPlenty, monopoly = kind == DevelopmentKind.Monopoly;
            int take = Math.Min(2, state.Bank.Sum());
            bool choosing = blocked == null && (plenty || monopoly);
            if (choosing)
            {
                EnsureCardArtLoaded();
                Text(new Rect(box.x + 22, box.y + 108, 400, 24), plenty ? $"Choose {take} from the bank ({plentyPick.Sum()}/{take})" : "Choose the resource to take", 20, UITheme.TextMuted, TextAnchor.MiddleLeft);
                for (int r = 0; r < RulesetConfig.ResourceCount; r++)
                {
                    var card = new Rect(box.x + 22 + r * 72, box.y + 136, 60, 84);
                    bool can = GUI.enabled && (!plenty || plentyPick.Sum() < take && plentyPick[r] < state.Bank[r]);
                    bool lit = plenty ? plentyPick[r] > 0 : monopolyResource == r;
                    if (GUI.Button(card, GUIContent.none, GUIStyle.none) && can)
                    {
                        if (plenty) plentyPick[r]++; else monopolyResource = r;
                        UiSound.Play(UiSound.Press);
                    }
                    Round(new Rect(card.x - 3, card.y - 3, card.width + 6, card.height + 6), lit ? UITheme.Gold : UITheme.PanelBorder, 8);
                    var old = GUI.color;
                    if (!can && !lit) GUI.color = new Color(1, 1, 1, 0.35f);
                    if (cardArt[r] != null) GUI.DrawTexture(card, cardArt[r], ScaleMode.ScaleAndCrop, true);
                    else Box(card, ResourceColour(r));
                    GUI.color = old;
                    if (plenty && plentyPick[r] > 0)
                    {
                        var badge = new Rect(card.xMax - 20, card.y - 10, 32, 32);
                        Round(badge, UITheme.Gold, 16);
                        Round(badge, UITheme.PanelBorder, 16, 2.5f);
                        Number(badge, "plenty" + r, plentyPick[r], UITheme.Caption, UITheme.Ink);
                    }
                }
                if (plenty && Btn(new Rect(box.x + 396, box.y + 136, 110, 40), "Reset", plentyPick.Sum() > 0)) Array.Clear(plentyPick, 0, plentyPick.Length);
            }
            else
                Text(new Rect(box.x + 22, box.y + 120, 430, 90), blocked ?? "Ready to play.", UITheme.Caption, blocked == null ? UITheme.Positive : UITheme.TextMuted, TextAnchor.UpperLeft, false, false, true);

            bool playable = blocked == null && (!plenty || plentyPick.Sum() == take);
            if (Btn(new Rect(box.xMax - 250, box.yMax - 70, 236, 56), "Play " + DevelopmentNames[devSelected], playable, ButtonKind.Primary))
            {
                var action = GameAction.Of(ActionType.PlayDevelopment, ready);
                if (plenty) action.Cards = (int[])plentyPick.Clone();
                if (monopoly) action.Get = monopolyResource;
                Act(action);
                Array.Clear(plentyPick, 0, plentyPick.Length);
                economyPage = EconomyPageClosed;
            }
        }
    }
}
