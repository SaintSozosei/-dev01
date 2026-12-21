using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UmbraReach.Colony;

namespace UmbraReach.UI
{
    /// <summary>
    /// Adds the Plague Inc.-style polish layer (news ticker, outbreak meter, sector bubbles) to any loaded scene
    /// that has the level HUD, at runtime. Nothing is saved into MainMenu, ColonyOutpost_Level1 or EndScreen,
    /// so the generated scenes and their references stay exactly as the scene builder made them.
    /// Remove this file to turn the whole layer off.
    /// </summary>
    internal static class PlagueOverlayBootstrap
    {
        private const float OverlaySortingOrder = 15f; // above HUD (0) and Colony Map (10), below Shop/Pause/Briefing

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Attach();

        private static void Attach()
        {
            HUDController hud = Object.FindAnyObjectByType<HUDController>();
            if (hud == null) return;                                         // menus and end screen: nothing to add
            if (Object.FindAnyObjectByType<NewsTickerUI>() != null) return;  // already attached for this scene

            var hudDoc = hud.GetComponent<UIDocument>();
            if (hudDoc == null || hudDoc.panelSettings == null) return;
            Transform parent = hud.transform.parent;

            var ui = new GameObject("UI_PlagueOverlay");
            ui.SetActive(false); // configure UIDocument before its OnEnable runs
            if (parent != null) ui.transform.SetParent(parent, false);
            var doc = ui.AddComponent<UIDocument>();
            doc.panelSettings = hudDoc.panelSettings;
            doc.sortingOrder = OverlaySortingOrder;
            ui.AddComponent<NewsTickerUI>();
            ui.AddComponent<OutbreakMeterUI>();
            ui.SetActive(true);

            // Share the HUD's theme (fonts, .ur-panel) so the new widgets match.
            if (hudDoc.rootVisualElement != null && doc.rootVisualElement != null)
            {
                var src = hudDoc.rootVisualElement.styleSheets;
                for (int i = 0; i < src.count; i++)
                    doc.rootVisualElement.styleSheets.Add(src[i]);
            }

            if (AnomalyManager.Instance != null || Object.FindAnyObjectByType<AnomalyManager>() != null)
                new GameObject("SectorBubbles").AddComponent<SectorBubbleSpawner>();
        }
    }
}
