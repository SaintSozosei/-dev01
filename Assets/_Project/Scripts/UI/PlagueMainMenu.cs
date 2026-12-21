using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Stylized TRAPPIST-1e Main Menu:
    ///  • Live rotating 7-hex diorama clearly visible across the viewport with a subtle left-side dark gradient scrim.
    ///  • Typographic hero title block ("UMBRA REACH" / "TRAPPIST-1E · BIO-NETWORK PROTOCOL") + glowing rule.
    ///  • Chamfered glass button stack: PLAY (primary CTA), Difficulty selector, HOW TO PLAY, inline Audio Mute/Volume, QUIT.
    ///  • Clean reset of Time.timeScale, AudioListener.pause, and adaptive audio tension on entry and launch.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PlagueMainMenu : MonoBehaviour
    {
        [SerializeField] private StyleSheet theme;
        [SerializeField] private Transform turntable;
        [SerializeField] private float turnSpeed = 3.2f;
        [SerializeField] private string levelScene = "ColonyOutpost_Level1";

        private Label _difficultyLabel;
        private Button _muteBtn;
        private Slider _volumeSlider;
        private VisualElement _help;

        public void Configure(StyleSheet styleSheet, Transform table)
        {
            theme = styleSheet; turntable = table;
        }

        private void Start()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            PlagueUIBlocker.Clear();
            UmbraReach.Audio.ProceduralAudioManager.Instance?.ResetAdaptiveState(true);
            Build();
        }

        private void Update()
        {
            if (turntable != null) turntable.Rotate(Vector3.up, turnSpeed * Time.unscaledDeltaTime, Space.World);
        }

        private void Build()
        {
            var root = PlagueUIKit.Root(GetComponent<UIDocument>(), theme);
            if (root == null) return;

            // Smooth left-side dark gradient scrim so the 7-hex diorama stays open & bright on the right
            var scrim = new VisualElement { pickingMode = PickingMode.Ignore };
            scrim.style.position = Position.Absolute;
            scrim.style.left = 0; scrim.style.top = 0; scrim.style.bottom = 0;
            scrim.style.width = Length.Percent(48);
            scrim.style.backgroundImage = new StyleBackground(UmbraUITheme.ScrimLeftTex);
            root.Add(scrim);

            var col = PlagueUIKit.Box(root);
            col.style.position = Position.Absolute;
            col.style.left = 72; col.style.top = 0; col.style.bottom = 0;
            col.style.justifyContent = Justify.Center;
            col.style.width = 460;

            // Sleek typographic title block
            var tag = PlagueUIKit.Text(col, "MERIDIAN STATION · 7-HEX BIO-GRID", 12, FontRole.Numeric, UmbraUITheme.Cyan);
            tag.style.marginBottom = 4;

            var title = PlagueUIKit.Text(col, "UMBRA REACH", 54, FontRole.Display, UmbraUITheme.TextPrimary);
            title.style.unityTextOutlineWidth = 1.6f;
            title.style.unityTextOutlineColor = new Color(0.10f, 0.04f, 0.22f, 0.95f);

            var accentRule = new VisualElement { pickingMode = PickingMode.Ignore };
            accentRule.style.height = 2;
            accentRule.style.width = Length.Percent(100);
            accentRule.style.marginTop = 6; accentRule.style.marginBottom = 8;
            accentRule.style.backgroundColor = UmbraUITheme.Violet;
            col.Add(accentRule);

            var sub = PlagueUIKit.Text(col, "TRAPPIST-1E · BIO-NETWORK PROTOCOL", 14, FontRole.Numeric, UmbraUITheme.Amber);
            sub.style.marginBottom = 6;

            PlagueUIKit.Para(col, "Command the Umbral Bloom. Adapt to all 7 hex biomes and reach 100% convergence before Colony Purge completes.",
                14, UmbraUITheme.TextMuted).style.marginBottom = 22;

            // Chamfered glass CTA panel
            var panel = PlagueUIKit.Box(col, picking: true);
            UmbraUITheme.ApplyGlassPanel(panel, UmbraUITheme.Cyan, strong: false);
            PlagueUIKit.Pad(panel, 16, 18);

            var playBtn = PlagueUIKit.Btn(panel, "PLAY MISSION", Play, true, 0f, 50f, 18);
            playBtn.style.marginBottom = 10;

            var diffRow = PlagueUIKit.Box(panel, row: true);
            diffRow.style.alignItems = Align.Center;
            diffRow.style.marginBottom = 10;
            PlagueUIKit.Btn(diffRow, "<", () => CycleDifficulty(-1), false, 44f, 38f, 17);
            _difficultyLabel = PlagueUIKit.Text(diffRow, "", 14, true, UmbraUITheme.Amber);
            _difficultyLabel.style.flexGrow = 1;
            _difficultyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            PlagueUIKit.Btn(diffRow, ">", () => CycleDifficulty(1), false, 44f, 38f, 17);
            RefreshDifficulty();

            PlagueUIKit.Btn(panel, "HOW TO PLAY", ToggleHelp, false, 0f, 40f, 14).style.marginBottom = 10;

            // Inline Audio Mute + Master Volume row
            var audioRow = PlagueUIKit.Box(panel, row: true, picking: true);
            audioRow.style.alignItems = Align.Center;
            audioRow.style.marginBottom = 10;
            _muteBtn = PlagueUIKit.Btn(audioRow, "VOL", ToggleMute, false, 68f, 34f, 12);
            _muteBtn.style.marginRight = 10;
            _volumeSlider = new Slider(0f, 1f) { value = GameSession.MasterVolume };
            _volumeSlider.style.flexGrow = 1;
            _volumeSlider.RegisterValueChangedCallback(evt =>
            {
                var audio = UmbraReach.Audio.ProceduralAudioManager.Instance;
                if (audio != null) audio.SetMasterVolume(evt.newValue);
                else GameSession.MasterVolume = evt.newValue;
                RefreshAudioUI();
            });
            audioRow.Add(_volumeSlider);
            RefreshAudioUI();

            PlagueUIKit.Btn(panel, "QUIT", Quit, false, 0f, 38f, 14);

            // Crisp right-side How To Play chamfered overlay
            _help = PlagueUIKit.Box(root, picking: true);
            UmbraUITheme.ApplyGlassPanel(_help, UmbraUITheme.Violet, strong: true);
            _help.style.position = Position.Absolute;
            _help.style.right = 64; _help.style.top = 86; _help.style.width = 500;
            PlagueUIKit.Pad(_help, 18, 20);
            var hHead = PlagueUIKit.Box(_help, row: true);
            hHead.style.justifyContent = Justify.SpaceBetween;
            hHead.style.alignItems = Align.Center;
            hHead.style.marginBottom = 10;
            PlagueUIKit.Text(hHead, "TACTICAL BRIEFING", 18, FontRole.Display, UmbraUITheme.Cyan);
            PlagueUIKit.Btn(hHead, "CLOSE", ToggleHelp, false, 78f, 30f, 12);
            PlagueUIKit.Para(_help,
                "1. Pick Patient Zero on any outer hex (H1–H6). H3 BIO-FLORA gives +35% natural growth; H0 Core Citadel is sealed.\n" +
                "2. Pop floating 3D bubbles (left-click or WASD Reticle + Space/E) in quick chains for COMBO x2/x3 bonus BP.\n" +
                "3. Open EVOLVE [Tab] (auto-pauses) to navigate the 14-node branching tree, break hex biome resistances, or Devolve to pivot.\n" +
                "4. Balance Stealth vs Alert %, unleash [R] SPORE SURGE every 20s, and respond to timed Colony Events.\n" +
                "5. At 35% outer spread, override the Relay Console on H2 Relay Ridge (8 BP) to shatter the H0 Quarantine Barrier.\n" +
                "6. Convert all 7 hexes to 100% Bloom before Colony Purge reaches 100%.",
                13, UmbraUITheme.TextPrimary);
            _help.style.display = DisplayStyle.None;

            // Subtle bottom-right build tag
            var ver = PlagueUIKit.Text(root, "v1.0 · TRAPPIST-1E · 7-HEX PROTOCOL", 11, FontRole.Numeric, new Color(0.68f, 0.80f, 0.86f, 0.58f));
            ver.style.position = Position.Absolute;
            ver.style.right = 24; ver.style.bottom = 18;
        }

        private void ToggleHelp()
        {
            if (_help == null) return;
            _help.style.display = _help.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ToggleMute()
        {
            UmbraReach.Audio.ProceduralAudioManager.Instance?.ToggleMute();
            RefreshAudioUI();
        }

        private void RefreshAudioUI()
        {
            var audio = UmbraReach.Audio.ProceduralAudioManager.Instance;
            bool muted = audio != null && audio.IsMuted;
            if (_muteBtn != null)
            {
                _muteBtn.text = muted ? "MUTE" : "VOL";
                _muteBtn.style.color = muted ? UmbraUITheme.Crimson : UmbraUITheme.Cyan;
            }
            if (_volumeSlider != null)
                _volumeSlider.SetValueWithoutNotify(GameSession.MasterVolume);
        }

        private void CycleDifficulty(int dir)
        {
            int n = System.Enum.GetValues(typeof(DifficultyTier)).Length;
            GameSession.SelectedDifficulty = (DifficultyTier)(((int)GameSession.SelectedDifficulty + dir + n) % n);
            RefreshDifficulty();
        }

        private void RefreshDifficulty()
        {
            if (_difficultyLabel == null) return;
            string note = GameSession.SelectedDifficulty == DifficultyTier.Cadet ? "slower Purge"
                        : GameSession.SelectedDifficulty == DifficultyTier.Commander ? "faster Purge" : "standard";
            _difficultyLabel.text = $"{PlagueDifficulty.Name.ToUpperInvariant()} · {note}";
        }

        private void Play()
        {
            PlagueSceneFlow.Load(levelScene);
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
