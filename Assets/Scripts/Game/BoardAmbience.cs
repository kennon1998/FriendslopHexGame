using System.Collections.Generic;
using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Ambient life on the terrain tiles: sheep wander the pastures, a tractor harvests the fields and drops hay bales,
    /// a mine cart runs out of the mountain, the brick kiln smokes while a worker wheels clay, and tumbleweeds roll
    /// across the desert. Visual only and local to each client: nothing here reads or changes the game state.
    /// Everything is a child of its tile and is authored in the tile's own space (Unity axes; Blender x, z, y), so the
    /// tile's random 60° turn carries over for free. Heights and walkable cells come from Resources/Ambience/&lt;tile&gt;.bytes,
    /// baked in Blender from the tile meshes.
    /// </summary>
    public sealed class BoardAmbience : MonoBehaviour
    {
        /// <summary>Keep-out radius around the number token (and the robber, which stands on it).</summary>
        const float TokenClear = 0.40f;

        enum Kind { Pasture, Fields, Mountains, Hills, Desert }

        Kind kind;
        ModelKit kit;
        HeightGrid grid;
        System.Random rng;

        /// <summary>Adds ambience to a freshly spawned tile, if its terrain has any.</summary>
        public static void Attach(GameObject tile, string tileModel, int seed)
        {
            Kind k;
            switch (tileModel)
            {
                case "SM_Hex_Pasture": k = Kind.Pasture; break;
                case "SM_Hex_Fields": k = Kind.Fields; break;
                case "SM_Hex_Mountains": k = Kind.Mountains; break;
                case "SM_Hex_Hills": k = Kind.Hills; break;
                case "SM_Hex_Desert": k = Kind.Desert; break;
                default: return;
            }
            var kit = ModelKit.Instance;
            var data = HeightGrid.Load(tileModel);
            if (kit == null || data == null || tile == null) return;
            var amb = tile.AddComponent<BoardAmbience>();
            amb.kind = k;
            amb.kit = kit;
            amb.grid = data;
            amb.rng = new System.Random(seed);
        }

        void Start()
        {
            switch (kind)
            {
                case Kind.Pasture: StartSheep(); break;
                case Kind.Fields: StartTractor(); break;
                case Kind.Mountains: StartMine(); break;
                case Kind.Hills: StartHills(); break;
                case Kind.Desert: StartTumbleweeds(); break;
            }
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            switch (kind)
            {
                case Kind.Pasture: UpdateSheep(dt); break;
                case Kind.Fields: UpdateTractor(dt); break;
                case Kind.Mountains: UpdateMine(dt); break;
                case Kind.Hills: UpdateHills(dt); break;
                case Kind.Desert: UpdateTumbleweeds(dt); break;
            }
            UpdatePuffs(dt);
        }

        // ---------------------------------------------------------------- helpers

        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        Transform Make(string model, Vector3 local, Quaternion rotation, float scale = 1f, Transform parent = null)
        {
            var prefab = kit.Get(model);
            if (prefab == null) return null;
            var go = Instantiate(prefab, parent != null ? parent : transform, false);
            go.name = model;
            go.transform.localPosition = local;
            go.transform.localRotation = rotation;
            go.transform.localScale = Vector3.one * scale;
            return go.transform;
        }

        static Quaternion Facing(Vector2 dir) => Quaternion.Euler(0, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 0);

        bool Free(Vector2 p) => p.magnitude >= TokenClear && !grid.Blocked(p.x, p.y);

        /// <summary>True when every step from a to b is walkable (the start may be blocked, so actors can step off).</summary>
        bool PathFree(Vector2 a, Vector2 b)
        {
            int steps = Mathf.CeilToInt((b - a).magnitude / 0.012f);
            for (int i = 1; i <= steps; i++)
                if (!Free(Vector2.Lerp(a, b, i / (float)steps))) return false;
            return true;
        }

        // ---------------------------------------------------------------- smoke / dust puffs (shared)

        sealed class Puff { public Transform T; public Vector3 Velocity; public float Age, Life, Size; }
        readonly List<Puff> puffs = new List<Puff>();

        void EmitPuff(Vector3 local, Vector3 velocity, float size, float life)
        {
            if (puffs.Count > 24) return;
            var t = Make("SM_Amb_Smoke", local, Quaternion.Euler(Rand(0, 360), Rand(0, 360), 0), 0.01f);
            if (t != null) puffs.Add(new Puff { T = t, Velocity = velocity, Life = life, Size = size });
        }

        void UpdatePuffs(float dt)
        {
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var p = puffs[i];
                p.Age += dt;
                if (p.Age >= p.Life || p.T == null)
                {
                    if (p.T != null) Destroy(p.T.gameObject);
                    puffs.RemoveAt(i);
                    continue;
                }
                float k = p.Age / p.Life;
                // Swell quickly, drift, then shrink away (opaque, toy-like puffs: no transparency needed).
                float s = p.Size * Mathf.Min(1f, k * 4f) * (1f - k * k) * (0.6f + 0.8f * k);
                p.T.localPosition += p.Velocity * dt;
                p.T.localScale = Vector3.one * Mathf.Max(0.001f, s);
            }
        }

        // ---------------------------------------------------------------- pasture: sheep

        sealed class Sheep
        {
            public Transform T;
            public Vector2 Pos, Home, Target;
            public float Yaw, Scale, Timer, Phase, HomeRadius;
            public int State; // 0 graze, 1 turn, 2 walk
            public bool Penned;
        }

        // Where the sheep stood in the tile model (x, z, yaw, scale), so the pasture starts out looking as it did.
        static readonly float[,] SheepSpawns =
        {
            { -0.598f, 0.328f, 260.3f, 0.921f }, { 0.126f, 0.366f, 0.5f, 1.107f }, { 0.550f, 0.006f, 208.1f, 0.998f },
            { 0.012f, 0.322f, 87.5f, 0.891f }, { -0.448f, -0.410f, -45.5f, 1.070f }, { -0.373f, -0.122f, 124.7f, 1.067f },
            { -0.197f, 0.535f, 105.5f, 0.881f }, { -0.166f, -0.534f, 66.0f, 0.880f }, { 0.423f, -0.254f, -24.0f, 0.963f },
            { -0.527f, -0.103f, 223.7f, 0.951f }, { 0.142f, -0.338f, -79.9f, 1.111f }, { -0.043f, -0.553f, 171.0f, 0.925f },
            { -0.097f, 0.361f, 49.5f, 0.858f }, { 0.430f, 0.240f, 153.7f, 1.022f }, { 0.340f, 0.180f, 237.3f, 1.000f },
            { 0.450f, 0.140f, 147.1f, 1.034f },
        };
        /// <summary>The round fence pen in the pasture model; sheep that start inside stay inside.</summary>
        static readonly Vector2 PenCentre = new Vector2(0.40f, 0.19f);
        const float SheepSpeed = 0.035f, SheepTurn = 140f;

        readonly List<Sheep> sheep = new List<Sheep>();

        void StartSheep()
        {
            for (int i = 0; i < SheepSpawns.GetLength(0); i++)
            {
                var pos = new Vector2(SheepSpawns[i, 0], SheepSpawns[i, 1]);
                float yaw = SheepSpawns[i, 2], scale = SheepSpawns[i, 3];
                var t = Make("SM_Amb_Sheep", new Vector3(pos.x, grid.Height(pos.x, pos.y), pos.y), Quaternion.Euler(0, yaw, 0), scale);
                if (t == null) return;
                bool penned = (pos - PenCentre).magnitude < 0.12f;
                sheep.Add(new Sheep
                {
                    T = t, Pos = pos, Home = penned ? PenCentre : pos, Yaw = yaw, Scale = scale, Penned = penned,
                    HomeRadius = penned ? 0.07f : 0.22f, Timer = Rand(0.5f, 6f), Phase = Rand(0, 10),
                });
            }
        }

        bool SheepTargetOk(Sheep s, Vector2 p)
        {
            if (s.Penned) { if ((p - PenCentre).magnitude > 0.08f) return false; }
            else if (!Free(p) || !PathFree(s.Pos, p)) return false;
            foreach (var o in sheep)
            {
                if (o == s) continue;
                if ((o.Pos - p).magnitude < 0.07f) return false;
                if (o.State == 2 && (o.Target - p).magnitude < 0.07f) return false;
            }
            return true;
        }

        void UpdateSheep(float dt)
        {
            foreach (var s in sheep)
            {
                if (s.T == null) continue;
                s.Phase += dt;
                float lift = 0f, nod = 0f;
                switch (s.State)
                {
                    case 0: // graze: head down, an occasional chew-nod
                        s.Timer -= dt;
                        nod = 6f + 4f * Mathf.Max(0f, Mathf.Sin(s.Phase * 2.3f));
                        if (s.Timer <= 0f)
                        {
                            Vector2 pick = s.Pos;
                            bool found = false;
                            for (int tries = 0; tries < 14 && !found; tries++)
                            {
                                Vector2 c;
                                // Sometimes drift toward a neighbour so the flock stays loosely together.
                                if (!s.Penned && tries < 4 && rng.NextDouble() < 0.3 && sheep.Count > 1)
                                {
                                    var other = sheep[rng.Next(sheep.Count)];
                                    c = other.Pos + Random2(0.06f, 0.1f);
                                }
                                else c = s.Pos + Random2(0.04f, 0.14f);
                                if (!s.Penned && (c - s.Home).magnitude > s.HomeRadius) c = s.Home + (c - s.Home).normalized * s.HomeRadius * Rand(0.3f, 1f);
                                if (SheepTargetOk(s, c)) { pick = c; found = true; }
                            }
                            if (found) { s.Target = pick; s.State = 1; }
                            else s.Timer = Rand(1.5f, 4f);
                        }
                        break;
                    case 1: // turn toward the target
                    {
                        var d = s.Target - s.Pos;
                        float want = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                        s.Yaw = Mathf.MoveTowardsAngle(s.Yaw, want, SheepTurn * dt);
                        if (Mathf.Abs(Mathf.DeltaAngle(s.Yaw, want)) < 2f) s.State = 2;
                        break;
                    }
                    case 2: // walk, with a little trotting bob
                    {
                        var d = s.Target - s.Pos;
                        float step = SheepSpeed * dt;
                        if (d.magnitude <= step)
                        {
                            s.Pos = s.Target;
                            s.State = 0;
                            s.Timer = Rand(2.5f, 9f);
                        }
                        else
                        {
                            s.Pos += d.normalized * step;
                            s.Yaw = Mathf.MoveTowardsAngle(s.Yaw, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, SheepTurn * dt);
                        }
                        lift = Mathf.Abs(Mathf.Sin(s.Phase * 11f)) * 0.004f * s.Scale;
                        break;
                    }
                }
                s.T.localPosition = new Vector3(s.Pos.x, grid.Height(s.Pos.x, s.Pos.y) + lift, s.Pos.y);
                s.T.localRotation = Quaternion.Euler(nod, s.Yaw, 0);
            }
        }

        Vector2 Random2(float min, float max)
        {
            float a = Rand(0, Mathf.PI * 2), r = Rand(min, max);
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }

        // ---------------------------------------------------------------- fields: tractor

        // A harvesting round on the right-hand crop: out along one arc, U-turn, back along the outer arc, U-turn.
        const float LaneInner = 0.52f, LaneOuter = 0.585f, ArcFrom = -28f, ArcTo = 10f;
        const float TractorSpeed = 0.045f, TractorScale = 0.85f, BaleEvery = 7f, BaleLife = 30f;

        Transform tractor, reel;
        readonly List<Vector2> loop = new List<Vector2>();
        float loopLength, loopAt, tractorY, baleTimer, dustTimer;
        sealed class Bale { public Transform T; public float Age; public float Scale; }
        readonly List<Bale> bales = new List<Bale>();

        void StartTractor()
        {
            void Arc(float r, float from, float to)
            {
                int n = Mathf.CeilToInt(Mathf.Abs(to - from) / 2f);
                for (int i = 0; i <= n; i++)
                {
                    float a = Mathf.Lerp(from, to, i / (float)n) * Mathf.Deg2Rad;
                    loop.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            }
            void Turn(float at, float rFrom, float rTo, float bulge)
            {
                // Half-loop past the end of the arc, from one lane to the other.
                float mid = (rFrom + rTo) / 2f, half = (rTo - rFrom) / 2f;
                float a = at * Mathf.Deg2Rad;
                var radial = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var tangent = new Vector2(-radial.y, radial.x) * Mathf.Sign(bulge);
                for (int i = 1; i < 12; i++)
                {
                    float u = i / 12f * Mathf.PI;
                    loop.Add(radial * (mid - Mathf.Cos(u) * half) + tangent * (Mathf.Sin(u) * Mathf.Abs(bulge)));
                }
            }
            Arc(LaneInner, ArcFrom, ArcTo);
            Turn(ArcTo, LaneInner, LaneOuter, 0.05f);
            Arc(LaneOuter, ArcTo, ArcFrom);
            Turn(ArcFrom, LaneOuter, LaneInner, -0.05f);
            for (int i = 0; i < loop.Count; i++) loopLength += (loop[(i + 1) % loop.Count] - loop[i]).magnitude;

            loopAt = Rand(0, loopLength);
            var p = LoopPoint(loopAt);
            tractorY = grid.Height(p.x, p.y);
            tractor = Make("SM_Amb_Tractor", new Vector3(p.x, tractorY, p.y), Quaternion.identity, TractorScale);
            if (tractor != null)
                reel = Make("SM_Amb_TractorReel", new Vector3(0, 0.055f, 0.105f), Quaternion.identity, 1f, tractor);
            baleTimer = Rand(1f, BaleEvery);
        }

        Vector2 LoopPoint(float d)
        {
            d = Mathf.Repeat(d, loopLength);
            for (int i = 0; i < loop.Count; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Count];
                float len = (b - a).magnitude;
                if (d <= len) return Vector2.Lerp(a, b, len > 0 ? d / len : 0);
                d -= len;
            }
            return loop[0];
        }

        void UpdateTractor(float dt)
        {
            if (tractor == null) return;
            loopAt += TractorSpeed * dt;
            var p = LoopPoint(loopAt);
            var ahead = LoopPoint(loopAt + 0.04f);
            var behind = LoopPoint(loopAt - 0.04f);
            var dir = (ahead - behind).normalized;
            // Ride on the crop, smoothed so the wheat's ridges don't make it jitter.
            float h = (grid.Height(p.x, p.y) + grid.Height(ahead.x, ahead.y) + grid.Height(behind.x, behind.y)) / 3f;
            tractorY = Mathf.Lerp(tractorY, h, 1f - Mathf.Exp(-dt * 4f));
            float pitch = -Mathf.Atan2(grid.Height(ahead.x, ahead.y) - grid.Height(behind.x, behind.y), 0.08f) * Mathf.Rad2Deg * 0.6f;
            float rumble = Mathf.Sin(Time.time * 23f) * 0.0015f;
            tractor.localPosition = new Vector3(p.x, tractorY + rumble, p.y);
            tractor.localRotation = Quaternion.Euler(pitch, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 0);
            if (reel != null) reel.localRotation = Quaternion.Euler(-Time.time * 220f, 0, 0);

            // Chaff out of the back while harvesting.
            dustTimer -= dt;
            if (dustTimer <= 0f)
            {
                dustTimer = Rand(0.25f, 0.45f);
                var back = p - dir * 0.07f;
                EmitPuff(new Vector3(back.x, tractorY + 0.06f, back.y), new Vector3(-dir.x * 0.02f, 0.03f, -dir.y * 0.02f), 0.5f, 1.1f);
            }

            // Drop a round bale every few seconds; old ones sink away.
            baleTimer -= dt;
            if (baleTimer <= 0f)
            {
                baleTimer = BaleEvery * Rand(0.8f, 1.2f);
                var at = p - dir * 0.1f;
                var bale = Make("SM_Amb_HayBale", new Vector3(at.x, grid.Height(at.x, at.y), at.y), Facing(new Vector2(dir.y, -dir.x)) * Quaternion.Euler(0, Rand(-15, 15), 0), 0.01f);
                if (bale != null) bales.Add(new Bale { T = bale, Scale = Rand(0.9f, 1.15f) });
            }
            for (int i = bales.Count - 1; i >= 0; i--)
            {
                var b = bales[i];
                b.Age += dt;
                if (b.T == null || b.Age > BaleLife) { if (b.T != null) Destroy(b.T.gameObject); bales.RemoveAt(i); continue; }
                float grow = Mathf.Clamp01(b.Age / 0.35f);
                float pop = grow < 1f ? Mathf.Sin(grow * Mathf.PI * 0.5f) * (1f + 0.15f * Mathf.Sin(grow * Mathf.PI)) : 1f;
                float fade = Mathf.Clamp01((BaleLife - b.Age) / 1.2f);
                b.T.localScale = Vector3.one * Mathf.Max(0.001f, b.Scale * pop * fade);
            }
        }

        // ---------------------------------------------------------------- mountains: mine cart

        // Rail centre line from inside the tunnel mouth down to the ore heap (baked from the mine-yard model).
        static readonly Vector3[] MinePath =
        {
            new Vector3(-0.410f, 0.352f, -0.253f), new Vector3(-0.400f, 0.342f, -0.260f), new Vector3(-0.390f, 0.334f, -0.267f),
            new Vector3(-0.381f, 0.325f, -0.274f), new Vector3(-0.371f, 0.315f, -0.282f), new Vector3(-0.362f, 0.305f, -0.289f),
            new Vector3(-0.352f, 0.295f, -0.296f), new Vector3(-0.342f, 0.285f, -0.303f), new Vector3(-0.333f, 0.277f, -0.310f),
            new Vector3(-0.323f, 0.269f, -0.318f), new Vector3(-0.314f, 0.262f, -0.325f), new Vector3(-0.304f, 0.254f, -0.332f),
            new Vector3(-0.294f, 0.246f, -0.339f), new Vector3(-0.285f, 0.240f, -0.346f), new Vector3(-0.275f, 0.238f, -0.354f),
            new Vector3(-0.266f, 0.238f, -0.361f), new Vector3(-0.256f, 0.238f, -0.368f), new Vector3(-0.246f, 0.238f, -0.375f),
            new Vector3(-0.237f, 0.239f, -0.382f), new Vector3(-0.227f, 0.244f, -0.390f), new Vector3(-0.218f, 0.251f, -0.397f),
            new Vector3(-0.208f, 0.258f, -0.404f),
        };

        Transform cart;
        float mineClock, mineLength;
        // Cycle: out (roll down), stop, tip, back (pushed up), wait in the tunnel.
        const float MineOut = 4.5f, MineStop = 0.8f, MineTip = 1.6f, MineBack = 5.5f, MineWait = 3.5f;

        void StartMine()
        {
            Make("SM_Amb_MineYard", Vector3.zero, Quaternion.identity);
            for (int i = 1; i < MinePath.Length; i++) mineLength += (MinePath[i] - MinePath[i - 1]).magnitude;
            cart = Make("SM_Amb_MineCart", MinePath[0], Quaternion.identity);
            mineClock = Rand(0, MineOut + MineStop + MineTip + MineBack + MineWait);
        }

        Vector3 MinePoint(float t, out Vector3 dir)
        {
            float d = Mathf.Clamp01(t) * mineLength;
            for (int i = 1; i < MinePath.Length; i++)
            {
                var a = MinePath[i - 1];
                var b = MinePath[i];
                float len = (b - a).magnitude;
                if (d <= len || i == MinePath.Length - 1)
                {
                    dir = (b - a).normalized;
                    return Vector3.Lerp(a, b, Mathf.Clamp01(d / len));
                }
                d -= len;
            }
            dir = Vector3.forward;
            return MinePath[0];
        }

        void UpdateMine(float dt)
        {
            if (cart == null) return;
            float cycle = MineOut + MineStop + MineTip + MineBack + MineWait;
            float before = mineClock;
            mineClock = Mathf.Repeat(mineClock + dt, cycle);
            float c = mineClock, t, tip = 0f;
            if (c < MineOut) t = EaseIn(c / MineOut);                                   // gathers speed downhill
            else if ((c -= MineOut) < MineStop) t = 1f;
            else if ((c -= MineStop) < MineTip) { t = 1f; tip = Mathf.Sin(c / MineTip * Mathf.PI); }
            else if ((c -= MineTip) < MineBack) t = 1f - Smooth(c / MineBack);           // pushed back up
            else t = 0f;                                                                // inside the tunnel

            // A puff of ore dust as the cart tips.
            float tipStart = MineOut + MineStop;
            if (before < tipStart + MineTip * 0.4f && mineClock >= tipStart + MineTip * 0.4f)
            {
                var end = MinePath[MinePath.Length - 1];
                var heading = (end - MinePath[MinePath.Length - 4]).normalized;
                for (int i = 0; i < 3; i++)
                    EmitPuff(end + heading * 0.05f + new Vector3(Rand(-0.02f, 0.02f), 0.02f, Rand(-0.02f, 0.02f)), new Vector3(Rand(-0.01f, 0.01f), 0.025f, Rand(-0.01f, 0.01f)), 0.45f, 1.2f);
            }

            var p = MinePoint(t, out var dir);
            var flat = new Vector2(dir.x, dir.z);
            float slope = -Mathf.Atan2(dir.y, flat.magnitude) * Mathf.Rad2Deg;
            float rattle = (t > 0f && t < 1f) ? Mathf.Sin(Time.time * 40f) * 0.0012f : 0f;
            cart.localPosition = p + Vector3.up * rattle;
            // Tip forward about the front axle onto the ore heap.
            cart.localRotation = Facing(flat) * Quaternion.Euler(slope + tip * 38f, 0, 0);
            if (tip > 0f) cart.localPosition += Facing(flat) * new Vector3(0, tip * 0.012f, tip * 0.02f);
        }

        static float EaseIn(float x) => x * x * (1.6f - 0.6f * x);
        static float Smooth(float x) => x * x * (3f - 2f * x);

        // ---------------------------------------------------------------- hills: kiln smoke and wheelbarrow

        /// <summary>Top of the brick kiln's chimney in the hills model.</summary>
        static readonly Vector3 Chimney = new Vector3(0.682f, 0.415f, 0.089f);
        /// <summary>Wheelbarrow run: clay mound (load) to the brick stacks (unload).</summary>
        static readonly Vector2 ClayPit = new Vector2(-0.22f, -0.40f), BrickYard = new Vector2(0.17f, -0.42f);
        const float BarrowSpeed = 0.04f, BarrowScale = 1.2f;

        float smokeTimer;
        Transform barrow, barrowLoad;
        float barrowAt, barrowPause, barrowYaw, barrowPhase;
        bool barrowLoaded = true, barrowOutbound = true;

        void StartHills()
        {
            barrowAt = Rand(0f, 1f);
            var p = Vector2.Lerp(ClayPit, BrickYard, barrowAt);
            barrowYaw = Mathf.Atan2((BrickYard - ClayPit).x, (BrickYard - ClayPit).y) * Mathf.Rad2Deg;
            barrow = Make("SM_Amb_Wheelbarrow", new Vector3(p.x, grid.Height(p.x, p.y), p.y), Quaternion.Euler(0, barrowYaw, 0), BarrowScale);
            if (barrow != null) barrowLoad = Make("SM_Amb_WheelbarrowLoad", Vector3.zero, Quaternion.identity, 1f, barrow);
        }

        void UpdateHills(float dt)
        {
            smokeTimer -= dt;
            if (smokeTimer <= 0f)
            {
                smokeTimer = Rand(0.35f, 0.6f);
                EmitPuff(Chimney + new Vector3(Rand(-0.005f, 0.005f), 0.01f, Rand(-0.005f, 0.005f)),
                    new Vector3(Rand(-0.006f, 0.0f), Rand(0.05f, 0.065f), Rand(0.0f, 0.008f)), Rand(1.7f, 2.3f), Rand(2.8f, 3.6f));
            }

            if (barrow == null) return;
            barrowPhase += dt;
            var from = barrowOutbound ? ClayPit : BrickYard;
            var to = barrowOutbound ? BrickYard : ClayPit;
            float want = Mathf.Atan2((to - from).x, (to - from).y) * Mathf.Rad2Deg;
            float bob = 0f;
            if (barrowPause > 0f)
            {
                barrowPause -= dt;
                if (barrowPause <= 0f) barrowOutbound = !barrowOutbound;
            }
            else if (Mathf.Abs(Mathf.DeltaAngle(barrowYaw, want)) > 1f)
            {
                barrowYaw = Mathf.MoveTowardsAngle(barrowYaw, want, 150f * dt); // turn around on the spot
            }
            else
            {
                float total = (BrickYard - ClayPit).magnitude;
                barrowAt += (barrowOutbound ? 1f : -1f) * BarrowSpeed * dt / total;
                bob = Mathf.Abs(Mathf.Sin(barrowPhase * 9f)) * 0.003f;
                if (barrowAt >= 1f || barrowAt <= 0f)
                {
                    barrowAt = Mathf.Clamp01(barrowAt);
                    // Tip out the clay at the brick yard, fill up again at the pit.
                    barrowLoaded = !barrowOutbound;
                    barrowPause = barrowOutbound ? 1.6f : 2.2f;
                    if (barrowOutbound)
                    {
                        var dump = BrickYard + (BrickYard - ClayPit).normalized * 0.05f;
                        EmitPuff(new Vector3(dump.x, grid.Height(dump.x, dump.y) + 0.02f, dump.y), new Vector3(0, 0.02f, 0), 0.4f, 1f);
                    }
                }
            }
            if (barrowLoad != null) barrowLoad.gameObject.SetActive(barrowLoaded);
            var p = Vector2.Lerp(ClayPit, BrickYard, barrowAt);
            barrow.localPosition = new Vector3(p.x, grid.Height(p.x, p.y) + bob, p.y);
            barrow.localRotation = Quaternion.Euler(0, barrowYaw, 0);
        }

        // ---------------------------------------------------------------- desert: tumbleweeds

        sealed class Weed { public Transform T; public Vector2 Pos, Dir; public float Speed, Hop, Travelled, Spin, Grow, Dying, Wait; public Quaternion Roll = Quaternion.identity; }
        readonly List<Weed> weeds = new List<Weed>();
        Vector2 wind;
        const float WeedRadius = 0.028f * WeedScale, WeedScale = 1.5f;

        void StartTumbleweeds()
        {
            float a = Rand(0, Mathf.PI * 2);
            wind = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            for (int i = 0; i < 2; i++) weeds.Add(new Weed { Wait = Rand(0f, 4f) + i * 3f });
        }

        void SpawnWeed(Weed w)
        {
            var side = new Vector2(-wind.y, wind.x);
            for (int tries = 0; tries < 20; tries++)
            {
                var p = -wind * Rand(0.5f, 0.66f) + side * Rand(-0.45f, 0.45f);
                if (!Free(p)) continue;
                w.Pos = p;
                w.Dir = (wind + side * Rand(-0.25f, 0.25f)).normalized;
                w.Speed = Rand(0.07f, 0.1f);
                w.Travelled = 0f;
                w.Grow = 0f;
                w.Dying = 0f;
                w.Hop = Rand(0, 10);
                w.Spin = Rand(0.8f, 1.2f);
                if (w.T == null) w.T = Make("SM_Amb_Tumbleweed", Vector3.zero, Quaternion.identity, 0.01f);
                if (w.T != null) w.T.gameObject.SetActive(true);
                return;
            }
            w.Wait = 1f;
        }

        void UpdateTumbleweeds(float dt)
        {
            foreach (var w in weeds)
            {
                if (w.Wait > 0f)
                {
                    w.Wait -= dt;
                    if (w.Wait <= 0f) SpawnWeed(w);
                    continue;
                }
                if (w.T == null) continue;

                // Gusty speed, steering round cacti, rocks and the token.
                float gust = 0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 0.6f, w.Hop);
                var next = w.Pos + w.Dir * 0.05f;
                if (!Free(next))
                {
                    var left = Rotate(w.Dir, 30f);
                    var right = Rotate(w.Dir, -30f);
                    bool l = Free(w.Pos + left * 0.05f), r = Free(w.Pos + right * 0.05f);
                    if (l || r) w.Dir = Vector2.Lerp(w.Dir, (l && (!r || Vector2.Dot(left, wind) >= Vector2.Dot(right, wind))) ? left : right, dt * 6f).normalized;
                    else if (w.Dying <= 0f) w.Dying = 0.001f; // boxed in or at the edge of the tile: fade out
                }
                else w.Dir = Vector2.Lerp(w.Dir, wind, dt * 0.3f).normalized;

                float move = w.Speed * gust * dt;
                w.Pos += w.Dir * move;
                w.Travelled += move;
                w.Hop += dt * (5f + 4f * gust);
                if (w.Travelled > 1.5f && w.Dying <= 0f) w.Dying = 0.001f;

                // Roll about the axis across the direction of travel.
                var axis = new Vector3(w.Dir.y, 0, -w.Dir.x);
                w.Roll = Quaternion.AngleAxis(move / WeedRadius * Mathf.Rad2Deg * w.Spin, axis) * w.Roll;

                float scale;
                if (w.Dying > 0f)
                {
                    w.Dying += dt;
                    scale = Mathf.Clamp01(1f - w.Dying / 0.6f);
                    if (scale <= 0f)
                    {
                        w.T.gameObject.SetActive(false);
                        w.Wait = Rand(1.5f, 6f);
                        continue;
                    }
                }
                else
                {
                    w.Grow = Mathf.Min(1f, w.Grow + dt / 0.6f);
                    scale = w.Grow;
                }
                float hop = Mathf.Abs(Mathf.Sin(w.Hop)) * 0.025f * gust;
                w.T.localPosition = new Vector3(w.Pos.x, grid.Height(w.Pos.x, w.Pos.y) + WeedRadius * scale + hop, w.Pos.y);
                w.T.localRotation = w.Roll;
                w.T.localScale = Vector3.one * Mathf.Max(0.001f, scale * WeedScale);
            }
        }

        static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        // ---------------------------------------------------------------- baked height / walkability grid

        sealed class HeightGrid
        {
            int nx, nz;
            float x0, z0, step;
            ushort[] cells;
            static readonly Dictionary<string, HeightGrid> cache = new Dictionary<string, HeightGrid>();

            public static HeightGrid Load(string tileModel)
            {
                if (cache.TryGetValue(tileModel, out var g)) return g;
                var asset = Resources.Load<TextAsset>("Ambience/" + tileModel);
                if (asset == null) { cache[tileModel] = null; return null; }
                var b = asset.bytes;
                if (b.Length < 24 || b[0] != 'A' || b[1] != 'M' || b[2] != 'B' || b[3] != '1') { cache[tileModel] = null; return null; }
                g = new HeightGrid
                {
                    nx = System.BitConverter.ToInt32(b, 4),
                    nz = System.BitConverter.ToInt32(b, 8),
                    x0 = System.BitConverter.ToSingle(b, 12),
                    z0 = System.BitConverter.ToSingle(b, 16),
                    step = System.BitConverter.ToSingle(b, 20),
                };
                g.cells = new ushort[g.nx * g.nz];
                for (int i = 0; i < g.cells.Length; i++) g.cells[i] = System.BitConverter.ToUInt16(b, 24 + i * 2);
                cache[tileModel] = g;
                return g;
            }

            ushort Cell(int i, int j) => cells[Mathf.Clamp(j, 0, nz - 1) * nx + Mathf.Clamp(i, 0, nx - 1)];

            public bool Blocked(float x, float z)
            {
                int i = Mathf.RoundToInt((x - x0) / step), j = Mathf.RoundToInt((z - z0) / step);
                if (i < 0 || j < 0 || i >= nx || j >= nz) return true;
                return (Cell(i, j) & 0x8000) != 0;
            }

            public float Height(float x, float z)
            {
                float fx = (x - x0) / step, fz = (z - z0) / step;
                int i = Mathf.FloorToInt(fx), j = Mathf.FloorToInt(fz);
                float u = fx - i, v = fz - j;
                float h00 = (Cell(i, j) & 0x7FFF) / 20000f, h10 = (Cell(i + 1, j) & 0x7FFF) / 20000f;
                float h01 = (Cell(i, j + 1) & 0x7FFF) / 20000f, h11 = (Cell(i + 1, j + 1) & 0x7FFF) / 20000f;
                return Mathf.Lerp(Mathf.Lerp(h00, h10, u), Mathf.Lerp(h01, h11, u), v);
            }
        }
    }
}
