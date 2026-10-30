using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FriendslopHexGame.Game.Editor
{
    /// <summary>Fills Resources/ModelKit with every FBX in Assets/Art/Tiles.</summary>
    public static class ModelKitBuilder
    {
        const string KitPath = "Assets/Resources/ModelKit.asset";
        const string ModelFolder = "Assets/Art/Tiles";

        [MenuItem("Tools/Friendslop Hex Game/Rebuild Model Kit")]
        public static void Rebuild()
        {
            var kit = AssetDatabase.LoadAssetAtPath<ModelKit>(KitPath);
            if (kit == null)
            {
                Directory.CreateDirectory("Assets/Resources");
                kit = ScriptableObject.CreateInstance<ModelKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }
            kit.Models = AssetDatabase.FindAssets("t:Model", new[] { ModelFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p)
                .Select(p => new ModelKit.Entry { Name = Path.GetFileNameWithoutExtension(p), Model = AssetDatabase.LoadAssetAtPath<GameObject>(p) })
                .ToList();
            kit.Marker = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Outline.mat");
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log($"Model kit: {kit.Models.Count} models.");
        }
    }
}
