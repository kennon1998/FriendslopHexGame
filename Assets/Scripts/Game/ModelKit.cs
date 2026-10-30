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
            new Color(0.80f, 0.16f, 0.14f), new Color(0.16f, 0.36f, 0.80f), new Color(0.95f, 0.80f, 0.20f),
            new Color(0.93f, 0.93f, 0.90f), new Color(0.95f, 0.52f, 0.14f), new Color(0.22f, 0.62f, 0.26f),
        };

        public static int Count => Names.Length;

        public static string Model(int set, string piece) => $"SM_Piece_{Names[Mathf.Clamp(set, 0, Count - 1)]}_{piece}";
    }
}
