using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.UI
{
    /// <summary>
    /// MainMenu scene controller (GDD §5.2, §5.3 & §6.1):
    /// Auto-skippable Splash (2.5s / any key) -> Main Menu -> Difficulty Select (Cadet / Colonist / Commander)
    /// -> Options -> How to Play -> Credits (including TRAPPIST-1e science & creative license note).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MainMenuController : MonoBehaviour
    {
        [SerializeField] private StyleSheet themeStyleSheet;
        [SerializeField] private string levelSceneName = "ColonyOutpost_Level1";
        [SerializeField] private float splashDuration = 2.5f;

        private UIDocument _doc;
        private VisualElement _splashPanel;
        private VisualElement _mainPanel;
        private VisualElement _difficultyPanel;
        private VisualElement _optionsPanel;
        private VisualElement _howToPanel;
        private VisualElement _creditsPanel;

        private bool _inSplash;
        private float _splashTimer;

        private void OnEnable()
        {
            Time.timeScale = 1f;
            _doc = GetComponent<UIDocument>();
            BuildLayout();
        }

        private void Start()
        {
            if (ProceduralAudioManager.Instance == null)
            {
                var audioGo = new GameObject("AudioManager");
                audioGo.AddComponent<ProceduralAudioManager>();
            }

            if (GameSession.SkipSplashOnNextMenuReturn)
            {
                GameSession.SkipSplashOnNextMenuReturn = false;
                ShowOnly(_mainPanel);
            }
            else
            {
                _inSplash = true;
                _splashTimer = splashDuration;
                ShowOnly(_splashPanel);
            }
        }

        public void SetStyleSheet(StyleSheet ss) => themeStyleSheet = ss;

        private void Update()
        {
            if (!_inSplash) return;

            _splashTimer -= Time.unscaledDeltaTime;
            bool anyKey = (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
                       || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);

            if (_splashTimer <= 0f || anyKey)
            {
                _inSplash = false;
                ShowOnly(_mainPanel);
            }
        }

        private void BuildLayout()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;
            root.Clear();
            if (themeStyleSheet != null) root.styleSheets.Add(themeStyleSheet);

            var container = new VisualElement();
            container.AddToClassList("ur-root");
            container.style.alignItems = Align.Center;
            container.style.justifyContent = Justify.Center;
            root.Add(container);

            // 1. Splash Panel
            _splashPanel = new VisualElement();
            _splashPanel.AddToClassList("ur-modal-card");
            _splashPanel.style.width = 560;
            _splashPanel.style.alignItems = Align.Center;
            container.Add(_splashPanel);

            var splashTag = new Label("MERIDIAN COLONY SURVIVAL INITIATIVE");
            splashTag.AddToClassList("ur-section-header");
            _splashPanel.Add(splashTag);

            var splashTitle = new Label("UMBRA REACH");
            splashTitle.AddToClassList("ur-title");
            splashTitle.style.fontSize = 44;
            _splashPanel.Add(splashTitle);

            var splashSub = new Label("A TRAPPIST-1e Colony Survival · Press Any Key");
            splashSub.AddToClassList("ur-muted");
            _splashPanel.Add(splashSub);

            // 2. Main Menu Panel
            _mainPanel = new VisualElement();
            _mainPanel.AddToClassList("ur-modal-card");
            _mainPanel.style.width = 460;
            container.Add(_mainPanel);

            var title = new Label("UMBRA REACH");
            title.AddToClassList("ur-title");
            title.style.fontSize = 38;
            _mainPanel.Add(title);

            var sub = new Label("TRAPPIST-1e // MERIDIAN STATION");
            sub.AddToClassList("ur-subtitle");
            _mainPanel.Add(sub);

            AddMenuButton(_mainPanel, "Start Mission", () => ShowOnly(_difficultyPanel), true);
            AddMenuButton(_mainPanel, "Options", () => ShowOnly(_optionsPanel));
            AddMenuButton(_mainPanel, "How to Play", () => ShowOnly(_howToPanel));
            AddMenuButton(_mainPanel, "Credits & Science Note", () => ShowOnly(_creditsPanel));
            AddMenuButton(_mainPanel, "Quit", QuitApp, false, true);

            // 3. Difficulty Select Panel
            _difficultyPanel = new VisualElement();
            _difficultyPanel.AddToClassList("ur-modal-card");
            _difficultyPanel.style.width = 760;
            container.Add(_difficultyPanel);

            var dTitle = new Label("SELECT MISSION DIFFICULTY");
            dTitle.AddToClassList("ur-section-header");
            dTitle.style.fontSize = 20;
            _difficultyPanel.Add(dTitle);

            var cardRow = new VisualElement();
            cardRow.style.flexDirection = FlexDirection.Row;
            cardRow.style.justifyContent = Justify.SpaceBetween;
            cardRow.style.marginTop = 8;
            cardRow.style.marginBottom = 10;
            _difficultyPanel.Add(cardRow);

            AddDifficultyCard(cardRow, DifficultyTier.Cadet, "CADET (Easy)",
                "• O2 Drain: 0.75x\n• Bloom Spread: 0.30%/s\n• Drones: 4 / 6 u/s\n• Starting Energy: 75%");
            AddDifficultyCard(cardRow, DifficultyTier.Colonist, "COLONIST (Normal)",
                "• O2 Drain: 1.0x\n• Bloom Spread: 0.40%/s\n• Drones: 5 / 7.5 u/s\n• Starting Energy: 60%");
            AddDifficultyCard(cardRow, DifficultyTier.Commander, "COMMANDER (Hard)",
                "• O2 Drain: 1.3x\n• Bloom Spread: 0.55%/s\n• Drones outrun base shuttle!\n• Starting Energy: 45%");

            AddMenuButton(_difficultyPanel, "Back", () => ShowOnly(_mainPanel));

            // 4. Options Panel
            _optionsPanel = new VisualElement();
            _optionsPanel.AddToClassList("ur-modal-card");
            _optionsPanel.style.width = 560;
            _optionsPanel.Add(PauseMenuController.BuildOptionsPanel(() => ShowOnly(_mainPanel)));
            container.Add(_optionsPanel);

            // 5. How To Play Panel
            _howToPanel = new VisualElement();
            _howToPanel.AddToClassList("ur-modal-card");
            _howToPanel.style.width = 640;
            _howToPanel.Add(PauseMenuController.BuildHowToPlayPanel(() => ShowOnly(_mainPanel)));
            container.Add(_howToPanel);

            // 6. Credits Panel
            _creditsPanel = new VisualElement();
            _creditsPanel.AddToClassList("ur-modal-card");
            _creditsPanel.style.width = 620;
            container.Add(_creditsPanel);

            var cHdr = new Label("CREDITS & EXOPLANET SCIENCE BASIS");
            cHdr.AddToClassList("ur-section-header");
            _creditsPanel.Add(cHdr);

            var cBody = new Label(
                "UMBRA REACH — Unity 3D (URP) Course Deliverable\n\n" +
                "SCIENCE BASIS (NASA TRAPPIST-1 System):\n" +
                "• TRAPPIST-1 is an ultracool red dwarf ~40 light-years away in Aquarius with 7 Earth-sized planets.\n" +
                "• TRAPPIST-1e sits inside the habitable zone (~0.92 Earth radius, ~6.1-day orbit) and is likely tidally locked.\n\n" +
                "CREATIVE LICENSE:\n" +
                "• Meridian Station is built on the terminator band; gameplay Day/Eclipse cycles represent planetary libration and sibling planet conjunctions (TRAPPIST-1d & 1f) compressed to 3-minute cycles.\n" +
                "• Atmospheric shield spectral-corrects daylight cool-teal; eclipses reveal warm amber red-dwarf light.");
            cBody.AddToClassList("ur-muted");
            cBody.style.marginBottom = 14;
            _creditsPanel.Add(cBody);

            AddMenuButton(_creditsPanel, "Back", () => ShowOnly(_mainPanel), true);
        }

        private void AddDifficultyCard(VisualElement row, DifficultyTier tier, string title, string specs)
        {
            var card = new VisualElement();
            card.AddToClassList("ur-panel");
            card.style.width = 224;

            var lbl = new Label(title);
            lbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            lbl.style.color = tier == DifficultyTier.Commander ? UmbraPalette.HostileEclipse
                : (tier == DifficultyTier.Colonist ? UmbraPalette.CrystalEclipse : UmbraPalette.SafeGreen);
            lbl.style.marginBottom = 6;
            card.Add(lbl);

            var desc = new Label(specs);
            desc.AddToClassList("ur-muted");
            desc.style.fontSize = 13;
            desc.style.marginBottom = 10;
            card.Add(desc);

            AddMenuButton(card, "Deploy", () => LaunchDifficulty(tier), tier == DifficultyTier.Colonist);
            row.Add(card);
        }

        private void LaunchDifficulty(DifficultyTier tier)
        {
            GameSession.SelectedDifficulty = tier;
            GameSession.ResetRunStats();
            SceneManager.LoadScene(levelSceneName);
        }

        private void ShowOnly(VisualElement active)
        {
            _splashPanel.style.display = active == _splashPanel ? DisplayStyle.Flex : DisplayStyle.None;
            _mainPanel.style.display = active == _mainPanel ? DisplayStyle.Flex : DisplayStyle.None;
            _difficultyPanel.style.display = active == _difficultyPanel ? DisplayStyle.Flex : DisplayStyle.None;
            _optionsPanel.style.display = active == _optionsPanel ? DisplayStyle.Flex : DisplayStyle.None;
            _howToPanel.style.display = active == _howToPanel ? DisplayStyle.Flex : DisplayStyle.None;
            _creditsPanel.style.display = active == _creditsPanel ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void AddMenuButton(VisualElement parent, string text, System.Action onClick, bool primary = false, bool danger = false)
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

        private static void QuitApp()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
