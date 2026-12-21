using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Resources;
using UmbraReach.Shop;

namespace UmbraReach.UI
{
    /// <summary>
    /// Docking Pad Upgrade & Shard Refine Shop UI (GDD §3.8).
    /// Pauses gameplay while open; lets the player convert Crystal Shards -> Energy (1 -> +6)
    /// and buy all 6 run-scoped ship upgrades.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class ShopUIController : MonoBehaviour
    {
        [SerializeField] private StyleSheet themeStyleSheet;

        private UIDocument _doc;
        private VisualElement _backdrop;
        private Label _balanceLabel;
        private Button _refineOneBtn;
        private Button _refineAllBtn;
        private Button _synthShardBtn;
        private VisualElement _upgradesList;

        private readonly List<(UpgradeData data, Button btn)> _upgradeButtons = new List<(UpgradeData, Button)>();
        private ResourceManager _resources;
        private UpgradeManager _upgrades;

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
            _resources = ResourceManager.Instance != null ? ResourceManager.Instance : FindAnyObjectByType<ResourceManager>();
            _upgrades = UpgradeManager.Instance != null ? UpgradeManager.Instance : FindAnyObjectByType<UpgradeManager>();
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged -= HandleStateChanged;
                GameManager.Instance.OnStateChanged += HandleStateChanged;
            }

            PopulateUpgrades();
            HandleStateChanged(GameManager.Instance != null ? GameManager.Instance.State : GameState.Playing);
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
            card.style.width = 760;
            _backdrop.Add(card);

            var title = new Label("DOCKING PAD TERMINAL — REFINE & UPGRADES");
            title.AddToClassList("ur-section-header");
            title.style.fontSize = 20;
            card.Add(title);

            _balanceLabel = new Label("SHARDS: 0/10  ·  ENERGY: 60%  ·  O2: 100%");
            _balanceLabel.style.fontSize = 16;
            _balanceLabel.style.color = UmbraPalette.CrystalEclipse;
            _balanceLabel.style.marginBottom = 12;
            card.Add(_balanceLabel);

            // Refine row
            var refineBox = new VisualElement();
            refineBox.AddToClassList("ur-panel");
            refineBox.style.flexDirection = FlexDirection.Row;
            refineBox.style.justifyContent = Justify.SpaceBetween;
            refineBox.style.alignItems = Align.Center;
            refineBox.style.marginBottom = 12;
            card.Add(refineBox);

            var refineDesc = new Label("CONVERTER: 1 Shard <-> 6 Energy");
            refineDesc.style.fontSize = 15;
            refineBox.Add(refineDesc);

            var refineBtnGroup = new VisualElement();
            refineBtnGroup.style.flexDirection = FlexDirection.Row;
            refineBox.Add(refineBtnGroup);

            _refineOneBtn = new Button(() => { _resources?.TryRefineOneShard(); RefreshUI(); }) { text = "1 Shard -> +6 E" };
            _refineOneBtn.AddToClassList("ur-btn");
            _refineOneBtn.style.marginRight = 6;
            refineBtnGroup.Add(_refineOneBtn);

            _refineAllBtn = new Button(() => { _resources?.RefineAllShards(); RefreshUI(); }) { text = "Refine All" };
            _refineAllBtn.AddToClassList("ur-btn");
            _refineAllBtn.AddToClassList("ur-btn-primary");
            _refineAllBtn.style.marginRight = 6;
            refineBtnGroup.Add(_refineAllBtn);

            _synthShardBtn = new Button(() => { _resources?.TrySynthesizeShardFromEnergy(); RefreshUI(); }) { text = "-6 E -> +1 Shard" };
            _synthShardBtn.AddToClassList("ur-btn");
            refineBtnGroup.Add(_synthShardBtn);

            var upgHdr = new Label("KESTREL SHUTTLE UPGRADES (ONE-TIME PER RUN)");
            upgHdr.AddToClassList("ur-section-header");
            card.Add(upgHdr);

            _upgradesList = new VisualElement();
            _upgradesList.style.flexDirection = FlexDirection.Row;
            _upgradesList.style.flexWrap = Wrap.Wrap;
            _upgradesList.style.justifyContent = Justify.SpaceBetween;
            card.Add(_upgradesList);

            var closeBtn = new Button(() => GameManager.Instance?.CloseShop()) { text = "Undock & Resume Flight [ESC]" };
            closeBtn.AddToClassList("ur-btn");
            closeBtn.style.marginTop = 10;
            card.Add(closeBtn);
        }

        private void PopulateUpgrades()
        {
            if (_upgradesList == null || _upgrades == null) return;
            _upgradesList.Clear();
            _upgradeButtons.Clear();

            foreach (UpgradeData item in _upgrades.Catalog)
            {
                if (item == null) continue;
                var box = new VisualElement();
                box.AddToClassList("ur-panel");
                box.style.width = 340;
                box.style.marginBottom = 8;

                var nameLbl = new Label($"{item.displayName}  [{item.shardCost} ◆]");
                nameLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
                nameLbl.style.fontSize = 15;
                nameLbl.style.color = UmbraPalette.HullWhiteDay;
                box.Add(nameLbl);

                var effLbl = new Label(item.effectSummary);
                effLbl.style.fontSize = 13;
                effLbl.style.color = UmbraPalette.GlassAccentDay;
                effLbl.style.whiteSpace = WhiteSpace.Normal;
                box.Add(effLbl);

                UpgradeData captured = item;
                var buyBtn = new Button(() =>
                {
                    if (_upgrades.TryPurchase(captured))
                        RefreshUI();
                })
                { text = $"Install ({item.shardCost} Shards)" };
                buyBtn.AddToClassList("ur-btn");
                box.Add(buyBtn);

                _upgradesList.Add(box);
                _upgradeButtons.Add((item, buyBtn));
            }
        }

        private void HandleStateChanged(GameState state)
        {
            bool show = state == GameState.Shop;
            if (_backdrop != null)
                _backdrop.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) RefreshUI();
        }

        private void RefreshUI()
        {
            if (_resources == null || _upgrades == null) return;

            _balanceLabel.text =
                $"SHARDS: {_resources.Shards}/{_resources.CargoCap}   ·   ENERGY: {Mathf.RoundToInt(_resources.Energy)}%   ·   O2: {Mathf.RoundToInt(_resources.Oxygen)}/{Mathf.RoundToInt(_resources.MaxOxygen)}";

            bool canRefine = _resources.Shards > 0 && _resources.Energy < _resources.MaxEnergy - 0.01f;
            _refineOneBtn.SetEnabled(canRefine);
            _refineAllBtn.SetEnabled(canRefine);
            if (_synthShardBtn != null)
                _synthShardBtn.SetEnabled(_resources.Energy >= 6f && _resources.Shards < _resources.CargoCap);

            for (int i = 0; i < _upgradeButtons.Count; i++)
            {
                var (data, btn) = _upgradeButtons[i];
                bool owned = _upgrades.HasUpgrade(data.type);
                if (owned)
                {
                    btn.text = "INSTALLED";
                    btn.SetEnabled(false);
                }
                else
                {
                    btn.text = $"Install ({data.shardCost} Shards)";
                    btn.SetEnabled(_resources.Shards >= data.shardCost);
                }
            }
        }
    }
}
