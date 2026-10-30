using System;
using System.Collections.Generic;
using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// The board models from Assets/Art/Tiles, by asset name, so runtime code can spawn them without the FBX files
    /// living in Resources. The asset is Resources/ModelKit; Tools > Friendslop Hex Game > Rebuild Model Kit refills it.
    /// </summary>
    [CreateAssetMenu(menuName = "Friendslop Hex Game/Model Kit")]
    public sealed class ModelKit : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string Name;
            public GameObject Model;
        }

        public List<Entry> Models = new List<Entry>();
        /// <summary>Material for highlight markers (an unlit material whose _BaseColor gets tinted).</summary>
        public Material Marker;

        [Header("Menu and lobby art (Assets/Art/Textures/UI)")]
        public Texture2D MenuBackground;
        public Texture2D LobbyBackground;
        public Texture2D Title;
        public Texture2D Panel;
        public Texture2D ButtonNormal, ButtonHover, ButtonPressed, ButtonDisabled;
        public Texture2D HexBadge;
        public Texture2D Vignette;
        /// <summary>Lobby seat-card renders, one per piece set (indexed like <see cref="PieceSets.Names"/>).</summary>
        public Texture2D[] PiecePreviews = new Texture2D[0];
        public Texture2D BoardPreviewStandard, BoardPreviewExtended;
        /// <summary>Opponent bodies (Kevin Iglesias Human Character Dummy), indexed like <see cref="PieceSets.ColourNames"/>.</summary>
        public GameObject[] PlayerModelsMale = new GameObject[0], PlayerModelsFemale = new GameObject[0];

        /// <summary>Outline material for skinned bodies (Friendslop/Outline Hull shader).</summary>
        public Material OutlineHull;

        public GameObject PlayerModel(int set, bool female)
        {
            var list = female ? PlayerModelsFemale : PlayerModelsMale;
            return set >= 0 && set < list.Length ? list[set] : null;
        }

        /// <summary>Building-costs reference card with Buy buttons, and the resource card back shown for other players' hands.</summary>
        public Texture2D BuildCosts, CardBack;
        /// <summary>Rigged hand (Asset Store "Stylized - Simple Hands") posed in code to carry the robber.</summary>
        public GameObject GrabHandPrefab;
        /// <summary>Card-holding hand drawn with the fan: palm behind the cards, thumb in front.</summary>
        public Texture2D HandBack, HandThumb;
        /// <summary>Skybox of the room around the table during play (Art/Materials/M_RoomSkybox).</summary>
        public Material RoomSkybox;

        public Texture2D PiecePreview(int set) => set >= 0 && set < PiecePreviews.Length ? PiecePreviews[set] : null;

        Dictionary<string, GameObject> byName;
        static ModelKit instance;

        public static ModelKit Instance => instance != null ? instance : instance = Resources.Load<ModelKit>("ModelKit");

        public GameObject Get(string name)
        {
            if (byName == null)
            {
                byName = new Dictionary<string, GameObject>();
                foreach (var e in Models)
                    if (e.Model != null) byName[e.Name] = e.Model;
            }
            if (byName.TryGetValue(name, out var model)) return model;
            Debug.LogWarning("Model kit has no " + name);
            return null;
        }
    }

    /// <summary>The six piece style sets; each set's material fixes the player's colour.</summary>
    public static class PieceSets
    {
        public static readonly string[] Names = { "Frontier", "Medieval", "Aztec", "Castle", "Village", "Round" };
        public static readonly string[] ColourNames = { "Red", "Blue", "Yellow", "White", "Orange", "Green" };
        /// <summary>UI colours close to each set's player material.</summary>
        public static readonly Color[] Colours =
        {
            new Color(0.92f, 0.09f, 0.07f), new Color(0.08f, 0.33f, 0.95f), new Color(1.00f, 0.85f, 0.04f),
            new Color(0.97f, 0.97f, 0.95f), new Color(1.00f, 0.46f, 0.04f), new Color(0.10f, 0.72f, 0.26f),
        };

        public static int Count => Names.Length;

        public static string Model(int set, string piece) => $"SM_Piece_{Names[Mathf.Clamp(set, 0, Count - 1)]}_{piece}";
    }
}
