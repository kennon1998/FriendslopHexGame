using System;
using System.Collections.Generic;
using System.Linq;

namespace FriendslopHexGame.Core
{
    /// <summary>
    /// The fixed geometry of a board shape: hex centres, deduplicated corners (vertices) and sides (edges), and the
    /// adjacency between them. Pointy-top hexes with corner radius 1; row r (centre row 0) sits at z = 1.5r and its
    /// hexes at x = √3·(k − (w−1)/2). Corner i of a hex is at centre + (cos θ, sin θ), θ = 60i − 30°.
    /// Depends only on the row layout, so it is never serialized; <see cref="For"/> caches one per layout.
    /// </summary>
    public sealed class Topology
    {
        public sealed class Hex
        {
            public double X, Z;
            public readonly int[] Vertices = new int[6];
            /// <summary>Edge i joins corner i and corner i+1.</summary>
            public readonly int[] Edges = new int[6];
            public readonly List<int> Neighbors = new List<int>();
        }

        public sealed class Vertex
        {
            public double X, Z;
            public readonly List<int> Hexes = new List<int>();
            public readonly List<int> Edges = new List<int>();
            public readonly List<int> Neighbors = new List<int>();
        }

        public sealed class Edge
        {
            public int A, B;
            public readonly List<int> Hexes = new List<int>();
            public double MidX, MidZ;
            /// <summary>Direction along the edge (A to B), unit length.</summary>
            public double DirX, DirZ;
            public bool Coastal => Hexes.Count == 1;
        }

        public readonly List<Hex> Hexes = new List<Hex>();
        public readonly List<Vertex> Vertices = new List<Vertex>();
        public readonly List<Edge> Edges = new List<Edge>();

        static readonly Dictionary<string, Topology> cache = new Dictionary<string, Topology>();

        public static Topology For(int[] rows)
        {
            string key = string.Join(",", rows);
            lock (cache)
            {
                if (!cache.TryGetValue(key, out var t)) cache[key] = t = new Topology(rows);
                return t;
            }
        }

        Topology(int[] rows)
        {
            var vertexIndex = new Dictionary<(long, long), int>();
            var edgeIndex = new Dictionary<(int, int), int>();
            double sqrt3 = Math.Sqrt(3);
            int n = rows.Length;
            for (int row = 0; row < n; row++)
            {
                double r = row - (n - 1) / 2.0;
                int w = rows[row];
                for (int k = 0; k < w; k++)
                {
                    var hex = new Hex { X = sqrt3 * (k - (w - 1) / 2.0), Z = 1.5 * r };
                    int h = Hexes.Count;
                    Hexes.Add(hex);
                    for (int i = 0; i < 6; i++)
                    {
                        double a = (60 * i - 30) * Math.PI / 180;
                        double x = hex.X + Math.Cos(a), z = hex.Z + Math.Sin(a);
                        var vkey = ((long)Math.Round(x * 1000), (long)Math.Round(z * 1000));
                        if (!vertexIndex.TryGetValue(vkey, out int v))
                        {
                            v = Vertices.Count;
                            vertexIndex[vkey] = v;
                            Vertices.Add(new Vertex { X = x, Z = z });
                        }
                        hex.Vertices[i] = v;
                        Vertices[v].Hexes.Add(h);
                    }
                }
            }

            for (int h = 0; h < Hexes.Count; h++)
            {
                var hex = Hexes[h];
                for (int i = 0; i < 6; i++)
                {
                    int a = hex.Vertices[i], b = hex.Vertices[(i + 1) % 6];
                    var ekey = a < b ? (a, b) : (b, a);
                    if (!edgeIndex.TryGetValue(ekey, out int e))
                    {
                        e = Edges.Count;
                        edgeIndex[ekey] = e;
                        var va = Vertices[a];
                        var vb = Vertices[b];
                        double dx = vb.X - va.X, dz = vb.Z - va.Z, len = Math.Sqrt(dx * dx + dz * dz);
                        Edges.Add(new Edge { A = a, B = b, MidX = (va.X + vb.X) / 2, MidZ = (va.Z + vb.Z) / 2, DirX = dx / len, DirZ = dz / len });
                        va.Edges.Add(e);
                        vb.Edges.Add(e);
                        va.Neighbors.Add(b);
                        vb.Neighbors.Add(a);
                    }
                    hex.Edges[i] = e;
                    Edges[e].Hexes.Add(h);
                }
            }

            foreach (var edge in Edges)
                if (edge.Hexes.Count == 2)
                {
                    Hexes[edge.Hexes[0]].Neighbors.Add(edge.Hexes[1]);
                    Hexes[edge.Hexes[1]].Neighbors.Add(edge.Hexes[0]);
                }
        }

        /// <summary>Coastal edges in order around the island (by angle of their midpoint).</summary>
        public List<int> CoastalEdgesInOrder() =>
            Enumerable.Range(0, Edges.Count).Where(e => Edges[e].Coastal)
                .OrderBy(e => Math.Atan2(Edges[e].MidZ, Edges[e].MidX)).ToList();

        /// <summary>Unit vector from the edge's only hex out to sea.</summary>
        public (double x, double z) Outward(int edge)
        {
            var e = Edges[edge];
            var h = Hexes[e.Hexes[0]];
            double dx = e.MidX - h.X, dz = e.MidZ - h.Z, len = Math.Sqrt(dx * dx + dz * dz);
            return (dx / len, dz / len);
        }

        public int EdgeBetween(int a, int b)
        {
            foreach (int e in Vertices[a].Edges)
                if (Edges[e].A == b || Edges[e].B == b) return e;
            return -1;
        }
    }
}
