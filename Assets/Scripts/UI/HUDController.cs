using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Colony;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Interactables;
using UmbraReach.Player;
using UmbraReach.Quest;
using UmbraReach.Resources;

namespace UmbraReach.UI
{
    /// <summary>
    /// In-level HUD matching GDD §5.4:
    /// Top-left O2 & Energy bars (with ghost trail, 30%/15% pulse, Grid Collapse countdown, Shards),
    /// Top-center Day/Eclipse cycle dial & countdown,
    /// Top-right Colony Bloom average bar + 6 color-coded sector pips,
    /// Bottom-left LANTERN comms box (auto-hides after 4.5s),
    /// Bottom-right Stage 1-3 Quest Tracker + Array Switch timers,
    /// Center-bottom [E] interaction prompt + hold progress bar,
    /// Off-screen objective directional indicator, and Boundary storm warning.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class HUDController : MonoBehaviour
    {
        [SerializeField] private StyleSheet themeStyleSheet;

        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _criticalVignette;

        // Top-left resources
        private Label _o2Label;
        private VisualElement _o2Fill;
        private VisualElement _o2Ghost;
        private Label _energyLabel;
        private VisualElement _energyFill;
        private VisualElement _energyGhost;
        private Label _gridCollapseLabel;
        private Label _shardsLabel;
        private Label _keycardLabel;

        // Top-center cycle dial
        private Label _phaseLabel;
        private Label _phaseCountdownLabel;
        private VisualElement _cycleMarker;
        private Label _sectorNameLabel;

        // Top-right colony bloom
        private Label _bloomAvgLabel;
        private VisualElement _bloomFill;
        private readonly List<Label> _sectorPips = new List<Label>();
        private Label _graceLabel;

        // Bottom-left LANTERN comms
        private VisualElement _commsPanel;
        private Label _commsText;
        private float _commsHideTimer;

        // Bottom-right quest tracker
        private Label _questStageLabel;
        private Label _questSubLabel;
        private Label _switchTimersLabel;

        // Prompts & warnings
        private VisualElement _interactPanel;
        private Label _interactLabel;
        private VisualElement _interactFill;
        private Label _boundaryWarningLabel;
        private Label _objectiveArrowLabel;

        private float _o2GhostVal = 100f;
        private float _energyGhostVal = 60f;

        private ResourceManager _resources;
        private CycleManager _cycle;
        private AnomalyManager _anomaly;
        private QuestManager _quest;
        private BoundaryClamp _boundary;

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            BuildLayout();
            if (GameManager.Instance != null)
                GameManager.Instance.OnLanternMessage += ShowCommsMessage;
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.OnLanternMessage -= ShowCommsMessage;
        }

        private void Start()
        {
            _resources = ResourceManager.Instance != null ? ResourceManager.Instance : FindAnyObjectByType<ResourceManager>();
            _cycle = FindAnyObjectByType<CycleManager>();
            _anomaly = AnomalyManager.Instance != null ? AnomalyManager.Instance : FindAnyObjectByType<AnomalyManager>();
            _quest = QuestManager.Instance != null ? QuestManager.Instance : FindAnyObjectByType<QuestManager>();
            if (ShuttleController.Instance != null)
                _boundary = ShuttleController.Instance.GetComponent<BoundaryClamp>();

            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnLanternMessage -= ShowCommsMessage;
                GameManager.Instance.OnLanternMessage += ShowCommsMessage;
            }
        }

        public void SetStyleSheet(StyleSheet ss)
        {
            themeStyleSheet = ss;
        }

        private void BuildLayout()
        {
            VisualElement docRoot = _doc != null ? _doc.rootVisualElement : null;
            if (docRoot == null) return;
            docRoot.Clear();
            if (themeStyleSheet != null)
                docRoot.styleSheets.Add(themeStyleSheet);

            _root = new VisualElement { name = "HUDRoot", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("ur-root");
            docRoot.Add(_root);

            // Critical resource edge tint
            _criticalVignette = new VisualElement { pickingMode = PickingMode.Ignore };
            _criticalVignette.style.position = Position.Absolute;
            _criticalVignette.style.left = 0;
            _criticalVignette.style.right = 0;
            _criticalVignette.style.top = 0;
            _criticalVignette.style.bottom = 0;
            _criticalVignette.style.borderTopWidth = 8;
            _criticalVignette.style.borderBottomWidth = 8;
            _criticalVignette.style.borderLeftWidth = 8;
            _criticalVignette.style.borderRightWidth = 8;
            _criticalVignette.style.borderTopColor = Color.clear;
            _criticalVignette.style.borderBottomColor = Color.clear;
            _criticalVignette.style.borderLeftColor = Color.clear;
            _criticalVignette.style.borderRightColor = Color.clear;
            _root.Add(_criticalVignette);

            // Top bar row
            var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
            topRow.style.flexDirection = FlexDirection.Row;
            topRow.style.justifyContent = Justify.SpaceBetween;
            topRow.style.alignItems = Align.FlexStart;
            topRow.style.paddingTop = 14 + NewsTickerUI.StripHeight; // leave room for the news ticker strip
            topRow.style.paddingLeft = 18;
            topRow.style.paddingRight = 18;
            _root.Add(topRow);

            // 1. Top-Left: O2, Energy, Shards
            var resPanel = new VisualElement { pickingMode = PickingMode.Ignore };
            resPanel.AddToClassList("ur-panel");
            resPanel.style.width = 285;
            topRow.Add(resPanel);

            _o2Label = new Label("O2 LIFE SUPPORT  100%");
            _o2Label.style.fontSize = 14;
            _o2Label.style.unityFontStyleAndWeight = FontStyle.Bold;
            resPanel.Add(_o2Label);

            var o2Track = CreateBarTrack(UmbraPalette.CrystalDay, out _o2Ghost, out _o2Fill);
            resPanel.Add(o2Track);

            _energyLabel = new Label("GRID ENERGY  60%");
            _energyLabel.style.fontSize = 14;
            _energyLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            resPanel.Add(_energyLabel);

            var eTrack = CreateBarTrack(UmbraPalette.ShuttleRingEclipse, out _energyGhost, out _energyFill);
            resPanel.Add(eTrack);

            _gridCollapseLabel = new Label("GRID COLLAPSE IN 10.0s!");
            _gridCollapseLabel.style.color = UmbraPalette.HostileEclipse;
            _gridCollapseLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _gridCollapseLabel.style.fontSize = 14;
            _gridCollapseLabel.AddToClassList("ur-hidden");
            resPanel.Add(_gridCollapseLabel);

            var cargoRow = new VisualElement { pickingMode = PickingMode.Ignore };
            cargoRow.style.flexDirection = FlexDirection.Row;
            cargoRow.style.justifyContent = Justify.SpaceBetween;
            cargoRow.style.marginTop = 4;
            resPanel.Add(cargoRow);

            _shardsLabel = new Label("◆ SHARDS 0 / 10");
            _shardsLabel.style.color = UmbraPalette.CrystalEclipse;
            _shardsLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            cargoRow.Add(_shardsLabel);

            _keycardLabel = new Label("[KEYCARD]");
            _keycardLabel.style.color = UmbraPalette.SafeGreen;
            _keycardLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _keycardLabel.AddToClassList("ur-hidden");
            cargoRow.Add(_keycardLabel);

            // 2. Top-Center: Cycle Dial
            var cyclePanel = new VisualElement { pickingMode = PickingMode.Ignore };
            cyclePanel.AddToClassList("ur-panel");
            cyclePanel.style.width = 270;
            cyclePanel.style.alignItems = Align.Center;
            topRow.Add(cyclePanel);

            _phaseLabel = new Label("DAY · CYCLE 1");
            _phaseLabel.style.fontSize = 15;
            _phaseLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _phaseLabel.style.color = UmbraPalette.GlassAccentDay;
            cyclePanel.Add(_phaseLabel);

            _phaseCountdownLabel = new Label("01:30 to Dusk");
            _phaseCountdownLabel.style.fontSize = 13;
            _phaseCountdownLabel.style.color = UmbraPalette.HazeDay;
            cyclePanel.Add(_phaseCountdownLabel);

            // Phase timeline track (Day 50% | Dusk 8.3% | Eclipse 33.3% | Dawn 8.3%)
            var dialTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            dialTrack.style.width = 230;
            dialTrack.style.height = 10;
            dialTrack.style.marginTop = 6;
            dialTrack.style.flexDirection = FlexDirection.Row;
            dialTrack.style.borderTopLeftRadius = 5;
            dialTrack.style.borderTopRightRadius = 5;
            dialTrack.style.borderBottomLeftRadius = 5;
            dialTrack.style.borderBottomRightRadius = 5;
            dialTrack.style.overflow = Overflow.Hidden;
            cyclePanel.Add(dialTrack);

            AddPhaseSegment(dialTrack, 50f, UmbraPalette.CrystalDay);
            AddPhaseSegment(dialTrack, 8.3f, UmbraPalette.ShuttleRingEclipse);
            AddPhaseSegment(dialTrack, 33.4f, UmbraPalette.BloomDay);
            AddPhaseSegment(dialTrack, 8.3f, UmbraPalette.WindowGlowEclipse);

            _cycleMarker = new VisualElement { pickingMode = PickingMode.Ignore };
            _cycleMarker.style.position = Position.Absolute;
            _cycleMarker.style.top = 0;
            _cycleMarker.style.bottom = 0;
            _cycleMarker.style.width = 4;
            _cycleMarker.style.backgroundColor = Color.white;
            dialTrack.Add(_cycleMarker);

            _sectorNameLabel = new Label("SECTOR: HANGAR RING");
            _sectorNameLabel.style.fontSize = 12;
            _sectorNameLabel.style.marginTop = 6;
            _sectorNameLabel.style.color = UmbraPalette.HazeDay;
            cyclePanel.Add(_sectorNameLabel);

            // 3. Top-Right: Colony Bloom & 6 Sector Pips
            var bloomPanel = new VisualElement { pickingMode = PickingMode.Ignore };
            bloomPanel.AddToClassList("ur-panel");
            bloomPanel.style.width = 290;
            topRow.Add(bloomPanel);

            _bloomAvgLabel = new Label("COLONY BLOOM  3% (0/4 LOST)");
            _bloomAvgLabel.style.fontSize = 14;
            _bloomAvgLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _bloomAvgLabel.style.color = UmbraPalette.BloomEclipse;
            bloomPanel.Add(_bloomAvgLabel);

            var bloomTrack = CreateBarTrack(UmbraPalette.BloomEclipse, out _, out _bloomFill);
            bloomPanel.Add(bloomTrack);

            var pipRow = new VisualElement { pickingMode = PickingMode.Ignore };
            pipRow.style.flexDirection = FlexDirection.Row;
            pipRow.style.justifyContent = Justify.SpaceBetween;
            pipRow.style.marginTop = 4;
            bloomPanel.Add(pipRow);

            _sectorPips.Clear();
            for (int i = 1; i <= 6; i++)
            {
                var pip = new Label($"S{i}");
                pip.AddToClassList("ur-sector-pip");
                pip.style.backgroundColor = UmbraPalette.SafeGreen;
                pipRow.Add(pip);
                _sectorPips.Add(pip);
            }

            _graceLabel = new Label("[TAB] Tactical Map · Grace: 90s");
            _graceLabel.style.fontSize = 12;
            _graceLabel.style.marginTop = 5;
            _graceLabel.style.color = UmbraPalette.HazeDay;
            bloomPanel.Add(_graceLabel);

            // Center warnings & objective arrow
            _boundaryWarningLabel = new Label("SIGNAL LOST — RETURN TO CANYON");
            _boundaryWarningLabel.style.position = Position.Absolute;
            _boundaryWarningLabel.style.alignSelf = Align.Center;
            _boundaryWarningLabel.style.top = 132 + NewsTickerUI.StripHeight;
            _boundaryWarningLabel.style.fontSize = 20;
            _boundaryWarningLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _boundaryWarningLabel.style.color = UmbraPalette.HazardEclipse;
            _boundaryWarningLabel.style.backgroundColor = new Color(0.18f, 0.04f, 0.04f, 0.85f);
            _boundaryWarningLabel.style.paddingLeft = 18;
            _boundaryWarningLabel.style.paddingRight = 18;
            _boundaryWarningLabel.style.paddingTop = 6;
            _boundaryWarningLabel.style.paddingBottom = 6;
            _boundaryWarningLabel.AddToClassList("ur-hidden");
            _root.Add(_boundaryWarningLabel);

            _objectiveArrowLabel = new Label("▲ OBJECTIVE");
            _objectiveArrowLabel.style.position = Position.Absolute;
            _objectiveArrowLabel.style.backgroundColor = new Color(0.04f, 0.12f, 0.16f, 0.88f);
            _objectiveArrowLabel.style.color = UmbraPalette.CrystalEclipse;
            _objectiveArrowLabel.style.fontSize = 13;
            _objectiveArrowLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _objectiveArrowLabel.style.paddingLeft = 8;
            _objectiveArrowLabel.style.paddingRight = 8;
            _objectiveArrowLabel.style.paddingTop = 4;
            _objectiveArrowLabel.style.paddingBottom = 4;
            _objectiveArrowLabel.AddToClassList("ur-hidden");
            _root.Add(_objectiveArrowLabel);

            // Center-bottom interaction prompt
            _interactPanel = new VisualElement { pickingMode = PickingMode.Ignore };
            _interactPanel.AddToClassList("ur-panel");
            _interactPanel.style.position = Position.Absolute;
            _interactPanel.style.bottom = 112;
            _interactPanel.style.alignSelf = Align.Center;
            _interactPanel.style.minWidth = 340;
            _interactPanel.AddToClassList("ur-hidden");
            _root.Add(_interactPanel);

            _interactLabel = new Label("[E] Interact");
            _interactLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _interactLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _interactLabel.style.color = UmbraPalette.CrystalEclipse;
            _interactPanel.Add(_interactLabel);

            var interactTrack = CreateBarTrack(UmbraPalette.SafeGreen, out _, out _interactFill);
            interactTrack.style.height = 8;
            _interactFill.style.width = Length.Percent(0f);
            _interactPanel.Add(interactTrack);

            // Bottom row: LANTERN comms (left) + Quest tracker (right)
            var bottomRow = new VisualElement { pickingMode = PickingMode.Ignore };
            bottomRow.style.position = Position.Absolute;
            bottomRow.style.left = 18;
            bottomRow.style.right = 18;
            bottomRow.style.bottom = 16;
            bottomRow.style.flexDirection = FlexDirection.Row;
            bottomRow.style.justifyContent = Justify.SpaceBetween;
            bottomRow.style.alignItems = Align.FlexEnd;
            _root.Add(bottomRow);

            _commsPanel = new VisualElement { pickingMode = PickingMode.Ignore };
            _commsPanel.AddToClassList("ur-panel");
            _commsPanel.style.width = 420;
            _commsPanel.AddToClassList("ur-hidden");
            bottomRow.Add(_commsPanel);

            var commsHdr = new Label("LANTERN // COLONY STEWARD");
            commsHdr.AddToClassList("ur-section-header");
            _commsPanel.Add(commsHdr);

            _commsText = new Label("");
            _commsText.style.whiteSpace = WhiteSpace.Normal;
            _commsText.style.fontSize = 15;
            _commsPanel.Add(_commsText);

            var questPanel = new VisualElement { pickingMode = PickingMode.Ignore };
            questPanel.AddToClassList("ur-panel");
            questPanel.style.width = 360;
            bottomRow.Add(questPanel);

            _questStageLabel = new Label("STAGE 1/3 — RECOVER THE CELLS");
            _questStageLabel.AddToClassList("ur-section-header");
            questPanel.Add(_questStageLabel);

            _questSubLabel = new Label("Power Cells collected: 0/3");
            _questSubLabel.style.whiteSpace = WhiteSpace.Normal;
            _questSubLabel.style.fontSize = 15;
            questPanel.Add(_questSubLabel);

            _switchTimersLabel = new Label("");
            _switchTimersLabel.style.fontSize = 13;
            _switchTimersLabel.style.marginTop = 4;
            _switchTimersLabel.style.color = UmbraPalette.SafeGreen;
            _switchTimersLabel.AddToClassList("ur-hidden");
            questPanel.Add(_switchTimersLabel);
        }

        private static VisualElement CreateBarTrack(Color fillColor, out VisualElement ghost, out VisualElement fill)
        {
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("ur-bar-track");

            ghost = new VisualElement { pickingMode = PickingMode.Ignore };
            ghost.AddToClassList("ur-bar-ghost");
            track.Add(ghost);

            fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("ur-bar-fill");
            fill.style.backgroundColor = fillColor;
            track.Add(fill);

            return track;
        }

        private static void AddPhaseSegment(VisualElement parent, float pct, Color col)
        {
            var seg = new VisualElement { pickingMode = PickingMode.Ignore };
            seg.style.width = Length.Percent(pct);
            seg.style.height = Length.Percent(100);
            seg.style.backgroundColor = col;
            parent.Add(seg);
        }

        private void ShowCommsMessage(string message)
        {
            if (_commsPanel == null || _commsText == null) return;
            _commsText.text = message;
            _commsPanel.RemoveFromClassList("ur-hidden");
            _commsHideTimer = 5.5f;
        }

        private void Update()
        {
            if (_root == null) return;
            bool playing = GameManager.Instance == null || GameManager.Instance.State == GameState.Playing;
            _root.style.display = playing ? DisplayStyle.Flex : DisplayStyle.None;
            if (!playing) return;

            UpdateResources();
            UpdateCycle();
            UpdateColonyBloom();
            UpdateQuestAndArrow();
            UpdateInteractPrompt();
            UpdateCommsTimer();
            UpdateBoundaryWarning();
        }

        private void UpdateResources()
        {
            if (_resources == null) return;

            float o2Pct = Mathf.Clamp01(_resources.Oxygen / Mathf.Max(1f, _resources.MaxOxygen));
            float ePct = Mathf.Clamp01(_resources.Energy / Mathf.Max(1f, _resources.MaxEnergy));

            _o2GhostVal = Mathf.MoveTowards(_o2GhostVal, o2Pct * 100f, Time.deltaTime * 18f);
            _energyGhostVal = Mathf.MoveTowards(_energyGhostVal, ePct * 100f, Time.deltaTime * 18f);

            _o2Label.text = $"O2 LIFE SUPPORT  {Mathf.CeilToInt(_resources.Oxygen)}/{Mathf.RoundToInt(_resources.MaxOxygen)}";
            _o2Fill.style.width = Length.Percent(o2Pct * 100f);
            _o2Ghost.style.width = Length.Percent(Mathf.Max(o2Pct * 100f, _o2GhostVal));
            _o2Fill.style.backgroundColor = _resources.IsLowO2
                ? Color.Lerp(UmbraPalette.CrystalDay, UmbraPalette.HostileEclipse, 0.5f + 0.5f * Mathf.Sin(Time.time * 8f))
                : UmbraPalette.CrystalDay;

            _energyLabel.text = $"GRID ENERGY  {Mathf.CeilToInt(_resources.Energy)}%";
            _energyFill.style.width = Length.Percent(ePct * 100f);
            _energyGhost.style.width = Length.Percent(Mathf.Max(ePct * 100f, _energyGhostVal));
            _energyFill.style.backgroundColor = _resources.IsLowEnergy
                ? Color.Lerp(UmbraPalette.ShuttleRingEclipse, UmbraPalette.HostileEclipse, 0.5f + 0.5f * Mathf.Sin(Time.time * 8f))
                : UmbraPalette.ShuttleRingEclipse;

            if (_resources.IsGridCollapsing)
            {
                _gridCollapseLabel.RemoveFromClassList("ur-hidden");
                _gridCollapseLabel.text = $"GRID COLLAPSE: {_resources.GridCollapseRemaining:0.0}s";
            }
            else
            {
                _gridCollapseLabel.AddToClassList("ur-hidden");
            }

            _shardsLabel.text = $"◆ SHARDS {_resources.Shards} / {_resources.CargoCap}";

            if (ShuttleController.Instance != null && ShuttleController.Instance.HasCyanKeycard)
                _keycardLabel.RemoveFromClassList("ur-hidden");
            else
                _keycardLabel.AddToClassList("ur-hidden");

            bool crit = _resources.IsCriticalO2 || _resources.IsCriticalEnergy;
            Color edgeCol = crit
                ? new Color(1f, 0.22f, 0.25f, 0.25f + 0.25f * Mathf.Abs(Mathf.Sin(Time.time * 6f)))
                : Color.clear;
            _criticalVignette.style.borderTopColor = edgeCol;
            _criticalVignette.style.borderBottomColor = edgeCol;
            _criticalVignette.style.borderLeftColor = edgeCol;
            _criticalVignette.style.borderRightColor = edgeCol;
        }

        private void UpdateCycle()
        {
            if (_cycle == null) return;
            string phaseName = _cycle.CurrentPhase.ToString().ToUpperInvariant();
            _phaseLabel.text = $"{phaseName} · CYCLE {_cycle.CycleCount}";
            _phaseLabel.style.color = _cycle.IsEclipse ? UmbraPalette.ShuttleRingEclipse : UmbraPalette.GlassAccentDay;

            string nextName = _cycle.CurrentPhase switch
            {
                CyclePhase.Day => "Dusk",
                CyclePhase.Dusk => "Eclipse",
                CyclePhase.Eclipse => "Dawn",
                _ => "Day"
            };
            _phaseCountdownLabel.text = $"{GameManager.FormatTime(_cycle.TimeToNextPhase)} to {nextName}";
            _cycleMarker.style.left = Length.Percent(_cycle.NormalizedCycleProgress * 98f);
        }

        private void UpdateColonyBloom()
        {
            if (_anomaly == null) return;

            _bloomAvgLabel.text = $"COLONY BLOOM  {Mathf.RoundToInt(_anomaly.AverageBloomPercent)}%  ({_anomaly.LostSectorCount}/4 LOST)";
            _bloomFill.style.width = Length.Percent(Mathf.Clamp01(_anomaly.AverageBloomPercent / 100f) * 100f);

            var sectors = _anomaly.Sectors;
            for (int i = 0; i < _sectorPips.Count && i < sectors.Count; i++)
            {
                Sector s = sectors[i];
                if (s == null) continue;
                Label pip = _sectorPips[i];
                pip.text = s.IsLost ? "X" : $"{Mathf.RoundToInt(s.BloomPercent)}";
                Color c = s.GetStatusColor();
                if (!s.IsLost && s.BloomPercent >= 50f)
                {
                    float flash = 0.5f + 0.5f * Mathf.Sin(Time.time * 9f);
                    c = Color.Lerp(c, Color.white, flash * 0.4f);
                }
                pip.style.backgroundColor = c;
            }

            _graceLabel.text = _anomaly.IsGracePeriodActive
                ? $"[TAB] Map · Bloom Grace: {Mathf.CeilToInt(_anomaly.GraceRemaining)}s"
                : "[TAB] Tactical Map · [ESC] Pause";

            if (_anomaly.CurrentPlayerSector != null)
                _sectorNameLabel.text = $"SECTOR {_anomaly.CurrentPlayerSector.sectorIndex}: {_anomaly.CurrentPlayerSector.sectorName.ToUpperInvariant()}";
        }

        private void UpdateQuestAndArrow()
        {
            if (_quest == null) return;
            _questStageLabel.text = _quest.GetStageHeader();
            _questSubLabel.text = _quest.GetObjectiveSubtext();

            if (_quest.CurrentStage == QuestStage.Stage3_FireGate &&
                (_quest.WestSwitch != null || _quest.EastSwitch != null))
            {
                string w = _quest.WestSwitch != null && _quest.WestSwitch.IsActive
                    ? $"WEST {_quest.WestSwitch.RemainingSeconds:0}s" : "WEST OFF";
                string e = _quest.EastSwitch != null && _quest.EastSwitch.IsActive
                    ? $"EAST {_quest.EastSwitch.RemainingSeconds:0}s" : "EAST OFF";
                _switchTimersLabel.text = $"{w}  |  {e}";
                _switchTimersLabel.RemoveFromClassList("ur-hidden");
            }
            else
            {
                _switchTimersLabel.AddToClassList("ur-hidden");
            }

            Camera cam = Camera.main;
            ShuttleController shuttle = ShuttleController.Instance;
            if (cam != null && shuttle != null && _quest.TryGetPrimaryObjectivePosition(shuttle.transform.position, out Vector3 targetPos, out string label))
            {
                Vector3 vp = cam.WorldToViewportPoint(targetPos);
                bool offScreen = vp.z < 0f || vp.x < 0.04f || vp.x > 0.96f || vp.y < 0.06f || vp.y > 0.94f;
                if (offScreen)
                {
                    Vector2 dir = new Vector2(vp.x - 0.5f, vp.y - 0.5f);
                    if (vp.z < 0f) dir = -dir;
                    if (dir.sqrMagnitude < 0.0001f) dir = Vector2.up;
                    dir.Normalize();

                    float px = Mathf.Clamp(0.5f + dir.x * 0.42f, 0.08f, 0.84f) * 100f;
                    float py = Mathf.Clamp(0.5f - dir.y * 0.38f, 0.14f, 0.80f) * 100f;

                    string arrow = Mathf.Abs(dir.x) > Mathf.Abs(dir.y)
                        ? (dir.x > 0f ? "▶" : "◀")
                        : (dir.y > 0f ? "▲" : "▼");

                    float dist = Vector3.Distance(shuttle.transform.position, targetPos);
                    _objectiveArrowLabel.text = $"{arrow} {label} ({dist:0}m)";
                    _objectiveArrowLabel.style.left = Length.Percent(px);
                    _objectiveArrowLabel.style.top = Length.Percent(py);
                    _objectiveArrowLabel.RemoveFromClassList("ur-hidden");
                }
                else
                {
                    _objectiveArrowLabel.AddToClassList("ur-hidden");
                }
            }
            else
            {
                _objectiveArrowLabel.AddToClassList("ur-hidden");
            }
        }

        private void UpdateInteractPrompt()
        {
            Interactable active = Interactable.ActivePromptTarget;
            if (active == null || !active.isActiveAndEnabled)
            {
                _interactPanel.AddToClassList("ur-hidden");
                return;
            }

            _interactPanel.RemoveFromClassList("ur-hidden");
            _interactLabel.text = active.GetPromptText();
            _interactFill.style.width = Length.Percent(active.HoldProgress * 100f);
        }

        private void UpdateCommsTimer()
        {
            if (_commsHideTimer <= 0f) return;
            _commsHideTimer -= Time.deltaTime;
            if (_commsHideTimer <= 0f)
                _commsPanel.AddToClassList("ur-hidden");
        }

        private void UpdateBoundaryWarning()
        {
            if (_boundary != null && _boundary.IsNearBoundary)
                _boundaryWarningLabel.RemoveFromClassList("ur-hidden");
            else
                _boundaryWarningLabel.AddToClassList("ur-hidden");
        }
    }
}
