using System;
using System.Collections.Generic;
using System.Linq;

namespace FriendslopHexGame.Core
{
    /// <summary>Seeded board layout: shuffled terrain, number tokens with no two 6/8 side by side, evenly spaced harbors.</summary>
    public static class BoardGenerator
    {
        public static void Generate(GameState s, Random rng)
        {
            var cfg = s.Board;
            var topo = s.Topo();
            int count = topo.Hexes.Count;
            if (cfg.HexCount != count) throw new ArgumentException("Board rows and hex count disagree.");

            var terrains = new List<int>();
            for (int t = 0; t < cfg.Tiles.Length; t++)
                for (int i = 0; i < cfg.Tiles[t]; i++) terrains.Add(t);
            if (terrains.Count != count) throw new ArgumentException($"Tile mix has {terrains.Count} tiles for {count} hexes.");
            int land = terrains.Count(t => t != (int)Terrain.Desert);
            if (cfg.Tokens.Length != land) throw new ArgumentException($"{cfg.Tokens.Length} tokens for {land} producing hexes.");

            for (int attempt = 0; ; attempt++)
            {
                terrains.Shuffle(rng);
                var tokens = cfg.Tokens.ToList();
                tokens.Shuffle(rng);
                s.HexTerrain = terrains.ToArray();
                s.HexToken = new int[count];
                int next = 0;
                for (int h = 0; h < count; h++)
                    if (s.HexTerrain[h] != (int)Terrain.Desert) s.HexToken[h] = tokens[next++];
                if (attempt >= 2000 || Fair(s, topo)) break;
            }
            s.Robber = Array.IndexOf(s.HexTerrain, (int)Terrain.Desert);
            if (s.Robber < 0) s.Robber = 0;

            PlaceHarbors(s, topo, rng);
        }

        static bool Fair(GameState s, Topology topo)
        {
            for (int h = 0; h < topo.Hexes.Count; h++)
            {
                if (!IsHot(s.HexToken[h])) continue;
                foreach (int n in topo.Hexes[h].Neighbors)
                    if (IsHot(s.HexToken[n])) return false;
            }
            return true;
        }

        static bool IsHot(int token) => token == 6 || token == 8;

        static void PlaceHarbors(GameState s, Topology topo, Random rng)
        {
            var kinds = Enumerable.Repeat(-1, s.Board.GenericHarbors).Concat(s.Board.ResourceHarbors.Select(r => (int)r)).ToList();
            kinds.Shuffle(rng);
            var coast = topo.CoastalEdgesInOrder();
            s.Harbors.Clear();
            if (kinds.Count == 0) return;
            double step = coast.Count / (double)kinds.Count;
            int offset = rng.Next(coast.Count);
            var used = new HashSet<int>();
            for (int i = 0; i < kinds.Count; i++)
            {
                int index = (offset + (int)Math.Round(i * step)) % coast.Count;
                // Never let two harbors share a corner.
                for (int tries = 0; tries < coast.Count; tries++, index = (index + 1) % coast.Count)
                {
                    var e = topo.Edges[coast[index]];
                    if (!used.Contains(e.A) && !used.Contains(e.B)) break;
                }
                var edge = topo.Edges[coast[index]];
                used.Add(edge.A);
                used.Add(edge.B);
                s.Harbors.Add(new Harbor { Edge = coast[index], Resource = kinds[i] });
            }
        }
    }
}
