using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.UI
{
    /// <summary>
    /// EndScreen scene controller (GDD §5.7 & §6.3):
    /// Renders Win ("CANYON STABILIZED" + 1-3 star rating + Day backdrop)
    /// or Lose ("MERIDIAN STATION LOST" + exact reason + Eclipse backdrop), full stats, and Retry / Main Menu / Quit.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class EndScreenController : MonoBehaviour
    {
        [SerializeField] private StyleSheet themeStyleSheet;
        [SerializeField] private string levelSceneName = "ColonyOutpost_Level1";
        [SerializeField] private string mainMenuSceneName = "MainMenu";
        [SerializeField] private CycleManager backdropCycle;

        private UIDocument _doc;

        private void OnEnable()
        {
            Time.timeScale = 1f;
            _doc = GetComponent<UIDocument>();
            BuildLayout();
        }

        private void Start()
        {
            if (backdropCycle == null) backdropCycle = FindAnyObjectByType<CycleManager>();
            if (backdropCycle != null)
            {
                bool won = GameSession.Outcome == RunOutcome.Win;
                backdropCycle.ForceStaticWeight(won ? 0f : 1f);
            }
        }

        public void SetStyleSheet(StyleSheet ss) => themeStyleSheet = ss;

        private void BuildLayout()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;
            root.Clear();
            if (themeStyleSheet != null) root.styleSheets.Add(themeStyleSheet);

            bool won = GameSession.Outcome == RunOutcome.Win;

            var center = new VisualElement();
            center.AddToClassList("ur-root");
            center.style.alignItems = Align.Center;
            center.style.justifyContent = Justify.Center;
            root.Add(center);

            var card = new VisualElement();
            card.AddToClassList("ur-modal-card");
            card.style.width = 580;
            center.Add(card);

            var headline = new Label(won ? "CANYON STABILIZED" : "MERIDIAN STATION LOST");
            headline.AddToClassList("ur-title");
            headline.style.color = won ? UmbraPalette.CrystalEclipse : UmbraPalette.HostileEclipse;
            card.Add(headline);

            if (won)
            {
                int stars = GameSession.ComputeStarRating();
                string starText = new string('★', stars) + new string('☆', 3 - stars);
                var starLbl = new Label($"RATING: {starText}  ({stars}/3 Stars)");
                starLbl.style.fontSize = 22;
                starLbl.style.color = UmbraPalette.ShuttleRingEclipse;
                starLbl.style.marginBottom = 10;
                card.Add(starLbl);
            }
            else
            {
                var reasonLbl = new Label(GameSession.GetLossReasonHeadline(GameSession.LossReason));
                reasonLbl.style.fontSize = 17;
                reasonLbl.style.color = UmbraPalette.AlertYellow;
                reasonLbl.style.whiteSpace = WhiteSpace.Normal;
                reasonLbl.style.marginBottom = 12;
                card.Add(reasonLbl);
            }

            string diffName = GameSession.ActiveProfile != null
                ? GameSession.ActiveProfile.displayName
                : GameSession.SelectedDifficulty.ToString();

            var statsBox = new Label(
                $"Mission Time:        {GameManager.FormatTime(GameSession.ElapsedTimeSeconds)}\n" +
                $"Difficulty:          {diffName}\n" +
                $"Sectors Saved:       {GameSession.SectorsSaved} / 6\n" +
                $"Stage Reached:       {GameSession.HighestStageReached} / 3\n" +
                $"Shards Collected:    {GameSession.TotalShardsCollected}\n" +
                $"Upgrades Installed:  {GameSession.UpgradesBought} / 6\n" +
                $"Drone Hits Taken:    {GameSession.DroneHitsTaken}");
            statsBox.AddToClassList("ur-panel");
            statsBox.style.fontSize = 15;
            statsBox.style.marginBottom = 16;
            card.Add(statsBox);

            AddBtn(card, won ? "Play Again" : "Retry Level", () =>
            {
                GameSession.ResetRunStats();
                SceneManager.LoadScene(levelSceneName);
            }, true);

            AddBtn(card, "Main Menu", () =>
            {
                GameSession.SkipSplashOnNextMenuReturn = true;
                SceneManager.LoadScene(mainMenuSceneName);
            });

            AddBtn(card, "Quit", () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }, false, true);
        }

        private static void AddBtn(VisualElement parent, string text, System.Action onClick, bool primary = false, bool danger = false)
        {
            var btn = new Button(() =>
            {
                ProceduralAudioManager.Instance?.PlayUiClick();
                onClick?.Invoke();
            })
            { text = text };
            btn.AddToClassList("ur-btn");
            if (primary) btn.AddToClassList("ur-btn-primary");
            if (danger) btn.AddToClassList("ur-btn-danger");
            parent.Add(btn);
        }
    }
}
