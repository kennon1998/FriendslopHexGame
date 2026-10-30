using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FriendslopHexGame.Game.Editor
{
    /// <summary>Fills Resources/ModelKit with every FBX in Assets/Art/Tiles and the menu textures in Assets/Art/Textures/UI.</summary>
    public static class ModelKitBuilder
    {
        const string KitPath = "Assets/Resources/ModelKit.asset";
        const string ModelFolder = "Assets/Art/Tiles";
        const string UiFolder = "Assets/Art/Textures/UI";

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
            Texture2D UiTexture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{UiFolder}/{name}.png");
            kit.MenuBackground = UiTexture("T_UI_MenuBackground");
            kit.LobbyBackground = UiTexture("T_UI_LobbyBackground");
            kit.Title = UiTexture("T_UI_Title");
            kit.Panel = UiTexture("T_UI_Panel");
            kit.ButtonNormal = UiTexture("T_UI_Button_Normal");
            kit.ButtonHover = UiTexture("T_UI_Button_Hover");
            kit.ButtonPressed = UiTexture("T_UI_Button_Pressed");
            kit.ButtonDisabled = UiTexture("T_UI_Button_Disabled");
            kit.HexBadge = UiTexture("T_UI_HexBadge");
            kit.Vignette = UiTexture("T_UI_Vignette");
            kit.PiecePreviews = PieceSets.ColourNames.Select(c => UiTexture("T_UI_Piece_" + c)).ToArray();
            kit.BoardPreviewStandard = UiTexture("T_UI_Board_Standard");
            kit.BoardPreviewExtended = UiTexture("T_UI_Board_Extended");
            kit.GrabHandPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SimpleHands/Prefabs/WhiteHand.prefab");
            const string dummies = "Assets/Kevin Iglesias/Human Character Dummy/Prefabs";
            GameObject Dummy(string sex, string colour) => AssetDatabase.LoadAssetAtPath<GameObject>($"{dummies}/HumanDummy_{sex} {colour}.prefab");
            kit.PlayerModelsMale = PieceSets.ColourNames.Select(c => Dummy("M", c)).ToArray();
            kit.PlayerModelsFemale = PieceSets.ColourNames.Select(c => Dummy("F", c)).ToArray();
            kit.OutlineHull = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_OutlineHull.mat");
            kit.BuildCosts = UiTexture("T_UI_BuildCosts");
            kit.CardBack = UiTexture("T_UI_CardBack");
            kit.HandBack = UiTexture("T_UI_HandBack");
            kit.HandThumb = UiTexture("T_UI_HandThumb");
            kit.RoomSkybox =AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_RoomSkybox.mat");
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log($"Model kit: {kit.Models.Count} models.");
        }
    }
}
