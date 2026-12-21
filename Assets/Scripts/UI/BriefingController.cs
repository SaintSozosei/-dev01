using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.UI
{
    /// <summary>
    /// 4-panel skippable mission briefing shown at Level 1 load (GDD §1.5 & §5.1).
    /// Space advances/skips panels cleanly using New Input System.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class BriefingController : MonoBehaviour
    {
        [SerializeField] private StyleSheet themeStyleSheet;

        private static readonly (string heading, string body)[] Panels =
        {
            ("1 / 4 · MERIDIAN STATION, TRAPPIST-1e (2241)",
             "During the Long Conjunction, sibling planets eclipse the red dwarf TRAPPIST-1. In the dark, a mineral-microbial anomaly — the UMBRAL BLOOM — awoke in Hydro Docks and corrupted the station's security drones."),
            ("2 / 4 · TWO CLOCKS AT ONCE",
             "Pilot Ren Asuka-Hale (KESTREL): keep Colony Oxygen (O2) and Grid Energy alive while containing the Bloom across 6 sectors. If O2 hits 0%, Energy stays at 0% for 10s, or 4 of 6 sectors fall, Meridian Station is lost."),
            ("3 / 4 · DAYLIGHT IS SAFETY, ECLIPSE IS DANGER",
             "Daylight recharges solar Energy. During Eclipse, solar fails, O2 drains faster, Bloom spreads 1.5x faster, and Umbral Swarms hunt you. Docking Pads & active Stabilizer Pylons project light zones that dissolve swarms."),
            ("4 / 4 · THREE-STAGE STABILIZATION PROTOCOL",
             "STAGE 1: Recover 3 Power Cells (grab the Cyan Keycard on East Pads for Hydro Docks).\n" +
             "STAGE 2: Push the Coolant Canister onto the cooling plate & wake the Spire Relay Console (20 Energy).\n" +
             "STAGE 3: Flip West & East Array Switches within 25s, then fire the Stabilization Gate (50 Energy).")
        };

        private UIDocument _doc;
        private VisualElement _backdrop;
        private Label _heading;
        private Label _body;
        private Button _nextBtn;
        private int _index;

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
                HandleStateChanged(GameManager.Instance.State);
            }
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
            card.style.width = 680;
            _backdrop.Add(card);

            var tag = new Label("LANTERN // PRE-FLIGHT BRIEFING");
            tag.AddToClassList("ur-section-header");
            card.Add(tag);

            _heading = new Label();
            _heading.style.fontSize = 22;
            _heading.style.unityFontStyleAndWeight = FontStyle.Bold;
            _heading.style.color = UmbraPalette.HullWhiteDay;
            _heading.style.marginBottom = 10;
            card.Add(_heading);

            _body = new Label();
            _body.style.fontSize = 16;
            _body.style.whiteSpace = WhiteSpace.Normal;
            _body.style.color = UmbraPalette.HazeDay;
            _body.style.marginBottom = 18;
            card.Add(_body);

            var btnRow = new VisualElement();
            btnRow.style.flexDirection = FlexDirection.Row;
            btnRow.style.justifyContent = Justify.SpaceBetween;
            card.Add(btnRow);

            var skipBtn = new Button(SkipBriefing) { text = "Skip Briefing" };
            skipBtn.AddToClassList("ur-btn");
            btnRow.Add(skipBtn);

            _nextBtn = new Button(NextPanel) { text = "Next [SPACE]" };
            _nextBtn.AddToClassList("ur-btn");
            _nextBtn.AddToClassList("ur-btn-primary");
            btnRow.Add(_nextBtn);

            ShowPanel(0);
        }

        private void HandleStateChanged(GameState state)
        {
            if (_backdrop == null) return;
            bool show = state == GameState.Briefing;
            _backdrop.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) ShowPanel(0);
        }

        private void Update()
        {
            if (GameManager.Instance == null || GameManager.Instance.State != GameState.Briefing)
                return;

            var kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                NextPanel();
        }

        private void ShowPanel(int idx)
        {
            _index = Mathf.Clamp(idx, 0, Panels.Length - 1);
            _heading.text = Panels[_index].heading;
            _body.text = Panels[_index].body;
            _nextBtn.text = _index == Panels.Length - 1 ? "Launch KESTREL [SPACE]" : "Next [SPACE]";
        }

        private void NextPanel()
        {
            ProceduralAudioManager.Instance?.PlayUiClick();
            if (_index + 1 < Panels.Length) ShowPanel(_index + 1);
            else SkipBriefing();
        }

        private void SkipBriefing()
        {
            ProceduralAudioManager.Instance?.PlayUiClick();
            GameManager.Instance?.DismissBriefing();
        }
    }
}
