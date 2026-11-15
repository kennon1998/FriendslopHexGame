using System.Collections.Generic;
using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Short, purely visual board reactions: a glowing outline around a hex whose number was rolled, its token hopping,
    /// a burst of sparks, buildings bumping as they produce, and the robber shaking when it blocks a hex.
    /// Everything is scheduled with a delay so it can wait for the dice to land, and every moved piece is put back
    /// exactly where it started.
    /// </summary>
    public sealed class BoardFx : MonoBehaviour
    {
        enum Kind { Hop, Punch, Shake }

        sealed class Motion
        {
            public Transform T;
            public Vector3 Pos, Scale;
            public Quaternion Rot;
            public float Start;
            public Kind Kind;
        }

        sealed class Ring
        {
            public GameObject Go;
            public Mesh Mesh;
            public Renderer Renderer;
            public float Start;
            public Color Colour;
        }

        sealed class Spark
        {
            public Transform T;
            public Renderer Renderer;
            public Vector3 Origin, Velocity, Spin;
            public float Start;
            public Color Colour;
        }

        const float HopTime = 0.75f, PunchTime = 0.45f, ShakeTime = 0.5f, RingTime = 2.1f, SparkTime = 0.75f;
        /// <summary>Hex corner distance, and the height just above the lanes where the outline is drawn.</summary>
        const float HexRadius = 1.03f, RingHeight = 0.24f, RingWidth = 0.15f;

        readonly List<Motion> motions = new List<Motion>();
        readonly List<Ring> rings = new List<Ring>();
        readonly List<Spark> sparks = new List<Spark>();
        readonly Vector3[] ringVerts = new Vector3[12];
        MaterialPropertyBlock block;
        Material material;

        Material Glow
        {
            get
            {
                if (material != null) return material;
                var kit = ModelKit.Instance;
                if (kit != null && kit.Marker != null) return material = kit.Marker;
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                return material = shader != null ? new Material(shader) : null;
            }
        }

        /// <summary>The token jumps, spins once and lands with a small bounce.</summary>
        public void Hop(Transform t, float delay) => Move(t, delay, Kind.Hop);

        /// <summary>A quick swell, for a building that just produced.</summary>
        public void Punch(Transform t, float delay) => Move(t, delay, Kind.Punch);

        /// <summary>A side-to-side rattle, for the robber blocking a hex.</summary>
        public void Shake(Transform t, float delay) => Move(t, delay, Kind.Shake);

        void Move(Transform t, float delay, Kind kind)
        {
            if (t == null) return;
            var m = motions.Find(x => x.T == t);
            if (m == null)
            {
                m = new Motion { T = t, Pos = t.localPosition, Scale = t.localScale, Rot = t.localRotation };
                motions.Add(m);
            }
            else Restore(m);   // already moving: restart from its resting pose
            m.Start = Time.time + delay;
            m.Kind = kind;
        }

        static void Restore(Motion m)
        {
            if (m.T == null) return;
            m.T.localPosition = m.Pos;
            m.T.localScale = m.Scale;
            m.T.localRotation = m.Rot;
        }

        /// <summary>A hex-shaped outline that snaps in around the tile, pulses, then thins away.</summary>
        public void Outline(Vector3 hexCentre, float delay, Color colour)
        {
            if (Glow == null) return;
            var go = new GameObject("Hex glow");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(hexCentre.x, RingHeight, hexCentre.z);
            var mesh = new Mesh { name = "Hex glow" };
            mesh.MarkDynamic();
            // Six outer and six inner corners; each side is drawn facing both ways.
            var tris = new int[72];
            for (int i = 0; i < 6; i++)
            {
                int o0 = i, o1 = (i + 1) % 6, i0 = 6 + i, i1 = 6 + (i + 1) % 6;
                int[] quad = { o0, o1, i1, o0, i1, i0, o0, i1, o1, o0, i0, i1 };
                quad.CopyTo(tris, i * 12);
            }
            mesh.vertices = ringVerts;
            mesh.triangles = tris;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Glow;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            rings.Add(new Ring { Go = go, Mesh = mesh, Renderer = renderer, Start = Time.time + delay, Colour = colour });
        }

        /// <summary>Small sparks thrown up and outward from a point.</summary>
        public void Burst(Vector3 from, float delay, Color colour, int count = 10)
        {
            if (Glow == null) return;
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.name = "Spark";
                go.transform.SetParent(transform, false);
                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = Glow;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.enabled = false;
                float angle = (i + Random.value) / count * Mathf.PI * 2;
                float speed = Random.Range(0.8f, 1.7f);
                sparks.Add(new Spark
                {
                    T = go.transform, Renderer = renderer, Origin = from, Start = Time.time + delay,
                    Velocity = new Vector3(Mathf.Cos(angle) * speed, Random.Range(2.4f, 3.6f), Mathf.Sin(angle) * speed),
                    Spin = Random.insideUnitSphere * 720f,
                    Colour = i % 3 == 0 ? Color.white : colour,
                });
            }
        }

        void Update()
        {
            float now = Time.time;
            if (block == null) block = new MaterialPropertyBlock();

            for (int i = motions.Count - 1; i >= 0; i--)
            {
                var m = motions[i];
                float t = now - m.Start;
                float length = m.Kind == Kind.Hop ? HopTime : m.Kind == Kind.Punch ? PunchTime : ShakeTime;
                if (m.T == null || t >= length)
                {
                    Restore(m);
                    motions.RemoveAt(i);
                    continue;
                }
                if (t < 0) continue;
                switch (m.Kind)
                {
                    case Kind.Hop:
                        const float Jump = 0.45f;
                        float up = t < Jump ? 0.38f * Mathf.Sin(Mathf.PI * t / Jump) : 0.09f * Mathf.Sin(Mathf.PI * (t - Jump) / (HopTime - Jump));
                        float k = Mathf.Clamp01(t / Jump);
                        m.T.localPosition = m.Pos + Vector3.up * up;
                        m.T.localScale = m.Scale * (1 + 0.28f * Mathf.Sin(Mathf.PI * k));
                        m.T.localRotation = m.Rot * Quaternion.Euler(0, 360f * Mathf.SmoothStep(0, 1, k), 0);
                        break;
                    case Kind.Punch:
                        float swell = Mathf.Sin(Mathf.PI * t / PunchTime);
                        m.T.localPosition = m.Pos + Vector3.up * (0.08f * swell);
                        m.T.localScale = m.Scale * (1 + 0.3f * swell);
                        break;
                    default:
                        m.T.localRotation = m.Rot * Quaternion.Euler(0, 0, 16f * Mathf.Sin(t * 42f) * (1 - t / ShakeTime));
                        break;
                }
            }

            for (int i = rings.Count - 1; i >= 0; i--)
            {
                var ring = rings[i];
                float t = now - ring.Start;
                if (t >= RingTime)
                {
                    Destroy(ring.Mesh);
                    Destroy(ring.Go);
                    rings.RemoveAt(i);
                    continue;
                }
                if (t < 0) continue;
                // Snaps in from slightly too big, holds while pulsing, then thins to nothing.
                float snap = 1 - Mathf.Clamp01(t / 0.2f);
                float outer = HexRadius * (1 + 0.3f * snap * snap);
                float width = RingWidth * Mathf.Clamp01(t / 0.12f) * Mathf.Clamp01((RingTime - t) / 0.4f);
                for (int c = 0; c < 6; c++)
                {
                    float a = (90f + 60f * c) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    ringVerts[c] = dir * outer;
                    ringVerts[6 + c] = dir * (outer - width);
                }
                ring.Mesh.vertices = ringVerts;
                ring.Mesh.RecalculateBounds();
                block.SetColor("_BaseColor", Color.Lerp(ring.Colour, Color.white, 0.45f + 0.45f * Mathf.Cos(t * 9f)));
                ring.Renderer.SetPropertyBlock(block);
                ring.Renderer.enabled = true;
            }

            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var spark = sparks[i];
                float t = now - spark.Start;
                if (t >= SparkTime)
                {
                    Destroy(spark.T.gameObject);
                    sparks.RemoveAt(i);
                    continue;
                }
                if (t < 0) continue;
                spark.T.position = spark.Origin + spark.Velocity * t + Vector3.down * (4.5f * t * t);
                spark.T.rotation = Quaternion.Euler(spark.Spin * t);
                spark.T.localScale = Vector3.one * (0.075f * (1 - t / SparkTime));
                block.SetColor("_BaseColor", spark.Colour);
                spark.Renderer.SetPropertyBlock(block);
                spark.Renderer.enabled = true;
            }
        }
    }
}
