using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Colony;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.UI
{
    /// <summary>
    /// Plague Inc.-style bottom outbreak meter (GDD §5.4b). One bar split into 6 equal slices, one per sector,
    /// each filled to that sector's Bloom %, so the total filled length equals the colony-wide average.
    /// The frame pulses red during the Eclipse phase. Read-only; added at runtime by PlagueOverlayBootstrap.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class OutbreakMeterUI : MonoBehaviour
    {
        [SerializeField] private float width = 560f;
        [SerializeField] private float pulseSpeed = 4f;

        private UIDocument _doc;
        private VisualElement _panel;
        private Label _percentLabel;
        private Label _statusLabel;
        private readonly List<VisualElement> _fills = new List<VisualElement>();
        private readonly List<VisualElement> _slices = new List<VisualElement>();

        private AnomalyManager _anomaly;
        private CycleManager _cycle;
        private Color _frameIdle;

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            BuildLayout();
        }

        private void Start()
        {
            _anomaly = AnomalyManager.Instance != null ? AnomalyManager.Instance : FindAnyObjectByType<AnomalyManager>();
            _cycle = FindAnyObjectByType<CycleManager>();
        }

        private void BuildLayout()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;

            _frameIdle = new Color(0.37f, 0.83f, 0.79f, 0.42f);

            _panel = new VisualElement { name = "OutbreakMeter", pickingMode = PickingMode.Ignore };
            _panel.AddToClassList("ur-panel");
            _panel.style.position = Position.Absolute;
            _panel.style.bottom = 16;
            _panel.style.left = Length.Percent(50);
            _panel.style.width = width;
            _panel.style.marginLeft = -width * 0.5f;
            _panel.style.paddingTop = 6;
            _panel.style.paddingBottom = 8;
            _panel.style.paddingLeft = 12;
            _panel.style.paddingRight = 12;
            root.Add(_panel);

            var header = new VisualElement { pickingMode = PickingMode.Ignore };
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;
            _panel.Add(header);

            var title = new Label("UMBRAL BLOOM · GLOBAL OUTBREAK") { pickingMode = PickingMode.Ignore };
            title.style.fontSize = 13;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = UmbraPalette.BloomEclipse;
            header.Add(title);

            _statusLabel = new Label("[TAB] Tactical view") { pickingMode = PickingMode.Ignore };
            _statusLabel.style.fontSize = 12;
            _statusLabel.style.color = UmbraPalette.HazeDay;
            header.Add(_statusLabel);

            _percentLabel = new Label("0%") { pickingMode = PickingMode.Ignore };
            _percentLabel.style.fontSize = 18;
            _percentLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.Add(_percentLabel);

            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.height = 14;
            bar.style.marginTop = 4;
            _panel.Add(bar);

            _fills.Clear();
            _slices.Clear();
            for (int i = 0; i < 6; i++)
            {
                var slice = new VisualElement { pickingMode = PickingMode.Ignore };
                slice.style.flexGrow = 1;
                slice.style.flexBasis = 0;
                slice.style.marginRight = i < 5 ? 3 : 0;
                slice.style.backgroundColor = new Color(0.05f, 0.1f, 0.12f, 0.95f);
                bar.Add(slice);

                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.style.height = Length.Percent(100);
                fill.style.width = Length.Percent(0);
                fill.style.backgroundColor = UmbraPalette.BloomDay;
                slice.Add(fill);

                _slices.Add(slice);
                _fills.Add(fill);
            }

            var labels = new VisualElement { pickingMode = PickingMode.Ignore };
            labels.style.flexDirection = FlexDirection.Row;
            labels.style.marginTop = 2;
            _panel.Add(labels);
            for (int i = 0; i < 6; i++)
            {
                var l = new Label($"S{i + 1}") { pickingMode = PickingMode.Ignore };
                l.style.flexGrow = 1;
                l.style.flexBasis = 0;
                l.style.fontSize = 11;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                l.style.color = UmbraPalette.HazeDay;
                labels.Add(l);
            }
        }

        private void Update()
        {
            if (_panel == null) return;
            GameManager gm = GameManager.Instance;
            bool visible = gm == null || gm.State == GameState.Playing;
            _panel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible || _anomaly == null || _anomaly.Sectors == null) return;

            IReadOnlyList<Sector> sectors = _anomaly.Sectors;
            for (int i = 0; i < _fills.Count; i++)
            {
                Sector s = i < sectors.Count ? sectors[i] : null;
                float pct = s != null ? s.BloomPercent : 0f;
                _fills[i].style.width = Length.Percent(Mathf.Clamp(pct, 0f, 100f));
                Color c = s == null ? UmbraPalette.BloomDay
                        : s.IsLost ? UmbraPalette.HostileEclipse
                        : s.IsFrozen ? UmbraPalette.GlassAccentDay
                        : pct >= 50f ? UmbraPalette.BloomEclipse
                        : UmbraPalette.BloomDay;
                _fills[i].style.backgroundColor = c;
            }

            float avg = _anomaly.AverageBloomPercent;
            _percentLabel.text = $"{Mathf.RoundToInt(avg)}%";

            bool eclipse = _cycle != null && _cycle.IsEclipse;
            bool tactical = gm != null && gm.IsColonyMapOpen;
            string lost = _anomaly.LostSectorCount > 0 ? $"LOST {_anomaly.LostSectorCount}/4 · " : string.Empty;
            _statusLabel.text = eclipse
                ? $"{lost}ECLIPSE SURGE"
                : $"{lost}{(tactical ? "[TAB] Back to shuttle" : "[TAB] Tactical view")}";
            _statusLabel.style.color = eclipse || _anomaly.LostSectorCount > 0 ? UmbraPalette.HostileEclipse : UmbraPalette.HazeDay;

            Color frame = _frameIdle;
            Color pctColor = UmbraPalette.HullWhiteDay;
            if (eclipse)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed);
                frame = Color.Lerp(new Color(0.55f, 0.1f, 0.12f, 0.6f), UmbraPalette.HostileEclipse, k);
                pctColor = Color.Lerp(UmbraPalette.HullWhiteDay, UmbraPalette.HostileEclipse, k);
            }
            _panel.style.borderTopColor = frame;
            _panel.style.borderBottomColor = frame;
            _panel.style.borderLeftColor = frame;
            _panel.style.borderRightColor = frame;
            float w = eclipse ? 2f : 1f;
            _panel.style.borderTopWidth = w;
            _panel.style.borderBottomWidth = w;
            _panel.style.borderLeftWidth = w;
            _panel.style.borderRightWidth = w;
            _percentLabel.style.color = pctColor;
        }
    }
}
