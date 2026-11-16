using System.Collections.Generic;
using FriendslopHexGame.Core;
using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>What a pick collider stands for.</summary>
    public enum PickKind { Vertex, Edge, Hex }

    public sealed class Pick : MonoBehaviour
    {
        public PickKind Kind;
        public int Id;
    }

    /// <summary>
    /// Draws a <see cref="GameState"/> with the board model kit. <see cref="Build"/> lays the static board once
    /// (tiles, tokens, pads, harbors, sea frame); <see cref="Sync"/> places pieces and the robber to match the state;
    /// <see cref="ShowTargets"/> marks the legal spots for the current move and enables only their pick colliders.
    /// Placement heights come from the kit table in CLAUDE.md.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        const float PlateTop = 0.226f, TokenFace = 0.343f, PadTop = 0.215f, LaneFloor = 0.151f;

        static readonly string[] TileModels = { "SM_Hex_Forest", "SM_Hex_Hills", "SM_Hex_Pasture", "SM_Hex_Fields", "SM_Hex_Mountains", "SM_Hex_Desert" };
        static readonly string[] HarborNames = { "Lumber", "Brick", "Wool", "Grain", "Ore" };
        /// <summary>Centre of a port's square sign, measured out from its coast edge. The sign's inner side touches the coast.</summary>
        public const float HarborSignOut = 0.51f;

        ModelKit kit;
        Topology topo;
        Transform piecesRoot, markersRoot;
        GameObject robber;
        Pick[] vertexPicks, edgePicks, hexPicks;
        Transform[] hexTokens;
        readonly Dictionary<int, (GameObject go, int owner, int level)> buildings = new Dictionary<int, (GameObject, int, int)>();
        readonly Dictionary<int, GameObject> roads = new Dictionary<int, GameObject>();
        readonly List<Renderer> markers = new List<Renderer>();
        MaterialPropertyBlock markerBlock;
        Color markerColour;
        GameState drawn;
        /// <summary>The local seat's camera yaw; houses and cities turn their fronts toward it.</summary>
        float viewYaw;
        /// <summary>
        /// Extra turn on houses and cities so the viewer sees a gable end, the ridge and the walls. At the 52° seat
        /// camera a front-on house shows mostly roof; 55–70° reads best.
        /// </summary>
        const float BuildingTurn = 60f;

        public static Vector3 Pos(double x, double z, float y = 0) => new Vector3((float)x, y, (float)z);

        /// <summary>Y rotation that points local +X along (dx, dz).</summary>
        public static Quaternion AlongX(double dx, double dz) => Quaternion.Euler(0, Mathf.Atan2(-(float)dz, (float)dx) * Mathf.Rad2Deg, 0);

        /// <param name="viewerYaw">The local player's seat yaw. Number tokens and port signs are turned to read upright from it.</param>
        public void Build(GameState s, float viewerYaw = 0f)
        {
            kit = ModelKit.Instance;
            // Authored reading directions: tokens read "up" along local +Z, port signs along local -X.
            viewYaw = viewerYaw;
            var tokenFacing = Quaternion.Euler(0, viewerYaw, 0);
            var signFacing = Quaternion.Euler(0, viewerYaw + 90f, 0);
            topo = s.Topo();
            var rng = new System.Random(s.Seed);
            var boardRoot = new GameObject("Board").transform;
            boardRoot.SetParent(transform, false);

            // The table's tray is cut to the board outline with its top at y = 0, so both sit at the origin.
            bool extended = s.Board.Rows.Length > 5;
            Spawn(extended ? "SM_Table_Extended" : "SM_Table_Standard", Vector3.zero, Quaternion.identity, boardRoot);
            Spawn(extended ? "SM_WaterBase_Extended" : "SM_WaterBase_Standard", Vector3.zero, Quaternion.identity, boardRoot);

            hexPicks = new Pick[topo.Hexes.Count];
            hexTokens = new Transform[topo.Hexes.Count];
            for (int h = 0; h < topo.Hexes.Count; h++)
            {
                var hex = topo.Hexes[h];
                var centre = Pos(hex.X, hex.Z);
                var tile = Spawn(TileModels[s.HexTerrain[h]], centre, Quaternion.Euler(0, 60 * rng.Next(6), 0), boardRoot);
                // Ambient life (sheep, tractor, mine cart, kiln smoke, tumbleweeds): visual only, per client.
                BoardAmbience.Attach(tile, TileModels[s.HexTerrain[h]], s.Seed * 31 + h);
                if (s.HexToken[h] > 0) hexTokens[h] = Spawn($"SM_Token_{s.HexToken[h]:00}", centre + Vector3.up * PlateTop, tokenFacing, boardRoot).transform;
                hexPicks[h] = MakePick(PickKind.Hex, h, centre + Vector3.up * 0.3f, new Vector3(1.3f, 0.2f, 1.3f), Quaternion.identity);
            }

            vertexPicks = new Pick[topo.Vertices.Count];
            for (int v = 0; v < topo.Vertices.Count; v++)
            {
                var p = Pos(topo.Vertices[v].X, topo.Vertices[v].Z);
                Spawn("SM_VertexPad", p, Quaternion.identity, boardRoot);
                vertexPicks[v] = MakePick(PickKind.Vertex, v, p + Vector3.up * PadTop, new Vector3(0.34f, 0.3f, 0.34f), Quaternion.identity);
            }

            edgePicks = new Pick[topo.Edges.Count];
            for (int e = 0; e < topo.Edges.Count; e++)
            {
                var edge = topo.Edges[e];
                edgePicks[e] = MakePick(PickKind.Edge, e, Pos(edge.MidX, edge.MidZ, LaneFloor + 0.05f), new Vector3(0.6f, 0.2f, 0.22f), AlongX(edge.DirX, edge.DirZ));
            }

            foreach (var harbor in s.Harbors)
            {
                var edge = topo.Edges[harbor.Edge];
                var (ox, oz) = topo.Outward(harbor.Edge);
                var rot = AlongX(ox, oz);
                var mid = Pos(edge.MidX, edge.MidZ);
                // The dock is a boardwalk around three sides of a square sign that sits against the coast. The sign's plate
                // follows the coast edge; its lettering (resource label and ratio) is turned to the viewer.
                Spawn("SM_HarborDock", mid, rot, boardRoot);
                var signPos = mid + rot * new Vector3(HarborSignOut, 0, 0);
                string harborName = harbor.Resource < 0 ? "Generic" : HarborNames[harbor.Resource];
                Spawn("SM_HarborToken_" + harborName, signPos, rot, boardRoot);
                Spawn("SM_HarborLabel_" + harborName, signPos, signFacing, boardRoot);
                // The ratio is its own model on the sign's plate, chosen by the ruleset's rate.
                string rateModel = $"SM_HarborRate_{(harbor.Resource < 0 ? s.Rules.GenericHarborRate : s.Rules.ResourceHarborRate)}";
                if (kit != null && kit.Get(rateModel) != null) Spawn(rateModel, signPos, signFacing, boardRoot);
                else Debug.LogWarning($"No {rateModel} model; this port sign shows no ratio.");
            }

            piecesRoot = new GameObject("Pieces").transform;
            piecesRoot.SetParent(transform, false);
            markersRoot = new GameObject("Markers").transform;
            markersRoot.SetParent(transform, false);
            robber = Spawn("SM_Robber_Sandstorm", Vector3.zero, Quaternion.identity, piecesRoot);
            markerBlock = new MaterialPropertyBlock();
            ShowTargets(PickKind.Vertex, null, Color.white);
        }

        GameObject Spawn(string model, Vector3 position, Quaternion rotation, Transform parent)
        {
            var prefab = kit != null ? kit.Get(model) : null;
            if (prefab == null)
            {
                var stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(stand.GetComponent<Collider>());
                stand.name = model + " (missing)";
                stand.transform.SetPositionAndRotation(position, rotation);
                stand.transform.localScale = Vector3.one * 0.2f;
                stand.transform.SetParent(parent, true);
                return stand;
            }
            var go = Instantiate(prefab, position, rotation, parent);
            go.name = model;
            return go;
        }

        Pick MakePick(PickKind kind, int id, Vector3 position, Vector3 size, Quaternion rotation)
        {
            var go = new GameObject($"Pick {kind} {id}");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.AddComponent<BoxCollider>().size = size;
            var pick = go.AddComponent<Pick>();
            pick.Kind = kind;
            pick.Id = id;
            go.SetActive(false);
            return pick;
        }

        /// <summary>The number token on a hex (null on deserts), for roll feedback.</summary>
        public Transform Token(int hex) => hexTokens != null && hex >= 0 && hex < hexTokens.Length ? hexTokens[hex] : null;

        /// <summary>The settlement or city on a vertex (null when empty), for roll feedback.</summary>
        public Transform Building(int vertex) => buildings.TryGetValue(vertex, out var b) && b.go != null ? b.go.transform : null;

        /// <summary>The robber piece, so it can be picked up and dragged; <see cref="Sync"/> puts it back on its hex.</summary>
        public Transform Robber => robber != null ? robber.transform : null;

        /// <summary>Brings pieces and the robber in line with the state.</summary>
        public void Sync(GameState s)
        {
            drawn = s;
            for (int v = 0; v < s.VertexOwner.Length; v++)
            {
                int owner = s.VertexOwner[v], level = s.VertexLevel[v];
                buildings.TryGetValue(v, out var have);
                if (have.go != null && have.owner == owner && have.level == level) continue;
                if (have.go != null) Destroy(have.go);
                buildings.Remove(v);
                if (owner < 0) continue;
                string model = PieceSets.Model(s.Players[owner].PieceSet, level == 2 ? "City" : "Settlement");
                var vert = topo.Vertices[v];
                // Upright on the pad, turned toward the local seat so the gable end and walls show.
                var facing = Quaternion.Euler(0, viewYaw + BuildingTurn, 0);
                var go = Spawn(model, Pos(vert.X, vert.Z, PadTop), facing, piecesRoot);
                // Keep the mesh resting on its pad rather than sinking through the board.
                var renderers = go.GetComponentsInChildren<Renderer>();
                float bottom = float.PositiveInfinity;
                foreach (var renderer in renderers) bottom = Mathf.Min(bottom, renderer.bounds.min.y);
                if (renderers.Length > 0) go.transform.position += Vector3.up * (PadTop - bottom);
                buildings[v] = (go, owner, level);
            }
            for (int e = 0; e < s.EdgeOwner.Length; e++)
            {
                int owner = s.EdgeOwner[e];
                if (owner < 0 || roads.ContainsKey(e)) continue;
                var edge = topo.Edges[e];
                roads[e] = Spawn(PieceSets.Model(s.Players[owner].PieceSet, "Road"), Pos(edge.MidX, edge.MidZ, LaneFloor), AlongX(edge.DirX, edge.DirZ), piecesRoot);
                // The 0.66 model on a 1.0 edge ran into the settlement or city at either end; 0.49 clears both.
                roads[e].transform.localScale = new Vector3(0.74f, 1, 1);
            }
            var hex = topo.Hexes[s.Robber];
            robber.transform.position = Pos(hex.X, hex.Z, s.HexToken[s.Robber] > 0 ? TokenFace : PlateTop);
        }

        /// <summary>Marks the given targets and makes them clickable; null or empty clears everything.</summary>
        public void ShowTargets(PickKind kind, IEnumerable<int> targets, Color colour)
        {
            foreach (var marker in markers) Destroy(marker.gameObject);
            markers.Clear();
            foreach (var p in vertexPicks) p.gameObject.SetActive(false);
            foreach (var p in edgePicks) p.gameObject.SetActive(false);
            foreach (var p in hexPicks) p.gameObject.SetActive(false);
            if (targets == null) return;

            var picks = kind == PickKind.Vertex ? vertexPicks : kind == PickKind.Edge ? edgePicks : hexPicks;
            markerColour = colour;
            markerBlock.SetColor("_BaseColor", colour);
            foreach (int id in targets)
            {
                var pick = picks[id];
                pick.gameObject.SetActive(true);
                var marker = GameObject.CreatePrimitive(kind == PickKind.Edge ? PrimitiveType.Cube : PrimitiveType.Cylinder);
                Destroy(marker.GetComponent<Collider>());
                marker.transform.SetParent(markersRoot, false);
                var t = pick.transform;
                switch (kind)
                {
                    case PickKind.Vertex:
                        bool city = drawn != null && drawn.VertexOwner[id] >= 0;
                        // Settlements stand 0.39 above the pad, so the upgrade marker floats just over the roof.
                        marker.transform.SetPositionAndRotation(t.position + Vector3.up * (city ? 0.45f : 0.02f), Quaternion.identity);
                        marker.transform.localScale = new Vector3(0.2f, 0.02f, 0.2f);
                        break;
                    case PickKind.Edge:
                        marker.transform.SetPositionAndRotation(t.position - Vector3.up * 0.03f, t.rotation);
                        marker.transform.localScale = new Vector3(0.45f, 0.03f, 0.09f);
                        break;
                    default:
                        marker.transform.SetPositionAndRotation(t.position + Vector3.up * 0.12f, Quaternion.identity);
                        marker.transform.localScale = new Vector3(0.25f, 0.02f, 0.25f);
                        break;
                }
                var r = marker.GetComponent<Renderer>();
                if (kit != null && kit.Marker != null) r.sharedMaterial = kit.Marker;
                r.SetPropertyBlock(markerBlock);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                markers.Add(r);
            }
        }

        /// <summary>Pulses the markers between their colour and white so they read as clickable.</summary>
        void Update()
        {
            if (markers.Count == 0) return;
            float t = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
            markerBlock.SetColor("_BaseColor", Color.Lerp(markerColour, Color.white, t * 0.6f));
            foreach (var marker in markers) marker.SetPropertyBlock(markerBlock);
        }
    }
}
