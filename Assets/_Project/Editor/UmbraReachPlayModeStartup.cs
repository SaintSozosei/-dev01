using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UmbraReach.PlagueEditor
{
    /// <summary>
    /// Ensures pressing Play anywhere in Unity Editor starts at Assets/_Project/Scenes/MainMenu.unity
    /// (matching the standalone Windows .exe), toggled via Umbra Reach ▸ Always Play From MainMenu (ON by default).
    /// </summary>
    [InitializeOnLoad]
    public static class UmbraReachPlayModeStartup
    {
        private const string MenuPath = "Umbra Reach/Always Play From MainMenu";
        private const string PrefKey = "UmbraReach_AlwaysPlayFromMainMenu";
        private const string MainMenuPath = "Assets/_Project/Scenes/MainMenu.unity";

        static UmbraReachPlayModeStartup()
        {
            EditorApplication.delayCall += ApplyStartScene;
        }

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set
            {
                EditorPrefs.SetBool(PrefKey, value);
                ApplyStartScene();
            }
        }

        [MenuItem(MenuPath, false, 20)]
        private static void ToggleMenu()
        {
            Enabled = !Enabled;
            Debug.Log($"[UmbraReach] Always Play From MainMenu: {(Enabled ? "ON" : "OFF")}");
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateToggleMenu()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }

        public static void ApplyStartScene()
        {
            if (Enabled)
            {
                SceneAsset menu = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuPath);
                if (menu != null)
                {
                    EditorSceneManager.playModeStartScene = menu;
                }
            }
            else
            {
                EditorSceneManager.playModeStartScene = null;
            }
        }
    }
}
