using UnityEngine;

namespace FriendslopHexGame.Game
{
    /// <summary>Pressing Play in any scene opens the main menu; no scene setup needed.</summary>
    static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (Object.FindAnyObjectByType<MainMenu>() != null) return;
            new GameObject("Friendslop Hex Game").AddComponent<MainMenu>();
        }
    }
}
