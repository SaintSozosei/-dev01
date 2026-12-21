using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Connected branching node-graph Evolution Matrix (Plague Inc. style):
    ///  • Auto-pauses simulation via OutbreakManager.SetPause("evolution", open) and restores prior 1x/2x/3x speed on close.
    ///  • Top strip: BP balance, 3 mini-meters (Infectivity, Alert, Cure Defense), and 7 Hex adaptation icons (H0..H6).
    ///  • Left graph canvas: Central Origin -> 3 branching wings (Transmission / Adaptation / Disruption) with genuine forks
    ///    and cross-branch links merging into 2 Dominion Apex nodes, drawn with crisp Painter2D glowing edges.
    ///  • Right Node Inspector Drawer: title, biome tags, mechanical effects, Alert delta, EVOLVE & DEVOLVE (+refund) buttons.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class EvolutionTreeUI : MonoBehaviour
    {
        public static EvolutionTreeUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._open;

        private const string PauseKey = "evolution";
        private const float NodeSize = 54f;

        [SerializeField] private StyleSheet theme;

        private static readonly Color ColTrans = new Color(0.70f, 0.44f, 1.00f);
        private static readonly Color ColAdapt = new Color(1.00f, 0.72f, 0.26f);
        private static readonly Color ColDisrupt = new Color(0.26f, 0.88f, 1.00f);
        private static readonly Color ColDominion = new Color(1.00f, 0.36f, 0.76f);
        private static readonly Vector2 OriginPos = new Vector2(0.075f, 0.50f);

        private UIDocument _doc;
        private VisualElement _backdrop;
        private VisualElement _graphCanvas;
        private Label _bpLabel;
        private VisualElement _infFill, _alertFill, _defFill;
        private Label _infVal, _alertVal, _defVal;
        private readonly List<(VisualElement chip, Label label)> _hexChips = new List<(VisualElement, Label)>();

        private class NodeWidget
        {
            public EvolutionTrait Trait;
            public VisualElement Container;
            public Button Circle;
            public Label Caption;
        }

        private readonly List<NodeWidget> _nodes = new List<NodeWidget>();
        private readonly Dictionary<string, Vector2> _posById = new Dictionary<string, Vector2>();

        // Right-hand Inspector Drawer widgets
        private Label _insBranch, _insTitle, _insBiome, _insEffect, _insAlert, _insReq, _insStatus;
        private Button _btnEvolve, _btnDevolve;

        private EvolutionTrait _selected;
        private string _highlightedId;
        private float _highlightPulse;
        private bool _open;

        public void SetTheme(StyleSheet styleSheet) => theme = styleSheet;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
            {
                if (_open) OutbreakManager.Instance?.SetPause(PauseKey, false);
                Instance = null;
            }
        }

        private void Start()
        {
            _doc = GetComponent<UIDocument>();
            Build();
        }

        public void Toggle() => SetOpen(!_open);

        public void OpenAndFocus(string traitId)
        {
            var evo = EvolutionTreeManager.Instance;
            EvolutionTrait target = evo != null ? evo.FindById(traitId) : null;
            if (target != null)
            {
                _selected = target;
                _highlightedId = target.Id;
                _highlightPulse = 4.0f;
            }
            SetOpen(true);
        }

        public void SetOpen(bool open)
        {
            var om = OutbreakManager.Instance;
            if (open && (om == null || om.PatientZero == null || om.HasEnded || TutorialController.IsOpen)) return;
            if (_open == open)
            {
                if (open) Refresh();
                return;
            }
            _open = open;
            if (_backdrop != null) _backdrop.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            om?.SetPause(PauseKey, open);
            PlagueUtil.Sfx(a => a.PlayUiClick());
            if (open)
            {
                if (_selected == null && EvolutionTreeManager.Instance != null && EvolutionTreeManager.Instance.Traits.Count > 0)
                    _selected = EvolutionTreeManager.Instance.Traits[0];
                Refresh();
            }
        }

        // =============================================================================================
        // Build
        // =============================================================================================

        private void Build()
        {
            var root = PlagueUIKit.Root(_doc, theme);
            if (root == null) return;

            _backdrop = PlagueUIKit.Box(root, picking: true);
            _backdrop.AddToClassList("ur-modal-backdrop");
            _backdrop.RegisterCallback<PointerDownEvent>(e => { if (e.target == _backdrop) SetOpen(false); });
            PlagueUIBlocker.Register(_backdrop);

            var modal = PlagueUIKit.Box(_backdrop, picking: true);
            UmbraUITheme.ApplyGlassPanel(modal, UmbraUITheme.Cyan, strong: true);
            modal.style.width = Length.Percent(94);
            modal.style.maxWidth = 1480;
            modal.style.height = Length.Percent(86);
            modal.style.maxHeight = 820;
            modal.style.paddingTop = 12; modal.style.paddingBottom = 12;
            modal.style.paddingLeft = 16; modal.style.paddingRight = 16;

            BuildTopStrip(modal);

            var body = PlagueUIKit.Box(modal, row: true);
            body.style.flexGrow = 1;
            body.style.flexShrink = 1;
            body.style.marginTop = 10;
            body.style.minHeight = 0;

            BuildGraphCanvas(body);
            BuildInspector(body);

            _backdrop.style.display = DisplayStyle.None;
        }

        private void BuildTopStrip(VisualElement modal)
        {
            var strip = PlagueUIKit.Box(modal, row: true);
            strip.style.alignItems = Align.Center;
            strip.style.justifyContent = Justify.SpaceBetween;
            strip.style.flexShrink = 0;
            strip.style.paddingBottom = 10;
            strip.style.borderBottomWidth = 1;
            strip.style.borderBottomColor = new Color(1f, 1f, 1f, 0.12f);

            // Title + BP badge
            var left = PlagueUIKit.Box(strip, row: true);
            left.style.alignItems = Align.Center;
            left.style.flexShrink = 0;
            var title = PlagueUIKit.Text(left, "EVOLUTION MATRIX", 18, FontRole.Display, UmbraPalette.BloomEclipse);
            title.style.marginRight = 12;
            var bpBox = PlagueUIKit.Box(left);
            bpBox.style.backgroundColor = new Color(1f, 0.65f, 0.25f, 0.16f);
            PlagueUIKit.Border(bpBox, new Color(1f, 0.68f, 0.28f, 0.7f), 1f, 8f);
            PlagueUIKit.Pad(bpBox, 4, 12);
            _bpLabel = PlagueUIKit.Text(bpBox, "0 BP", 16, FontRole.Numeric, UmbraPalette.ShuttleRingEclipse);

            // 3 compact mini-meters: Infectivity, Alert, Cure Defense
            var meters = PlagueUIKit.Box(strip, row: true);
            meters.style.alignItems = Align.Center;
            meters.style.flexGrow = 1;
            meters.style.justifyContent = Justify.Center;
            meters.style.marginLeft = 12; meters.style.marginRight = 12;
            MiniMeter(meters, "INFECTIVITY", ColTrans, out _infFill, out _infVal);
            MiniMeter(meters, "ALERT", UmbraPalette.AlertYellow, out _alertFill, out _alertVal);
            MiniMeter(meters, "CURE DEFENSE", ColDisrupt, out _defFill, out _defVal);

            // 7 Hex Adaptation Chips (H0..H6)
            var hexRow = PlagueUIKit.Box(strip, row: true);
            hexRow.style.alignItems = Align.Center;
            hexRow.style.flexShrink = 0;
            _hexChips.Clear();
            for (int i = 0; i < 7; i++)
            {
                var chip = PlagueUIKit.Box(hexRow);
                chip.style.width = 34; chip.style.height = 30;
                chip.style.marginRight = 4;
                chip.style.alignItems = Align.Center; chip.style.justifyContent = Justify.Center;
                chip.style.backgroundColor = new Color(0.06f, 0.10f, 0.14f, 0.9f);
                PlagueUIKit.Border(chip, new Color(1f, 1f, 1f, 0.22f), 1f, 6f);
                var lbl = PlagueUIKit.Text(chip, $"H{i}", 11, true, UmbraPalette.HazeDay);
                _hexChips.Add((chip, lbl));
            }

            var closeBtn = PlagueUIKit.Btn(strip, "Resume [Tab]", () => SetOpen(false), false, 126f, 36f, 13);
            closeBtn.style.marginLeft = 8;
        }

        private static void MiniMeter(VisualElement parent, string name, Color col, out VisualElement fill, out Label val)
        {
            var box = PlagueUIKit.Box(parent);
            box.style.width = 132;
            box.style.marginLeft = 8; box.style.marginRight = 8;
            box.style.flexShrink = 1;
            var r = PlagueUIKit.Box(box, row: true);
            r.style.justifyContent = Justify.SpaceBetween;
            PlagueUIKit.Text(r, name, 10, FontRole.Numeric, UmbraPalette.HazeDay);
            val = PlagueUIKit.Text(r, "0%", 10, FontRole.Numeric, col);
            fill = PlagueUIKit.Bar(box, col, 6f).fill;
        }

        private void BuildGraphCanvas(VisualElement body)
        {
            var frame = PlagueUIKit.Box(body);
            frame.style.flexGrow = 1;
            frame.style.flexShrink = 1;
            frame.style.minWidth = 0;
            frame.style.marginRight = 14;
            frame.style.backgroundColor = new Color(0.022f, 0.045f, 0.072f, 0.92f);
            PlagueUIKit.Border(frame, new Color(0.45f, 0.55f, 0.75f, 0.28f), 1f, 10f);
            frame.style.overflow = Overflow.Hidden;

            // Wing legend badges along the top-left of the canvas
            var legend = PlagueUIKit.Box(frame, row: true);
            legend.style.position = Position.Absolute;
            legend.style.left = 12; legend.style.top = 8;
            AddLegendTag(legend, "TRANSMISSION", ColTrans);
            AddLegendTag(legend, "ADAPTATION", ColAdapt);
            AddLegendTag(legend, "DISRUPTION", ColDisrupt);
            AddLegendTag(legend, "DOMINION APEX", ColDominion);

            var pauseTag = PlagueUIKit.Text(frame, "SIMULATION PAUSED · CLICK NODE TO INSPECT", 10, true, new Color(0.55f, 0.75f, 0.82f, 0.8f));
            pauseTag.style.position = Position.Absolute;
            pauseTag.style.right = 12; pauseTag.style.top = 10;

            _graphCanvas = new VisualElement { pickingMode = PickingMode.Ignore };
            _graphCanvas.style.position = Position.Absolute;
            _graphCanvas.style.left = 0; _graphCanvas.style.right = 0;
            _graphCanvas.style.top = 28; _graphCanvas.style.bottom = 6;
            _graphCanvas.generateVisualContent += DrawEdges;
            _graphCanvas.RegisterCallback<GeometryChangedEvent>(_ => LayoutNodes());
            frame.Add(_graphCanvas);

            // Central Root Hub visual node ("ORIGIN")
            _posById.Clear();
            _posById["origin"] = OriginPos;
            var rootNode = PlagueUIKit.Box(_graphCanvas);
            rootNode.name = "OriginNode";
            rootNode.style.position = Position.Absolute;
            rootNode.style.width = 62; rootNode.style.height = 62;
            rootNode.style.alignItems = Align.Center; rootNode.style.justifyContent = Justify.Center;
            rootNode.style.backgroundColor = new Color(0.28f, 0.14f, 0.45f, 0.95f);
            PlagueUIKit.Border(rootNode, UmbraPalette.BloomEclipse, 2.5f, 31f);
            PlagueUIKit.Text(rootNode, "CORE", 11, true, Color.white);
            PlagueUIKit.Text(rootNode, "SPORE", 9, true, UmbraPalette.BloomEclipse);

            _nodes.Clear();
            var evo = EvolutionTreeManager.Instance;
            if (evo == null) return;

            foreach (EvolutionTrait t in evo.Traits)
            {
                _posById[t.Id] = t.GraphPos;
                var holder = PlagueUIKit.Box(_graphCanvas);
                holder.style.position = Position.Absolute;
                holder.style.width = 124;
                holder.style.alignItems = Align.Center;

                EvolutionTrait captured = t;
                var circle = new Button(() =>
                {
                    PlagueUtil.Sfx(a => a.PlayUiClick());
                    _selected = captured;
                    _highlightedId = null;
                    Refresh();
                })
                { text = t.ShortCode };
                circle.RegisterCallback<PointerEnterEvent>(_ => PlagueUtil.Sfx(a => a.PlayUiHover()));
                PlagueUIKit.ApplyFont(circle, true);
                circle.style.width = NodeSize; circle.style.height = NodeSize;
                circle.style.fontSize = 14;
                circle.style.unityTextAlign = TextAnchor.MiddleCenter;
                circle.style.paddingLeft = 0; circle.style.paddingRight = 0;
                circle.style.paddingTop = 0; circle.style.paddingBottom = 0;
                circle.style.marginLeft = 0; circle.style.marginRight = 0;
                circle.style.marginTop = 0; circle.style.marginBottom = 3;
                PlagueUIKit.Border(circle, Color.gray, 2f, NodeSize * 0.5f);
                holder.Add(circle);

                var cap = PlagueUIKit.Text(holder, t.Name, 11, true, UmbraPalette.HullWhiteDay);
                cap.style.unityTextAlign = TextAnchor.MiddleCenter;
                cap.style.maxWidth = 122;

                _nodes.Add(new NodeWidget { Trait = t, Container = holder, Circle = circle, Caption = cap });
            }
        }

        private static void AddLegendTag(VisualElement row, string text, Color col)
        {
            var tag = PlagueUIKit.Text(row, "● " + text, 10, true, col);
            tag.style.marginRight = 14;
        }

        private void BuildInspector(VisualElement body)
        {
            var drawer = PlagueUIKit.Box(body, picking: true);
            UmbraUITheme.ApplyGlassPanel(drawer, UmbraUITheme.Violet, strong: true);
            drawer.style.width = 344;
            drawer.style.minWidth = 320;
            drawer.style.flexShrink = 0;
            PlagueUIKit.Pad(drawer, 14, 16);

            _insBranch = PlagueUIKit.Text(drawer, "TRANSMISSION · TIER 1", 11, FontRole.Numeric, ColTrans);
            _insTitle = PlagueUIKit.Text(drawer, "Select a Node", 19, FontRole.Display, UmbraPalette.HullWhiteDay);
            _insTitle.style.marginTop = 4;

            _insBiome = PlagueUIKit.Text(drawer, "", 11, FontRole.Numeric, UmbraPalette.AlertYellow);
            _insBiome.style.marginTop = 6;
            _insBiome.style.paddingLeft = 8; _insBiome.style.paddingRight = 8;
            _insBiome.style.paddingTop = 3; _insBiome.style.paddingBottom = 3;
            _insBiome.style.backgroundColor = new Color(1f, 0.72f, 0.22f, 0.14f);
            PlagueUIKit.Border(_insBiome, new Color(1f, 0.72f, 0.22f, 0.55f), 1f, 6f);
            _insBiome.style.alignSelf = Align.FlexStart;

            _insEffect = PlagueUIKit.Para(drawer, "", 14, UmbraPalette.HullWhiteDay);
            _insEffect.style.marginTop = 12;

            _insAlert = PlagueUIKit.Text(drawer, "", 13, true, UmbraPalette.AlertYellow);
            _insAlert.style.marginTop = 12;

            _insReq = PlagueUIKit.Para(drawer, "", 12, UmbraPalette.HazeDay);
            _insReq.style.marginTop = 10;

            var spacer = PlagueUIKit.Box(drawer);
            spacer.style.flexGrow = 1;

            _insStatus = PlagueUIKit.Text(drawer, "", 12, true, UmbraPalette.ShuttleRingEclipse);
            _insStatus.style.marginBottom = 8;

            _btnEvolve = PlagueUIKit.Btn(drawer, "EVOLVE", () =>
            {
                if (_selected == null) return;
                var evo = EvolutionTreeManager.Instance;
                if (evo != null && !evo.TryBuy(_selected))
                {
                    PlagueHUDController.Toast(_selected.Owned ? "Already evolved"
                        : !evo.PrerequisiteMet(_selected) ? "Unlock prerequisite node first"
                        : "Not enough Bio-Points");
                }
                Refresh();
            }, true, 0f, 44f, 15);
            _btnEvolve.style.marginBottom = 8;

            _btnDevolve = PlagueUIKit.Btn(drawer, "DEVOLVE", () =>
            {
                if (_selected == null) return;
                var evo = EvolutionTreeManager.Instance;
                if (evo != null && !evo.TryDevolve(_selected))
                    PlagueHUDController.Toast("Cannot devolve — a higher evolved trait depends on this node");
                Refresh();
            }, false, 0f, 38f, 13);
        }

        // =============================================================================================
        // Layout & Vector Edge Rendering (Painter2D)
        // =============================================================================================

        private void LayoutNodes()
        {
            if (_graphCanvas == null) return;
            float w = _graphCanvas.layout.width;
            float h = _graphCanvas.layout.height;
            if (float.IsNaN(w) || w <= 10f || float.IsNaN(h) || h <= 10f) return;

            var originEl = _graphCanvas.Q("OriginNode");
            if (originEl != null)
            {
                originEl.style.left = OriginPos.x * w - 31f;
                originEl.style.top = OriginPos.y * h - 31f;
            }

            foreach (NodeWidget nw in _nodes)
            {
                float cx = nw.Trait.GraphPos.x * w;
                float cy = nw.Trait.GraphPos.y * h;
                nw.Container.style.left = cx - 62f;
                nw.Container.style.top = cy - NodeSize * 0.5f;
            }
            _graphCanvas.MarkDirtyRepaint();
        }

        private void DrawEdges(MeshGenerationContext ctx)
        {
            if (_graphCanvas == null) return;
            var evo = EvolutionTreeManager.Instance;
            if (evo == null) return;
            float w = _graphCanvas.layout.width;
            float h = _graphCanvas.layout.height;
            if (float.IsNaN(w) || w <= 10f) return;

            var painter = ctx.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            // Subtle faint tactical grid lines behind the branching node web
            painter.strokeColor = new Color(UmbraUITheme.Cyan.r, UmbraUITheme.Cyan.g, UmbraUITheme.Cyan.b, 0.055f);
            painter.lineWidth = 1f;
            const float step = 48f;
            for (float gx = step; gx < w; gx += step)
            {
                painter.BeginPath(); painter.MoveTo(new Vector2(gx, 0f)); painter.LineTo(new Vector2(gx, h)); painter.Stroke();
            }
            for (float gy = step; gy < h; gy += step)
            {
                painter.BeginPath(); painter.MoveTo(new Vector2(0f, gy)); painter.LineTo(new Vector2(w, gy)); painter.Stroke();
            }

            foreach (EvolutionTrait t in evo.Traits)
            {
                if (t.VisualParents == null) continue;
                Vector2 to = new Vector2(t.GraphPos.x * w, t.GraphPos.y * h);
                Color branchCol = BranchColor(t.Branch);

                for (int i = 0; i < t.VisualParents.Length; i++)
                {
                    string pid = t.VisualParents[i];
                    if (!_posById.TryGetValue(pid, out Vector2 normFrom)) continue;
                    Vector2 from = new Vector2(normFrom.x * w, normFrom.y * h);

                    bool parentOwned = pid == "origin" || evo.Has(pid);
                    bool bothOwned = parentOwned && t.Owned;
                    bool available = parentOwned && !t.Owned && evo.PrerequisiteMet(t);

                    Color edgeCol = bothOwned ? branchCol
                                  : available ? new Color(branchCol.r, branchCol.g, branchCol.b, 0.72f)
                                  : new Color(0.28f, 0.36f, 0.44f, 0.42f);
                    float lineW = bothOwned ? 3.8f : available ? 2.4f : 1.6f;

                    // Soft glow underlay on evolved lines
                    if (bothOwned)
                    {
                        painter.strokeColor = new Color(branchCol.r, branchCol.g, branchCol.b, 0.28f);
                        painter.lineWidth = 8.5f;
                        DrawCurve(painter, from, to);
                    }

                    painter.strokeColor = edgeCol;
                    painter.lineWidth = lineW;
                    DrawCurve(painter, from, to);
                }
            }
        }

        private static void DrawCurve(Painter2D painter, Vector2 a, Vector2 b)
        {
            float midX = (a.x + b.x) * 0.5f;
            painter.BeginPath();
            painter.MoveTo(a);
            painter.BezierCurveTo(new Vector2(midX, a.y), new Vector2(midX, b.y), b);
            painter.Stroke();
        }

        private static Color BranchColor(EvolutionBranch b)
        {
            switch (b)
            {
                case EvolutionBranch.Transmission: return ColTrans;
                case EvolutionBranch.Adaptation: return ColAdapt;
                case EvolutionBranch.Disruption: return ColDisrupt;
                default: return ColDominion;
            }
        }

        // =============================================================================================
        // Refresh
        // =============================================================================================

        private void Update()
        {
            if (!_open) return;
            if (_highlightPulse > 0f) _highlightPulse = Mathf.Max(0f, _highlightPulse - Time.unscaledDeltaTime);
            Refresh();
        }

        private void Refresh()
        {
            var om = OutbreakManager.Instance;
            var evo = EvolutionTreeManager.Instance;
            if (om == null || evo == null || _bpLabel == null) return;

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            _bpLabel.text = $"{om.BioPoints.ToString(inv)} BP";

            // Top mini-meters
            float inf = evo.InfectivityRating;
            float alert = om.Alert;
            float def = evo.CureDefenseRating;
            _infFill.style.width = Length.Percent(inf);
            _infVal.text = PlagueCulture.Pct(inf);
            _alertFill.style.width = Length.Percent(alert);
            Color alertCol = alert >= 65f ? UmbraPalette.HostileEclipse : alert >= 35f ? UmbraPalette.AlertYellow : ColDisrupt;
            _alertFill.style.backgroundColor = alertCol;
            _alertVal.style.color = alertCol;
            _alertVal.text = PlagueCulture.Pct(alert);
            _defFill.style.width = Length.Percent(def);
            _defVal.text = PlagueCulture.Pct(def);

            // 7 Hex adaptation icons
            var sectors = om.Sectors;
            for (int i = 0; i < _hexChips.Count && i < sectors.Count; i++)
            {
                SectorNode s = sectors[i];
                if (s == null) continue;
                bool adapted = s.IsAdapted(evo);
                var (chip, lbl) = _hexChips[i];
                Color c = adapted ? new Color(0.32f, 0.90f, 0.68f) : new Color(1f, 0.72f, 0.24f);
                chip.style.backgroundColor = adapted ? new Color(0.10f, 0.30f, 0.24f, 0.85f) : new Color(0.14f, 0.10f, 0.05f, 0.85f);
                PlagueUIKit.Border(chip, new Color(c.r, c.g, c.b, adapted ? 0.8f : 0.45f), 1.2f, 6f);
                lbl.text = adapted ? $"H{s.sectorIndex}" : $"H{s.sectorIndex}!";
                lbl.style.color = c;
                chip.tooltip = $"H{s.sectorIndex} {s.sectorName} ({s.BiomeTag}): {(adapted ? "Adapted" : "Resisted")}";
            }

            // Graph Nodes
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
            foreach (NodeWidget nw in _nodes)
            {
                EvolutionTrait t = nw.Trait;
                Color bc = BranchColor(t.Branch);
                bool prereq = evo.PrerequisiteMet(t);
                bool canBuy = evo.CanBuy(t);
                bool selected = _selected == t;
                bool deepHighlight = !string.IsNullOrEmpty(_highlightedId) && _highlightedId == t.Id && _highlightPulse > 0f;

                if (t.Owned)
                {
                    nw.Circle.style.backgroundColor = new Color(bc.r, bc.g, bc.b, 0.92f);
                    nw.Circle.style.color = new Color(0.03f, 0.05f, 0.08f);
                    PlagueUIKit.Border(nw.Circle, selected ? Color.white : Color.Lerp(bc, Color.white, 0.35f), selected ? 3.2f : 2.2f, NodeSize * 0.5f);
                    nw.Caption.style.color = Color.white;
                }
                else if (prereq)
                {
                    nw.Circle.style.backgroundColor = canBuy ? new Color(bc.r * 0.28f, bc.g * 0.28f, bc.b * 0.28f, 0.95f) : new Color(0.08f, 0.12f, 0.16f, 0.95f);
                    nw.Circle.style.color = canBuy ? Color.white : UmbraPalette.HazeDay;
                    Color border = deepHighlight ? Color.Lerp(UmbraPalette.AlertYellow, Color.white, pulse)
                                 : selected ? Color.white
                                 : canBuy ? Color.Lerp(bc, Color.white, 0.2f * pulse) : new Color(bc.r, bc.g, bc.b, 0.5f);
                    PlagueUIKit.Border(nw.Circle, border, (selected || deepHighlight) ? 3.2f : 2f, NodeSize * 0.5f);
                    nw.Caption.style.color = canBuy ? UmbraPalette.HullWhiteDay : UmbraPalette.HazeDay;
                }
                else
                {
                    nw.Circle.style.backgroundColor = new Color(0.05f, 0.07f, 0.10f, 0.88f);
                    nw.Circle.style.color = new Color(0.45f, 0.52f, 0.58f);
                    Color border = deepHighlight ? Color.Lerp(UmbraPalette.AlertYellow, Color.white, pulse)
                                 : selected ? new Color(0.85f, 0.88f, 0.92f) : new Color(0.28f, 0.34f, 0.40f, 0.65f);
                    PlagueUIKit.Border(nw.Circle, border, (selected || deepHighlight) ? 3f : 1.5f, NodeSize * 0.5f);
                    nw.Caption.style.color = new Color(0.55f, 0.62f, 0.68f);
                }
            }

            _graphCanvas?.MarkDirtyRepaint();
            RefreshInspector(om, evo);
        }

        private void RefreshInspector(OutbreakManager om, EvolutionTreeManager evo)
        {
            if (_selected == null) return;
            EvolutionTrait t = _selected;
            Color bc = BranchColor(t.Branch);
            var inv = System.Globalization.CultureInfo.InvariantCulture;

            _insBranch.text = $"{t.Branch.ToString().ToUpperInvariant()} · TIER {t.Tier}";
            _insBranch.style.color = bc;
            _insTitle.text = t.Name;

            bool hasBiome = !string.IsNullOrEmpty(t.BiomeBadge);
            _insBiome.style.display = hasBiome ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasBiome) _insBiome.text = t.BiomeBadge;

            _insEffect.text = t.Effect;

            string sign = t.AlertDelta >= 0 ? "+" : "";
            _insAlert.text = $"ALERT IMPACT: {sign}{t.AlertDelta.ToString(inv)}%  {(t.AlertDelta < 0 ? "(Stealth)" : "(Higher Visibility & BP Bonus)")}";
            _insAlert.style.color = t.AlertDelta < 0 ? ColDisrupt : UmbraPalette.AlertYellow;

            _insReq.text = t.ReqText;

            bool canBuy = evo.CanBuy(t);
            bool canDevolve = evo.CanDevolve(t);

            if (t.Owned)
            {
                _insStatus.text = "STATUS: EVOLVED";
                _insStatus.style.color = new Color(0.32f, 0.92f, 0.68f);
                _btnEvolve.style.display = DisplayStyle.None;
                _btnDevolve.style.display = DisplayStyle.Flex;
                _btnDevolve.SetEnabled(canDevolve);
                _btnDevolve.text = canDevolve
                    ? $"DEVOLVE  (+{evo.RefundAmount(t).ToString(inv)} BP)"
                    : "LOCKED BY DEPENDENT TRAIT";
            }
            else
            {
                _btnEvolve.style.display = DisplayStyle.Flex;
                _btnDevolve.style.display = DisplayStyle.None;
                _btnEvolve.text = $"EVOLVE  ({t.Cost.ToString(inv)} BP)";
                _btnEvolve.SetEnabled(canBuy);

                if (!evo.PrerequisiteMet(t))
                {
                    _insStatus.text = "STATUS: LOCKED — unlock prerequisite first";
                    _insStatus.style.color = UmbraPalette.HazeDay;
                }
                else if (om.BioPoints < t.Cost)
                {
                    _insStatus.text = $"STATUS: NEED {(t.Cost - om.BioPoints).ToString(inv)} MORE BP";
                    _insStatus.style.color = UmbraPalette.AlertYellow;
                }
                else
                {
                    _insStatus.text = "STATUS: READY TO EVOLVE";
                    _insStatus.style.color = ColDisrupt;
                }
            }
        }
    }
}
