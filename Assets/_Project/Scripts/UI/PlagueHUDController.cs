using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Classic Plague Inc. HUD (GDD §5.3), laid out on the 1920×1080 reference panel (PanelSettings:
    /// Scale With Screen Size, match 0.5) with edge-anchored bars so nothing leaves the viewport:
    ///   Top bar (56 px, top-stretch): stage badge · Breaking News ticker · cycle badge, "?" and pause buttons.
    ///   Bottom bar (70 px, bottom-stretch): Bloom bar + infected count · Purge bar + status · BP, EVOLVE, speed.
    ///   Sector card: top-right, 72 px below the top edge. Reticle prompt: 84 px above the bottom edge.
    ///   Sector pills: projected over each sector, clamped to the safe area between the bars.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PlagueHUDController : MonoBehaviour
    {
        public const float TopBarHeight = 58f;
        public const float BottomBarHeight = 74f;
        private const float Edge = 12f;
        private const float PillWidth = 152f;
        private const float PillHeight = 40f;

        public static PlagueHUDController Instance { get; private set; }

        [SerializeField] private StyleSheet theme;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private CommandReticleController reticle;
        [SerializeField] private float tickerSpeed = 120f;
        [SerializeField] private string mainMenuScene = "MainMenu";

        private static readonly Color Cyan = new Color(0.27f, 0.88f, 1f);
        private static readonly Color Panel = new Color(0.035f, 0.075f, 0.1f, 0.92f);

        private UIDocument _doc;
        private VisualElement _root;

        // Anchors the tutorial can highlight.
        public VisualElement TopBar { get; private set; }
        public VisualElement StageBadge { get; private set; }
        public VisualElement CycleBadge { get; private set; }
        public VisualElement HelpButton { get; private set; }
        public VisualElement BottomBar { get; private set; }
        public VisualElement BloomBlock { get; private set; }
        public VisualElement PurgeBlock { get; private set; }
        public VisualElement BioPointsLabel { get; private set; }
        public VisualElement EvolveButton { get; private set; }
        public VisualElement SpeedGroup { get; private set; }
        public VisualElement SectorCard => _card;
        public VisualElement RootElement => _root;

        // Ticker
        private VisualElement _tickerView;
        private Label _tickerLabel;
        private readonly LinkedList<(string text, Color color)> _queue = new LinkedList<(string, Color)>();
        private float _tickerX;
        private bool _tickerRunning;
        private float _tickerTextWidth;
        private int _filler;
        private static readonly string[] Filler =
        {
            "TRAPPIST-1e: tidal winds steady along the canyon · Meridian Station reports normal operations",
            "Science desk: the Umbral Bloom grows fastest in darkness · eclipse season approaching",
            "Colony council debates new funding for the Purge laboratory",
            "Hydro Docks shallows calm · Purge shuttles on routine patrol",
        };

        private Label _stageTitle, _stageGoal, _cycleLabel, _cycleSub, _hoverLabel, _toastLabel;
        private VisualElement _hoverPill, _prompt, _liveDot, _cycleIcon, _surgeFill;
        private float _toastTimer;

        private readonly List<VisualElement> _pills = new List<VisualElement>();
        private readonly List<VisualElement> _pillAccent = new List<VisualElement>();
        private readonly List<Label> _pillName = new List<Label>();
        private readonly List<Label> _pillState = new List<Label>();
        private readonly List<VisualElement> _hexPips = new List<VisualElement>();

        private VisualElement _card, _cardFill, _cardWarnBox;
        private Label _cardTitle, _cardBiome, _cardState, _cardBloom, _cardRate, _cardNeighbors, _cardThreats, _cardWarnText;
        private Button _cardViewTreeBtn;
        private string _recommendedTraitId;
        private SectorNode _lastSelected;
        private float _cardPulse;

        private Button _muteBtn;
        private Slider _volumeSlider;

        private VisualElement _bloomFill, _purgeFill, _alertBox;
        private Label _bloomLabel, _bloomSub, _purgeLabel, _purgeSub, _bpLabel, _alertLabel;
        private Button _surgeBtn;
        private readonly List<Button> _speedButtons = new List<Button>();

        private VisualElement _pause;
        private bool _pauseOpen;

        public static void Toast(string text)
        {
            if (Instance != null) Instance.ShowToast(text);
        }

        public void SetReferences(StyleSheet styleSheet, Camera cam, CommandReticleController r)
        {
            theme = styleSheet; worldCamera = cam; reticle = r;
        }

        private void Awake() => Instance = this;

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            PlagueNews.OnHeadline += Enqueue;
            Build();
        }

        private void OnDisable() => PlagueNews.OnHeadline -= Enqueue;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            if (_root == null) Build();   // in case the UIDocument was not ready during OnEnable
            if (worldCamera == null) worldCamera = Camera.main;
            if (reticle == null) reticle = FindAnyObjectByType<CommandReticleController>();
        }

        // =============================================================================================
        // Build
        // =============================================================================================

        private void Build()
        {
            // No PlagueUIBlocker.Clear() here: other documents (Evolution Tree, Tutorial) may already have registered,
            // and detached elements are dropped by the blocker on their own.
            _root = PlagueUIKit.Root(_doc, theme);
            if (_root == null) return;

            BuildSectorPills();      // first, so every panel draws above them
            BuildTopBar();
            BuildBottomBar();
            BuildCard();
            BuildPrompts();
            BuildPause();
        }

        private static VisualElement Bar(VisualElement parent, bool top)
        {
            var bar = PlagueUIKit.Box(parent, row: true, picking: true);
            bar.style.position = Position.Absolute;
            bar.style.left = 0; bar.style.right = 0;
            if (top) { bar.style.top = 0; bar.style.height = TopBarHeight; }
            else { bar.style.bottom = 0; bar.style.height = BottomBarHeight; }
            bar.style.alignItems = Align.Center;
            bar.style.backgroundColor = UmbraUITheme.GlassStrong;
            bar.style.paddingLeft = Edge; bar.style.paddingRight = Edge;
            Color line = top ? new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.45f)
                             : new Color(UmbraUITheme.Violet.r, UmbraUITheme.Violet.g, UmbraUITheme.Violet.b, 0.55f);
            if (top) { bar.style.borderBottomWidth = 1.5f; bar.style.borderBottomColor = line; }
            else { bar.style.borderTopWidth = 1.5f; bar.style.borderTopColor = line; }
            return bar;
        }

        private void BuildTopBar()
        {
            TopBar = Bar(_root, top: true);
            PlagueUIBlocker.Register(TopBar);

            // Left: chamfered stage badge
            StageBadge = PlagueUIKit.Box(TopBar);
            StageBadge.style.width = 392; StageBadge.style.minWidth = 220; StageBadge.style.flexShrink = 1;
            StageBadge.style.height = 46; StageBadge.style.justifyContent = Justify.Center;
            UmbraUITheme.ApplyGlassPanel(StageBadge, UmbraUITheme.Cyan, strong: false);
            PlagueUIKit.Pad(StageBadge, 2, 12);
            _stageTitle = PlagueUIKit.Text(StageBadge, "CHOOSE PATIENT ZERO", 13, FontRole.Display, UmbraUITheme.Cyan);
            _stageGoal = PlagueUIKit.Text(StageBadge, "", 11, FontRole.Body, UmbraUITheme.TextPrimary);

            // Centre: recessed News Ticker with pulsing LIVE dot
            var ticker = PlagueUIKit.Box(TopBar, row: true);
            ticker.style.flexGrow = 1; ticker.style.flexShrink = 1; ticker.style.flexBasis = 0;
            ticker.style.height = 36; ticker.style.marginLeft = 10; ticker.style.marginRight = 10;
            ticker.style.alignItems = Align.Center;
            ticker.style.backgroundColor = new Color(0.015f, 0.038f, 0.06f, 0.86f);
            PlagueUIKit.Border(ticker, new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.24f), 1f, 4f);
            ticker.style.overflow = Overflow.Hidden;

            var liveBadge = PlagueUIKit.Box(ticker, row: true);
            liveBadge.style.height = 36; liveBadge.style.alignItems = Align.Center;
            liveBadge.style.paddingLeft = 10; liveBadge.style.paddingRight = 10;
            liveBadge.style.backgroundColor = new Color(0.18f, 0.04f, 0.08f, 0.92f);
            liveBadge.style.borderRightWidth = 1;
            liveBadge.style.borderRightColor = new Color(UmbraUITheme.Crimson.r, UmbraUITheme.Crimson.g, UmbraUITheme.Crimson.b, 0.55f);
            liveBadge.style.flexShrink = 0;
            _liveDot = new VisualElement { pickingMode = PickingMode.Ignore };
            _liveDot.style.width = 8; _liveDot.style.height = 8;
            _liveDot.style.marginRight = 6;
            _liveDot.style.backgroundColor = UmbraUITheme.Crimson;
            PlagueUIKit.Border(_liveDot, UmbraUITheme.Crimson, 0f, 4f);
            liveBadge.Add(_liveDot);
            PlagueUIKit.Text(liveBadge, "LIVE", 11, FontRole.Numeric, UmbraUITheme.Crimson);

            _tickerView = PlagueUIKit.Box(ticker);
            _tickerView.style.flexGrow = 1; _tickerView.style.height = 36; _tickerView.style.overflow = Overflow.Hidden;
            _tickerLabel = PlagueUIKit.Text(_tickerView, "", 14);
            _tickerLabel.style.position = Position.Absolute;
            _tickerLabel.style.top = 0; _tickerLabel.style.height = 36;
            _tickerLabel.style.overflow = Overflow.Visible;
            _tickerLabel.style.textOverflow = TextOverflow.Clip;
            _tickerLabel.style.unityTextAlign = TextAnchor.MiddleLeft;

            // Right: Day/Eclipse pill with procedural sun/eclipse icon, mute, help, pause
            CycleBadge = PlagueUIKit.Box(TopBar, row: true);
            CycleBadge.style.width = 236; CycleBadge.style.flexShrink = 0; CycleBadge.style.height = 46;
            CycleBadge.style.alignItems = Align.Center;
            UmbraUITheme.ApplyGlassPanel(CycleBadge, UmbraUITheme.Amber, strong: false);
            PlagueUIKit.Pad(CycleBadge, 2, 10);
            _cycleIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            _cycleIcon.style.width = 24; _cycleIcon.style.height = 24;
            _cycleIcon.style.marginRight = 8; _cycleIcon.style.flexShrink = 0;
            _cycleIcon.style.backgroundImage = new StyleBackground(UmbraUITheme.SunIconTex);
            CycleBadge.Add(_cycleIcon);
            var cycleTextCol = PlagueUIKit.Box(CycleBadge);
            cycleTextCol.style.flexGrow = 1; cycleTextCol.style.minWidth = 0;
            _cycleLabel = PlagueUIKit.Text(cycleTextCol, "DAY", 12, FontRole.Numeric, UmbraUITheme.TextPrimary);
            _cycleSub = PlagueUIKit.Text(cycleTextCol, "", 11, FontRole.Body, UmbraUITheme.TextMuted);

            var logBtn = PlagueUIKit.Btn(TopBar, "LOG [L]", () => RPGDialogueUI.Instance?.ToggleLog(), false, 70f, 40f, 12);
            logBtn.style.marginLeft = 8;
            _muteBtn = PlagueUIKit.Btn(TopBar, "VOL", ToggleMute, false, 54f, 40f, 12);
            _muteBtn.style.marginLeft = 6;
            var help = PlagueUIKit.Btn(TopBar, "?", () => TutorialController.Instance?.Open(0), false, 36f, 40f, 16);
            help.style.marginLeft = 6;
            HelpButton = help;
            var pause = PlagueUIKit.Btn(TopBar, "II", TogglePauseMenu, false, 36f, 40f, 13);
            pause.style.marginLeft = 6;
        }

        private void ToggleMute()
        {
            var audio = UmbraReach.Audio.ProceduralAudioManager.Instance;
            if (audio != null) audio.ToggleMute();
            RefreshAudioUI();
        }

        private void RefreshAudioUI()
        {
            var audio = UmbraReach.Audio.ProceduralAudioManager.Instance;
            bool muted = audio != null && audio.IsMuted;
            if (_muteBtn != null)
            {
                _muteBtn.text = muted ? "MUTE" : "VOL";
                _muteBtn.style.color = muted ? UmbraPalette.HostileEclipse : UmbraPalette.HullWhiteDay;
            }
            if (_volumeSlider != null)
                _volumeSlider.SetValueWithoutNotify(UmbraReach.Core.GameSession.MasterVolume);
        }

        private void BuildBottomBar()
        {
            BottomBar = Bar(_root, top: false);
            PlagueUIBlocker.Register(BottomBar);

            // Left: Violet BLOOM % bar + 7 miniature diamond hex pips
            BloomBlock = Meter(BottomBar, UmbraUITheme.Violet, out _bloomLabel, out _bloomSub, out _bloomFill);
            BloomBlock.style.marginRight = 14;
            var pipRow = PlagueUIKit.Box(BloomBlock, row: true);
            pipRow.style.marginTop = 4;
            pipRow.style.alignItems = Align.Center;
            _hexPips.Clear();
            for (int i = 0; i < 7; i++)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.style.width = 11; pip.style.height = 11;
                pip.style.marginRight = 5;
                pip.style.rotate = new Rotate(Angle.Degrees(45f));
                pip.style.backgroundColor = new Color(0.14f, 0.22f, 0.28f, 0.85f);
                PlagueUIKit.Border(pip, new Color(0.5f, 0.72f, 0.82f, 0.4f), 1f, 2f);
                pipRow.Add(pip);
                _hexPips.Add(pip);
            }

            // Center: Cyan-to-Crimson PURGE % bar
            PurgeBlock = Meter(BottomBar, UmbraUITheme.Cyan, out _purgeLabel, out _purgeSub, out _purgeFill);
            PurgeBlock.style.marginRight = 14;

            // Right: Alert pill, Amber Diamond BP counter, Evolve CTA, Surge cooldown wipe, Segmented Speed
            var right = PlagueUIKit.Box(BottomBar, row: true);
            right.style.flexShrink = 0; right.style.alignItems = Align.Center;

            _alertBox = PlagueUIKit.Box(right);
            _alertBox.style.width = 80; _alertBox.style.height = 48; _alertBox.style.justifyContent = Justify.Center;
            _alertBox.style.alignItems = Align.Center; _alertBox.style.marginRight = 8;
            UmbraUITheme.ApplyGlassPanel(_alertBox, UmbraUITheme.Cyan, strong: false);
            PlagueUIKit.Text(_alertBox, "ALERT", 9, FontRole.Numeric, UmbraUITheme.TextMuted);
            _alertLabel = PlagueUIKit.Text(_alertBox, "0%", 15, FontRole.Numeric, UmbraUITheme.Cyan);

            var bp = PlagueUIKit.Box(right, row: true);
            bp.style.width = 100; bp.style.height = 48; bp.style.justifyContent = Justify.Center;
            bp.style.alignItems = Align.Center; bp.style.marginRight = 8;
            UmbraUITheme.ApplyGlassPanel(bp, UmbraUITheme.Amber, strong: false);
            var bpIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            bpIcon.style.width = 18; bpIcon.style.height = 18; bpIcon.style.marginRight = 5;
            bpIcon.style.backgroundImage = new StyleBackground(UmbraUITheme.DiamondIconTex);
            bp.Add(bpIcon);
            var bpCol = PlagueUIKit.Box(bp);
            bpCol.style.alignItems = Align.Center;
            PlagueUIKit.Text(bpCol, "BP", 9, FontRole.Numeric, UmbraUITheme.TextMuted);
            _bpLabel = PlagueUIKit.Text(bpCol, "0", 17, FontRole.Numeric, UmbraUITheme.Amber);
            BioPointsLabel = bp;

            EvolveButton = PlagueUIKit.Btn(right, "EVOLVE [Tab]", () => EvolutionTreeUI.Instance?.Toggle(), true, 146f, 48f, 14);
            EvolveButton.style.marginRight = 8;

            _surgeBtn = PlagueUIKit.Btn(right, "SURGE [R]", () => OutbreakManager.Instance?.TryTriggerSporeSurge(), false, 114f, 48f, 13);
            _surgeBtn.style.marginRight = 8;
            _surgeBtn.style.overflow = Overflow.Hidden;
            _surgeFill = new VisualElement { pickingMode = PickingMode.Ignore };
            _surgeFill.style.position = Position.Absolute;
            _surgeFill.style.left = 0; _surgeFill.style.bottom = 0; _surgeFill.style.height = 4;
            _surgeFill.style.width = Length.Percent(100);
            _surgeFill.style.backgroundColor = UmbraUITheme.Violet;
            _surgeBtn.Add(_surgeFill);

            // Segmented speed pill
            SpeedGroup = PlagueUIKit.Box(right, row: true);
            SpeedGroup.style.flexShrink = 0;
            SpeedGroup.style.backgroundColor = new Color(0.015f, 0.042f, 0.064f, 0.92f);
            PlagueUIKit.Border(SpeedGroup, new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.35f), 1f, 6f);
            PlagueUIKit.Pad(SpeedGroup, 2, 3);
            _speedButtons.Clear();
            string[] names = { "II", "1x", "2x", "3x" };
            for (int i = 0; i < 4; i++)
            {
                int speed = i;
                var b = PlagueUIKit.Btn(SpeedGroup, names[i], () => OutbreakManager.Instance?.SetSpeed(speed), false, 40f, 42f, 13);
                b.style.borderTopWidth = 0; b.style.borderBottomWidth = 0; b.style.borderLeftWidth = 0; b.style.borderRightWidth = 0;
                if (i > 0) b.style.marginLeft = 2;
                _speedButtons.Add(b);
            }
        }

        private static VisualElement Meter(VisualElement parent, Color color, out Label title, out Label sub, out VisualElement fill)
        {
            var block = PlagueUIKit.Box(parent);
            block.style.flexGrow = 1; block.style.flexShrink = 1; block.style.flexBasis = 0; block.style.minWidth = 156;
            var row = PlagueUIKit.Box(block, row: true);
            row.style.justifyContent = Justify.SpaceBetween;
            title = PlagueUIKit.Text(row, "", 14, FontRole.Numeric, color);
            title.style.flexShrink = 0;
            sub = PlagueUIKit.Text(row, "", 12, FontRole.Body, UmbraPalette.HazeDay);
            sub.style.flexShrink = 1; sub.style.marginLeft = 10; sub.style.unityTextAlign = TextAnchor.MiddleRight;
            fill = PlagueUIKit.Bar(block, color, 16f).fill;
            return block;
        }

        private void BuildCard()
        {
            _card = PlagueUIKit.Box(_root, picking: true);
            UmbraUITheme.ApplyGlassPanel(_card, UmbraUITheme.Cyan, strong: true);
            _card.style.position = Position.Absolute;
            _card.style.right = Edge; _card.style.top = TopBarHeight + 16f; _card.style.width = 306;
            _card.style.borderLeftWidth = 3f;
            _card.style.borderLeftColor = UmbraUITheme.Cyan;
            PlagueUIKit.Pad(_card, 10, 14);
            _cardTitle = PlagueUIKit.Text(_card, "", 15, FontRole.Display, UmbraPalette.BloomEclipse);
            _cardBiome = PlagueUIKit.Text(_card, "", 11, FontRole.Numeric, Cyan);
            _cardBiome.style.marginTop = 2;
            _cardState = PlagueUIKit.Text(_card, "", 11, FontRole.Numeric, UmbraPalette.HazeDay);
            _cardState.style.marginTop = 2;
            _cardBloom = PlagueUIKit.Text(_card, "", 21, FontRole.Numeric, UmbraPalette.HullWhiteDay);
            _cardBloom.style.marginTop = 6;
            _cardFill = PlagueUIKit.Bar(_card, UmbraPalette.BloomEclipse, 10f).fill;
            _cardRate = PlagueUIKit.Text(_card, "", 13, false, UmbraPalette.HazeDay);
            _cardRate.style.marginTop = 6;
            _cardNeighbors = PlagueUIKit.Text(_card, "", 13, false, UmbraPalette.HazeDay);

            // Amber biome resistance warning strip + deep-link "VIEW IN TREE" button
            _cardWarnBox = PlagueUIKit.Box(_card, picking: true);
            _cardWarnBox.style.marginTop = 8;
            _cardWarnBox.style.backgroundColor = new Color(0.18f, 0.11f, 0.02f, 0.92f);
            PlagueUIKit.Border(_cardWarnBox, new Color(1f, 0.72f, 0.22f, 0.75f), 1f, 6f);
            PlagueUIKit.Pad(_cardWarnBox, 6, 8);
            _cardWarnText = PlagueUIKit.Para(_cardWarnBox, "", 11, UmbraPalette.AlertYellow);
            _cardWarnText.style.marginBottom = 5;
            _cardViewTreeBtn = PlagueUIKit.Btn(_cardWarnBox, "VIEW IN TREE", () =>
            {
                if (!string.IsNullOrEmpty(_recommendedTraitId))
                    EvolutionTreeUI.Instance?.OpenAndFocus(_recommendedTraitId);
            }, false, 0f, 28f, 11);
            _cardWarnBox.style.display = DisplayStyle.None;

            _cardThreats = PlagueUIKit.Para(_card, "", 13, UmbraPalette.HostileEclipse);
            _cardThreats.style.marginTop = 6;
            _card.style.display = DisplayStyle.None;
            PlagueUIBlocker.Register(_card);
        }

        private void BuildSectorPills()
        {
            _pills.Clear(); _pillAccent.Clear(); _pillName.Clear(); _pillState.Clear();
            for (int i = 0; i < 7; i++)
            {
                var pill = PlagueUIKit.Box(_root);
                pill.style.position = Position.Absolute;
                pill.style.width = PillWidth; pill.style.height = PillHeight;
                pill.style.alignItems = Align.Stretch;
                pill.style.overflow = Overflow.Hidden;
                pill.style.backgroundColor = UmbraUITheme.GlassDeep;
                PlagueUIKit.Border(pill, new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.28f), 1f, 5f);

                // Crisp 2px colored TOP accent line
                var accent = new VisualElement { pickingMode = PickingMode.Ignore };
                accent.style.height = 2.5f;
                accent.style.width = Length.Percent(100);
                accent.style.flexShrink = 0;
                accent.style.backgroundColor = UmbraUITheme.Cyan;
                pill.Add(accent);

                var body = PlagueUIKit.Box(pill);
                body.style.flexGrow = 1;
                body.style.justifyContent = Justify.Center;
                body.style.alignItems = Align.Center;
                body.style.paddingLeft = 6; body.style.paddingRight = 6;

                var name = PlagueUIKit.Text(body, "", 10, FontRole.Numeric, UmbraUITheme.TextMuted);
                var state = PlagueUIKit.Text(body, "", 13, FontRole.Numeric, UmbraUITheme.TextPrimary);
                name.style.unityTextAlign = TextAnchor.MiddleCenter; name.style.maxWidth = PillWidth - 12;
                state.style.unityTextAlign = TextAnchor.MiddleCenter; state.style.maxWidth = PillWidth - 12;
                pill.style.display = DisplayStyle.None;
                _pills.Add(pill); _pillAccent.Add(accent); _pillName.Add(name); _pillState.Add(state);
            }
        }

        private void BuildPrompts()
        {
            _prompt = PlagueUIKit.Box(_root);
            _prompt.style.position = Position.Absolute;
            _prompt.style.top = TopBarHeight + 14f;
            _prompt.style.left = Length.Percent(50);
            _prompt.style.translate = new Translate(Length.Percent(-50), 0);
            _prompt.style.width = 620;
            _prompt.style.alignItems = Align.Center;
            _prompt.style.backgroundColor = new Color(0.06f, 0.03f, 0.12f, 0.88f);
            PlagueUIKit.Border(_prompt, UmbraPalette.BloomEclipse, 2f, 12f);
            PlagueUIKit.Pad(_prompt, 10, 18);
            PlagueUIKit.Text(_prompt, "CHOOSE PATIENT ZERO", 20, FontRole.Display, UmbraPalette.BloomEclipse);
            var sub = PlagueUIKit.Text(_prompt, "Click any outer hex (H1–H6) to release the Umbral Bloom. Hex 0 Core Citadel is sealed.", 14, false, UmbraPalette.HullWhiteDay);
            sub.style.marginTop = 4;

            _toastLabel = PlagueUIKit.Text(_root, "", 16, true, UmbraPalette.AlertYellow);
            _toastLabel.style.position = Position.Absolute;
            _toastLabel.style.top = TopBarHeight + 104f;
            _toastLabel.style.left = Length.Percent(50);
            _toastLabel.style.translate = new Translate(Length.Percent(-50), 0);
            _toastLabel.style.backgroundColor = new Color(0.12f, 0.07f, 0.02f, 0.92f);
            PlagueUIKit.Border(_toastLabel, new Color(1f, 0.9f, 0.3f, 0.6f), 1f, 8f);
            PlagueUIKit.Pad(_toastLabel, 8, 16);
            _toastLabel.style.display = DisplayStyle.None;

            _hoverPill = PlagueUIKit.Box(_root);
            _hoverPill.style.position = Position.Absolute;
            _hoverPill.style.bottom = BottomBarHeight + 14f;
            _hoverPill.style.left = Length.Percent(50);
            _hoverPill.style.translate = new Translate(Length.Percent(-50), 0);
            _hoverPill.style.backgroundColor = new Color(0.02f, 0.07f, 0.09f, 0.88f);
            PlagueUIKit.Border(_hoverPill, new Color(0.37f, 0.83f, 0.79f, 0.7f), 1f, 16f);
            PlagueUIKit.Pad(_hoverPill, 6, 16);
            _hoverLabel = PlagueUIKit.Text(_hoverPill, "", 14, true, UmbraPalette.GlassAccentDay);
            _hoverPill.style.display = DisplayStyle.None;
        }

        private void BuildPause()
        {
            _pause = PlagueUIKit.Box(_root, picking: true);
            _pause.AddToClassList("ur-modal-backdrop");
            var card = PlagueUIKit.Box(_pause, picking: true);
            UmbraUITheme.ApplyGlassPanel(card, UmbraUITheme.Cyan, strong: true);
            card.style.width = 470;
            card.style.alignItems = Align.Stretch;
            PlagueUIKit.Pad(card, 20, 24);
            var t = PlagueUIKit.Text(card, "PAUSED", 26, FontRole.Display, UmbraPalette.BloomEclipse);
            t.style.unityTextAlign = TextAnchor.MiddleCenter;
            var help = PlagueUIKit.Para(card,
                "Mouse: click hexes, bubbles, Purge Shuttles and the Relay Console. Wheel zooms, right-drag pans.\n" +
                "Keyboard: WASD/arrows move the Command Reticle, Space/E acts, Tab opens Evolution (auto-pauses), R unleashes Spore Surge, 1/2/3 set speed, P pauses, Q/hold-E orbit, Home resets view.",
                13, UmbraPalette.HazeDay);
            help.style.marginTop = 8; help.style.marginBottom = 10;

            var volRow = PlagueUIKit.Box(card, row: true, picking: true);
            volRow.style.alignItems = Align.Center;
            volRow.style.marginBottom = 12;
            var volLabel = PlagueUIKit.Text(volRow, "MASTER AUDIO", 12, true, UmbraPalette.HazeDay);
            volLabel.style.width = 116; volLabel.style.flexShrink = 0;
            _volumeSlider = new Slider(0f, 1f) { value = UmbraReach.Core.GameSession.MasterVolume };
            _volumeSlider.style.flexGrow = 1;
            _volumeSlider.RegisterValueChangedCallback(evt =>
            {
                var audio = UmbraReach.Audio.ProceduralAudioManager.Instance;
                if (audio != null) audio.SetMasterVolume(evt.newValue);
                else UmbraReach.Core.GameSession.MasterVolume = evt.newValue;
                RefreshAudioUI();
            });
            volRow.Add(_volumeSlider);

            AddMenuButton(card, "Resume", TogglePauseMenu, true);
            AddMenuButton(card, "How to play", () => { TogglePauseMenu(); TutorialController.Instance?.Open(0); }, false);
            AddMenuButton(card, "Restart", Restart, false);
            AddMenuButton(card, "Main Menu", () => LoadScene(mainMenuScene), false);
            AddMenuButton(card, "Quit", Quit, false);
            _pause.style.display = DisplayStyle.None;
            PlagueUIBlocker.Register(_pause);
        }

        private static void AddMenuButton(VisualElement parent, string text, System.Action action, bool primary)
        {
            var b = PlagueUIKit.Btn(parent, text, action, primary, 0f, 42f, 16);
            b.style.marginBottom = 8;
        }

        // =============================================================================================
        // Actions
        // =============================================================================================

        public bool IsPauseMenuOpen => _pauseOpen;

        public void TogglePauseMenu()
        {
            var om = OutbreakManager.Instance;
            if (om == null || om.HasEnded || _pause == null || TutorialController.IsOpen) return;
            _pauseOpen = !_pauseOpen;
            _pause.style.display = _pauseOpen ? DisplayStyle.Flex : DisplayStyle.None;
            om.SetMenuPause(_pauseOpen);
        }

        private void Restart() => PlagueSceneFlow.Load(SceneManager.GetActiveScene().name);

        private static void LoadScene(string scene) => PlagueSceneFlow.Load(scene);

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ShowToast(string text)
        {
            if (_toastLabel == null) return;
            _toastLabel.text = text;
            _toastLabel.style.display = DisplayStyle.Flex;
            _toastTimer = 2.5f;
        }

        private void Enqueue(string text, NewsTone tone, bool urgent)
        {
            var item = (text, PlagueNews.ToneColor(tone));
            if (urgent) _queue.AddFirst(item); else _queue.AddLast(item);
            while (_queue.Count > 10) _queue.RemoveLast();
        }

        // =============================================================================================
        // Update
        // =============================================================================================

        private void Update()
        {
            if (_root == null) return;
            float udt = Time.unscaledDeltaTime;
            var om = OutbreakManager.Instance;
            var pq = PhaseQuestManager.Instance;

            UpdateTicker(udt);

            if (_toastTimer > 0f)
            {
                _toastTimer -= udt;
                if (_toastTimer <= 0f) _toastLabel.style.display = DisplayStyle.None;
            }

            if (om == null) return;

            if (pq != null)
            {
                _stageTitle.text = pq.StageTitle;
                _stageGoal.text = pq.StageGoal;
            }
            _prompt.style.display = om.PatientZero == null && !TutorialController.IsOpen ? DisplayStyle.Flex : DisplayStyle.None;

            if (_liveDot != null)
            {
                float dotPulse = 0.45f + 0.55f * Mathf.Sin(Time.unscaledTime * 5.2f);
                _liveDot.style.opacity = dotPulse;
            }

            if (om.Cycle != null)
            {
                bool eclipse = om.Cycle.IsEclipse;
                string phase = om.Cycle.CurrentPhase.ToString().ToUpperInvariant();
                int secs = Mathf.Max(0, Mathf.CeilToInt(om.Cycle.TimeToNextPhase));
                _cycleLabel.text = om.PatientZero == null ? "DAY · READY" : $"{phase} · {secs / 60}:{secs % 60:00}";
                float mult = om.CycleMultiplier;
                _cycleSub.text = $"Bloom x{mult.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}" + (eclipse ? " · ECLIPSE" : "");
                _cycleLabel.style.color = eclipse ? UmbraUITheme.Amber : UmbraUITheme.TextPrimary;
                if (_cycleIcon != null)
                    _cycleIcon.style.backgroundImage = new StyleBackground(eclipse ? UmbraUITheme.EclipseIconTex : UmbraUITheme.SunIconTex);
            }

            int infected = 0, converted = 0, total = Mathf.Max(1, om.TotalSectors);
            var pqStage = PhaseQuestManager.Instance;
            for (int i = 0; i < om.Sectors.Count; i++)
            {
                SectorNode s = om.Sectors[i];
                if (s == null) continue;
                if (s.IsInfected) infected++;
                if (s.IsConverted) converted++;
                if (i < _hexPips.Count)
                {
                    bool sealedCore = s.isCore && pqStage != null && pqStage.Current != Phase.TotalConvergence && pqStage.Current != Phase.Won;
                    Color pipCol = s.IsConverted ? UmbraUITheme.Violet
                                 : sealedCore ? new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.55f)
                                 : s.IsInfected ? new Color(UmbraUITheme.Violet.r, UmbraUITheme.Violet.g, UmbraUITheme.Violet.b, 0.42f)
                                 : new Color(0.14f, 0.22f, 0.28f, 0.85f);
                    _hexPips[i].style.backgroundColor = pipCol;
                    Color bCol = s.IsConverted ? Color.white : (s.IsInfected ? UmbraUITheme.Violet : new Color(0.45f, 0.65f, 0.74f, 0.4f));
                    PlagueUIKit.Border(_hexPips[i], bCol, s.IsConverted ? 1.5f : 1f, 2f);
                }
            }
            _bloomLabel.text = "BLOOM " + PlagueCulture.Pct(om.GlobalSpread);
            _bloomSub.text = $"{converted}/{total} converted · {infected}/{total} active";
            _bloomFill.style.width = Length.Percent(om.GlobalSpread);

            _purgeLabel.text = "PURGE " + PlagueCulture.Pct(om.Purge, 1);
            _purgeSub.text = om.PurgePausedRemaining > 0.05f
                ? $"PAUSED ({Mathf.CeilToInt(om.PurgePausedRemaining)}s)"
                : om.PurgeActive
                    ? $"+{(om.PurgeRatePerSecond * 60f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}%/min"
                    : "dormant";
            RefreshAudioUI();
            _purgeFill.style.width = Length.Percent(om.Purge);
            Color purgeColor = Color.Lerp(UmbraUITheme.Cyan, UmbraUITheme.Crimson, Mathf.InverseLerp(25f, 80f, om.Purge));
            if (om.Purge >= 75f)
                purgeColor = Color.Lerp(purgeColor, Color.white, 0.22f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f)));
            _purgeFill.style.backgroundColor = purgeColor;
            _purgeLabel.style.color = purgeColor;
            _bpLabel.text = om.BioPoints.ToString(System.Globalization.CultureInfo.InvariantCulture);

            // Pulse EVOLVE [Tab] CTA gently whenever player can afford an available evolution
            var evoMgr = EvolutionTreeManager.Instance;
            if (EvolveButton != null && evoMgr != null)
            {
                bool anyBuyable = false;
                foreach (EvolutionTrait tr in evoMgr.Traits) if (evoMgr.CanBuy(tr)) { anyBuyable = true; break; }
                float ep = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.5f);
                Color eBorder = anyBuyable ? Color.Lerp(UmbraUITheme.Violet, UmbraUITheme.Amber, ep) : new Color(UmbraUITheme.Violet.r, UmbraUITheme.Violet.g, UmbraUITheme.Violet.b, 0.65f);
                PlagueUIKit.Border(EvolveButton, eBorder, anyBuyable ? 2f : 1f, 4f);
            }

            if (_alertLabel != null && _alertBox != null)
            {
                float a = om.Alert;
                Color ac = a >= 65f ? UmbraUITheme.Crimson : a >= 35f ? UmbraUITheme.Amber : UmbraUITheme.Cyan;
                _alertLabel.text = PlagueCulture.Pct(a);
                _alertLabel.style.color = ac;
                PlagueUIKit.Border(_alertBox, new Color(ac.r, ac.g, ac.b, 0.55f), 1f, 4f);
            }

            if (_surgeBtn != null)
            {
                bool ready = om.SporeSurgeReady;
                float maxCd = evoMgr != null ? evoMgr.SporeSurgeCooldown : 20f;
                float frac = ready ? 1f : Mathf.Clamp01(1f - om.SporeSurgeCooldownRemaining / Mathf.Max(1f, maxCd));
                _surgeBtn.SetEnabled(ready);
                _surgeBtn.text = ready ? "SURGE [R]" : $"SURGE {Mathf.CeilToInt(om.SporeSurgeCooldownRemaining)}s";
                if (_surgeFill != null)
                {
                    _surgeFill.style.width = Length.Percent(frac * 100f);
                    _surgeFill.style.backgroundColor = ready ? UmbraUITheme.Violet : UmbraUITheme.Cyan;
                }
                PlagueUIKit.Border(_surgeBtn, ready ? UmbraUITheme.Violet : new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.35f), ready ? 1.8f : 1f, 4f);
            }

            int activeSpeed = om.Speed;
            for (int i = 0; i < _speedButtons.Count; i++)
            {
                bool active = activeSpeed == i;
                _speedButtons[i].style.backgroundColor = active ? new Color(0.61f, 0.42f, 1f, 0.95f) : new Color(0.07f, 0.18f, 0.23f, 0.9f);
                _speedButtons[i].style.color = active ? Color.white : UmbraPalette.HullWhiteDay;
            }

            string hover = reticle != null ? reticle.HoverText : "";
            bool showHover = !string.IsNullOrEmpty(hover) && !TutorialController.IsOpen;
            _hoverPill.style.display = showHover ? DisplayStyle.Flex : DisplayStyle.None;
            if (showHover) _hoverLabel.text = $"Reticle: {hover}   [Space / E]";

            UpdateSectorPills(om);
            UpdateCard(om);
        }

        private void UpdateTicker(float dt)
        {
            if (_tickerView == null) return;
            float w = _tickerView.layout.width;
            if (float.IsNaN(w) || w <= 0f) return;
            if (!_tickerRunning)
            {
                (string text, Color color) next;
                if (_queue.Count > 0) { next = _queue.First.Value; _queue.RemoveFirst(); }
                else next = (Filler[_filler++ % Filler.Length], UmbraPalette.HullWhiteDay);
                _tickerLabel.text = next.text;
                _tickerLabel.style.color = next.color;
                // Absolute labels are otherwise limited to the space left of their start position, which clipped
                // headlines entering from the right edge: give the label its full measured width.
                Vector2 size = _tickerLabel.MeasureTextSize(next.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                _tickerTextWidth = float.IsNaN(size.x) || size.x <= 0f ? next.text.Length * 9f : size.x + 8f;
                _tickerLabel.style.width = _tickerTextWidth;
                _tickerX = w;
                _tickerRunning = true;
            }
            float speed = tickerSpeed * (_queue.Count > 2 ? 1.6f : 1f);   // catch up when headlines pile up
            _tickerX -= speed * dt;
            _tickerLabel.style.left = _tickerX;
            if (_tickerX + _tickerTextWidth + 60f < 0f) _tickerRunning = false;
        }

        private void UpdateSectorPills(OutbreakManager om)
        {
            if (worldCamera == null || _root.panel == null) return;
            float pw = _root.layout.width, ph = _root.layout.height;
            if (float.IsNaN(pw) || pw <= 0f) return;
            var sectors = om.Sectors;
            var pq = PhaseQuestManager.Instance;
            float zoomNorm = StrategicCameraController.Instance != null ? StrategicCameraController.Instance.ZoomNormalized : 0.7f;
            float pillScale = Mathf.Lerp(1.0f, 0.88f, zoomNorm);
            float baseOpacity = Mathf.Lerp(0.95f, 0.78f, zoomNorm);
            for (int i = 0; i < _pills.Count; i++)
            {
                VisualElement pill = _pills[i];
                if (i >= sectors.Count || sectors[i] == null) { pill.style.display = DisplayStyle.None; continue; }
                SectorNode s = sectors[i];
                Vector3 sp = worldCamera.WorldToScreenPoint(s.BadgeAnchor);
                Vector2 p = PlagueUIKit.ScreenToPanel(_root, sp);
                float x = Mathf.Clamp(p.x - PillWidth * 0.5f, Edge, pw - PillWidth - Edge);
                float y = Mathf.Clamp(p.y - PillHeight * 0.5f, TopBarHeight + 8f, ph - BottomBarHeight - PillHeight - 8f);
                pill.style.display = DisplayStyle.Flex;
                pill.style.left = x;
                pill.style.top = y;
                bool selected = om.Selected == s;
                pill.style.scale = new Scale(new Vector3(selected ? 1.02f : pillScale, selected ? 1.02f : pillScale, 1f));
                pill.style.opacity = selected ? 0.98f : baseOpacity;

                string state;
                Color col;
                bool sealedCore = s.isCore && pq != null && pq.Current != Phase.TotalConvergence && pq.Current != Phase.Won;
                bool stage2Target = s.sectorIndex == 2 && pq != null && pq.Current == Phase.BreachQuarantine;
                if (sealedCore) { state = "SEALED"; col = Cyan; }
                else if (s.IsConverted) { state = "100% · CONVERTED"; col = new Color(1f, 0.42f, 0.94f); }
                else if (s.IsInfected) { state = PlagueCulture.Pct(s.Bloom); col = Color.Lerp(UmbraPalette.HullWhiteDay, UmbraPalette.BloomEclipse, s.Bloom / 100f); }
                else { state = om.PatientZero == null ? "CLICK TO START" : "CLEAN"; col = om.PatientZero == null ? UmbraPalette.AlertYellow : UmbraPalette.HazeDay; }
                if (stage2Target) { state = "RELAY TARGET · " + state; col = UmbraPalette.AlertYellow; }
                if (s.SuppressedTimer > 0f) { state += " · SUPPRESSED"; col = UmbraPalette.HostileEclipse; }

                _pillName[i].text = $"H{s.sectorIndex} · {s.BiomeTag}";
                _pillState[i].text = state;
                _pillState[i].style.color = col;
                if (i < _pillAccent.Count) _pillAccent[i].style.backgroundColor = col;
                PlagueUIKit.Border(pill, selected ? UmbraPalette.BloomEclipse : new Color(col.r, col.g, col.b, 0.36f), selected ? 1.8f : 1f, 8f);
            }
        }

        private void UpdateCard(OutbreakManager om)
        {
            SectorNode s = om.Selected;
            if (s == null || om.PatientZero == null) { _card.style.display = DisplayStyle.None; _lastSelected = null; return; }
            if (s != _lastSelected)
            {
                _lastSelected = s;
                _cardPulse = 1f;
            }
            if (_cardPulse > 0f)
            {
                _cardPulse = Mathf.Max(0f, _cardPulse - Time.unscaledDeltaTime * 2.8f);
                Color glow = Color.Lerp(new Color(0.61f, 0.42f, 1f, 0.45f), new Color(1f, 0.78f, 0.35f, 0.95f), _cardPulse);
                PlagueUIKit.Border(_card, glow, Mathf.Lerp(1f, 2.2f, _cardPulse), 10f);
            }
            _card.style.display = DisplayStyle.Flex;
            _cardTitle.text = $"HEX {s.sectorIndex} · {s.sectorName}";
            var evo = EvolutionTreeManager.Instance;
            bool adapted = s.IsAdapted(evo);
            _cardBiome.text = $"BIOME: {s.BiomeTag} · {(adapted ? "ADAPTED" : "RESISTING")}";
            _cardBiome.style.color = adapted ? UmbraUITheme.Mint : UmbraUITheme.Amber;
            _card.style.borderLeftColor = adapted ? UmbraUITheme.Mint : UmbraUITheme.Amber;
            var pq = PhaseQuestManager.Instance;
            bool sealedCore = s.isCore && pq != null && pq.Current != Phase.TotalConvergence && pq.Current != Phase.Won;
            _cardState.text = sealedCore ? "STATE: SEALED BY QUARANTINE BARRIER"
                            : s.IsConverted ? "STATE: CONVERTED (immune to Purge)"
                            : s.IsInfected ? "STATE: INFECTED" : "STATE: CLEAN";
            _cardBloom.text = "Bloom " + PlagueCulture.Pct(s.Bloom);
            _cardFill.style.width = Length.Percent(s.Bloom);
            _cardRate.text = s.IsInfected && !s.IsConverted
                ? $"Growth +{(s.GrowthPerSecond * 60f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}% per min"
                : "Growth: none";
            var names = new List<string>();
            foreach (SectorNode n in s.neighbors) if (n != null) names.Add($"H{n.sectorIndex}");
            _cardNeighbors.text = "Adjacent hexes: " + string.Join(", ", names);

            if (s.TryGetResistanceWarning(evo, out string warnMsg, out string recId))
            {
                _recommendedTraitId = recId;
                _cardWarnText.text = warnMsg;
                _cardWarnBox.style.display = DisplayStyle.Flex;
            }
            else
            {
                _recommendedTraitId = null;
                _cardWarnBox.style.display = DisplayStyle.None;
            }

            var threats = new List<string>();
            if (s.SuppressedTimer > 0f) threats.Add("Hunter Drone suppressing this hex");
            foreach (PurgePlaneController p in FindObjectsByType<PurgePlaneController>())
                if (p.Target == s && p.IsClickable) { threats.Add("Purge Shuttle inbound: click to disrupt"); break; }
            _cardThreats.text = string.Join("\n", threats);
            _cardThreats.style.display = threats.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
