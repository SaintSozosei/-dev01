using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Compact sci-fi RPG Encounter Terminal & [L] Chronicle Log Drawer:
    ///  • Auto-pauses simulation via OutbreakManager.SetPause("rpg", true) and restores prior 1x/2x/3x speed on close.
    ///  • Channel header tag (amber/crimson/violet/cyan), colored status bar, subtle typewriter reveal
    ///    (click card or press Space to finish instantly), and ultra-soft muted key-tick SFX.
    ///  • Trait-gated bonus options glow gold/violet when owned or show cleanly locked with the required trait name.
    ///  • Displays crisp outcome snippet + consequence pill before clicking CONTINUE.
    ///  • Toggleable [L] Transmission Log Drawer showing past transmissions, choices, and alignment counters.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class RPGDialogueUI : MonoBehaviour
    {
        public static RPGDialogueUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._modalOpen;
        public static bool IsLogOpen => Instance != null && Instance._logOpen;

        private const string PauseKey = "rpg";

        [SerializeField] private StyleSheet theme;
        [SerializeField] private float charsPerSecond = 68f;

        private UIDocument _doc;
        private VisualElement _root;

        // Encounter modal
        private VisualElement _backdrop, _card, _accentBar, _choicesBox, _outcomeBox;
        private Label _channelTag, _titleLabel, _bodyLabel, _outcomePill, _outcomeText, _skipHint;
        private Button _continueBtn;

        // [L] Chronicle Log Drawer
        private VisualElement _logDrawer;
        private Label _logAlignLabel;
        private ScrollView _logScroll;

        private RPGEncounter _active;
        private bool _modalOpen;
        private bool _logOpen;
        private bool _showingOutcome;
        private float _typeProgress;
        private int _lastChars;

        public void SetTheme(StyleSheet styleSheet) => theme = styleSheet;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
            {
                if (_modalOpen) OutbreakManager.Instance?.SetPause(PauseKey, false);
                Instance = null;
            }
        }

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            Build();
        }

        private void Start()
        {
            if (_root == null) Build();
        }

        private void Build()
        {
            _root = PlagueUIKit.Root(_doc, theme);
            if (_root == null) return;

            BuildEncounterModal();
            BuildLogDrawer();
        }

        private void BuildEncounterModal()
        {
            _backdrop = PlagueUIKit.Box(_root, picking: true);
            _backdrop.AddToClassList("ur-modal-backdrop");
            PlagueUIBlocker.Register(_backdrop);

            _card = PlagueUIKit.Box(_backdrop, picking: true);
            UmbraUITheme.ApplyGlassPanel(_card, UmbraUITheme.Cyan, strong: true);
            _card.style.width = 660;
            _card.style.maxWidth = Length.Percent(92);
            PlagueUIKit.Pad(_card, 18, 22);
            _card.RegisterCallback<PointerDownEvent>(_ => FinishTypewriter());

            // Top channel bar + status indicator
            var head = PlagueUIKit.Box(_card, row: true);
            head.style.justifyContent = Justify.SpaceBetween;
            head.style.alignItems = Align.Center;
            _channelTag = PlagueUIKit.Text(head, "INCOMING TRANSMISSION", 11, FontRole.Numeric, UmbraUITheme.Amber);
            _skipHint = PlagueUIKit.Text(head, "PAUSED · [SPACE] SKIP", 10, FontRole.Numeric, UmbraUITheme.TextMuted);

            _accentBar = new VisualElement { pickingMode = PickingMode.Ignore };
            _accentBar.style.height = 3;
            _accentBar.style.width = Length.Percent(100);
            _accentBar.style.marginTop = 6; _accentBar.style.marginBottom = 10;
            _accentBar.style.backgroundColor = UmbraUITheme.Amber;
            _card.Add(_accentBar);

            _titleLabel = PlagueUIKit.Text(_card, "", 20, FontRole.Display, UmbraUITheme.TextPrimary);
            _titleLabel.style.marginBottom = 8;

            _bodyLabel = PlagueUIKit.Para(_card, "", 15, UmbraUITheme.TextPrimary);
            _bodyLabel.style.minHeight = 58;
            _bodyLabel.style.marginBottom = 14;

            _choicesBox = PlagueUIKit.Box(_card, picking: true);

            // Post-choice consequence readout
            _outcomeBox = PlagueUIKit.Box(_card, picking: true);
            _outcomeBox.style.backgroundColor = new Color(0.03f, 0.08f, 0.12f, 0.90f);
            PlagueUIKit.Border(_outcomeBox, new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.45f), 1f, 6f);
            PlagueUIKit.Pad(_outcomeBox, 10, 14);
            _outcomePill = PlagueUIKit.Text(_outcomeBox, "", 13, FontRole.Numeric, UmbraUITheme.Amber);
            _outcomeText = PlagueUIKit.Para(_outcomeBox, "", 14, UmbraUITheme.TextPrimary);
            _outcomeText.style.marginTop = 5;
            _outcomeText.style.marginBottom = 12;
            _continueBtn = PlagueUIKit.Btn(_outcomeBox, "CONTINUE  [SPACE]", CloseEncounter, true, 0f, 40f, 14);
            _outcomeBox.style.display = DisplayStyle.None;

            _backdrop.style.display = DisplayStyle.None;
        }

        private void BuildLogDrawer()
        {
            _logDrawer = PlagueUIKit.Box(_root, picking: true);
            UmbraUITheme.ApplyGlassPanel(_logDrawer, UmbraUITheme.Cyan, strong: true);
            _logDrawer.style.position = Position.Absolute;
            _logDrawer.style.right = 14f;
            _logDrawer.style.top = PlagueHUDController.TopBarHeight + 14f;
            _logDrawer.style.bottom = PlagueHUDController.BottomBarHeight + 14f;
            _logDrawer.style.width = 430f;
            _logDrawer.style.maxWidth = Length.Percent(90);
            PlagueUIKit.Pad(_logDrawer, 14, 16);

            var head = PlagueUIKit.Box(_logDrawer, row: true);
            head.style.justifyContent = Justify.SpaceBetween;
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 6;
            PlagueUIKit.Text(head, "TRANSMISSION LOG", 16, FontRole.Display, UmbraUITheme.Cyan);
            PlagueUIKit.Btn(head, "CLOSE [L]", () => SetLogOpen(false), false, 92f, 30f, 11);

            _logAlignLabel = PlagueUIKit.Text(_logDrawer, "STEALTH 0 · SWARM 0 · DOMINION 0", 11, FontRole.Numeric, UmbraUITheme.Amber);
            _logAlignLabel.style.marginBottom = 8;

            _logScroll = new ScrollView(ScrollViewMode.Vertical);
            _logScroll.style.flexGrow = 1;
            _logDrawer.Add(_logScroll);

            _logDrawer.style.display = DisplayStyle.None;
            PlagueUIBlocker.Register(_logDrawer);
        }

        // =============================================================================================
        // Encounter Lifecycle
        // =============================================================================================

        public void ShowEncounter(RPGEncounter enc)
        {
            if (enc == null || _root == null) return;
            if (_logOpen) SetLogOpen(false);
            _active = enc;
            _modalOpen = true;
            _showingOutcome = false;
            _typeProgress = 0f;
            _lastChars = 0;

            Color accent = ToneColor(enc.Tone);
            UmbraUITheme.ApplyGlassPanel(_card, accent, strong: true);
            _channelTag.text = enc.ChannelTag;
            _channelTag.style.color = accent;
            _accentBar.style.backgroundColor = accent;
            _titleLabel.text = enc.Title;
            _bodyLabel.text = "";
            _skipHint.text = "PAUSED · [SPACE] SKIP";

            _outcomeBox.style.display = DisplayStyle.None;
            _choicesBox.style.display = DisplayStyle.Flex;
            BuildChoiceButtons(enc);

            _backdrop.style.display = DisplayStyle.Flex;
            OutbreakManager.Instance?.SetPause(PauseKey, true);
            PlagueUtil.Sfx(a => a.PlayEventAlert());
        }

        private void BuildChoiceButtons(RPGEncounter enc)
        {
            _choicesBox.Clear();
            var evo = EvolutionTreeManager.Instance;
            var om = OutbreakManager.Instance;

            foreach (RPGChoice ch in enc.Choices)
            {
                bool hasTrait = string.IsNullOrEmpty(ch.RequiredTraitId) || (evo != null && evo.Has(ch.RequiredTraitId));
                bool canAfford = ch.CostBp <= 0 || (om != null && om.BioPoints >= ch.CostBp);
                bool isTraitBonus = !string.IsNullOrEmpty(ch.RequiredTraitId);
                bool enabled = hasTrait && canAfford;

                RPGChoice captured = ch;
                var rowBtn = new Button(() => SelectChoice(captured));
                rowBtn.RegisterCallback<PointerEnterEvent>(_ => { if (rowBtn.enabledSelf) PlagueUtil.Sfx(a => a.PlayUiHover()); });
                rowBtn.style.flexDirection = FlexDirection.Row;
                rowBtn.style.justifyContent = Justify.SpaceBetween;
                rowBtn.style.alignItems = Align.Center;
                rowBtn.style.minHeight = 44;
                rowBtn.style.marginBottom = 8;
                rowBtn.style.paddingLeft = 12; rowBtn.style.paddingRight = 12;
                rowBtn.style.paddingTop = 6; rowBtn.style.paddingBottom = 6;

                if (isTraitBonus && hasTrait)
                {
                    rowBtn.style.backgroundColor = new Color(0.24f, 0.14f, 0.34f, 0.94f);
                    PlagueUIKit.Border(rowBtn, UmbraUITheme.Amber, 1.8f, 5f);
                }
                else if (enabled)
                {
                    rowBtn.style.backgroundColor = new Color(0.05f, 0.13f, 0.19f, 0.92f);
                    PlagueUIKit.Border(rowBtn, new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.55f), 1.2f, 5f);
                }
                else
                {
                    rowBtn.style.backgroundColor = new Color(0.04f, 0.06f, 0.09f, 0.72f);
                    PlagueUIKit.Border(rowBtn, new Color(0.4f, 0.46f, 0.52f, 0.35f), 1f, 5f);
                }
                rowBtn.SetEnabled(enabled);

                var leftCol = PlagueUIKit.Box(rowBtn);
                leftCol.style.flexShrink = 1;
                string prefix = isTraitBonus ? (hasTrait ? "★ " : "LOCKED · ") : "▸ ";
                var lbl = PlagueUIKit.Text(leftCol, prefix + ch.Label, 14, FontRole.BodyBold,
                    !enabled ? UmbraUITheme.TextMuted : (isTraitBonus ? UmbraUITheme.Amber : UmbraUITheme.TextPrimary));
                lbl.style.whiteSpace = WhiteSpace.NoWrap;

                if (isTraitBonus && !hasTrait)
                {
                    PlagueUIKit.Text(leftCol, $"Requires Evolution: {ch.RequiredTraitName}", 11, FontRole.Numeric, UmbraUITheme.Amber);
                }
                else if (!canAfford)
                {
                    PlagueUIKit.Text(leftCol, $"Need {ch.CostBp} BP", 11, FontRole.Numeric, UmbraUITheme.Crimson);
                }

                var pill = PlagueUIKit.Text(rowBtn, ch.ConsequencePill, 12, FontRole.Numeric,
                    !enabled ? UmbraUITheme.TextMuted : (isTraitBonus ? UmbraUITheme.Violet : UmbraUITheme.Cyan));
                pill.style.flexShrink = 0;
                pill.style.marginLeft = 10;

                _choicesBox.Add(rowBtn);
            }
        }

        private void SelectChoice(RPGChoice choice)
        {
            if (!_modalOpen || _showingOutcome || _active == null || choice == null) return;
            var om = OutbreakManager.Instance;
            if (om == null) { CloseEncounter(); return; }

            if (choice.CostBp > 0 && !om.TrySpendBioPoints(choice.CostBp))
            {
                PlagueHUDController.Toast($"Need {choice.CostBp} BP for this option");
                return;
            }

            FinishTypewriter();
            choice.Apply?.Invoke(om, _active.ContextHex);
            InfectionRPGManager.Instance?.RecordLog(_active, choice);

            // World floating confirmation over the context hex if available
            if (_active.ContextHex != null)
                PlagueFeedbackFX.SpawnFloatingText(_active.ContextHex.Center(25f), choice.ConsequencePill, UmbraUITheme.Amber, 18);

            _showingOutcome = true;
            _choicesBox.style.display = DisplayStyle.None;
            _outcomePill.text = choice.ConsequencePill;
            _outcomeText.text = choice.OutcomeText;
            _outcomeBox.style.display = DisplayStyle.Flex;
            _skipHint.text = "TRANSMISSION LOGGED";
            PlagueUtil.Sfx(a => a.PlayUiClick());
        }

        public void CloseEncounter()
        {
            if (!_modalOpen) return;
            _modalOpen = false;
            _showingOutcome = false;
            _active = null;
            if (_backdrop != null) _backdrop.style.display = DisplayStyle.None;
            OutbreakManager.Instance?.SetPause(PauseKey, false);
        }

        private void FinishTypewriter()
        {
            if (!_modalOpen || _active == null) return;
            _typeProgress = _active.Body.Length;
            _lastChars = _active.Body.Length;
            _bodyLabel.text = _active.Body;
        }

        // =============================================================================================
        // [L] Chronicle Log Drawer
        // =============================================================================================

        public void ToggleLog() => SetLogOpen(!_logOpen);

        public void SetLogOpen(bool open)
        {
            if (open && (_modalOpen || TutorialController.IsOpen || EvolutionTreeUI.IsOpen)) return;
            _logOpen = open;
            if (_logDrawer != null) _logDrawer.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (open) RefreshLogDrawer();
            PlagueUtil.Sfx(a => a.PlayUiClick());
        }

        private void RefreshLogDrawer()
        {
            if (_logScroll == null) return;
            _logScroll.Clear();
            var mgr = InfectionRPGManager.Instance;
            if (_logAlignLabel != null && mgr != null)
                _logAlignLabel.text = $"STEALTH {mgr.StealthScore} · SWARM {mgr.SwarmScore} · DOMINION {mgr.DominionScore}";

            if (mgr == null || mgr.Chronicle.Count == 0)
            {
                PlagueUIKit.Para(_logScroll, "No transmissions logged yet. Select Patient Zero and expand across the 7 hexes to intercept colony comms.", 13, UmbraUITheme.TextMuted);
                return;
            }

            // Newest first
            for (int i = mgr.Chronicle.Count - 1; i >= 0; i--)
            {
                RPGLogEntry e = mgr.Chronicle[i];
                Color col = ToneColor(e.Tone);
                var card = PlagueUIKit.Box(_logScroll);
                card.style.marginBottom = 8;
                card.style.backgroundColor = new Color(0.03f, 0.07f, 0.11f, 0.90f);
                PlagueUIKit.Border(card, new Color(col.r, col.g, col.b, 0.35f), 1f, 5f);
                card.style.borderLeftWidth = 3;
                card.style.borderLeftColor = col;
                PlagueUIKit.Pad(card, 7, 10);

                var top = PlagueUIKit.Box(card, row: true);
                top.style.justifyContent = Justify.SpaceBetween;
                PlagueUIKit.Text(top, e.ChannelTag, 10, FontRole.Numeric, col);
                PlagueUIKit.Text(top, e.Timestamp, 10, FontRole.Numeric, UmbraUITheme.TextMuted);

                PlagueUIKit.Text(card, e.Title, 13, FontRole.Display, UmbraUITheme.TextPrimary).style.marginTop = 2;
                PlagueUIKit.Text(card, "▸ " + e.ChosenLabel, 12, FontRole.BodyBold, UmbraUITheme.Amber).style.marginTop = 2;
                PlagueUIKit.Para(card, e.OutcomeSummary, 11, UmbraUITheme.TextMuted).style.marginTop = 2;
            }
        }

        // =============================================================================================
        // Update (unscaled typewriter + Space shortcut)
        // =============================================================================================

        private void Update()
        {
            if (!_modalOpen || _active == null) return;

            var kb = Keyboard.current;
            if (_typeProgress < _active.Body.Length)
            {
                _typeProgress = Mathf.Min(_active.Body.Length, _typeProgress + charsPerSecond * Time.unscaledDeltaTime);
                int count = Mathf.FloorToInt(_typeProgress);
                if (count != _lastChars)
                {
                    _lastChars = count;
                    _bodyLabel.text = _active.Body.Substring(0, count);
                    if (count % 3 == 0) PlagueUtil.Sfx(a => a.PlayTypeTick());
                }
                if (kb != null && kb.spaceKey.wasPressedThisFrame) FinishTypewriter();
                return;
            }

            if (_showingOutcome && kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                CloseEncounter();
        }

        private static Color ToneColor(RPGChannelTone tone)
        {
            switch (tone)
            {
                case RPGChannelTone.HiveMind:    return UmbraUITheme.Violet;
                case RPGChannelTone.Critical:    return UmbraUITheme.Crimson;
                case RPGChannelTone.Telemetry:   return UmbraUITheme.Cyan;
                default:                         return UmbraUITheme.Amber;
            }
        }
    }
}
