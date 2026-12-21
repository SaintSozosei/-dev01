using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Active risk/reward Colony Events firing every 25-38 s of active gameplay:
    ///  1. Solar Flare Detected  — Harvest Surge (+5 BP, +3% Purge) vs Dampen Systems (Pause Purge 12 s)
    ///  2. Data Leak in Hex X    — Amplify Spores (3 BP -> +14% Bloom) vs Corrupt Labs (-6% Purge)
    ///  3. Eclipse Spore Bloom   — Catalyze Cluster (3 volatile bubbles) vs Stabilize Strain (+6% Bloom to infected hexes)
    ///  4. Purge Convoy Dispatch — Track & Intercept (armored convoy for +6 BP / -6% Purge) vs Jam Uplink (4 BP -> -4% Purge)
    /// Non-blocking side card on the left (15 s timer), frozen during Pause & Tutorial, reset cleanly on restart.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class ColonyEventManager : MonoBehaviour
    {
        public static ColonyEventManager Instance { get; private set; }

        [SerializeField] private StyleSheet theme;
        [SerializeField] private float minInterval = 26f;
        [SerializeField] private float maxInterval = 38f;
        [SerializeField] private float decisionWindow = 15f;

        private enum EventKind { SolarFlare, DataLeak, SporeBloom, PurgeConvoy }

        private UIDocument _doc;
        private VisualElement _root, _card, _timerFill;
        private Label _tag, _title, _desc, _timerText;
        private Button _btnA, _btnB;

        private float _cooldown;
        private bool _active;
        private float _remaining;
        private EventKind _kind;
        private SectorNode _targetHex;
        private int _lastKind = -1;

        public bool HasActiveEvent => _active;

        public void SetTheme(StyleSheet styleSheet) => theme = styleSheet;

        private void Awake()
        {
            Instance = this;
            _active = false;
            _cooldown = Random.Range(18f, 26f);
        }

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            BuildUI();
        }

        private void Start()
        {
            if (_root == null) BuildUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void BuildUI()
        {
            _root = PlagueUIKit.Root(_doc, theme);
            if (_root == null) return;

            _card = PlagueUIKit.Box(_root, picking: true);
            UmbraUITheme.ApplyGlassPanel(_card, UmbraUITheme.Amber, strong: true);
            _card.style.position = Position.Absolute;
            _card.style.left = 12f;
            _card.style.top = PlagueHUDController.TopBarHeight + 16f;
            _card.style.width = 328f;
            _card.style.borderLeftWidth = 3f;
            _card.style.borderLeftColor = UmbraUITheme.Amber;
            PlagueUIKit.Pad(_card, 10, 14);

            var top = PlagueUIKit.Box(_card, row: true);
            top.style.justifyContent = Justify.SpaceBetween;
            top.style.alignItems = Align.Center;
            _tag = PlagueUIKit.Text(top, "COLONY EVENT", 11, FontRole.Numeric, UmbraPalette.AlertYellow);
            _timerText = PlagueUIKit.Text(top, "15s", 12, FontRole.Numeric, UmbraPalette.HazeDay);

            _title = PlagueUIKit.Text(_card, "", 15, FontRole.Display, UmbraPalette.HullWhiteDay);
            _title.style.marginTop = 4;
            _desc = PlagueUIKit.Para(_card, "", 12, UmbraPalette.HazeDay);
            _desc.style.marginTop = 4;
            _desc.style.marginBottom = 8;

            var bar = PlagueUIKit.Bar(_card, UmbraPalette.AlertYellow, 5f);
            bar.track.style.marginBottom = 10;
            _timerFill = bar.fill;

            _btnA = PlagueUIKit.Btn(_card, "", () => Resolve(true), true, 0f, 36f, 13);
            _btnA.style.marginBottom = 6;
            _btnB = PlagueUIKit.Btn(_card, "", () => Resolve(false), false, 0f, 36f, 13);

            _card.style.display = DisplayStyle.None;
            PlagueUIBlocker.Register(_card);
        }

        private void Update()
        {
            var om = OutbreakManager.Instance;
            if (om == null || !om.IsRunning || om.HasEnded)
            {
                if (_active) Dismiss(silent: true);
                return;
            }

            // Hide card visually during Tutorial / Pause / RPG modal without losing active timer
            bool blocked = TutorialController.IsOpen || RPGDialogueUI.IsOpen || om.IsPausedByMenu;
            if (_card != null) _card.style.display = _active && !blocked ? DisplayStyle.Flex : DisplayStyle.None;
            if (blocked) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_active)
            {
                _remaining -= dt;
                float frac = Mathf.Clamp01(_remaining / decisionWindow);
                if (_timerFill != null) _timerFill.style.width = Length.Percent(frac * 100f);
                if (_timerText != null) _timerText.text = $"{Mathf.CeilToInt(Mathf.Max(0f, _remaining))}s";
                RefreshAffordability(om);
                if (_remaining <= 0f)
                {
                    PlagueNews.Post($"Colony event expired: {_title.text}", NewsTone.Info);
                    Dismiss(silent: true);
                }
                return;
            }

            _cooldown -= dt;
            if (_cooldown <= 0f)
            {
                TriggerRandomEvent(om);
                _cooldown = Random.Range(minInterval, maxInterval);
            }
        }

        private void TriggerRandomEvent(OutbreakManager om)
        {
            // Pick a valid event avoiding immediate repeats
            var pool = new List<EventKind> { EventKind.SolarFlare, EventKind.SporeBloom };
            if (om.PurgeActive)
            {
                pool.Add(EventKind.DataLeak);
                pool.Add(EventKind.PurgeConvoy);
            }
            if (pool.Count > 1 && _lastKind >= 0) pool.Remove((EventKind)_lastKind);
            _kind = pool[Random.Range(0, pool.Count)];
            _lastKind = (int)_kind;

            // Pick an infected outer hex if possible
            _targetHex = PickTargetHex(om);

            switch (_kind)
            {
                case EventKind.SolarFlare:
                    _tag.text = "SOLAR ANOMALY";
                    _title.text = "Solar Flare Detected";
                    _desc.text = "TRAPPIST-1e flare hits station relays. Harvest the surge for Bio-Points or dampen colony labs.";
                    _btnA.text = "Harvest Surge  (+5 BP, +3% Purge)";
                    _btnB.text = "Dampen Labs  (Pause Purge 12s)";
                    PlagueNews.Post("EVENT: Solar Flare Detected — choose Harvest Surge or Dampen Labs", NewsTone.Warning, true);
                    break;

                case EventKind.DataLeak:
                    string hName = _targetHex != null ? $"H{_targetHex.sectorIndex} {_targetHex.sectorName}" : "outer hex";
                    _tag.text = "SECURITY BREACH";
                    _title.text = $"Data Leak in {hName}";
                    _desc.text = "Containment telemetry exposed. Spend Bio-Points to supercharge local Bloom or sabotage Purge data.";
                    _btnA.text = "Amplify Spores  (3 BP -> +14% Bloom)";
                    _btnB.text = "Corrupt Labs  (-6% Purge)";
                    PlagueNews.Post($"EVENT: Data Leak in {hName} — tactical window open", NewsTone.Bloom, true);
                    break;

                case EventKind.SporeBloom:
                    string bName = _targetHex != null ? $"H{_targetHex.sectorIndex} {_targetHex.sectorName}" : "infected hex";
                    _tag.text = "MUTATION WINDOW";
                    _title.text = "Eclipse Spore Bloom";
                    _desc.text = $"Dense spore pocket forming over {bName}. Catalyze volatile bubbles or reinforce all active hexes.";
                    _btnA.text = "Catalyze Cluster  (3 Volatile Bubbles)";
                    _btnB.text = "Stabilize Strain  (+6% Infected Hexes)";
                    PlagueNews.Post($"EVENT: Eclipse Spore Bloom forming over {bName}", NewsTone.Bloom, true);
                    break;

                case EventKind.PurgeConvoy:
                    _tag.text = "COLONY DISPATCH";
                    _title.text = "Purge Convoy Dispatch";
                    _desc.text = "Fast armored shuttle launching from H1! Click it mid-flight for +6 BP & -6% Purge, or jam launch now.";
                    _btnA.text = "Track & Intercept  (Launch Convoy)";
                    _btnB.text = "Jam Uplink  (4 BP -> -4% Purge)";
                    PlagueNews.Post("EVENT: Armored Purge Convoy preparing launch from H1 East Landing Pads", NewsTone.Critical, true);
                    break;
            }

            _active = true;
            _remaining = decisionWindow;
            RefreshAffordability(om);
            if (_card != null) _card.style.display = DisplayStyle.Flex;
            PlagueUtil.Sfx(a => a.PlayEventAlert());
        }

        private void RefreshAffordability(OutbreakManager om)
        {
            if (_btnA == null || _btnB == null) return;
            _btnA.SetEnabled(_kind != EventKind.DataLeak || om.BioPoints >= 3);
            _btnB.SetEnabled(_kind != EventKind.PurgeConvoy || om.BioPoints >= 4);
        }

        private void Resolve(bool choiceA)
        {
            if (!_active) return;
            var om = OutbreakManager.Instance;
            if (om == null) { Dismiss(true); return; }

            Vector3 anchor = _targetHex != null ? _targetHex.Center(22f) : new Vector3(0f, 22f, 0f);

            switch (_kind)
            {
                case EventKind.SolarFlare:
                    if (choiceA)
                    {
                        om.AddBioPoints(5);
                        om.AddPurge(3f);
                        PlagueFeedbackFX.SpawnFloatingText(anchor, "+5 BP  (+3% PURGE)", UmbraPalette.AlertYellow, 19);
                        PlagueNews.Post("Solar surge harvested — +5 BP gained, Purge detectors alerted (+3%)", NewsTone.Bloom);
                    }
                    else
                    {
                        om.PausePurge(12f);
                        PlagueFeedbackFX.SpawnFloatingText(anchor, "PURGE PAUSED 12s", new Color(0.27f, 0.92f, 1f), 19);
                        PlagueNews.Post("Colony relay dampened — Purge research halted for 12 seconds", NewsTone.Good);
                    }
                    break;

                case EventKind.DataLeak:
                    if (choiceA)
                    {
                        if (!om.TrySpendBioPoints(3)) { PlagueHUDController.Toast("Need 3 BP for Amplify Spores"); return; }
                        SectorNode t = _targetHex ?? om.HottestUnconverted();
                        if (t != null)
                        {
                            om.BoostSector(t, 14f);
                            PlagueFeedbackFX.SpawnShockwave(t.Center(t.groundY + 1.5f), 58f, UmbraPalette.BloomEclipse, 0.85f);
                            PlagueFeedbackFX.SpawnFloatingText(t.Center(22f), "+14% BLOOM", UmbraPalette.BloomEclipse, 20);
                        }
                        PlagueNews.Post("Data leak exploited — rapid Bloom surge triggered (+14%)", NewsTone.Bloom, true);
                    }
                    else
                    {
                        om.AddPurge(-6f);
                        PlagueFeedbackFX.SpawnFloatingText(anchor, "-6% PURGE", new Color(0.27f, 0.92f, 1f), 19);
                        PlagueNews.Post("Purge lab records scrambled (-6% Purge)", NewsTone.Good, true);
                    }
                    break;

                case EventKind.SporeBloom:
                    if (choiceA)
                    {
                        var spawner = FindAnyObjectByType<BubbleSpawner>();
                        SectorNode t = _targetHex ?? om.HottestUnconverted() ?? om.PatientZero;
                        if (spawner != null && t != null)
                        {
                            spawner.SpawnVolatileBurst(t, 3);
                            PlagueFeedbackFX.SpawnShockwave(t.Center(t.groundY + 1.5f), 56f, UmbraPalette.AlertYellow, 0.8f);
                            PlagueFeedbackFX.SpawnFloatingText(t.Center(24f), "VOLATILE CLUSTER!", UmbraPalette.AlertYellow, 20);
                        }
                        PlagueNews.Post("Volatile spore cluster catalyzed — pop bubbles fast for bonus BP!", NewsTone.Bloom, true);
                    }
                    else
                    {
                        foreach (SectorNode s in om.Sectors)
                            if (s != null && s.IsInfected && !s.IsConverted) om.BoostSector(s, 6f);
                        PlagueFeedbackFX.SpawnFloatingText(anchor, "+6% ALL INFECTED", UmbraPalette.BloomEclipse, 19);
                        PlagueNews.Post("Bloom strain stabilized — +6% growth across all active hexes", NewsTone.Bloom);
                    }
                    break;

                case EventKind.PurgeConvoy:
                    if (choiceA)
                    {
                        var launcher = FindAnyObjectByType<PurgeFleetLauncher>();
                        if (launcher != null) launcher.LaunchArmoredConvoy();
                        PlagueFeedbackFX.SpawnFloatingText(anchor, "INTERCEPT CONVOY!", new Color(1f, 0.72f, 0.24f), 20);
                    }
                    else
                    {
                        if (!om.TrySpendBioPoints(4)) { PlagueHUDController.Toast("Need 4 BP to jam the convoy uplink"); return; }
                        om.AddPurge(-4f);
                        PlagueFeedbackFX.SpawnFloatingText(anchor, "CONVOY JAMMED  -4% PURGE", new Color(0.27f, 0.92f, 1f), 19);
                        PlagueNews.Post("Convoy uplink jammed on the pad (-4% Purge)", NewsTone.Good);
                    }
                    break;
            }

            Dismiss(silent: false);
        }

        private void Dismiss(bool silent)
        {
            _active = false;
            if (_card != null) _card.style.display = DisplayStyle.None;
            if (!silent) PlagueUtil.Sfx(a => a.PlayUiClick());
        }

        private static SectorNode PickTargetHex(OutbreakManager om)
        {
            var candidates = new List<SectorNode>();
            foreach (SectorNode s in om.Sectors)
                if (s != null && !s.isCore && s.IsInfected && !s.IsConverted) candidates.Add(s);
            if (candidates.Count > 0) return candidates[Random.Range(0, candidates.Count)];
            return om.HottestUnconverted() ?? om.PatientZero;
        }
    }
}
