using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Quest;
using UmbraReach.Shop;

namespace UmbraReach.UI
{
    /// <summary>
    /// Pause menu overlay (Esc / P) matching GDD §5.6:
    /// Shows run status, owned upgrades, LANTERN comms log, full Options panel, How to Play,
    /// Resume, Restart Level, Main Menu, and Quit.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PauseMenuController : MonoBehaviour
    {
        [SerializeField] private StyleSheet themeStyleSheet;

        private UIDocument _doc;
        private VisualElement _backdrop;
        private VisualElement _mainSection;
        private VisualElement _optionsSection;
        private VisualElement _howToSection;
        private Label _summaryLabel;
        private Label _upgradesLabel;
        private Label _commsLogLabel;

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            BuildLayout();
            if (GameManager.Instance != null)
                GameManager.Instance.OnStateChanged += HandleStateChanged;
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.OnStateChanged -= HandleStateChanged;
        }

        private void Start()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged -= HandleStateChanged;
                GameManager.Instance.OnStateChanged += HandleStateChanged;
            }
            HandleStateChanged(GameManager.Instance != null ? GameManager.Instance.State : GameState.Playing);
        }

        public void SetStyleSheet(StyleSheet ss) => themeStyleSheet = ss;

        private void BuildLayout()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;
            root.Clear();
            if (themeStyleSheet != null) root.styleSheets.Add(themeStyleSheet);

            _backdrop = new VisualElement();
            _backdrop.AddToClassList("ur-modal-backdrop");
            root.Add(_backdrop);

            var card = new VisualElement();
            card.AddToClassList("ur-modal-card");
            card.style.width = 620;
            _backdrop.Add(card);

            var title = new Label("MISSION PAUSED");
            title.AddToClassList("ur-title");
            card.Add(title);

            // Main Pause Section
            _mainSection = new VisualElement();
            card.Add(_mainSection);

            _summaryLabel = new Label("Difficulty: Colonist · Time: 00:00");
            _summaryLabel.AddToClassList("ur-subtitle");
            _mainSection.Add(_summaryLabel);

            _upgradesLabel = new Label("Upgrades Installed: None");
            _upgradesLabel.AddToClassList("ur-muted");
            _upgradesLabel.style.marginBottom = 8;
            _mainSection.Add(_upgradesLabel);

            _commsLogLabel = new Label("Recent LANTERN Comms:\n—");
            _commsLogLabel.AddToClassList("ur-panel");
            _commsLogLabel.style.fontSize = 13;
            _commsLogLabel.style.whiteSpace = WhiteSpace.Normal;
            _commsLogLabel.style.marginBottom = 10;
            _mainSection.Add(_commsLogLabel);

            AddButton(_mainSection, "Resume Flight [ESC]", () => GameManager.Instance?.TogglePause(), true);
            AddButton(_mainSection, "Options (Speed / Audio / Accessibility)", () => ShowSubSection(_optionsSection));
            AddButton(_mainSection, "How to Play", () => ShowSubSection(_howToSection));
            AddButton(_mainSection, "Restart Level", () => GameManager.Instance?.RestartLevel());
            AddButton(_mainSection, "Main Menu", () => GameManager.Instance?.ReturnToMainMenu());
            AddButton(_mainSection, "Quit Game", () => GameManager.Instance?.QuitGame(), false, true);

            // Options Sub-section
            _optionsSection = BuildOptionsPanel(() => ShowSubSection(_mainSection));
            card.Add(_optionsSection);

            // How to Play Sub-section
            _howToSection = BuildHowToPlayPanel(() => ShowSubSection(_mainSection));
            card.Add(_howToSection);

            ShowSubSection(_mainSection);
        }

        private void ShowSubSection(VisualElement active)
        {
            _mainSection.style.display = active == _mainSection ? DisplayStyle.Flex : DisplayStyle.None;
            _optionsSection.style.display = active == _optionsSection ? DisplayStyle.Flex : DisplayStyle.None;
            _howToSection.style.display = active == _howToSection ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void HandleStateChanged(GameState state)
        {
            bool show = state == GameState.Paused;
            if (_backdrop != null)
                _backdrop.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

            if (!show) return;
            ShowSubSection(_mainSection);
            RefreshSummary();
        }

        private void RefreshSummary()
        {
            if (GameManager.Instance == null) return;
            string diff = GameManager.Instance.ActiveDifficulty != null ? GameManager.Instance.ActiveDifficulty.displayName : "Colonist";
            string stage = QuestManager.Instance != null ? QuestManager.Instance.GetStageHeader() : "STAGE 1/3";
            _summaryLabel.text = $"{diff.ToUpperInvariant()}  ·  {GameManager.FormatTime(GameManager.Instance.ElapsedSeconds)}  ·  {stage}";

            var upg = FindAnyObjectByType<UpgradeManager>();
            var owned = upg != null ? upg.GetOwnedUpgradeNames() : null;
            _upgradesLabel.text = owned != null && owned.Count > 0
                ? "Upgrades Installed: " + string.Join(", ", owned)
                : "Upgrades Installed: None (Dock at Landing Pads to upgrade)";

            var history = GameManager.Instance.CommsHistory;
            int start = Mathf.Max(0, history.Count - 4);
            string log = "LANTERN Comms Log:";
            for (int i = start; i < history.Count; i++)
                log += "\n" + history[i];
            _commsLogLabel.text = log;
        }

        public static VisualElement BuildOptionsPanel(System.Action onBack)
        {
            var box = new VisualElement();

            var hdr = new Label("OPTIONS & ACCESSIBILITY");
            hdr.AddToClassList("ur-section-header");
            box.Add(hdr);

            var speedSlider = new Slider("Shuttle Speed Scale (0.75x - 1.25x)", 0.75f, 1.25f) { value = GameSession.PlayerSpeedScale };
            speedSlider.RegisterValueChangedCallback(e => GameSession.PlayerSpeedScale = e.newValue);
            box.Add(speedSlider);

            var masterSlider = new Slider("Master Volume", 0f, 1f) { value = GameSession.MasterVolume };
            masterSlider.RegisterValueChangedCallback(e => GameSession.MasterVolume = e.newValue);
            box.Add(masterSlider);

            var musicSlider = new Slider("Ambient Music Volume", 0f, 1f) { value = GameSession.MusicVolume };
            musicSlider.RegisterValueChangedCallback(e => GameSession.MusicVolume = e.newValue);
            box.Add(musicSlider);

            var sfxSlider = new Slider("SFX Volume", 0f, 1f) { value = GameSession.SfxVolume };
            sfxSlider.RegisterValueChangedCallback(e => GameSession.SfxVolume = e.newValue);
            box.Add(sfxSlider);

            var strictToggle = new Toggle("Strict 4-Way Movement (Disable Diagonals)") { value = GameSession.StrictFourWayMovement };
            strictToggle.RegisterValueChangedCallback(e => GameSession.StrictFourWayMovement = e.newValue);
            box.Add(strictToggle);

            var cbToggle = new Toggle("Color-Blind Hazard Patterns") { value = GameSession.ColorBlindPatterns };
            cbToggle.RegisterValueChangedCallback(e => GameSession.ColorBlindPatterns = e.newValue);
            box.Add(cbToggle);

            var shakeToggle = new Toggle("Camera Impact Screen Shake") { value = GameSession.ScreenShakeEnabled };
            shakeToggle.RegisterValueChangedCallback(e => GameSession.ScreenShakeEnabled = e.newValue);
            box.Add(shakeToggle);

            var tutToggle = new Toggle("Show Mission Briefing") { value = GameSession.ShowTutorialPrompts };
            tutToggle.RegisterValueChangedCallback(e => GameSession.ShowTutorialPrompts = e.newValue);
            box.Add(tutToggle);

            AddButton(box, "Back", onBack, true);
            return box;
        }

        public static VisualElement BuildHowToPlayPanel(System.Action onBack)
        {
            var box = new VisualElement();
            var hdr = new Label("HOW TO PLAY — UMBRA REACH");
            hdr.AddToClassList("ur-section-header");
            box.Add(hdr);

            var body = new Label(
                "CONTROLS:\n" +
                "• WASD / Arrow Keys — Fly KESTREL shuttle at 16m altitude\n" +
                "• Left Shift — Ion Boost (1.6x speed, consumes Energy)\n" +
                "• E (Press / Hold) — Interact with Pylons, Scrubbers, Consoles, Switches & Docking Pads\n" +
                "• Tab — Tactical view: camera zooms out over all 6 sectors + live outbreak map (does not pause)\n" +
                "• Esc / P — Pause Menu\n\n" +
                "COLOR RULES:\n" +
                "• CYAN = Helpful (Energy Crystals, Power Cells, O2 Scrubbers, Stabilizer Pylons)\n" +
                "• RED = Moving Enemy (Warden Drones — avoid vision cones!)\n" +
                "• YELLOW = Stationary Hazard (Timed Toxic Vents & Radiation Pools)\n" +
                "• VIOLET = Umbral Bloom & Eclipse Swarms (dissolve in Docking Pad & Pylon light)\n\n" +
                "3-STAGE MISSION CHAIN:\n" +
                "1. Recover 3 Power Cells (Garden Terraces, Canyon Floor vents, Hydro Docks behind Keycard Gate)\n" +
                "2. Push the Coolant Canister onto the Spire Plate & hold [E] at Relay Console (20 Energy)\n" +
                "3. Flip BOTH West & East Array Switches within 25s, then fire the Stabilization Gate (50 Energy)");
            body.AddToClassList("ur-muted");
            body.style.fontSize = 14;
            body.style.marginBottom = 10;
            box.Add(body);

            AddButton(box, "Back", onBack, true);
            return box;
        }

        private static Button AddButton(VisualElement parent, string label, System.Action onClick, bool primary = false, bool danger = false)
        {
            var btn = new Button(() =>
            {
                ProceduralAudioManager.Instance?.PlayUiClick();
                onClick?.Invoke();
            })
            { text = label };
            btn.AddToClassList("ur-btn");
            if (primary) btn.AddToClassList("ur-btn-primary");
            if (danger) btn.AddToClassList("ur-btn-danger");
            parent.Add(btn);
            return btn;
        }
    }
}
