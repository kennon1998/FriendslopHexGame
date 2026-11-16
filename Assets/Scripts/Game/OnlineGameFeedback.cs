using System.Collections.Generic;
using FriendslopHexGame.Core;
using UnityEngine;
using static FriendslopHexGame.Game.Ui;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Roll and resource feedback. Presentation only: it watches the states this screen is shown and never changes them.
    /// When the dice land, the hexes with the rolled number light up (outline, hopping token, sparks), a banner shows
    /// the number and what you collected, and a card pops out of each producing settlement or city and flies to its
    /// owner: into your hand, or to the other player's row. Cards gained any other way (setup, trades, steals) fly in
    /// from the bank at the top of the screen. A card only joins the fanned hand once it lands.
    /// </summary>
    public sealed partial class OnlineGame
    {
        sealed class FlyCard
        {
            public int Resource, Seat, Slot;
            public Vector3 World;
            public bool FromBank;
            public float Start;
        }

        sealed class Floater
        {
            public string Text;
            public Vector2 At;
            public float Start;
            public Color Colour;
        }

        const float PopTime = 0.3f, HoldTime = 0.3f, FlyTime = 0.8f, CardGap = 0.13f, HexGap = 0.2f;
        const float BannerTime = 3.4f, FloaterTime = 0.9f, RowFlashTime = 0.5f, PopScale = 0.62f, CardWidth = 122, CardHeight = 176;
        static readonly Color Gold = new Color(1f, 0.80f, 0.22f), Blocked = new Color(0.86f, 0.20f, 0.14f);

        readonly List<FlyCard> flying = new List<FlyCard>();
        readonly List<Floater> floaters = new List<Floater>();
        readonly List<(float at, AudioClip clip)> cues = new List<(float, AudioClip)>();
        /// <summary>My cards that are still on their way, per resource; the hand leaves them out until they land.</summary>
        readonly int[] inFlight = new int[RulesetConfig.ResourceCount];
        /// <summary>Hand sizes and my own cards as of the last state shown, to see what changed.</summary>
        int[] seenCounts, seenCards;
        float[] rowFlash = new float[0];
        BoardFx fx;
        AudioSource fxAudio;
        AudioClip[] chimes, plucks;
        AudioClip popSound, thudSound;
        int pluckIndex, flySlot;
        float lastPluck, bannerStart = -100f;
        int bannerTotal;
        string bannerText;

        int HandShown(PlayerState player, int resource) => Mathf.Max(0, player.Cards[resource] - inFlight[resource]);

        void EnsureFeedback()
        {
            if (fx != null) return;
            fx = board.gameObject.AddComponent<BoardFx>();
            fxAudio = board.gameObject.AddComponent<AudioSource>();
            fxAudio.playOnAwake = false;
            fxAudio.spatialBlend = 0;
            if (FindAnyObjectByType<AudioListener>() == null) rig.gameObject.AddComponent<AudioListener>();
            // Soft generated tones, so no audio files are needed: a bell per hex hit, a rising pluck per card landing.
            chimes = new[] { Tone("Chime C", 0.9f, 5f, 1046.5f), Tone("Chime E", 0.9f, 5f, 1318.5f), Tone("Chime G", 0.9f, 5f, 1568f) };
            plucks = new[] { Tone("Pluck 1", 0.25f, 14f, 784f), Tone("Pluck 2", 0.25f, 14f, 880f), Tone("Pluck 3", 0.25f, 14f, 988f), Tone("Pluck 4", 0.25f, 14f, 1175f), Tone("Pluck 5", 0.25f, 14f, 1319f) };
            popSound = Tone("Pop", 0.09f, 30f, 520f);
            thudSound = Tone("Thud", 0.35f, 12f, 140f);
        }

        /// <summary>A decaying sine with two quiet overtones.</summary>
        static AudioClip Tone(string name, float seconds, float decay, float frequency)
        {
            const int Rate = 44100;
            int count = Mathf.CeilToInt(Rate * seconds);
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float envelope = Mathf.Exp(-decay * t) * Mathf.Min(1, t / 0.004f) * Mathf.Min(1, (seconds - t) / 0.01f);
                float phase = 2 * Mathf.PI * frequency * t;
                data[i] = 0.5f * envelope * (Mathf.Sin(phase) + 0.3f * Mathf.Sin(2 * phase) + 0.1f * Mathf.Sin(3 * phase));
            }
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Cue(float at, AudioClip clip) => cues.Add((at, clip));

        /// <summary>Called for every state shown: starts feedback for whatever was gained since the previous one.</summary>
        void NoteGains(GameState s, bool rolled)
        {
            int n = s.Players.Count;
            var counts = new int[n];
            for (int p = 0; p < n; p++) counts[p] = s.Players[p].CardCount;
            int[] mine = mySeat >= 0 && mySeat < n ? (int[])s.Players[mySeat].Cards.Clone() : null;

            // The first state (new game or rejoin) only sets the baseline.
            if (seenCounts != null && seenCounts.Length == n)
            {
                EnsureFeedback();
                if (rowFlash.Length != n) rowFlash = new float[n];
                var owed = new int[n];
                for (int p = 0; p < n; p++) owed[p] = Mathf.Max(0, counts[p] - seenCounts[p]);
                var myOwed = new int[RulesetConfig.ResourceCount];
                if (mine != null && seenCards != null)
                    for (int r = 0; r < myOwed.Length; r++) myOwed[r] = Mathf.Max(0, mine[r] - seenCards[r]);

                float start = Time.time + (rolled ? dice.Duration + 0.15f : 0f);   // wait for the dice to come to rest
                if (rolled) RollFeedback(s, start, owed, myOwed);
                // A stolen card travels with the steal reveal, not from the bank.
                ClaimStolenCard(mine, myOwed);
                // Whatever else I gained (setup, trades, development cards) comes from the bank.
                float at = start + (rolled ? 0.5f : 0f);
                for (int r = 0; r < myOwed.Length; r++)
                    for (int k = 0; k < myOwed[r]; k++, at += CardGap) Fly(r, mySeat, Vector3.zero, true, at);
            }
            seenCounts = counts;
            seenCards = mine;
        }

        /// <summary>
        /// Lights up the hexes with the rolled number and sends a card from each producing building to its owner.
        /// The cards mirror the board (as the rules produce), capped by what each hand really gained, so a bank
        /// shortage never shows cards that were not dealt.
        /// </summary>
        void RollFeedback(GameState s, float start, int[] owed, int[] myOwed)
        {
            int total = s.DiceTotal;
            bannerTotal = total;
            bannerStart = start;
            if (total == 7)
            {
                bannerText = "The robber strikes!";
                fx.Shake(board.Robber, start - Time.time);
                Cue(start, thudSound);
                return;
            }

            var topo = s.Topo();
            var collected = new int[RulesetConfig.ResourceCount];
            bool anyone = false, blocked = false;
            int hit = 0;
            for (int h = 0; h < topo.Hexes.Count; h++)
            {
                if (s.HexToken[h] != total) continue;
                var hex = topo.Hexes[h];
                var centre = BoardView.Pos(hex.X, hex.Z);
                float at = start + hit * HexGap, delay = at - Time.time;
                if (h == s.Robber)
                {
                    fx.Outline(centre, delay, Blocked);
                    fx.Shake(board.Robber, delay);
                    Cue(at, thudSound);
                    blocked = true;
                    hit++;
                    continue;
                }
                fx.Outline(centre, delay, Gold);
                fx.Hop(board.Token(h), delay);
                fx.Burst(centre + Vector3.up * 0.4f, delay + 0.1f, Gold);
                Cue(at, chimes[hit % chimes.Length]);
                hit++;
                if (!(RulesetConfig.Produces((Core.Terrain)s.HexTerrain[h]) is Resource produced)) continue;
                int r = (int)produced;
                float cardAt = at + 0.35f;
                foreach (int v in hex.Vertices)
                {
                    int p = s.VertexOwner[v];
                    if (p < 0) continue;
                    var vertex = topo.Vertices[v];
                    var world = BoardView.Pos(vertex.X, vertex.Z, 0.45f);
                    for (int k = 0; k < s.VertexLevel[v]; k++)
                    {
                        if (p == mySeat ? myOwed[r] <= 0 : owed[p] <= 0) break;
                        if (p == mySeat) { myOwed[r]--; collected[r]++; }
                        owed[p]--;
                        if (k == 0) fx.Punch(board.Building(v), cardAt - Time.time);
                        Fly(r, p, world, false, cardAt);
                        cardAt += CardGap;
                        anyone = true;
                    }
                }
            }

            var parts = new List<string>();
            for (int r = 0; r < collected.Length; r++)
                if (collected[r] > 0) parts.Add($"{collected[r]} {Engine.ResourceNames[r]}");
            bannerText = parts.Count > 0 ? "You collect " + string.Join(" + ", parts)
                : anyone ? "Nothing for you this roll"
                : blocked ? "The robber blocks it"
                : "Nobody collects";
        }

        void Fly(int resource, int seat, Vector3 world, bool fromBank, float at)
        {
            flying.Add(new FlyCard { Resource = resource, Seat = seat, World = world, FromBank = fromBank, Start = at, Slot = flySlot++ });
            if (seat == mySeat) inFlight[resource]++;
            Cue(at, popSound);
        }

        void UpdateFeedback()
        {
            float now = Time.time;
            for (int i = cues.Count - 1; i >= 0; i--)
            {
                if (cues[i].at > now) continue;
                if (fxAudio != null && cues[i].clip != null) fxAudio.PlayOneShot(cues[i].clip, GameSettings.EffectsVolume * 0.4f);
                cues.RemoveAt(i);
            }
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var card = flying[i];
                if (now < card.Start + PopTime + HoldTime + FlyTime) continue;
                flying.RemoveAt(i);
                if (card.Seat == mySeat)
                {
                    inFlight[card.Resource] = Mathf.Max(0, inFlight[card.Resource] - 1);
                    floaters.Add(new Floater { Text = "+1 " + Engine.ResourceNames[card.Resource], At = Destination(card) + new Vector2(0, -70), Start = now, Colour = Color.Lerp(ResourceColour(card.Resource), Color.white, 0.35f) });
                    // Each card landing in a run plays the next note up.
                    pluckIndex = now - lastPluck < 0.6f ? Mathf.Min(pluckIndex + 1, plucks.Length - 1) : 0;
                    lastPluck = now;
                    if (fxAudio != null) fxAudio.PlayOneShot(plucks[pluckIndex], GameSettings.EffectsVolume * 0.45f);
                }
                else if (card.Seat >= 0 && card.Seat < rowFlash.Length) rowFlash[card.Seat] = now;
            }
            floaters.RemoveAll(f => now - f.Start > FloaterTime);
        }

        Vector2 WorldToGui(Vector3 world)
        {
            var sp = rig.Camera.WorldToScreenPoint(world);
            return ToGui(new Vector2(sp.x, Screen.height - sp.y));
        }

        /// <summary>Where a card ends up: my fanned hand (bottom left), or the other player's card backs in the player list.</summary>
        Vector2 Destination(FlyCard card) => card.Seat == mySeat
            ? new Vector2(296 + (card.Resource - 2) * 30, RefHeight - 75)
            : new Vector2(PlayerCard(card.Seat).xMax - 58, PlayerCard(card.Seat).y + 58);

        static float EaseOutBack(float k)
        {
            const float C1 = 1.70158f, C3 = C1 + 1;
            k = Mathf.Clamp01(k) - 1;
            return 1 + C3 * k * k * k + C1 * k * k;
        }

        static Color Fade(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);

        void DrawFeedback(float w)
        {
            if (Event.current.type != EventType.Repaint) return;
            float now = Time.time;

            for (int p = 0; p < rowFlash.Length; p++)
            {
                float k = (now - rowFlash[p]) / RowFlashTime;
                if (rowFlash[p] > 0 && k < 1) Round(PlayerCard(p), new Color(1, 1, 1, 0.35f * (1 - k)), UITheme.RadiusPanel);
            }

            float since = now - bannerStart;
            if (since >= 0 && since < BannerTime)
            {
                float alpha = Mathf.Clamp01(since / 0.15f) * Mathf.Clamp01((BannerTime - since) / 0.4f);
                float punch = 1 + 0.45f * Mathf.Exp(-7f * since) * Mathf.Cos(16f * since);
                var r = new Rect(w / 2 - 250, 136, 500, 92);
                PanelBox(r, alpha);
                Round(r, Fade(bannerTotal == 7 ? Blocked : Gold, alpha), UITheme.RadiusPanel, 4);
                var badge = new Rect(r.x + 14, r.y + 14, 68, 68);
                Box(new Rect(badge.x - 3, badge.y - 3, badge.width + 6, badge.height + 6), Fade(new Color(0.10f, 0.075f, 0.05f), alpha));
                Box(badge, Fade(Cream, alpha));
                bool hot = bannerTotal == 6 || bannerTotal == 8 || bannerTotal == 7;
                GUI.Label(new Rect(badge.x - 30, badge.y - 30, badge.width + 60, badge.height + 60), bannerTotal.ToString(), new GUIStyle(Label)
                {
                    fontSize = Mathf.RoundToInt(44 * punch), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow,
                    normal = { textColor = Fade(hot ? new Color(0.65f, 0.025f, 0.02f) : new Color(0.06f, 0.045f, 0.03f), alpha) },
                });
                GUI.Label(new Rect(r.x + 100, r.y + 12, 390, 28), $"{state.Players[state.PrimaryPlayer % state.Players.Count].Name} rolled {bannerTotal}", new GUIStyle(Label) { fontSize = UITheme.Caption, normal = { textColor = Fade(Cream, alpha) } });
                GUI.Label(new Rect(r.x + 100, r.y + 42, 390, 40), bannerText, new GUIStyle(Label) { fontSize = 23, fontStyle = FontStyle.Bold, normal = { textColor = Fade(Color.white, alpha) } });
            }

            EnsureCardArtLoaded();
            var matrix = GUI.matrix;
            foreach (var card in flying)
            {
                float t = now - card.Start;
                if (t < 0) continue;
                // Pops out of its building (or the bank), hangs a moment, then arcs to its owner.
                Vector2 from = card.FromBank ? new Vector2(w / 2 + (card.Slot % 5 - 2) * 46, 250) : WorldToGui(card.World);
                Vector2 lifted = from + new Vector2(0, -46);
                Vector2 to = Destination(card);
                float endScale = card.Seat == mySeat ? 1f : 0.2f;
                Vector2 at;
                float scale, angle;
                if (t < PopTime)
                {
                    float k = t / PopTime;
                    scale = PopScale * EaseOutBack(k);
                    at = Vector2.Lerp(from, lifted, 1 - (1 - k) * (1 - k));
                    angle = 10f * (1 - k) * Mathf.Sin(k * 9f);
                }
                else if (t < PopTime + HoldTime)
                {
                    scale = PopScale;
                    at = lifted + new Vector2(0, -3f * Mathf.Sin((t - PopTime) / HoldTime * Mathf.PI));
                    angle = 0;
                }
                else
                {
                    float k = Mathf.SmoothStep(0, 1, (t - PopTime - HoldTime) / FlyTime);
                    var control = (lifted + to) / 2 + new Vector2(0, -150);
                    at = (1 - k) * (1 - k) * lifted + 2 * (1 - k) * k * control + k * k * to;
                    scale = Mathf.Lerp(PopScale, endScale, k);
                    angle = 14f * Mathf.Sin(k * Mathf.PI) * (to.x < lifted.x ? -1 : 1);
                }
                if (scale <= 0.01f) continue;
                var rect = new Rect(at.x - CardWidth * scale / 2, at.y - CardHeight * scale / 2, CardWidth * scale, CardHeight * scale);
                RotateGui(angle, rect.center);
                float edge = Mathf.Max(1.5f, 4 * scale);
                Box(new Rect(rect.x + edge, rect.y + edge * 1.3f, rect.width, rect.height), new Color(0, 0, 0, 0.35f));
                Box(rect, Color.white);
                var inner = new Rect(rect.x + edge, rect.y + edge, rect.width - 2 * edge, rect.height - 2 * edge);
                Box(inner, ResourceColour(card.Resource));
                var art = cardArt[card.Resource];
                if (art != null) GUI.DrawTexture(inner, art, ScaleMode.ScaleAndCrop, true);
                GUI.matrix = matrix;
            }

            foreach (var floater in floaters)
            {
                float k = (now - floater.Start) / FloaterTime;
                var r = new Rect(floater.At.x - 120, floater.At.y - 46 * k - 16, 240, 32);
                var style = new GUIStyle(Label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0, 0, 0, 0.8f * (1 - k)) } };
                GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), floater.Text, style);
                style.normal.textColor = Fade(floater.Colour, 1 - k * k);
                GUI.Label(r, floater.Text, style);
            }
        }
    }
}
