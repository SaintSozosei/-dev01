using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Stylized End Screen with thematic Convergence Triumph (Violet/Amber) vs. Purge Defeat (Crimson/Slate)
    /// atmospheric tint over the live diorama, structured 2-column stat grid, and clean scene-flow buttons.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PlagueEndScreen : MonoBehaviour
    {
        [SerializeField] private StyleSheet theme;
        [SerializeField] private string levelScene = "ColonyOutpost_Level1";
        [SerializeField] private string menuScene = "MainMenu";

        public void SetTheme(StyleSheet styleSheet) => theme = styleSheet;

        private void Start()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            PlagueUIBlocker.Clear();
            UmbraReach.Audio.ProceduralAudioManager.Instance?.ResetAdaptiveState(true);

            var root = PlagueUIKit.Root(GetComponent<UIDocument>(), theme);
            if (root == null) return;

            bool won = PlagueSession.HasResult && PlagueSession.Won;
            Color primaryAccent = won ? UmbraUITheme.Violet : UmbraUITheme.Crimson;
            Color secondaryAccent = won ? UmbraUITheme.Amber : UmbraUITheme.Cyan;

            // Soft thematic atmospheric tint over the live diorama
            var wash = new VisualElement { pickingMode = PickingMode.Ignore };
            wash.style.position = Position.Absolute;
            wash.style.left = 0; wash.style.right = 0; wash.style.top = 0; wash.style.bottom = 0;
            wash.style.backgroundColor = won
                ? new Color(0.11f, 0.04f, 0.20f, 0.52f)
                : new Color(0.16f, 0.03f, 0.06f, 0.56f);
            root.Add(wash);

            var card = PlagueUIKit.Box(root, picking: true);
            UmbraUITheme.ApplyGlassPanel(card, primaryAccent, strong: true);
            card.style.position = Position.Absolute;
            card.style.left = Length.Percent(50); card.style.top = Length.Percent(50);
            card.style.translate = new Translate(Length.Percent(-50), Length.Percent(-50));
            card.style.width = 680;
            PlagueUIKit.Pad(card, 22, 28);

            string archetypeTag = !string.IsNullOrEmpty(PlagueSession.EndingArchetypeTag)
                ? PlagueSession.EndingArchetypeTag
                : (won ? "MISSION COMPLETE · TRAPPIST-1E" : "CONTAINMENT PROTOCOL COMPLETE");
            var tag = PlagueUIKit.Text(card, archetypeTag, 11, FontRole.Numeric, secondaryAccent);
            tag.style.unityTextAlign = TextAnchor.MiddleCenter;

            string archetype = !string.IsNullOrEmpty(PlagueSession.EndingArchetype)
                ? PlagueSession.EndingArchetype
                : (!PlagueSession.HasResult ? "NO RUN RECORDED" : won ? "TOTAL CONVERGENCE" : PlagueSession.Headline);
            var h = PlagueUIKit.Text(card, archetype, 34, FontRole.Display, primaryAccent);
            h.style.unityTextAlign = TextAnchor.MiddleCenter;
            h.style.marginTop = 4;

            var rule = new VisualElement { pickingMode = PickingMode.Ignore };
            rule.style.height = 2; rule.style.width = Length.Percent(100);
            rule.style.marginTop = 8; rule.style.marginBottom = 10;
            rule.style.backgroundColor = new Color(primaryAccent.r, primaryAccent.g, primaryAccent.b, 0.65f);
            card.Add(rule);

            var sub = PlagueUIKit.Text(card, won ? "The Umbral Bloom has assimilated Meridian Station." : PlagueSession.HasResult ? "The colony purged the outbreak." : "Launch a run from Main Menu.",
                16, true, UmbraUITheme.TextPrimary);
            sub.style.unityTextAlign = TextAnchor.MiddleCenter;
            var reason = PlagueUIKit.Para(card, PlagueSession.Reason, 13, UmbraUITheme.TextMuted);
            reason.style.unityTextAlign = TextAnchor.MiddleCenter;
            reason.style.marginTop = 4;
            reason.style.marginBottom = 16;

            if (PlagueSession.HasResult)
            {
                var inv = CultureInfo.InvariantCulture;
                int m = Mathf.FloorToInt(PlagueSession.TimeSeconds / 60f);
                int s = Mathf.FloorToInt(PlagueSession.TimeSeconds % 60f);

                var grid = PlagueUIKit.Box(card, row: true);
                grid.style.flexWrap = Wrap.Wrap;
                grid.style.justifyContent = Justify.SpaceBetween;
                grid.style.marginBottom = 12;

                StatTile(grid, "ELAPSED TIME", $"{m.ToString(inv)}:{s.ToString("00", inv)}", UmbraUITheme.Cyan);
                StatTile(grid, "HEXES CONVERTED", $"{PlagueSession.SectorsConverted.ToString(inv)} / 7", UmbraUITheme.Violet);
                StatTile(grid, "EVOLUTIONS", $"{PlagueSession.UpgradesBought.ToString(inv)} / 14", UmbraUITheme.Violet);
                StatTile(grid, "PEAK ALERT", PlagueCulture.Pct(PlagueSession.PeakAlert), UmbraUITheme.Amber);
                StatTile(grid, "FINAL BLOOM / PURGE", $"{PlagueCulture.Pct(PlagueSession.FinalBloom)} / {PlagueCulture.Pct(PlagueSession.FinalPurge)}", UmbraUITheme.TextPrimary);
                StatTile(grid, "BUBBLES POPPED", PlagueSession.BubblesPopped.ToString(inv), UmbraUITheme.Amber);
                StatTile(grid, "PATIENT ZERO", PlagueSession.PatientZero, UmbraUITheme.Cyan);
                StatTile(grid, "SHUTTLES INTERCEPTED", PlagueSession.ShuttlesJammed.ToString(inv), UmbraUITheme.Mint);
            }

            var row = PlagueUIKit.Box(card, row: true);
            row.style.justifyContent = Justify.Center;
            row.style.marginTop = 10;
            PlagueUIKit.Btn(row, "PLAY AGAIN", () => PlagueSceneFlow.Load(levelScene), true, 180f, 46f, 16).style.marginRight = 10;
            PlagueUIKit.Btn(row, "MAIN MENU", () => PlagueSceneFlow.Load(menuScene), false, 156f, 46f, 15).style.marginRight = 10;
            PlagueUIKit.Btn(row, "QUIT", Quit, false, 108f, 46f, 14);
        }

        private static void StatTile(VisualElement grid, string label, string value, Color accent)
        {
            var tile = PlagueUIKit.Box(grid);
            tile.style.width = Length.Percent(48.8f);
            tile.style.marginBottom = 8;
            tile.style.backgroundColor = new Color(0.03f, 0.08f, 0.12f, 0.85f);
            tile.style.borderLeftWidth = 3;
            tile.style.borderLeftColor = accent;
            PlagueUIKit.Border(tile, new Color(1f, 1f, 1f, 0.12f), 1f, 4f);
            tile.style.borderLeftWidth = 3;
            tile.style.borderLeftColor = accent;
            PlagueUIKit.Pad(tile, 6, 10);
            PlagueUIKit.Text(tile, label, 10, FontRole.Numeric, UmbraUITheme.TextMuted);
            PlagueUIKit.Text(tile, value, 15, FontRole.Numeric, accent);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
