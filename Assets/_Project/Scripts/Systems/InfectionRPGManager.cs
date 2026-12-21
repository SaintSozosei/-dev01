using System;
using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Core;

namespace UmbraReach.Plague
{
    public enum RPGChannelTone { HiveMind, Intercepted, Critical, Telemetry }

    public class RPGChoice
    {
        public string Label;
        public string ConsequencePill;    // e.g. "[+8 BP, +10% ALERT]"
        public string RequiredTraitId;    // null = always available; otherwise requires EvolutionTreeManager.Has(id)
        public string RequiredTraitName;
        public int CostBp;                // optional BP cost (0 if free)
        public string OutcomeText;
        public Action<OutbreakManager, SectorNode> Apply;
    }

    public class RPGEncounter
    {
        public string Id;
        public string ChannelTag;         // e.g. "INTERCEPTED COMMS · H6 VENTS"
        public string Title;
        public string Body;               // crisp 2-3 sentence transmission
        public RPGChannelTone Tone;
        public bool IsMilestone;          // milestones bypass breathing-room throttle
        public SectorNode ContextHex;
        public List<RPGChoice> Choices = new List<RPGChoice>();
    }

    public struct RPGLogEntry
    {
        public string Timestamp;
        public string ChannelTag;
        public string Title;
        public string ChosenLabel;
        public string OutcomeSummary;
        public RPGChannelTone Tone;
    }

    /// <summary>
    /// Text-based Infection RPG encounter engine (FTL / Plague Inc. incident log style):
    ///  • 12 distinct TRAPPIST-1e encounters tied to Patient Zero, H1-H6 first infections, first Eclipse,
    ///    Purge 50%, Stage 2 Relay Console multi-choice breach, Stage 3 Core entry, and mid-game comms.
    ///  • 5+ trait-gated bonus choices linked directly to the 14-node Evolution Tree.
    ///  • Clean encounter queue: never overlaps Tutorial, Pause, Evolution Tree, or EndScreen;
    ///    enforces >= 20 s breathing room between non-milestone transmissions.
    ///  • Tracks Stealth / Swarm / Dominion alignment counters and computes EndScreen Narrative Archetype.
    /// </summary>
    public class InfectionRPGManager : MonoBehaviour
    {
        public static InfectionRPGManager Instance { get; private set; }

        [SerializeField] private float minBreathingRoomSeconds = 20f;

        private readonly Queue<RPGEncounter> _queue = new Queue<RPGEncounter>();
        private readonly HashSet<string> _fired = new HashSet<string>();
        private readonly List<RPGLogEntry> _log = new List<RPGLogEntry>();

        private float _cooldown;
        private bool _eclipseFired;
        private bool _purge50Fired;
        private bool _wildCommsFired;
        private float _pendingCoreBonusBloom;
        private RelayConsoleSwitch _pendingStage2Console;

        public IReadOnlyList<RPGLogEntry> Chronicle => _log;
        public int StealthScore => PlagueSession.AlignStealth;
        public int SwarmScore => PlagueSession.AlignSwarm;
        public int DominionScore => PlagueSession.AlignDominion;

        private void Awake()
        {
            Instance = this;
            ResetState();
        }

        private void OnEnable()
        {
            StartCoroutine(SubscribeDelayed());
        }

        private System.Collections.IEnumerator SubscribeDelayed()
        {
            yield return null;
            var om = OutbreakManager.Instance;
            if (om != null)
            {
                om.OnSectorSeeded += HandleSectorSeeded;
                om.OnRunEnded += HandleRunEnded;
            }
            var pq = PhaseQuestManager.Instance;
            if (pq != null) pq.OnPhaseChanged += HandlePhaseChanged;
        }

        private void OnDisable()
        {
            var om = OutbreakManager.Instance;
            if (om != null)
            {
                om.OnSectorSeeded -= HandleSectorSeeded;
                om.OnRunEnded -= HandleRunEnded;
            }
            var pq = PhaseQuestManager.Instance;
            if (pq != null) pq.OnPhaseChanged -= HandlePhaseChanged;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ResetState()
        {
            _queue.Clear();
            _fired.Clear();
            _log.Clear();
            _cooldown = 0f;
            _eclipseFired = false;
            _purge50Fired = false;
            _wildCommsFired = false;
            _pendingCoreBonusBloom = 0f;
            _pendingStage2Console = null;
        }

        // ---- Trigger Hooks ----------------------------------------------------------------------

        private void HandlePhaseChanged(Phase p)
        {
            var om = OutbreakManager.Instance;
            if (om == null) return;
            if (p == Phase.Outbreak && om.PatientZero != null)
            {
                EnqueueOnce("pz_awakening", BuildPatientZeroEncounter(om.PatientZero));
            }
            else if (p == Phase.TotalConvergence && om.CoreSector != null)
            {
                if (_pendingCoreBonusBloom > 0f)
                {
                    om.BoostSector(om.CoreSector, _pendingCoreBonusBloom);
                    _pendingCoreBonusBloom = 0f;
                }
                EnqueueOnce("stage3_core_entry", BuildCoreEntryEncounter(om.CoreSector));
            }
        }

        private void HandleSectorSeeded(SectorNode s)
        {
            if (s == null) return;
            switch (s.sectorIndex)
            {
                case 1: EnqueueOnce("hex1_airhub", BuildHex1Encounter(s)); break;
                case 2: EnqueueOnce("hex2_signal", BuildHex2Encounter(s)); break;
                case 3: EnqueueOnce("hex3_flora",  BuildHex3Encounter(s)); break;
                case 4: EnqueueOnce("hex4_river",  BuildHex4Encounter(s)); break;
                case 5: EnqueueOnce("hex5_docks",  BuildHex5Encounter(s)); break;
                case 6: EnqueueOnce("hex6_vents",  BuildHex6Encounter(s)); break;
            }
        }

        /// <summary>Flagship Stage 2 encounter triggered when the player activates Prop_RelayConsole on Hex 2.</summary>
        public void TriggerStage2Breach(RelayConsoleSwitch console)
        {
            _pendingStage2Console = console;
            var pq = PhaseQuestManager.Instance;
            if (pq == null || pq.Current != Phase.BreachQuarantine) return;
            SectorNode hex2 = FindHex(2);
            EnqueueOnce("stage2_breach", BuildStage2BreachEncounter(hex2));
        }

        private void HandleRunEnded(bool won)
        {
            _queue.Clear();
            ComputeEndingArchetype(won);
        }

        private void Update()
        {
            var om = OutbreakManager.Instance;
            if (om == null || !om.IsRunning || om.HasEnded) return;

            float dt = Time.deltaTime;
            if (dt > 0f && _cooldown > 0f) _cooldown = Mathf.Max(0f, _cooldown - dt);

            // Milestone checks: First Eclipse, Purge >= 50%, Mid-game Council Intercept
            if (!_eclipseFired && om.Cycle != null && om.Cycle.IsEclipse)
            {
                _eclipseFired = true;
                EnqueueOnce("first_eclipse", BuildFirstEclipseEncounter());
            }
            if (!_purge50Fired && om.Purge >= 50f)
            {
                _purge50Fired = true;
                EnqueueOnce("purge_50", BuildPurge50Encounter());
            }
            if (!_wildCommsFired && om.ElapsedSinceStart >= 48f)
            {
                int inf = 0;
                foreach (SectorNode s in om.Sectors) if (s != null && s.IsInfected) inf++;
                if (inf >= 3)
                {
                    _wildCommsFired = true;
                    EnqueueOnce("colony_comms_wild", BuildEvacCouncilEncounter());
                }
            }

            // Dispatch next queued encounter when no other modal is open
            if (_queue.Count == 0) return;
            if (TutorialController.IsOpen || EvolutionTreeUI.IsOpen || RPGDialogueUI.IsOpen) return;
            if (PlagueHUDController.Instance != null && PlagueHUDController.Instance.IsPauseMenuOpen) return;

            RPGEncounter next = _queue.Peek();
            if (!next.IsMilestone && _cooldown > 0f) return;

            _queue.Dequeue();
            _cooldown = minBreathingRoomSeconds;
            RPGDialogueUI.Instance?.ShowEncounter(next);
        }

        private void EnqueueOnce(string id, RPGEncounter enc)
        {
            if (enc == null || !_fired.Add(id)) return;
            enc.Id = id;
            _queue.Enqueue(enc);
        }

        public void RecordLog(RPGEncounter enc, RPGChoice choice)
        {
            var om = OutbreakManager.Instance;
            float secs = om != null ? om.ElapsedSinceStart : 0f;
            int m = Mathf.FloorToInt(secs / 60f), s = Mathf.FloorToInt(secs % 60f);
            _log.Add(new RPGLogEntry
            {
                Timestamp = $"{m}:{s:00}",
                ChannelTag = enc.ChannelTag,
                Title = enc.Title,
                ChosenLabel = choice.Label,
                OutcomeSummary = $"{choice.ConsequencePill} — {choice.OutcomeText}",
                Tone = enc.Tone,
            });
        }

        private static SectorNode FindHex(int idx)
        {
            var om = OutbreakManager.Instance;
            if (om == null) return null;
            foreach (SectorNode s in om.Sectors) if (s != null && s.sectorIndex == idx) return s;
            return null;
        }

        private static void AddAlertDelta(OutbreakManager om, float delta)
        {
            if (om == null) return;
            om.AddRpgAlertOffset(delta);
        }

        // ============================================================================================
        // 12 Concise, Distinct TRAPPIST-1e Encounters (with Trait-Gated Evolution Synergies)
        // ============================================================================================

        private RPGEncounter BuildPatientZeroEncounter(SectorNode pz) => new RPGEncounter
        {
            ChannelTag = $"BLOOM HIVE-MIND · H{pz.sectorIndex} {pz.BiomeTag}",
            Title = "First Spore Awakening",
            Body = $"A single violet filament wakes inside {pz.sectorName}'s ventilation ducts. Station sensors haven't noticed the anomaly yet — choose how the Bloom establishes its first foothold.",
            Tone = RPGChannelTone.HiveMind,
            IsMilestone = true,
            ContextHex = pz,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Disperse Silenced Filaments",
                    ConsequencePill = "[+3 BP, -8% ALERT]",
                    OutcomeText = "Microscopic threads slip beneath acoustic sweeps without tripping a single sensor.",
                    Apply = (om, hex) => { om.AddBioPoints(3); AddAlertDelta(om, -8f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Overclock Mycelial Root",
                    ConsequencePill = $"[+12% BLOOM H{pz.sectorIndex}, +8% ALERT]",
                    OutcomeText = "Violet tendrils surge across bulkheads, accelerating early colonization at the cost of visibility.",
                    Apply = (om, hex) => { om.BoostSector(hex, 12f); AddAlertDelta(om, +8f); PlagueSession.AlignSwarm++; }
                },
                new RPGChoice
                {
                    Label = "Tap Colony Power Conduit",
                    ConsequencePill = "[+6 BP, +5% ALERT]",
                    OutcomeText = "Bio-conductive veins siphon raw energy straight from Meridian's sub-grid.",
                    Apply = (om, hex) => { om.AddBioPoints(6); AddAlertDelta(om, +5f); PlagueSession.AlignDominion++; }
                }
            }
        };

        private RPGEncounter BuildHex1Encounter(SectorNode hex) => new RPGEncounter
        {
            ChannelTag = "INTERCEPTED COMMS · H1 LANDING PADS",
            Title = "Flight Deck Quarantine Check",
            Body = "Ground crews on East Landing Pads report violet frost along Purge Shuttle intake vents. Airlock scrubbers are spooling up to flush the apron.",
            Tone = RPGChannelTone.Intercepted,
            ContextHex = hex,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Stow Spores in Fuel Lines",
                    ConsequencePill = "[+10% BLOOM H1, +6% ALERT]",
                    OutcomeText = "Spores ride shuttle exhaust plumes across the tarmac.",
                    Apply = (om, h) => { om.BoostSector(h, 10f); AddAlertDelta(om, +6f); PlagueSession.AlignSwarm++; }
                },
                new RPGChoice
                {
                    Label = "Scramble Pad Telemetry",
                    ConsequencePill = "[-6% PURGE, -2 BP]",
                    CostBp = 2,
                    OutcomeText = "False green diagnostics delay shuttle refueling and corrupt Purge lab uplinks.",
                    Apply = (om, h) => { om.AddPurge(-6f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Hijack Cargo Manifest",
                    ConsequencePill = "[+18% BLOOM H1, +5 BP]",
                    RequiredTraitId = "air_vectors",
                    RequiredTraitName = "Air Vectors",
                    OutcomeText = "Airborne spores hitchhike inside every pressurized cargo bay on H1!",
                    Apply = (om, h) => { om.BoostSector(h, 18f); om.AddBioPoints(5); PlagueSession.AlignDominion += 2; }
                }
            }
        };

        private RPGEncounter BuildHex2Encounter(SectorNode hex) => new RPGEncounter
        {
            ChannelTag = "INTERCEPTED COMMS · H2 RELAY RIDGE",
            Title = "Sub-Space Array Flicker",
            Body = "Spores reach the glass antenna terraces of Relay Ridge. Meridian's Purge researchers rely on this dish to coordinate containment across all seven hexes.",
            Tone = RPGChannelTone.Intercepted,
            ContextHex = hex,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Siphon Encrypted Packets",
                    ConsequencePill = "[+6 BP, +6% ALERT]",
                    OutcomeText = "Data-rich telemetry feeds rapid evolutionary adaptation.",
                    Apply = (om, h) => { om.AddBioPoints(6); AddAlertDelta(om, +6f); PlagueSession.AlignDominion++; }
                },
                new RPGChoice
                {
                    Label = "Mimic Carrier Static",
                    ConsequencePill = "[-8% PURGE, -6% ALERT]",
                    OutcomeText = "Engineers dismiss the signal drop as TRAPPIST-1e ion interference.",
                    Apply = (om, h) => { om.AddPurge(-8f); AddAlertDelta(om, -6f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Ghost-Route Admin Keys",
                    ConsequencePill = "[-14% PURGE, +4 BP, -10% ALERT]",
                    RequiredTraitId = "signal_ghost",
                    RequiredTraitName = "Signal Ghost",
                    OutcomeText = "Signal Ghost quietly hijacks Relay Ridge credentials without leaving a trace.",
                    Apply = (om, h) => { om.AddPurge(-14f); om.AddBioPoints(4); AddAlertDelta(om, -10f); PlagueSession.AlignStealth += 2; }
                }
            }
        };

        private RPGEncounter BuildHex3Encounter(SectorNode hex) => new RPGEncounter
        {
            ChannelTag = "BLOOM HIVE-MIND · H3 GARDEN TERRACES",
            Title = "Bio-Dome Symbiosis",
            Body = "Humid irrigation mist inside Garden Terraces acts like rocket fuel for Umbral mycelium. Botanists marvel at the glowing flora before realizing it is rewriting the biosphere.",
            Tone = RPGChannelTone.HiveMind,
            ContextHex = hex,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Symbiotic Canopy Bloom",
                    ConsequencePill = "[+14% BLOOM H3, +4 BP]",
                    OutcomeText = "Every misting sprinkler turns into a colony-wide spore diffuser.",
                    Apply = (om, h) => { om.BoostSector(h, 14f); om.AddBioPoints(4); PlagueSession.AlignSwarm++; }
                },
                new RPGChoice
                {
                    Label = "Camouflage Under Moss",
                    ConsequencePill = "[-10% ALERT, +3 BP]",
                    OutcomeText = "The Bloom mimics harmless native lichen, dropping station threat metrics.",
                    Apply = (om, h) => { AddAlertDelta(om, -10f); om.AddBioPoints(3); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Harvest Bioluminescent Sap",
                    ConsequencePill = "[+8 BP, +8% ALERT]",
                    OutcomeText = "Dense mutagenic clusters yield a massive surge of Bio-Points.",
                    Apply = (om, h) => { om.AddBioPoints(8); AddAlertDelta(om, +8f); PlagueSession.AlignDominion++; }
                }
            }
        };

        private RPGEncounter BuildHex4Encounter(SectorNode hex) => new RPGEncounter
        {
            ChannelTag = "HYDRO-SENSOR LOG · H4 RIVER BASIN",
            Title = "Turquoise Basin Anomaly",
            Body = "Violet particulates drift along the rocky inlet of West River Basin. Filtration buoys slow the current, forcing the Bloom to adapt to turbulent water.",
            Tone = RPGChannelTone.Telemetry,
            ContextHex = hex,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Seed Shoreline Sediment",
                    ConsequencePill = "[+10% BLOOM H4, +3 BP]",
                    OutcomeText = "Anchored root mats grip the basalt riverbed and resist flushing.",
                    Apply = (om, h) => { om.BoostSector(h, 10f); om.AddBioPoints(3); PlagueSession.AlignSwarm++; }
                },
                new RPGChoice
                {
                    Label = "Foul Water-Quality Probes",
                    ConsequencePill = "[-7% PURGE, -5% ALERT]",
                    OutcomeText = "Misleading mineral readouts send Purge analysts chasing ghosts.",
                    Apply = (om, h) => { om.AddPurge(-7f); AddAlertDelta(om, -5f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Ride Sub-Surface Conduit",
                    ConsequencePill = "[+16% H4, +8% H5, +4 BP]",
                    RequiredTraitId = "tidal_currents",
                    RequiredTraitName = "Tidal Currents",
                    OutcomeText = "Tidal Currents propel dense spore ribbons straight through the under-bay aqueduct!",
                    Apply = (om, h) =>
                    {
                        om.BoostSector(h, 16f);
                        SectorNode h5 = FindHex(5);
                        if (h5 != null && h5.IsInfected) om.BoostSector(h5, 8f);
                        om.AddBioPoints(4);
                        PlagueSession.AlignSwarm += 2;
                    }
                }
            }
        };

        private RPGEncounter BuildHex5Encounter(SectorNode hex) => new RPGEncounter
        {
            ChannelTag = "INTERCEPTED COMMS · H5 HYDRO DOCKS",
            Title = "Sub-Zero Pier Lockdown",
            Body = "Freezing coastal spray lashes Hydro Docks as dockmasters isolate the supply piers. Cryo-containers line the deck, packed with rich organic nutrients.",
            Tone = RPGChannelTone.Intercepted,
            ContextHex = hex,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Ransack Cold-Storage Pods",
                    ConsequencePill = "[+7 BP, +8% ALERT]",
                    OutcomeText = "The Bloom strips nutrient vaults bare, leaving bright violet trails.",
                    Apply = (om, h) => { om.AddBioPoints(7); AddAlertDelta(om, +8f); PlagueSession.AlignDominion++; }
                },
                new RPGChoice
                {
                    Label = "Hibernate Inside Hull Ice",
                    ConsequencePill = "[+10% BLOOM H5, -6% ALERT]",
                    OutcomeText = "Dormant pockets endure the chill while evasion scores improve.",
                    Apply = (om, h) => { om.BoostSector(h, 10f); AddAlertDelta(om, -6f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Freeze Dock Alarms",
                    ConsequencePill = "[+15% H5, +6 BP, -6% PURGE]",
                    RequiredTraitId = "cryo_membrane",
                    RequiredTraitName = "Cryo-Membrane",
                    OutcomeText = "Cryo-Membrane crystallizes over optical alarms, turning the cold piers into a Bloom vault.",
                    Apply = (om, h) => { om.BoostSector(h, 15f); om.AddBioPoints(6); om.AddPurge(-6f); PlagueSession.AlignStealth += 2; }
                }
            }
        };

        private RPGEncounter BuildHex6Encounter(SectorNode hex) => new RPGEncounter
        {
            ChannelTag = "THERMAL ALERT · H6 CANYON VENTS",
            Title = "Superheated Exhaust Plumes",
            Body = "Seven industrial vent grates roar across Canyon Vent Floor, blasting sterilizing sulfur steam into the sky. Unarmored spores wither within seconds.",
            Tone = RPGChannelTone.Critical,
            ContextHex = hex,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Clog Exhaust Louvers",
                    ConsequencePill = "[+8% BLOOM H6, -5% PURGE]",
                    OutcomeText = "Thick fungal crusts jam vent valves and force maintenance crews off Purge duty.",
                    Apply = (om, h) => { om.BoostSector(h, 8f); om.AddPurge(-5f); PlagueSession.AlignDominion++; }
                },
                new RPGChoice
                {
                    Label = "Retreat to Basalt Crevices",
                    ConsequencePill = "[+5 BP, -6% ALERT]",
                    OutcomeText = "Spores shelter beneath cool canyon overhangs, salvaging trace bio-matter.",
                    Apply = (om, h) => { om.AddBioPoints(5); AddAlertDelta(om, -6f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Absorb Thermal Plume",
                    ConsequencePill = "[+20% BLOOM H6, +5 BP]",
                    RequiredTraitId = "sulfur_shell",
                    RequiredTraitName = "Sulfur Shell",
                    OutcomeText = "Sulfur Shell metabolizes the blistering heat directly into explosive mycelial growth!",
                    Apply = (om, h) => { om.BoostSector(h, 20f); om.AddBioPoints(5); PlagueSession.AlignSwarm += 2; }
                }
            }
        };

        private RPGEncounter BuildFirstEclipseEncounter() => new RPGEncounter
        {
            ChannelTag = "ORBITAL TELEMETRY · TRAPPIST-1E ECLIPSE",
            Title = "Terminator Shadow Falls",
            Body = "A sister world crosses TRAPPIST-1, plunging Meridian Station into slate-navy twilight. Interior dome lights flare golden as solar relays drop offline.",
            Tone = RPGChannelTone.Telemetry,
            IsMilestone = true,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Unleash Nocturnal Surge",
                    ConsequencePill = "[+8% ALL INFECTED, +10% ALERT]",
                    OutcomeText = "Every active hex pulses violet in the eclipse chill, racing ahead of containment.",
                    Apply = (om, h) =>
                    {
                        foreach (SectorNode s in om.Sectors)
                            if (s != null && s.IsInfected && !s.IsConverted) om.BoostSector(s, 8f);
                        AddAlertDelta(om, +10f);
                        PlagueSession.AlignSwarm += 2;
                    }
                },
                new RPGChoice
                {
                    Label = "Slip Through Blackout Shadows",
                    ConsequencePill = "[-10% PURGE, -12% ALERT]",
                    OutcomeText = "Under power-saving brownouts, the Bloom erases itself from station security logs.",
                    Apply = (om, h) => { om.AddPurge(-10f); AddAlertDelta(om, -12f); PlagueSession.AlignStealth += 2; }
                },
                new RPGChoice
                {
                    Label = "Resonate With Darkness",
                    ConsequencePill = "[+12% ALL INFECTED, +6 BP]",
                    RequiredTraitId = "photophobia",
                    RequiredTraitName = "Photophobia",
                    OutcomeText = "Photophobia turns total eclipse into an unstoppable bio-luminescent bloom!",
                    Apply = (om, h) =>
                    {
                        foreach (SectorNode s in om.Sectors)
                            if (s != null && s.IsInfected && !s.IsConverted) om.BoostSector(s, 12f);
                        om.AddBioPoints(6);
                        PlagueSession.AlignDominion += 2;
                    }
                }
            }
        };

        private RPGEncounter BuildPurge50Encounter() => new RPGEncounter
        {
            ChannelTag = "EMERGENCY CHANNEL · PURGE LAB 50%",
            Title = "Cure Synthesis Halfway",
            Body = "Colony virologists announce a 50% breakthrough on the Purge agent. Automated Hunter Drones switch to aggressive suppression across every active hex.",
            Tone = RPGChannelTone.Critical,
            IsMilestone = true,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Sabotage Centrifuge Core",
                    ConsequencePill = "[-12% PURGE, -4 BP]",
                    CostBp = 4,
                    OutcomeText = "Corrosive spores fracture the primary containment vat, setting research back.",
                    Apply = (om, h) => { om.AddPurge(-12f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Overwhelm Med-Bay Defenses",
                    ConsequencePill = "[+8 BP, +10% ALERT]",
                    OutcomeText = "Aggressive mutation harvests abandoned lab reagents before lockdowns seal.",
                    Apply = (om, h) => { om.AddBioPoints(8); AddAlertDelta(om, +10f); PlagueSession.AlignSwarm++; }
                },
                new RPGChoice
                {
                    Label = "Inject Recursive Data Rot",
                    ConsequencePill = "[-16% PURGE, +3 BP]",
                    RequiredTraitId = "data_rot",
                    RequiredTraitName = "Data Rot",
                    OutcomeText = "Data Rot quietly scrambles weeks of molecular sequencing models.",
                    Apply = (om, h) => { om.AddPurge(-16f); om.AddBioPoints(3); PlagueSession.AlignDominion += 2; }
                }
            }
        };

        private RPGEncounter BuildStage2BreachEncounter(SectorNode hex2)
        {
            bool hasGhost = EvolutionTreeManager.Instance != null && EvolutionTreeManager.Instance.SignalGhost;
            return new RPGEncounter
            {
                ChannelTag = "CRITICAL OVERRIDE · H2 RELAY CONSOLE",
                Title = "Quarantine Barrier Breach",
                Body = "The Relay Console unlocks under your bio-interface, exposing the hexagonal force-field sealing H0 Core Citadel. Choose how to collapse Meridian's last sanctuary.",
                Tone = RPGChannelTone.Critical,
                IsMilestone = true,
                ContextHex = hex2,
                Choices =
                {
                    new RPGChoice
                    {
                        Label = "Overwrite Forcefully",
                        ConsequencePill = "[INSTANT DROP, +14% ALERT]",
                        OutcomeText = "Raw overload shatters the Quarantine Barrier in seconds as sirens blare station-wide!",
                        Apply = (om, h) =>
                        {
                            AddAlertDelta(om, +14f);
                            PlagueSession.AlignDominion += 2;
                            _pendingStage2Console?.CompleteBreachWithDrop(1.2f);
                        }
                    },
                    new RPGChoice
                    {
                        Label = hasGhost ? "Ghost Spoof (Signal Ghost)" : "Ghost Spoof Protocol",
                        ConsequencePill = hasGhost ? "[-16% PURGE, +4 BP, -14% ALERT]" : "[-10% PURGE, -12% ALERT]",
                        OutcomeText = hasGhost
                            ? "Signal Ghost forges command-level clearance — the barrier lowers silently while Purge systems stall!"
                            : "Spoofed diagnostic packets mask the barrier shutdown and slow Purge response.",
                        Apply = (om, h) =>
                        {
                            bool g = EvolutionTreeManager.Instance != null && EvolutionTreeManager.Instance.SignalGhost;
                            om.AddPurge(g ? -16f : -10f);
                            if (g) om.AddBioPoints(4);
                            AddAlertDelta(om, g ? -14f : -12f);
                            PlagueSession.AlignStealth += 2;
                            _pendingStage2Console?.CompleteBreachWithDrop(-1f);
                        }
                    },
                    new RPGChoice
                    {
                        Label = "Bio-Siphon Conduit",
                        ConsequencePill = "[+7 BP, +14% H0 SEED]",
                        OutcomeText = "Barrier capacitor charge feeds straight into the Bloom as spores surge into Core Citadel!",
                        Apply = (om, h) =>
                        {
                            om.AddBioPoints(7);
                            _pendingCoreBonusBloom += 14f;
                            PlagueSession.AlignSwarm += 2;
                            _pendingStage2Console?.CompleteBreachWithDrop(-1f);
                        }
                    }
                }
            };
        }

        private RPGEncounter BuildCoreEntryEncounter(SectorNode core) => new RPGEncounter
        {
            ChannelTag = "BLOOM HIVE-MIND · H0 CORE CITADEL",
            Title = "Sanctuary Breached",
            Body = "The hexagonal Quarantine Barrier collapses in showers of cyan sparks. Violet tendrils climb the white canyon spire of Core Citadel — Meridian Station's final stand begins.",
            Tone = RPGChannelTone.HiveMind,
            IsMilestone = true,
            ContextHex = core,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Fracture Central Spire",
                    ConsequencePill = "[+16% BLOOM H0, +12% ALERT]",
                    OutcomeText = "Brute mycelial pressure splits inner armor plating wide open.",
                    Apply = (om, h) => { om.BoostSector(h, 16f); AddAlertDelta(om, +12f); PlagueSession.AlignDominion += 2; }
                },
                new RPGChoice
                {
                    Label = "Sever Colony Uplink",
                    ConsequencePill = "[-12% PURGE, +8% BLOOM H0]",
                    OutcomeText = "Cut off from command servers, Purge cure progress reels backward.",
                    Apply = (om, h) => { om.AddPurge(-12f); om.BoostSector(h, 8f); PlagueSession.AlignStealth += 2; }
                },
                new RPGChoice
                {
                    Label = "Initiate Sovereign Convergence",
                    ConsequencePill = "[+28% BLOOM H0, +6 BP]",
                    RequiredTraitId = "total_convergence",
                    RequiredTraitName = "Total Convergence",
                    OutcomeText = "Total Convergence floods the spire core in one unstoppable harmonic wave!",
                    Apply = (om, h) => { om.BoostSector(h, 28f); om.AddBioPoints(6); PlagueSession.AlignDominion += 3; }
                }
            }
        };

        private RPGEncounter BuildEvacCouncilEncounter() => new RPGEncounter
        {
            ChannelTag = "INTERCEPTED COMMS · EVAC COUNCIL",
            Title = "Emergency Evacuation Debate",
            Body = "Sector directors argue over encrypted comms about sealing inner decks versus launching emergency shuttles. Their panic opens a brief tactical window.",
            Tone = RPGChannelTone.Intercepted,
            Choices =
            {
                new RPGChoice
                {
                    Label = "Hijack Evac Transponders",
                    ConsequencePill = "[+8 BP, +8% ALERT]",
                    OutcomeText = "Redirected supply caches feed a sharp jump in Bio-Points.",
                    Apply = (om, h) => { om.AddBioPoints(8); AddAlertDelta(om, +8f); PlagueSession.AlignDominion++; }
                },
                new RPGChoice
                {
                    Label = "Broadcast False All-Clear",
                    ConsequencePill = "[-9% PURGE, -8% ALERT]",
                    OutcomeText = "Directors stand down emergency shifts, easing Purge pressure.",
                    Apply = (om, h) => { om.AddPurge(-9f); AddAlertDelta(om, -8f); PlagueSession.AlignStealth++; }
                },
                new RPGChoice
                {
                    Label = "Flood Airlocks With Spores",
                    ConsequencePill = "[+12% HOTTEST HEX]",
                    OutcomeText = "Crowded evacuation corridors accelerate local Bloom spread.",
                    Apply = (om, h) =>
                    {
                        SectorNode hot = om.HottestUnconverted() ?? om.PatientZero;
                        if (hot != null) om.BoostSector(hot, 12f);
                        PlagueSession.AlignSwarm++;
                    }
                }
            }
        };

        // ---- Narrative Ending Archetype ---------------------------------------------------------

        private void ComputeEndingArchetype(bool won)
        {
            var evo = EvolutionTreeManager.Instance;
            int st = PlagueSession.AlignStealth;
            int sw = PlagueSession.AlignSwarm;
            int dm = PlagueSession.AlignDominion;

            if (won)
            {
                if (evo != null && evo.SulfurShell && sw >= st && sw >= dm)
                {
                    PlagueSession.EndingArchetype = "THERMAL LEVIATHAN";
                    PlagueSession.EndingArchetypeTag = "SWARM ARCHETYPE · EXTREMOPHILE DOMINANCE";
                }
                else if (st > sw && st >= dm || PlagueSession.PeakAlert < 45f)
                {
                    PlagueSession.EndingArchetype = "SILENT SOVEREIGN";
                    PlagueSession.EndingArchetypeTag = "STEALTH ARCHETYPE · UNDETECTED ASSIMILATION";
                }
                else if (evo != null && evo.TotalConvergence && dm >= sw)
                {
                    PlagueSession.EndingArchetype = "APEX CONVERGENCE";
                    PlagueSession.EndingArchetypeTag = "DOMINION ARCHETYPE · TOTAL BIO-SYNTHESIS";
                }
                else if (dm > sw)
                {
                    PlagueSession.EndingArchetype = "IRON OVERLORD";
                    PlagueSession.EndingArchetypeTag = "DOMINION ARCHETYPE · RELENTLESS CONQUEST";
                }
                else
                {
                    PlagueSession.EndingArchetype = "SWARM ASCENDANT";
                    PlagueSession.EndingArchetypeTag = "SWARM ARCHETYPE · OVERWHELMING BIOMASS";
                }
            }
            else
            {
                if (st >= dm && st >= sw)
                {
                    PlagueSession.EndingArchetype = "PHANTOM CONTAINED";
                    PlagueSession.EndingArchetypeTag = "DEFEAT · OUTMANEUVERED BY PURGE LABS";
                }
                else if (PlagueSession.PeakAlert >= 65f)
                {
                    PlagueSession.EndingArchetype = "PURGED IN FIRE";
                    PlagueSession.EndingArchetypeTag = "DEFEAT · MAXIMUM COLONY RESPONSE";
                }
                else
                {
                    PlagueSession.EndingArchetype = "ERADICATED STRAIN";
                    PlagueSession.EndingArchetypeTag = "DEFEAT · MERIDIAN STATION SURVIVED";
                }
            }
        }
    }
}
