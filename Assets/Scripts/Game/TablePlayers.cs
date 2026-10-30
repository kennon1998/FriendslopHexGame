using System.Collections.Generic;
using FriendslopHexGame.Core;
using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// The other players sitting around the table: a Human Character Dummy (Kevin Iglesias) per opponent in their piece
    /// colour, at their side of the hexagon, arms lowered toward the table, holding a fan of face-down cards that
    /// matches their card count (the viewer sees the backs). The local player has no body; their view is the camera.
    /// </summary>
    public sealed class TablePlayers : MonoBehaviour
    {
        // Table apothem (centre to a flat side) of SM_Table_Standard / SM_Table_Extended, same as DiceRoller.
        const float TableApothemStandard = 8.35f, TableApothemExtended = 9.85f;
        /// <summary>Model height in table units; feet on the floor (y = -12) leaves the head about 8 above the tabletop.</summary>
        const float BodyHeight = 20f, Floor = -12f, BackFromEdge = 2.6f, DummyHeight = 1.84f;
        const int MaxCardsShown = 7;

        sealed class Seat
        {
            public Transform Body, Cards;
            public int Shown = -1;
        }

        readonly Dictionary<int, Seat> seats = new Dictionary<int, Seat>();
        Material cardMaterial;

        public static TablePlayers Create(Transform parent, GameState s, int mySeat)
        {
            var players = new GameObject("Table players").AddComponent<TablePlayers>();
            players.transform.SetParent(parent, false);
            players.Build(s, mySeat);
            return players;
        }

        void Build(GameState s, int mySeat)
        {
            var kit = ModelKit.Instance;
            float apothem = s.Board.Rows.Length > 5 ? TableApothemExtended : TableApothemStandard;
            for (int seat = 0; seat < s.Players.Count; seat++)
            {
                if (seat == mySeat) continue;
                int colour = Mathf.Clamp(s.Players[seat].PieceSet, 0, PieceSets.Count - 1);
                var prefab = kit != null ? kit.PlayerModel(colour, seat % 2 == 1) : null;
                if (prefab == null) continue;

                float yaw = 60f * CameraRig.SeatSide(seat, s.Players.Count);
                var toward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;   // from this seat toward the table centre
                var body = Instantiate(prefab, transform).transform;
                body.name = "Player " + (seat + 1);
                float scale = BodyHeight / DummyHeight;
                body.localScale = Vector3.one * scale;
                body.SetPositionAndRotation(-toward * (apothem + BackFromEdge) + Vector3.up * Floor, Quaternion.LookRotation(toward));
                InkBody(body);
                var animator = body.GetComponent<Animator>();
                if (animator != null)
                {
                    PoseArms(animator, toward, scale);
                    animator.enabled = false;   // keep the pose; the pack ships without a controller
                }
                seats[seat] = new Seat { Body = body, Cards = HoldCards(body, animator, toward, scale) };
            }
            Sync(s);
        }

        /// <summary>How much darker the bodies are than the pack's bright colours.</summary>
        const float BodyShade = 0.62f;

        /// <summary>Darker shade of the player's colour plus a dark inverted-hull outline (extra material slot).</summary>
        void InkBody(Transform body)
        {
            var outline = ModelKit.Instance != null ? ModelKit.Instance.OutlineHull : null;
            foreach (var r in body.GetComponentsInChildren<Renderer>())
            {
                // The pack uses Unlit/Texture with a colour-palette texture; swap to URP Lit tinted darker so the
                // bodies get shading and a deeper shade of the player's colour.
                var lit = Shader.Find("Universal Render Pipeline/Lit");
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null || lit == null) continue;
                    var m = new Material(lit) { name = src.name + " (dark)" };
                    m.SetTexture("_BaseMap", src.mainTexture);
                    // Each colour is the same palette texture at a different offset.
                    m.SetTextureOffset("_BaseMap", src.mainTextureOffset);
                    m.SetTextureScale("_BaseMap", src.mainTextureScale);
                    m.SetColor("_BaseColor", new Color(BodyShade, BodyShade, BodyShade, 1));
                    m.SetFloat("_Smoothness", 0.25f);
                    mats[i] = m;
                }
                if (outline != null)
                {
                    System.Array.Resize(ref mats, mats.Length + 1);
                    mats[mats.Length - 1] = outline;   // an extra slot redraws the whole mesh with the outline
                }
                r.materials = mats;
                instanced.AddRange(mats);
            }
        }

        readonly List<Material> instanced = new List<Material>();

        /// <summary>Upper arms down and forward, forearms reaching onto the table edge in front of the body.</summary>
        static void PoseArms(Animator a, Vector3 toward, float scale)
        {
            var right = Vector3.Cross(Vector3.up, toward);
            foreach (int side in new[] { -1, 1 })
            {
                bool left = side < 0;
                var upper = a.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = a.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = a.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || lower == null || hand == null) continue;
                var shoulder = upper.position;
                var elbow = shoulder + Vector3.down * 0.24f * scale + toward * 0.10f * scale + right * side * 0.07f * scale;
                var wrist = new Vector3(0, 0.6f, 0) + Vector3.ProjectOnPlane(shoulder, Vector3.up) + toward * 0.36f * scale + right * side * 0.07f * scale;
                Aim(upper, lower.position, elbow);
                Aim(lower, hand.position, wrist);
            }
        }

        static void Aim(Transform bone, Vector3 childNow, Vector3 target) =>
            bone.rotation = Quaternion.FromToRotation(childNow - bone.position, target - bone.position) * bone.rotation;

        /// <summary>A holder between the hands, facing the player (so the viewer across the table sees the card backs).</summary>
        Transform HoldCards(Transform body, Animator a, Vector3 toward, float scale)
        {
            var holder = new GameObject("Cards").transform;
            holder.SetParent(transform, false);
            Vector3 centre = body.position + Vector3.up * BodyHeight * 0.62f + toward * 0.30f * scale;
            if (a != null)
            {
                var l = a.GetBoneTransform(HumanBodyBones.LeftHand);
                var r = a.GetBoneTransform(HumanBodyBones.RightHand);
                if (l != null && r != null) centre = (l.position + r.position) / 2 + Vector3.up * 0.9f;
            }
            // Card faces point back at the holder; tilted up a little like a hand of cards.
            holder.SetPositionAndRotation(centre, Quaternion.LookRotation(toward) * Quaternion.Euler(-20, 0, 0));
            return holder;
        }

        /// <summary>Updates each opponent's fan to their current card count.</summary>
        public void Sync(GameState s)
        {
            foreach (var pair in seats)
            {
                int count = Mathf.Min(s.Players[pair.Key].CardCount, MaxCardsShown);
                if (count == pair.Value.Shown) continue;
                pair.Value.Shown = count;
                var holder = pair.Value.Cards;
                for (int i = holder.childCount - 1; i >= 0; i--) Destroy(holder.GetChild(i).gameObject);
                for (int i = 0; i < count; i++)
                {
                    float fan = count == 1 ? 0 : 2f * i / (count - 1) - 1;
                    var card = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Destroy(card.GetComponent<Collider>());
                    card.name = "Card back";
                    card.transform.SetParent(holder, false);
                    // Quads face -Z; rotate so the textured side faces away from the holder (toward the viewer).
                    card.transform.localRotation = Quaternion.Euler(0, 0, -fan * 22f);
                    card.transform.localPosition = card.transform.localRotation * new Vector3(0, 0.55f, 0) + new Vector3(fan * 0.35f, -0.55f, -0.01f * i);
                    card.transform.localScale = new Vector3(0.72f, 1.1f, 1f);
                    card.GetComponent<Renderer>().sharedMaterial = CardMaterial();
                }
            }
        }

        Material CardMaterial()
        {
            if (cardMaterial != null) return cardMaterial;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            cardMaterial = new Material(shader) { name = "Card back (runtime)" };
            var back = ModelKit.Instance != null ? ModelKit.Instance.CardBack : null;
            if (back != null)
            {
                if (cardMaterial.HasProperty("_BaseMap")) cardMaterial.SetTexture("_BaseMap", back);
                cardMaterial.mainTexture = back;
            }
            if (cardMaterial.HasProperty("_Cull")) cardMaterial.SetFloat("_Cull", 0);   // visible from both sides
            return cardMaterial;
        }

        void OnDestroy()
        {
            if (cardMaterial != null) Destroy(cardMaterial);
            var outline = ModelKit.Instance != null ? ModelKit.Instance.OutlineHull : null;
            foreach (var m in instanced) if (m != null && m != outline) Destroy(m);
        }
    }
}
