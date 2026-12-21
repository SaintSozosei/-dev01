using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Colony;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Quest;

namespace UmbraReach.UI
{
    /// <summary>
    /// Plague Inc.-style top news ticker (GDD §5.4a). A full-width strip that scrolls one headline at a time,
    /// reacting to sector Bloom milestones (first spread, 25/50/75 %, lost), colony-wide average milestones,
    /// Day/Eclipse phase changes, quest stage completions and sector bubble pops. Urgent headlines jump the queue.
    /// Read-only: it only listens to the existing managers and never changes game state.
    /// Added at runtime by PlagueOverlayBootstrap, so no scene file references it.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class NewsTickerUI : MonoBehaviour
    {
        public const float StripHeight = 28f;

        [SerializeField] private float scrollSpeed = 120f;      // px per second (unscaled)
        [SerializeField] private float milestonePollInterval = 0.5f;
        [SerializeField] private float gapBetweenHeadlines = 60f; // px

        private static readonly string[] FillerHeadlines =
        {
            "MERIDIAN STATION — colony grid holding · KESTREL recon shuttle on patrol over the canyon",
            "TRAPPIST-1e — tidal winds steady along the west terraces",
            "LANTERN: sector containment crews stand by for shuttle support",
            "Science desk: the Umbral Bloom feeds on darkness — expect faster spread during eclipse",
            "Hydro Docks report turquoise shallows calm · drones on scheduled patrol",
        };

        private struct Headline
        {
            public string Text;
            public Color Color;
        }

        private UIDocument _doc;
        private VisualElement _strip;
        private VisualElement _viewport;
        private Label _scrollLabel;
        private readonly LinkedList<Headline> _queue = new LinkedList<Headline>();
        private float _x;
        private bool _scrolling;
        private int _fillerIndex;
        private float _pollTimer;

        private AnomalyManager _anomaly;
        private CycleManager _cycle;
        private QuestManager _quest;
        private readonly Dictionary<Sector, int> _sectorBucket = new Dictionary<Sector, int>();
        private readonly HashSet<Sector> _sectorLost = new HashSet<Sector>();
        private int _globalBucket;
        private bool _baselineTaken;

        private static readonly float[] SectorMilestones = { 25f, 50f, 75f };
        private static readonly float[] GlobalMilestones = { 10f, 25f, 50f, 75f };

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            BuildLayout();
            SectorBubbleSpawner.OnBubblePopped += HandleBubblePopped;
        }

        private void OnDisable()
        {
            SectorBubbleSpawner.OnBubblePopped -= HandleBubblePopped;
            if (_cycle != null) _cycle.OnPhaseChanged -= HandlePhaseChanged;
            if (_quest != null) _quest.OnStageChanged -= HandleStageChanged;
        }

        private void Start()
        {
            _anomaly = AnomalyManager.Instance != null ? AnomalyManager.Instance : FindAnyObjectByType<AnomalyManager>();
            _cycle = FindAnyObjectByType<CycleManager>();
            _quest = QuestManager.Instance != null ? QuestManager.Instance : FindAnyObjectByType<QuestManager>();
            if (_cycle != null) _cycle.OnPhaseChanged += HandlePhaseChanged;
            if (_quest != null) _quest.OnStageChanged += HandleStageChanged;

            Push("BREAKING: Umbral Bloom outbreak confirmed at Meridian Station — colony on alert", UmbraPalette.BloomEclipse, true);
        }

        private void BuildLayout()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;

            _strip = new VisualElement { name = "NewsTicker", pickingMode = PickingMode.Ignore };
            _strip.style.position = Position.Absolute;
            _strip.style.left = 0;
            _strip.style.right = 0;
            _strip.style.top = 0;
            _strip.style.height = StripHeight;
            _strip.style.flexDirection = FlexDirection.Row;
            _strip.style.alignItems = Align.Center;
            _strip.style.backgroundColor = new Color(0.03f, 0.07f, 0.09f, 0.92f);
            _strip.style.borderBottomWidth = 1;
            _strip.style.borderBottomColor = new Color(0.37f, 0.83f, 0.79f, 0.45f);
            root.Add(_strip);

            var badge = new Label("UMBRAL NEWS");
            badge.pickingMode = PickingMode.Ignore;
            badge.style.height = StripHeight;
            badge.style.paddingLeft = 14;
            badge.style.paddingRight = 14;
            badge.style.unityTextAlign = TextAnchor.MiddleCenter;
            badge.style.unityFontStyleAndWeight = FontStyle.Bold;
            badge.style.fontSize = 14;
            badge.style.color = UmbraPalette.HazardBlack;
            badge.style.backgroundColor = UmbraPalette.HostileDay;
            _strip.Add(badge);

            _viewport = new VisualElement { pickingMode = PickingMode.Ignore };
            _viewport.style.flexGrow = 1;
            _viewport.style.height = StripHeight;
            _viewport.style.overflow = Overflow.Hidden;
            _strip.Add(_viewport);

            _scrollLabel = new Label(string.Empty) { pickingMode = PickingMode.Ignore };
            _scrollLabel.style.position = Position.Absolute;
            _scrollLabel.style.top = 0;
            _scrollLabel.style.height = StripHeight;
            _scrollLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            _scrollLabel.style.fontSize = 15;
            _scrollLabel.style.whiteSpace = WhiteSpace.NoWrap;
            _viewport.Add(_scrollLabel);
        }

        private void Update()
        {
            GameManager gm = GameManager.Instance;
            bool visible = gm == null || gm.State == GameState.Playing;
            if (_strip != null) _strip.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            _pollTimer -= Time.unscaledDeltaTime;
            if (_pollTimer <= 0f)
            {
                _pollTimer = milestonePollInterval;
                PollMilestones();
            }

            Scroll(Time.unscaledDeltaTime);
        }

        private void Scroll(float dt)
        {
            if (_viewport == null || _scrollLabel == null) return;
            float viewWidth = _viewport.layout.width;
            if (float.IsNaN(viewWidth) || viewWidth <= 0f) return;

            if (!_scrolling)
            {
                Headline next = _queue.Count > 0 ? DequeueFirst() : NextFiller();
                _scrollLabel.text = next.Text;
                _scrollLabel.style.color = next.Color;
                _x = viewWidth;
                _scrolling = true;
            }

            _x -= scrollSpeed * dt;
            _scrollLabel.style.translate = new Translate(_x, 0f);

            float textWidth = _scrollLabel.layout.width;
            if (!float.IsNaN(textWidth) && textWidth > 0f && _x + textWidth + gapBetweenHeadlines < 0f)
                _scrolling = false;
        }

        private Headline DequeueFirst()
        {
            Headline h = _queue.First.Value;
            _queue.RemoveFirst();
            return h;
        }

        private Headline NextFiller()
        {
            string text = FillerHeadlines[_fillerIndex % FillerHeadlines.Length];
            _fillerIndex++;
            return new Headline { Text = text, Color = UmbraPalette.HullWhiteDay };
        }

        /// <summary>Queue a headline. Urgent headlines go to the front of the queue.</summary>
        public void Push(string text, Color color, bool urgent = false)
        {
            var h = new Headline { Text = text, Color = color };
            if (urgent) _queue.AddFirst(h);
            else _queue.AddLast(h);
            while (_queue.Count > 8) _queue.RemoveLast();
        }

        private void PollMilestones()
        {
            if (_anomaly == null || _anomaly.Sectors == null) return;

            // First poll only records the starting state, so pre-seeded sectors do not fire a burst of headlines.
            if (!_baselineTaken)
            {
                foreach (Sector s in _anomaly.Sectors)
                {
                    if (s == null) continue;
                    _sectorBucket[s] = Bucket(s.BloomPercent, SectorMilestones, true);
                    if (s.IsLost) _sectorLost.Add(s);
                }
                _globalBucket = Bucket(_anomaly.AverageBloomPercent, GlobalMilestones, false);
                _baselineTaken = true;
                return;
            }

            foreach (Sector s in _anomaly.Sectors)
            {
                if (s == null) continue;

                if (s.IsLost)
                {
                    if (_sectorLost.Add(s))
                        Push($"SECTOR LOST: {s.sectorName} overrun by the Umbral Bloom — {_anomaly.LostSectorCount}/4 sectors gone",
                            UmbraPalette.HostileEclipse, true);
                    continue;
                }

                int bucket = Bucket(s.BloomPercent, SectorMilestones, true);
                _sectorBucket.TryGetValue(s, out int prev);
                if (bucket > prev)
                {
                    if (bucket == 1)
                        Push($"Bloom detected in {s.sectorName} — containment teams dispatched", UmbraPalette.BloomEclipse);
                    else
                    {
                        float pct = SectorMilestones[bucket - 2];
                        bool severe = pct >= 50f;
                        string tail = pct >= 75f ? "sector on the edge of collapse"
                                    : pct >= 50f ? "now seeding neighbouring sectors"
                                    : "spread accelerating";
                        Push($"{s.sectorName} passes {pct:0}% Bloom — {tail}",
                            severe ? UmbraPalette.HostileEclipse : UmbraPalette.AlertYellow, severe);
                    }
                }
                _sectorBucket[s] = bucket;
            }

            int g = Bucket(_anomaly.AverageBloomPercent, GlobalMilestones, false);
            if (g > _globalBucket)
            {
                float pct = GlobalMilestones[g - 1];
                Push($"GLOBAL OUTBREAK: Umbral Bloom covers {pct:0}% of Meridian Station", UmbraPalette.HostileEclipse, pct >= 50f);
            }
            _globalBucket = g;
        }

        /// <summary>
        /// Index of the highest milestone reached. With countFirstSpread, 0 = clean, 1 = infected below the first
        /// milestone, 2.. = milestone index + 2. Without it, 0 = below the first milestone, 1.. = milestone index + 1.
        /// </summary>
        private static int Bucket(float pct, float[] milestones, bool countFirstSpread)
        {
            int b = 0;
            if (countFirstSpread)
            {
                if (pct <= 0.01f) return 0;
                b = 1;
            }
            for (int i = 0; i < milestones.Length; i++)
                if (pct >= milestones[i]) b = (countFirstSpread ? 2 : 1) + i;
            return b;
        }

        private void HandlePhaseChanged(CyclePhase phase)
        {
            switch (phase)
            {
                case CyclePhase.Dusk:
                    Push("Eclipse approaching — solar arrays winding down, colony switching to reserve power", UmbraPalette.AlertYellow);
                    break;
                case CyclePhase.Eclipse:
                    Push("ECLIPSE: TRAPPIST-1 blocked — darkness feeds the Bloom, spread rates surging", UmbraPalette.HostileEclipse, true);
                    break;
                case CyclePhase.Dawn:
                    Push("Dawn over the canyon — solar output returning, Bloom growth easing", UmbraPalette.GlassAccentDay);
                    break;
            }
        }

        private void HandleStageChanged(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.Stage2_WakeRelay:
                    Push("STAGE 1 COMPLETE: power cells recovered — the relay console can be woken", UmbraPalette.GlassAccentEclipse, true);
                    break;
                case QuestStage.Stage3_FireGate:
                    Push("STAGE 2 COMPLETE: relay online — array switches and the Stabilization Gate are live", UmbraPalette.GlassAccentEclipse, true);
                    break;
                case QuestStage.Completed:
                    Push("STAGE 3 COMPLETE: Stabilization Gate fired — the canyon is stabilizing", UmbraPalette.GlassAccentEclipse, true);
                    break;
            }
        }

        private void HandleBubblePopped(Sector sector, SectorBubbleSpawner.BubbleKind kind)
        {
            string where = sector != null ? sector.sectorName : "the canyon";
            if (kind == SectorBubbleSpawner.BubbleKind.Containment)
                Push($"Containment burst over {where} — local Bloom spread stalled", UmbraPalette.GlassAccentDay);
            else
                Push($"Energy bubble recovered over {where} — reserve grid topped up", UmbraPalette.ShuttleRingEclipse);
        }
    }
}
