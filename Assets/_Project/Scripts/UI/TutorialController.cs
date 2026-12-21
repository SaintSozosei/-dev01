using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Skippable 5-step coachmark tutorial for ColonyOutpost_Level1.
    /// Opens automatically the first time the level is played (PlayerPrefs "UmbraReach.TutorialSeen") and again from
    /// the "?" button in the top bar or "How to play" in the pause menu. While open it pauses the simulation through
    /// OutbreakManager.SetPause("tutorial"), which restores the chosen speed when it closes, and outlines the HUD element
    /// or world object each step talks about. Keys: Enter / Right = Next, Left = Back, Esc = Skip.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class TutorialController : MonoBehaviour
    {
        public const string SeenKey = "UmbraReach.TutorialSeen";
        private const string PauseKey = "tutorial";

        public static TutorialController Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._open;

        [SerializeField] private StyleSheet theme;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private Transform relayConsole;
        [SerializeField] private bool openOnFirstRun = true;

        private enum CardSpot { AboveBottomBar, BelowTopBar, Centre }

        private struct Step
        {
            public string Title, Body;
            public CardSpot Spot;
            public System.Func<TutorialController, IEnumerable<VisualElement>> UiTargets;
            public System.Func<TutorialController, Vector3?> WorldTarget;
        }

        private static readonly Color Accent = new Color(1f, 0.82f, 0.3f);

        private UIDocument _doc;
        private VisualElement _root, _dimmer, _card;
        private Label _counter, _title, _body;
        private Button _back, _next;
        private readonly List<VisualElement> _dots = new List<VisualElement>();
        private readonly List<VisualElement> _frames = new List<VisualElement>();
        private VisualElement _worldMarker;
        private Step[] _steps;
        private int _index;
        private bool _open;
        private bool _autoOpenPending;

        public void SetReferences(StyleSheet styleSheet, Camera cam, Transform console)
        {
            theme = styleSheet; worldCamera = cam; relayConsole = console;
        }

        private void Awake()
        {
            Instance = this;
            _steps = BuildSteps();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                if (_open) OutbreakManager.Instance?.SetPause(PauseKey, false);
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
            if (worldCamera == null) worldCamera = Camera.main;
            _autoOpenPending = openOnFirstRun && PlayerPrefs.GetInt(SeenKey, 0) == 0;
        }

        // =============================================================================================
        // Steps (text as specified for the course build)
        // =============================================================================================

        private static Step[] BuildSteps()
        {
            HUD H(TutorialController t) => new HUD(PlagueHUDController.Instance);
            return new[]
            {
                new Step
                {
                    Title = "7-Hex Colony Goal",
                    Body = "Spread the violet Umbral Bloom to 100% across all 7 hex sectors before the Colony Purge (the Cure) reaches 100%.\n\n" +
                           "Left bar: Global Bloom % and infected hexes (x/7). Middle bar: Colony Purge progress.",
                    Spot = CardSpot.Centre,
                    UiTargets = t => H(t).Of(h => h.BloomBlock, h => h.PurgeBlock),
                },
                new Step
                {
                    Title = "Pop Bubbles & Command Reticle",
                    Body = "Left-click glowing 3D bubbles over infected hexes, or move the WASD/Arrow Command Reticle over them and press Space / E.\n\n" +
                           "Orange bubbles grant Bio-Points (BP), violet ones burst Bloom spread, blue ones slow the Purge.",
                    Spot = CardSpot.BelowTopBar,
                    UiTargets = t => H(t).Of(h => h.BioPointsLabel),
                    WorldTarget = t => t.BubbleOrReticle(),
                },
                new Step
                {
                    Title = "Evolution Matrix [Tab]",
                    Body = "Press Tab or click EVOLVE (auto-pauses the game) to navigate the 14-node branching Evolution Matrix.\n\n" +
                           "Each hex has a Biome resistance (Thermal, Aquatic, Air Hub, Cold/Wet). Adapt to break resistance, balance Alert vs Stealth, or Devolve to pivot!",
                    Spot = CardSpot.AboveBottomBar,
                    UiTargets = t => H(t).Of(h => h.EvolveButton),
                },
                new Step
                {
                    Title = "3-Stage Mission",
                    Body = "1. Pick Patient Zero on any outer hex (H1–H6) and reach 35% spread across the outer 6 hexes.\n" +
                           "2. Click or activate the Relay Console on Hex 2 (Relay Ridge) to drop the Quarantine Barrier sealing Hex 0 (Core Citadel).\n" +
                           "3. Infect Hex 0 and convert all 7 hexes to 100%.",
                    Spot = CardSpot.Centre,
                    UiTargets = t => H(t).Of(h => h.StageBadge),
                    WorldTarget = t => t.relayConsole != null ? t.relayConsole.position : (Vector3?)null,
                },
                new Step
                {
                    Title = "Spore Surge [R], Speed & Eclipse",
                    Body = "Trigger SURGE [R] every 20s for a violet Bloom burst (stronger during Eclipse!), use II / 1x / 2x / 3x speed controls, and press Esc to pause.\n\n" +
                           "Watch your Alert %: higher Alert earns bonus BP faster, but wakes Colony Purge sooner.",
                    Spot = CardSpot.Centre,
                    UiTargets = t => H(t).Of(h => h.SpeedGroup, h => h.CycleBadge),
                },
            };
        }

        /// <summary>Null-safe accessor for HUD anchors.</summary>
        private readonly struct HUD
        {
            private readonly PlagueHUDController _h;
            public HUD(PlagueHUDController h) { _h = h; }
            public IEnumerable<VisualElement> Of(params System.Func<PlagueHUDController, VisualElement>[] picks)
            {
                if (_h == null) yield break;
                foreach (var p in picks) { VisualElement e = p(_h); if (e != null) yield return e; }
            }
        }

        private Vector3? BubbleOrReticle()
        {
            PoppableBubble bubble = FindAnyObjectByType<PoppableBubble>();
            if (bubble != null && bubble.IsClickable) return bubble.transform.position;
            var reticle = FindAnyObjectByType<CommandReticleController>();
            return reticle != null ? reticle.transform.position : (Vector3?)null;
        }

        // =============================================================================================
        // UI
        // =============================================================================================

        private void Build()
        {
            _root = PlagueUIKit.Root(_doc, theme);
            if (_root == null) return;

            _dimmer = new VisualElement { pickingMode = PickingMode.Ignore };
            _dimmer.style.position = Position.Absolute;
            _dimmer.style.left = 0; _dimmer.style.right = 0; _dimmer.style.top = 0; _dimmer.style.bottom = 0;
            _dimmer.style.backgroundColor = new Color(0.015f, 0.035f, 0.055f, 0.46f);
            _dimmer.style.display = DisplayStyle.None;
            _root.Add(_dimmer);

            for (int i = 0; i < 2; i++)
            {
                var frame = PlagueUIKit.Box(_root);
                frame.style.position = Position.Absolute;
                PlagueUIKit.Border(frame, Accent, 3f, 10f);
                frame.style.display = DisplayStyle.None;
                _frames.Add(frame);
            }
            _worldMarker = PlagueUIKit.Box(_root);
            _worldMarker.style.position = Position.Absolute;
            _worldMarker.style.width = 110; _worldMarker.style.height = 110;
            PlagueUIKit.Border(_worldMarker, Accent, 3f, 55f);
            _worldMarker.style.display = DisplayStyle.None;

            _card = PlagueUIKit.Box(_root, picking: true);
            UmbraUITheme.ApplyGlassPanel(_card, UmbraUITheme.Amber, strong: true);
            _card.style.position = Position.Absolute;
            _card.style.width = 560;
            _card.style.left = Length.Percent(50);
            _card.style.translate = new Translate(Length.Percent(-50), 0);
            PlagueUIKit.Pad(_card, 16, 22);

            var head = PlagueUIKit.Box(_card, row: true);
            head.style.justifyContent = Justify.SpaceBetween;
            head.style.alignItems = Align.Center;
            _counter = PlagueUIKit.Text(head, "", 12, FontRole.Numeric, Accent);
            _counter.style.flexShrink = 0;
            var dots = PlagueUIKit.Box(head, row: true);
            dots.style.flexShrink = 0;
            for (int i = 0; i < 5; i++)
            {
                var d = PlagueUIKit.Box(dots);
                d.style.width = 10; d.style.height = 10; d.style.marginLeft = 6;
                PlagueUIKit.Border(d, Accent, 1f, 5f);
                _dots.Add(d);
            }

            _title = PlagueUIKit.Text(_card, "", 20, FontRole.Display, UmbraPalette.HullWhiteDay);
            _title.style.marginTop = 6;
            _body = PlagueUIKit.Para(_card, "", 15, UmbraPalette.HazeDay);
            _body.style.marginTop = 8;
            _body.style.marginBottom = 14;

            var row = PlagueUIKit.Box(_card, row: true);
            row.style.alignItems = Align.Center;
            var skip = PlagueUIKit.Btn(row, "Skip Tutorial", () => Close(true), false, 150f, 40f, 14);
            var spacer = PlagueUIKit.Box(row);
            spacer.style.flexGrow = 1;
            _back = PlagueUIKit.Btn(row, "Back", () => Show(_index - 1), false, 96f, 40f, 15);
            _back.style.marginRight = 8;
            _next = PlagueUIKit.Btn(row, "Next", Next, true, 150f, 40f, 15);
            skip.tooltip = "You can reopen the tutorial with the ? button";

            _card.style.display = DisplayStyle.None;
            PlagueUIBlocker.Register(_card);
        }

        public void Open(int step)
        {
            if (_root == null) Build();
            var om = OutbreakManager.Instance;
            if (om != null && om.HasEnded) return;
            if (PlagueHUDController.Instance != null && PlagueHUDController.Instance.IsPauseMenuOpen)
                PlagueHUDController.Instance.TogglePauseMenu();
            if (EvolutionTreeUI.IsOpen) EvolutionTreeUI.Instance?.SetOpen(false);
            _open = true;
            if (_dimmer != null) _dimmer.style.display = DisplayStyle.Flex;
            _card.style.display = DisplayStyle.Flex;
            om?.SetPause(PauseKey, true);
            Show(step);
        }

        public void Close(bool markSeen)
        {
            if (!_open) return;
            _open = false;
            if (_dimmer != null) _dimmer.style.display = DisplayStyle.None;
            _card.style.display = DisplayStyle.None;
            foreach (VisualElement f in _frames) f.style.display = DisplayStyle.None;
            _worldMarker.style.display = DisplayStyle.None;
            if (markSeen) { PlayerPrefs.SetInt(SeenKey, 1); PlayerPrefs.Save(); }
            OutbreakManager.Instance?.SetPause(PauseKey, false);
        }

        private void Next()
        {
            if (_index >= _steps.Length - 1) Close(true);
            else Show(_index + 1);
        }

        private void Show(int i)
        {
            _index = Mathf.Clamp(i, 0, _steps.Length - 1);
            Step s = _steps[_index];
            _counter.text = $"HOW TO PLAY  {_index + 1}/{_steps.Length}";
            _title.text = s.Title;
            _body.text = s.Body;
            _back.SetEnabled(_index > 0);
            _next.text = _index == _steps.Length - 1 ? "Start playing" : "Next";
            for (int d = 0; d < _dots.Count; d++)
                _dots[d].style.backgroundColor = d == _index ? Accent : new Color(0f, 0f, 0f, 0f);

            _card.style.top = StyleKeyword.Auto; _card.style.bottom = StyleKeyword.Auto;
            switch (s.Spot)
            {
                case CardSpot.AboveBottomBar: _card.style.bottom = PlagueHUDController.BottomBarHeight + 24f; break;
                case CardSpot.BelowTopBar: _card.style.top = PlagueHUDController.TopBarHeight + 24f; break;
                default: _card.style.top = Length.Percent(30); break;
            }
        }

        // =============================================================================================
        // Update: keys + highlight tracking
        // =============================================================================================

        private void Update()
        {
            if (_autoOpenPending && PlagueHUDController.Instance != null && PlagueHUDController.Instance.TopBar != null)
            {
                _autoOpenPending = false;
                Open(0);
            }
            if (!_open) return;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) Next();
                else if (kb.leftArrowKey.wasPressedThisFrame) Show(_index - 1);
            }

            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 5f);
            Color c = new Color(Accent.r, Accent.g, Accent.b, pulse);

            Step s = _steps[_index];
            int n = 0;
            if (s.UiTargets != null)
            {
                foreach (VisualElement target in s.UiTargets(this))
                {
                    if (n >= _frames.Count) break;
                    Rect r = target.worldBound;
                    if (float.IsNaN(r.width) || r.width <= 0f) continue;
                    VisualElement f = _frames[n++];
                    f.style.display = DisplayStyle.Flex;
                    f.style.left = r.xMin - 6f; f.style.top = r.yMin - 6f;
                    f.style.width = r.width + 12f; f.style.height = r.height + 12f;
                    PlagueUIKit.Border(f, c, 3f, 10f);
                }
            }
            for (int k = n; k < _frames.Count; k++) _frames[k].style.display = DisplayStyle.None;

            Vector3? world = s.WorldTarget != null ? s.WorldTarget(this) : null;
            if (world.HasValue && worldCamera != null)
            {
                Vector3 sp = worldCamera.WorldToScreenPoint(world.Value);
                Vector2 p = PlagueUIKit.ScreenToPanel(_root, sp);
                _worldMarker.style.display = sp.z > 0f ? DisplayStyle.Flex : DisplayStyle.None;
                float size = 110f + 14f * pulse;
                _worldMarker.style.width = size; _worldMarker.style.height = size;
                _worldMarker.style.left = p.x - size * 0.5f; _worldMarker.style.top = p.y - size * 0.5f;
                PlagueUIKit.Border(_worldMarker, c, 3f, size * 0.5f);
            }
            else _worldMarker.style.display = DisplayStyle.None;
        }
    }
}
