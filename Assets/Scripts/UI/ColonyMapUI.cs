using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Colony;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.UI
{
    /// <summary>
    /// Tab-toggled Colony Outbreak Map overlay (GDD §3.9 & §5.5).
    /// Displays all 6 colony sectors, live Bloom %, seeding alerts, frozen status, and lost status.
    /// Does NOT pause gameplay underneath.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class ColonyMapUI : MonoBehaviour
    {
        [SerializeField] private StyleSheet themeStyleSheet;

        private UIDocument _doc;
        private VisualElement _overlay;
        private Label _cycleSummary;
        private readonly List<SectorCard> _cards = new List<SectorCard>();
        private AnomalyManager _anomaly;
        private CycleManager _cycle;

        private class SectorCard
        {
            public VisualElement Container;
            public Label Title;
            public Label Status;
            public VisualElement Fill;
            public Label Neighbors;
        }

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            BuildLayout();
            if (GameManager.Instance != null)
                GameManager.Instance.OnColonyMapToggled += SetVisible;
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.OnColonyMapToggled -= SetVisible;
        }

        private void Start()
        {
            _anomaly = AnomalyManager.Instance != null ? AnomalyManager.Instance : FindAnyObjectByType<AnomalyManager>();
            _cycle = FindAnyObjectByType<CycleManager>();
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnColonyMapToggled -= SetVisible;
                GameManager.Instance.OnColonyMapToggled += SetVisible;
            }
            SetVisible(false);
        }

        public void SetStyleSheet(StyleSheet ss) => themeStyleSheet = ss;

        private void BuildLayout()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;
            root.Clear();
            if (themeStyleSheet != null) root.styleSheets.Add(themeStyleSheet);

            _overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _overlay.AddToClassList("ur-modal-backdrop");
            // Tactical view: light tint and the card docked right, so the zoomed-out 3D board stays visible.
            _overlay.style.backgroundColor = new Color(0.02f, 0.06f, 0.09f, 0.12f);
            _overlay.style.alignItems = Align.FlexEnd;
            _overlay.style.paddingRight = 24;
            root.Add(_overlay);

            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("ur-modal-card");
            card.style.width = 540;
            _overlay.Add(card);

            var title = new Label("TACTICAL VIEW — COLONY OUTBREAK (LIVE)");
            title.AddToClassList("ur-section-header");
            title.style.fontSize = 20;
            card.Add(title);

            _cycleSummary = new Label("Game remains live while map is open · Press [TAB] or [ESC] to close");
            _cycleSummary.AddToClassList("ur-muted");
            _cycleSummary.style.whiteSpace = WhiteSpace.Normal;
            _cycleSummary.style.marginBottom = 14;
            card.Add(_cycleSummary);

            var grid = new VisualElement { pickingMode = PickingMode.Ignore };
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.SpaceBetween;
            card.Add(grid);

            _cards.Clear();
            for (int i = 0; i < 6; i++)
            {
                var secCard = new VisualElement { pickingMode = PickingMode.Ignore };
                secCard.AddToClassList("ur-panel");
                secCard.style.width = 236;
                secCard.style.marginBottom = 12;

                var t = new Label($"S{i + 1}");
                t.style.unityFontStyleAndWeight = FontStyle.Bold;
                t.style.fontSize = 15;
                secCard.Add(t);

                var st = new Label("0% CLEAN");
                st.style.fontSize = 13;
                st.style.marginTop = 2;
                secCard.Add(st);

                var track = new VisualElement { pickingMode = PickingMode.Ignore };
                track.AddToClassList("ur-bar-track");
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.AddToClassList("ur-bar-fill");
                fill.style.backgroundColor = UmbraPalette.BloomEclipse;
                track.Add(fill);
                secCard.Add(track);

                var nb = new Label("Neighbors: —");
                nb.style.fontSize = 12;
                nb.style.color = UmbraPalette.HazeDay;
                nb.style.whiteSpace = WhiteSpace.Normal;
                secCard.Add(nb);

                grid.Add(secCard);
                _cards.Add(new SectorCard { Container = secCard, Title = t, Status = st, Fill = fill, Neighbors = nb });
            }
        }

        private void SetVisible(bool visible)
        {
            if (_overlay != null)
                _overlay.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Update()
        {
            if (_overlay == null || _overlay.style.display == DisplayStyle.None || _anomaly == null)
                return;

            if (_cycle != null)
            {
                _cycleSummary.text = $"LIVE FEED · {_cycle.CurrentPhase.ToString().ToUpperInvariant()} ({GameManager.FormatTime(_cycle.TimeToNextPhase)} remaining) · {_anomaly.LostSectorCount}/4 Sectors Lost · Press [TAB] to close";
            }

            var sectors = _anomaly.Sectors;
            for (int i = 0; i < _cards.Count && i < sectors.Count; i++)
            {
                Sector s = sectors[i];
                if (s == null) continue;
                SectorCard c = _cards[i];
                string youTag = s.PlayerInside ? " [YOU]" : "";
                c.Title.text = $"{s.sectorIndex}. {s.sectorName}{youTag}";

                if (s.IsLost) c.Status.text = "100% — SECTOR LOST (OFFLINE)";
                else if (s.IsFrozen) c.Status.text = $"{Mathf.RoundToInt(s.BloomPercent)}% — STABILIZED ({Mathf.CeilToInt(s.FreezeRemaining)}s)";
                else if (s.BloomPercent >= 50f) c.Status.text = $"{Mathf.RoundToInt(s.BloomPercent)}% — SEEDING NEIGHBORS!";
                else if (s.BloomPercent > 0.5f) c.Status.text = $"{Mathf.RoundToInt(s.BloomPercent)}% — SPREADING";
                else c.Status.text = "0% — CLEAN";

                Color col = s.GetStatusColor();
                c.Status.style.color = col;
                c.Fill.style.width = Length.Percent(Mathf.Clamp01(s.BloomPercent / 100f) * 100f);
                c.Fill.style.backgroundColor = col;

                string nText = "Links -> ";
                for (int j = 0; j < s.neighbors.Count; j++)
                {
                    if (s.neighbors[j] != null)
                        nText += (j > 0 ? ", " : "") + $"S{s.neighbors[j].sectorIndex}";
                }
                c.Neighbors.text = nText;
            }
        }
    }
}
