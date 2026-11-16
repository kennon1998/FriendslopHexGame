using System.Collections.Generic;
using System.Linq;
using FriendslopHexGame.Core;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// The table show: moments every player watches together. Presentation only; nothing here changes the game.
    /// <para>The robber is one event from start to finish on every screen: a red frame and a ribbon naming who has it,
    /// the piece following that player's hand live, a landing with sparks on the blocked tile, the possible victims
    /// marked on the player strip, the thief's pick shown card by card, and the stolen card revealed (face up only to
    /// the thief and the victim).</para>
    /// <para>Development cards get the same treatment: a bought card leaves the deck for its owner, a played card
    /// flips up in the middle of the table with what it does.</para>
    /// <para>How it travels: small cosmetic "cues" on <see cref="NetSession.SendShow"/>. A player's own cursor
    /// (holding the robber, hovering a card) goes to the host, which relays it; moments that follow an action
    /// (stolen, bought, played) are sent by the host right before the state that contains them.</para>
    /// </summary>
    public sealed partial class OnlineGame
    {
        sealed class ShowCue
        {
            public int Kind, Seat;
            /// <summary>Robber hold: where on the board it is.</summary>
            public float X, Z;
            /// <summary>Steal pick: A victim seat, B hovered card. Stolen: A victim, B card picked. Played: A card kind, B monopoly resource, C cards taken.</summary>
            public int A = -1, B = -1, C;
            /// <summary>Year of Plenty: the resources taken.</summary>
            public int[] Cards;
        }

        const int CueRobberHold = 0, CueRobberLetGo = 1, CueStealPick = 2, CueStolen = 3, CueDevBought = 4, CueDevPlayed = 5;

        // ---- sending and receiving ----

        void OnShow(int seat, string json)
        {
            ShowCue cue;
            try
            {
                cue = JsonConvert.DeserializeObject<ShowCue>(json);
            }
            catch (JsonException)
            {
                return;
            }
            if (cue == null || state == null) return;
            bool cursor = cue.Kind == CueRobberHold || cue.Kind == CueRobberLetGo || cue.Kind == CueStealPick;
            if (net.IsHost)
            {
                // A client may only describe its own cursor, and only while it is the one acting.
                if (!cursor || seat != state.Current) return;
                cue.Seat = seat;
                net.SendShow(JsonConvert.SerializeObject(cue));
            }
            else if (cursor && cue.Seat == mySeat) return;   // my own cursor, relayed back to me
            ApplyCue(cue);
        }

        /// <summary>This player's own cursor, for everyone else to watch.</summary>
        void SendCursor(ShowCue cue)
        {
            cue.Seat = mySeat;
            if (!localTest && net != null) net.SendShow(JsonConvert.SerializeObject(cue));
        }

        /// <summary>Host (or local test): shows a cue here and on every other screen.</summary>
        void Broadcast(ShowCue cue)
        {
            ApplyCue(cue);
            if (!localTest && net != null) net.SendShow(JsonConvert.SerializeObject(cue));
        }

        /// <summary>Host only, before an action is applied: the moment everyone should see if it succeeds.</summary>
        ShowCue MomentFor(int seat, GameAction a)
        {
            var s = engine.State;
            if (a == null || seat < 0 || seat >= s.Players.Count) return null;
            switch (a.Type)
            {
                case ActionType.Steal:
                    return new ShowCue { Kind = CueStolen, Seat = seat, A = a.Target, B = a.Give };
                case ActionType.BuyDevelopment:
                    return new ShowCue { Kind = CueDevBought, Seat = seat };
                case ActionType.PlayDevelopment:
                    var held = s.Players[seat].Development;
                    if (a.Target < 0 || a.Target >= held.Count) return null;
                    var kind = held[a.Target].Kind;
                    var cue = new ShowCue { Kind = CueDevPlayed, Seat = seat, A = (int)kind };
                    if (kind == DevelopmentKind.Monopoly && a.Get >= 0 && a.Get < RulesetConfig.ResourceCount)
                    {
                        cue.B = a.Get;
                        cue.C = s.Players.Where((p, i) => i != seat).Sum(p => p.Cards[a.Get]);
                    }
                    if (kind == DevelopmentKind.YearOfPlenty && a.Cards != null && a.Cards.Length == RulesetConfig.ResourceCount) cue.Cards = (int[])a.Cards.Clone();
                    return cue;
                default:
                    return null;
            }
        }

        /// <summary>How long bots wait after a moment, so they never play over it.</summary>
        static float MomentPause(ShowCue cue) => cue == null ? 0 : cue.Kind == CueStolen ? StealTotal : cue.Kind == CueDevPlayed ? PlayedTotal - 0.3f : cue.Kind == CueDevBought ? 0.9f : 0;

        void ApplyCue(ShowCue cue)
        {
            if (state == null || board == null || cue.Seat < 0 || cue.Seat >= state.Players.Count) return;
            EnsureFeedback();
            float now = Time.time;
            switch (cue.Kind)
            {
                case CueRobberHold:
                    if (!float.IsFinite(cue.X) || !float.IsFinite(cue.Z)) return;
                    heldBy = cue.Seat;
                    heldAt = new Vector3(Mathf.Clamp(cue.X, -12, 12), PlateTop + RobberLift, Mathf.Clamp(cue.Z, -12, 12));
                    heldTime = now;
                    break;
                case CueRobberLetGo:
                    heldBy = -1;
                    break;
                case CueStealPick:
                    watchVictim = cue.A;
                    watchCard = cue.B;
                    break;
                case CueStolen:
                    if (cue.A < 0 || cue.A >= state.Players.Count) return;
                    steal = new StealReveal { Thief = cue.Seat, Victim = cue.A, Start = now, From = stealCardAt };
                    watchVictim = watchCard = -1;
                    Cue(now, popSound);
                    Cue(now + StealRise + 0.15f, thudSound);
                    break;
                case CueDevBought:
                    devShow.Add(new DevMoment { Seat = cue.Seat });
                    if (cue.Seat == mySeat) devHidden++;
                    break;
                case CueDevPlayed:
                    if (cue.A < 0 || cue.A >= DevelopmentNames.Length) return;
                    devShow.Add(new DevMoment { Played = true, Seat = cue.Seat, Card = cue.A, Resource = cue.B, Count = cue.C, Cards = cue.Cards });
                    break;
            }
        }

        // ---- the robber piece, on every screen ----

        const float RobberFlyTime = 0.6f;
        sealed class RobberFly { public Vector3 From, To; public float Start; public int Hex; }

        int seenRobber = -1, heldBy = -1;
        Vector3 robberAt, robberRest, heldAt;
        RobberFly robberFly;
        float heldTime, robberHoverUntil, nextHoldCue, robberGlow;

        /// <summary>Called for every state shown, right after the board put the robber on its hex.</summary>
        void NoteRobber(GameState s)
        {
            var robber = board.Robber;
            if (robber == null) return;
            robberRest = robber.position;
            if (seenRobber < 0) robberAt = robberRest;
            else if (s.Robber != seenRobber)
            {
                // It travels from wherever it is visibly held to its new tile.
                robberFly = new RobberFly { From = robberAt, To = robberRest, Start = Time.time, Hex = s.Robber };
                heldBy = -1;
                robberHoverUntil = 0;
            }
            seenRobber = s.Robber;
            robber.position = robberAt;
            if (s.Phase != Phase.StealCard) watchVictim = watchCard = sentVictim = sentCard = -1;
            else if (!MyTurn) economyPage = EconomyPageClosed;   // the steal is shown where the panel would be
        }

        void UpdateRobberShow()
        {
            var robber = board.Robber;
            if (robber == null) return;
            float now = Time.time;
            if (draggingRobber)
            {
                // My own drag: the grab code moves the piece; tell the others where it is about 12 times a second.
                robberAt = robber.position;
                if (reach >= 1 && now >= nextHoldCue)
                {
                    nextHoldCue = now + 0.08f;
                    SendCursor(new ShowCue { Kind = CueRobberHold, X = robberAt.x, Z = robberAt.z });
                }
                return;
            }
            if (robberFly != null)
            {
                float k = (now - robberFly.Start) / RobberFlyTime;
                if (k >= 1)
                {
                    robberAt = robberFly.To;
                    int hex = robberFly.Hex;
                    robberFly = null;
                    RobberLanded(hex);
                }
                else
                {
                    float arc = Mathf.Min(1.1f, 0.2f + 0.3f * Vector3.Distance(robberFly.From, robberFly.To));
                    robberAt = Vector3.Lerp(robberFly.From, robberFly.To, Mathf.SmoothStep(0, 1, k)) + Vector3.up * (arc * Mathf.Sin(Mathf.PI * k));
                }
            }
            else
            {
                // Follow the mover's hand while they hold it; otherwise settle on the tile.
                bool held = heldBy >= 0 && heldBy == state.Current && state.Phase == Phase.MoveRobber && now - heldTime < 1.2f;
                var target = held ? heldAt : now < robberHoverUntil ? robberAt : robberRest;
                robberAt = Vector3.Lerp(robberAt, target, 1 - Mathf.Exp(-(held ? 16f : 10f) * Time.deltaTime));
                if ((robberAt - target).sqrMagnitude < 1e-6f) robberAt = target;
            }
            robber.position = robberAt;
        }

        void RobberLanded(int hex)
        {
            EnsureFeedback();
            var topo = state.Topo();
            if (hex < 0 || hex >= topo.Hexes.Count) return;
            var centre = BoardView.Pos(topo.Hexes[hex].X, topo.Hexes[hex].Z);
            fx.Outline(centre, 0, Blocked);
            fx.Burst(centre + Vector3.up * 0.35f, 0, Blocked, 16);
            fx.Shake(board.Robber, 0.02f);
            Cue(Time.time, thudSound);
            floaters.Add(new Floater { Text = "BLOCKED", At = WorldToGui(centre + Vector3.up * 0.9f), Start = Time.time, Colour = UITheme.Negative });
        }

        // ---- the steal: the thief's picker, and everyone else watching it ----

        /// <summary>What the acting player's picker shows, as told by their cues (-1 = nothing yet).</summary>
        int watchVictim = -1, watchCard = -1;
        /// <summary>The last pick this screen told the others about.</summary>
        int sentVictim = -1, sentCard = -1;
        /// <summary>Where the picked card sits on screen, so the reveal starts from it.</summary>
        Vector2 stealCardAt = new Vector2(800, 330);

        /// <summary>The opponent currently picked in the steal (by me, or by the thief I am watching).</summary>
        int StealTarget(List<int> victims)
        {
            int from = MyTurn ? stealFrom : watchVictim;
            return victims.Contains(from) ? from : victims.Count == 1 ? victims[0] : -1;
        }

        /// <summary>
        /// The steal picker. For the thief (<paramref name="mine"/>) it is clickable: choose an opponent on the robber's
        /// hex, then one of their face-down cards. Everyone else sees the same panel driven by the thief's cursor.
        /// </summary>
        void DrawSteal(float w, bool mine)
        {
            int thief = state.Current;
            var victims = Rules.StealVictims(state, thief);
            if (victims.Count == 0) return;
            if (mine && !victims.Contains(stealFrom)) stealFrom = victims.Count == 1 ? victims[0] : -1;
            int from = StealTarget(victims);
            var r = new Rect(w / 2 - 380, 110, 760, from < 0 ? 210 : victims.Count > 1 ? 440 : 300);
            if (mine) Hud(r); else PanelBox(r);
            Round(r, Blocked, UITheme.RadiusPanel, 4);

            string thiefName = state.Players[thief].Name;
            string heading = mine ? (from < 0 ? "Who do you steal from?" : $"Pick one of {state.Players[from].Name}'s cards")
                : from < 0 ? $"{thiefName} is choosing who to rob"
                : from == mySeat ? $"{thiefName} is picking one of YOUR cards!"
                : $"{thiefName} is picking one of {state.Players[from].Name}'s cards";
            Text(new Rect(r.x + 20, r.y + 10, r.width - 40, 40), heading, FitSize(heading, 28, r.width - 60, true, 18),
                !mine && from == mySeat ? UITheme.Negative : UITheme.Text, TextAnchor.MiddleCenter, false, true);

            // Opponent choice (shown whenever more than one player can be robbed)
            if (victims.Count > 1)
            {
                float bw = Mathf.Min(220, (r.width - 40 - 12 * (victims.Count - 1)) / victims.Count);
                float bx = r.center.x - (bw * victims.Count + 12 * (victims.Count - 1)) / 2;
                for (int i = 0; i < victims.Count; i++)
                {
                    int v = victims[i];
                    var b = new Rect(bx + i * (bw + 12), r.y + 56, bw, 120);
                    Round(b, v == from ? new Color(1, 1, 1, 0.22f) : new Color(0, 0, 0, 0.35f), UITheme.RadiusSmall);
                    if (v == from) Round(b, UITheme.Gold, UITheme.RadiusSmall, 3.5f);
                    Round(new Rect(b.x + 8, b.y + 4, b.width - 16, 6), PieceSets.Colours[state.Players[v].PieceSet], 3);
                    string name = state.Players[v].Name + (v == mySeat ? " (you)" : "");
                    Text(new Rect(b.x + 6, b.y + 12, b.width - 12, 30), name, FitSize(name, UITheme.Body, b.width - 16, false, 16), UITheme.Text, TextAnchor.MiddleCenter);
                    DrawCardBacks(new Rect(b.center.x - 37, b.y + 44, 74, 54), state.Players[v].CardCount);
                    if (mine && GUI.Button(b, GUIContent.none, GUIStyle.none)) { stealFrom = v; UiSound.Play(UiSound.Press); }
                }
            }

            int hovered = -1;
            if (from >= 0)
            {
                // Their hand, face down and fanned out; the card under the thief's cursor lifts.
                int count = state.Players[from].CardCount;
                const float cw = 96, ch = 150;
                var area = new Rect(r.x + 30, r.y + (victims.Count > 1 ? 196 : 70), r.width - 60, 220);
                float step = count > 1 ? Mathf.Min(70, (area.width - cw) / (count - 1)) : 0;
                float start = area.center.x - (cw + step * (count - 1)) / 2;
                var back = ModelKit.Instance != null ? ModelKit.Instance.CardBack : null;
                var mouse = Mouse.current;
                Vector2 pointer = mouse == null ? new Vector2(-9999, -9999) : PointerToGui(mouse.position.ReadValue().x, mouse.position.ReadValue().y);
                var rects = new Rect[count];
                var angles = new float[count];
                for (int i = 0; i < count; i++)
                {
                    float fan = count == 1 ? 0 : 2f * i / (count - 1) - 1;
                    rects[i] = new Rect(start + step * i, area.y + 20 + 16 * fan * fan, cw, ch);
                    angles[i] = fan * 10;
                    Vector2 local = (Vector2)(Quaternion.Euler(0, 0, -angles[i]) * (Vector3)(pointer - rects[i].center)) + rects[i].center;
                    if (mine && rects[i].Contains(local)) hovered = i;
                }
                if (!mine) hovered = watchCard >= 0 && watchCard < count ? watchCard : -1;
                stealCardAt = hovered >= 0 ? rects[hovered].center + new Vector2(0, -26) : area.center;
                var matrix = GUI.matrix;
                for (int i = 0; i < count; i++)
                {
                    var card = rects[i];
                    float angle = angles[i];
                    if (i == hovered) { card.y -= 26; angle = 0; }
                    RotateGui(angle, card.center);
                    Box(new Rect(card.x + 4, card.y + 5, card.width, card.height), new Color(0, 0, 0, 0.35f));
                    if (back != null) GUI.DrawTexture(card, back, ScaleMode.StretchToFill);
                    else Box(card, new Color(0.62f, 0.22f, 0.12f));
                    GUI.matrix = matrix;
                }
                if (!mine && hovered >= 0)
                {
                    // The thief's cursor: a marker in their colour under the card they are on.
                    var mark = new Rect(rects[hovered].center.x - 11, rects[hovered].yMax - 12, 22, 22);
                    RotateGui(45, mark.center);
                    Box(new Rect(mark.x - 3, mark.y - 3, mark.width + 6, mark.height + 6), UITheme.PanelBorder);
                    Box(mark, PieceSets.Colours[state.Players[thief].PieceSet]);
                    GUI.matrix = matrix;
                }
                if (mine && hovered >= 0 && Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    Event.current.Use();
                    Act(new GameAction { Type = ActionType.Steal, Target = from, Give = hovered });
                    stealFrom = -1;
                    return;
                }
            }
            // Tell the table what I am pointing at, whenever it changes.
            if (mine && Event.current.type == EventType.Repaint && (from != sentVictim || hovered != sentCard))
            {
                sentVictim = from;
                sentCard = hovered;
                SendCursor(new ShowCue { Kind = CueStealPick, A = from, B = hovered });
            }
        }

        // ---- the reveal: the stolen card goes from victim to thief ----

        const float StealRise = 0.4f, StealHold = 1.15f, StealFly = 0.6f, StealTotal = StealRise + StealHold + StealFly;

        sealed class StealReveal
        {
            public int Thief, Victim, Resource = -1;
            public float Start;
            public Vector2 From;
            /// <summary>I am the thief and the card is kept out of my hand until it lands.</summary>
            public bool HeldBack;
        }

        StealReveal steal;

        /// <summary>
        /// Called with what changed in my hand when the state after a steal arrives. Only the thief and the victim learn
        /// which card it was; the thief's copy travels with the reveal instead of coming from the bank.
        /// </summary>
        void ClaimStolenCard(int[] mine, int[] myOwed)
        {
            if (steal == null || steal.Resource >= 0 || mine == null) return;
            if (mySeat == steal.Thief)
            {
                for (int r = 0; r < myOwed.Length; r++)
                {
                    if (myOwed[r] <= 0) continue;
                    steal.Resource = r;
                    steal.HeldBack = true;
                    myOwed[r]--;
                    inFlight[r]++;
                    break;
                }
            }
            else if (mySeat == steal.Victim && seenCards != null)
                for (int r = 0; r < mine.Length; r++)
                    if (mine[r] < seenCards[r]) { steal.Resource = r; break; }
        }

        void UpdateMoments()
        {
            float now = Time.time;
            if (steal != null && now - steal.Start >= StealTotal)
            {
                var hand = new Vector2(296, RefHeight - 145);
                if (steal.HeldBack)
                {
                    inFlight[steal.Resource] = Mathf.Max(0, inFlight[steal.Resource] - 1);
                    floaters.Add(new Floater { Text = "+1 " + Engine.ResourceNames[steal.Resource], At = hand, Start = now, Colour = UITheme.Positive });
                }
                else if (steal.Victim == mySeat && steal.Resource >= 0)
                    floaters.Add(new Floater { Text = "-1 " + Engine.ResourceNames[steal.Resource], At = hand, Start = now, Colour = UITheme.Negative });
                if (steal.Thief != mySeat && steal.Thief < rowFlash.Length) rowFlash[steal.Thief] = now;
                steal = null;
            }
            if (devShow.Count == 0) return;
            var moment = devShow[0];
            if (moment.Start < 0)
            {
                moment.Start = now;
                if (moment.Played) UiSound.Play(UiSound.Stinger);
                else Cue(now, popSound);
            }
            if (now - moment.Start < moment.Total(mySeat)) return;
            if (!moment.Played)
            {
                if (moment.Seat == mySeat) devHidden = Mathf.Max(0, devHidden - 1);
                else if (moment.Seat < rowFlash.Length) rowFlash[moment.Seat] = now;
            }
            devShow.RemoveAt(0);
        }

        void DrawStealReveal(float w)
        {
            if (steal == null) return;
            float t = Time.time - steal.Start;
            if (t < 0 || t >= StealTotal) return;
            EnsureCardArtLoaded();
            bool thief = steal.Thief == mySeat, victim = steal.Victim == mySeat;
            var centre = new Vector2(w / 2, 320);
            Vector2 to = thief ? new Vector2(296, RefHeight - 75) : PlayerCard(steal.Thief).center;
            Vector2 at;
            float scale, angle = 0;
            if (t < StealRise)
            {
                float k = UITheme.OutCubic(t / StealRise);
                at = Vector2.Lerp(steal.From, centre, k);
                scale = Mathf.Lerp(0.8f, 1.3f, k);
            }
            else if (t < StealRise + StealHold)
            {
                at = centre + new Vector2(0, -4f * Mathf.Sin((t - StealRise) * 3f));
                scale = 1.3f;
            }
            else
            {
                float k = Mathf.SmoothStep(0, 1, (t - StealRise - StealHold) / StealFly);
                var control = (centre + to) / 2 + new Vector2(0, thief ? 120 : -60);
                at = (1 - k) * (1 - k) * centre + 2 * (1 - k) * k * control + k * k * to;
                scale = Mathf.Lerp(1.3f, thief ? 1f : 0.22f, k);
                angle = 12f * Mathf.Sin(k * Mathf.PI) * (to.x < centre.x ? -1 : 1);
            }
            // The thief and the victim see the card turn over; everyone else only ever sees its back.
            float turn = steal.Resource >= 0 ? Mathf.Clamp01((t - StealRise - 0.05f) / 0.3f) : 0;
            bool face = turn > 0.5f;
            float squeeze = Mathf.Max(0.04f, Mathf.Abs(Mathf.Cos(turn * Mathf.PI)));
            float cw = CardWidth * scale * squeeze, ch = CardHeight * scale;
            var rect = new Rect(at.x - cw / 2, at.y - ch / 2, cw, ch);
            var matrix = GUI.matrix;
            RotateGui(angle, rect.center);
            Box(new Rect(rect.x + 5 * scale, rect.y + 7 * scale, rect.width, rect.height), new Color(0, 0, 0, 0.35f));
            if (face)
            {
                float edge = 4 * scale;
                Box(rect, Color.white);
                var inner = new Rect(rect.x + edge * squeeze, rect.y + edge, rect.width - 2 * edge * squeeze, rect.height - 2 * edge);
                Box(inner, ResourceColour(steal.Resource));
                if (cardArt[steal.Resource] != null) GUI.DrawTexture(inner, cardArt[steal.Resource], ScaleMode.StretchToFill, true);
            }
            else
            {
                var back = ModelKit.Instance != null ? ModelKit.Instance.CardBack : null;
                if (back != null) GUI.DrawTexture(rect, back, ScaleMode.StretchToFill);
                else Box(rect, new Color(0.62f, 0.22f, 0.12f));
            }
            GUI.matrix = matrix;

            float alpha = Mathf.Clamp01(t / 0.2f) * Mathf.Clamp01((StealRise + StealHold + 0.25f - t) / 0.25f);
            if (alpha <= 0) return;
            string thiefName = state.Players[steal.Thief].Name, victimName = state.Players[steal.Victim].Name;
            string what = steal.Resource >= 0 ? Engine.ResourceNames[steal.Resource] : "a card";
            string line = thief ? $"You stole {what} from {victimName}" : victim ? $"{thiefName} stole your {what}!" : $"{thiefName} stole a card from {victimName}";
            var plate = new Rect(w / 2 - 330, centre.y + CardHeight * 0.65f + 22, 660, 58);
            PanelBox(plate, alpha);
            Round(plate, Fade(thief ? UITheme.Positive : Blocked, alpha), UITheme.RadiusPanel, 4);
            Text(plate, line, FitSize(line, UITheme.Label, 620, true, 18), Fade(victim ? UITheme.Negative : UITheme.Text, alpha), TextAnchor.MiddleCenter, false, true);
        }

        // ---- what everyone sees while the robber is out ----

        void DrawRobberEvent(float w)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool moving = state.Phase == Phase.MoveRobber, stealing = state.Phase == Phase.StealCard;
            robberGlow = Mathf.MoveTowards(robberGlow, moving || stealing || steal != null ? 1 : 0, Time.unscaledDeltaTime * 4f);
            if (robberGlow <= 0) return;
            float pulse = UITheme.ReduceMotion ? 0.7f : 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
            Round(new Rect(0, 0, w, RefHeight), Fade(Blocked, robberGlow * (0.3f + 0.35f * pulse)), 0, 10);

            int mover = state.Current;
            var colour = PieceSets.Colours[state.Players[mover].PieceSet];
            if (moving)
            {
                string line = MyTurn ? "Drag the robber onto a tile" : state.Players[mover].Name + " is moving the robber";
                var ribbon = new Rect(w / 2 - 300, 244, 600, 58);
                PanelBox(ribbon, robberGlow);
                Round(ribbon, Fade(Blocked, robberGlow), UITheme.RadiusPanel, 4);
                Badge(new Rect(ribbon.x + 16, ribbon.y + 14, 30, 30), colour);
                Text(new Rect(ribbon.x + 56, ribbon.y, ribbon.width - 72, ribbon.height), line, FitSize(line, UITheme.Label, ribbon.width - 80, true, 18), Fade(UITheme.Text, robberGlow), TextAnchor.MiddleLeft, false, true);

                // Whose hand it is in, for everyone watching.
                if (!MyTurn && rig != null && (robberFly != null || heldBy == mover && Time.time - heldTime < 1.2f))
                {
                    var at = WorldToGui(robberAt + Vector3.up * 0.85f);
                    string name = state.Players[mover].Name;
                    float width = Mathf.Max(90, name.Length * 15 + 36);
                    Chip(new Rect(at.x - width / 2, at.y - 34, width, 30), name, colour, UITheme.Ink);
                }
            }
            if (!stealing) return;
            // On the player strip: everyone the thief could rob, and who they have picked.
            var victims = Rules.StealVictims(state, mover);
            int target = StealTarget(victims);
            foreach (int v in victims)
            {
                var card = PlayerCard(v);
                bool picked = v == target;
                Round(new Rect(card.x - 3, card.y - 3, card.width + 6, card.height + 6), Fade(Blocked, picked ? 0.6f + 0.4f * pulse : 0.7f), UITheme.RadiusPanel + 2, picked ? 6 : 3);
                if (picked) Chip(new Rect(card.center.x - 52, card.yMax - 10, 104, 26), "TARGET", Blocked, UITheme.Text);
            }
        }

        // ---- development cards: bought and played in front of everyone ----

        const float PlayedTotal = 2.9f;

        sealed class DevMoment
        {
            public bool Played;
            /// <summary>Card kind, or -1 while a bought card is still face down (only its buyer ever learns it).</summary>
            public int Seat, Card = -1, Resource = -1, Count;
            public int[] Cards;
            public float Start = -1;

            public float Total(int viewer) => Played ? PlayedTotal : Seat == viewer ? 2.4f : 1.1f;
        }

        readonly List<DevMoment> devShow = new List<DevMoment>();
        /// <summary>My newest cards still on their way from the deck; the hand leaves them out until they land.</summary>
        int devHidden, seenDevCount = -1;

        /// <summary>Called for every state shown: gives my freshly bought cards their faces.</summary>
        void NoteDevCards(GameState s)
        {
            int have = mySeat >= 0 && mySeat < s.Players.Count ? s.Players[mySeat].Development.Count : 0;
            if (seenDevCount >= 0 && have > seenDevCount)
            {
                int next = seenDevCount;
                foreach (var moment in devShow)
                    if (!moment.Played && moment.Seat == mySeat && moment.Card < 0 && next < have)
                        moment.Card = (int)s.Players[mySeat].Development[next++].Kind;
            }
            seenDevCount = have;
            if (devShow.Count == 0) devHidden = 0;
        }

        static string PlayedEffect(DevMoment m, GameState s)
        {
            switch ((DevelopmentKind)m.Card)
            {
                case DevelopmentKind.Knight:
                    int knights = s.Players[m.Seat].KnightsPlayed;
                    return "Moves the robber and steals a card   ·   " + knights + (knights == 1 ? " knight played" : " knights played");
                case DevelopmentKind.RoadBuilding: return "Builds 2 roads for free";
                case DevelopmentKind.VictoryPoint: return "+1 victory point";
                case DevelopmentKind.YearOfPlenty:
                    return m.Cards != null && m.Cards.Length == RulesetConfig.ResourceCount && m.Cards.Sum() > 0 ? "Takes " + Bundle(m.Cards) + " from the bank" : "Takes 2 cards from the bank";
                case DevelopmentKind.Monopoly:
                    return m.Resource >= 0 && m.Resource < RulesetConfig.ResourceCount
                        ? $"Takes every {Engine.ResourceNames[m.Resource]} card: {m.Count} taken" : "Takes every card of one resource";
                default: return "";
            }
        }

        void DrawDevMoment(float w)
        {
            if (devShow.Count == 0 || Event.current.type != EventType.Repaint) return;
            var m = devShow[0];
            if (m.Start < 0) return;
            float t = Time.time - m.Start, total = m.Total(mySeat);
            if (t >= total) return;
            bool mine = m.Seat == mySeat;
            var seatCard = PlayerCard(m.Seat);
            var hand = new Vector2(120, RefHeight - 235);   // the development row above the hand
            var centre = new Vector2(w / 2, 330);
            string who = mine ? "You" : state.Players[m.Seat].Name;
            var colour = PieceSets.Colours[state.Players[m.Seat].PieceSet];

            if (!m.Played && !mine)
            {
                // Someone else bought: a face-down card leaves the deck for their place on the strip.
                float k = Mathf.SmoothStep(0, 1, t / total);
                var from = new Vector2(UITheme.Margin + 150, 250);
                var to = seatCard.center;
                var control = (from + to) / 2 + new Vector2(0, 90);
                var at = (1 - k) * (1 - k) * from + 2 * (1 - k) * k * control + k * k * to;
                float size = Mathf.Lerp(0.55f, 0.22f, k) * Mathf.Min(1, t / 0.12f);
                DrawDevCard(new Rect(at.x - CardWidth * size / 2, at.y - CardHeight * size / 2, CardWidth * size, CardHeight * size), -1, 12f * Mathf.Sin(k * Mathf.PI));
                return;
            }

            const float Rise = 0.45f, Leave = 0.6f;
            float hold = total - Leave;
            Vector2 start = m.Played ? (mine ? hand : seatCard.center) : new Vector2(UITheme.Margin + 150, 250);
            Vector2 pos;
            float scale, alpha = 1, band;
            if (t < Rise)
            {
                float k = UITheme.OutCubic(t / Rise);
                pos = Vector2.Lerp(start, centre, k);
                scale = Mathf.Lerp(0.3f, 1.7f, UITheme.ReduceMotion ? k : UITheme.OutBack(t / Rise));
                band = k;
            }
            else if (t < hold)
            {
                pos = centre;
                scale = 1.7f;
                band = 1;
            }
            else
            {
                float k = (t - hold) / Leave;
                band = 1 - k;
                if (m.Played)
                {
                    // A played card is spent: it lifts away and fades.
                    pos = centre + new Vector2(0, -60 * k * k);
                    scale = 1.7f + 0.2f * k;
                    alpha = 1 - k;
                }
                else
                {
                    // A bought card drops into my hand.
                    float e = Mathf.SmoothStep(0, 1, k);
                    pos = Vector2.Lerp(centre, hand, e);
                    scale = Mathf.Lerp(1.7f, 1f, e);
                }
            }
            Box(new Rect(0, centre.y - 210, w, 420), new Color(0, 0, 0, 0.5f * band));
            Box(new Rect(0, centre.y - 210, w, 4), Fade(colour, 0.9f * band));
            Box(new Rect(0, centre.y + 206, w, 4), Fade(colour, 0.9f * band));

            // It arrives face down and turns over (a bought card only once its face is known, and only for its buyer).
            float turn = m.Card >= 0 ? Mathf.Clamp01((t - 0.2f) / 0.35f) : 0;
            float squeeze = Mathf.Max(0.04f, Mathf.Abs(Mathf.Cos(turn * Mathf.PI)));
            float cw = CardWidth * scale * squeeze, ch = CardHeight * scale;
            DrawDevCard(new Rect(pos.x - cw / 2, pos.y - ch / 2, cw, ch), turn > 0.5f ? m.Card : -1, 0, alpha);

            float text = band * Mathf.Clamp01((t - 0.35f) / 0.2f);
            if (text <= 0) return;
            string title = m.Card >= 0 ? DevelopmentNames[m.Card].ToUpperInvariant() : "DEVELOPMENT CARD";
            string lead = m.Played ? (mine ? "You play" : who + " plays") : "You drew";
            string effect = m.Played ? PlayedEffect(m, state) : m.Card >= 0 ? DevelopmentRules[m.Card] : "";
            // Who, the card's name and what it does, beside the card.
            float left = centre.x + CardWidth * 0.85f + 40, width = Mathf.Max(260, Mathf.Min(520, w - left - 30)), top = centre.y - 110;
            Badge(new Rect(left, top + 5, 28, 28), Fade(colour, text));
            Text(new Rect(left + 38, top, width - 38, 38), lead, UITheme.Label, Fade(UITheme.Text, text), TextAnchor.MiddleLeft, true);
            Text(new Rect(left, top + 44, width, 76), title, FitSize(title, 60, width - 10, true, 30), Fade(UITheme.Gold, text), TextAnchor.MiddleLeft, true, true);
            Text(new Rect(left, top + 128, width, 90), effect, UITheme.Body, Fade(UITheme.Text, text), TextAnchor.UpperLeft, true, false, true);
        }
    }
}
