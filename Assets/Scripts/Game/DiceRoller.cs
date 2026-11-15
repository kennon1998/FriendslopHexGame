using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Physical dice thrown across the board, board-game style. The rules engine has already decided the roll; this only
    /// shows it. Each throw is simulated ahead of time in a private physics scene: the dice fly in from the roller's side,
    /// bounce and tumble over the hexes and come to rest near the middle, then the playback holds the result for a moment
    /// and glides the dice off to the roller's side of the table so they don't cover the board. Each die mesh is turned
    /// inside its body so the face the simulation leaves on top shows the engine's number, so every player sees the real result.
    /// </summary>
    public sealed class DiceRoller : MonoBehaviour
    {
        // Table apothem (centre to a flat side) of SM_Table_Standard / SM_Table_Extended; the dice park on that side's rim.
        const float TableApothemStandard = 8.35f, TableApothemExtended = 9.85f;
        /// <summary>
        /// Where parked dice sit: on the table wood on the table side to the roller's right (60° round from theirs),
        /// measured in from the table edge. The roller's own side is below the seat camera's view; the next side stays in frame.
        /// </summary>
        const float ParkInset = 1.15f, ParkSpread = 0.45f, ParkTurn = -60f;
        /// <summary>Radius of the invisible ring that keeps the throw on the land hexes.</summary>
        const float ArenaRadiusStandard = 3.9f, ArenaRadiusExtended = 5.0f;
        /// <summary>The dice roll on an invisible floor just above the number tokens (TokenFace 0.343).</summary>
        const float BoardFloor = 0.36f;
        /// <summary>SM_Die is 0.3 across; shown 1.9x so the result reads at a glance from any seat.</summary>
        const float DieScale = 1.9f, DieSize = 0.3f * DieScale, Step = 0.02f, MaxSeconds = 4f;
        /// <summary>How long the result stays in the middle of the board, then how long the glide to the table rim takes.</summary>
        const float HoldSeconds = 1.6f, ParkSeconds = 0.7f, ParkLift = 0.8f;

        /// <summary>Unit normals of the SM_Die faces in its local space (measured from the imported mesh), by pip count 1..6.</summary>
        static readonly Vector3[] FaceNormals =
        {
            Vector3.zero, Vector3.up, Vector3.right, Vector3.forward, Vector3.back, Vector3.left, Vector3.down,
        };

        struct Frame
        {
            public Vector3 P0, P1;
            public Quaternion R0, R1;
        }

        readonly List<Frame> frames = new List<Frame>();
        Transform[] dice, meshes;
        float playStart = -1;
        float apothem, arenaRadius;
        readonly Vector3[] parkAt = new Vector3[2];
        Scene simScene;
        PhysicsScene sim;
        Rigidbody[] bodies;
        static int simScenes;

        public static DiceRoller Create(Transform parent, bool extendedBoard)
        {
            var roller = new GameObject("Dice").AddComponent<DiceRoller>();
            roller.transform.SetParent(parent, false);
            roller.apothem = extendedBoard ? TableApothemExtended : TableApothemStandard;
            roller.arenaRadius = extendedBoard ? ArenaRadiusExtended : ArenaRadiusStandard;
            return roller;
        }

        void Awake()
        {
            var kit = ModelKit.Instance;
            dice = new Transform[2];
            meshes = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                dice[i] = new GameObject("Die " + (i + 1)).transform;
                dice[i].SetParent(transform, false);
                var prefab = kit != null ? kit.Get("SM_Die") : null;
                // The FBX pivot is the bottom centre; centre the mesh on the body so it spins about its middle.
                var mesh = prefab != null ? Instantiate(prefab).transform : GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                if (prefab == null) { Destroy(mesh.GetComponent<Collider>()); mesh.localScale = Vector3.one * DieSize; }
                var pivot = new GameObject("Face turn").transform;
                pivot.SetParent(dice[i], false);
                mesh.SetParent(pivot, false);
                if (prefab != null) { mesh.localScale = Vector3.one * DieScale; mesh.localPosition = new Vector3(0, -DieSize / 2, 0); }
                meshes[i] = pivot;
                dice[i].gameObject.SetActive(false);
            }
        }

        /// <summary>Throws both dice on the given table side (0-5, same numbering as the seats) to land on these numbers.</summary>
        public void Roll(int die1, int die2, int side)
        {
            if (die1 < 1 || die1 > 6 || die2 < 1 || die2 > 6) return;
            EnsureSim();
            var end = Simulate();
            var sideTurn = Quaternion.Euler(0, 60f * side, 0);
            var values = new[] { die1, die2 };
            for (int i = 0; i < 2; i++)
            {
                // Face that ended on top in the simulation, then turn the mesh so the wanted face sits there instead.
                int top = TopFace(end[i]);
                meshes[i].localRotation = Quaternion.FromToRotation(FaceNormals[values[i]], FaceNormals[top]);
                dice[i].gameObject.SetActive(true);
            }
            // Recorded in the side-0 frame (roller toward -Z); turn it to the roller's side of the table.
            for (int f = 0; f < frames.Count; f++)
            {
                var fr = frames[f];
                fr.P0 = sideTurn * fr.P0; fr.P1 = sideTurn * fr.P1;
                fr.R0 = sideTurn * fr.R0; fr.R1 = sideTurn * fr.R1;
                frames[f] = fr;
            }
            // After the hold the dice glide to the table side on the roller's right, side by side, still showing the result.
            var parkTurn = sideTurn * Quaternion.Euler(0, ParkTurn, 0);
            for (int i = 0; i < 2; i++)
                parkAt[i] = parkTurn * new Vector3(i == 0 ? -ParkSpread : ParkSpread, DieSize / 2f, -(apothem - ParkInset));
            playStart = Time.time;
            Update();
        }

        /// <summary>Seconds the current throw takes to come to rest, so feedback can wait for the result to show.</summary>
        public float Duration => frames.Count * Step;

        public void Hide()
        {
            playStart = -1;
            foreach (var d in dice) d.gameObject.SetActive(false);
        }

        void Update()
        {
            if (playStart < 0 || frames.Count == 0) return;
            float elapsed = Time.time - playStart;
            float throwEnd = (frames.Count - 1) * Step;
            if (elapsed <= throwEnd)
            {
                float t = elapsed / Step;
                int i = Mathf.Min((int)t, frames.Count - 1);
                int j = Mathf.Min(i + 1, frames.Count - 1);
                float k = Mathf.Clamp01(t - i);
                var a = frames[i];
                var b = frames[j];
                dice[0].SetLocalPositionAndRotation(Vector3.Lerp(a.P0, b.P0, k), Quaternion.Slerp(a.R0, b.R0, k));
                dice[1].SetLocalPositionAndRotation(Vector3.Lerp(a.P1, b.P1, k), Quaternion.Slerp(a.R1, b.R1, k));
                return;
            }
            // Hold the result on the board, then hop the dice over to the table rim and leave them there.
            var rest = frames[frames.Count - 1];
            float p = Mathf.Clamp01((elapsed - throwEnd - HoldSeconds) / ParkSeconds);
            float e = p * p * (3f - 2f * p);
            var lift = Vector3.up * (Mathf.Sin(e * Mathf.PI) * ParkLift);
            dice[0].SetLocalPositionAndRotation(Vector3.Lerp(rest.P0, parkAt[0], e) + lift, rest.R0);
            dice[1].SetLocalPositionAndRotation(Vector3.Lerp(rest.P1, parkAt[1], e) + lift, rest.R1);
            if (p >= 1f) playStart = -1;
        }

        // ---- simulation ----

        void EnsureSim()
        {
            if (bodies != null) return;   // a default PhysicsScene reports valid (it is the main scene), so test our own state
            simScene = SceneManager.CreateScene("Dice physics " + (++simScenes), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            sim = simScene.GetPhysicsScene();
            var material = new PhysicsMaterial("Die") { bounciness = 0.4f, dynamicFriction = 0.45f, staticFriction = 0.6f };
            // Floor just above the number tokens, so the dice tumble over the hexes.
            Box(new Vector3(0, BoardFloor - 0.5f, 0), new Vector3(arenaRadius * 2 + 2, 1, arenaRadius * 2 + 2), Quaternion.identity, material);
            // A ring of invisible walls keeps the throw on the land, and a lid stops wild bounces.
            const int wallCount = 12;
            const float wallHeight = 4f;
            float wallWidth = 2f * Mathf.PI * arenaRadius / wallCount * 1.2f;
            for (int w = 0; w < wallCount; w++)
            {
                var turn = Quaternion.Euler(0, 360f / wallCount * w, 0);
                Box(turn * new Vector3(0, BoardFloor + wallHeight / 2, arenaRadius + 0.25f), new Vector3(wallWidth, wallHeight, 0.5f), turn, material);
            }
            Box(new Vector3(0, BoardFloor + 3f + 0.5f, 0), new Vector3(arenaRadius * 2 + 2, 1, arenaRadius * 2 + 2), Quaternion.identity, material);
            bodies = new Rigidbody[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Die body");
                SceneManager.MoveGameObjectToScene(go, simScene);
                var collider = go.AddComponent<BoxCollider>();
                collider.size = Vector3.one * DieSize;
                collider.sharedMaterial = material;
                bodies[i] = go.AddComponent<Rigidbody>();
                bodies[i].mass = 0.05f;
                bodies[i].interpolation = RigidbodyInterpolation.None;
            }
        }

        void Box(Vector3 centre, Vector3 size, Quaternion rotation, PhysicsMaterial material)
        {
            var go = new GameObject("Arena");
            SceneManager.MoveGameObjectToScene(go, simScene);
            go.transform.SetPositionAndRotation(centre, rotation);
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.sharedMaterial = material;
        }

        Quaternion[] Simulate()
        {
            frames.Clear();
            // Tossed in from the roller's edge of the board (side 0 = -Z), toward the middle, with a slight random angle.
            float aim = Random.Range(-0.5f, 0.5f);
            for (int i = 0; i < 2; i++)
            {
                var b = bodies[i];
                b.position = new Vector3((i == 0 ? -0.4f : 0.4f) + aim * 0.5f, BoardFloor + 1.4f + 0.2f * i, -(arenaRadius - 0.5f));
                b.rotation = Random.rotationUniform;
                b.linearVelocity = new Vector3(aim * 1.5f + Random.Range(-0.4f, 0.4f), Random.Range(0.6f, 1.2f), Random.Range(3.3f, 4.2f));
                b.angularVelocity = Random.insideUnitSphere * 22f;
                b.WakeUp();
                b.transform.SetPositionAndRotation(b.position, b.rotation);
            }
            Physics.SyncTransforms();
            int steps = Mathf.RoundToInt(MaxSeconds / Step);
            int quiet = 0;
            for (int s = 0; s < steps; s++)
            {
                frames.Add(new Frame { P0 = bodies[0].position, R0 = bodies[0].rotation, P1 = bodies[1].position, R1 = bodies[1].rotation });
                sim.Simulate(Step);
                bool resting = bodies[0].linearVelocity.sqrMagnitude < 0.0004f && bodies[0].angularVelocity.sqrMagnitude < 0.004f &&
                               bodies[1].linearVelocity.sqrMagnitude < 0.0004f && bodies[1].angularVelocity.sqrMagnitude < 0.004f;
                quiet = resting ? quiet + 1 : 0;
                if (quiet > 10) break;
            }
            // Settle exactly flat so the top face is unambiguous.
            var end = new[] { Flatten(bodies[0].rotation), Flatten(bodies[1].rotation) };
            var p0 = bodies[0].position; p0.y = BoardFloor + DieSize / 2f;
            var p1 = bodies[1].position; p1.y = BoardFloor + DieSize / 2f;
            frames.Add(new Frame { P0 = p0, R0 = end[0], P1 = p1, R1 = end[1] });
            return end;
        }

        /// <summary>Snaps a resting rotation so its most-upward face points exactly up.</summary>
        static Quaternion Flatten(Quaternion r) => Quaternion.FromToRotation(r * FaceNormals[TopFace(r)], Vector3.up) * r;

        static int TopFace(Quaternion r)
        {
            int best = 1;
            float bestUp = -2;
            for (int n = 1; n <= 6; n++)
            {
                float up = Vector3.Dot(r * FaceNormals[n], Vector3.up);
                if (up > bestUp) { bestUp = up; best = n; }
            }
            return best;
        }

        void OnDestroy()
        {
            if (simScene.IsValid()) SceneManager.UnloadSceneAsync(simScene);
        }
    }
}
